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

    static void CheckFlag(string expected = "on")
    {
        var files = Directory.GetFiles(folder);
        Check(files.Length == 1 && files[0] == flag, "unexpected persistent data");
        var data = File.ReadAllBytes(flag);
        Check(Encoding.ASCII.GetString(data) == expected, "only the exact on/off choice may persist");
    }

    static void Basic()
    {
        var mock = new Mock();
        var first = Counter(mock);
        Check(!first.Enabled && !first.Excluded && !first.HasChoice, "new profile, no consent");
        first.Confirmed();
        first.Pause();
        Check(!Directory.Exists(folder), "no files before a decision");
        mock.Expect(first, "");
        Check(first.SetEnabled(false) && !first.Enabled && first.HasChoice, "explicit off is a decision");
        CheckFlag("off");
        using (var again = Counter(mock))
        {
            Check(again.HasChoice && !again.Enabled, "explicit off survives restart");
            again.Confirmed();
            mock.Expect(again, "");
        }
        mock.Expect(first, "");
        using (var old = File.Open(flag, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var reader = new StreamReader(old))
        {
            Check(first.SetEnabled(true) && first.Enabled && first.HasChoice, "explicit opt-in");
            Check(reader.ReadToEnd() == "off", "replacement must not modify the old file in place");
        }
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
            Check(second.Enabled && second.HasChoice, "consent survives restart");
            second.Confirmed();
            mock.Expect(second, "on,on,leave,on,leave,on");
            Check(mock.Ids[5] != mock.Ids[0], "restart must use an unrelated ID");
            Check(second.SetEnabled(false) && !second.Enabled && second.HasChoice, "opt-out persists off");
            CheckFlag("off");
            now += 90000;
            second.Confirmed();
            mock.Expect(second, "on,on,leave,on,leave,on,leave");
            Check(mock.Ids[5] == mock.Ids[6], "final leave with same ID");
        }
    }

    static void Migration()
    {
        var old = Path.Combine(folder, "usage-client.txt");
        File.Delete(flag);
        foreach (string value in new[] { "on", "off", "" })
        {
            var mock = new Mock();
            File.WriteAllText(old, value, Encoding.ASCII);
            using (var locked = File.Open(old, FileMode.Open, FileAccess.Read, FileShare.None))
            using (var c = Counter(mock))
            {
                Check(!c.HasChoice && !c.Enabled && !File.Exists(flag), "no inherited public reporting");
                c.Confirmed();
                mock.Expect(c, "");
                Check(c.SetEnabled(true) && c.Enabled && c.HasChoice, "public reporting enabled separately");
                c.Confirmed();
                mock.Expect(c, "on");
                Check(c.SetEnabled(false) && c.HasChoice && !c.Enabled, "separate public opt-out");
                mock.Expect(c, "on,leave");
            }
            Check(File.ReadAllText(old) == value, "private counter rollback preference unchanged");
            File.Delete(flag);
        }
        File.Delete(old);
        File.WriteAllBytes(flag, new byte[0]);
        var empty = new Mock();
        using (var c = Counter(empty))
        {
            Check(!c.HasChoice && !c.Enabled, "empty preference has no decision");
            c.Confirmed();
            empty.Expect(c, "");
            Check(c.SetEnabled(true) && c.Enabled, "empty file allows explicit choice");
            Check(c.SetEnabled(false) && !c.Enabled && c.HasChoice, "off after empty file");
        }
    }

    static void Policies()
    {
        string key = Path.Combine(folder, "usage-owner.key");
        string marker = Path.Combine(folder, "usage-excluded.txt");
        foreach (bool withMarker in new[] { false, true })
        {
            File.Delete(flag);
            var mock = new Mock();
            File.WriteAllText(key, "fixture");
            if (withMarker) File.WriteAllText(marker, "fixture");
            using (var locked = File.Open(key, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                using (var c = Counter(mock))
                {
                    Check(!c.Excluded && !c.HasChoice && !c.Enabled, "owner follows normal consent flow");
                    c.Confirmed();
                    mock.Expect(c, "");
                    Check(c.SetEnabled(true) && c.HasChoice && c.Enabled, "owner can participate");
                    c.Confirmed();
                    mock.Expect(c, "on");
                    c.Pause();
                    mock.Expect(c, "on,leave");
                }
                using (var again = Counter(mock))
                {
                    Check(again.Enabled && again.HasChoice, "owner decision survives restart");
                    again.Confirmed();
                    mock.Expect(again, "on,leave,on");
                    Check(again.SetEnabled(false) && !again.Enabled && again.HasChoice, "owner can opt out");
                    mock.Expect(again, "on,leave,on,leave");
                }
            }
            Check(File.ReadAllText(key) == "fixture", "owner key must remain intact");
            File.Delete(key);
            if (withMarker) File.Delete(marker);
        }
        File.WriteAllText(marker, "fixture");
        var excluded = new Mock();
        using (var locked = File.Open(marker, FileMode.Open, FileAccess.Read, FileShare.None))
        using (var c = Counter(excluded))
        {
            Check(c.Excluded && !c.Enabled && !c.SetEnabled(true), "standalone legacy exclusion");
            c.Confirmed();
            excluded.Expect(c, "");
        }
        File.Delete(marker);
        {
            var mock = new Mock();
            using (var c = Counter(mock))
            {
                Check(c.SetEnabled(true), "enable before live exclusion");
                c.Confirmed();
                mock.Expect(c, "on");
                File.WriteAllText(marker, "");
                now += 30000;
                c.Confirmed();
                mock.Expect(c, "on");
                c.Pause();
                Check(c.Excluded && !c.Enabled && c.HasChoice, "marker overrides a valid saved choice");
                Check(c.SetEnabled(false), "legacy exclusion permits revocation");
                mock.Expect(c, "on");
            }
        }
        File.Delete(marker);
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
            Check(!c.Enabled && !c.HasChoice && !c.SetEnabled(true), "malformed flag must fail closed");
            c.Confirmed();
            transport.Expect(c, "");
            Check(c.SetEnabled(false) && c.HasChoice && c.SetEnabled(true), "fresh choice after explicit repair");
            using (var locked = File.Open(flag, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                c.Confirmed();
                transport.Expect(c, "");
                Check(!c.Enabled && !c.HasChoice && !c.SetEnabled(true), "unreadable file blocks consent");
                Check(!c.SetEnabled(false), "a locked file must report a failed save");
            }
            CheckFlag("on");
            Check(!c.Enabled, "failed opt-out still disables the running instance");
            Check(c.SetEnabled(false), "clean fixture");
            CheckFlag("off");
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
        CheckFlag(mode == "dispose" ? "on" : "off");
    }

    static int Main()
    {
        folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "usage-test-" + Guid.NewGuid().ToString("N"));
        flag = Path.Combine(folder, "usage-online.txt");
        try
        {
            Basic();
            Migration();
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
            foreach (var name in new[] { "usage-online.txt", "usage-client.txt", "usage-excluded.txt", "usage-owner.key" })
            {
                string path = Path.Combine(folder, name);
                if (File.Exists(path)) File.Delete(path);
            }
            if (Directory.Exists(folder)) Directory.Delete(folder, false);
        }
    }
}
