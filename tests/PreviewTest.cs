using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LocalPresence;

namespace LocalPresence
{
    // This fixture only exists in PreviewTest. No worker, network or real user profile.
    internal sealed partial class Panel
    {
        internal void SimulateSharing(Snapshot sample)
        {
            sharingId = EffectiveId;
            SetPublishButton(true);
            sample.Active = true;
            Display(sample);
        }

        internal bool CanUpdate { get { return CanRestart(); } }
        internal bool UsesKey { get { return EffectiveAsset; } }
        internal bool WouldResume { get { return restoreSharing; } }

        internal bool ConfirmFixture()
        {
            SimulateSharing(new Snapshot());
            return SaveConnected(resume.IsChecked == true);
        }

        internal void CheckHiddenNotice()
        {
            liveStarted = true;
            for (int i = 0; i < 30; i++) TickNotice();
            liveStarted = false;
            if (noticeSeconds != 15 || usage.Enabled) throw new Exception("Hidden notice started participation");
        }

        internal void AdvanceVisibleSeconds(int seconds)
        {
            for (int i = 0; i < seconds; i++) AdvanceNotice();
        }

        internal void SimulateCount(int? value)
        {
            online = value;
            liveOffline = !value.HasValue;
            RenderOnline();
        }
    }
}

internal static class PreviewTest
{
    static void Check(bool ok, string error)
    {
        if (!ok) throw new Exception(error);
    }

    static FrameworkElement Layout(LocalPresence.Panel view)
    {
        var root = (FrameworkElement)view.Window.Content;
        const int width = LocalPresence.Panel.ClientWidth;
        root.Measure(new Size(width, double.PositiveInfinity));
        root.Arrange(new Rect(0, 0, width, root.DesiredSize.Height));
        root.UpdateLayout();
        return root;
    }

