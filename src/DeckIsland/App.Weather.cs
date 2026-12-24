using System.Net.Http;
using System.Text.Json;
using System.Windows.Threading;
using DeckIsland.Core;
using Windows.Devices.Geolocation;

namespace DeckIsland;

public partial class App
{
    // The weather of the collapsed part, the widgets and the dock (the page fetches its own, WeatherView). The panels showing weather, and the dock while it shows a weather widget.
    private readonly HashSet<object> _weatherViewers = [];
    private readonly DispatcherTimer _weatherTimer = new() { Interval = TimeSpan.FromMinutes(30) };
    private (bool Automatic, WeatherCity? City)? _weatherKey;
    private CancellationTokenSource? _weatherRequest;
    private readonly DispatcherTimer _weatherAlertTimer = new() { Interval = TimeSpan.FromMinutes(5) };
    private CancellationTokenSource? _weatherAlertRequest;
    private (City? City, bool Locate, bool Warnings, bool Rain)? _weatherAlertKey;
    private bool _weatherPermissionPending;
    private bool _weatherDenied;
    private (double Latitude, double Longitude, string Label)? _weatherLocality;
    internal WeatherReading? CurrentWeather { get; private set; }
    // The dock's weather panel shows the warnings the page does, on the place's clock.
    internal WarningItem[] CurrentWarnings { get; private set; } = [];
    internal TimeSpan WeatherWarningOffset { get; private set; }
    internal bool WeatherLoading { get; private set; }
    internal bool WeatherStale { get; private set; }
    internal bool WeatherNeedsLocation { get; private set; }
    internal event Action? WeatherChanged;

    internal void PresentWeather(object deck, bool wanted)
    {
        if (wanted) _weatherViewers.Add(deck);
        else _weatherViewers.Remove(deck);
        var key = (!Settings.ManualWeatherLocation, Settings.WeatherCity);
        if (!Settings.WeatherEnabled || _weatherViewers.Count == 0)
        {
            _weatherTimer.Stop();
            CancelWeather();
            WeatherLoading = false;
            if (Settings.WeatherEnabled && _weatherKey == key) return;
            _weatherKey = null;
            CurrentWeather = null;
            CurrentWarnings = [];
            WeatherStale = WeatherNeedsLocation = false;
            return;
        }
        bool resumed = !_weatherTimer.IsEnabled;
        if (resumed)
        {
            _weatherTimer.Tick -= WeatherTick;
            _weatherTimer.Tick += WeatherTick;
            _weatherTimer.Start();
        }
        if (_weatherKey != key)
        {
            _weatherKey = key;
            CurrentWeather = null;
            CurrentWarnings = [];
            WeatherStale = false;
        }
        else if (!resumed) return;
        StartWeatherRefresh();
    }

    private void WeatherTick(object? sender, EventArgs e) => StartWeatherRefresh();

    internal async Task RequestWeatherLocation()
    {
        if (_weatherPermissionPending) return;
        _weatherPermissionPending = true;
        CancelWeather();
        try { _weatherDenied = await Geolocator.RequestAccessAsync() != GeolocationAccessStatus.Allowed; }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        { _weatherDenied = true; }
        finally { _weatherPermissionPending = false; }
        StartWeatherRefresh();
    }

    private void StartWeatherRefresh()
    {
        if (_weatherKey is not { } key || _weatherPermissionPending || Exiting) return;
        CancelWeather();
        _weatherRequest = new();
        _ = RefreshWeather(key.Automatic, key.City, _weatherRequest.Token);
    }

    private void CancelWeather()
    {
        _weatherRequest?.Cancel();
        _weatherRequest?.Dispose();
        _weatherRequest = null;
    }

