namespace DeckIsland.Core;

// The cities the Clock widget can show beside your own time, each with its Windows time zone.
public static class WorldClocks
{
    public const int Maximum = 3;

    // The hand-picked cities (capitals and big cities without a time zone name of their own) with their Windows zones.
    private static readonly (string City, string Zone)[] Curated = new (string City, string Zone)[]
    {
        ("Abu Dhabi", "Arabian Standard Time"),
        ("Accra", "Greenwich Standard Time"),
        ("Addis Ababa", "E. Africa Standard Time"),
        ("Adelaide", "Cen. Australia Standard Time"),
        ("Algiers", "W. Central Africa Standard Time"),
        ("Amman", "Jordan Standard Time"),
        ("Amsterdam", "W. Europe Standard Time"),
        ("Anchorage", "Alaskan Standard Time"),
        ("Ankara", "Turkey Standard Time"),
        ("Athens", "GTB Standard Time"),
        ("Atlanta", "Eastern Standard Time"),
        ("Auckland", "New Zealand Standard Time"),
        ("Baghdad", "Arabic Standard Time"),
        ("Baku", "Azerbaijan Standard Time"),
        ("Bangkok", "SE Asia Standard Time"),
        ("Barcelona", "Romance Standard Time"),
        ("Beijing", "China Standard Time"),
        ("Beirut", "Middle East Standard Time"),
        ("Belgrade", "Central Europe Standard Time"),
        ("Berlin", "W. Europe Standard Time"),
        ("Bern", "W. Europe Standard Time"),
        ("Bogotá", "SA Pacific Standard Time"),
        ("Boston", "Eastern Standard Time"),
        ("Brasília", "E. South America Standard Time"),
        ("Bratislava", "Central Europe Standard Time"),
        ("Brisbane", "E. Australia Standard Time"),
        ("Brussels", "Romance Standard Time"),
        ("Bucharest", "GTB Standard Time"),
        ("Budapest", "Central Europe Standard Time"),
        ("Buenos Aires", "Argentina Standard Time"),
        ("Cairo", "Egypt Standard Time"),
        ("Calgary", "Mountain Standard Time"),
        ("Cape Town", "South Africa Standard Time"),
        ("Caracas", "Venezuela Standard Time"),
        ("Casablanca", "Morocco Standard Time"),
        ("Chicago", "Central Standard Time"),
        ("Chișinău", "E. Europe Standard Time"),
        ("Colombo", "Sri Lanka Standard Time"),
        ("Copenhagen", "Romance Standard Time"),
        ("Dallas", "Central Standard Time"),
        ("Damascus", "Syria Standard Time"),
        ("Dhaka", "Bangladesh Standard Time"),
        ("Denver", "Mountain Standard Time"),
        ("Doha", "Arab Standard Time"),
        ("Dubai", "Arabian Standard Time"),
        ("Dublin", "GMT Standard Time"),
        ("Edinburgh", "GMT Standard Time"),
        ("Frankfurt", "W. Europe Standard Time"),
        ("Geneva", "W. Europe Standard Time"),
        ("Guatemala City", "Central America Standard Time"),
        ("Hanoi", "SE Asia Standard Time"),
        ("Havana", "Cuba Standard Time"),
        ("Helsinki", "FLE Standard Time"),
        ("Ho Chi Minh City", "SE Asia Standard Time"),
        ("Hong Kong", "China Standard Time"),
        ("Honolulu", "Hawaiian Standard Time"),
        ("Houston", "Central Standard Time"),
        ("Islamabad", "Pakistan Standard Time"),
        ("Istanbul", "Turkey Standard Time"),
        ("Jakarta", "SE Asia Standard Time"),
        ("Jerusalem", "Israel Standard Time"),
        ("Johannesburg", "South Africa Standard Time"),
        ("Kabul", "Afghanistan Standard Time"),
        ("Karachi", "Pakistan Standard Time"),
        ("Kathmandu", "Nepal Standard Time"),
        ("Kolkata", "India Standard Time"),
        ("Kuala Lumpur", "Singapore Standard Time"),
        ("Kuwait City", "Arab Standard Time"),
        ("Kyiv", "FLE Standard Time"),
        ("Lagos", "W. Central Africa Standard Time"),
        ("Las Vegas", "Pacific Standard Time"),
        ("Lima", "SA Pacific Standard Time"),
        ("Lisbon", "GMT Standard Time"),
        ("London", "GMT Standard Time"),
        ("Los Angeles", "Pacific Standard Time"),
        ("Luxembourg", "W. Europe Standard Time"),
        ("Madrid", "Romance Standard Time"),
        ("Manila", "Singapore Standard Time"),
        ("Melbourne", "AUS Eastern Standard Time"),
        ("Mexico City", "Central Standard Time (Mexico)"),
        ("Miami", "Eastern Standard Time"),
        ("Milan", "W. Europe Standard Time"),
        ("Minsk", "Belarus Standard Time"),
        ("Monterrey", "Central Standard Time (Mexico)"),
        ("Montevideo", "Montevideo Standard Time"),
        ("Montreal", "Eastern Standard Time"),
        ("Moscow", "Russian Standard Time"),
        ("Mumbai", "India Standard Time"),
        ("Munich", "W. Europe Standard Time"),
        ("Muscat", "Arabian Standard Time"),
        ("Nairobi", "E. Africa Standard Time"),
        ("New Delhi", "India Standard Time"),
        ("New York", "Eastern Standard Time"),
        ("Nicosia", "GTB Standard Time"),
        ("Oslo", "W. Europe Standard Time"),
        ("Ottawa", "Eastern Standard Time"),
        ("Panama City", "SA Pacific Standard Time"),
        ("Paris", "Romance Standard Time"),
        ("Perth", "W. Australia Standard Time"),
        ("Phoenix", "US Mountain Standard Time"),
        ("Prague", "Central Europe Standard Time"),
        ("Reykjavík", "Greenwich Standard Time"),
        ("Riga", "FLE Standard Time"),
        ("Rio de Janeiro", "E. South America Standard Time"),
        ("Riyadh", "Arab Standard Time"),
        ("Rome", "W. Europe Standard Time"),
        ("San Francisco", "Pacific Standard Time"),
        ("San José", "Central America Standard Time"),
        ("Santiago", "Pacific SA Standard Time"),
        ("Santo Domingo", "SA Western Standard Time"),
        ("São Paulo", "E. South America Standard Time"),
        ("Seattle", "Pacific Standard Time"),
        ("Seoul", "Korea Standard Time"),
        ("Shanghai", "China Standard Time"),
        ("Singapore", "Singapore Standard Time"),
        ("Sofia", "FLE Standard Time"),
        ("Stockholm", "W. Europe Standard Time"),
        ("Sydney", "AUS Eastern Standard Time"),
        ("Taipei", "Taipei Standard Time"),
        ("Tallinn", "FLE Standard Time"),
        ("Tashkent", "West Asia Standard Time"),
        ("Tbilisi", "Georgian Standard Time"),
        ("Tehran", "Iran Standard Time"),
        ("Tel Aviv", "Israel Standard Time"),
        ("Tokyo", "Tokyo Standard Time"),
        ("Toronto", "Eastern Standard Time"),
        ("Tunis", "W. Central Africa Standard Time"),
        ("Ulaanbaatar", "Ulaanbaatar Standard Time"),
        ("Vancouver", "Pacific Standard Time"),
        ("Vienna", "W. Europe Standard Time"),
        ("Vilnius", "FLE Standard Time"),
        ("Warsaw", "Central European Standard Time"),
        ("Washington", "Eastern Standard Time"),
        ("Wellington", "New Zealand Standard Time"),
        ("Yerevan", "Caucasus Standard Time"),
        ("Zagreb", "Central European Standard Time"),
        ("Zurich", "W. Europe Standard Time")
    };

