using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Globalization;
using System.Web.Script.Serialization;
using LocalPresence;

internal static class ActivityTest
{
    static int checks;
    static readonly long Start = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 150;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    static readonly Encoding Utf8 = new UTF8Encoding(false);
    static string file;
    static Telemetry reader;
    static void Check(bool ok,string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }
    static string Event(long offset,string type,object payload)
    {
        var time = DateTimeOffset.FromUnixTimeSeconds(Start+offset).UtcDateTime;
        return Json.Serialize(new { timestamp=time.ToString("o",CultureInfo.InvariantCulture),ordinal=8,type=type,payload=payload }) + "\n";
    }
    static string Meta(bool child)
    {
        return Event(-30,"session_meta",new {originator="Codex Desktop",thread_source=child?"subagent":"user", source="vscode"});
    }
    static void Expect(long offset,string type,object payload,ActionKind expected)
    {
        File.AppendAllText(file,Event(offset,type,payload),Utf8);
        var actual=reader.Read(Start+offset).Action;
        Check(actual==expected, "Expected "+expected+" at "+offset+", got "+actual);
    }
    static object Command(string cmd,int code)
    {
        return new {type="item_completed",item=new {type="CommandExecution",command=new [] {"pwsh.exe","-NoProfile","-Command",cmd},
            exit_code=code,status=code==0?"completed":"failed"}};
    }
    static void Run(string root)
    {
        var day = DateTimeOffset.FromUnixTimeSeconds(Start).UtcDateTime.ToString("yyyy/MM/dd",CultureInfo.InvariantCulture);
        string folder=Path.Combine(root,"sessions",day);
        Directory.CreateDirectory(folder);
        file=Path.Combine(folder,"rollout-main.jsonl");
        File.WriteAllText(file,Meta(false),Utf8);
        reader=new Telemetry(root,true);
        Check(reader.Read(Start).Action==ActionKind.Sleeping,"No prior activity");
        Expect(1,"event_msg",new { type="task_started" },ActionKind.Thinking);
        Expect(2,"turn_context",new { model="gpt-6.3-astra", effort="ultra" },ActionKind.Thinking);
        Expect(3,"response_item",new {type="reasoning"},ActionKind.Thinking);
        Expect(4,"response_item",new {type="custom_tool_call",name="exec",input="await tools.apply_patch('secret path')"},ActionKind.Coding);
        Expect(5,"response_item",new {type="reasoning"},ActionKind.Coding);
        Expect(6,"event_msg",new {type="item_completed",item=new {type="FileChange",status="completed"}},ActionKind.Coding);
        Expect(7,"event_msg",Command("Get-Content 'private.txt'",0),ActionKind.Reading);
        Expect(8,"event_msg",Command("Get-ChildItem; rg -n 'secret'",0),ActionKind.Searching);
        Expect(9,"event_msg",Command("rg 'secret'",1),ActionKind.Searching);
        Expect(10,"event_msg",Command("dotnet build",0),ActionKind.Building);
        Expect(11,"event_msg",Command("dotnet test",0),ActionKind.Debugging);
        Expect(12,"event_msg",Command("git push origin main",0),ActionKind.Deploying);
        Expect(13,"event_msg",Command("npm run build",2),ActionKind.Error);
        Expect(15,"event_msg",new { type="item_completed",item=new {type="Extension",kind="web.search"} },ActionKind.Searching);
        Expect(16,"event_msg",new {type="item_completed",item=new {type="ImageView"}},ActionKind.Reading);
        Expect(17,"response_item",new {type="function_call",name="exec_command",arguments=Json.Serialize(new {cmd="pytest -q"})},ActionKind.Debugging);
        Expect(18,"response_item",new {type="custom_tool_call",name="exec",input="await tools.exec_command({cmd:\u0060npm run build\u0060})"},ActionKind.Building);
        Expect(19,"response_item",new {type="custom_tool_call",name="exec",input="await tools.web__run({})"},ActionKind.Searching);
        Expect(20,"event_msg",new {type="task_complete",duration_ms=2345},ActionKind.Success);
        Expect(21,"event_msg",new {type="thread_settings_applied"},ActionKind.Success);
        Check(reader.Read(Start+39).Action==ActionKind.Success,"Success held for 20s");
        Check(reader.Read(Start+40).Action==ActionKind.Sleeping,"Sleep after completion");
        Expect(42,"event_msg",new {type="user_message",message="git push tools.apply_patch task_complete SECRET"},ActionKind.Thinking);
        Expect(43,"response_item",new {type="message",role="user",content="git push secret"},ActionKind.Thinking);
        Expect(44,"response_item",new {type="function_call_output",output="tools.apply_patch secret"},ActionKind.Thinking);
        Expect(45,"event_msg",new {type="turn_aborted",reason="interrupted"},ActionKind.Sleeping);
        Expect(46,"event_msg",new {type="task_started"},ActionKind.Thinking);
        Expect(47,"event_msg",new {type="error",message="secret"},ActionKind.Error);
        Expect(48,"event_msg",new {type="turn_failed"},ActionKind.Error);
        Check(reader.Read(Start+69).Action==ActionKind.Sleeping,"Sleep after failure");
        Expect(71,"event_msg",new {type="task_started"},ActionKind.Thinking);
        Expect(72,"event_msg",Command("cat private.txt",0),ActionKind.Reading);
        string child=Path.Combine(folder,"rollout-agent.jsonl");
        File.WriteAllText(child,Meta(true)+Meta(false)+Event(73,"event_msg",Command("git push",0)),Utf8);
        Check(reader.Read(Start+74).Action==ActionKind.Reading,"Skip inherited parent metadata");
        Check(new Telemetry(root).Read(Start+74).Action==ActionKind.Sleeping,"Disabled mode ignores actions");
        string other = Path.Combine(folder,"rollout-other.jsonl");
        File.WriteAllText(other,Meta(false)+Event(75,"event_msg",new {type="task_complete"}),Utf8);
        Check(reader.Read(Start+76).Action==ActionKind.Reading,"An unrelated completion must not hide an ongoing task");
        File.Delete(other);
        Check(reader.Read(Start+111).Action==ActionKind.Thinking,"Expire stale commands");
        Check(reader.Read(Start+254).Action==ActionKind.Sleeping,"Sleep after inactivity");
        File.Delete(child);
        File.Delete(file);
        for (var dir=new DirectoryInfo(folder);dir.FullName!=root;dir=dir.Parent) dir.Delete(false);
    }

