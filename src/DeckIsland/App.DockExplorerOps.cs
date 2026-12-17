using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Threading;
using DeckIsland.Core;

namespace DeckIsland;

// Explorer's copy, move and delete dialogs report their progress to Explorer's own, hidden taskbar from inside explorer.exe, so the
// task service never hears it. While a new Dock's bar runs, each dialog's progress bar is read through UI Automation once a second
// and shown on the Explorer button. Not in Crest.
public partial class App
{
    private DispatcherTimer? _explorerOpsTimer;
    private Dictionary<long, DockProgress> _explorerOps = [];
    private bool _explorerOpsReading;

    private void StartExplorerOps()
    {
        _explorerOpsTimer ??= new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => ReadExplorerOps(), Dispatcher);
        _explorerOpsTimer.Start();
    }

    private void StopExplorerOps()
    {
        _explorerOpsTimer?.Stop();
        if (_explorerOps.Count == 0) return;
        _explorerOps = [];
        DockDecorChanged?.Invoke();
    }

    private void ReadExplorerOps()
    {
        if (_explorerOpsReading) return;
        var dialogs = new List<IntPtr>();
        for (IntPtr h = IntPtr.Zero; (h = FindWindowEx(IntPtr.Zero, h, "OperationStatusWindow", null)) != IntPtr.Zero;)
            if (IsWindowVisible(h)) dialogs.Add(h);
        if (dialogs.Count == 0 && _explorerOps.Count == 0) return;
        // UI Automation calls into explorer.exe and can stall, so it runs off the UI thread.
        _explorerOpsReading = true;
        Task.Run(() => dialogs.Select(h => (Handle: (long)h, Progress: DialogProgress(h))).Where(d => d.Progress is not null).ToDictionary(d => d.Handle, d => d.Progress!))
            .ContinueWith(t =>
            {
                _explorerOpsReading = false;
                var next = t.IsCompletedSuccessfully ? t.Result : [];
                if (next.Count == _explorerOps.Count && next.All(p => _explorerOps.GetValueOrDefault(p.Key) == p.Value)) return;
                _explorerOps = next;
                DockDecorChanged?.Invoke();
            }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private static DockProgress? DialogProgress(IntPtr dialog)
    {
        try
        {
            var bar = AutomationElement.FromHandle(dialog).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ProgressBar));
            if (bar?.GetCurrentPattern(RangeValuePattern.Pattern) is not RangeValuePattern range) return new DockProgress(DockProgressState.Indeterminate, 0);
            double span = range.Current.Maximum - range.Current.Minimum;
            return DockReplacementDecor.FromRange(range.Current.Value - range.Current.Minimum, span);
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or COMException)
        {
            return null; // The dialog closed while it was read.
        }
    }

    [DllImport("user32")] private static extern bool IsWindowVisible(IntPtr window);
}
