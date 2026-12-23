using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace LocalPresence
{
    internal sealed partial class Settings
    {
        internal bool AutoUpdate
        {
            get
            {
                try
                {
                    var file = new FileInfo(Path.Combine(Folder, "updates.txt"));
                    return file.Exists && file.Length <= 16 &&
                        (file.Attributes & FileAttributes.ReparsePoint) == 0 &&
                        (file.Directory.Attributes & FileAttributes.ReparsePoint) == 0 &&
                        File.ReadAllText(file.FullName).Trim() == "auto";
                }
                catch (IOException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
            }
        }

        bool WritePreference(string name, string text)
        {
            try
            {
                var dir = Directory.CreateDirectory(Folder);
                var path = Path.Combine(Folder, name);
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0 ||
                    (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)) return false;
                File.WriteAllText(path, text, Encoding.ASCII);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
        internal bool SetAutoUpdate(bool enabled)
        {
            return WritePreference("updates.txt", enabled ? "auto" : "manual");
        }
        internal void CheckedVersion(string version)
        {
            WritePreference("last-check.txt", DateTime.UtcNow.ToString("o") + " " + version);
        }
    }

    internal sealed partial class Panel
    {
        enum Phase { Idle, Checking, Current, Available, Loading, Switching, Offline, Failed, Blocked, Unsaved, Preferences }
        Phase phase;
        bool autoUpdate;
        ReleaseInfo pending;
        CancellationTokenSource request;
        readonly DispatcherTimer updateTimer = new DispatcherTimer();
        static readonly TimeSpan Interval = TimeSpan.FromHours(6);
        static readonly TimeSpan Retry = TimeSpan.FromMinutes(30);
        DateTime lastCheck;

        void BindUpdates()
        {
            Part<TextBlock>("BuildLabel").Text = "v" + Upgrade.Current.ToString(3);
            var box = Part<CheckBox>("AutoUpdate");
            box.IsChecked = autoUpdate;
            box.Click += delegate
            {
                bool desired = box.IsChecked == true;
                if (!settings.SetAutoUpdate(desired))
                {
                    box.IsChecked = autoUpdate;
                    phase = Phase.Preferences;
                    UpdateText();
                    return;
                }
                autoUpdate = desired;
                if (!desired)
                {
                    updateTimer.Stop();
                    CancelCheck();
                    pending = null;
                    phase = Phase.Idle;
                    UpdateText();
                }
                else Schedule(TimeSpan.FromSeconds(1));
            };
            Part<Button>("UpdateNow").Click += delegate { CheckForUpdate(pending != null); };
            UpdateText();
        }

        void UpdateText()
        {
            bool installing = phase == Phase.Switching;
            var button = Part<Button>("UpdateNow");
            button.IsEnabled = request == null && !installing;
            button.Content = pending != null && request == null ? T("Установить", "Install") : T("Проверить", "Check now");
            Part<CheckBox>("AutoUpdate").IsEnabled = !installing;
            string message = "";
            switch (phase)
            {
                case Phase.Checking: message = T("Проверяю GitHub…", "Checking GitHub…"); break;
                case Phase.Current:
                    message = T("Установлена последняя версия. Проверено в ", "You’re up to date. Checked at ") +
                        lastCheck.ToString("HH:mm"); break;
                case Phase.Available:
                    message = T("Доступна версия ", "New version available: ") + pending.Tag +
                        (autoUpdate ? T(". Установлю при сворачивании в трей.", ". It will install when minimized to the tray.") : ".");
                    break;
                case Phase.Loading: message = T("Проверяю сборку и скачиваю обновление…", "Verifying the build and downloading the update…"); break;
                case Phase.Switching: message = T("Перезапускаю утилиту…", "Restarting Codex Presence…"); break;
                case Phase.Offline: message = T("Не удалось проверить релиз GitHub. Повтори проверку позже.", "Could not check the GitHub release. Try again later."); break;
                case Phase.Failed: message = T("Обновление не прошло проверку или не запустилось. Текущая версия продолжает работать.", "The update could not be verified or started. The current version is still running."); break;
                case Phase.Blocked: message = T("Для обновления нужна доступная для записи локальная папка. Запусти программу без прав администратора.", "Update from a writable local folder and run the app without administrator privileges."); break;
                case Phase.Unsaved: message = T("Сначала сохрани настройки подключения или скрой активность. Обновление отложено.", "Finish saving your connection settings or hide the activity before updating."); break;
                case Phase.Preferences: message = T("Не удалось сохранить настройку обновлений.", "Could not save your update preference."); break;
            }
            var status = Part<TextBlock>("UpdateStatus");
            status.Text = message;
            // Routine checks stay on the Settings tab. Surface updates and problems on both pages.
            status.Visibility = ShowIf(message.Length != 0 &&
                (settingsOpen || (phase != Phase.Checking && phase != Phase.Current)));
        }

        void CancelCheck()
        {
            var active = request;
            request = null;
            if (active != null) active.Cancel();
        }

        void Schedule(TimeSpan delay)
        {
            updateTimer.Stop();
            if (autoUpdate && !closing)
            {
                updateTimer.Interval = delay;
                updateTimer.Start();
            }
        }

        void StartUpdates()
        {
            updateTimer.Tick += delegate { updateTimer.Stop(); CheckForUpdate(false); };
            Window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (phase == Phase.Switching) e.Cancel = true;
            };
            Schedule(TimeSpan.FromSeconds(10));
        }

        bool CanRestart()
        {
            // Never drop a manually enabled, non-resumable session or unsaved edits.
            bool key, restore;
            string id = settings.Load(out key, out restore);
            if (!saved || id != input.Text.Trim() || key != (useAsset.IsChecked == true) ||
                restore != (resume.IsChecked == true)) return false;
            return sharingId == null ? !restore : (restore && id == sharingId);
        }

        void InstallOnMinimize()
        {
            if (autoUpdate && pending != null && request == null && !closing && phase == Phase.Available)
                Schedule(TimeSpan.FromMilliseconds(450));
        }

        // All network and file operations are isolated from the Discord worker.
        // Automatic checks do not restart an open settings window.
        async void CheckForUpdate(bool installClick)
        {
            if (closing || request != null || phase == Phase.Switching) return;
            updateTimer.Stop();
            var active = new CancellationTokenSource(TimeSpan.FromSeconds(100));
            request = active;
            var token = active.Token;
            var delay = Interval;
            string stage = null;
            var requested = pending;
            pending = null;
            phase = Phase.Checking;
            UpdateText();
            try
            {
                var found = await Task.Run(() => UpdateFeed.Check(Upgrade.Current, token));
                if (request != active || closing) return;
                lastCheck = DateTime.Now;
                settings.CheckedVersion(found == null ? "v" + Upgrade.Current.ToString(3) : found.Tag);
                if (found == null) { phase = Phase.Current; return; }
                pending = found;
                bool manual = installClick && requested != null && requested.Tag == found.Tag &&
                              requested.Digest == found.Digest;
                if (!manual && (!autoUpdate || Window.IsVisible || installClick))
                {
                    phase = Phase.Available;
                    return;
                }
                if (!CanRestart()) { phase = Phase.Unsaved; delay = Retry; return; }
                phase = Phase.Loading;
                UpdateText();
                stage = await Task.Run(() => Upgrade.Stage(found, token));
                if (request != active || closing) return;
                if (!manual && (!autoUpdate || Window.IsVisible)) { phase = Phase.Available; return; }
                if (!CanRestart()) { phase = Phase.Unsaved; delay = Retry; return; }
                token.ThrowIfCancellationRequested();
                phase = Phase.Switching;
                bool show = Window.IsVisible;
                UpdateText();
                Window.IsEnabled = false;
                if (tray != null) tray.ContextMenuStrip.Enabled = false;
                bool success = await Task.Run(() => Upgrade.Apply(stage, found, show));
                if (!success) throw new InvalidDataException("Update startup failed.");
                phase = Phase.Idle;
                Window.Close();
            }
            catch (Exception error)
            {
                if (request != active || closing) return;
                delay = Retry;
                phase = error is UnauthorizedAccessException ? Phase.Blocked :
                    (phase == Phase.Checking ? Phase.Offline : Phase.Failed);
                if (phase == Phase.Failed && !Window.IsVisible && tray != null)
                    tray.ShowBalloonTip(5000, "Codex Presence", T("Обновление отложено. Открой настройки для проверки.", "Update postponed. Open settings to check again."), Forms.ToolTipIcon.Warning);
            }
            finally
            {
                if (stage != null) Upgrade.Discard(stage);
                active.Dispose();
                if (request == active && !closing)
                {
                    request = null;
                    Window.IsEnabled = true;
                    if (tray != null) tray.ContextMenuStrip.Enabled = true;
                    UpdateText();
                    Schedule(delay);
                }
            }
        }
    }
}
