using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Obj = System.Collections.Generic.Dictionary<string, object>;

namespace LocalPresence
{
    internal enum ActionKind
    {
        Sleeping, Thinking, Coding, Reading, Searching, Building, Debugging, Success, Error, Deploying
    }

    internal enum ActivityMode { Classic, Text, Animated }

    // Only these fixed labels and image names can leave the event reader.
    internal static class Activity
    {
        internal const string Classic = "Using Codex";
        internal const string Artwork = "https://raw.githubusercontent.com/tsushima52/codex-presence/34bd0d6fb73ab1d59eb9f3502cb47607b34b98ec/art/";

        internal static string Label(ActionKind action)
        {
            switch (action)
            {
                case ActionKind.Thinking: return "🧠 Thinking...";
                case ActionKind.Coding: return "⌨️ Writing code";
                case ActionKind.Reading: return "📖 Reading files";
                case ActionKind.Searching: return "🔍 Searching";
                case ActionKind.Building: return "⚙️ Working...";
                case ActionKind.Debugging: return "🐛 Debugging";
                case ActionKind.Success: return "✅ Task complete!";
                case ActionKind.Error: return "⚠️ Hit a snag";
                case ActionKind.Deploying: return "🚀 Shipping it";
                default: return "😴 Sleeping";
            }
        }

        internal static string Motion(ActionKind action)
        {
            switch (action)
            {
                case ActionKind.Thinking: return "thinking";
                case ActionKind.Sleeping:
                case ActionKind.Success: return "sleeping";
                default: return "typing";
            }
        }

        internal static string Details(ActivityMode mode, ActionKind action)
        {
            return mode == ActivityMode.Classic ? Classic : Label(action);
        }

        internal static string Image(ActivityMode mode, ActionKind action, bool custom)
        {
            if (mode == ActivityMode.Animated) return Artwork + Motion(action) + ".gif";
            return custom ? "codex_logo" : Worker.LogoUrl;
        }
    }

    // Per-session memory is limited to categories and timestamps. Do not retain
    // arguments, paths, output, messages, IDs or reasoning text here.
    internal sealed class ActivityTracker
    {
        const long Second = TimeSpan.TicksPerSecond;
        internal long Last { get; private set; }
        long actionTime;
        ActionKind action;
        bool ended;

        internal bool InProgress(long ticks)
        {
            return !ended && At(ticks) != ActionKind.Sleeping;
        }

        internal ActionKind At(long ticks)
        {
            if (Last <= 0 || Last > ticks + 5 * Second || ticks - Last >= 180 * Second)
                return ActionKind.Sleeping;
            if (ended || action == ActionKind.Error)
                return ticks - actionTime < 20 * Second ? action : ActionKind.Sleeping;
            // Keep short operations visible between polls, but don't leave a
            // stale tool label indefinitely while Codex is reasoning.
            if (ticks - actionTime >= 35 * Second) return ActionKind.Thinking;
            return action;
        }

        static object Get(Obj obj, string key)
        {
            object v;
            return obj != null && obj.TryGetValue(key, out v) ? v : null;
        }
        static string Text(Obj obj, string key) { return Get(obj,key) as string ?? ""; }

        void Set(long time, ActionKind next, bool terminal = false)
        {
            Last = actionTime = time;
            ended = terminal;
            action = next;
        }
        void Think(long time)
        {
            if (ended) return;
            Last = time;
            if (time - actionTime >= 8 * Second || action == ActionKind.Thinking)
                Set(time, ActionKind.Thinking);
        }

