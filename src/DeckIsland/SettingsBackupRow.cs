using System.IO;
using System.Windows;
using System.Windows.Controls;
using DeckIsland.Core;
using Microsoft.Win32;

namespace DeckIsland;

// The backup on the General page: one file to save, or to restore from.
public partial class SettingsWindow
{
    private static string BackupFilter => Loc.T("DeckIsland 备份 (*.zip)|*.zip", "DeckIsland backup (*.zip)|*.zip");

    private FrameworkElement BackupRow()
    {
        var save = ActionButton(Loc.T("备份…", "Back up…"), SaveBackup);
        var restore = ActionButton(Loc.T("恢复…", "Restore…"), RestoreBackup);
        foreach (var button in new[] { save, restore }) button.Style = (Style)FindResource("SettingsOutlineButton");
        restore.Margin = new Thickness(8, 0, 0, 0);
        return Describe(Row(Loc.T("设置备份", "Settings backup"), new StackPanel { Orientation = Orientation.Horizontal, Children = { save, restore } }, help: () => Loc.T(
            "包含：设置、日程、待办、便签、Dock 布局、主题、声音、壁纸和模组数据。\n不包含：密码、密钥、保险箱、剪贴板、通知和使用记录。\n在另一台电脑上，需要重新登录并重新输入日历链接和密钥。",
            "Holds the settings, events, to-dos, notes, Dock layout, themes, sounds, wallpapers and module data.\nLeaves out passwords, keys, the vault, the clipboard, notifications and usage history.\nOn another PC, sign in again and enter calendar links and keys again.")),
            Loc.T("将设置和便签保存到一个文件，或从文件恢复。", "Keep your settings and notes in one file, or restore them from it."));
    }

    private void SaveBackup()
    {
        if (!Confirm(Loc.T("备份设置？", "Back up the settings?"), Loc.T("便签、日程和待办在文件中可以直接读取，请妥善保管。密码、密钥、保险箱和剪贴板不会包含在内。",
            "Notes, events and to-dos can be read by anyone who has the file, so keep it safe. Passwords, keys, the vault and the clipboard are not in it."), Loc.T("选择位置", "Choose where"), danger: false)) return;
        var dialog = new SaveFileDialog { Title = Loc.T("备份设置", "Back up settings"), Filter = BackupFilter, DefaultExt = "zip", AddExtension = true, FileName = $"DeckIsland {DateTime.Now:yyyy-MM-dd}.zip" };
        if (dialog.ShowDialog(this) != true) return;
        try { _app.SaveBackup(dialog.FileName); SaveStatus(Loc.T("备份已保存。", "Backup saved.")); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { SaveStatus(Loc.T("无法保存备份：", "Could not save the backup: ") + ex.Message, true); }
    }

    private void RestoreBackup()
    {
        var dialog = new OpenFileDialog { Title = Loc.T("恢复设置", "Restore settings"), Filter = BackupFilter, CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        if (!Confirm(Loc.T("恢复此备份？", "Restore this backup?"), Loc.T("DeckIsland 将重新启动，当前的设置、便签和日程会被备份中的内容替换。原有文件保存在数据文件夹的 before-restore 中。请只恢复你自己制作的备份。",
            "DeckIsland restarts, and the backup takes the place of the settings, notes and events here. The present files are kept in \"before-restore\" in the data folder. Restore only a backup you made yourself."),
            Loc.T("恢复并重启", "Restore and restart"))) return;
        try { _app.StageRestore(dialog.FileName); }
        catch (BackupException ex)
        {
            SaveStatus(ex.Problem switch
            {
                BackupProblem.NotABackup => Loc.T("这不是 DeckIsland 备份。", "This is not a DeckIsland backup."),
                BackupProblem.Newer => Loc.T("此备份来自较新的版本，请先更新 DeckIsland。", "This backup is from a newer version. Update DeckIsland first."),
                BackupProblem.Damaged => Loc.T("备份已损坏，未做任何更改。", "The backup is damaged. Nothing was changed."),
                _ => Loc.T("无法读取备份，未做任何更改。", "The backup could not be read. Nothing was changed.")
            }, true);
            return;
        }
        _app.RestartForRestore();
    }
}