    private async Task RefreshWeather(bool automatic, WeatherCity? city, CancellationToken token)
    {
        // A showcase neither locates the PC nor asks the network: its invented city's weather stands in.
        if (Showcase.On)
        {
            CurrentWeather = Showcase.Weather(Showcase.Place);
            WeatherStale = WeatherNeedsLocation = WeatherLoading = false;
            NotifyWeather();
            return;
        }
        WeatherLoading = true;
        WeatherNeedsLocation = false;
        NotifyWeather();
        var point = automatic && !_weatherDenied ? await WindowsWeatherPoint(token) : null;
        if (token.IsCancellationRequested) return;
        if (point is not null)
        {
            if (_weatherLocality is { } locality && locality.Latitude == point.Latitude && locality.Longitude == point.Longitude)
                point = point with { Name = locality.Label };
            else
            {
                try
                {
                    var label = await Weather.ResolveDeviceLocation(point, token);
                    if (token.IsCancellationRequested) return;
                    if (label is not null)
                    {
                        _weatherLocality = (point.Latitude, point.Longitude, label);
                        point = point with { Name = label };
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException) { }
            }
        }
        else if (city is not null) point = new WeatherPoint(city.Label, city.Latitude, city.Longitude);
        if (token.IsCancellationRequested) return;
        WeatherReading? reading = null;
        try { if (point is not null) reading = await Weather.Fetch(point, token); }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException) { }
        if (token.IsCancellationRequested) return;
        var result = new WeatherUpdate(CurrentWeather, WeatherStale).Complete(point, reading, token);
        bool moved = CurrentWeather?.Place != result.Reading?.Place;
        CurrentWeather = result.Reading;
        if (moved && Decks.Select(deck => deck?.PanelSettings).Append(Settings).Any(settings => settings?.ThemeDaylight == PanelThemes.SunDaylight)) ApplyPanelTheme(systemChanged: true);
        WeatherStale = result.Stale;
        WeatherNeedsLocation = point is null;
        WeatherLoading = false;
        NotifyWeather();
        if (point is not null) await RefreshWeatherWarnings(point, token);
    }

