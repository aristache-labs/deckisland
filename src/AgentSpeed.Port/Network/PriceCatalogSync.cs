using AgentSpeed.Core.Pricing;

namespace AgentSpeed.Core.Network;

/// <summary>Downloads the public Agent Speed catalog and keeps the last validated copy.</summary>
public sealed class PriceCatalogSync(string path, PriceBook book)
{
    public const string SourcePage = "https://github.com/zoefix/agent-speed/blob/main/spec/assets/prices.json";
    public const string DownloadUrl = "https://raw.githubusercontent.com/zoefix/agent-speed/main/spec/assets/prices.json";
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = PriceTable.MaxBytes
    };
    private DateTimeOffset _attempt;
    private bool _busy;

    public DateTimeOffset? LastChecked { get; private set; }
    public string? Error { get; private set; }
    public bool IsDownloaded { get; private set; }

    public void Load()
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length > PriceTable.MaxBytes ||
                PriceTable.Load(File.ReadAllBytes(path)).Table is not { } table) return;
            book.Add(table);
            IsDownloaded = table.Version == book.CurrentVersion;
            LastChecked = file.LastWriteTimeUtc;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Error = ex.Message; }
    }

    // Called by the app's dispatcher. The book can also be read from its analysis thread.
    public async Task<bool> CheckAsync(bool force, CancellationToken cancellation, HttpClient? client = null)
    {
        var now = DateTimeOffset.UtcNow;
        if (_busy || !force && (now - LastChecked < TimeSpan.FromDays(1) || now - _attempt < TimeSpan.FromHours(1))) return false;

        _busy = true;
        _attempt = now;
        try
        {
            using var response = await (client ?? Http).GetAsync(DownloadUrl, cancellation);
            response.EnsureSuccessStatusCode();
            var data = await response.Content.ReadAsByteArrayAsync(cancellation);
            var result = PriceTable.Load(data);
            if (result.Table is not { } table) throw new InvalidDataException(result.Error?.ToString() ?? "Invalid price table.");
            if (!DateOnly.TryParseExact(table.Updated, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var updated) || updated > DateOnly.FromDateTime(DateTime.Today.AddDays(2)))
                throw new InvalidDataException("Invalid price table date.");

            bool changed = false;
            if (table.Version >= book.CurrentVersion)
            {
                AtomicFile.Write(path, data);
                changed = book.Add(table);
                IsDownloaded = true;
            }
            LastChecked = DateTimeOffset.UtcNow;
            Error = null;
            return changed;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return false; }
        catch (Exception ex) when (ex is IOException or HttpRequestException or UnauthorizedAccessException or OperationCanceledException or InvalidDataException)
        {
            Error = ex.Message;
            return false;
        }
        finally { _busy = false; }
    }
}
