using System.Text.Json.Serialization;

namespace DeckIsland.Core;

// Ported from BrimDeck (Settings.cs): the saved place, the weather domains and the weather settings. DeckIsland keeps Open-Meteo
// only, so BrimDeck's source choice and QWeather key are left out.
// Name is the one place name: the full hierarchy as the search returned it ("Brașov · Brașov · Romania").
public sealed record City(string Name, double Latitude, double Longitude, string LocationId = "")
{
    public string StorageKey() => FormattableString.Invariant($"city/{Uri.EscapeDataString(Name)}/{Latitude:R}/{Longitude:R}/{Uri.EscapeDataString(LocationId)}");

    public string? TimeZoneId { get; init; }
    public const string Separator = " · ";
    public static string[] SplitLevels(string full)
        => full.Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    public static string Compose(params string?[] levels)
        => string.Join(Separator, levels.Where(level => !string.IsNullOrWhiteSpace(level)));

    [JsonIgnore] public string Brief => BriefOf(Name);
    public static string BriefOf(string full)
    {
        var levels = SplitLevels(full);
        return levels.Length <= 2 ? full : string.Join(Separator, levels[..2]);
    }
    public static string FirstOf(string full)
    {
        var levels = SplitLevels(full);
        return levels.Length == 0 ? "" : levels[0];
    }
    [JsonIgnore] public (string City, string Province) GeoParts => GeoPartsOf(Name);
    public string? CountryCode { get; init; }
    public static (string City, string Province) GeoPartsOf(string full)
    {
        var levels = SplitLevels(full);
        if (levels.Length >= 2) levels = levels[..^1];
        string province = levels.Length >= 2 ? levels[^1] : "";
        string city = levels.Length >= 3 ? levels[^2] : levels.Length > 0 ? levels[0] : "";
        return (city, province);
    }

    // DeckIsland's older single-city setting and the dock's city search use WeatherCity.
    public static City From(WeatherCity city) => new(city.ToString(), city.Latitude, city.Longitude);
    public WeatherCity ToWeatherCity()
    {
        var levels = SplitLevels(Name);
        return new(levels.FirstOrDefault() ?? Name, levels.Length > 2 ? levels[1] : null, levels.Length > 1 ? levels[^1] : null, Latitude, Longitude);
    }
}

// Weather domains requested by the aggregator.
public enum WeatherDomain { Current, Hourly, Daily, Minutely, Warning, Indices, Air, History }

// Which of the right column's three views the weather page shows; the last one chosen is kept.
public enum WeatherPane { Hours, Days, Details }
// The temperature unit of the weather page. Fahrenheit also shows pressure in inHg and distances in miles.
public enum TemperatureUnit { Celsius, Fahrenheit }
// How wind speed is written: the Beaufort scale, or a speed.
public enum WindUnit { Scale, Kmh, Ms, Mph }

public sealed class WeatherSettings
{
    public const string AutoSource = "auto";
    // Whether the current location is offered in the city menu and shown when no saved city is chosen.
    public bool UseLocation { get; set; } = true;
    public bool LocationChosen { get; set; }
    public TemperatureUnit Temperature { get; set; }
    public WindUnit Wind { get; set; } = WindUnit.Kmh;
    public WeatherPane Pane { get; set; }
    public bool Warnings { get; set; } = true;
    public bool RainAlerts { get; set; } = true;
    // The collapsed part: the place (its first level) and the condition when switched on; the temperature as measured or as it feels.
    public bool CompactCity { get; set; }
    public bool CompactCondition { get; set; }
    public bool CompactFeelsLike { get; set; }
    // Open-Meteo is the only source; snapshots are kept under this id.
    public string SourceFor(City? city) => AutoSource;

    /// <summary>Another server for the rain map's tiles ("https://…/{z}/{x}/{y}.png"), written in settings.json; empty: OpenStreetMap's own.</summary>
    public string MapTiles { get; set; } = "";

    public WeatherSettings Copy() => (WeatherSettings)MemberwiseClone();
    public void Normalize()
    {
        if (!Enum.IsDefined(Temperature)) Temperature = TemperatureUnit.Celsius;
        if (!Enum.IsDefined(Wind)) Wind = WindUnit.Kmh;
        if (!Enum.IsDefined(Pane)) Pane = WeatherPane.Hours;
    }
}