    private async Task RefreshWeatherWarnings(WeatherPoint point, CancellationToken token)
    {
        var city = new City(City.Compose(point.Name.Split(", ")), point.Latitude, point.Longitude);
        try
        {
            WarningItem[] warnings = [];
            if (WeatherSources.Owner(WeatherDomain.Warning, city, Settings.Weather, WeatherSettings.AutoSource) is not null)
            {
                var (part, _) = await WeatherAggregator.FetchPartAsync(city, Settings.Weather, WeatherSettings.AutoSource, [WeatherDomain.Warning], token);
                // A failed fetch keeps the warnings already shown.
                if (part?.Warnings is not { } read) return;
                warnings = [.. read];
            }
            if (token.IsCancellationRequested) return;
            CurrentWarnings = warnings;
            WeatherWarningOffset = TimeSpan.FromHours(Geo.UtcOffsetHours(city));
            NotifyWeather();
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[Weather warnings] " + ex.Message); }
    }

    private void InitializeWeatherAlerts()
    {
        _weatherAlertTimer.Tick += (_, _) => StartWeatherAlerts();
        UpdateWeatherAlerts();
    }

    private void UpdateWeatherAlerts()
    {
        var city = Settings.WeatherCities.ElementAtOrDefault(Settings.WeatherSelected);
        bool enabled = !Exiting && !Showcase.On && Settings.WeatherEnabled && Settings.NoticesEnabled
            && (city is not null || Settings.Weather.UseLocation) && (Settings.Weather.Warnings || Settings.Weather.RainAlerts);
        (City?, bool, bool, bool)? key = enabled ? (city, Settings.Weather.UseLocation, Settings.Weather.Warnings, Settings.Weather.RainAlerts) : null;
        if (_weatherAlertKey == key) return;
        StopWeatherAlerts();
        _weatherAlertKey = key;
        if (key is null) return;
        _weatherAlertTimer.Start();
        StartWeatherAlerts();
    }

    private void StopWeatherAlerts()
    {
        _weatherAlertTimer.Stop();
        _weatherAlertRequest?.Cancel();
        _weatherAlertRequest = null;
    }

    private void StartWeatherAlerts()
    {
        if (_weatherAlertKey is not { } key || _weatherAlertRequest is not null || Exiting) return;
        var request = new CancellationTokenSource();
        _weatherAlertRequest = request;
        _ = CheckWeatherAlerts(key.City, key.Warnings, key.Rain, request);
    }

    // Alerts follow the selected place even when no weather page, widget, or collapsed part is showing.
    private async Task CheckWeatherAlerts(City? city, bool warnings, bool rain, CancellationTokenSource request)
    {
        var token = request.Token;
        try
        {
            if (city is null)
            {
                if (_weatherDenied || await WindowsWeatherPoint(token) is not { } point) return;
                string? label = _weatherLocality is { } known && known.Latitude == point.Latitude && known.Longitude == point.Longitude ? known.Label : null;
                if (label is null)
                {
                    try { label = await Weather.ResolveDeviceLocation(point, token); }
                    catch (Exception ex) when (ex is HttpRequestException or JsonException) { }
                    if (label is not null) _weatherLocality = (point.Latitude, point.Longitude, label);
                }
                city = new City(label is null ? Loc.T("当前位置", "Current location") : City.Compose(label.Split(", ")), point.Latitude, point.Longitude);
            }
            token.ThrowIfCancellationRequested();
            var settings = Settings.Weather;
            bool romania = WeatherSources.Owner(WeatherDomain.Warning, city, settings, WeatherSettings.AutoSource) is not null;
            var domains = new List<WeatherDomain>(3);
            if (warnings && romania) domains.Add(WeatherDomain.Warning);
            if (rain) domains.Add(WeatherDomain.Minutely);
            if (rain && romania) domains.Add(WeatherDomain.Hourly);
            var (part, sources) = await WeatherAggregator.FetchPartAsync(city, settings, WeatherSettings.AutoSource, domains, token);
            if (part is null || token.IsCancellationRequested) return;
            WeatherNotices.Check(this, city, new WeatherSnapshot
            {
                Name = city.Name, TimeZoneId = part.TimeZone ?? "", UtcOffsetMinutes = (int)Math.Round(Geo.UtcOffsetHours(city) * 60),
                Hours = [.. part.Hours ?? []], Minutes = [.. part.Minutes ?? []], Warnings = [.. part.Warnings ?? []], Sources = sources
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { System.Diagnostics.Debug.WriteLine("[Weather alerts] " + ex.Message); }
        catch (OperationCanceledException) { }
        finally
        {
            if (ReferenceEquals(_weatherAlertRequest, request)) _weatherAlertRequest = null;
            request.Dispose();
        }
    }

    // The weather settings changed (a city chosen, added or removed): the collapsed part and the widgets read the new place.
    internal void WeatherSettingsChanged()
    {
        UpdateWeatherAlerts();
        if (_weatherViewers.FirstOrDefault() is { } viewer) PresentWeather(viewer, true);
    }

    internal void OpenWeatherAddCity() => _settingsWindow?.OpenWeatherAddCity();

    private void NotifyWeather() => Dispatcher.BeginInvoke(new Action(() => WeatherChanged?.Invoke()));

    internal static async Task<WeatherPoint?> WindowsWeatherPoint(CancellationToken token)
    {
        try
        {
            var position = await new Geolocator { DesiredAccuracy = PositionAccuracy.Default }
                .GetGeopositionAsync(TimeSpan.FromMinutes(15), TimeSpan.FromSeconds(10)).AsTask(token);
            var point = position.Coordinate.Point.Position;
            if (WeatherPoint.Valid(point.Latitude, point.Longitude))
                return new("", Math.Round(point.Latitude, 2), Math.Round(point.Longitude, 2));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or TimeoutException or OperationCanceledException or System.Runtime.InteropServices.COMException) { }
        return null;
    }
}
