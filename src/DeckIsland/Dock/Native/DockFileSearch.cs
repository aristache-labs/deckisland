using System.Runtime.InteropServices;

namespace DeckIsland.Native;

// Files and folders by name from Windows' search index (the Windows Search service's SystemIndex, read through its OLE DB provider
// with ADO, which every Windows has), newest first. Off the UI thread; an index that is off or missing just finds nothing.
internal static class DockFileSearch
{
    private const int Most = 20;

    public static Task<List<(string Name, string Path, bool Folder)>> Find(string query, CancellationToken cancel) => Task.Run(() =>
    {
        var found = new List<(string, string, bool)>();
        // Words only: the index's own syntax characters are dropped, quotes doubled for SQL.
        var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => new string(w.Where(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_').ToArray())).Where(w => w.Length > 0).ToList();
        if (words.Count == 0 || cancel.IsCancellationRequested) return found;
        string where = string.Join(" AND ", words.Select(w => $"System.FileName LIKE '%{w.Replace("'", "''")}%'"));
        string sql = $"SELECT TOP {Most} System.ItemNameDisplay, System.ItemPathDisplay, System.ItemType FROM SystemIndex " +
            $"WHERE SCOPE='file:' AND {where} ORDER BY System.DateModified DESC";
        dynamic? connection = null, records = null;
        try
        {
            var type = Type.GetTypeFromProgID("ADODB.Connection");
            if (type is null) return found;
            connection = Activator.CreateInstance(type)!;
            connection.Open("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';");
            records = connection.Execute(sql);
            while (!records.EOF && !cancel.IsCancellationRequested)
            {
                string name = records.Fields.Item(0).Value?.ToString() ?? "", path = records.Fields.Item(1).Value?.ToString() ?? "";
                string kind = records.Fields.Item(2).Value?.ToString() ?? "";
                if (path.Length > 0) found.Add((name.Length > 0 ? name : System.IO.Path.GetFileName(path), path, kind.Equals("Directory", StringComparison.OrdinalIgnoreCase)));
                records.MoveNext();
            }
        }
        catch (COMException) { }
        catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        finally
        {
            try { records?.Close(); connection?.Close(); } catch (COMException) { }
        }
        return found;
    }, cancel);
}
