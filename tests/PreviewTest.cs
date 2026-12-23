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
            sharingId = input.Text;
            SetPublishButton(true);
            sample.Active = true;
            Display(sample);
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
