// DeckIsland addition to the timers module ported from BrimDeck (MoFeng2223/BrimDeck).
using DeckIsland.Modules;

namespace DeckIsland.Timers;

// The commands DeckIsland's Widgets-page Pomodoro tile (and any shortcut the user binds) runs through the public command API:
// "pomodoro" starts a Pomodoro or pauses/resumes the running timer, "stop" ends it, "adjust" changes the focus length by
// the "minutes" parameter.
internal sealed class TimerCommand(TimerWorkspace workspace, string action) : IModuleCommand
{
    internal static readonly string[] Actions = ["pomodoro", "stop", "adjust"];
    public ModuleCommand Descriptor => action switch
    {
        "pomodoro" => new("开始或暂停番茄钟", "Start or pause Pomodoro"),
        "stop" => new("结束计时", "End timer"),
        _ => new("调整专注时长", "Adjust focus length") { Parameters = ["minutes"] }
    };
    public bool CanExecute => action != "pomodoro" || workspace.Timer.Active || workspace.Options.Allows(TimerMode.Pomodoro);
    public Task<ModuleCommandResult> ExecuteAsync(IReadOnlyDictionary<string, string>? parameters, CancellationToken cancellation)
    {
        var timer = workspace.Timer;
        switch (action)
        {
            case "pomodoro":
                if (!timer.Active) { workspace.Options.Mode = TimerMode.Pomodoro; timer.Start(TimerMode.Pomodoro, workspace.Options); }
                else if (timer.Running) timer.Pause();
                else timer.Resume();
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
