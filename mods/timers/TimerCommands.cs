// DeckIsland addition to the timers module ported from BrimDeck (MoFeng2223/BrimDeck).
using DeckIsland.Modules;

namespace DeckIsland.Timers;

// The commands DeckIsland's Widgets-page Pomodoro tile, Dock bar and shortcuts run through the public command API:
// "pomodoro" / "countdown" / "stopwatch" start or pause/resume that mode, "lap" / "reset" act on a running stopwatch,
// "arm-stopwatch" / "arm-countdown" select the Timers page tab, "stop" ends the session, "adjust" changes focus length.
internal sealed class TimerCommand(TimerWorkspace workspace, string action) : IModuleCommand
{
    internal static readonly string[] Actions = ["pomodoro", "countdown", "stopwatch", "lap", "reset", "arm-stopwatch", "arm-countdown", "stop", "adjust"];
    public ModuleCommand Descriptor => action switch
    {
        "pomodoro" => new("开始或暂停番茄钟", "Start or pause Pomodoro"),
        "countdown" => new("开始或暂停倒计时", "Start or pause Countdown"),
        "stopwatch" => new("开始或暂停秒表", "Start or pause Stopwatch"),
        "lap" => new("秒表计次", "Stopwatch lap"),
        "reset" => new("重置秒表", "Reset stopwatch"),
        "arm-stopwatch" => new("打开秒表页", "Open stopwatch tab"),
        "arm-countdown" => new("打开倒计时页", "Open countdown tab"),
        "stop" => new("结束计时", "End timer"),
        _ => new("调整专注时长", "Adjust focus length") { Parameters = ["minutes"] }
    };
    private TimerMode Mode => action switch
    {
        "countdown" or "arm-countdown" => TimerMode.Countdown,
        "stopwatch" or "arm-stopwatch" or "lap" or "reset" => TimerMode.Stopwatch,
        _ => TimerMode.Pomodoro,
    };
    public bool CanExecute => action switch
    {
        "lap" => workspace.Timer.CanLap,
        "reset" => workspace.Timer.Active && workspace.Timer.Mode == TimerMode.Stopwatch,
        "arm-stopwatch" or "arm-countdown" => workspace.Options.Allows(Mode),
        "pomodoro" or "countdown" or "stopwatch" => workspace.Options.Allows(Mode) && (!workspace.Timer.Active || workspace.Timer.Mode == Mode),
        "adjust" => true,
        _ => true,
    };
    public Task<ModuleCommandResult> ExecuteAsync(IReadOnlyDictionary<string, string>? parameters, CancellationToken cancellation)
    {
        var timer = workspace.Timer;
        switch (action)
        {
            case "countdown":
            case "pomodoro":
            case "stopwatch":
                if (!timer.Active) { workspace.Options.Mode = Mode; timer.Start(Mode, workspace.Options); }
                else if (timer.Running) timer.Pause();
                else timer.Resume();
                break;
            case "lap": timer.Lap(); break;
            case "reset": timer.ResetStopwatch(); break;
            case "arm-stopwatch":
            case "arm-countdown":
                workspace.Options.Mode = Mode; workspace.SaveOptions();
                break;
            case "stop": timer.Stop(); break;
            default:
                if (parameters?.GetValueOrDefault("minutes") is not { } text || !int.TryParse(text, out int minutes))
                    return Task.FromResult(ModuleCommandResult.Rejected("需要分钟数。", "A number of minutes is needed."));
                workspace.Options.FocusMinutes += minutes; workspace.SaveOptions();
                break;
        }
        return Task.FromResult(ModuleCommandResult.Completed);
    }
}
