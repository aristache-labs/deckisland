using System.Windows;
using DeckIsland.Core;

namespace DeckIsland;

// The system monitor page for the taskbar's panel (DockReplacementBar.Hardware): the same MonitorView the island's page is, fitted to
// the room the panel gives it. While it is on screen it asks the sampler for what the page shows (DockMonitor, joined into UpdateMonitorDemand).
public partial class MainWindow
{
    // What the taskbar's open monitor panel reads; null while none is open.
    internal (ExpandedDemand Demand, bool Power)? DockMonitor;

    internal FrameworkElement DockMonitorPage(double width, double height)
    {
        var sensors = MonitorSensors();
        var plan = ExpandedLayout.For(ExpandedMonitor.Shown(Settings.ExpandedReadings), width - MonitorView.CardChromeWidth, height - MonitorView.CardChromeHeight,
            new ExpandedContent(sensors.Drives, sensors.Power), null, Settings.MonitorMain, null);
        MonitorView? view = null;
        // The sort is applied to the island's own pages by SortProcesses; this page is not one of them, so it takes the new sort here.
        void Sort(ProcessSort sort) { SortProcesses(sort); view?.SetSort(sort); }
        view = new MonitorView(plan, MonitorThemeColors.For(Settings, Look), Settings.MonitorMain, Settings.MonitorSort, Settings.MonitorProcessView,
            SwitchMonitorMain, Sort, hold => { if (_app.Monitor is { } sampler) sampler.HoldProcesses = hold; }, SwitchMonitorGpu,
            Settings.MonitorTemperatures, sensors.Small, PowerBlockFor(false), MonitorMessage(plan), Settings.CoreDisplay, ShowAnchoredMenu,
            [.. ExpandedMonitor.Normalize(Settings.ExpandedReadings).Select(reading => reading.Item)], Settings.ExpandedUnderList)
        { Width = width, Height = height };
        void Updated(MonitorSnapshot snapshot) => view.Update(snapshot, MonitorMotion);
        view.Loaded += (_, _) =>
        {
            _app.MonitorUpdated += Updated;
            DockMonitor = (plan.Demand(Settings.MonitorTemperatures), view.ShowsPower);
            UpdateMonitorDemand();
            view.Update(_app.Monitor?.Latest ?? WaitingSnapshot, motion: false);
        };
        view.Unloaded += (_, _) =>
        {
            _app.MonitorUpdated -= Updated;
            DockMonitor = null;
            if (_app.Monitor is { } sampler) sampler.HoldProcesses = false;
            view.CloseCard();
            UpdateMonitorDemand();
        };
        return view;
    }
}
