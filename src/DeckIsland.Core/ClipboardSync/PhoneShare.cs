using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace DeckIsland.Core.ClipboardSync;

// Files offered to a phone for a few minutes: a small web server on the local network, whose link (shown as a QR code) carries a key made
// for this share alone. Files are asked for by their number in the list, so nothing else on the PC can be named. It is plain HTTP, as the
// clipboard's page is, and read only.
public sealed class PhoneShare : IDisposable
{
    public static readonly TimeSpan OpenFor = TimeSpan.FromMinutes(10);
    private const int MaxConnections = 8, Chunk = 81920;
    // A phone that stops reading does not keep its place for longer than this.
    private static readonly TimeSpan Stalled = TimeSpan.FromSeconds(60), HeadLimit = TimeSpan.FromSeconds(10);
    private readonly IReadOnlyList<string> _files;
    private readonly string _page;
    private readonly byte[] _key;
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _closed = new();
    private readonly SemaphoreSlim _room = new(MaxConnections);
    private int _downloads;

    public string Key { get; }
    public int Port { get; }
    public DateTime Until { get; }
    public int Downloads => _downloads;
    /// <summary>A file reached the phone, or the time ran out. Not on the UI thread.</summary>
    public event Action? Changed;
    public bool Ended { get; private set; }

    /// <summary>Starts at once. Throws SocketException when Windows gives no port.</summary>
    // page: the page's title and its line, in the app's language.
    public PhoneShare(IReadOnlyList<string> files, (string Title, string Line) page, TimeSpan? openFor = null)
    {
        _files = files;
        Key = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        _key = Encoding.ASCII.GetBytes(Key);
        _page = Page(files, page.Title, page.Line);
        _listener = new TcpListener(IPAddress.Any, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        var time = openFor ?? OpenFor;
        Until = DateTime.Now + time;
        _ = ServeAsync(time);
    }

    public string Link(IPAddress host) => $"http://{host}:{Port}/{Key}/";

    // After the time is up nobody new is let in, but a download under way may finish; closing the share ends that too.
    private async Task ServeAsync(TimeSpan time)
    {
        using var expiry = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
        expiry.CancelAfter(time);
        try
        {
            while (true)
            {
                await _room.WaitAsync(expiry.Token);
                TcpClient client;
                try { client = await _listener.AcceptTcpClientAsync(expiry.Token); }
                catch { _room.Release(); throw; }
                _ = Task.Run(async () => { try { await AnswerAsync(client); } finally { _room.Release(); } });
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException) { }
        finally { _listener.Stop(); Ended = true; Changed?.Invoke(); }
    }

    private async Task AnswerAsync(TcpClient client)
    {
        using var _ = client;
        try
        {
            if ((client.Client.RemoteEndPoint as IPEndPoint)?.Address is not { } remote || !PhoneHttp.Serves(remote)) return;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
            limit.CancelAfter(HeadLimit);
            var stream = client.GetStream();
            if (await PhoneHttp.ReadAsync(stream, limit.Token) is not { } request) return;
            limit.CancelAfter(Stalled);
            var parts = request.Path.Split('/');
            // "/key/" is the page and "/key/number" a file.
            if (parts.Length != 3 || parts[0].Length > 0 || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(parts[1]), _key))
            {
                await Task.Delay(500, limit.Token);
                await PhoneHttp.ReplyAsync(stream, 403, "text/plain", "Forbidden", limit.Token);
                return;
            }
            if (request.Method != "GET") await PhoneHttp.ReplyAsync(stream, 400, "text/plain", "Bad request", limit.Token);
            else if (parts[2].Length == 0) await PhoneHttp.ReplyAsync(stream, 200, "text/html; charset=utf-8", _page, limit.Token);
            else if (int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number >= 1 && number <= _files.Count) await SendAsync(stream, _files[number - 1], limit);
            else await PhoneHttp.ReplyAsync(stream, 404, "text/plain", "Not found", limit.Token);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException or InvalidOperationException) { }
    }

    private async Task SendAsync(Stream stream, string path, CancellationTokenSource limit)
    {
        FileStream file;
        try { file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, Chunk, useAsync: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { await PhoneHttp.ReplyAsync(stream, 404, "text/plain", "Not found", limit.Token); return; }
        await using (file)
        {
            long left = file.Length;
            await PhoneHttp.HeadAsync(stream, 200, "application/octet-stream", left, $"Content-Disposition: attachment; filename*=UTF-8''{Uri.EscapeDataString(Path.GetFileName(path))}\r\n", limit.Token);
            var buffer = new byte[Chunk];
            while (left > 0)
            {
                int read = await file.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, left)), limit.Token);
                if (read == 0) return;
                await stream.WriteAsync(buffer.AsMemory(0, read), limit.Token);
                left -= read;
                limit.CancelAfter(Stalled);
            }
            await stream.FlushAsync(limit.Token);
        }
        Interlocked.Increment(ref _downloads);
        Changed?.Invoke();
    }

    private static string Page(IReadOnlyList<string> files, string title, string line)
    {
        var rows = new StringBuilder();
        for (int i = 0; i < files.Count; i++) rows.Append(CultureInfo.InvariantCulture, $"<a href=\"{i + 1}\" download>{WebUtility.HtmlEncode(Path.GetFileName(files[i]))}</a>");
        return $$"""
            <!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>{{WebUtility.HtmlEncode(title)}}</title>
            <style>:root{color-scheme:light dark}body{font:17px system-ui;margin:24px auto;max-width:560px;padding:0 16px}p{opacity:.7;font-size:15px}
            a{display:block;padding:14px 16px;margin:8px 0;border-radius:12px;background:#8882;color:inherit;text-decoration:none;overflow-wrap:anywhere}</style>
            <h2>{{WebUtility.HtmlEncode(title)}}</h2><p>{{WebUtility.HtmlEncode(line)}}</p>{{rows}}
            """;
    }

    public void Dispose() { _closed.Cancel(); _listener.Stop(); }
}
