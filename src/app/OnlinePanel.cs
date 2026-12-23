using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Automation;
using System.Windows.Shapes;

namespace LocalPresence
{
    internal static class OnlineService
    {
        const string Base = "https://codex-presence-usage.tsushima525252.workers.dev/v2/";
        internal static readonly Uri Heartbeat = new Uri(Base + "live");

        // Reading the public total never needs a local credential or session ID.
        internal static async Task<int> Read(CancellationToken token)
        {
            using (var client = new HttpClient(new HttpClientHandler {
                AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
                UseProxy = false, SslProtocols = SslProtocols.Tls12 }))
            using (var request = new HttpRequestMessage(HttpMethod.Get, Base + "online"))
            {
                client.Timeout = TimeSpan.FromSeconds(6);
                client.MaxResponseContentBufferSize = 256;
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
        bool liveStarted, liveOffline;
        int noticeSeconds;
        int? online;
        CancellationTokenSource reading;
        readonly DispatcherTimer liveRefresh = new DispatcherTimer();

        void BindOnline()
        {
            usage = new UsageCounter(settings.Folder, OnlineService.Heartbeat);
            // 1.3.1 had a different, private counter. Every upgrade gets the
            // same notice as a new installation before joining the public one.
            bool pending = !usage.Excluded && !usage.HasChoice;
            var box = Part<CheckBox>("UsageOptIn");
            box.IsChecked = pending || usage.Enabled;
            box.IsEnabled = !usage.Excluded;
            box.Click += delegate { SetParticipation(box.IsChecked == true); };
            Part<Border>("CountNotice").Visibility = ShowIf(pending);
            Part<Button>("SkipCount").Click += delegate { SetParticipation(false); };
            Part<Button>("KeepCount").Click += delegate { SetParticipation(true); };
            noticeSeconds = pending ? 15 : 0;
            timer.Tick += delegate { TickNotice(); };
            liveRefresh.Interval = TimeSpan.FromSeconds(5);
            liveRefresh.Tick += delegate { ReadOnline(); };
            RenderOnline();
        }

        // Paused in the tray, behind a different active window or while the
        // disclosure is scrolled out of view. A choice applies immediately.
        void TickNotice()
        {
            if (noticeSeconds <= 0 || !liveStarted || closing || !Window.IsActive ||
                !Window.IsVisible || !Window.IsEnabled || Window.WindowState == WindowState.Minimized) return;
            var notice = Part<Border>("CountNotice");
            if (!notice.IsVisible || notice.ActualHeight <= 0 || notice.IsMouseOver ||
                notice.IsKeyboardFocusWithin) return;
            var scroll = Part<ScrollViewer>("PageScroll");
            double top = notice.TranslatePoint(new Point(), scroll).Y;
            if (top < 0 || top + notice.ActualHeight > scroll.ViewportHeight + 1) return;
            AdvanceNotice();
        }

        void AdvanceNotice()
        {
            if (noticeSeconds <= 0) return;
            if (--noticeSeconds == 0) SetParticipation(true);
            else RenderCountdown();
        }

        void RenderCountdown()
        {
            if (noticeSeconds <= 0) return;
            Part<TextBlock>("CountTitle").Text = T("Счётчик онлайн включится через ", "Online count starts in ") +
                noticeSeconds.ToString(CultureInfo.InvariantCulture) + T(" с", "s");
        }

        void SetParticipation(bool desired)
        {
            noticeSeconds = 0;
            Part<Border>("CountNotice").Visibility = Visibility.Collapsed;
            bool stored = usage.SetEnabled(desired);
            bool enabled = usage.Enabled;
            Part<CheckBox>("UsageOptIn").IsChecked = enabled;
            if (worker != null) generation = worker.SetCounting(enabled);
            if (!stored) MessageBox.Show(Window, T(
                "Не удалось записать выбор. Проверь доступ к папке настроек. При следующем запуске может вернуться прежний выбор.",
                "Could not save your choice. Check access to the settings folder. Your previous choice may return on restart."), "Codex Presence");
        }

        void RenderOnline()
        {
            RenderCountdown();
            var value = Part<TextBlock>("OnlineValue");
            string count = online.HasValue ? online.Value.ToString(CultureInfo.InvariantCulture) : (liveOffline ? "—" : "…");
            string status = online.HasValue ? T("Сеансов онлайн — ", "Online sessions — ") + count :
                (liveOffline ? T("Счётчик недоступен", "Online count unavailable") : T("Проверяю онлайн", "Checking online count"));
            AutomationProperties.SetName(value, status);
            var brush = Paint(online.HasValue ? "#52E59A" : "#949BB1");
            Part<Ellipse>("LiveDot").Fill = Part<Ellipse>("LiveHalo").Fill = brush;
            value.Foreground = Paint(online.HasValue ? "#BCF6D6" : "#A3A9BF");
            if (value.Text != count)
            {
                value.Text = count;
                RevealNumber(value);
            }
        }

        void SyncLiveView()
        {
            if (!liveStarted) return;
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
            if (closing || !liveStarted || !Window.IsVisible || reading != null) return;
            var active = new CancellationTokenSource();
            reading = active;
            int? value = null;
            try { value = await Task.Run(() => OnlineService.Read(active.Token)); }
            catch (Exception) { } // An unavailable server must never be shown as zero.
            finally { active.Dispose(); }
            if (reading != active) return;
            reading = null;
            if (closing || !Window.IsVisible) return;
            online = value;
            liveOffline = !value.HasValue;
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
