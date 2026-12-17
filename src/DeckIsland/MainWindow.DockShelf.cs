using System.Windows;
using System.Windows.Controls;
using DeckIsland.Core;

namespace DeckIsland;

// The file transfer for the taskbar's panel (DockReplacementBar.ShelfPanel): the island's own file column (FileColumn: its header with
// the filters and the send to phone button, its rows or tiles in the way the settings choose), alone and as wide as the panel, built again
// when the shelf changes. It shares the island page's row bookkeeping, so the two are not meant to be on screen together.
public partial class MainWindow
{
    // Redraws the taskbar's open shelf panel; null while none is open.
    private Action? DockShelfRefresh;

    internal FrameworkElement DockShelfPage(double width, double height)
    {
        var host = new Grid { Width = width, Height = height };
        void Build()
        {
            var layout = ShelfLayoutFor(width, height) with { FileColumn = width, Stacked = false };
            host.Children.Clear();
            // A file's details (the arrow on its row) take the panel's place, as they do the island's page.
            if (_shelfDetail is { Side: ShelfSide.Files } open && Find(open.Side, open.Id) is not null)
            {
                // The island's header holds the way back; here it is a button over the details.
                var page = new Grid();
                page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                page.RowDefinitions.Add(new RowDefinition());
                var back = PillButton("‹  " + Loc.T("返回", "Back"), primary: false, CloseDetail);
                back.HorizontalAlignment = HorizontalAlignment.Left; back.Margin = new Thickness(0, 0, 0, 8);
                var detail = DetailView(open.Side, open.Id, width, layout);
                Grid.SetRow(detail, 1);
                page.Children.Add(back); page.Children.Add(detail);
                host.Children.Add(page);
            }
            else { _shelfDetail = null; host.Children.Add(FileColumn(layout)); }
        }
        void Again() => host.Dispatcher.BeginInvoke(Build, System.Windows.Threading.DispatcherPriority.Background);
        host.Loaded += (_, _) => { _app.Shelf.Changed += Again; _app.Shelf.TabChanged += Again; DockShelfRefresh = Build; };
        host.Unloaded += (_, _) => { _app.Shelf.Changed -= Again; _app.Shelf.TabChanged -= Again; DockShelfRefresh = null; _shelfDetail = null; };
        Build();
        return host;
    }
}
