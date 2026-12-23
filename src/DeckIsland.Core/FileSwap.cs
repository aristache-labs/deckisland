namespace DeckIsland.Core;

/// <summary>Puts a finished temporary file in place of the one it replaces.</summary>
public static class FileSwap
{
    private static readonly int[] WaitsMs = [10, 20, 40, 80, 160];

    /// <summary>Tries again for about a third of a second while another program (an antivirus, a backup) has the old file open; then throws.</summary>
    public static void Replace(string temporary, string target)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { File.Move(temporary, target, overwrite: true); return; }
            catch (Exception ex) when (attempt < WaitsMs.Length && ex is (IOException or UnauthorizedAccessException) && File.Exists(temporary))
            {
                Thread.Sleep(WaitsMs[attempt]);
            }
        }
    }
}
