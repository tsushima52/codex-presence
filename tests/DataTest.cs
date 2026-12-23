using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Globalization;
using LocalPresence;

internal static class DataTest
{
    static readonly DateTime Epoch = new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
    static readonly long Now = (long)(DateTime.UtcNow - Epoch).TotalSeconds;
    static readonly Encoding Utf8 = new UTF8Encoding(false);
    static int checks, failures;
    static void Check(bool success, string name)
    {
        ++checks;
        if (!success) ++failures;
        Console.WriteLine((success ? "OK " : "FAIL ") + name);
    }

    static string Event(string type, long offset, string data)
    {
        string ts = Epoch.AddSeconds(Now + offset).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        return "{\"timestamp\":\"" + ts + "\",\"ordinal\":3,\"type\":\"" + type + "\",\"payload\":{" + data + "}}\n";
    }

    static string Meta(bool child)
    {
        return Event("session_meta",-1600, "\"originator\":\"Codex Desktop\",\"cwd\":\"private-dir\"," +
            (child ? "\"thread_source\":\"subagent\",\"source\":{\"subagent\":{}}" : "\"thread_source\":\"user\",\"source\":\"vscode\""));
    }

    static string Turn(long offset, string model, string effort)
    {
        return Event("turn_context",offset,"\"model\":\"" + model + "\",\"effort\":\"" + effort + "\",\"cwd\":\"private-dir\"");
    }

    static string Rate(long offset, string pct, long resetOffset, bool primary)
    {
        string w = "{\"window_minutes\":10080,\"used_percent\":" + pct + ",\"resets_at\":" + (Now + resetOffset).ToString(CultureInfo.InvariantCulture) + "}";
        string h = "{\"window_minutes\":300,\"used_percent\":12.0,\"resets_at\":" + (Now + 60).ToString(CultureInfo.InvariantCulture) + "}";
        return Event("event_msg", offset,"\"type\":\"token_count\",\"info\":{},\"rate_limits\":{\"limit_id\":\"codex\",\"primary\":" +
            (primary ? w : h) + ",\"secondary\":" + (primary ? "null" : w) + "}");
    }

    static bool Empty(Reading r)
    {
        return r.Model == null && r.Effort == null && r.Speed == null && !r.Week.HasValue && r.LimitTime == 0 && r.ResetAt == 0;
    }

    static int Live()
    {
        string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
        var source = new Telemetry(home);
        for (int i=0; i<2; ++i)
        {
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            Reading r = source.Read(Now);
            Console.WriteLine("model={0} effort={1} speed={2} week={3} observedAt={4} reset={5} elapsedMs={6}",
                r.Model, r.Effort, r.Speed, r.Week, r.LimitTime, r.ResetAt, elapsed.ElapsedMilliseconds);
            Check(r.Model != null && r.Week.HasValue && r.ResetAt > Now, "live local data");
        }
        return failures == 0 ? 0 : 1;
    }

