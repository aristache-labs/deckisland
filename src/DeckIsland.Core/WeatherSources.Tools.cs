using System.Globalization;
using System.Text.Json;
using DeckIsland.Core;

namespace DeckIsland.Core;

// Ported from BrimDeck: place-name parts and distances.
public static class Geo
{
    // 城市级名称与省份：都从 City 唯一的完整名称里拆，区县城市取其所属地级市（国内源接口只认城市级）。
    public static (string City, string Province) Parts(City city) => City.GeoPartsOf(city.Name);
    // The place's own time zone, else estimated from the longitude (only a fallback for local sunrise/sunset).
    public static double UtcOffsetHours(City city, DateTimeOffset? at = null) => city.TimeZoneId is { Length: > 0 } id && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone.GetUtcOffset(at ?? DateTimeOffset.UtcNow).TotalHours : (int)Math.Round(city.Longitude / 15.0);

    // 球面距离（km），用于判断「IP 城市名和系统坐标是不是同一个地方」这类粗判定。
    public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double radius = 6371.0;
        double dLat = (lat2 - lat1) * Math.PI / 180.0, dLon = (lon2 - lon1) * Math.PI / 180.0;
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                 + Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return radius * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

}

// 城市时钟与日期轴定位：只有一套实现，数据层、设置页和视图都从这里取“今天”。
public static class WeatherClock
{
    // 公历日期键：来源返回的日期都是 yyyy-MM-dd，键不能跟随线程的区域性（佛历会把 2026 写成 2569）。
    public static string DateKey(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string MonthKey(DateTime date) => date.ToString("yyyyMM", CultureInfo.InvariantCulture);

    // 城市当地此刻；优先按快照保存的 IANA 时区解析（夏令时随之切换），拿不到时区才退回按经度估算的固定偏移。
    public static DateTimeOffset Now(WeatherSnapshot s)
    {
        if (!string.IsNullOrWhiteSpace(s.TimeZoneId)
            && TimeZoneInfo.TryFindSystemTimeZoneById(s.TimeZoneId, out var zone))
            return TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone);
        if (s.UtcOffsetMinutes is > -1440 and < 1440)
        {
            try { return DateTimeOffset.Now.ToOffset(TimeSpan.FromMinutes(s.UtcOffsetMinutes)); } catch { }
        }
        return DateTimeOffset.Now;
    }

    // 分钟降水的时间戳 → 绝对时刻。和风 fxTime 自带 +08:00；Open-Meteo time 是城市当地时间、不带偏移，
    // 后者必须按城市偏移解释，否则 DateTimeOffset.TryParse 会用本机时区，跨时区查城市时倒计时会错几个小时。
    public static DateTimeOffset? MinuteAt(WeatherSnapshot s, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        bool explicitOffset = text.EndsWith('Z') || (text.Length >= 6 && text[^6] is '+' or '-' && text[^3] == ':');
        if (explicitOffset)
            return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var stamped) ? stamped : null;
        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)) return null;
        try { return new DateTimeOffset(local, s.TimeZoneId is { Length: > 0 } id && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone.GetUtcOffset(local) : Now(s).Offset); } catch { return null; }
    }

}

// 各来源的天气代码统一成 Open-Meteo 使用的 WMO code，界面图标与配色只认这一套。
public static class WeatherCodes
{
    private static readonly double[] WindUpper = [0.2, 1.5, 3.3, 5.4, 7.9, 10.7, 13.8, 17.1, 20.7, 24.4, 28.4, 32.6, 36.9];
    // 风速 km/h → 蒲福风级：按各级风速上界（m/s）反向查表，来源没给风级（Open-Meteo）时由界面调用兜底。
    public static int FromWindSpeed(double? kmh)
    {
        if (kmh is not { } speed || double.IsNaN(speed)) return -1;
        double ms = speed / 3.6;
        for (int i = 0; i < WindUpper.Length; i++) if (ms <= WindUpper[i]) return i;
        return 12;
    }

