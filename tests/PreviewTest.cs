using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LocalPresence;

internal static class PreviewTest
{
    static void Check(bool ok, string error)
    {
        if (!ok) throw new Exception(error);
    }

    static void Save(FrameworkElement e, string file, int margin)
    {
        var vis = new DrawingVisual();
        double w = e.ActualWidth, h = e.ActualHeight;
        using (var ctx = vis.RenderOpen())
        {
            ctx.DrawRectangle(new SolidColorBrush(Color.FromRgb(23,24,29)), null, new Rect(0,0,w+2*margin,h+2*margin));
            ctx.DrawRectangle(new VisualBrush(e), null, new Rect(margin,margin,w,h));
        }
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(w+margin*2), (int)Math.Ceiling(h+margin*2), 96, 96, PixelFormats.Pbgra32);
        bmp.Render(vis);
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
            var input = view.Part<TextBox>("IdInput");
            var toggle = view.Part<Button>("Power");
            Check(!toggle.IsEnabled, "Blank ID should be rejected");
            input.Text = "not-a-number";
            Check(!toggle.IsEnabled, "Bad ID accepted");
            input.Text = "1234567890123456789";
            Check(toggle.IsEnabled, "Good ID rejected");
            view.Part<ComboBox>("LanguageBox").SelectedIndex = 1;
            Check(settings.English && view.Part<TextBox>("IdInput").Text == "1234567890123456789", "Language switch lost ID");
            Check((string)view.Part<Button>("Power").Content == "Show in Discord", "English action");
            view.Part<TextBox>("IdInput").Text = "";
            view.Part<ComboBox>("LanguageBox").SelectedIndex = 0;
            Check(!settings.English && !File.Exists(Path.Combine(folder, "settings.txt")), "Language setting changed sharing");
            var sample = new Reading { Model="GPT-6.3-Astra", Effort="Extra High", Speed="Standard", Week=100,
                LimitTime=Format.Now, Action=ActionKind.Coding };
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
                Check(view.Part<TextBlock>("Line").Text == snapshot.Line, "Language must not affect published state");
                Check(view.Part<TextBlock>("ActionLabel").Text == Activity.Label(snapshot.Info.Action),
                    "Language must not change the activity category");
                if (docs)
                {
                    string docsDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "docs", "images"));
                    Directory.CreateDirectory(docsDir);
                    view.Part<TextBlock>("Elapsed").Text = "2:21:09";
                    view.Part<TextBlock>("Source").Text = lang == 0 ?
                        "Пример карточки     ·     Таймер с запуска Codex" : "Sample activity     ·     Timer since Codex started";
                    var surface = view.Part<StackPanel>("ContentPanel");
                    surface.Measure(new Size(598, double.PositiveInfinity));
                    surface.Arrange(new Rect(0,0,598,surface.DesiredSize.Height));
                    surface.UpdateLayout();
                    Save(surface, Path.Combine(docsDir, lang == 0 ? "preview-ru.png" : "preview-en.png"), 24);
                }
            }
            var content = view.Part<StackPanel>("ContentPanel");
            content.Measure(new Size(598, double.PositiveInfinity));
            content.Arrange(new Rect(0,0,598,content.DesiredSize.Height));
            content.UpdateLayout();
            Console.WriteLine("Content dimensions {0} x {1}",content.ActualWidth,content.ActualHeight);
            if (live)
            {
                Save(content, "window-preview.png", 24);
                Save(view.Part<Border>("Card"), "card-preview.png", 0);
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
            app.Shutdown();
            Console.WriteLine("UI and format OK");
            return 0;
        }
        catch (Exception ex) { Console.WriteLine(ex); return 1; }
        finally
        {
            string language = Path.Combine(folder, "language.txt");
            if (File.Exists(language)) File.Delete(language);
            string activity = Path.Combine(folder, "activity.txt");
            if (File.Exists(activity)) File.Delete(activity);
            if (Directory.Exists(folder)) Directory.Delete(folder, false);
        }
    }
}