    static int Main(string[] args)
    {
        if(args.Length == 1 && args[0] == "--live") return Live();
        string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fixture-" + Guid.NewGuid().ToString("N"));
        string day = Path.Combine(root,"sessions",Epoch.AddSeconds(Now).ToString("yyyy/MM/dd", CultureInfo.InvariantCulture));
        string oldDay = Path.Combine(root,"sessions",Epoch.AddSeconds(Now).AddDays(-40).ToString("yyyy/MM/dd", CultureInfo.InvariantCulture));
        string resumed = Path.Combine(oldDay,"rollout-resumed.jsonl");
        string main = Path.Combine(day,"rollout-master.jsonl");
        string fork = Path.Combine(day,"rollout-child.jsonl");
        string cfg = Path.Combine(root,"config.toml");
        var source = new Telemetry(root);
        try
        {
            Check(Empty(source.Read(Now)),"missing user directory");
            Directory.CreateDirectory(day);
            Check(Empty(source.Read(Now)),"empty directory");
            File.WriteAllText(main,"",Utf8);
            Check(Empty(source.Read(Now)),"empty log");
            File.WriteAllText(cfg,"model='gpt-6.3-astra-private-dir'\nmodel_reasoning_effort='exfiltrate'\nservice_tier='secret'\n[projects.'private-dir']\nmodel='gpt-6.2-luna'\n",Utf8);
            File.WriteAllText(main,Meta(false) + Turn(-700,"gpt-6.3-astra-private","sensitive-data") +
                Event("response_item",-650,"\"model\":\"gpt-6.3-astra\",\"effort\":\"high\",\"text\":\"private-dir\"") +
                Event("event_msg",-600,"\"type\":\"user_message\",\"message\":\"rate_limits turn_context\""), Utf8);
            Check(Empty(source.Read(Now)),"reject injected model, effort, tier, directory, project settings and unrelated events");
            File.WriteAllText(cfg,"model = 'gpt-6.2-luna'\nmodel_reasoning_effort = 'high'\nservice_tier = \"default\"  # foo\n",Utf8);
            File.SetLastWriteTimeUtc(cfg,Epoch.AddSeconds(Now-800));
            File.AppendAllText(main, Turn(-500,"gpt-6.3-astra","xhigh")+Rate(-490,"32.0",3600,true),Utf8);
            Reading r = source.Read(Now);
            Check(r.Model=="GPT-6.3-Astra" && r.Effort=="Extra High" && r.Speed=="Standard","main thread beats stale settings");
            Check(r.Week==68 && r.ResetAt==Now+3600 && r.LimitTime==Now-490,"weekly primary and UNIX seconds");
            DateTime stamp = File.GetLastWriteTimeUtc(main);
            File.AppendAllText(main,Rate(-400,"22",900,false),Utf8);
            File.SetLastWriteTimeUtc(main,stamp);
            Check(source.Read(Now).Week==78,"secondary slot, growth with unchanged mtime");
            File.WriteAllText(fork,Meta(true)+Meta(false)+Turn(-240,"gpt-4o","low")+Rate(-210,"10",600,true),Utf8);
            r=source.Read(Now);
            Check(r.Model=="GPT-6.3-Astra" && r.Effort=="Extra High" && r.Week==90,"ignore copied parent metadata in subagent, accept newer usage");
            File.WriteAllText(cfg,"model = \"gpt-6.1-sol\"\nmodel_reasoning_effort = 'ultra'\nservice_tier = 'priority'\n",Utf8);
            File.SetLastWriteTimeUtc(cfg,Epoch.AddSeconds(Now-150));
            r=source.Read(Now);
            Check(r.Model=="GPT-6.1-Sol" && r.Effort=="Ultra" && r.Speed=="Fast","newer global settings, priority tier");
            string partial=Rate(-105,"44",200,true);
            int split=partial.Length-12;
            using (var stream = new FileStream(main,FileMode.Append,FileAccess.Write,FileShare.ReadWrite|FileShare.Delete))
            {
                byte[] chunk=Utf8.GetBytes(partial.Substring(0,split));
                stream.Write(chunk,0,chunk.Length); stream.Flush();
                Check(source.Read(Now).Week==90,"partial line retains previous reading");
                chunk=Utf8.GetBytes(partial.Substring(split));
                stream.Write(chunk,0,chunk.Length); stream.Flush();
                Check(source.Read(Now).Week==56,"completed partial line with concurrent writer");
            }
            r=source.Read(Now+200);
            Check(!r.Week.HasValue && r.ResetAt==0 && r.LimitTime==0,"cached limit expires on reset without stale fallback");
            File.AppendAllText(main,Rate(-80,"40",-1,true),Utf8);
            Check(!source.Read(Now).Week.HasValue,"already expired reset");
            File.AppendAllText(main,Rate(-70,"-1",360,true),Utf8);
            Check(!source.Read(Now).Week.HasValue,"invalid negative percent");
            File.AppendAllText(main,Rate(-68,"101",360,true),Utf8);
            Check(!source.Read(Now).Week.HasValue,"invalid excess percent");
            File.AppendAllText(main,Rate(-65,"\"40\"",360,true),Utf8);
            Check(!source.Read(Now).Week.HasValue,"numeric text rejected");
            File.AppendAllText(main,Rate(-60,"100",300,false),Utf8);
            Check(source.Read(Now).Week==0,"zero remaining");
            File.AppendAllText(main,Rate(-55,"0",300,false),Utf8);
            Check(source.Read(Now).Week==100,"full remaining");
            File.AppendAllText(main,Rate(-45,"10",300,false).Replace("\"codex\"","\"other\"")+
                Rate(-40,"10",300,true).Replace("10080","300"),Utf8);
            Check(source.Read(Now).Week==100,"ignore different limit id or duration");
            File.AppendAllText(main,"{bad-json rate_limits }"+Environment.NewLine+Rate(-30,"5",300,false),Utf8);
            Check(source.Read(Now).Week==95,"ignore damaged event and resume");
            File.WriteAllText(main,Meta(false)+Turn(-20,"gpt-6.3-astra","max")+Rate(-10,"34",500,true),Utf8);
            r=source.Read(Now);
            Check(r.Model=="GPT-6.3-Astra" && r.Week==66,"truncated file resets cursor");
            File.WriteAllText(main,Meta(false)+new string('x',2*1024*1024)+"\n"+Turn(-3,"gpt-6.2-luna","high")+Rate(-1,"12",500,true),Utf8);
            r=new Telemetry(root).Read(Now);
            Check(r.Model=="GPT-6.2-Luna" && r.Week==88,"large skipped body with bounded head and tail");
            File.Delete(cfg); File.Delete(main); File.Delete(fork);
            Check(Empty(source.Read(Now)),"removal clears data");
            Directory.CreateDirectory(oldDay);
            File.WriteAllText(resumed, Meta(false)+Turn(-55,"gpt-6.3-astra","ultra")+Rate(-10,"13",400,false),Utf8);
            Check(new Telemetry(root).Read(Now).Week == 87, "fresh data in an older resumed conversation");
        }
        finally
        {
            foreach (string file in new [] {main, fork, cfg, resumed}) if (File.Exists(file)) File.Delete(file);
            foreach (var date in new [] {day, oldDay})
            {
                DirectoryInfo dir=new DirectoryInfo(date);
                while (dir!=null && dir.FullName.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                {
                    DirectoryInfo parent=dir.Parent;
                    if(dir.Exists && dir.GetFileSystemInfos().Length == 0) dir.Delete(false);
                    dir=parent;
                }
            }
            if(Directory.Exists(root)) Directory.Delete(root,false);
        }
        Console.WriteLine("Checks: {0}, failures: {1}",checks,failures);
        return failures == 0 ? 0 : 1;
    }
}
