using System.Globalization;
using DeckIsland.Core;

internal static class RainMapTests
{
    public static void Run(Action<string, bool> check)
    {
        const int count = RainMap.Columns * RainMap.Rows;
        var points = RainMap.Points(44.43, 26.10, 25).ToList();
        check("Rain map: the grid stands round the place, north west first", points.Count == count && Near(points[count / 2], (44.43, 26.10))
            && points[0].Latitude > 44.43 && points[0].Longitude < 26.10 && Math.Abs(points[0].Latitude - 44.43 - 25 / 111.32) < 1e-9);
        check("Rain map: the grid wraps past 180 degrees", RainMap.Points(-17, 179.99, 50).All(point => point.Longitude is >= -180 and <= 180) && RainMap.Points(89.9, 0, 50).All(point => point.Latitude <= 90));
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("ro-RO");
        string url = RainMap.Url(44.43, 26.10, 10);
        CultureInfo.CurrentCulture = before;
        check("Rain map: one request asks for every point, whatever the language", url.Split("latitude=")[1].Split('&')[0].Split(',').Length == count && url.Contains("44.43,"));

        var start = new DateTimeOffset(2026, 12, 24, 15, 0, 0, TimeSpan.FromHours(2));
        string Body(int points, string rain) => "[" + string.Join(',', Enumerable.Range(0, points).Select(i => $$$"""{"utc_offset_seconds":7200,"hourly":{"time":[{{{string.Join(',', Enumerable.Range(0, 26).Select(h => start.AddHours(h).ToUnixTimeSeconds()))}}}],"precipitation":[{{{string.Join(',', Enumerable.Range(0, 26).Select(h => rain == "" ? $"{i % RainMap.Columns}" : rain))}}}]}}""")) + "]";
        var field = RainMap.Parse(Body(count, ""));
        check("Rain map: the answer is read in the place's time", field is not null && field.Ends[0] == start && field.Ends[0].Offset == TimeSpan.FromHours(2) && field.Rain[1][0] == 1);
        check("Rain map: a missing or negative value counts as no rain", RainMap.Parse(Body(count, "null")) is { } empty && empty.Rain.All(point => point.All(v => v == 0)) && RainMap.Parse(Body(count, "-1"))!.Rain[0][0] == 0);
        check("Rain map: other answers are refused", RainMap.Parse(Body(count - 1, "")) is null && RainMap.Parse("""{"error":true}""") is null && RainMap.Parse("<html>") is null
            && RainMap.Parse("[" + string.Join(',', Enumerable.Repeat("{}", count)) + "]") is null && RainMap.Parse("[" + string.Join(',', Enumerable.Repeat("1", count)) + "]") is null);
        check("Rain map: between points the rain is mixed", RainMap.At(field!, 0, 0, 0) == 0 && RainMap.At(field!, 0, 1, 1) == 8 && Math.Abs(RainMap.At(field!, 0, .5, .3) - 4) < 1e-9 && Math.Abs(RainMap.At(field!, 0, 1 / 16.0, .5) - .5) < 1e-9);
        // At 15:20 the hour under way ends at 16:00; the last of today ends at midnight. Late in the day twelve hours are shown.
        var shown = RainMap.Shown(field!, start.AddMinutes(20));
        check("Rain map: the hours run from now to midnight, twelve at least", shown.Length == 12 && shown[0] == 1 && RainMap.Shown(field! with { Ends = [.. field!.Ends.Select(end => end.AddHours(-13))] }, start.AddHours(-13)) is { Length: 22 } early && early[^1] == 22
            && RainMap.Shown(field!, start.AddDays(3)).Length == 0);

        check("Rain map: the colours grow without a step", RainMap.Color(0).A == 0 && RainMap.Color(500).A == RainMap.Color(20).A
            && Enumerable.Range(1, 3000).All(i => { var (a, b) = (RainMap.Color((i - 1) / 100.0), RainMap.Color(i / 100.0)); return b.A >= a.A && b.A - a.A < 14 && Math.Abs(a.R - b.R) < 6 && Math.Abs(a.G - b.G) < 6; }));
        bool Covers(double lat, double lon, int km, double w, double h)
        {
            var tiles = RainMap.Tiles(lat, lon, km, w, h).ToList();
            return tiles.Count is > 0 and <= 40 && tiles.Min(t => t.Left) <= 0 && tiles.Min(t => t.Top) <= 0 && tiles.Max(t => t.Left + t.Size) >= w && tiles.Max(t => t.Top + t.Size) >= h
                && tiles.All(t => t.Size is > 127.9 and <= 256.001 && t.X >= 0 && t.X < 1 << t.Zoom);
        }
        check("Rain map: the tiles cover the page", new[] { 10, 25, 50 }.All(km => Covers(44.43, 26.10, km, 450, 230) && Covers(-17, 179.99, km, 450, 230) && Covers(69.6, 18.9, km, 900, 300)));
        // Bucharest's tile at zoom 10, by OpenStreetMap's own formula.
        check("Rain map: the place lies in the middle of its tile's place", RainMap.Tiles(44.4268, 26.1025, 25, 450, 230).Single(t => t.Left <= 225 && t.Left + t.Size > 225 && t.Top <= 115 && t.Top + t.Size > 115) is var tile
            && tile.X == (int)((26.1025 + 180) / 360 * (1 << tile.Zoom)) && tile.Y == (int)((1 - Math.Asinh(Math.Tan(44.4268 * Math.PI / 180)) / Math.PI) / 2 * (1 << tile.Zoom)));
        var one = new MapTile(10, 586, 368, 0, 0, 256);
        check("Rain map: the tile server can be changed, over https only", RainMap.TileUrl("", one) == "https://tile.openstreetmap.org/10/586/368.png" && RainMap.TileUrl(null, one) is not null
            && RainMap.TileUrl("https://maps.example/{z}/{x}/{y}.png?k=1", one) == "https://maps.example/10/586/368.png?k=1" && RainMap.TileUrl("http://maps.example/{z}/{x}/{y}.png", one) is null && RainMap.TileUrl("https://maps.example/", one) is null);
        check("Rain map: tiles are kept seven days at least", RainMap.KeepFor(null) == TimeSpan.FromDays(7) && RainMap.KeepFor(TimeSpan.FromHours(1)) == TimeSpan.FromDays(7) && RainMap.KeepFor(TimeSpan.FromDays(20)) == TimeSpan.FromDays(20) && RainMap.KeepFor(TimeSpan.FromDays(9999)) == TimeSpan.FromDays(60));
        check("Rain map: settings without a tile server load", System.Text.Json.JsonSerializer.Deserialize<WeatherSettings>("{}") is { MapTiles: "" });
    }

    private static bool Near((double A, double B) a, (double A, double B) b) => Math.Abs(a.A - b.A) < 1e-9 && Math.Abs(a.B - b.B) < 1e-9;
}
