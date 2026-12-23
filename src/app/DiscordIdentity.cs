using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace LocalPresence
{
    // The official build supplies this client ID. An unconfigured build
    // retains the manual setup flow. RPC never needs a bot token or a secret.
    internal static class DiscordIdentity
    {
        internal static readonly string Bundled = Read();

        static string Read()
        {
            using (var stream = typeof(DiscordIdentity).Assembly.GetManifestResourceStream("DiscordApplicationId.txt"))
            {
                if (stream == null || stream.Length < 17 || stream.Length > 20) return "";
                using (var reader = new StreamReader(stream, Encoding.ASCII, false))
                {
                    var value = reader.ReadToEnd();
                    return Format.ValidId(value) ? value : "";
                }
            }
        }
    }

    internal sealed partial class Settings
    {
        // settings.txt keeps the actual confirmed ID and the original three-line
        // format. Only that file may grant resume. A personal ID with no matching
        // record predates the shared icon and is preserved during migration.
        string PersonalFile { get { return Path.Combine(Folder, "personal-app.txt"); } }

        internal string ReadPersonal(out bool asset)
        {
            asset = false;
            try
            {
                var file = new FileInfo(PersonalFile);
                if (!file.Exists || file.Length > 64 ||
                    ((file.Attributes | file.Directory.Attributes) & FileAttributes.ReparsePoint) != 0) return "";
                var lines = File.ReadAllLines(PersonalFile, Encoding.ASCII);
                if (lines.Length != 2 || !Format.ValidId(lines[0]) ||
                    (lines[1] != "url" && lines[1] != "codex_logo")) return "";
                asset = lines[1] == "codex_logo";
                return lines[0];
            }
            catch (IOException) { return ""; }
            catch (UnauthorizedAccessException) { return ""; }
        }

        bool RememberPersonal(string id, bool asset)
        {
            if (!Format.ValidId(id)) return false;
            bool oldAsset;
            if (ReadPersonal(out oldAsset) == id && oldAsset == asset) return true;
            return WriteConnection(PersonalFile, new[] { id, asset ? "codex_logo" : "url" });
        }

        // Preserve the last working configuration if a replacement fails.
        bool WriteConnection(string path, string[] lines)
        {
            string temp = null;
            try
            {
                if ((Directory.CreateDirectory(Folder).Attributes & FileAttributes.ReparsePoint) != 0) return false;
                bool replace = File.Exists(path);
                if (replace && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return false;
                var name = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                using (var stream = new FileStream(name, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    temp = name;
                    var bytes = Encoding.ASCII.GetBytes(String.Join(Environment.NewLine, lines) + Environment.NewLine);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (replace) File.Replace(temp, path, null);
                else File.Move(temp, path);
                temp = null;
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            finally
            {
                if (temp != null)
                {
                    try { File.Delete(temp); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        internal bool SaveConnected(string bundled, string confirmed, bool asset, bool resume)
        {
            if (!Format.ValidId(confirmed)) return false;
            if (String.IsNullOrEmpty(bundled)) return Save(confirmed, asset, resume);
            if (confirmed == bundled)
            {
                string previous;
                bool key, restore;
                // Do not replace an inaccessible personal ID with the bundled ID.
                if (!TryLoad(out previous, out key, out restore)) return false;
                if (previous != "" && previous != bundled && !RememberPersonal(previous, key)) return false;
                return Save(confirmed, false, resume);
            }
            // A matching saved personal ID distinguishes an explicit choice
            // from an installation being upgraded for the first time.
            return RememberPersonal(confirmed, asset) && Save(confirmed, asset, resume);
        }
    }

    internal sealed partial class Panel
    {
        readonly string bundled;
        CheckBox sharedApp;

        bool Shared { get { return bundled.Length != 0 && sharedApp.IsChecked == true; } }
        internal string EffectiveId { get { return Shared ? bundled : input.Text.Trim(); } }
        bool EffectiveAsset { get { return !Shared && useAsset.IsChecked == true && (bundled.Length == 0 || EffectiveId != bundled); } }

        void BindIdentity(string id, bool key)
        {
            Part<Image>("SharedIcon").Source = Window.Icon;
            sharedApp = Part<CheckBox>("SharedApp");
            bool available = bundled.Length != 0;
            bool personalKey = false;
            string personal = available ? settings.ReadPersonal(out personalKey) : "";
            bool own = Format.ValidId(id) && id != bundled;
            sharedApp.IsChecked = available && !(own && id == personal);
            useAsset.IsChecked = own ? key : personalKey;
            input.Text = own ? id : personal;
            Part<Border>("SharedRow").Visibility = ShowIf(available);
            sharedApp.Click += delegate
            {
                if (sharingId != null) return;
                Guide(false);
                SetIconHelp(false);
                SetPublishButton(false);
                Validate();
            };
        }

        void ShowConnection()
        {
            bool publishing = sharingId != null;
            bool personal = !Shared;
            var panel = Part<StackPanel>("Connection");
            panel.Visibility = ShowIf(settingsOpen || (personal && !publishing && input.Text.Trim() != savedId));
            panel.Margin = settingsOpen ? new Thickness(0) : new Thickness(0, 9, 0, 0);
            Part<StackPanel>("PersonalApp").Visibility = ShowIf(personal);
            Part<StackPanel>("PersonalApp").Margin = new Thickness(0, bundled.Length == 0 ? 0 : 7, 0, 0);
            sharedApp.IsEnabled = !publishing;
            Part<TextBlock>("IdentityHint").Text = publishing ?
                T("Скрой активность, чтобы сменить приложение.", "Hide activity to switch apps.") :
                Shared ? T("Для своего приложения выключи переключатель.", "Turn off to use your own application.") :
                T("Включи, чтобы вернуть значок Codex.", "Turn on to restore the Codex icon.");
            Part<TextBlock>("Locked").Visibility = ShowIf(publishing);
        }

        bool SaveConnected(bool resumeAfterStart)
        {
            if (sharingId == null || sharingId != EffectiveId) return false;
            if (!settings.SaveConnected(bundled, sharingId, EffectiveAsset, resumeAfterStart)) return false;
            savedId = sharingId;
            return true;
        }

        bool SameConnection(string id, bool key)
        {
            if (bundled.Length == 0) return id == EffectiveId && key == (useAsset.IsChecked == true);
            bool personalKey;
            var personal = settings.ReadPersonal(out personalKey);
            bool own = Format.ValidId(id) && id != bundled;
            bool expectedShared = !own || id != personal;
            if (Shared != expectedShared) return false;
            return input.Text.Trim() == (own ? id : personal) && (useAsset.IsChecked == true) == (own ? key : personalKey);
        }
    }
}