    // 风向度数 → 8 方位角度（45° 一档，0/45/…/315）。边界按远离零取整，和图标旋转共用同一档。
    public static double Compass8Angle(double deg)
    {
        if (double.IsNaN(deg)) return double.NaN;
        double d = (deg % 360 + 360) % 360;
        return Math.Round(d / 45, MidpointRounding.AwayFromZero) * 45 % 360;
    }

    // 风向文字优先的 8 方位角度：来源给了 compass/中文方位时按文字画箭头，缺失时才按度数分档。
    // 这样「西南风」一定指向左下，不会被 198° 这种 16 方位边界值重新量化成南。
    public static double Wind8Angle(string? text, double deg)
    {
        double fromText = DegreesFromText(text);
        return double.IsNaN(fromText) ? Compass8Angle(deg) : Compass8Angle(fromText);
    }

    // 风向度数 → 8 方位文字（仅 tooltip 等紧凑展示用）。
    public static string DegreeToCompass(double deg)
    {
        string[] names = [Loc.T("北", "N"), Loc.T("东北", "NE"), Loc.T("东", "E"), Loc.T("东南", "SE"),
                          Loc.T("南", "S"), Loc.T("西南", "SW"), Loc.T("西", "W"), Loc.T("西北", "NW")];
        double angle = Compass8Angle(deg);
        if (double.IsNaN(angle)) return "";
        return names[((int)angle / 45) % 8];
    }

    // AQI 国标 HJ 633 的唯一分档：0=无数据，1..6=优/良/轻度/中度/重度/严重。
    // 等级文字、逐时短标签与 Open-Meteo 的 Level 都按这一档取值，阈值只在这里写一遍；展示色在 WeatherVisuals。
    public static int AqiBand(int aqi) => aqi switch
    {
        < 0 => 0, <= 50 => 1, <= 100 => 2, <= 150 => 3, <= 200 => 4, <= 300 => 5, _ => 6
    };

    // Open-Meteo 的 us_aqi 用美国标准：同样的 140 在中国标准里是「轻度污染」，在美标里是「对敏感人群不健康」。
    public static string UsAqiText(int aqi) => aqi switch
    {
        < 0 => "",
        <= 50 => Loc.T("优", "Good"),
        <= 100 => Loc.T("中等", "Moderate"),
        <= 150 => Loc.T("对敏感人群不健康", "Unhealthy for sensitive groups"),
        <= 200 => Loc.T("不健康", "Unhealthy"),
        <= 300 => Loc.T("非常不健康", "Very unhealthy"),
        _ => Loc.T("危险", "Hazardous")
    };

    // 中文/英文风向 → 角度，供箭头与文字保持同一档。
    public static double DegreesFromText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return double.NaN;
        string lower = text.ToLowerInvariant();
        if (text.Contains("东北") || lower.Contains("ne")) return 45;
        if (text.Contains("东南") || lower.Contains("se")) return 135;
        if (text.Contains("西南") || lower.Contains("sw")) return 225;
        if (text.Contains("西北") || lower.Contains("nw")) return 315;
        if (text.Contains('北') || lower is "n" or "north") return 0;
        if (text.Contains('东') || lower is "e" or "east") return 90;
        if (text.Contains('南') || lower is "s" or "south") return 180;
        if (text.Contains('西') || lower is "w" or "west") return 270;
        return double.NaN;
    }
}

// JSON 小工具：容忍 number/string 混用，缺失返回 null。
public static class Json
{
    public static JsonElement? Get(JsonElement root, string name) => root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) ? value : null;
    public static string? Text(JsonElement root, string name) => Get(root, name) is { } value && value.ValueKind switch { JsonValueKind.String => true, JsonValueKind.Number => true, _ => false } ? value.ToString() : null;
    public static double? Number(JsonElement root, string name)
    {
        if (Get(root, name) is not { } value) return null;
        if (value.ValueKind == JsonValueKind.Number) return value.GetDouble();
        return double.TryParse(value.ValueKind == JsonValueKind.String ? value.GetString() : null, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
    }
    public static int? Integer(JsonElement root, string name) => Number(root, name) is { } value ? (int)Math.Round(value) : null;
    public static string Esc(string text) => Uri.EscapeDataString(text);
}
