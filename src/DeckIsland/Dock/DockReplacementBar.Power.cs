using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// Locking, sleeping, restarting and shutting down: the same list on a page of Quick Settings and in the panel of the Power widget.
// Restart and Shut down ask first, over Cancel, where the keyboard lands.
internal sealed partial class DockReplacementBar
{
    // The one being asked about. A field, so that the panel drawn again keeps asking.
    private PowerAction? _powerAsk;

    private static (string Glyph, string Name) PowerFace(PowerAction action) => action switch
    {
        PowerAction.Lock => ("\uE72E", Loc.T("锁定", "Lock")),
        PowerAction.Sleep => ("\uE708", Loc.T("睡眠", "Sleep")),
        PowerAction.Hibernate => ("\uE823", Loc.T("休眠", "Hibernate")),
        PowerAction.Restart => ("\uE777", Loc.T("重启", "Restart")),
        _ => ("\uE7E8", Loc.T("关机", "Shut down")),
    };

    private static int PowerRowCount => PowerActions.Offered().Count;

    public void TogglePower(FrameworkElement from)
    {
        _powerAsk = null;
        Panel.Toggle("power", from, PowerSize(), PowerView, focus: from.IsKeyboardFocusWithin);
    }

    // The Quick Settings page without its footer.
    private static (double W, double H) PowerSize() => DockReplacementStatus.PageSize(PowerRowCount) is var size ? (size.W, size.H - 32) : default;

    private FrameworkElement PowerView()
    {
        var root = new DockPanel();
        var title = QuickText(Loc.T("电源", "Power"), 15, FontWeights.SemiBold);
        title.Height = 36; title.Margin = new Thickness(12, 6, 0, 0);
        DockPanel.SetDock(title, Dock.Top);
        root.Children.Add(title);
        root.Children.Add(PowerBody(() => Panel.Swap(PowerSize(), PowerView(), quiet: true)));
        return root;
    }

    private FrameworkElement PowerPage() => Page("电源", "Power", null, [PowerBody(() => Panel.Swap(QuickSize(), QuickView(), quiet: true))], "powersleep");

    // The list, or the question in its place.
    private FrameworkElement PowerBody(Action redraw)
    {
        void Do(PowerAction action)
        {
            _powerAsk = null;
            Panel.Close();
            _ = Task.Run(() => PowerActions.Runner(action)).ContinueWith(done =>
            {
                if (done.Status != TaskStatus.RanToCompletion || !done.Result) Dispatcher.BeginInvoke(() => Say(this, Loc.T("Windows 没有执行此操作", "Windows did not allow that")));
            });
        }

        if (_powerAsk is { } asked)
        {
            string name = PowerFace(asked).Name;
            var question = QuickText(asked == PowerAction.Restart ? Loc.T("现在重启？", "Restart now?") : Loc.T("现在关机？", "Shut down now?"), 15, FontWeights.SemiBold);
            var line = QuickText(Loc.T("所有应用都会关闭。有未保存内容的应用可以阻止此操作。", "All apps close. One with unsaved work can still stop it."), 12, opacity: 0.7);
            line.TextWrapping = TextWrapping.Wrap; line.Margin = new Thickness(0, 6, 0, 16);
            var go = PillButton(name, () => Do(asked), tint: Color.FromRgb(0xFF, 0x45, 0x3A));
            var cancel = PillButton(Loc.T("取消", "Cancel"), () => { _powerAsk = null; redraw(); });
            cancel.Margin = new Thickness(8, 0, 0, 0);
            cancel.IsCancel = true;
            cancel.Loaded += (_, _) => cancel.Focus();
            return new StackPanel { Margin = new Thickness(12, 12, 12, 0), Children = { question, line, new StackPanel { Orientation = Orientation.Horizontal, Children = { go, cancel } } } };
        }

        var rows = new StackPanel();
        foreach (var action in PowerActions.Offered())
        {
            var (glyph, name) = PowerFace(action);
            rows.Children.Add(PageRow(QuickIcon(glyph, 17, TileInk(false)), name, null, null, () =>
            {
                if (!PowerActions.Asks(action)) { Do(action); return; }
                _powerAsk = action;
                redraw();
            }));
        }
        return rows;
    }
}
