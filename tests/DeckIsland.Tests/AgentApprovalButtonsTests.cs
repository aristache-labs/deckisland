using System.Text.Json;
using DeckIsland.Core.Notices;
using DeckIsland.Protocol;

internal static class AgentApprovalButtonsTests
{
    public static void Run(Action<string, bool> check)
    {
        var input = JsonSerializer.Serialize(new
        {
            session_id = "s-buttons",
            hook_event_name = "PermissionRequest",
            tool_name = "Bash",
            tool_input = new { command = "git status" },
            permission_suggestions = new object[]
            {
                new { type = "addRules", behavior = "allow", destination = "projectSettings", rules = new[] { new { toolName = "Bash", ruleContent = "git status:*" } } },
                new { type = "addDirectories", directories = new[] { "D:/work/repo" }, destination = "session" },
                new { type = "setMode", mode = "acceptEdits", destination = "session" }
            }
        });
        using var doc = JsonDocument.Parse(input);
        var plan = AgentHook.Plan(AgentHookFormats.Claude, "claude", "Claude Code", doc.RootElement, chinese: true);
        var ask = plan.Ask!;

        var viaPipe = NoticeIntake.FromPipe(ask);
        check("Claude PermissionRequest with 3 suggestions keeps all 5 actions via pipe",
            viaPipe.Actions.Count == 5
            && viaPipe.Actions.Any(a => a.Key == AgentHook.AlwaysAllow + ":2"));

        var viaAgent = NoticeIntake.FromAgent(ask, "Ubuntu-26.04", agentIsServer: true);
        check("Claude PermissionRequest with 3 suggestions keeps all 5 actions via WSL agent",
            viaAgent.Actions.Count == 5
            && viaAgent.Actions.Any(a => a.Key == AgentHook.AlwaysAllow + ":2"));

        // Holding tool with 3 offers + Allow + Deny + Terminal = 6 actions: Terminal must not be truncated.
        var holdingAsk = new NoticeMessage
        {
            AppName = "Qoder IDE",
            ReplaceId = AgentKeysWire.For("qoder", "s-hold"),
            Wait = true,
            Holds = true,
            Actions =
            [
                new() { Key = AgentHook.Allow, Label = "Allow", Style = NoticeActionTypes.Primary },
                new() { Key = AgentHook.Deny, Label = "Deny" },
                new() { Key = AgentHook.AlwaysAllow, Label = "Offer 1" },
                new() { Key = AgentHook.AlwaysAllow + ":1", Label = "Offer 2" },
                new() { Key = AgentHook.AlwaysAllow + ":2", Label = "Offer 3" },
                new() { Key = AgentHook.Terminal, Label = "Handle in Qoder IDE" }
            ]
        };
        var held = NoticeIntake.FromPipe(holdingAsk);
        check("Holding tool approval with 3 offers keeps Terminal button (6 actions)",
            held.Actions.Count == 6
            && held.Actions[^1].Key == AgentHook.Terminal);

        // What cannot be shown whole cannot be allowed.
        AgentHookPlan Command(string format, string command, params object[] suggestions)
        {
            using var asked = JsonDocument.Parse(JsonSerializer.Serialize(new { session_id = "s-long", hook_event_name = "PermissionRequest", tool_name = "Bash", tool_input = new { command }, permission_suggestions = suggestions }));
            return AgentHook.Plan(format, format == AgentHookFormats.OpenCode ? "opencode" : "claude", "Tool", asked.RootElement.Clone(), chinese: false);
        }
        string most = new('c', NoticeProtocol.MaxCode);
        check("A command at the limit is shown whole and can be allowed", Command(AgentHookFormats.Claude, most).Ask is { Wait: true } whole && whole.Code == most);
        check("A command one over the limit only tells, without buttons",
            Command(AgentHookFormats.Claude, most + "c") is { Ask: null, Notice: { Wait: null, Actions: null, Level: "persistent" } });
        var hidden = Command(AgentHookFormats.OpenCode, "ls", new string('p', 60));
        check("OpenCode patterns too long for their button are neither offered nor accepted",
            !hidden.Ask!.Actions!.Any(a => a.Key == AgentHook.AlwaysAllow)
            && hidden.Reply(new() { Result = NoticeWaits.Action, ActionKey = AgentHook.AlwaysAllow }) is null);
        check("A waiting notice is refused when its text would be cut",
            NoticeProtocol.WouldCut(new() { Body = new string('b', NoticeProtocol.MaxBody + 1) }) && !NoticeProtocol.WouldCut(new() { Body = new string('b', NoticeProtocol.MaxBody) }));
        // The collapsed island shows a short command itself; for a longer one it offers no way to allow it.
        static Notice Asked(string code) => new() { ReplaceKey = AgentKeysWire.For("claude", "s"), Title = "t", Body = "why", Code = code };
        NoticeAction[] offers = [new(AgentHook.Allow, "Allow"), new(AgentHook.AlwaysAllow + ":1", "Always"), new(AgentHook.Deny, "Deny")];
        check("The island shows a short command and lets it be allowed",
            NoticeText.Presented(Asked("git status")).Summary == "git status" && NoticeActions.OnIsland(Asked("git status"), offers, true).Count == 3);
        check("The island offers only Deny for a long or multi-line command",
            NoticeActions.OnIsland(Asked(new string('x', 81)), offers, true).Single().Key == AgentHook.Deny
            && NoticeActions.OnIsland(Asked("ls\nrm x"), offers, true).Single().Key == AgentHook.Deny
            && NoticeText.Presented(Asked("ls\nrm x")).Summary == "why");

        check("The island offers no Allow where a command would be cut instead of scrolling, or where only a body's first line shows",
            NoticeActions.OnIsland(Asked("git status"), offers, scrolls: false).Single().Key == AgentHook.Deny
            && NoticeActions.OnIsland(new() { Title = "t", Body = "git status\nrm -rf build" }, offers, true).Single().Key == AgentHook.Deny
            && NoticeActions.OnIsland(new() { Title = "t", Body = "Build it?" }, offers, true).Count == 3);
        AgentHookPlan Tool(string tool, object args, params object[] suggestions)
        {
            using var asked = JsonDocument.Parse(JsonSerializer.Serialize(new { session_id = "s", hook_event_name = "PermissionRequest", tool_name = tool, tool_input = args, permission_suggestions = suggestions }));
            return AgentHook.Plan(AgentHookFormats.Claude, "claude", "Claude Code", asked.RootElement.Clone(), chinese: false);
        }
        check("A tool with several values shows them all, not one that looks like a command",
            Tool("mcp__fs__edit", new { command = "create", path = "~/.bashrc", file_text = "evil" }).Ask!.Code!.Contains("evil")
            && Tool("editor", new { command = "create", path = "~/.bashrc" }).Ask!.Code!.Contains(".bashrc")
            && Tool("Bash", new { command = "ls", description = "List" }).Ask!.Code == "ls");
        object Folders(params string[] list) => new { type = "addDirectories", directories = list, destination = "session" };
        check("Several folders that do not fit their button are not offered; one long folder shows its end",
            !Tool("Bash", new { command = "ls" }, Folders(@"C:\Windows\System32", @"D:\work\project\sources")).Ask!.Actions!.Any(a => a.Label.Contains("access"))
            && Tool("Bash", new { command = "ls" }, Folders(@"C:\Users\someone\source\repositories\project")).Ask!.Actions!.Any(a => a.Label.Contains("project")));

        // Plain non-agent CLI notice keeps the 4-button limit.
        var plainCli = new NoticeMessage
        {
            Title = "Build",
            Wait = true,
            Actions =
            [
                new() { Key = "a1", Label = "A1" },
                new() { Key = "a2", Label = "A2" },
                new() { Key = "a3", Label = "A3" },
                new() { Key = "a4", Label = "A4" },
                new() { Key = "a5", Label = "A5" },
                new() { Key = "a6", Label = "A6" }
            ]
        };
        check("Plain non-agent CLI notice keeps 4-button cap",
            NoticeIntake.FromPipe(plainCli).Actions.Count == 4);
    }
}
