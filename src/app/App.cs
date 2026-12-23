using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

[assembly: AssemblyTitle("Codex · Discord Presence")]
[assembly: AssemblyProduct("Codex Local Presence")]
[assembly: AssemblyDescription("Local Discord Rich Presence for Codex Desktop")]
[assembly: AssemblyVersion("1.3.2.0")]

namespace LocalPresence
{
    internal sealed partial class Panel
    {
        internal readonly Window Window;
        internal T Part<T>(string name) where T : class { return (T)body.FindName(name); }
        UserControl body;
        bool english, settingsOpen;
        string savedId;
        internal const int ClientWidth = 478;
        TextBox input;
        string T(string ru, string en) { return english ? en : ru; }
        CheckBox useAsset;
        CheckBox automatic, resume;
        readonly Startup startup;
        readonly Settings settings;
        readonly bool restoreSharing;
        Button power;
        readonly DispatcherTimer timer = new DispatcherTimer();
        Forms.NotifyIcon tray;
        Worker worker;
        int generation;
        string sharingId;
        Snapshot latest;
        bool closing, saved = true, saveAfterAck;

        static Stream Resource(string name)
        {
            return typeof(Panel).Assembly.GetManifestResourceStream(name);
        }
        static BitmapImage Bitmap(string name)
        {
            using (var stream = Resource(name))
            {
                BitmapImage image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }
        static Brush Paint(string hex) { return (Brush)new BrushConverter().ConvertFromString(hex); }
        static Visibility ShowIf(bool value) { return value ? Visibility.Visible : Visibility.Collapsed; }

        internal Panel(string id, bool key, bool restore = false, Settings storage = null, Startup startupLink = null)
        {
            settings = storage ?? new Settings();
            startup = startupLink ?? new Startup();
            restoreSharing = restore && Format.ValidId(id);
            Window = new Window {
                Title = "Codex · Discord Presence", WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.CanMinimize, SizeToContent = SizeToContent.Height, Background = Paint("#101219"),
                MaxHeight = Math.Max(260, SystemParameters.WorkArea.Height - 24),
                Width = Math.Min(ClientWidth + 16, SystemParameters.WorkArea.Width - 8), Icon = Bitmap("codex.png")
            };
            english = settings.English;
            autoUpdate = settings.AutoUpdate;
            activityMode = settings.Actions;
            savedId = Format.ValidId(id) ? id : null;
            LoadBody(id, key);
            Window.SizeChanged += delegate(object sender, SizeChangedEventArgs e)
            {
                if (!Window.IsLoaded || !e.HeightChanged || e.NewSize.Height <= e.PreviousSize.Height) return;
                var area = SystemParameters.WorkArea;
                if (Window.Top >= area.Top && Window.Top <= area.Bottom && Window.Top + Window.ActualHeight > area.Bottom)
                    Window.Top = Math.Max(area.Top, area.Bottom - Window.ActualHeight - 8);
            };
            timer.Interval = TimeSpan.FromSeconds(1);
            timer.Tick += delegate { Clock(); };
            Window.StateChanged += delegate { if (Window.WindowState == WindowState.Minimized) Window.Hide(); };
            Window.IsVisibleChanged += delegate
            {
                if (closing) return;
                if (worker != null) worker.Preview(Window.IsVisible);
                RenderActivity();
                if (Window.IsVisible) { Clock(); timer.Start(); }
                else { timer.Stop(); InstallOnMinimize(); }
                SyncLiveView();
            };
        }

        void LoadBody(string id, bool key)
        {
            using (var stream = Resource("Window.xaml"))
                body = (UserControl)XamlReader.Load(stream);
            Localize();
            Window.Content = body;
            input = Part<TextBox>("IdInput");
            useAsset = Part<CheckBox>("UseAsset");
            automatic = Part<CheckBox>("AutoStart");
            resume = Part<CheckBox>("Resume");
            automatic.IsChecked = startup.Enabled;
            resume.IsChecked = restoreSharing;
            automatic.Click += delegate
            {
                if (!startup.Set(automatic.IsChecked == true))
                {
                    automatic.IsChecked = startup.Enabled;
                    string message = startup.HasConflict ?
                        T("В автозагрузке уже есть другой ярлык Codex Presence. Проверь его путь в папке shell:startup.",
                          "Another Codex Presence shortcut exists. Check its target in the shell:startup folder.") :
                        T("Не удалось изменить ярлык Codex Presence в папке автозагрузки Windows.", "Could not change the Windows startup shortcut.");
                    MessageBox.Show(Window, message, T("Автозапуск", "Start with Codex"));
                }
            };
            resume.Click += delegate
            {
                if (sharingId == null) return;
                if (resume.IsChecked != true) saved = settings.DisableResume();
                else if (saveAfterAck) return;
                else saved = settings.Save(sharingId, useAsset.IsChecked == true, true);
                if (!saved) WarnSettings();
            };
            power = Part<Button>("Power");
            animatedIcon = new AnimatedIcon(Part<Image>("Logo"), Window.Icon);
            Guide(false);
            useAsset.IsChecked = key;
            input.Text = id;
            input.TextChanged += delegate { Validate(); };
            input.GotKeyboardFocus += delegate { Part<Border>("IdBorder").BorderBrush = Paint("#8C9CFF"); };
            input.LostKeyboardFocus += delegate { Part<Border>("IdBorder").BorderBrush = Paint("#3F455C"); };
            Part<Button>("Help").Click += delegate { Guide(Part<Border>("Guide").Visibility != Visibility.Visible); };
            Part<Button>("IconHelp").Click += delegate
            {
                SetIconHelp(Part<StackPanel>("IconGuide").Visibility != Visibility.Visible);
            };
            Part<Button>("Portal").Click += delegate
            {
                try { Process.Start(new ProcessStartInfo("https://discord.com/developers/applications") { UseShellExecute = true }); }
                catch (Exception) { MessageBox.Show(Window, T("Открой в браузере https://discord.com/developers/applications", "Open https://discord.com/developers/applications in your browser."), "Discord"); }
            };
            Part<Button>("Export").Click += delegate { Export(); };
            Part<Button>("Minimize").Click += delegate { Window.Hide(); };
            power.Click += delegate { Toggle(); };
            SetPublishButton(false);
            SetIconHelp(false);
            WaitingForData();
            Part<RadioButton>("SettingsTab").Checked += delegate { ShowPage(true); };
            Part<RadioButton>("ActivityTab").Checked += delegate { ShowPage(false); };
            BindActivity();
            BindUpdates();
            BindOnline();
            BindMotion();
            var language = Part<ComboBox>("LanguageBox");
            language.SelectedIndex = english ? 1 : 0;
            language.SelectionChanged += delegate
            {
                if (language.SelectedIndex < 0 || (language.SelectedIndex == 1) == english) return;
                english = language.SelectedIndex == 1;
                bool remembered = settings.SaveLanguage(english);
                Localize();
                RenderOnline();
                Guide(Part<Border>("Guide").Visibility == Visibility.Visible);
                SetIconHelp(Part<StackPanel>("IconGuide").Visibility == Visibility.Visible);
                SetPublishButton(sharingId != null);
                UpdateText();
                Validate();
                if (latest != null) Display(latest);
                else WaitingForData();
                UpdateTrayLabels();
                if (!remembered) Notice(T("Не удалось запомнить язык.", "Could not save your language preference."));
            };
            Validate();
        }

        void WaitingForData()
        {
            if (sharingId == null) Status(T("Предпросмотр", "Preview"), "#BCB9FF");
            else Status(T("Подключаюсь", "Connecting"), "#AAB3D4");
            Part<TextBlock>("Line").Text = T("Проверяю данные Codex…", "Checking Codex…");
            Part<StackPanel>("ClockPanel").Visibility = Visibility.Collapsed;
            ShowLimit(null);
        }

        void ShowPage(bool preferences)
        {
            settingsOpen = preferences;
            Part<StackPanel>("ActivityPage").Visibility = ShowIf(!settingsOpen);
            Part<StackPanel>("SettingsPage").Visibility = ShowIf(settingsOpen);
            ShowConnection();
            Part<ScrollViewer>("PageScroll").ScrollToHome();
            RenderActivity();
            UpdateText();
            SlidePage(preferences);
        }

        void ShowConnection()
        {
            var panel = Part<StackPanel>("Connection");
            panel.Visibility = ShowIf(settingsOpen || (sharingId == null && input.Text.Trim() != savedId));
            panel.Margin = settingsOpen ? new Thickness(0) : new Thickness(0, 9, 0, 0);
            Part<TextBlock>("Locked").Visibility = ShowIf(sharingId != null);
        }

        void SetIconHelp(bool show)
        {
            Part<StackPanel>("IconGuide").Visibility = ShowIf(show);
            Part<Button>("IconHelp").Content = show ? T("Скрыть настройку значка", "Hide icon setup") :
                T("Если в Discord нет значка", "Missing the Discord icon?");
        }

        void UpdateTrayLabels()
        {
            if (tray == null) return;
            var items = tray.ContextMenuStrip.Items;
            items[0].Text = T("Открыть", "Open");
            items[1].Text = T("Скрыть активность", "Hide activity");
            items[3].Text = T("Выход", "Exit");
            tray.Text = "Codex · " + Part<TextBlock>("Status").Text;
        }

        void Export()
        {
            var dialog = new Microsoft.Win32.SaveFileDialog {
                Title = T("Сохранить значок для Discord", "Save Discord artwork"), FileName = "codex_logo.png", Filter = "PNG|*.png",
                DefaultExt = ".png", AddExtension = true, OverwritePrompt = true
            };
            if (dialog.ShowDialog(Window) == true)
            {
                try
                {
                    using (var source = Resource("codex.png"))
                    using (var dst = dialog.OpenFile()) source.CopyTo(dst);
                }
                catch (Exception) { MessageBox.Show(Window, T("Не удалось записать файл. Попробуй другую папку.", "Could not save the file. Try another folder."), "Codex"); }
            }
        }

        void Guide(bool show)
        {
            Part<Border>("Guide").Visibility = ShowIf(show);
            Part<Button>("Help").Content = show ? T("Скрыть подсказку", "Hide instructions") : T("Где взять ID?", "Where to find it?");
        }
        void Validate()
        {
            Part<TextBlock>("Placeholder").Visibility = ShowIf(input.Text.Length == 0);
            power.IsEnabled = sharingId != null || Format.ValidId(input.Text.Trim());
            if (sharingId == null && saved)
                Notice(input.Text.Length > 0 && !power.IsEnabled ? T("Нужны только 17–20 цифр Application ID. Не вставляй токен.", "Enter 17–20 digits from the Application ID. Never paste a token.") : null);
        }
        void WarnSettings()
        {
            string text = T("Не удалось сохранить выбор. При следующем запуске могут примениться прошлые настройки показа.", "Could not save your choice. Previous sharing settings may apply on the next launch.");
            Notice(text);
            if (Window.IsVisible) MessageBox.Show(Window, text, T("Настройки Codex Presence", "Codex Presence settings"));
            else if (tray != null) tray.ShowBalloonTip(5000, "Codex Presence", text, Forms.ToolTipIcon.Warning);
        }
        void Status(string label, string color)
        {
            var text = Part<TextBlock>("Status");
            text.Text = label;
            text.Foreground = Part<System.Windows.Shapes.Ellipse>("Dot").Fill = Paint(color);
            Part<Border>("StatusBadge").Background = Paint("#19" + color.Substring(1));
            if (tray != null) tray.Text = "Codex · " + label;
        }
        string TranslateError(string message)
        {
            if (!english || message == null) return message;
            switch (message)
            {
                case "Откройте Discord на этом компьютере.": return "Open the Discord desktop app on this computer.";
                case "Соединение с Discord прервано.": return "Disconnected from Discord.";
                case "Discord не ответил вовремя.": return "Discord did not respond in time.";
                case "Discord не принял ID приложения.": return "Discord rejected this application ID.";
                case "Discord отклонил запрос активности.": return "Discord rejected this activity.";
                case "Некорректный ответ Discord.": return "Unexpected reply from Discord.";
                case "Discord просит подождать перед повтором.": return "Discord requested a delay. Retrying shortly.";
                case "Клиент активности закрыт.": return "The presence client is closed.";
                case "Не найден процесс Codex.": return "Could not find Codex Desktop.";
                case "Нет доступа к локальному каналу Discord.": return "Access to the local Discord connection was denied.";
                case "Не удалось прочитать данные Codex. Проверю снова автоматически.": return "Could not read Codex data. Retrying automatically.";
                default: return "Unable to update Discord activity.";
            }
        }
        void Notice(string text)
        {
            Part<TextBlock>("Notice").Text = text;
            Part<TextBlock>("Notice").Visibility = ShowIf(!String.IsNullOrEmpty(text));
        }
        void Clock()
        {
            if (latest != null && latest.Started > 0)
                Part<TextBlock>("Elapsed").Text = Format.Timer(latest.Started, Format.Now);
        }
        internal void Display(Snapshot state)
        {
            latest = state;
            RenderActivity();
            bool open = state.Started > 0;
            Part<StackPanel>("ClockPanel").Visibility = ShowIf(open);
            Part<TextBlock>("Line").Text = !open ? T("Открой Codex на компьютере", "Open Codex Desktop") :
                (state.Ready ? ModelDetails(state) : T("Ожидаю данные о модели", "Waiting for model details"));
            Part<TextBlock>("Line").ToolTip = state.Ready ? state.Line : null;
            ShowLimit(state.Ready ? state.Info.Week : null);
            Clock();
            string hint;
            if (!open) hint = T("Активность скрыта", "Activity hidden");
            else if (!state.Ready) hint = T("Отправь сообщение в Codex", "Send a message in Codex");
            else if (state.Info.Week.HasValue)
            {
                DateTime t = DateTimeOffset.FromUnixTimeSeconds(state.Info.LimitTime).LocalDateTime;
                string stamp = t.ToString(t.Date == DateTime.Today ? "HH:mm" : (english ? "MMM d, HH:mm" : "dd.MM HH:mm"), CultureInfo.InvariantCulture);
                hint = T("Обновлено в ", "Updated at ") + stamp;
            }
            else hint = T("Жду данные о лимите", "Waiting for limit data");
            Part<TextBlock>("Source").Text = hint;
            if (sharingId == null)
            {
                Status(T("Предпросмотр", "Preview"), "#BCB9FF");
                Validate();
                if (state.Error != null) Notice(TranslateError(state.Error));
                return;
            }
            if (state.Error != null) Status(T("Нет связи", "Disconnected"), "#F8B968");
            else if (state.Active) Status(T("В Discord", "Sharing"), "#76E5AE");
            else Status(T("Ожидаю Codex", "Waiting for Codex"), "#F8B968");
            Notice(TranslateError(state.Error) ?? (saved ? null : T("Не удалось запомнить ID на этом компьютере.", "Could not save the application ID on this computer.")));
        }

        void SetPublishButton(bool publish)
        {
            input.IsReadOnly = publish;
            ShowConnection();
            useAsset.IsEnabled = !publish && activityMode != ActivityMode.Animated;
            power.Content = publish ? T("Скрыть из Discord", "Hide from Discord") : T("Показывать в Discord", "Show in Discord");
            power.Tag = publish ?
                "M2,2 L16,16 M4,5 Q2,7 1,9 Q5,16 12,13 M7,4 Q13,2 17,9 L15,12 M7,8 A2.4,2.4 0 0 0 10,11" :
                "M1,9 Q9,-2 17,9 Q9,20 1,9 Z M6.5,9 A2.5,2.5 0 1 1 11.5,9 A2.5,2.5 0 1 1 6.5,9";
            var primary = (Brush)body.Resources["Primary"];
            var secondary = Paint("#242939");
            power.Background = publish ? secondary : primary;
            Part<Button>("Minimize").Background = publish ? primary : secondary;
        }

        void Toggle()
        {
            bool publish = sharingId == null;
            if (publish && !Format.ValidId(input.Text.Trim())) return;
            sharingId = publish ? input.Text.Trim() : null;
            saveAfterAck = publish;
            saved = true;
            if (publish)
            {
                Guide(false);
                Part<RadioButton>("ActivityTab").IsChecked = true;
            }
            SetPublishButton(publish);
            Status(publish ? T("Подключаюсь", "Connecting") : T("Отключаюсь", "Disconnecting"), "#AAB3D4");
            Notice(null);
            generation = worker.Change(sharingId, useAsset.IsChecked == true, activityMode);
            if (!publish)
            {
                usage.Pause();
                resume.IsChecked = false;
                saved = settings.DisableResume();
                if (!saved) WarnSettings();
            }
        }

        internal void Restore()
        {
            if (closing || phase == Phase.Switching) return;
            Window.WindowState = WindowState.Normal;
            Window.Show();
            Window.Activate();
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);

        internal void Start(bool preparing = false)
        {
            Window.SourceInitialized += delegate
            {
                try
                {
                    int on = 1;
                    DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(Window).Handle, 20, ref on, 4);
                }
                catch (DllNotFoundException) { }
                catch (EntryPointNotFoundException) { }
            };
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open", null, delegate { Restore(); });
            var hide = menu.Items.Add("Hide activity", null, delegate { if (sharingId != null) Toggle(); });
            menu.Opening += delegate { hide.Enabled = sharingId != null; };
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Exit", null, delegate { Window.Close(); });
            tray = new Forms.NotifyIcon { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),
                Text = "Codex Presence", ContextMenuStrip = menu, Visible = !preparing };
            tray.MouseClick += delegate(object sender, Forms.MouseEventArgs e) { if (e.Button == Forms.MouseButtons.Left) Restore(); };
            UpdateTrayLabels();
            Window.Closed += delegate
            {
                closing = true;
                StopOnline();
                timer.Stop();
                animatedIcon.Dispose();
                updateTimer.Stop();
                CancelCheck();
                tray.Visible = false;
                tray.Dispose();
                menu.Dispose();
                worker.Dispose();
                if (!Window.Dispatcher.HasShutdownStarted) Application.Current.Shutdown();
            };
            worker = new Worker(delegate(Snapshot state, int v)
            {
                if (Window.Dispatcher.HasShutdownStarted) return;
                Window.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (closing || generation != v) return;
                    if (sharingId != null && state.Countable) usage.Confirmed();
                    else usage.Pause();
                    if (state.Active && saveAfterAck)
                    {
                        saved = settings.Save(sharingId, useAsset.IsChecked == true, resume.IsChecked == true);
                        if (saved) savedId = sharingId;
                        saveAfterAck = false;
                        if (!saved) WarnSettings();
                    }
                    Display(state);
                }));
            }, Window.IsVisible);
            if (!preparing) BeginSession();
        }

        internal void BeginSession()
        {
            tray.Visible = true;
            if (usage.Enabled) generation = worker.SetCounting(true);
            if (restoreSharing) Toggle();
            else if (activityMode != ActivityMode.Classic)
                generation = worker.Change(null, useAsset.IsChecked == true, activityMode);
            StartUpdates();
            liveStarted = true;
            SyncLiveView();
        }
    }

    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            bool watch = Array.IndexOf(args, Startup.Argument) >= 0;
            bool silent = watch || Array.IndexOf(args, "--tray") >= 0;
            bool handoff = args.Length >= 2 && args[0] == Upgrade.Switch;
            bool owner;
            using (var gate = new Mutex(true, @"Local\CodexLocalPresence.3e029484", out owner))
            using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\CodexLocalPresence.Open.3e029484"))
            {
                if (!owner && !handoff) { if (!silent) wake.Set(); return; }
                try
                {
                    if (handoff && owner) return;
                    bool show = watch ? Startup.WaitForCodex(wake, Desktop.Started, 3000) : !silent;
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    Panel panel;
                    try
                    {
                        bool useKey, resume;
                        var settings = new Settings();
                        string id = settings.Load(out useKey, out resume);
                        panel = new Panel(id, useKey, resume, settings);
                        app.MainWindow = panel.Window;
                        panel.Start(handoff);
                        if (handoff) panel.Window.ApplyTemplate();
                    }
                    catch (Exception) { if (handoff) return; throw; }
                    RegisteredWaitHandle registered = null;
                    app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate
                    {
                        // XAML, tray resources and event loop have initialized. Wait for
                        // the old app to release the instance lock before starting RPC.
                        if (handoff)
                        {
                            if (Upgrade.ConfirmStart(args[1]))
                            {
                                try { owner = gate.WaitOne(12000); }
                                catch (AbandonedMutexException) { owner = true; }
                            }
                            if (!owner) { panel.Window.Close(); return; }
                            panel.BeginSession();
                        }
                        registered = ThreadPool.RegisterWaitForSingleObject(wake, delegate
                        {
                            if (!app.Dispatcher.HasShutdownStarted) app.Dispatcher.BeginInvoke(new Action(panel.Restore));
                        }, null, -1, false);
                        if (show) panel.Restore();
                    }));
                    try { app.Run(); }
                    finally
                    {
                        if (registered != null) registered.Unregister(null);
                        panel.FinishOnline();
                    }
                }
                finally { if (owner) gate.ReleaseMutex(); }
            }
        }

    }
}
