namespace DeckIsland.Core;

/// <summary>What the brightness of several screens needs besides Windows' calls.</summary>
public static class DockBrightness
{
    /// <summary>The WMI name of a monitor's device path: \\?\DISPLAY#LEN4230#4&amp;1690…#{…} is DISPLAY\LEN4230\4&amp;1690… there, with an index after it.</summary>
    public static bool Same(string path, string instance)
    {
        var parts = path.Split('#');
        if (parts.Length < 3) return false;
        int index = instance.LastIndexOf('_');
        return string.Equals($@"DISPLAY\{parts[1]}\{parts[2]}", index > 0 ? instance[..index] : instance, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A monitor's own value, 0 to its maximum, in percent; null when its answer makes no sense.</summary>
    public static int? Percent(uint value, uint maximum) => maximum == 0 || value > maximum ? null : (int)Math.Round(value * 100.0 / maximum);

    public static uint Raw(int percent, uint maximum) => (uint)Math.Round(Math.Clamp(percent, 0, 100) * (double)maximum / 100);

    /// <summary>Screens of one name get a number: Dell 1, Dell 2.</summary>
    public static IReadOnlyList<string> Names(IReadOnlyList<string> names) =>
        [.. names.Select((name, i) => names.Count(n => n == name) > 1 ? $"{name} {names.Take(i + 1).Count(n => n == name)}" : name)];
}

/// <summary>Runs a slow write off the caller's thread, one at a time; of the values sent meanwhile only the newest is written.</summary>
public sealed class NewestWrite<T>(Action<T> write)
{
    private readonly object _gate = new();
    private (T Value, bool Waiting) _next;
    private bool _running;

    public void Send(T value)
    {
        lock (_gate)
        {
            _next = (value, true);
            if (_running) return;
            _running = true;
        }
        Task.Run(Drain);
    }

    private void Drain()
    {
        for (; ; )
        {
            T value;
            lock (_gate)
            {
                if (!_next.Waiting) { _running = false; return; }
                value = _next.Value;
                _next = default;
            }
            try { write(value); }
            catch { lock (_gate) _running = false; throw; }
        }
    }
}