        internal void Observe(long time, string type, Obj payload)
        {
            if (time < Last || payload == null) return;
            string detail = Text(payload, "type");
            if (type == "turn_context") { Set(time, ActionKind.Thinking); return; }
            if (type == "event_msg")
            {
                switch (detail)
                {
                    case "user_message":
                    case "task_started":
                    case "turn_started":
                        Set(time, ActionKind.Thinking); break;
                    case "agent_reasoning":
                    case "agent_message":
                        Think(time); break;
                    case "task_complete":
                    case "turn_completed":
                        string status = Text(payload,"status");
                        if (status == "cancelled" || status == "interrupted" || status == "aborted")
                            Set(time,ActionKind.Sleeping,true);
                        else Set(time, Failed(payload) ? ActionKind.Error : ActionKind.Success, true);
                        break;
                    case "turn_aborted":
                    case "task_aborted":
                        Set(time, ActionKind.Sleeping, true); break;
                    case "task_failed":
                    case "turn_failed":
                        Set(time, ActionKind.Error, true); break;
                    case "error":
                        Set(time, ActionKind.Error); break;
                    case "web_search_begin":
                    case "web_search_end":
                        Set(time, ActionKind.Searching); break;
                    case "patch_apply_begin":
                    case "patch_apply_end":
                        Set(time, Failed(payload) ? ActionKind.Error : ActionKind.Coding); break;
                    case "exec_command_begin":
                    case "exec_command_end":
                        Set(time, CommandStatus(payload)); break;
                    case "item_started":
                    case "item_completed":
                        Item(time, Get(payload,"item") as Obj); break;
                }
            }
            else if (type == "response_item")
            {
                switch (detail)
                {
                    case "reasoning": Think(time); break;
                    case "message":
                        if (Text(payload,"role") == "assistant") Think(time);
                        break;
                    case "web_search_call": Set(time,ActionKind.Searching); break;
                    case "function_call":
                    case "custom_tool_call":
                        Tool(time, payload); break;
                }
            }
        }

        static bool Failed(Obj obj)
        {
            string status = Text(obj,"status");
            return status == "failed" || status == "error" || Object.Equals(Get(obj,"success"),false);
        }

        void Item(long time, Obj item)
        {
            if (item == null) return;
            string kind = Text(item,"type");
            if (kind == "CommandExecution") { Set(time,CommandStatus(item)); return; }
            if (Failed(item)) { Set(time,ActionKind.Error); return; }
            switch (kind)
            {
                case "FileChange": Set(time,ActionKind.Coding); break;
                case "ImageView": Set(time,ActionKind.Reading); break;
                case "WebSearch": Set(time,ActionKind.Searching); break;
                case "Extension":
                    if (Text(item,"kind") == "web.search") Set(time,ActionKind.Searching);
                    break;
                case "McpToolCall":
                    Set(time, Object.Equals(Get(item,"readOnlyHint"),true) ? ActionKind.Reading : ActionKind.Building);
                    break;
                case "Reasoning": Think(time); break;
            }
        }

        // Match a small list of tool verbs, never free-form conversational text.
        static readonly Regex ToolCall = new Regex(
            @"\btools\.(apply_patch|web__run|view_image|exec_command|write_stdin|image_gen__imagegen)\s*\(",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(30));
        static readonly Regex CmdField = new Regex(
            @"\bcmd[""']?\s*:\s*[""'`]", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(30));

        void Tool(long time, Obj p)
        {
            string name = Text(p, "name");
            string input = Text(p, "input");
            if (name == "exec")
            {
                input = Limit(input,4096);
                var method = ToolCall.Match(input);
                if (method.Success)
                {
                    name = method.Groups[1].Value;
                    if (name == "exec_command")
                    {
                        var cmd = CmdField.Match(input,method.Index + method.Length);
                        if (cmd.Success)
                        {
                            Set(time, Classify(input.Substring(cmd.Index + cmd.Length)));
                            return;
                        }
                    }
                }
            }
            switch (name)
            {
                case "apply_patch": case "write_file": case "edit_file": case "replace_file":
                    Set(time,ActionKind.Coding); break;
                case "view_image": case "read_file": case "list_files": case "open_file":
                    Set(time,ActionKind.Reading); break;
                case "web__run": case "web_search": case "search": case "grep": case "search_files":
                    Set(time,ActionKind.Searching); break;
                case "run_tests": case "debug": Set(time,ActionKind.Debugging); break;
                case "deploy": case "publish": Set(time,ActionKind.Deploying); break;
                case "exec_command": case "shell_command": case "shell":
                    var arguments = Get(p,"arguments") as Obj;
                    if (arguments == null)
                    {
                        string raw = Text(p,"arguments");
                        if (raw.Length > 0 && raw.Length <= 16384)
                            arguments = new JavaScriptSerializer { RecursionLimit=10, MaxJsonLength=16384 }
                                .DeserializeObject(raw) as Obj;
                    }
                    Set(time, CommandStatus(arguments)); break;
                case "write_stdin": case "wait": case "wait_agent":
                    if (!ended) Last = time;
                    break;
                default: Set(time,ActionKind.Building); break;
            }
        }

