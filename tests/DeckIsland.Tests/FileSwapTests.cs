using DeckIsland.Core;

internal static class FileSwapTests
{
    public static void Run(string root, Action<string, bool> check)
    {
        string target = Path.Combine(root, "swap.json"), temporary = target + ".tmp";
        File.WriteAllText(target, "old"); File.WriteAllText(temporary, "new");
        var held = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read);
        var release = Task.Run(() => { Thread.Sleep(50); held.Dispose(); });
        FileSwap.Replace(temporary, target);
        release.Wait();
        check("A file another program holds for a moment is still replaced", File.ReadAllText(target) == "new" && !File.Exists(temporary));

        File.WriteAllText(temporary, "newer");
        using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read))
            check("A file held for good fails, and both files stay", Fails<UnauthorizedAccessException>() && File.Exists(temporary));
        check("The held file keeps its text", File.ReadAllText(target) == "new");
        File.Delete(temporary);
        check("A missing new file fails at once", Fails<FileNotFoundException>());

        bool Fails<T>() where T : Exception
        {
            try { FileSwap.Replace(temporary, target); return false; }
            catch (T) { return true; }
        }
    }
}
