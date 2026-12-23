using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using LocalPresence;
using Obj = System.Collections.Generic.Dictionary<string, object>;

internal static class PipeTest
{
    const string A = "111111111111111111", B = "222222222222222222";
    const string State = "GPT-6.3-Astra - Ultra - Standard - week 80%";
    const string State2 = "Тест ⌚ \"Код\" — 77%";
    const string Image = "mock_codex";
    const int Pid = 457621;
    const long Start = 1798011111;
    static readonly HashSet<string> Seen = new HashSet<string>();
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    static readonly string Prefix = "test-codex-" + Guid.NewGuid().ToString("N") + "-";
    static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    static void Check(bool ok, string description)
    {
        if (!ok) throw new Exception(description);
    }

    static void Keys(Obj obj, params string[] exact)
    {
        Check(obj != null && obj.Count == exact.Length && exact.All(obj.ContainsKey),
              "Unexpected keys; expected " + string.Join(", ", exact));
    }

    static byte[] ReadBytes(Stream pipe, int length)
    {
        var target = new byte[length];
        int pos = 0;
        while (pos < length)
        {
            var read = pipe.ReadAsync(target, pos, length - pos);
            Check(read.Wait(5500), "Server read timed out");
            if (read.Result == 0) throw new EndOfStreamException();
            pos += read.Result;
        }
        return target;
    }

    static byte[] Read(Stream p, int wantOpcode)
    {
        var header = ReadBytes(p, 8);
        Check(BitConverter.ToInt32(header, 0) == wantOpcode, "Unexpected opcode");
        int size = BitConverter.ToInt32(header, 4);
        Check(size >= 0 && size < 32768, "Frame size");
        return ReadBytes(p, size);
    }

    static Obj Request(Stream p, int wantOpcode)
    {
        return Json.DeserializeObject(Utf8.GetString(Read(p, wantOpcode))) as Obj;
    }

    static void SendRaw(Stream p, int opcode, byte[] body)
    {
        var frame = BitConverter.GetBytes(opcode).Concat(BitConverter.GetBytes(body.Length))
            .Concat(body).ToArray();
        p.Write(frame, 0, 3);
        p.Write(frame, 3, 5);
        for (int n = 8; n < frame.Length; n += 13)
            p.Write(frame, n, Math.Min(frame.Length - n, 13));
    }

    static void Send(Stream p, int opcode, object body)
    {
        SendRaw(p, opcode, Utf8.GetBytes(Json.Serialize(body)));
    }

    static void Ping(Stream p)
    {
        byte[] blob = { 0, 7, 120, 0, 0xFE, 0xFF };
        SendRaw(p, 3, blob);
        Check(blob.SequenceEqual(Read(p, 4)), "PONG must mirror arbitrary PING bytes");
    }

    static void Hello(Stream p, string id)
    {
        Obj hello = Request(p, 0);
        Keys(hello, "v", "client_id");
        Check((int)hello["v"] == 1 && (string)hello["client_id"] == id, "Handshake");
    }

    static void Ready(Stream p)
    {
        Send(p, 1, new { cmd = "DISPATCH", evt = "READY", data = new { v = 1 } });
    }

    static string Activity(Stream p, string state, int pid = Pid, long start = Start, string image = Image,
                           string details = "Using Codex")
    {
        Obj request = Request(p, 1);
        Keys(request, "cmd", "args", "nonce");
        string nonce = (string)request["nonce"];
        Check(!string.IsNullOrEmpty(nonce) && Seen.Add(nonce), "Nonce absent/reused");
        Check((string)request["cmd"] == "SET_ACTIVITY", "Only SET_ACTIVITY allowed");
        Obj args = (Obj)request["args"];
        Keys(args, "pid", "activity");
        Check((int)args["pid"] == pid, "pid mismatch");
        if (state == null)
        {
            Check(args["activity"] == null, "Clearing must send null activity");
            return nonce;
        }
        Obj activity = (Obj)args["activity"];
        Keys(activity, "type", "details", "state", "timestamps", "assets");
        Check((int)activity["type"] == 0, "Type mismatch");
        Check((string)activity["details"] == details, "Details mismatch");
        Check((string)activity["state"] == state, "State mismatch or duplicate update");
        var timestamps = (Obj)activity["timestamps"];
        Keys(timestamps, "start");
        Check(Convert.ToInt64(timestamps["start"]) == start, "Timer must be exact Unix seconds");
        var assets = (Obj)activity["assets"];
        Keys(assets, "large_image", "large_text");
        Check((string)assets["large_image"] == image && (string)assets["large_text"] == "Codex", "Assets");
        return nonce;
    }

    static void Ack(Stream p, string nonce)
    {
        Send(p, 1, new { cmd = "SET_ACTIVITY", nonce = nonce, evt = (string)null, data = new { } });
    }

