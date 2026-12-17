using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using DeckIsland.Core;

namespace DeckIsland;

// The weather of the Clocks panel's cities: each city is looked up once (Weather.Search, the first match) and its reading fetched
// (Weather.Fetch), kept for a quarter of an hour. The panel draws again when one arrives; until then a city shows its sun or moon only.
internal sealed partial class DockReplacementBar
{
    private static readonly Dictionary<string, (WeatherReading Reading, DateTime At)> WorldReadings = [];
    private static readonly HashSet<string> WorldAsking = [];
    private static readonly TimeSpan WorldFresh = TimeSpan.FromMinutes(15);

    private WeatherReading? WorldReading(string city, bool here)
    {
        if (here) return Host.CurrentWeather;
        if (WorldReadings.TryGetValue(city, out var kept))
        {
            if (DateTime.UtcNow - kept.At > WorldFresh) WorldAsk(city);
            return kept.Reading;
        }
        WorldAsk(city);
        return null;
    }

    private void WorldAsk(string city)
    {
        if (!WorldAsking.Add(city)) return;
        var dispatcher = Dispatcher;
        _ = Task.Run(async () =>
        {
            try
            {
                var found = (await Weather.Search(city, chinese: false, CancellationToken.None).ConfigureAwait(false)).FirstOrDefault();
                if (found is null) return;
                var reading = await Weather.Fetch(new WeatherPoint(found.Name, found.Latitude, found.Longitude), CancellationToken.None).ConfigureAwait(false);
                if (reading is null) return;
                dispatcher.BeginInvoke(() => { WorldReadings[city] = (reading, DateTime.UtcNow); WorldRefresh(); }, DispatcherPriority.Background);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException) { /* no weather for this city */ }
            finally { dispatcher.BeginInvoke(() => WorldAsking.Remove(city), DispatcherPriority.Background); }
        });
    }
}
