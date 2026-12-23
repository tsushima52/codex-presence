using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace LocalPresence
{
    // Publish, Clear and Dispose are called by a single worker. Each connection
    // owns a separate reader, so a late reply cannot affect a new connection.
    internal sealed class DiscordPipe : IDisposable
    {
        private const string NoClient = "Откройте Discord на этом компьютере.";
        private const string Lost = "Соединение с Discord прервано.";
        private const string TimeoutText = "Discord не ответил вовремя.";
        private const string BadId = "Discord не принял ID приложения.";
        private const string Rejected = "Discord отклонил запрос активности.";
        private const string Protocol = "Некорректный ответ Discord.";
        private const string RateLimit = "Discord просит подождать перед повтором.";

        // Only locally defined messages reach the UI. Never echo server data.
        private sealed class Fault : Exception
        {
            internal Fault(string message) : base(message) { }
        }

        private readonly string prefix;
        private Session current;
        private string currentId, lastState, lastImage, lastDetails;
        private long lastStart;
        private int lastPid;
        private bool disposed;
        // A cache hit is an active presence, but it is not a new SET_ACTIVITY acknowledgement.
        internal long? FreshAckTicks { get; private set; }

        internal DiscordPipe() : this("discord-ipc-") { }

        internal DiscordPipe(string testPrefix)
        {
            if (string.IsNullOrWhiteSpace(testPrefix) ||
                testPrefix.IndexOfAny(new[] { '\\', '/', ':', '\0' }) >= 0)
                throw new ArgumentException("Некорректное имя локального канала.");
            prefix = testPrefix;
        }

        internal void Publish(string appId, int pid, string state, long startedUnix, string image)
        {
            Publish(appId, pid, state, startedUnix, image, () => true);
        }

        internal bool Publish(string appId, int pid, string state, long startedUnix, string image, Func<bool> allowed)
        {
            return Publish(appId, pid, state, startedUnix, image, "Using Codex", allowed);
        }

        internal bool Publish(string appId, int pid, string state, long startedUnix, string image,
                              string details, Func<bool> allowed, bool forceRefresh = false)
        {
            FreshAckTicks = null;
            try
            {
                if (disposed) throw new Fault("Клиент активности закрыт.");
                if (allowed == null || !allowed()) { Clear(); return false; }
                if (current != null && (currentId != appId || !current.Alive)) Clear();
                ulong value;
                if (!ulong.TryParse(appId, NumberStyles.None, CultureInfo.InvariantCulture, out value)
                    || value == 0 || appId.Length > 20) throw new Fault(BadId);
                if (pid <= 0) throw new Fault("Не найден процесс Codex.");
                if (current == null)
                {
                    current = Connect(appId);
                    currentId = appId;
                }
                if (lastPid != 0 && lastPid != pid)
                {
                    current.Activity(lastPid, null, 450);
                    lastPid = 0;
                }
                // READY and the previous PID's clear may both take time. Recheck
                // consent before any nonempty activity can leave this process.
                if (!allowed()) { Clear(); return false; }
                if (!forceRefresh && lastPid == pid && lastState == state && lastStart == startedUnix
                    && lastImage == image && lastDetails == details) return true;
                long received = current.Activity(pid, new
                {
                    type = 0, details = details, state = state,
                    timestamps = new { start = startedUnix },
                    assets = new { large_image = image, large_text = "Codex" }
                }, 2200);
                lastPid = pid;
                lastState = state;
                lastImage = image;
                lastDetails = details;
                lastStart = startedUnix;
                // If consent changed while waiting for the ACK, withdraw immediately.
                if (!allowed() || !current.Alive) { Clear(); return false; }
                FreshAckTicks = received;
                return true;
            }
            catch (Exception ex)
            {
                Drop();
                throw new InvalidOperationException(ex is Fault ? ex.Message : Lost);
            }
        }

        private Session Connect(string appId)
        {
            string reason = NoClient;
            var elapsed = Stopwatch.StartNew();
            for (int i = 0; i < 10 && elapsed.ElapsedMilliseconds < 3200; ++i)
            {
                var name = prefix + i.ToString(CultureInfo.InvariantCulture);
                var client = new NamedPipeClientStream(".", name, PipeDirection.InOut,
                    PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
                Session session = null;
                try
                {
                    client.Connect(70);
                    session = new Session(client);
                    session.Handshake(appId, Math.Min(1900, Remaining(elapsed, 3200)));
                    return session;
                }
                catch (Exception ex)
                {
                    if (session != null) session.Close();
                    else client.Dispose();
                    if (ex is Fault)
                    {
                        if (ex.Message == BadId || ex.Message == RateLimit) throw;
                        reason = ex.Message;
                    }
                    else if (ex is UnauthorizedAccessException)
                        reason = "Нет доступа к локальному каналу Discord.";
                    else if (session != null) reason = Lost;
                }
            }
            throw new Fault(reason);
        }

        private static int Remaining(Stopwatch elapsed, int budget)
        {
            long left = budget - elapsed.ElapsedMilliseconds;
            if (left <= 0) throw new Fault(TimeoutText);
            return (int)left;
        }

        internal void Clear()
        {
            try
            {
                if (current != null && lastPid > 0 && current.Alive)
                    current.Activity(lastPid, null, 450);
            }
            catch (Exception) { } // Closing the pipe also withdraws the presence.
            finally { Drop(); }
        }

        private void Drop()
        {
            FreshAckTicks = null;
            if (current != null) current.Close();
            current = null;
            currentId = lastState = lastImage = lastDetails = null;
            lastPid = 0;
            lastStart = 0;
        }

        public void Dispose()
        {
            disposed = true;
            Clear();
        }

        private sealed class Session
        {
            private const int MaxBody = 256 * 1024;
            private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
            private readonly NamedPipeClientStream pipe;
            private readonly object gate = new object(), writer = new object();
            private string failed, expected;
            private TaskCompletionSource<string> reply;
            private long receivedAt;
            private Task reader;

            internal Session(NamedPipeClientStream pipe) { this.pipe = pipe; }

            internal bool Alive
            {
                get { lock (gate) return failed == null && reader != null && !reader.IsCompleted && pipe.IsConnected; }
            }

            internal void Close() { Fail(Lost); }

            private void Fail(string reason)
            {
                lock (gate)
                {
                    if (failed != null) return;
                    failed = reason;
                    if (reply != null) reply.TrySetResult(reason);
                }
                try { pipe.Dispose(); } catch (Exception) { }
            }

            internal void Handshake(string id, int timeout)
            {
                Exchange(0, "", new { v = 1, client_id = id }, timeout);
            }

            internal long Activity(int pid, object activity, int timeout)
            {
                string nonce = Guid.NewGuid().ToString("D");
                return Exchange(1, nonce, new
                {
                    cmd = "SET_ACTIVITY",
                    args = new { pid = pid, activity = activity },
                    nonce = nonce
                }, timeout);
            }

            private long Exchange(int opcode, string nonce, object request, int budget)
            {
                var clock = Stopwatch.StartNew();
                byte[] body = Utf8.GetBytes(new JavaScriptSerializer().Serialize(request));
                var pending = new TaskCompletionSource<string>();
                lock (gate)
                {
                    if (failed != null) throw new Fault(failed);
                    expected = nonce; // Empty until READY, then a unique nonce per command.
                    reply = pending;
                }
                if (opcode == 0) reader = Task.Run((Func<Task>)Receive);
                Send(opcode, body, clock, budget);
                if (!pending.Task.Wait(Remaining(clock, budget))) throw new Fault(TimeoutText);
                string error = pending.Task.Result;
                if (error != null) throw new Fault(error);
                lock (gate) return receivedAt;
            }

            // Discord IPC headers are two little-endian 32-bit words on Windows.
            // PONG and SET_ACTIVITY must never interleave within a frame.
            private void Send(int opcode, byte[] body, Stopwatch clock, int budget)
            {
                if (body.Length > MaxBody) throw new Fault(Rejected);
                var frame = new byte[8 + body.Length];
                Buffer.BlockCopy(BitConverter.GetBytes(opcode), 0, frame, 0, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(body.Length), 0, frame, 4, 4);
                Buffer.BlockCopy(body, 0, frame, 8, body.Length);
                if (!Monitor.TryEnter(writer, Remaining(clock, budget))) throw new Fault(TimeoutText);
                try
                {
                    Task write = pipe.WriteAsync(frame, 0, frame.Length);
                    if (!write.Wait(Remaining(clock, budget))) throw new Fault(TimeoutText);
                }
                finally { Monitor.Exit(writer); }
            }

            private async Task ReadFull(byte[] buffer)
            {
                for (int offset = 0; offset < buffer.Length; )
                {
                    int count = await pipe.ReadAsync(buffer, offset, buffer.Length - offset)
                        .ConfigureAwait(false);
                    if (count == 0) throw new EndOfStreamException();
                    offset += count;
                }
            }

            // Keep a pending read even while status is unchanged. This catches EOF,
            // CLOSE and PING promptly, without polling or republishing the activity.
            private async Task Receive()
            {
                try
                {
                    var json = new JavaScriptSerializer { MaxJsonLength = MaxBody, RecursionLimit = 32 };
                    var header = new byte[8];
                    for (;;)
                    {
                        await ReadFull(header).ConfigureAwait(false);
                        int op = BitConverter.ToInt32(header, 0);
                        int size = BitConverter.ToInt32(header, 4);
                        if (size < 0 || size > MaxBody) throw new Fault(Protocol);
                        var body = new byte[size];
                        await ReadFull(body).ConfigureAwait(false);
                        if (op == 3) { Send(4, body, Stopwatch.StartNew(), 750); continue; }
                        if (op == 4) continue;
                        if (op != 1 && op != 2) throw new Fault(Protocol);
                        if (op == 2 && size == 0) throw new Fault(Lost);
                        var message = json.DeserializeObject(Utf8.GetString(body)) as Dictionary<string, object>;
                        if (message == null) throw new Fault(Protocol);
                        if (op == 2)
                        {
                            string code = Field(message, "code");
                            throw new Fault(code == "4000" ? BadId : code == "4002" ? RateLimit : Lost);
                        }
                        Handle(message);
                    }
                }
                catch (Fault error) { Fail(error.Message); }
                catch (IOException) { Fail(Lost); }
                catch (Exception) { Fail(Protocol); }
            }

            private static string Field(Dictionary<string, object> message, string key)
            {
                object value;
                return message != null && message.TryGetValue(key, out value)
                    ? Convert.ToString(value, CultureInfo.InvariantCulture) : "";
            }

            private void Handle(Dictionary<string, object> message)
            {
                string evt = Field(message, "evt");
                string nonce = Field(message, "nonce");
                lock (gate)
                {
                    if (reply == null || (nonce.Length != 0 && nonce != expected)) return;
                    if (evt == "ERROR")
                    {
                        object data;
                        message.TryGetValue("data", out data);
                        string code = Field(data as Dictionary<string, object>, "code");
                        throw new Fault(code == "4007" ? BadId : Rejected);
                    }
                    if (expected == "")
                    {
                        if (evt != "READY") return;
                    }
                    else if (nonce != expected || Field(message, "cmd") != "SET_ACTIVITY")
                        return;
                    // Measure the actual response, not a later dispatcher callback.
                    receivedAt = Stopwatch.GetTimestamp();
                    reply.TrySetResult(null);
                    reply = null;
                }
            }
        }
    }
}
