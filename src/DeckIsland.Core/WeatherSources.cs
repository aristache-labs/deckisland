namespace DeckIsland.Core;

// Ported from BrimDeck (WeatherSources.cs). Open-Meteo supplies forecasts and ANM supplies Romanian warnings.
//   WeatherSources.Models.cs            the data contract between the sources and the aggregator
//   WeatherSources.Aggregator.cs        fetches by domain and merges into a WeatherSnapshot
//   WeatherSources.OpenMeteo.cs         the source
//   WeatherSources.OpenMeteoMinutes.cs  Open-Meteo's 15-minute precipitation from regional models
//   WeatherSources.Tools.cs             Geo / WeatherCodes / WeatherClock / Json helpers

public sealed record WeatherSourceInfo(string Id, string Name, WeatherDomain[] Domains);

public interface IWeatherSource
{
    WeatherSourceInfo Info { get; }
    bool CanServe(City city, WeatherSettings settings);
    // need: the domains actually missing this time, so a source asks only for what covers them.
    Task<WeatherPart?> FetchAsync(City city, WeatherSettings settings, IReadOnlyCollection<WeatherDomain> need, CancellationToken token);
}

public static class WeatherSources
{
    public const string RomanianWarningAttribution = "https://opendata.geo.meteoromania.ro/catalog/ro.anm.warnings/";
    public static readonly IWeatherSource[] All = [new OpenMeteoSource(), new RomanianWarnings()];
    public static IWeatherSource? Find(string id) => All.FirstOrDefault(s => s.Info.Id == id) ?? (id == WeatherSettings.AutoSource ? All[0] : null);
    public static string Name(string id) => Find(id)?.Info.Name ?? id;

    // The source responsible for a domain, or null when none serves it here (the domain is not fetched this time).
    public static IWeatherSource? Owner(WeatherDomain domain, City city, WeatherSettings settings, string sourceId)
    {
        if (domain == WeatherDomain.Warning)
            return All.FirstOrDefault(source => source.Info.Domains.Contains(domain) && source.CanServe(city, settings));
        var chosen = Find(sourceId);
        return chosen is not null && chosen.Info.Domains.Contains(domain) && chosen.CanServe(city, settings) ? chosen : null;
    }
}
