using System.Diagnostics;
using System.IO;
using DeckIsland.Native;

internal static class EnvironmentChecks
{
    public static void Run(Action<string, bool> check)
    {
        check("Windows gives the user's environment variables", EnvironmentRefresh.Read() is { } all && all.ContainsKey("Path") && all.ContainsKey("USERPROFILE"));
        // A shell start, as the taskbar's, hands on a variable set after this process began. Set in this process only.
        const string name = "DECKISLAND_ENVIRONMENT_CHECK";
        string file = Path.Combine(Path.GetTempPath(), name + ".txt");
        try
        {
            Environment.SetEnvironmentVariable(name, "fresh");
            using var app = Process.Start(new ProcessStartInfo("cmd.exe", $"/c echo %{name}%> \"{file}\"") { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden });
            app?.WaitForExit(5000);
            check("an app started through the shell gets this process's variables", File.Exists(file) && File.ReadAllText(file).Trim() == "fresh");
        }
        finally { Environment.SetEnvironmentVariable(name, null); File.Delete(file); }
    }
}