        static string Limit(string text, int max)
        {
            return text.Length <= max ? text : text.Substring(0,max);
        }
        static ActionKind CommandStatus(Obj item)
        {
            object cmd = Get(item,"command") ?? Get(item,"cmd");
            var parts = cmd as object[];
            string text = cmd as string ?? "";
            if (parts != null && parts.Length > 0)
            {
                text = parts[0] as string ?? "";
                bool shell = false;
                for (int i=1;i<Math.Min(8,parts.Length-1);i++)
                {
                    string arg = (parts[i] as string ?? "").ToLowerInvariant();
                    if (arg == "-command" || arg == "-c" || arg == "-lc" || arg == "/c")
                    {
                        text = parts[i+1] as string ?? "";
                        shell = true;
                        break;
                    }
                }
                if (!shell)
                    for (int i=1; i<Math.Min(parts.Length,5); i++) text += " " + Limit(parts[i] as string ?? "",128);
            }
            var result = Classify(text);
            var parsed = Get(item,"parsed_cmd") as object[];
            if (parsed != null && parsed.Length > 0 && result == ActionKind.Building)
            {
                string cmdType = Text(parsed[0] as Obj,"type");
                if (cmdType == "read" || cmdType == "listFiles") result = ActionKind.Reading;
                if (cmdType == "search") result = ActionKind.Searching;
            }
            object code = Get(item,"exit_code");
            bool nonZero = (code is int || code is long) && Convert.ToInt64(code) != 0;
            // grep and rg use exit code 1 to mean no matches.
            if (result == ActionKind.Searching && Object.Equals(code,1)) return result;
            return Failed(item) || nonZero ? ActionKind.Error : result;
        }

        static readonly Regex Verbs = new Regex(
            @"(?:\A|[\r\n;|&]|\$\()\s*(?:&\s*)?(?:[\w./:\\-]+[/\\])?(?:" +
            @"(?<ship>git\s+push|gh\s+release\s+create|npm\s+publish|docker\s+push|(?:wrangler|vercel|firebase|netlify|flyctl|kubectl)\s+(?:deploy|apply|publish)|dotnet\s+publish)|" +
            @"(?<test>pytest|python(?:3)?\s+-m\s+(?:pytest|unittest)|dotnet\s+test|(?:npm|yarn|pnpm|cargo|go)\s+(?:run\s+)?test|jest|vitest|ctest|gdb|lldb|debugger|pester|invoke-pester)|" +
            @"(?<build>build(?:\.ps1|\.cmd)?|msbuild|cmake|gradle|make|mvn|csc|gcc|g\+\+|dotnet\s+build|(?:npm|pnpm|yarn|cargo|go)\s+(?:run\s+)?build)|" +
            @"(?<write>set-content|add-content|out-file|new-item|tee-object|apply_patch|mkdir|touch|sed\s+-i)|" +
            @"(?<search>rg|grep|findstr|select-string|git\s+grep|find|where-object)|" +
            @"(?<read>get-content|get-childitem|get-item|get-location|test-path|type|ls|dir|cat|head|tail|less|more|pwd|git\s+(?:show|diff|status|log))" +
            @")(?:\.exe)?(?=\s|$|[;|&""'])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(35));

        internal static ActionKind Classify(string command)
        {
            var result = ActionKind.Building;
            try
            {
                foreach (Match m in Verbs.Matches(Limit(command ?? "",4096)))
                {
                    if (m.Groups["ship"].Success) return ActionKind.Deploying;
                    if (m.Groups["test"].Success) return ActionKind.Debugging;
                    if (m.Groups["build"].Success) return ActionKind.Building;
                    if (m.Groups["write"].Success) result = ActionKind.Coding;
                    else if (m.Groups["search"].Success && result != ActionKind.Coding) result = ActionKind.Searching;
                    else if (m.Groups["read"].Success && result == ActionKind.Building) result = ActionKind.Reading;
                }
            }
            catch (RegexMatchTimeoutException) { return ActionKind.Building; }
            return result;
        }
    }
}
