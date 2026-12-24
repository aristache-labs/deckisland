using System.Globalization;
using System.Text.Json;

namespace DeckIsland.Core;

/// <summary>The rain round a place: for each point of the grid (<see cref="RainMap.Points"/>) the millimetres of the hour that ends at each of <see cref="Ends"/>.</summary>
public sealed record RainField(DateTimeOffset[] Ends, double[][] Rain);

/// <summary>One picture of the map: its address and where it is drawn.</summary>
public readonly record struct MapTile(int Zoom, int X, int Y, double Left, double Top, double Size);

// The rain map: Open-Meteo's hourly rain on a grid round the place, over the map tiles that cover the same area. Pure.
public static class RainMap
{
    public const int Columns = 9, Rows = 5;
    /// <summary>The grid reaches this many times further to the sides than up and down.</summary>
    public const double Reach = 2.2;
    public const int LeastHours = 12;
    /// <summary>How far up and down the map reaches, in km.</summary>
    public static readonly int[] Distances = [10, 25, 50];
    public const string DefaultTiles = "https://tile.openstreetmap.org/{z}/{x}/{y}.png";
    private const double KmPerDegree = 111.32, EarthKm = 40075.017, TilePixels = 256;

    private static double Cos(double latitude) => Math.Max(.05, Math.Cos(latitude * Math.PI / 180));

    /// <summary>The grid's points, row by row from the north west.</summary>
    public static IEnumerable<(double Latitude, double Longitude)> Points(double latitude, double longitude, int km)
    {
        for (int row = 0; row < Rows; row++)
            for (int column = 0; column < Columns; column++)
            {
                double lat = latitude + (1 - 2.0 * row / (Rows - 1)) * km / KmPerDegree;
                double lon = longitude + (2.0 * column / (Columns - 1) - 1) * km * Reach / (KmPerDegree * Cos(latitude));
                yield return (Math.Clamp(lat, -90, 90), (lon + 540) % 360 - 180);
            }
    }

    public static string Url(double latitude, double longitude, int km)
    {
        var points = Points(latitude, longitude, km).ToList();
        string List(Func<(double Latitude, double Longitude), double> of) => string.Join(',', points.Select(point => of(point).ToString("0.###", CultureInfo.InvariantCulture)));
        return $"https://api.open-meteo.com/v1/forecast?latitude={List(p => p.Latitude)}&longitude={List(p => p.Longitude)}&hourly=precipitation&forecast_hours=26&timezone=auto&timeformat=unixtime";
    }

