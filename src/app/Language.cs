using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace LocalPresence
{
    internal sealed partial class Panel
    {
        // One visual tree keeps the selected tab, focus, edits and animation on a language change.
        void Localize()
        {
            body.Language = System.Windows.Markup.XmlLanguage.GetLanguage(english ? "en-US" : "ru-RU");
            var r = body.Resources;
            r["Activity"] = T("Активность", "Activity");
            r["Settings"] = T("Настройки", "Settings");
            r["Language"] = T("Язык интерфейса", "Interface language");
            r["TimerTip"] = T("Время с запуска Codex", "Time since Codex started");
            r["Actions"] = T("Действия Codex", "Codex actions");
            r["ActionsTip"] = T("Показывать текущее действие вместо Using Codex. Команды, пути и сообщения скрыты.",
                "Show what Codex is doing instead of Using Codex. Commands, paths and messages stay private.");
            r["Animation"] = T("Анимация", "Animation");
            r["AnimationTip"] = T("Анимировать значок при включённых действиях Codex.", "Animate the icon when Codex actions are on.");
            r["SharedIconLabel"] = T("Общий значок Codex", "Shared Codex icon");
            r["SharedIconTip"] = T("Готовое приложение Codex в Discord. Свой Application ID можно выбрать после остановки показа.",
                "Use the built-in Codex app for Discord. Hide your activity to switch to a personal Application ID.");
            r["Placeholder"] = T("Вставь 17–20 цифр из Discord Developer Portal", "Paste 17–20 digits from the Discord Developer Portal");
            r["LockedTip"] = T("Скрой активность для смены ID", "Hide activity to edit the ID");
            r["Steps"] = T("1. Создай приложение Codex через New Application.\n" +
                "2. В General Information скопируй Application ID.\n" +
                "3. В Discord включи «Поделиться моей активностью».\nПароль и токен не нужны.",
                "1. Click New Application and name it Codex.\n" +
                "2. Copy the Application ID from General Information.\n" +
                "3. Enable activity sharing in Discord.\nYou never need a password or token here.");
            r["IconSteps"] = T("Для голосового канала задай App Icon в General Information. Для статичной картинки в карточке скрой активность и выключи анимацию. Загрузи PNG в Rich Presence → Art Assets под именем codex_logo. Сохрани изменения, включи codex_logo ниже и возобнови показ.",
                "For the voice channel icon, set App Icon in General Information. For a static card image, hide your activity and turn off animation. Upload the PNG as codex_logo in Rich Presence → Art Assets. Save, enable codex_logo below and share again.");
            r["SavePng"] = T("Сохранить PNG", "Save PNG");
            r["Asset"] = T("Использовать codex_logo", "Use codex_logo");
            r["AssetTip"] = T("Доступно при выключенной анимации и скрытой активности.", "Available when animation and sharing are off.");
            r["Startup"] = T("Запускать вместе с Codex", "Start with Codex");
            r["StartupTip"] = T("После входа в Windows программа ждёт запуска Codex и открывается в трее.",
                "After Windows sign-in, wait for Codex to open, then start in the tray.");
            r["ResumeSharing"] = T("Возобновлять показ", "Resume sharing");
            r["ResumeTip"] = T("После первого подключения показ будет включаться при запуске. «Скрыть из Discord» выключает автопоказ.",
                "Once connected, share on startup. Hide from Discord turns this off.");
            r["Updates"] = T("Автообновление", "Auto-update");
            r["JoinCount"] = T("Участвовать в счётчике онлайн", "Join the online count");
            r["CountTip"] = T("При показе в Discord раз в 30 секунд отправляется временный ID сеанса. Все видят только сумму. Cloudflare видит IP.",
                "A temporary session ID is sent every 30 seconds while sharing. Everyone sees only the total. Cloudflare sees your IP.");
            r["FiveHourLabel"] = T("Остаток на 5 часов", "5-hour allowance left");
            r["LimitLabel"] = T("Остаток на неделю", "Weekly allowance left");
            r["CountOn"] = T("Оставить включённым", "Keep on");
            r["CountOff"] = T("Отключить", "Turn off");
            r["CountNoticeText"] = T(
                "Всем видно общее число сеансов. При показе в Discord раз в 30 секунд отправляется временный ID сеанса. Cloudflare видит IP. Участие можно отключить в настройках.",
                "Everyone can see the total session count. While Discord confirms sharing, the app sends a temporary session ID every 30 seconds. Cloudflare sees your IP. You can also opt out later in Settings.");
            r["UpdatesTip"] = T("Проверять GitHub при запуске и каждые 6 часов. Обновления устанавливаются в трее.",
                "Check GitHub at startup and every 6 hours. Updates install in the tray.");
            r["CheckUpdates"] = T("Проверить обновления на GitHub", "Check for updates on GitHub");
            r["ToTray"] = T("В трей", "To tray");
            r["Privacy"] = T("Имена проектов, пути и сообщения скрыты", "Project names, paths and messages stay private");
        }
    }

    // Keep language separate: switching UI must never change permission to share.
    internal sealed partial class Settings
    {
        string LanguageFile { get { return Path.Combine(Folder, "language.txt"); } }
        internal bool English
        {
            get
            {
                try
                {
                    var file = new FileInfo(LanguageFile);
                    if (file.Exists && file.Length <= 8 &&
                        (file.Attributes & FileAttributes.ReparsePoint) == 0 &&
                        (file.Directory.Attributes & FileAttributes.ReparsePoint) == 0)
                    {
                        var language = File.ReadAllText(LanguageFile).Trim();
                        if (language == "en" || language == "ru") return language == "en";
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "ru";
            }
        }

        internal bool SaveLanguage(bool english)
        {
            try
            {
                var dir = Directory.CreateDirectory(Folder);
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0 ||
                    (File.Exists(LanguageFile) && (File.GetAttributes(LanguageFile) & FileAttributes.ReparsePoint) != 0)) return false;
                File.WriteAllText(LanguageFile, english ? "en" : "ru", Encoding.ASCII);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }
}
