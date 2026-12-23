using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using LocalPresence;

// No real transport, timers, account data or application preferences.
internal static class UsageTest
{
    static readonly Uri Url = new Uri("https://usage.invalid/online");
    static string folder, flag;
    static int checks;
    static long now;

    static void Check(bool value, string reason)
    {
        ++checks;
        if (!value) throw new Exception(reason);
    }

    sealed class Mock : HttpMessageHandler
    {
        internal readonly List<string> Ids = new List<string>();
        internal readonly List<string> Calls = new List<string>();
        internal readonly ManualResetEventSlim Started = new ManualResetEventSlim();
        internal readonly ManualResetEventSlim Cancelled = new ManualResetEventSlim();
        internal TaskCompletionSource<bool> Hold;
        internal bool Fail, Invalid;
        internal HttpStatusCode Code = HttpStatusCode.NoContent;
        internal int Busy;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            if (Interlocked.Increment(ref Busy) != 1) Invalid = true;
            try
            {
                var bytes = await req.Content.ReadAsByteArrayAsync();
                var id = Encoding.ASCII.GetString(bytes);
                var path = req.RequestUri.AbsoluteUri;
                if (req.Method != HttpMethod.Post || (path != Url.AbsoluteUri && path != Url.AbsoluteUri + "/leave")
                    || req.Headers.Authorization != null || req.Headers.Contains("Cookie") ||
                    req.Headers.UserAgent.Count != 0 || req.Content.Headers.ContentType.ToString() != "text/plain" ||
                    bytes.Length != 32 || !Regex.IsMatch(id, @"\A[0-9a-f]{32}\z")) Invalid = true;
                Calls.Add(path == Url.AbsoluteUri ? "on" : "leave");
                Ids.Add(id);
                var pending = Hold;
                Hold = null;
                if (pending != null)
                {
                    using (token.Register(() => Cancelled.Set()))
                    {
                        Started.Set();
                        // Deliberately keep the request outstanding after cancellation
                        // to check that leave and the next session remain serialized.
                        await pending.Task.ConfigureAwait(false);
                        token.ThrowIfCancellationRequested();
                    }
                }
                if (Fail) throw new HttpRequestException("offline");
                return new HttpResponseMessage(Code);
            }
            finally { Interlocked.Decrement(ref Busy); }
        }

