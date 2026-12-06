using System.Diagnostics;
using System.Reflection;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace ReadmeMedia;

// WPF's animation clock, held by the clips: every frame moves it on by exactly one frame's time, however long the frame takes to
// draw, so the panel's animations (opening, closing, page changes, fades, the weather's sky) come out at a true 30 frames a second.
// WPF asks its TimeManager's IClock for the time; that interface is internal, so the stand-in is a DispatchProxy.
public class FrameClock : DispatchProxy
{
    public TimeSpan Now;
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Now;
}

internal sealed partial class Renderer
{
    private object? _timeManager, _systemClock;
    private PropertyInfo? _clockProperty;
    private FrameClock? _frameClock;
    private long _lastFrameReal;

    private void HoldClock()
    {
        var core = typeof(Timeline).Assembly;
        var context = core.GetType("System.Windows.Media.MediaContext")!.GetMethod("From", Program.Any)!.Invoke(null, [Dispatcher.CurrentDispatcher])!;
        _timeManager = context.GetType().GetProperty("TimeManager", Program.Any)!.GetValue(context)!;
        _clockProperty = _timeManager.GetType().GetProperty("Clock", Program.Any)!;
        var clockType = core.GetType("System.Windows.Media.Animation.IClock")!;
        _systemClock = _clockProperty.GetValue(_timeManager)!;
        _frameClock = (FrameClock)DispatchProxy.Create(clockType, typeof(FrameClock));
        _frameClock.Now = (TimeSpan)clockType.GetProperty("CurrentTime")!.GetValue(_systemClock)!;
        _clockProperty.SetValue(_timeManager, _frameClock);
        _lastFrameReal = Stopwatch.GetTimestamp();
    }

    private void ReleaseClock()
    {
        if (_frameClock is null) return;
        _clockProperty!.SetValue(_timeManager, _systemClock);
        _frameClock = null;
    }

    // One frame on: WPF's clock moves by a frame, and the Agent Speed demo, which counts from Environment.TickCount64, has its start
    // moved by the real time the frame took beyond that, so it too runs on the clip's time.
    private void AdvanceClock()
    {
        var frame = TimeSpan.FromSeconds(1.0 / ClipFps);
        _frameClock!.Now += frame;
        long now = Stopwatch.GetTimestamp();
        long behind = (long)((now - _lastFrameReal) * 1000.0 / Stopwatch.Frequency - frame.TotalMilliseconds);
        _lastFrameReal = now;
        if (behind > 0 && (long)Program.Field(_deck, "_speedDemoStart")! is var start && start != 0) Program.SetField(_deck, "_speedDemoStart", start + behind);
        Program.Call(_timeManager!, "Tick", []);
    }
}