    static void Save(FrameworkElement e, string file)
    {
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(e.ActualWidth), (int)Math.Ceiling(e.ActualHeight),
            96, 96, PixelFormats.Pbgra32);
        bmp.Render(e);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using (var dst = new FileStream(file, FileMode.Create)) encoder.Save(dst);
    }

    static void CheckAllowances(LocalPresence.Panel view)
    {
        var weekBar = view.Part<Border>("Meter");
        var fiveBar = view.Part<Border>("FiveHourMeter");
        var weekText = view.Part<TextBlock>("WeekLeft");
        var fiveText = view.Part<TextBlock>("FiveHourLeft");
        var source = view.Part<TextBlock>("Source");
        var week = view.Part<StackPanel>("WeekPanel");
        var five = view.Part<StackPanel>("FiveHourPanel");
        var info = new Reading { Model = "GPT-6", Week = 68, LimitTime = Format.Now - 600,
                                 FiveHours = 82, FiveHourTime = Format.Now - 30 };
        var state = new Snapshot { Started = Format.Now - 900, Info = info };
        foreach (int lang in new[] { 0, 1 })
        {
            view.Part<ComboBox>("LanguageBox").SelectedIndex = lang;
            info.FiveHours = 82;
            info.Week = 68;
            state.Line = Format.Line(info);
            view.Display(state);
            double height = Layout(view).ActualHeight;
            Check(state.Line == "GPT-6 - 5h 82% · week 68%" && (string)view.Part<TextBlock>("Line").ToolTip == state.Line,
                  "Dual Discord state");
            Check(weekText.Text == "68%" && fiveText.Text == "82%" && source.Visibility == Visibility.Collapsed &&
                  weekBar.ActualWidth > 150 && Math.Abs(weekBar.ActualWidth - fiveBar.ActualWidth) < 1 &&
                  (string)week.ToolTip != (string)five.ToolTip, "Separate times and equal bars");
            Check(((ScaleTransform)view.Part<Border>("FiveHourFill").RenderTransform).ScaleX == .82 &&
                  ((ScaleTransform)view.Part<Border>("MeterFill").RenderTransform).ScaleX == .68, "Correct meter values");
            info.FiveHours = 0;
            info.Week = null;
            state.Line = Format.Line(info);
            view.Display(state);
            Check(Layout(view).ActualHeight == height && fiveText.Text == "0%" && weekText.Text == "" &&
                  weekBar.Visibility == Visibility.Collapsed && fiveBar.ActualWidth > 350 &&
                  ((ScaleTransform)view.Part<Border>("FiveHourFill").RenderTransform).ScaleX == 0 &&
                  source.Text == (string)five.ToolTip && state.Line == "GPT-6 - 5h 0%", "Only five hours, including zero");
            info.FiveHours = null;
            info.Week = 100;
            state.Line = Format.Line(info);
            view.Display(state);
            Check(Layout(view).ActualHeight == height && fiveBar.Visibility == Visibility.Collapsed &&
                  fiveText.Text == "" && weekBar.ActualWidth > 350 && weekText.Text == "100%" &&
                  source.Text == (string)week.ToolTip && state.Line == "GPT-6 - week 100%", "Original weekly-only layout");
            info.Week = null;
            state.Line = Format.Line(info);
            view.Display(state);
            Check(week.Visibility == Visibility.Collapsed && five.Visibility == Visibility.Collapsed &&
                  source.Visibility == Visibility.Visible && state.Line == "GPT-6", "Unknown limits must stay hidden");
        }
        Console.WriteLine("Allowance transitions and EN/RU layouts OK");
    }

    static void CheckSharedIcon(string folder)
    {
        const string packaged = "1111111111111111111";
        const string original = "2222222222222222222";
        string primary = Path.Combine(folder, "settings.txt");
        string backup = Path.Combine(folder, "personal-app.txt");
        var prefs = new Settings(folder);
        var shortcut = new Startup(folder, "CodexPresence.exe");
        Func<LocalPresence.Panel> open = delegate {
            bool asset, resume;
            string saved = prefs.Load(out asset, out resume);
            return new LocalPresence.Panel(saved, asset, resume, prefs, shortcut, packaged);
        };
        try
        {
            var first = open();
            var app = first.Part<CheckBox>("SharedApp");
            Check(first.EffectiveId == packaged && first.Part<Button>("Power").IsEnabled &&
                  app.IsChecked == true && first.Part<StackPanel>("Connection").Visibility == Visibility.Collapsed &&
                  first.Part<StackPanel>("PersonalApp").Visibility == Visibility.Collapsed &&
                  !first.WouldResume && first.CanUpdate && !File.Exists(primary),
                  "First launch must be ready without an ID, preview only");
            first.Part<RadioButton>("SettingsTab").IsChecked = true;
            app.IsChecked = false;
            app.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Check(first.EffectiveId == "" && !first.Part<Button>("Power").IsEnabled && !first.CanUpdate,
                  "Manual mode requires an ID and blocks restart during edits");
            first.Part<TextBox>("IdInput").Text = "bad-id";
            Check(!first.Part<Button>("Power").IsEnabled, "Malformed personal ID must not fall back silently");
            app.IsChecked = true;
            app.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Check(first.EffectiveId == packaged && first.Part<Button>("Power").IsEnabled &&
                  !File.Exists(primary), "Shared mode ignores drafts");
            var fresh = open();
            Check(fresh.ConfirmFixture() && !File.Exists(backup), "Empty profile saves a confirmed common ID");
            bool key, restore;
            Check(prefs.Load(out key, out restore) == packaged && !restore && !key, "Manual first share stays manual");

            File.WriteAllLines(primary, new[] { original, "codex_logo" });
            var legacy = open();
            Check(!legacy.WouldResume && legacy.EffectiveId == packaged && !legacy.UsesKey &&
                  !File.Exists(backup), "Two-line legacy migration must wait for a click");
            Check(prefs.Save(original, true, true), "Set up an existing personal ID");
            var migrated = open();
            Check(migrated.WouldResume && migrated.EffectiveId == packaged && !migrated.UsesKey &&
                  migrated.Part<TextBox>("IdInput").Text == original && !File.Exists(backup),
                  "Resume with common ID, never use another app's asset");
            Directory.CreateDirectory(backup);
            Check(!prefs.SaveConnected(packaged, packaged, false, true) &&
                  prefs.Load(out key, out restore) == original && key && restore,
                  "Do not replace a personal ID when its backup cannot be saved");
            Directory.Delete(backup, false);
            Check(migrated.ConfirmFixture() && migrated.CanUpdate &&
                  !migrated.Part<CheckBox>("SharedApp").IsEnabled, "Confirm and lock the shared app during sharing");
            Check(prefs.Load(out key, out restore) == packaged && restore && !key &&
                  prefs.ReadPersonal(out key) == original && key, "Preserve the previous ID and its asset");
            Check(prefs.DisableResume(), "Hide revokes automatic sharing");
            var again = open();
            Check(!again.WouldResume && again.EffectiveId == packaged && again.CanUpdate,
                  "Shared choice and manual start survive restart");
            again.Part<RadioButton>("SettingsTab").IsChecked = true;
            var own = again.Part<CheckBox>("SharedApp");
            own.IsChecked = false;
            own.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Check(again.EffectiveId == original && again.UsesKey && !again.CanUpdate &&
                  again.Part<StackPanel>("PersonalApp").Visibility == Visibility.Visible,
                  "Turning off the common icon restores the personal ID and asset");
            Check(again.ConfirmFixture(), "Confirm a personal application");
            var personal = open();
            Check(personal.EffectiveId == original && personal.UsesKey && !personal.WouldResume && personal.CanUpdate,
                  "Remember the personal option after restart");
            File.WriteAllLines(primary, new[] { "bad-id", "url", "resume" });
            var corrupt = open();
            Check(!corrupt.WouldResume && corrupt.EffectiveId == packaged, "Backup never grants auto-share");
            Console.WriteLine("Shared application, migration, personal icon and restart checks OK");
        }
        finally
        {
            File.Delete(primary);
            if (Directory.Exists(backup)) Directory.Delete(backup, false);
            else File.Delete(backup);
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        var folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fixture-preview-" + Guid.NewGuid().ToString("N"));
        try
        {
            bool live = args.Length == 1 && args[0] == "--live";
            bool docs = args.Length == 1 && args[0] == "--docs";
            var app = new Application();
            var settings = new Settings(folder);
            Check(settings.SaveLanguage(false) && !settings.English, "Russian preference");
            CheckSharedIcon(folder);
            Check(settings.Actions == ActivityMode.Classic, "Activity details should be opt-in");
            if (docs || live) Check(settings.SaveActions(ActivityMode.Animated), "Enable preview");
            var view = new LocalPresence.Panel("", false, false, settings, new Startup(folder, "CodexPresence.exe"));
            string choice = Path.Combine(folder, "usage-online.txt");
            var badge = view.Part<Border>("LiveBadge");
            Check(!badge.IsHitTestVisible && !badge.Focusable && badge.Visibility == Visibility.Visible,
                  "Public count must be passive");
            Check(view.Part<CheckBox>("UsageOptIn").IsChecked == true &&
                  view.Part<Border>("CountNotice").Visibility == Visibility.Visible, "First-run disclosure");
            view.CheckHiddenNotice();
            Check(!File.Exists(choice), "Starting hidden must wait for the notice");
            view.Part<Button>("SkipCount").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(File.ReadAllText(choice) == "off" && view.Part<CheckBox>("UsageOptIn").IsChecked == false &&
                  view.Part<Border>("CountNotice").Visibility == Visibility.Collapsed, "Decline from notice");
            var input = view.Part<TextBox>("IdInput");
            var toggle = view.Part<Button>("Power");
            Check(view.Part<StackPanel>("Connection").Visibility == Visibility.Visible &&
                  view.Part<Border>("Guide").Visibility == Visibility.Collapsed, "Compact first launch");
            Check(!toggle.IsEnabled, "Blank ID should be rejected");
            input.Text = "not-a-number";
            Check(!toggle.IsEnabled, "Bad ID accepted");
            input.Text = "1234567890123456789";
            Check(toggle.IsEnabled, "Good ID rejected");
            view.Part<RadioButton>("SettingsTab").IsChecked = true;
            view.Part<Button>("Help").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.Part<Button>("IconHelp").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.Part<ComboBox>("LanguageBox").SelectedIndex = 1;
            Check(settings.English && view.Part<TextBox>("IdInput").Text == "1234567890123456789", "Language switch lost ID");
            Check(view.Part<StackPanel>("SettingsPage").Visibility == Visibility.Visible &&
                  view.Part<StackPanel>("ActivityPage").Visibility == Visibility.Collapsed &&
                  view.Part<StackPanel>("IconGuide").Visibility == Visibility.Visible &&
                  view.Part<Border>("Guide").Visibility == Visibility.Visible, "Language change closed settings or help");
            Check((string)view.Part<CheckBox>("AutoStart").Content == "Start with Codex" &&
                  (string)view.Part<CheckBox>("AutoUpdate").Content == "Auto-update", "English setting labels");
            view.Part<Button>("IconHelp").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.Part<Button>("Help").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.Part<RadioButton>("ActivityTab").IsChecked = true;
            Check((string)view.Part<Button>("Power").Content == "Show in Discord", "English action");
            view.Part<TextBox>("IdInput").Text = "";
            view.Part<ComboBox>("LanguageBox").SelectedIndex = 0;
            Check(!settings.English && !File.Exists(Path.Combine(folder, "settings.txt")), "Language setting changed sharing");
            var sample = new Reading { Model="GPT-6.3-Astra", Effort="Extra High", Speed="Standard", Week=100,
                LimitTime=new DateTimeOffset(DateTime.Today.AddHours(9.5)).ToUnixTimeSeconds(), Action=ActionKind.Coding };
            Check(Format.Line(sample) == "GPT-6.3-Astra - Extra High - Standard - week 100%", "Unexpected format");
            Check(Format.Timer(0, 8469) == "2:21:09" && Format.Timer(0, 90001) == "25:00:01", "Timer format");
            var snapshot = live ? Desktop.Capture(new Telemetry(Desktop.Home(),true)) : new Snapshot {
                Started=Format.Now-8469, Info=sample,Line=Format.Line(sample)
            };
            Console.WriteLine("Desktop = " + snapshot.Started + " state = " + snapshot.Line);
            view.Display(snapshot);
            Console.WriteLine("Activity preview: " + view.Part<TextBlock>("ActionLabel").Text);
            if (!docs && !live)
            {
                Check(view.Part<TextBlock>("ActionLabel").Text == "Using Codex", "Classic label");
                var opt = view.Part<CheckBox>("ShowActions");
                opt.IsChecked = true;
                opt.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                Check(settings.Actions == ActivityMode.Animated &&
                      view.Part<TextBlock>("ActionLabel").Text == Activity.Label(ActionKind.Coding),
                      "Action text and motion enabled");
                var animation = view.Part<CheckBox>("AnimateIcon");
                animation.IsChecked = false;
                animation.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                Check(settings.Actions == ActivityMode.Text && view.Part<Image>("Logo").Source == view.Window.Icon,
                      "Text only preserves classic icon");
                animation.IsChecked = true;
                animation.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                foreach (var action in new[]{ActionKind.Thinking,ActionKind.Coding,ActionKind.Sleeping})
                {
                    snapshot.Info.Action = action;
                    view.Display(snapshot);
                    Check(view.Part<Image>("Logo").Source is WriteableBitmap,"Embedded GIF failed: " + action);
                }
                snapshot.Info.Action=ActionKind.Coding;
                view.Display(snapshot);
            }
            Check(view.Part<TextBlock>("Status").Text == "Предпросмотр","Should be private");
            foreach (int lang in new[] {0, 1})
            {
                view.Part<ComboBox>("LanguageBox").SelectedIndex = lang;
                Check(view.Part<TextBlock>("Status").Text == (lang == 0 ? "Предпросмотр" : "Preview"), "Preview status");
                Check((string)view.Part<TextBlock>("Line").ToolTip == snapshot.Line, "Language must not affect published state");
                if (!live) Check(view.Part<TextBlock>("WeekLeft").Text == "100%" &&
                    ((ScaleTransform)view.Part<Border>("MeterFill").RenderTransform).ScaleX == 1, "Weekly meter");
                Check(view.Part<TextBlock>("ActionLabel").Text == Activity.Label(snapshot.Info.Action),
                    "Language must not change the activity category");
                if (docs)
                {
                    string docsDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "docs", "images"));
                    Directory.CreateDirectory(docsDir);
                    view.Part<TextBlock>("Elapsed").Text = "2:21:09";
                    Save(Layout(view), Path.Combine(docsDir, lang == 0 ? "preview-ru.png" : "preview-en.png"));
                }
            }
            var content = Layout(view);
            Console.WriteLine("Content dimensions {0} x {1}",content.ActualWidth,content.ActualHeight);
            if (live)
            {
                Save(content, "window-preview.png");
                Save(view.Part<Border>("Card"), "card-preview.png");
                var delivered = new System.Threading.AutoResetEvent(false);
                Snapshot read = null;
                using (var worker = new Worker(delegate(Snapshot s, int v) { read = s; delivered.Set(); }))
                {
                    Check(delivered.WaitOne(8000), "No worker response");
                    Check(!read.Active && read.Error == null && read.Ready, "Unexpected worker state");
                    Console.WriteLine("Background preview, no Discord connection: " + read.Line);
                }
            }
            if (!live) CheckAllowances(view);
            sample.Week = null;
            Check(!Format.Line(sample).Contains("week"),"Missing week must be hidden");
            view.Display(new Snapshot());
            Check(view.Part<StackPanel>("ClockPanel").Visibility == Visibility.Collapsed,"Offline timer");
            var configured = new LocalPresence.Panel("1234567890123456789", false, true, settings, new Startup(folder, "CodexPresence.exe"));
            configured.SimulateSharing(new Snapshot { Started=Format.Now-8469, Info=sample,Line=Format.Line(sample) });
            Check(configured.Part<StackPanel>("Connection").Visibility == Visibility.Collapsed &&
                  configured.Part<TextBlock>("Status").Text == "Sharing", "Saved connection must be compact");
            double activityHeight = Layout(configured).ActualHeight;
            Check(activityHeight < 465, "Configured activity view became too tall");
            Check(configured.Part<CheckBox>("UsageOptIn").IsChecked == false &&
                  configured.Part<Border>("CountNotice").Visibility == Visibility.Collapsed,
                  "Previous refusal survives a restart and language switch");
            Check(configured.Part<Border>("Meter").Visibility == Visibility.Collapsed, "Unknown week stays hidden");
            configured.Part<RadioButton>("SettingsTab").IsChecked = true;
            configured.Part<ComboBox>("LanguageBox").SelectedIndex = 0;
            Check(configured.Part<StackPanel>("Connection").Visibility == Visibility.Visible &&
                  configured.Part<TextBox>("IdInput").IsReadOnly && configured.Part<CheckBox>("Resume").IsChecked == true,
                  "Connected settings and resume state");
            Check((string)configured.Part<Button>("Power").Content == "Скрыть из Discord" &&
                  (string)configured.Part<CheckBox>("ShowActions").Content == "Действия Codex" &&
                  configured.Part<TextBlock>("BuildLabel").Text == "v" + Upgrade.Current.ToString(3), "Russian controls and version");
            Check(Math.Abs(Layout(configured).ActualHeight - activityHeight) < 1, "Tabs should keep a stable height");
            Check(!File.Exists(Path.Combine(folder, "settings.txt")), "Preview must not grant sharing");
            for (int i = 0; i < 10; i++)
                configured.Part<RadioButton>(i % 2 == 0 ? "ActivityTab" : "SettingsTab").IsChecked = true;
            var pill = (TranslateTransform)configured.Part<Border>("TabPill").RenderTransform;
            Check(pill.X > 0 && configured.Part<StackPanel>("SettingsPage").Visibility == Visibility.Visible,
                  "Rapid page changes retain the selected segment");
            var join = configured.Part<CheckBox>("UsageOptIn");
            join.IsChecked = true;
            join.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Check(File.ReadAllText(choice) == "on", "Enable after opting out");
            var knob = (Border)join.Template.FindName("Knob", join);
            Check(((TranslateTransform)knob.RenderTransform).X > 0, "Switch thumb follows enabled state");
            configured.SimulateCount(0);
            Check(configured.Part<TextBlock>("OnlineValue").Text == "0", "Zero online");
            configured.SimulateCount(12);
            configured.Part<ComboBox>("LanguageBox").SelectedIndex = 1;
            Check(configured.Part<TextBlock>("OnlineValue").Text == "12", "Count survives switch to English");
            configured.SimulateCount(null);
            Check(configured.Part<TextBlock>("OnlineValue").Text == "—", "Offline must not look like zero");
            File.Delete(choice);
            File.WriteAllText(Path.Combine(folder, "usage-client.txt"), "on");
            var upgrade = new LocalPresence.Panel("", false, false, settings, new Startup(folder, "CodexPresence.exe"));
            Check(upgrade.Part<Border>("CountNotice").Visibility == Visibility.Visible && !File.Exists(choice),
                  "Private 1.3.1 participation cannot silently become public");
            upgrade.Part<Button>("KeepCount").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(File.ReadAllText(choice) == "on", "Keep on saved from notice");
            File.Delete(choice);
            var timed = new LocalPresence.Panel("", false, false, settings, new Startup(folder, "CodexPresence.exe"));
            timed.AdvanceVisibleSeconds(14);
            Check(!File.Exists(choice), "Must wait for the full notice interval");
            timed.AdvanceVisibleSeconds(1);
            Check(File.ReadAllText(choice) == "on", "Default activates after visible notice");
            var decline = timed.Part<CheckBox>("UsageOptIn");
            decline.IsChecked = false;
            decline.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            timed.AdvanceVisibleSeconds(30);
            Check(File.ReadAllText(choice) == "off", "Later ticks must not reset an opt-out");
            Console.WriteLine("Compact tabs, localization and sharing states OK");
            app.Shutdown();
            Console.WriteLine("UI and format OK");
            return 0;
        }
        catch (Exception ex) { Console.WriteLine(ex); return 1; }
        finally
        {
            File.Delete(Path.Combine(folder, "usage-online.txt"));
            File.Delete(Path.Combine(folder, "usage-client.txt"));
            string language = Path.Combine(folder, "language.txt");
            if (File.Exists(language)) File.Delete(language);
            string activity = Path.Combine(folder, "activity.txt");
            if (File.Exists(activity)) File.Delete(activity);
            if (Directory.Exists(folder)) Directory.Delete(folder, false);
        }
    }
}