    // Alphabetical, the way the pickers list them: the curated cities, then every other place the IANA database names
    // (WorldZones) that this machine can resolve, with its IANA zone.
    // Built on first use: resolving every zone reads the registry (~100 ms), which a start that only checks saved cities skips (Known).
    public static IReadOnlyList<(string City, string Zone)> Cities => LazyCities.Value;
    private static readonly Lazy<(string City, string Zone)[]> LazyCities = new(() => Curated
        .Concat(WorldZones.Ids.Select(id => (City: WorldZones.City(id), Zone: id)).Where(item => Resolves(item.Zone)))
        .DistinctBy(item => item.City, StringComparer.OrdinalIgnoreCase)
        .OrderBy(item => item.City, StringComparer.Create(System.Globalization.CultureInfo.InvariantCulture, ignoreCase: true)).ToArray());

    // Whether Cities holds this exact name, resolving only the zones named like it. Same pick as Cities: the first entry whose
    // name matches ignoring case (curated ones need no resolving) decides, and its spelling must match exactly.
    private static bool Known(string? city)
    {
        if (city is null) return false;
        var first = Curated.Concat(WorldZones.Ids.Select(id => (City: WorldZones.City(id), Zone: id)))
            .FirstOrDefault(item => string.Equals(item.City, city, StringComparison.OrdinalIgnoreCase)
                && (Curated.Contains(item) || Resolves(item.Zone)));
        return first.City == city;
    }

    private static bool Resolves(string zone)
    {
        try { TimeZoneInfo.FindSystemTimeZoneById(zone); return true; }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException) { return false; }
    }

    /// <summary>The cities whose name or zone holds `query`, those that start with it first; none for an empty one.</summary>
    public static IEnumerable<(string City, string Zone)> Search(string query)
    {
        string q = query.Trim();
        return q.Length == 0 ? [] : Cities
            .Where(c => c.City.Contains(q, StringComparison.CurrentCultureIgnoreCase) || c.Zone.Contains(q.Replace(' ', '_'), StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c.City.StartsWith(q, StringComparison.CurrentCultureIgnoreCase) ? 0 : 1);
    }

    public static TimeZoneInfo? Zone(string city)
    {
        foreach (var (name, zone) in Cities)
            if (name == city)
                try { return TimeZoneInfo.FindSystemTimeZoneById(zone); }
                catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException) { return null; }
        return null;
    }

    // Known cities only, at most three; an empty entry keeps its position so the second and third pickers stay put.
    public static List<string> Normalize(IEnumerable<string>? cities)
        => [.. (cities ?? []).Take(Maximum).Select(city => Known(city) ? city : "")];
}
