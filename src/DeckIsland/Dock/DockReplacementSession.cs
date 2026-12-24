using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using DeckIsland.Core;

namespace DeckIsland;

internal sealed class DockReplacementSession
{
    private readonly DockReplacementSettingsStore _store;
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(400) };
    public DockReplacementSettings Settings { get; private set; }
    public bool CanSave { get; }
    public string? Error { get; private set; }
    public event Action? Changed;
    public event Action? SaveStatusChanged;
    // An edit made on the bar itself (dragging an item), so an open Settings page shows it.
    public event Action? EditedOnBar;

    public DockReplacementSession(string directory)
    {
        _store = new(directory);
        _save.Tick += (_, _) => Flush();
        try { Settings = _store.Load(); CanSave = true; }
        catch (Exception ex) when (IsFileError(ex))
        {
            Settings = new();
            Error = Loc.T("无法读取新 Dock 设置。已保留原文件。", "Could not read the replacement Dock settings. The saved file was preserved.");
        }
    }

    public void Edit(Action<DockReplacementSettings> edit, bool fromBar = false)
    {
        edit(Settings);
        Apply();
        if (fromBar) EditedOnBar?.Invoke();
    }

    /// <summary>Draws the bars again without an edit, after something they read outside these settings changed.</summary>
    public void Redraw() => Changed?.Invoke();

    public void Reset()
    {
        Settings = new();
        Apply();
    }

    /// <summary>Keeps the size a panel was dragged to (null: its own again). The bars are not drawn again, which would close it.</summary>
    public void KeepPanelSize(string panel, DockPanelSize? size)
    {
        if (size is null) Settings.PanelSizes.Remove(panel); else Settings.PanelSizes[panel] = size;
        SaveSoon();
    }

    private void Apply()
    {
        SaveSoon();
        Changed?.Invoke();
    }

    private void SaveSoon()
    {
        if (CanSave) { _save.Stop(); _save.Start(); }
    }

    public void Flush()
    {
        if (!_save.IsEnabled) return;
        _save.Stop();
        try { _store.Save(Settings); Error = null; }
        catch (Exception ex) when (IsFileError(ex))
        {
            Error = Loc.T("无法保存新 Dock 设置。下次编辑时会重试。", "Could not save the replacement Dock settings. The next edit will retry.");
        }
        SaveStatusChanged?.Invoke();
    }

    private static bool IsFileError(Exception ex) => ex is IOException or UnauthorizedAccessException or JsonException;
}