    static void ExpectEof(Stream p)
    {
        try { ReadBytes(p, 1); throw new Exception("Unexpected data on closing pipe"); }
        catch (EndOfStreamException) { }
        catch (AggregateException ex) { if (!(ex.InnerException is IOException)) throw; }
        catch (IOException) { }
    }

    static void Test(string title, Action<NamedPipeServerStream> serverAction,
                     Action<DiscordPipe> clientAction, int index = 0)
    {
        using (var server = new NamedPipeServerStream(Prefix + index, PipeDirection.InOut,
               1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
        using (var client = new DiscordPipe(Prefix))
        {
            var run = Task.Run(() =>
            {
                try { server.WaitForConnection(); serverAction(server); }
                catch { server.Dispose(); throw; }
            });
            try { clientAction(client); }
            catch { if (run.IsFaulted) run.Wait(); throw; }
            Check(run.Wait(6000), "Server task hung");
        }
        Console.WriteLine("PASS  " + title);
    }

    static void ExpectError(Action call, string fragment)
    {
        try { call(); }
        catch (InvalidOperationException ex)
        {
            Check(ex.Message.Contains(fragment) && !ex.Message.Contains("private-string") &&
                  !ex.Message.Contains(A) && ex.InnerException == null, "Unexpected error: " + ex.Message);
            return;
        }
        throw new Exception("Missing exception");
    }

    static void Publish(DiscordPipe c) { c.Publish(A, Pid, State, Start, Image); }

    static int Main()
    {
        try
        {
            var correctReply = new ManualResetEventSlim(false);
            var idle = new ManualResetEventSlim(false);
            var pong = new ManualResetEventSlim(false);
            Test("slot 2, strict fields, fragmented frames, PING during handshake, ACK and idle, dedup and clear",
                s => {
                    Hello(s, A); Ping(s); Ready(s);
                    var nonce = Activity(s, State);
                    Ack(s, "wrong"); Ping(s);
                    Thread.Sleep(100);
                    correctReply.Set(); Ack(s, nonce);
                    Check(idle.Wait(2000), "Idle flag");
                    Ping(s); pong.Set();
                    Ack(s, Activity(s, State2));
                    Ack(s, Activity(s, State2, Pid, Start + 500, "updated"));
                    Ack(s, Activity(s, null)); ExpectEof(s);
                },
                c => {
                    Publish(c); Check(correctReply.IsSet, "Accepted wrong nonce");
                    idle.Set(); Check(pong.Wait(1500), "No idle PONG");
                    Publish(c); Publish(c);
                    c.Publish(A, Pid, State2, Start, Image);
                    c.Publish(A, Pid, State2, Start + 500, "updated");
                    c.Clear(); c.Clear();
                }, 2);

            const string thinking = "🧠 Размышляет";
            const string working = "🛠️ Working";
            const string firstGif = "https://example.invalid/presence/thinking.gif";
            const string secondGif = "https://example.invalid/presence/working.gif";
            Test("Unicode details and GIF changes, fixed start, strict fields, no duplicates, restore default",
                s => {
                    Hello(s, A); Ready(s);
                    Ack(s, Activity(s, State, Pid, Start, firstGif));
                    Ack(s, Activity(s, State, Pid, Start, firstGif, thinking));
                    Ack(s, Activity(s, State, Pid, Start, firstGif, working));
                    Ack(s, Activity(s, State, Pid, Start, secondGif, working));
                    Ack(s, Activity(s, State, Pid, Start, secondGif));
                    Ack(s, Activity(s, null)); ExpectEof(s);
                },
                c => {
                    c.Publish(A, Pid, State, Start, firstGif);
                    Check(c.Publish(A, Pid, State, Start, firstGif, thinking, () => true), "Details-only update");
                    Check(c.Publish(A, Pid, State, Start, firstGif, thinking, () => true), "Cached details");
                    Check(c.Publish(A, Pid, State, Start, firstGif, working, () => true), "Changed emoji");
                    Check(c.Publish(A, Pid, State, Start, secondGif, working, () => true), "GIF-only update");
                    Check(c.Publish(A, Pid, State, Start, secondGif, () => true), "Default details restored");
                    c.Clear();
                });

            using (var revoked = new ManualResetEventSlim(false))
                Test("revocation during delayed READY sends no activity",
                    s => {
                        Hello(s, A);
                        Thread.Sleep(100);
                        revoked.Set();
                        Ready(s);
                        ExpectEof(s);
                    },
                    c => {
                        bool active = c.Publish(A, Pid, State, Start, Image, () => !revoked.IsSet);
                        Check(revoked.IsSet && !active, "Cancelled handshake was reported active");
                    });

            using (var revoked = new ManualResetEventSlim(false))
                Test("revocation while awaiting ACK withdraws activity immediately",
                    s => {
                        Hello(s, A); Ready(s);
                        string nonce = Activity(s, State);
                        revoked.Set(); Ack(s, nonce);
                        Ack(s, Activity(s, null)); ExpectEof(s);
                    },
                    c => {
                        bool active = c.Publish(A, Pid, State, Start, Image, () => !revoked.IsSet);
                        Check(revoked.IsSet && !active, "Cancelled ACK was reported active");
                    });

            Test("permission checked even for identical cached state",
                s => {
                    Hello(s, A); Ready(s); Ack(s, Activity(s, State));
                    Ack(s, Activity(s, null)); ExpectEof(s);
                },
                c => {
                    Check(c.Publish(A, Pid, State, Start, Image, () => true), "Not active after ACK");
                    Check(c.Publish(A, Pid, State, Start, Image, () => true), "Cached state not active");
                    Check(!c.Publish(A, Pid, State, Start, Image, () => false), "Revoked cached state still active");
                });

            var closed = new ManualResetEventSlim(false);
            Test("unannounced disconnect, same state reconnect, PID switch, application switch and dispose",
                s => {
                    Hello(s, A); Ready(s); Ack(s, Activity(s, State));
                    Ping(s); s.Disconnect(); closed.Set(); s.WaitForConnection();
                    Hello(s, A); Ready(s); Ack(s, Activity(s, State));
                    Ack(s, Activity(s, null));
                    Ack(s, Activity(s, State, Pid + 1));
                    Ack(s, Activity(s, null, Pid + 1));
                    ExpectEof(s); s.Disconnect(); s.WaitForConnection();
                    Hello(s, B); Ready(s); Ack(s, Activity(s, State));
                    Ack(s, Activity(s, null)); ExpectEof(s);
                },
                c => {
                    Publish(c); Check(closed.Wait(1500), "Server disconnect"); Thread.Sleep(150);
                    Publish(c);
                    c.Publish(A, Pid + 1, State, Start, Image);
                    c.Publish(B, Pid, State, Start, Image);
                    c.Dispose(); c.Dispose();
                });

            Test("invalid application, CLOSE code 4000, no private text",
                s => {
                    Hello(s, A);
                    Send(s, 2, new { code = 4000, message = "private-string" });
                    ExpectEof(s);
                },
                c => { ExpectError(() => Publish(c), "ID"); c.Clear(); });
            Test("explicit rejection, no private text, recovery on next call",
                s => {
                    Hello(s, A); Ready(s); var nonce = Activity(s, State);
                    Send(s, 1, new { cmd = "SET_ACTIVITY", evt = "ERROR", nonce = nonce,
                        data = new { code = 4000, message = "private-string" } });
                    ExpectEof(s); s.Disconnect(); s.WaitForConnection();
                    Hello(s, A); Ready(s); Ack(s, Activity(s, State));
                    Ack(s, Activity(s, null)); ExpectEof(s);
                },
                c => { ExpectError(() => Publish(c), "отклонил"); Publish(c); c.Clear(); });
            Test("wrong nonce cannot acknowledge an update, finite timeout",
                s => { Hello(s, A); Ready(s); Activity(s, State); Ack(s, "unrelated"); ExpectEof(s); },
                c => {
                    var timer = Stopwatch.StartNew(); ExpectError(() => Publish(c), "вовремя");
                    Check(timer.ElapsedMilliseconds < 4000, "ACK timeout");
                });
            Test("bounded clear without acknowledgement",
                s => { Hello(s, A); Ready(s); Ack(s, Activity(s, State)); Activity(s, null); ExpectEof(s); },
                c => {
                    Publish(c); var timer = Stopwatch.StartNew(); c.Clear();
                    Check(timer.ElapsedMilliseconds < 1300, "Clear timeout");
                });
            Test("hostile oversized frame is rejected",
                s => {
                    Hello(s, A);
                    var invalid = BitConverter.GetBytes(1).Concat(BitConverter.GetBytes(int.MaxValue)).ToArray();
                    s.Write(invalid, 0, 8); ExpectEof(s);
                },
                c => { ExpectError(() => Publish(c), "ответ"); });
            using (var c = new DiscordPipe(Prefix))
            {
                c.Clear();
                ExpectError(() => c.Publish("bad", Pid, State, Start, Image), "ID");
                ExpectError(() => Publish(c), "Откройте");
                c.Clear();
            }
            Console.WriteLine("PASS  local invalid ID, disconnected clear and absent mock server");
            Console.WriteLine("PASS  12 isolated mock suites");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex.ToString()); return 1; }
    }
}