    static int Main()
    {
        string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-actions-"+Guid.NewGuid().ToString("N"));
        try
        {
            Run(root);
            string[] labels={"😴 Sleeping","🧠 Thinking...","⌨️ Writing code","📖 Reading files","🔍 Searching","⚙️ Working...",
                "🐛 Debugging","✅ Task complete!","⚠️ Hit a snag","🚀 Shipping it"};
            var values=Enum.GetValues(typeof(ActionKind)).Cast<ActionKind>().ToArray();
            Check(values.Length==10,"Complete state list");
            foreach (var kind in values)
            {
                string motion = kind==ActionKind.Thinking ? "thinking" :
                    kind==ActionKind.Success || kind==ActionKind.Sleeping ? "sleeping" : "typing";
                Check(Activity.Details(ActivityMode.Animated,kind)==labels[(int)kind],"Label "+kind);
                Check(Activity.Details(ActivityMode.Text,kind)==labels[(int)kind],"Text-only "+kind);
                Check(Activity.Image(ActivityMode.Animated,kind,false)==Activity.Artwork+motion+".gif","GIF "+kind);
                Check(Activity.Image(ActivityMode.Text,kind,true)=="codex_logo","Custom asset "+kind);
                Check(Activity.Details(ActivityMode.Classic,kind)=="Using Codex","Classic "+kind);
            }
            Console.WriteLine("PASS  {0} activity, privacy and animation checks",checks);
            return 0;
        }
        catch (Exception e) { Console.WriteLine(e); return 1; }
        finally { if (Directory.Exists(root) && Directory.GetFileSystemEntries(root).Length==0) Directory.Delete(root,false); }
    }
}
