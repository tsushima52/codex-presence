using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LocalPresence
{
    internal sealed class Reading
    {
        internal string Model, Effort, Speed;
        internal int? Week;
        internal long LimitTime, ResetAt;
        internal int? FiveHours;
        internal long FiveHourTime, FiveHourResetAt;
        internal ActionKind Action;
        internal long ActionTime;
    }

    // The only retained session data are allowlisted labels, numeric usage and file cursors.
    internal sealed class Telemetry
    {
        const int Head = 256 * 1024, Tail = 1024 * 1024, Budget = 12 * Tail;
        const int WeekMinutes = 10080, FiveHourMinutes = 300;
        const long WeekSeconds = WeekMinutes * 60L;
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        static readonly Regex ConfigKey = new Regex(
            @"^\s*(model|model_reasoning_effort|service_tier)\s*=\s*(['""])([a-zA-Z0-9._-]{1,48})\2\s*(?:#.*)?$",
            RegexOptions.CultureInvariant);
        static readonly Regex ModelName = new Regex(
            @"\Agpt-(?:[4-9]|1[0-9])(?:\.[0-9]{1,2}|o)?(?:-(?:astra|sol|luna|codex|mini|nano|max|pro|spark|turbo)){0,2}\z",
            RegexOptions.CultureInvariant);
        readonly string home;
        readonly bool trackActions;
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = Head, RecursionLimit = 32 };
        readonly Dictionary<string, Cursor> cache = new Dictionary<string, Cursor>(StringComparer.OrdinalIgnoreCase);

        struct Allowance
        {
            public long Ticks, Reset;
            public int? Remaining;

            public bool Active(long floor, long now)
            {
                return Ticks >= floor && Remaining.HasValue && Reset > now;
            }
        }

        sealed class Cursor
        {
            public long Created, Size, Modified, Next, TurnTicks;
            public bool Desktop, Main;
            public string Model, Effort, Speed;
            public Allowance Weekly, Five;
            public readonly ActivityTracker Activity = new ActivityTracker();
        }

        internal Telemetry(string home, bool trackActions = false)
        {
            this.home = home;
            this.trackActions = trackActions;
        }

        static string Model(string raw)
        {
            if (String.IsNullOrEmpty(raw) || raw.Length > 40) return null;
            string value = raw.ToLowerInvariant();
            if (!ModelName.IsMatch(value)) return null;
            string[] parts = value.Split('-');
            parts[0] = "GPT";
            for (int i = 2; i < parts.Length; ++i)
                parts[i] = Char.ToUpperInvariant(parts[i][0]) + parts[i].Substring(1);
            return String.Join("-", parts);
        }

        static string Effort(string raw)
        {
            switch ((raw ?? "").ToLowerInvariant())
            {
                case "none": return "None";
                case "minimal": return "Minimal";
                case "low": return "Low";
                case "medium": return "Medium";
                case "high": return "High";
                case "xhigh": case "extra-high": case "extra_high": return "Extra High";
                case "max": return "Max";
                case "ultra": return "Ultra";
                default: return null;
            }
        }

        static string Speed(string raw)
        {
            switch ((raw ?? "").ToLowerInvariant())
            {
                case "priority": case "fast": return "Fast";
                case "standard": case "default": return "Standard";
                default: return null;
            }
        }

        static bool Regular(FileSystemInfo item)
        {
            return item.Exists && (item.Attributes & FileAttributes.ReparsePoint) == 0;
        }

        static FileStream Open(FileInfo file)
        {
            return new FileStream(file.FullName, FileMode.Open, FileAccess.Read,
                                  FileShare.ReadWrite | FileShare.Delete);
        }

        long ReadDefaults(Reading result)
        {
            var file = new FileInfo(Path.Combine(home, "config.toml"));
            if (!Regular(file)) return 0;
            using (var stream = Open(file))
            {
                byte[] bytes = new byte[65536];
                int n = stream.Read(bytes, 0, bytes.Length);
                string text = Encoding.UTF8.GetString(bytes, 0, n).TrimStart('\uFEFF');
                foreach (string line in text.Split('\n'))
                {
                    if (line.TrimStart().StartsWith("[", StringComparison.Ordinal)) break;
                    Match m = ConfigKey.Match(line);
                    if (!m.Success) continue;
                    string value = m.Groups[3].Value;
                    switch (m.Groups[1].Value)
                    {
                        case "model": result.Model = Model(value); break;
                        case "model_reasoning_effort": result.Effort = Effort(value); break;
                        case "service_tier": result.Speed = Speed(value); break;
                    }
                }
            }
            return file.LastWriteTimeUtc.Ticks;
        }

        // A resumed conversation stays in the folder of its creation date.
        // Periodically check older file metadata, without parsing old conversations.
        long nextIndex;
        readonly List<string> resumed = new List<string>();
        static IEnumerable<DirectoryInfo> ByDate(DirectoryInfo parent, string pattern, int limit)
        {
            return parent.EnumerateDirectories().Where(d => Regex.IsMatch(d.Name, pattern) && Regular(d))
                .OrderByDescending(d => d.Name, StringComparer.Ordinal).Take(limit);
        }
        void FindResumed(DirectoryInfo root, DateTime utc)
        {
            nextIndex = utc.AddMinutes(2).Ticks;
            resumed.Clear();
            int budget = 5000;
            DateTime oldest = utc.AddDays(-7);
            try
            {
                foreach (var year in ByDate(root, @"^[0-9]{4}$", 3))
                foreach (var month in ByDate(year, @"^[0-9]{2}$", 12))
                foreach (var day in ByDate(month, @"^[0-9]{2}$", 31))
                {
                    if (String.CompareOrdinal(year.Name + month.Name + day.Name,
                            utc.AddDays(-8).ToString("yyyyMMdd", CultureInfo.InvariantCulture)) >= 0) continue;
                    foreach (var f in day.EnumerateFiles("rollout-*.jsonl"))
                    {
                        if (--budget < 0) return;
                        if (Regular(f) && f.LastWriteTimeUtc >= oldest) resumed.Add(f.FullName);
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // Never order by modification time alone. Windows may defer it for an open log.
        List<FileInfo> Recent(DateTime utc)
        {
            var files = new List<FileInfo>();
            var root = new DirectoryInfo(Path.Combine(home, "sessions"));
            if (!Regular(root)) return files;
            for (int i = -1; i <= 8; ++i)
            {
                try
                {
                    var folder = root;
                    foreach (string part in utc.AddDays(-i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture).Split('-'))
                    {
                        folder = new DirectoryInfo(Path.Combine(folder.FullName, part));
                        if (!Regular(folder)) { folder = null; break; }
                    }
                    if (folder != null)
                        files.AddRange(folder.EnumerateFiles("rollout-*.jsonl").Where(Regular));
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            if (utc.Ticks >= nextIndex) FindResumed(root, utc);
            files.AddRange(resumed.Select(path => new FileInfo(path)).Where(Regular));
            return files.OrderByDescending(f => f.LastWriteTimeUtc).Take(48).ToList();
        }

        static object Get(Dictionary<string, object> obj, string key)
        {
            object value;
            return obj != null && obj.TryGetValue(key, out value) ? value : null;
        }

        static decimal Number(object value)
        {
            if (value is int || value is long || value is decimal) return Convert.ToDecimal(value);
            if (value is double && (double)value >= 0 && (double)value < 1E12) return (decimal)(double)value;
            return -1;
        }

        static Allowance ParseAllowance(Dictionary<string, object> window, long ticks, long stamp, int minutes)
        {
            // A recognized but invalid window masks an earlier reading of that
            // duration only. The five-minute clock tolerance matches weekly usage.
            var value = new Allowance { Ticks = ticks };
            decimal used = Number(Get(window, "used_percent"));
            decimal reset = Number(Get(window, "resets_at"));
            if (used < 0 || used > 100 || reset <= stamp || reset > stamp + minutes * 60L + 300 ||
                Decimal.Truncate(reset) != reset) return value;
            value.Reset = (long)reset;
            value.Remaining = (int)Math.Round(100m - used, MidpointRounding.AwayFromZero);
            return value;
        }

        void Observe(Cursor c, string line, bool first, long now)
        {
            if (!first)
            {
                if (!c.Desktop) return;
                bool metrics = line.IndexOf("turn_context", StringComparison.Ordinal) >= 0 ||
                               line.IndexOf("rate_limits", StringComparison.Ordinal) >= 0;
                if (!metrics && (!trackActions || !c.Main ||
                    (line.IndexOf("event_msg", StringComparison.Ordinal) < 0 &&
                     line.IndexOf("response_item", StringComparison.Ordinal) < 0))) return;
            }
            var obj = json.DeserializeObject(line) as Dictionary<string, object>;
            string type = Get(obj, "type") as string;
            var p = Get(obj, "payload") as Dictionary<string, object>;
            if (p == null) return;
            if (first)
            {
                // Forked sessions can contain a *second*, inherited user session_meta.
                c.Desktop = type == "session_meta" && Get(p, "originator") as string == "Codex Desktop";
                object src = Get(p, "source");
                object thread = Get(p, "thread_source");
                c.Main = c.Desktop && (thread == null || thread as string == "user") &&
                         (src == null || (src is string && (string)src != "subagent"));
                return;
            }
            DateTimeOffset time;
            if (!DateTimeOffset.TryParse(Get(obj, "timestamp") as string, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out time)) return;
            long ticks = time.UtcDateTime.Ticks;
            long stamp = (ticks - Epoch.Ticks) / TimeSpan.TicksPerSecond;
            if (stamp > now + 5 || stamp < now - WeekSeconds) return;
            if (trackActions && c.Main && stamp >= now - 180)
                c.Activity.Observe(ticks, type, p);
            if (type == "turn_context" && c.Main && ticks >= c.TurnTicks)
            {
                c.TurnTicks = ticks;
                c.Model = Model(Get(p, "model") as string);
                c.Effort = Effort(Get(p, "effort") as string);
                c.Speed = Speed(Get(p, "service_tier") as string);
            }
            if (type != "event_msg" || Get(p, "type") as string != "token_count") return;
            var limits = Get(p, "rate_limits") as Dictionary<string, object>;
            if (Get(limits, "limit_id") as string != "codex") return;
            var weekly = new Allowance();
            var five = new Allowance();
            var primary = Get(limits, "primary");
            var secondary = Get(limits, "secondary");
            foreach (var slot in new[] { primary, secondary })
            {
                var window = slot as Dictionary<string, object>;
                decimal minutes = Number(Get(window, "window_minutes"));
                if (minutes == WeekMinutes && weekly.Ticks == 0)
                    weekly = ParseAllowance(window, ticks, stamp, WeekMinutes);
                else if (minutes == FiveHourMinutes && five.Ticks == 0)
                    five = ParseAllowance(window, ticks, stamp, FiveHourMinutes);
            }
            if (weekly.Ticks != 0 && ticks >= c.Weekly.Ticks) c.Weekly = weekly;
            if (five.Ticks != 0 && ticks >= c.Five.Ticks) c.Five = five;
            // A weekly-only account must not inherit a five-hour percentage
            // from an older session. A five-hour-only event leaves the week alone.
            if (weekly.Remaining.HasValue && five.Ticks == 0 && ticks > c.Five.Ticks)
                c.Five = new Allowance { Ticks = ticks };
        }

        // Read a bounded region. A partial trailing record is retried when the file grows.
        long Region(FileStream stream, Cursor c, long start, int count, bool skipFragment, byte[] bytes, long now)
        {
            stream.Position = start;
            int n = 0;
            while (n < count)
            {
                int take = stream.Read(bytes, n, count - n);
                if (take == 0) break;
                n += take;
            }
            int pos = 0;
            while (pos < n)
            {
                int end = Array.IndexOf(bytes, (byte)10, pos, n - pos);
                bool partial = end < 0;
                if (partial) end = n;
                if (!skipFragment && end > pos && end - pos <= Head)
                {
                    try
                    {
                        string line = Encoding.UTF8.GetString(bytes, pos, end - pos);
                        Observe(c, line.TrimStart('\uFEFF'), start + pos == 0, now);
                    }
                    catch (RegexMatchTimeoutException) { }
                    catch (ArgumentException) { }
                    catch (InvalidOperationException) { }
                    catch (FormatException) { }
                    catch (OverflowException) { }
                }
                skipFragment = false;
                if (partial) break;
                pos = end + 1;
            }
            return start + pos;
        }

        void Scan(FileInfo file, long now, ref int budget, ref byte[] buffer)
        {
            using (var stream = Open(file))
            {
                // Directory enumeration on Windows can cache both the time and the
                // length while another process keeps its append handle open.
                long size = stream.Length, created = file.CreationTimeUtc.Ticks, modified = file.LastWriteTimeUtc.Ticks;
                Cursor c;
                if (!cache.TryGetValue(file.FullName, out c) || c.Created != created || size < c.Size ||
                    (size == c.Size && modified != c.Modified))
                    c = new Cursor { Created = created };
                else if (size == c.Size) return;
                long delta = size - c.Next;
                int needed = (int)Math.Min(Tail, delta) + (delta > Tail && c.Next == 0 ? Head : 0);
                if (needed > budget) return;
                budget -= needed;
                if (buffer == null) buffer = new byte[Tail];
                if (delta > Tail && c.Next == 0) Region(stream, c, 0, Head, false, buffer, now);
                long offset = Math.Max(c.Next, size - Tail);
                c.Next = Region(stream, c, offset, (int)(size - offset), offset > c.Next, buffer, now);
                c.Size = size;
                c.Modified = modified;
                cache[file.FullName] = c;
            }
        }

        internal Reading Read(long nowUnix)
        {
            var result = new Reading();
            if (!Regular(new DirectoryInfo(home))) return result;
            long config = 0;
            try { config = ReadDefaults(result); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            var files = Recent(Epoch.AddSeconds(nowUnix));
            var current = new HashSet<string>(files.Select(f => f.FullName), StringComparer.OrdinalIgnoreCase);
            foreach (string key in cache.Keys.Where(k => !current.Contains(k)).ToList()) cache.Remove(key);
            int budget = Budget;
            byte[] buffer = null;
            foreach (FileInfo f in files)
            {
                try { Scan(f, nowUnix, ref budget, ref buffer); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            if (buffer != null) Array.Clear(buffer, 0, buffer.Length);
            long floor = Epoch.AddSeconds(nowUnix - WeekSeconds).Ticks;
            Cursor turn = cache.Values.Where(c => c.Main && c.TurnTicks >= floor)
                                      .OrderByDescending(c => c.TurnTicks).FirstOrDefault();
            if (turn != null)
            {
                bool preferTurn = turn.TurnTicks >= config;
                if (preferTurn || result.Model == null) result.Model = turn.Model ?? result.Model;
                if (preferTurn || result.Effort == null) result.Effort = turn.Effort ?? result.Effort;
                if (preferTurn || result.Speed == null) result.Speed = turn.Speed ?? result.Speed;
            }
            if (result.Speed == null && result.Model != null) result.Speed = "Standard";
            if (trackActions)
            {
                long now = Epoch.AddSeconds(nowUnix).Ticks;
                // A background chat finishing must not hide another ongoing task.
                var recent = cache.Values.Where(c => c.Main && c.Activity.Last > 0)
                    .OrderByDescending(c => c.Activity.InProgress(now))
                    .ThenByDescending(c => c.Activity.Last).FirstOrDefault();
                if (recent != null)
                {
                    result.Action = recent.Activity.At(now);
                    result.ActionTime = (recent.Activity.Last - Epoch.Ticks) / TimeSpan.TicksPerSecond;
                }
            }
            // Choose the latest observations before testing expiry. Filtering
            // first could resurrect an older window with a later reset time.
            var weekly = new Allowance();
            var five = new Allowance();
            foreach (var c in cache.Values)
            {
                if (!c.Desktop) continue;
                if (c.Weekly.Ticks > weekly.Ticks) weekly = c.Weekly;
                if (c.Five.Ticks > five.Ticks ||
                    (c.Five.Ticks == five.Ticks && c.Five.Remaining.HasValue)) five = c.Five;
            }
            if (weekly.Active(floor, nowUnix))
            {
                result.Week = weekly.Remaining;
                result.LimitTime = (weekly.Ticks - Epoch.Ticks) / TimeSpan.TicksPerSecond;
                result.ResetAt = weekly.Reset;
            }
            if (five.Active(floor, nowUnix))
            {
                result.FiveHours = five.Remaining;
                result.FiveHourTime = (five.Ticks - Epoch.Ticks) / TimeSpan.TicksPerSecond;
                result.FiveHourResetAt = five.Reset;
            }
            return result;
        }
    }
}
