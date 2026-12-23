using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace LocalPresence
{
    internal static class OnlineService
    {
        const string Base = "https://codex-presence-usage.tsushima525252.workers.dev/v1/";
        internal static readonly Uri Heartbeat = new Uri(Base + "live");
        internal const string OwnerFile = "usage-owner.key";

        internal static bool HasKey(string folder)
        {
            try
            {
                var file = new FileInfo(Path.Combine(folder, OwnerFile));
                return file.Exists && file.Length > 0 && file.Length <= 2048 &&
                    (file.Attributes & FileAttributes.ReparsePoint) == 0 &&
                    (file.Directory.Attributes & FileAttributes.ReparsePoint) == 0;
            }
            catch (Exception) { return false; }
        }

        // There is no owner credential in the binary. Only the local Windows
        // user that provisioned the key can unlock it and read the aggregate.
        internal static async Task<int> Read(string folder, CancellationToken token)
        {
            if (!HasKey(folder)) throw new InvalidDataException();
            byte[] data = File.ReadAllBytes(Path.Combine(folder, OwnerFile));
            byte[] plain = ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);
            string credential;
            try { credential = Encoding.ASCII.GetString(plain); }
            finally { Array.Clear(plain, 0, plain.Length); }
            if (!Regex.IsMatch(credential, @"\A[0-9a-f]{64}\z")) throw new InvalidDataException();
            using (var client = new HttpClient(new HttpClientHandler {
                AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
                UseProxy = false, SslProtocols = SslProtocols.Tls12 }))
            using (var request = new HttpRequestMessage(HttpMethod.Get, Base + "online"))
            {
                client.Timeout = TimeSpan.FromSeconds(6);
                client.MaxResponseContentBufferSize = 256;
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
                request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
                using (var reply = await client.SendAsync(request, token).ConfigureAwait(false))
                {
                    if (reply.StatusCode != HttpStatusCode.OK) throw new InvalidDataException();
                    var body = await reply.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var match = Regex.Match(body, @"\A\{""online"":([0-9]{1,9})\}\z");
                    if (!match.Success) throw new InvalidDataException();
                    return Int32.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                }
            }
        }
    }

    internal sealed partial class Panel
    {
        UsageCounter usage;
        bool liveStarted, ownerView, liveOffline;
        int? online;
        DateTime onlineAsOf;
        CancellationTokenSource reading;
        readonly DispatcherTimer liveRefresh = new DispatcherTimer();

        void BindOnline()
        {
            usage = new UsageCounter(settings.Folder, OnlineService.Heartbeat);
            ownerView = usage.Excluded && OnlineService.HasKey(settings.Folder);
            var box = Part<CheckBox>("UsageOptIn");
            box.IsChecked = usage.Enabled;
            box.IsEnabled = !usage.Excluded;
            box.Visibility = ShowIf(!ownerView);
            box.Click += delegate
            {
                bool desired = box.IsChecked == true;
                if (desired)
                {
                    var explanation = T(
                        "Учитывать текущий и будущие сеансы в счётчике онлайн? Выбор сохранится до отключения.\n\nВо время подтверждённого показа в Discord утилита отправляет через Cloudflare случайный номер сеанса примерно раз в 30 секунд. Автор видит только сумму. Cloudflare видит IP подключения.\n\nDiscord ID, переписка и данные проекта не передаются. При выходе или отключении утилита сообщает о завершении сеанса. Без сигнала отметка исчезает через 90 секунд.",
                        "Count current and future sessions until you opt out?\n\nOnly while Discord confirms sharing, the app sends a random session ID via Cloudflare about every 30 seconds. The maintainer sees only the total. Cloudflare sees the connecting IP address.\n\nNo Discord ID, prompts or project data. The app tries to remove the session when you leave or opt out. Without a signal it expires after 90 seconds.");
                    if (MessageBox.Show(Window, explanation, T("Счётчик онлайн", "Online count"),
                        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                    {
                        box.IsChecked = false;
                        return;
                    }
                }
                bool stored = usage.SetEnabled(desired);
                box.IsChecked = usage.Enabled;
                if (worker != null) generation = worker.SetCounting(box.IsChecked == true);
                if (!stored) MessageBox.Show(Window, T(
                    "Не удалось записать выбор. Проверь доступ к папке настроек. При следующем запуске может вернуться прежний выбор.",
                    "Could not save your choice. Check access to the settings folder. Your previous choice may return on restart."), "Codex Presence");
            };
            var badge = Part<Button>("LiveBadge");
            badge.Visibility = Part<Grid>("LiveSummary").Visibility = ShowIf(ownerView);
            badge.Click += delegate { Part<RadioButton>("SettingsTab").IsChecked = true; ReadOnline(); };
            liveRefresh.Interval = TimeSpan.FromSeconds(5);
            liveRefresh.Tick += delegate { ReadOnline(); };
            RenderOnline();
        }

        void RenderOnline()
        {
            if (!ownerView) return;
            var badge = Part<Button>("LiveBadge");
            string count = online.HasValue ? online.Value.ToString(CultureInfo.InvariantCulture) : (liveOffline ? "—" : "…");
            string status = liveOffline ? T("Нет связи", "Unavailable") :
                (online.HasValue ? T("Обновлено в ", "Updated at ") + onlineAsOf.ToString("HH:mm:ss") :
                T("Проверяю…", "Checking…"));
            badge.Content = liveOffline ? T("Нет связи", "Offline") : count + T(" онлайн", " online");
            badge.Foreground = Paint(liveOffline ? "#FFCD83" : "#78EDB4");
            var summary = Part<Grid>("LiveSummary");
            summary.ToolTip = badge.ToolTip = T(
                "Только добровольные сеансы с подтверждением Discord.\nЭта копия исключена. Тайм-аут 90 секунд.",
                "Only opted-in sessions confirmed by Discord.\nThis copy is excluded. Timeout is 90 seconds.");
            Part<TextBlock>("OnlineValue").Text = count;
            Part<TextBlock>("OnlineStamp").Text = T("Без этой копии  ·  ", "Excluding this copy  ·  ") + status;
        }

        void SyncLiveView()
        {
            if (!ownerView || !liveStarted) return;
            if (Window.IsVisible)
            {
                liveRefresh.Start();
                ReadOnline();
            }
            else
            {
                liveRefresh.Stop();
                CancelRead();
                online = null;
                liveOffline = false;
                RenderOnline();
            }
        }

        async void ReadOnline()
        {
            if (!ownerView || closing || !liveStarted || !Window.IsVisible || reading != null) return;
            var active = new CancellationTokenSource();
            reading = active;
            int? value = null;
            try { value = await Task.Run(() => OnlineService.Read(settings.Folder, active.Token)); }
            catch (Exception) { } // An unavailable server must never be shown as zero.
            finally { active.Dispose(); }
            if (reading != active) return;
            reading = null;
            if (closing || !Window.IsVisible) return;
            online = value;
            liveOffline = !value.HasValue;
            if (value.HasValue) onlineAsOf = DateTime.Now;
            RenderOnline();
        }

        void CancelRead()
        {
            var active = reading;
            reading = null;
            if (active != null) active.Cancel();
        }

        void StopOnline()
        {
            liveRefresh.Stop();
            CancelRead();
            usage.Dispose();
        }

        internal void FinishOnline()
        {
            // After WPF exits, give the final leave a short grace period.
            // A missing connection must never hold the application open.
            usage.Dispose();
            try { usage.Completion.Wait(1200); }
            catch (AggregateException) { }
        }
    }
}