        internal void Expect(UsageCounter counter, string sequence)
        {
            Check(counter.Completion.Wait(4000), "worker did not finish");
            Check(Busy == 0 && !Invalid, "overlap, payload or headers");
            Check(String.Join(",", Calls) == sequence, "unexpected beacon sequence, expected " + sequence);
        }
    }

    static UsageCounter Counter(Mock mock, Uri target = null)
    {
        return new UsageCounter(folder, target ?? Url, mock, () => Interlocked.Read(ref now));
    }

    static void CheckFlag()
    {
        var files = Directory.GetFiles(folder);
        Check(files.Length == 1 && files[0] == flag, "unexpected persistent data");
        var data = File.ReadAllBytes(flag);
        Check(data.Length == 2 && data[0] == 'o' && data[1] == 'n', "only the literal consent value may persist");
    }

    static void Basic()
    {
        var mock = new Mock();
        var first = Counter(mock);
        Check(!first.Enabled && !first.Excluded, "off by default");
        first.Confirmed();
        first.Pause();
        Check(first.SetEnabled(false) && !Directory.Exists(folder), "off must not create storage");
        mock.Expect(first, "");
        Check(first.SetEnabled(true) && first.Enabled, "explicit opt-in");
        CheckFlag();
        mock.Expect(first, "");
        first.Confirmed();
        mock.Expect(first, "on");
        now = 29999;
        for (int i = 0; i < 80; ++i) first.Confirmed();
        mock.Expect(first, "on");
        now = 30000;
        first.Confirmed();
        mock.Expect(first, "on,on");
        Check(mock.Ids[0] == mock.Ids[1], "stable ID during a sharing session");
        first.Pause();
        first.Pause();
        mock.Expect(first, "on,on,leave");
        Check(first.Enabled && mock.Ids[0] == mock.Ids[2], "pause keeps consent, leave matches the session");
        CheckFlag();
        first.Confirmed();
        mock.Expect(first, "on,on,leave,on");
        Check(mock.Ids[2] != mock.Ids[3], "fresh temporary ID after leave");
        first.Dispose();
        first.Dispose();
        first.Confirmed();
        mock.Expect(first, "on,on,leave,on,leave");
        CheckFlag();

        using (var second = Counter(mock))
        {
            Check(second.Enabled, "consent survives restart");
            second.Confirmed();
            mock.Expect(second, "on,on,leave,on,leave,on");
            Check(mock.Ids[5] != mock.Ids[0], "restart must use an unrelated ID");
            Check(second.SetEnabled(false) && !second.Enabled && !File.Exists(flag), "opt-out removes consent");
            now += 90000;
            second.Confirmed();
            mock.Expect(second, "on,on,leave,on,leave,on,leave");
            Check(mock.Ids[5] == mock.Ids[6], "final leave with same ID");
        }
    }

    static void Policies()
    {
        foreach (var marker in new[] { "usage-owner.key", "usage-excluded.txt" })
        {
            var mock = new Mock();
            var path = Path.Combine(folder, marker);
            File.WriteAllText(path, "fixture");
            using (var locked = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
            using (var c = Counter(mock))
            {
                Check(c.Excluded && !c.Enabled && !c.SetEnabled(true), "excluded owner");
                c.Confirmed();
                mock.Expect(c, "");
            }
            File.Delete(path);
            using (var c = Counter(mock))
            {
                Check(c.SetEnabled(true), "enable before marker");
                c.Confirmed();
                mock.Expect(c, "on");
                File.WriteAllText(path, "");
                now += 30000;
                c.Confirmed();
                c.Pause();
                Check(c.Excluded && !c.Enabled && c.SetEnabled(false), "marker blocks even an existing opt-in");
                mock.Expect(c, "on");
            }
            File.Delete(path);
        }
        foreach (var invalid in new[] { "http://usage.invalid/online", "https://usage.invalid/online?q=1" })
        {
            var mock = new Mock();
            using (var c = Counter(mock, new Uri(invalid)))
            {
                Check(c.Excluded && !c.SetEnabled(true), "invalid endpoint");
                c.Confirmed();
                mock.Expect(c, "");
            }
        }
        File.WriteAllText(flag, "on\n");
        var transport = new Mock();
        using (var c = Counter(transport))
        {
            Check(!c.Enabled && !c.SetEnabled(true), "malformed flag must fail closed");
            c.Confirmed();
            transport.Expect(c, "");
            Check(c.SetEnabled(false) && c.SetEnabled(true), "fresh consent after removing bad file");
            using (var locked = File.Open(flag, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                c.Confirmed();
                transport.Expect(c, "");
                Check(!c.Enabled, "unreadable file");
            }
            Check(c.SetEnabled(false), "clean fixture");
        }
    }

    static void Failure()
    {
        var mock = new Mock { Fail = true };
        using (var c = Counter(mock))
        {
            Check(c.SetEnabled(true), "failure opt-in");
            c.Confirmed();
            mock.Expect(c, "on");
            now += 29999;
            for (int i = 0; i < 100; ++i) c.Confirmed();
            mock.Expect(c, "on");
            mock.Fail = false;
            mock.Code = HttpStatusCode.Found;
            ++now;
            c.Confirmed();
            mock.Expect(c, "on,on");
            c.Confirmed();
            mock.Expect(c, "on,on");
            now += 30000;
            mock.Code = HttpStatusCode.NoContent;
            c.Confirmed();
            mock.Expect(c, "on,on,on");
            Check(c.SetEnabled(false), "failure opt-out");
            mock.Expect(c, "on,on,on,leave");
        }
    }

    static void Interrupted(string mode)
    {
        var hold = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var mock = new Mock { Hold = hold };
        var c = Counter(mock);
        Check(c.SetEnabled(true), "interrupt opt-in");
        c.Confirmed();
        Check(mock.Started.Wait(2500), "start background request");
        for (int i = 0; i < 100; ++i) c.Confirmed();
        if (mode == "disable") Check(c.SetEnabled(false), "in-flight disable");
        else if (mode == "dispose") c.Dispose();
        else { c.Pause(); Check(c.Enabled, "pause retains preference"); }
        c.Confirmed();
        Check(mock.Cancelled.Wait(2500), "in-flight cancellation");
        Check(mock.Calls.Count == 1, "leave must wait for a pending heartbeat");
        hold.SetResult(true);
        mock.Expect(c, mode == "pause" ? "on,leave,on" : "on,leave");
        Check(mock.Ids[0] == mock.Ids[1], "cancelled ID and final leave");
        if (mode == "pause")
        {
            Check(c.SetEnabled(false), "stop resumed session");
            mock.Expect(c, "on,leave,on,leave");
        }
        c.Dispose();
        if (mode == "dispose") { CheckFlag(); File.Delete(flag); }
        Check(!File.Exists(flag), "no file resurrection");
    }

    static int Main()
    {
        folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "usage-test-" + Guid.NewGuid().ToString("N"));
        flag = Path.Combine(folder, "usage-client.txt");
        try
        {
            Basic();
            Policies();
            Failure();
            Interrupted("pause");
            Interrupted("disable");
            Interrupted("dispose");
            Console.WriteLine("OK online counter: {0} checks, offline", checks);
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally
        {
            foreach (var name in new[] { "usage-client.txt", "usage-excluded.txt", "usage-owner.key" })
            {
                string path = Path.Combine(folder, name);
                if (File.Exists(path)) File.Delete(path);
            }
            if (Directory.Exists(folder)) Directory.Delete(folder, false);
        }
    }
}
