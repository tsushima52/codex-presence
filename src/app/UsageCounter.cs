using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LocalPresence
{
    // Opt-in presence beacon. The only persisted value is "on". No identifiers
    // are read from Windows, Discord or Codex, and no activity text is accepted.
    internal sealed class UsageCounter : IDisposable
    {
        const long Interval = 30000;
        readonly string folder, file;
        readonly Uri endpoint, leaveEndpoint;
        readonly HttpMessageHandler transport;
        readonly Func<long> milliseconds;
        readonly object gate = new object();
        readonly object preferences = new object();

        // One serial worker keeps a late leave from overtaking a resumed session.
        bool enabled, closed, visible, requested, leaveRequested, mayBeOnline, running;
        int generation;
        long next;
        string id;
        CancellationTokenSource sending;
        Task work = Task.FromResult(0);

        internal UsageCounter(string folder, Uri endpoint) : this(folder, endpoint, null, null) { }

        // Test handlers are caller-owned. The clock measures elapsed milliseconds.
        internal UsageCounter(string folder, Uri endpoint, HttpMessageHandler handler, Func<long> clock)
        {
            transport = handler;
            var watch = Stopwatch.StartNew();
            milliseconds = clock ?? (() => watch.ElapsedMilliseconds);
            try
            {
                if (String.IsNullOrWhiteSpace(folder) || !Path.IsPathRooted(folder) ||
                    folder.StartsWith(@"\\", StringComparison.Ordinal) ||
                    Path.GetPathRoot(folder).Length != 3) return;
                string path = Path.GetFullPath(folder);
                if (path.Length <= 3 || path.StartsWith(@"\\", StringComparison.Ordinal)) return;
                this.folder = path;
                file = Path.Combine(path, "usage-client.txt");
                if (endpoint == null || !endpoint.IsAbsoluteUri || endpoint.Scheme != Uri.UriSchemeHttps ||
                    endpoint.UserInfo.Length != 0 || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0)
                    return;
                this.endpoint = endpoint;
                leaveEndpoint = new Uri(endpoint.AbsoluteUri.TrimEnd('/') + "/leave");
                enabled = HasConsent();
            }
            catch (Exception) { enabled = false; }
        }

        static FileAttributes? Attributes(string path)
        {
            // File.Exists can mistake access denied for a missing exclusion marker.
            try { return File.GetAttributes(path); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        static bool FolderExists(DirectoryInfo dir)
        {
            if (dir.Parent != null && !FolderExists(dir.Parent)) return false;
            var attr = Attributes(dir.FullName);
            if (!attr.HasValue) return false;
            if ((attr.Value & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new IOException();
            return true;
        }

        internal bool Excluded
        {
            get
            {
                try
                {
                    if (folder == null || endpoint == null || leaveEndpoint == null) return true;
                    return FolderExists(new DirectoryInfo(folder)) &&
                        (Attributes(Path.Combine(folder, "usage-excluded.txt")).HasValue ||
                         Attributes(Path.Combine(folder, "usage-owner.key")).HasValue);
                }
                catch (Exception) { return true; }
            }
        }

        bool HasFile()
        {
            var attr = Attributes(file);
            if (!attr.HasValue) return false;
            if ((attr.Value & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new IOException();
            return true;
        }

        bool HasConsent()
        {
            try
            {
                if (Excluded || !HasFile()) return false;
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                    return stream.Length == 2 && stream.ReadByte() == 'o' && stream.ReadByte() == 'n';
            }
            catch (Exception) { return false; }
        }

        bool OptIn()
        {
            if (Excluded) return false;
            Directory.CreateDirectory(folder);
            if (Excluded) return false;
            if (HasFile()) return HasConsent();
            var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            bool created = false;
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    stream.WriteByte((byte)'o');
                    stream.WriteByte((byte)'n');
                    stream.Flush(true);
                }
                if (Excluded) return false;
                File.Move(temp, file);
                created = false;
                return HasConsent();
            }
            finally
            {
                if (created && FolderExists(new DirectoryInfo(folder))) File.Delete(temp);
            }
        }

        internal bool Enabled
        {
            get
            {
                lock (gate) { if (closed || !enabled) return false; }
                return HasConsent();
            }
        }

        // Allows deterministic offline tests to await all pending requests.
        internal Task Completion { get { lock (gate) return work; } }

        internal bool SetEnabled(bool enable)
        {
            lock (preferences)
            {
                lock (gate)
                {
                    if (closed || folder == null) return false;
                    if (!enable) { enabled = false; PauseLocked(); }
                }
                try
                {
                    if (!enable)
                    {
                        if (FolderExists(new DirectoryInfo(folder)) && HasFile()) File.Delete(file);
                        return true;
                    }
                    if (!OptIn()) return false;
                    lock (gate) { if (closed) return false; enabled = true; }
                    return true;
                }
                catch (Exception) { return false; }
            }
        }

        // This is the only source of new heartbeats. No timer can extend a
        // session if Discord stops acknowledging activity or the app goes idle.
        internal void Confirmed()
        {
            lock (gate)
            {
                if (!enabled || closed || requested || (visible && milliseconds() < next)) return;
                visible = true;
                requested = true;
                Schedule();
            }
        }

        void Schedule()
        {
            if (running) return;
            running = true;
            work = Task.Run((Func<Task>)Drain);
        }

        internal void Pause()
        {
            lock (gate) { if (!closed) PauseLocked(); }
        }

        void PauseLocked()
        {
            if (!visible && !requested && !mayBeOnline) return;
            ++generation;
            visible = requested = false;
            if (mayBeOnline)
            {
                mayBeOnline = false;
                leaveRequested = true;
                Schedule();
            }
            // Cancellation callbacks are allowed to block. Keep them off the UI.
            var pending = sending;
            if (pending != null) ThreadPool.QueueUserWorkItem(delegate
            {
                try { pending.Cancel(); }
                catch (Exception) { }
            });
        }

        static string NewId()
        {
            var bytes = new byte[16];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        }

        async Task Drain()
        {
            for (;;)
            {
                bool leave;
                int epoch;
                lock (gate)
                {
                    leave = leaveRequested;
                    if (leave) leaveRequested = false;
                    else if (requested)
                    {
                        requested = false;
                        next = milliseconds() + Interval;
                    }
                    else { running = false; return; }
                    epoch = generation;
                }

                try
                {
                    if (!leave && !HasConsent()) continue;
                    using (var source = new CancellationTokenSource())
                    {
                        if (!leave)
                        {
                            lock (gate)
                            {
                                if (closed || !enabled || !visible || generation != epoch) continue;
                                if (id == null) id = NewId();
                                sending = source;
                            }
                        }
                        try { await Post(leave, epoch, source.Token).ConfigureAwait(false); }
                        finally
                        {
                            // Drain is serial. Always finish the leave with the
                            // previous ID before generating a new session ID.
                            lock (gate)
                            {
                                if (leave) id = null;
                                else sending = null;
                            }
                        }
                    }
                }
                catch (Exception) { } // No retries before the next confirmed interval.
            }
        }

        async Task Post(bool leave, int epoch, CancellationToken token)
        {
            var handler = transport ?? new HttpClientHandler {
                AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
                UseProxy = false, PreAuthenticate = false, SslProtocols = SslProtocols.Tls12,
                AutomaticDecompression = DecompressionMethods.None
            };
            using (var client = new HttpClient(handler, transport == null))
            using (var body = new ByteArrayContent(Encoding.ASCII.GetBytes(id)))
            using (var message = new HttpRequestMessage(HttpMethod.Post, leave ? leaveEndpoint : endpoint))
            {
                client.Timeout = TimeSpan.FromSeconds(leave ? 3 : 8);
                body.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
                message.Content = body;
                // The final leave is allowed after opt-out. Exclusion markers
                // override both kinds of requests, including a queued leave.
                if (leave ? Excluded : !HasConsent()) return;
                if (!leave)
                {
                    lock (gate)
                    {
                        // Pause, opt-out or a new session may have occurred while
                        // the handler was initializing. Discard a stale request.
                        if (closed || !enabled || !visible || generation != epoch) return;
                        mayBeOnline = true;
                        next = milliseconds() + Interval;
                    }
                }
                token.ThrowIfCancellationRequested();
                using (await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, token)
                                   .ConfigureAwait(false)) { }
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (closed) return;
                closed = true;
                PauseLocked();
            }
        }
    }
}
