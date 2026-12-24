using System.Diagnostics;
using System.IO;
using DeckIsland.Core;

namespace DeckIsland;

// The settings backup's part in the app's life (SettingsBackup): a restore is put in place by the next start.
public partial class App
{
    private const string AfterArgument = "--after";

    // Started by RestartForRestore: the app that asked for it is still closing, and holds the one place there is.
    private static void WaitForPrevious(string[] args)
    {
        int at = Array.IndexOf(args, AfterArgument);
        if (at < 0 || at + 1 >= args.Length || !int.TryParse(args[at + 1], out int id)) return;
        try { using var previous = Process.GetProcessById(id); if (previous.ProcessName == Process.GetCurrentProcess().ProcessName) previous.WaitForExit(20_000); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    private void ApplyRestore(string folder)
    {
        bool failed;
        try { failed = SettingsBackup.Apply(folder) == false; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed = true; }
        if (failed) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () => ShowHud(new HudMessage("restore", HudIcon.Notice, Loc.T("未能恢复备份", "The backup was not restored"),
            Body: Loc.T("已恢复原有的设置和便签。", "Your settings and notes are as they were."), Hold: TimeSpan.FromSeconds(10))));
    }

    internal void SaveBackup(string file)
    {
        FlushSettings(); FinishWriting();
        SettingsBackup.Create(Store.DirectoryPath, file, ApplicationVersion.Parse(ApplicationVersion.Current).ToString(3));
    }

    internal void StageRestore(string file) => SettingsBackup.Stage(file, Store.DirectoryPath, ApplicationVersion.Parse(ApplicationVersion.Current));

    internal void RestartForRestore()
    {
        if (Environment.ProcessPath is { } program)
            try { Process.Start(new ProcessStartInfo(program) { ArgumentList = { AfterArgument, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture) } })?.Dispose(); }
            catch (System.ComponentModel.Win32Exception ex) { Debug.WriteLine(ex); }
        ExitApplication();
    }
}
