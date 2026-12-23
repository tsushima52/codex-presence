using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace LocalPresence
{
    internal sealed class Snapshot
    {
        internal long Started;
        internal Reading Info = new Reading();
        internal string Line;
        internal string Error;
        internal bool Active;
        internal CountSession.Confirmation Confirmed;
        // A dispatcher callback can run after expiry, Hide or a consent change.
        internal bool Countable
        {
            get { return Active && Confirmed != null && Confirmed.Valid(Started, Stopwatch.GetTimestamp()); }
        }
        internal bool Ready { get { return Started > 0 && !String.IsNullOrEmpty(Info.Model); } }
    }

    // Accessed under Worker's gate. The only state shared with queued UI snapshots
    // is a revocable record of a successful Discord reply, with no account data.
    internal sealed class CountSession
    {
        static readonly long Refresh = 60L * Stopwatch.Frequency;
        static readonly long Expiry = 75L * Stopwatch.Frequency;

        internal sealed class Confirmation
        {
            readonly long started;
            internal readonly long Received;
            volatile bool revoked;
            internal Confirmation(long start, long ticks) { started = start; Received = ticks; }
            internal bool Valid(long start, long now)
            {
                return !revoked && start == started && now >= Received && now - Received < Expiry;
            }
            internal void Revoke() { revoked = true; }
        }

        bool enabled;
        Confirmation current;

        internal void Reset()
        {
            if (current != null) current.Revoke();
            current = null;
        }
        internal void Set(bool value)
        {
            Reset();
            enabled = value;
        }
        internal bool NeedsAck(long started, long now)
        {
            return enabled && (current == null || !current.Valid(started, now) || now - current.Received >= Refresh);
        }
        internal int Delay(int normal, long now)
        {
            if (current == null) return normal;
            long remaining = Refresh - (now - current.Received);
            return Math.Min(normal, Math.Max(1, (int)Math.Ceiling(remaining * 1000.0 / Stopwatch.Frequency)));
        }
        internal void Finish(Snapshot state, long now, long? freshAck)
        {
            state.Confirmed = null;
            if (!enabled || !state.Active || !state.Ready || state.Error != null)
            {
                Reset();
                return;
            }
            if (freshAck.HasValue)
            {
                Reset();
                current = new Confirmation(state.Started, freshAck.Value);
            }
            if (current != null && !current.Valid(state.Started, now)) Reset();
            state.Confirmed = current;
        }
    }

    internal static class Format
    {
        internal static long Now { get { return DateTimeOffset.UtcNow.ToUnixTimeSeconds(); } }
        internal static bool ValidId(string id)
        {
            ulong numeric;
            return id != null && Regex.IsMatch(id, @"\A[1-9][0-9]{16,19}\z") &&
                ulong.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out numeric);
        }
        internal static string Line(Reading info)
        {
            if (info.Model == null) return "";
            var parts = new List<string> { info.Model };
            if (info.Effort != null) parts.Add(info.Effort);
            if (info.Speed != null) parts.Add(info.Speed);
            if (info.Week.HasValue) parts.Add("week " + info.Week.Value.ToString(CultureInfo.InvariantCulture) + "%");
            return String.Join(" - ", parts);
        }
        internal static string Timer(long start, long now)
        {
            long elapsed = Math.Max(0, now - start);
            return String.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", elapsed / 3600, (elapsed / 60) % 60, elapsed % 60);
        }
    }

    internal static class Desktop
    {
        internal static long Started()
        {
            // The Store version currently runs ChatGPT.exe with product name Codex.
            // Exclude the CLI, app server and unrelated ChatGPT installations.
            long first = 0;
            foreach (string exe in new[] { "ChatGPT", "Codex" })
            {
                foreach (Process proc in Process.GetProcessesByName(exe))
                using (proc)
                {
                    try
                    {
                        if (proc.SessionId != SessionId || proc.MainWindowHandle == IntPtr.Zero) continue;
                        var module = proc.MainModule;
                        string path = module.FileName;
                        string directory = Path.GetDirectoryName(path);
                        if (String.Equals(Path.GetFileName(directory), "resources", StringComparison.OrdinalIgnoreCase)) continue;
                        if (!String.Equals(module.FileVersionInfo.ProductName, "Codex", StringComparison.OrdinalIgnoreCase)
                            && path.IndexOf(@"\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) < 0
                            && !File.Exists(Path.Combine(directory, "resources", "codex.exe"))) continue;
                        long stamp = new DateTimeOffset(proc.StartTime).ToUnixTimeSeconds();
                        if (first == 0 || stamp < first) first = stamp;
                    }
                    catch (System.ComponentModel.Win32Exception) { }
                    catch (InvalidOperationException) { }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    catch (NotSupportedException) { }
                }
            }
            return first;
        }
        internal static readonly int SessionId = Process.GetCurrentProcess().SessionId;
        internal static readonly int Pid = Process.GetCurrentProcess().Id;
        internal static string Home()
        {
            var home = Environment.GetEnvironmentVariable("CODEX_HOME");
            if (String.IsNullOrWhiteSpace(home) || !Path.IsPathRooted(home) || home.StartsWith(@"\\"))
                home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
            return home;
        }
        internal static Snapshot Capture(Telemetry data)
        {
            var result = new Snapshot { Started = Started() };
            if (result.Started > 0)
            {
                result.Info = data.Read(Format.Now);
                if (result.Info.ActionTime < result.Started) result.Info.Action = ActionKind.Sleeping;
                result.Line = Format.Line(result.Info);
            }
            return result;
        }
    }

    // Older two-line settings contain no consent to resume sharing.
    internal sealed partial class Settings
    {
        internal readonly string Folder;
        readonly string FileName;
        internal Settings() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexLocalPresence")) { }
        internal Settings(string directory) { Folder = directory; FileName = Path.Combine(Folder, "settings.txt"); }
        internal string Load(out bool useKey, out bool resume)
        {
            string id;
            TryLoad(out id, out useKey, out resume);
            return id;
        }
        // A missing file has no consent to revoke. A locked or unreadable file
        // might still contain "resume", so do not claim a successful opt-out.
        bool TryLoad(out string id, out bool useKey, out bool resume)
        {
            id = "";
            useKey = false;
            resume = false;
            try
            {
                if ((File.GetAttributes(Folder) & FileAttributes.ReparsePoint) != 0 ||
                    (File.GetAttributes(FileName) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 ||
                    new FileInfo(FileName).Length >= 100) return false;
                var lines = File.ReadAllLines(FileName);
                if (lines.Length == 0 || !Format.ValidId(lines[0])) return false;
                id = lines[0];
                useKey = lines.Length >= 2 && lines[1] == "codex_logo";
                resume = lines.Length == 3 && (useKey || lines[1] == "url") && lines[2] == "resume";
                return true;
            }
            catch (FileNotFoundException) { return true; }
            catch (DirectoryNotFoundException) { return true; }
            catch (Exception) { return false; }
        }
        internal bool Save(string id, bool key, bool resume)
        {
            if (!Format.ValidId(id)) return false;
            try
            {
                var dir = Directory.CreateDirectory(Folder);
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0 ||
                    (File.Exists(FileName) && (File.GetAttributes(FileName) & FileAttributes.ReparsePoint) != 0)) return false;
                File.WriteAllLines(FileName, new[] { id, key ? "codex_logo" : "url", resume ? "resume" : "manual" }, Encoding.ASCII);
                return true;
            }
            catch (Exception) { return false; }
        }
        internal bool DisableResume()
        {
            bool key, resume;
            string id;
            return TryLoad(out id, out key, out resume) && (!resume || Save(id, key, false));
        }
    }

    internal sealed class Worker : IDisposable
    {
        // This is a fixed PNG at a pinned commit. Only Discord resolves the URL.
        internal const string LogoUrl = "https://raw.githubusercontent.com/inerthel-agi/codex-rpc/3b6eb64ecfb4dea4efc30e79b52091aba272a234/assets/icon.png";
        readonly AutoResetEvent changed = new AutoResetEvent(false);
        readonly object gate = new object();
        readonly CountSession counting = new CountSession();
        readonly Thread thread;
        readonly Action<Snapshot, int> notify;
        string applicationId;
        ActivityMode mode;
        bool useKey, done, preview;
        int version;
        internal Worker(Action<Snapshot, int> onUpdate, bool visible = true)
        {
            notify = onUpdate;
            preview = visible;
            thread = new Thread(Run) { IsBackground = true, Name = "Codex presence" };
            thread.Start();
        }
        internal void Preview(bool visible)
        {
            lock (gate)
            {
                if (done || preview == visible) return;
                preview = visible;
                if (applicationId == null) changed.Set();
            }
        }
        internal int SetCounting(bool enabled)
        {
            lock (gate)
            {
                if (done) return version;
                counting.Set(enabled);
                ++version;
                changed.Set();
                return version;
            }
        }
        internal int Change(string id, bool asset, ActivityMode newMode = ActivityMode.Classic)
        {
            lock (gate)
            {
                if (done) return version;
                // Invalidate even if Hide and Show occur between two worker polls.
                counting.Reset();
                applicationId = id;
                useKey = asset;
                mode = newMode;
                ++version;
                changed.Set();
                return version;
            }
        }
        void Run()
        {
            Telemetry data = null;
            bool tracking = false;
            using (var rpc = new DiscordPipe())
            {
                while (true)
                {
                    int generation;
                    bool localKey, visible;
                    string id;
                    ActivityMode selected;
                    lock (gate)
                    {
                        if (done) return;
                        id = applicationId;
                        selected = mode;
                        localKey = useKey;
                        visible = preview;
                        generation = version;
                    }
                    Snapshot state = new Snapshot();
                    try
                    {
                        if (id == null) rpc.Clear();
                        if (id == null && !visible)
                        {
                            data = null;
                            notify(state, generation);
                            changed.WaitOne();
                            continue;
                        }
                        if (data == null || tracking != (selected != ActivityMode.Classic))
                        {
                            tracking = selected != ActivityMode.Classic;
                            data = new Telemetry(Desktop.Home(), tracking);
                        }
                        state = Desktop.Capture(data);
                        if (state.Started <= 0) data = null;
                        bool forceRefresh;
                        lock (gate)
                        {
                            if (done) return;
                            if (generation != version) continue;
                            forceRefresh = counting.NeedsAck(state.Started, Stopwatch.GetTimestamp());
                        }
                        if (id != null && state.Ready)
                        {
                            try
                            {
                                state.Active = rpc.Publish(id, Desktop.Pid, state.Line, state.Started,
                                    Activity.Image(selected, state.Info.Action, localKey), Activity.Details(selected, state.Info.Action),
                                    delegate
                                    {
                                        lock (gate) { if (done || generation != version) return false; }
                                        return Desktop.Started() == state.Started;
                                    }, forceRefresh);
                            }
                            catch (InvalidOperationException error) { state.Error = error.Message; }
                        }
                        else rpc.Clear();
                    }
                    catch (Exception)
                    {
                        rpc.Clear();
                        state.Error = "Не удалось прочитать данные Codex. Проверю снова автоматически.";
                    }
                    int delay = state.Error != null ? 16000 : (state.Started > 0 ? (tracking ? 5000 : 8000) : 3000);
                    lock (gate)
                    {
                        if (done) return;
                        if (generation != version) continue;
                        long now = Stopwatch.GetTimestamp();
                        counting.Finish(state, now, rpc.FreshAckTicks);
                        delay = counting.Delay(delay, now);
                    }
                    notify(state, generation);
                    changed.WaitOne(delay);
                }
            }
        }
        public void Dispose()
        {
            lock (gate) { done = true; counting.Reset(); changed.Set(); }
            if (thread.Join(900)) changed.Dispose();
        }
    }
}
