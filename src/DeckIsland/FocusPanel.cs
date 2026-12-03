namespace DeckIsland;

public partial class MainWindow
{
    private bool FocusCompactOnly => _app.Recording is not null;
}
