using DeckIsland.Core;

namespace DeckIsland.Native;

// The network's speed twice a second, for the bar's Card Network: SystemSampler reads the whole machine and at most once a second.
// Runs while a card watches, and a little longer, so a bar drawn again (its card gone and back) keeps the chart.
internal static class NetworkPulse
{
    public const int Points = 60;
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(500);
    private const int LingerTicks = 6;
    private static readonly object Gate = new();
    private static readonly Queue<(double Down, double Up)> History = new(Points);
    private static readonly NetworkProvider Provider = new();
    private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
    private static Timer? _timer;
    private static int _watchers, _idle;

    /// <summary>One reading: when it was taken, the speeds in bytes a second (null while there is none), and the last ones, oldest first.</summary>
    public sealed record Reading(DateTimeOffset Time, double? Down, double? Up, IReadOnlyList<double> Downs, IReadOnlyList<double> Ups);
    public static Reading Latest { get; private set; } = new(default, null, null, [], []);
    /// <summary>After each reading, on a pool thread.</summary>
    public static event Action? Updated;

    public static void Watch()
    {
        lock (Gate) { _watchers++; _idle = 0; _timer ??= new Timer(_ => Tick(), null, TimeSpan.Zero, Interval); }
    }

    public static void Unwatch() { lock (Gate) _watchers--; }

    private static void Tick()
    {
        // A tick that finds the last one still reading is left out.
        if (!Monitor.TryEnter(Gate)) return;
        try
        {
            if (_timer is null) return;
            if (_watchers > 0) _idle = 0;
            else if (++_idle > LingerTicks)
            {
                _timer.Dispose(); _timer = null;
                Provider.Forget(); History.Clear(); Latest = new(default, null, null, [], []);
                return;
            }
            NetworkSample? sample = Provider.Sample(Clock.Elapsed.TotalSeconds).OrDefault;
            if (sample is not null)
            {
                if (History.Count == Points) History.Dequeue();
                History.Enqueue((sample.DownBytesPerSecond, sample.UpBytesPerSecond));
            }
            Latest = new(DateTimeOffset.UtcNow, sample?.DownBytesPerSecond, sample?.UpBytesPerSecond, [.. History.Select(r => r.Down)], [.. History.Select(r => r.Up)]);
        }
        // An exception on a pool thread would end the app; the card keeps its last figures.
        catch (Exception ex) when (ex is not OutOfMemoryException) { MonitorLog.Note("network pulse", ex); return; }
        finally { Monitor.Exit(Gate); }
        Updated?.Invoke();
    }
}
