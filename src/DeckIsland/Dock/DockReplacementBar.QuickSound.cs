using System.Windows;
using System.Windows.Controls;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// The volume mixer page's Spatial sound: Off and the formats the output can use, the one in use marked.
internal sealed partial class DockReplacementBar
{
    private static SpatialSound.State? _spatial;

    private async void LoadSpatial()
    {
        if (Showcase.On) return;
        var found = await Task.Run(() => AudioMixer.Outputs().FirstOrDefault(o => o.Default) is { } output ? SpatialSound.Read(output.Id) : null);
        _spatial = found;
        if (_quickPage == QuickPage.Mixer && Panel.OpenKey == "status") _quickRefresh?.Invoke();
    }

    private IEnumerable<FrameworkElement> SpatialRows()
    {
        if (_spatial is not { } state) yield break;
        yield return SectionHead(Loc.T("空间音效", "Spatial sound"));
        foreach (var format in state.Formats.Prepend(new(SpatialSound.Off, Loc.T("关闭", "Off"))))
        {
            bool on = SpatialSound.Same(format.Id, state.Active);
            var row = new DockPanel { Margin = new Thickness(10, 0, 13, 0) };
            if (on)
            {
                var mark = QuickIcon("\uE73E", 14, QuickAccent);
                DockPanel.SetDock(mark, Dock.Right);
                row.Children.Add(mark);
            }
            row.Children.Add(QuickText(format.Name, 12.5, on ? FontWeights.SemiBold : null, trim: true));
            var button = QuickButton(row, format.Name, () => SetSpatial(state, format.Id), pressed: on);
            button.Height = 38;
            yield return button;
        }
    }

    private async void SetSpatial(SpatialSound.State state, string format)
    {
        if (SpatialSound.Same(format, state.Active)) return;
        bool done = await SpatialSound.Set(state.Output, format);
        _quickNote = done ? "" : Loc.T("没有成功", "That didn't work");
        LoadSpatial();
    }

    // A page's section: a hairline over its name, and at the right what it is doing.
    private FrameworkElement SectionHead(string text, string? doing = null)
    {
        var head = new DockPanel { Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        if (doing is not null)
        {
            var words = QuickText(doing, 11.5, opacity: 0.65);
            DockPanel.SetDock(words, Dock.Right);
            head.Children.Add(words);
        }
        head.Children.Add(QuickText(text, 13, FontWeights.SemiBold));
        return new Border { Height = 40, Margin = new Thickness(0, 6, 0, 0), BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = MediaFill(0.1), Child = head };
    }
}
