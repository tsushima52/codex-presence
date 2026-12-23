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
        return r.Model == null && r.Effort == null && r.Speed == null && NoWeek(r) && NoFive(r);
    }

    static bool NoWeek(Reading r)
    {
        return !r.Week.HasValue && r.LimitTime == 0 && r.ResetAt == 0;
    }

    static bool NoFive(Reading r)
    {
        return !r.FiveHours.HasValue && r.FiveHourTime == 0 && r.FiveHourResetAt == 0;
    }

    static string Window(string minutes, string percent, long resetOffset)
    {
        return "{\"window_minutes\":" + minutes + ",\"used_percent\":" + percent +
            ",\"resets_at\":" + (Now + resetOffset).ToString(CultureInfo.InvariantCulture) + "}";
    }

    static string Report(long offset, string primary, string secondary)
    {
        return Event("event_msg", offset, "\"type\":\"token_count\",\"rate_limits\":{\"limit_id\":\"codex\"" +
            (primary == null ? "" : ",\"primary\":" + primary) +
            (secondary == null ? "" : ",\"secondary\":" + secondary) + "}");
    }

    static void CheckWindows(string root, string main, string fork)
    {
        var source = new Telemetry(root);
        File.WriteAllText(main, Meta(false) +
            Report(-1200, Window("10080","11.6",60), Window("300","42.5",5400)), Utf8);
        var r = source.Read(Now);
        Check(r.Week == 88 && r.LimitTime == Now-1200 && r.ResetAt == Now+60 &&
              r.FiveHours == 58 && r.FiveHourTime == Now-1200 && r.FiveHourResetAt == Now+5400,
              "reversed windows, independent reset times and fractional rounding");
        r = source.Read(Now+60);
        Check(NoWeek(r) && r.FiveHours == 58, "weekly reset leaves five hours active");

        File.WriteAllText(fork, Meta(true) +
            Report(-1100, Window("300","100",120), Window("10080","0",8000)), Utf8);
        r = source.Read(Now);
        Check(r.Week == 100 && r.FiveHours == 0 && r.FiveHourTime == Now-1100 && r.FiveHourResetAt == Now+120,
              "zero remaining on the latest desktop session");
        r = source.Read(Now+120);
        Check(r.Week == 100 && NoFive(r), "no fallback to an older five-hour window after reset");

        File.AppendAllText(main, Report(-1000, null, Window("300","0",11000)), Utf8);
        r = source.Read(Now);
        Check(r.FiveHours == 100 && r.FiveHourTime == Now-1000 && r.LimitTime == Now-1100 &&
              r.Week == 100, "secondary five-hour report does not erase the week");
        File.AppendAllText(fork, Report(-1080, Window("10080","50",7200), "null"), Utf8);
        r = source.Read(Now);
        Check(r.Week == 50 && r.FiveHours == 100, "late arrival of an older weekly report");

        string five = Window("300","62.9",2500);
        string week = Window("10080","71",5000);
        File.AppendAllText(main, Report(-995, five, null).Replace("\"codex\"", "\"other\"") +
            Report(-990, Window("299","2",30), Window("300.1","3",50)) +
            Report(-985, Window("\"300\"","5",60), "{}") + Report(-980, "null", "null") +
            Report(-978, five, null).Replace("token_count", "user_message") +
            Report(-977, five, null).Replace("event_msg", "response_item") +
            Report(30, five, week) + Report(-605000, five, week) +
            "{bad rate_limits}\n", Utf8);
        r = source.Read(Now);
        Check(r.Week == 50 && r.FiveHours == 100 && r.FiveHourTime == Now-1000,
              "ignore wrong IDs, types, timestamps, unsupported durations and unrelated events");
        File.AppendAllText(fork, Report(-950, "null", week), Utf8);
        r = source.Read(Now);
        Check(r.Week == 29 && NoFive(r), "newer weekly-only session suppresses older five-hour data");
        File.AppendAllText(main, Report(-960, five, null), Utf8);
        Check(NoFive(source.Read(Now)), "out-of-order short report cannot override newer weekly-only data");

        string mixed = Report(-940, five, week);
        File.AppendAllText(fork, mixed.Substring(0,mixed.Length-8), Utf8);
        Check(NoFive(source.Read(Now)), "partial event cannot restore a short limit");
        File.AppendAllText(fork, mixed.Substring(mixed.Length-8), Utf8);
        r = source.Read(Now);
        Check(r.FiveHours == 37 && r.Week == 29 && r.FiveHourTime == Now-940, "complete mixed event restores limits");
        File.AppendAllText(fork, Report(-930, week, null), Utf8);
        Check(NoFive(source.Read(Now)), "weekly-only with omitted secondary clears the same session");
        File.AppendAllText(main, Report(-920, Window("10080","null",7200), five), Utf8);
        r = source.Read(Now);
        Check(NoWeek(r) && r.FiveHours == 37, "bad weekly data cannot mask a valid secondary five-hour limit");
        File.AppendAllText(fork, Report(-910, Window("10080","101",7200), null), Utf8);
        Check(source.Read(Now).FiveHours == 37, "invalid weekly-only event cannot erase valid short limits");
        File.AppendAllText(main, Report(-900, Window("300","101",30), week), Utf8);
        r = source.Read(Now);
        Check(NoFive(r) && r.Week == 29 && r.LimitTime == Now-900, "valid secondary week survives bad primary");

        long offset = -800;
        var invalid = new Dictionary<string,string> {
            { "negative percentage", Window("300","-0.1",500) },
            { "excess percentage", Window("300","100.1",500) },
            { "quoted percentage", Window("300","\"75\"",500) },
            { "null percentage", Window("300","null",500) },
            { "boolean percentage", Window("300","true",500) },
            { "missing percentage", "{\"window_minutes\":300,\"resets_at\":" + (Now+400) + "}" },
            { "missing reset", "{\"window_minutes\":300,\"used_percent\":10}" },
            { "quoted reset", "{\"window_minutes\":300,\"used_percent\":10,\"resets_at\":\"" + (Now+400) + "\"}" },
            { "fractional reset", "{\"window_minutes\":300,\"used_percent\":10,\"resets_at\":" + (Now+400) + ".5}" },
            { "reset before event", Window("300","10",-1200) },
            { "already expired", Window("300","10",-1) },
            { "reset beyond five hours plus tolerance", Window("300","10",20000) }
        };
        foreach (var bad in invalid)
        {
            File.AppendAllText(main, Report(offset++, five, null), Utf8);
            Check(source.Read(Now).FiveHours == 37, "restore before " + bad.Key);
            File.AppendAllText(fork, Report(offset++, null, bad.Value), Utf8);
            r = source.Read(Now);
            Check(NoFive(r) && r.Week == 29 && r.LimitTime == Now-900, "reject short window with " + bad.Key);
        }
        File.Delete(main);
        File.WriteAllText(fork, Meta(false) + Report(-10, five, null), Utf8);
        r = source.Read(Now);
        Check(NoWeek(r) && r.FiveHours == 37 && r.FiveHourTime == Now-10 && r.FiveHourResetAt == Now+2500,
              "short limit alone on a clean desktop snapshot");
        File.AppendAllText(fork, Report(-5, Window("60","12",600), week), Utf8);
        r = source.Read(Now);
        Check(r.Week == 29 && NoFive(r), "a different window alongside the week must not inherit a previous 5h value");
        File.Delete(fork);
        Check(Empty(source.Read(Now)), "removing sessions clears both limits");
    }

    static int Live()
    {
        string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
        var source = new Telemetry(home);
        for (int i=0; i<2; ++i)
        {
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            Reading r = source.Read(Now);
            Console.WriteLine("model={0} effort={1} speed={2} week={3} 5h={4} elapsedMs={5}",
                r.Model, r.Effort, r.Speed, r.Week, r.FiveHours, elapsed.ElapsedMilliseconds);
            Check(r.Model != null && (NoWeek(r) || (r.Week.HasValue && r.ResetAt > Now)) &&
                (NoFive(r) || (r.FiveHours.HasValue && r.FiveHourResetAt > Now)), "live local data");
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
            CheckWindows(root, main, fork);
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