    /// <summary>The answer to <see cref="Url"/>, or null when it is not one. Times are in the place's own offset.</summary>
    public static RainField? Parse(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.ValueKind != JsonValueKind.Array || json.RootElement.GetArrayLength() != Columns * Rows) return null;
            var middle = json.RootElement[Columns * Rows / 2];
            var offset = TimeSpan.FromSeconds(middle.GetProperty("utc_offset_seconds").GetInt32());
            var ends = middle.GetProperty("hourly").GetProperty("time").EnumerateArray().Select(time => DateTimeOffset.FromUnixTimeSeconds(time.GetInt64()).ToOffset(offset)).ToArray();
            var rain = json.RootElement.EnumerateArray().Select(point => point.GetProperty("hourly").GetProperty("precipitation").EnumerateArray()
                .Select(value => value.ValueKind == JsonValueKind.Number ? Math.Max(0, value.GetDouble()) : 0).ToArray()).ToArray();
            return ends.Length == 0 || rain.Any(point => point.Length != ends.Length) ? null : new(ends, rain);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException) { return null; }
    }

    /// <summary>The hours to show, as indexes: from the one now running to midnight there, twelve at least.</summary>
    public static int[] Shown(RainField field, DateTimeOffset now)
    {
        var ahead = Enumerable.Range(0, field.Ends.Length).Where(i => field.Ends[i] > now).ToArray();
        if (ahead.Length == 0) return [];
        var today = field.Ends[ahead[0]].AddHours(-1).Date;
        return [.. ahead.Where((hour, i) => i < LeastHours || field.Ends[hour].AddHours(-1).Date == today)];
    }

    /// <summary>The rain at a spot of the grid's area, 0 to 1 from the west and from the north.</summary>
    public static double At(RainField field, int hour, double across, double down)
    {
        double x = Math.Clamp(across, 0, 1) * (Columns - 1), y = Math.Clamp(down, 0, 1) * (Rows - 1);
        int left = Math.Min((int)x, Columns - 2), top = Math.Min((int)y, Rows - 2);
        double Of(int column, int row) => field.Rain[row * Columns + column][hour];
        double Along(int row) => Of(left, row) + (Of(left + 1, row) - Of(left, row)) * (x - left);
        return Along(top) + (Along(top + 1) - Along(top)) * (y - top);
    }

    /// <summary>The colours of the rain, by mm in the hour; between two of them a mix, under the first fading out.</summary>
    public static readonly (double Mm, byte R, byte G, byte B)[] Scale = [(.1, 0x7D, 0xC4, 0xF5), (1, 0x2F, 0x86, 0xEB), (3, 0x2B, 0x4F, 0xD0), (8, 0x9A, 0x3F, 0xD6), (20, 0xE0, 0x3B, 0x8B)];

    public static (byte A, byte R, byte G, byte B) Color(double mm)
    {
        const double full = 190;
        var first = Scale[0];
        if (mm < first.Mm) return ((byte)(full * .6 * Math.Max(0, mm) / first.Mm), first.R, first.G, first.B);
        for (int i = 1; i < Scale.Length; i++)
        {
            var (to, from) = (Scale[i], Scale[i - 1]);
            if (mm >= to.Mm) continue;
            double t = (mm - from.Mm) / (to.Mm - from.Mm);
            byte Mix(byte a, byte b) => (byte)(a + (b - a) * t);
            return ((byte)(full * (i == 1 ? .6 + .4 * t : 1)), Mix(from.R, to.R), Mix(from.G, to.G), Mix(from.B, to.B));
        }
        var last = Scale[^1];
        return ((byte)full, last.R, last.G, last.B);
    }

    /// <summary>How many of the page's units a kilometre takes, so that the grid covers a page this big.</summary>
    public static double UnitsPerKm(double width, double height, int km) => Math.Max(width / (2 * km * Reach), height / (2 * km));

    /// <summary>The map tiles under a page this big with the place in its middle, drawn at their own size or a little smaller.</summary>
    public static IEnumerable<MapTile> Tiles(double latitude, double longitude, int km, double width, double height)
    {
        latitude = Math.Clamp(latitude, -85, 85);
        double perKm = UnitsPerKm(width, height, km), round = EarthKm * Cos(latitude);
        int zoom = Math.Clamp((int)Math.Ceiling(Math.Log2(perKm * round / TilePixels)), 0, 18);
        int across = 1 << zoom;
        double size = perKm * round / across, sine = Math.Sin(latitude * Math.PI / 180);
        double x = (longitude + 180) / 360 * across, y = (.5 - Math.Log((1 + sine) / (1 - sine)) / (4 * Math.PI)) * across;
        for (int row = (int)Math.Floor(y - height / 2 / size); row <= (int)Math.Floor(y + height / 2 / size); row++)
            for (int column = (int)Math.Floor(x - width / 2 / size); column <= (int)Math.Floor(x + width / 2 / size); column++)
                if (row >= 0 && row < across)
                    yield return new(zoom, (column % across + across) % across, row, width / 2 + (column - x) * size, height / 2 + (row - y) * size, size);
    }

    /// <summary>The address of a tile, or null for a server address that is not usable (settings.json can name another one).</summary>
    public static string? TileUrl(string? server, MapTile tile)
    {
        if (string.IsNullOrWhiteSpace(server)) server = DefaultTiles;
        if (!server.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || !new[] { "{z}", "{x}", "{y}" }.All(server.Contains)) return null;
        return server.Replace("{z}", $"{tile.Zoom}").Replace("{x}", $"{tile.X}").Replace("{y}", $"{tile.Y}");
    }

    /// <summary>How long a tile is kept: what its server says, seven days at least.</summary>
    public static TimeSpan KeepFor(TimeSpan? served) => served is { TotalDays: > 7 } longer ? longer.TotalDays > 60 ? TimeSpan.FromDays(60) : longer : TimeSpan.FromDays(7);

    public static Task<string?> FetchAsync(double latitude, double longitude, int km, CancellationToken token) =>
        WeatherCache.GetAsync<string>("openmeteo", FormattableString.Invariant($"rainmap|{latitude:0.00},{longitude:0.00}|{km}"), TimeSpan.FromMinutes(30), async ct =>
            (await WeatherHttp.GetAsync("openmeteo", Url(latitude, longitude, km), ct)).Body is { } body && Parse(body) is not null ? body : null, token);
}
