using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace DeckIsland.Core.ClipboardSync;

/// <summary>A request from a phone: its head, and what already came of its body.</summary>
public sealed record PhoneRequest(string Method, string Path, string Query, long Length, string ContentType, byte[] Rest);

// The little of HTTP the phone pages need (clipboard sync and "Send to phone"): one request a connection, on the local network.
public static class PhoneHttp
{
    private const int MaxHead = 16384;

    /// <summary>Only addresses of a private network, or this PC, are answered.</summary>
    public static bool Serves(IPAddress remote)
    {
        if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
        if (IPAddress.IsLoopback(remote)) return true;
        if (remote.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = remote.GetAddressBytes();
        return b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] is >= 16 and <= 31;
    }

    /// <summary>The request's head; null when there is none to answer (one too large is answered here).</summary>
    public static async Task<PhoneRequest?> ReadAsync(Stream stream, CancellationToken token)
    {
        var buffer = new byte[MaxHead];
        int filled = 0, end = -1;
        while (end < 0)
        {
            if (filled == buffer.Length) { await ReplyAsync(stream, 431, "text/plain", "Header too large", token); return null; }
            int read = await stream.ReadAsync(buffer.AsMemory(filled), token);
            if (read == 0) return null;
            filled += read;
            end = buffer.AsSpan(0, filled).IndexOf("\r\n\r\n"u8);
        }
        var lines = Encoding.ASCII.GetString(buffer, 0, end).Split("\r\n");
        var request = lines[0].Split(' ');
        if (request.Length < 2) return null;
        long length = 0; string contentType = "";
        foreach (var line in lines.Skip(1))
        {
            int colon = line.IndexOf(':');
            if (colon <= 0) continue;
            string name = line[..colon].Trim(), value = line[(colon + 1)..].Trim();
            if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)) long.TryParse(value, CultureInfo.InvariantCulture, out length);
            else if (name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)) contentType = value.ToLowerInvariant();
        }
        string target = request[1];
        int mark = target.IndexOf('?');
        return new(request[0].ToUpperInvariant(), mark >= 0 ? target[..mark] : target, mark >= 0 ? target[(mark + 1)..] : "", length, contentType, buffer[(end + 4)..filled]);
    }

    public static async Task ReplyAsync(Stream stream, int status, string type, string text, CancellationToken token)
    {
        var body = Encoding.UTF8.GetBytes(text);
        await HeadAsync(stream, status, type, body.Length, "", token);
        await stream.WriteAsync(body, token);
        await stream.FlushAsync(token);
    }

    // extra: further header lines, each ended by a line break.
    public static async Task HeadAsync(Stream stream, int status, string type, long length, string extra, CancellationToken token)
    {
        string reason = status switch { 200 => "OK", 400 => "Bad Request", 403 => "Forbidden", 404 => "Not Found", 413 => "Payload Too Large", _ => "Error" };
        string head = $"HTTP/1.1 {status} {reason}\r\nContent-Type: {type}\r\nContent-Length: {length}\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\n"
            + $"Referrer-Policy: no-referrer\r\n{extra}Connection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), token);
    }
}
