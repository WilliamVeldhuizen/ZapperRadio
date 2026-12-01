using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZapperRadio.Core.Catalog;

/// <summary>
/// The most listened stations of every country, published next to the station list as
/// <c>stations/popular/NL.json</c> (one file per ISO country code) with <c>stations/popular/countries.json</c>.
/// ZapperRadio TV reads them to show a country's top stations without downloading the whole list. Built from the
/// same radio-browser.info download as the station list, by tools/StationListBuilder.
/// </summary>
public static class PopularStations
{
    /// <summary>How many stations a country's file holds at most.</summary>
    public const int PerCountry = 150;

    /// <summary>The folder next to the station list that holds the files.</summary>
    public const string FolderName = "popular";

    public const string CountriesFileName = "countries.json";

    // Names as UTF-8 text ("Één", not "Één"): readable, and smaller.
    private static readonly PopularStationsJsonContext Json = new(new JsonSerializerOptions(PopularStationsJsonContext.Default.Options)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    /// <summary>The file of a country, by its ISO code: "NL.json".</summary>
    public static string FileName(string countryCode) => $"{countryCode}.json";

    /// <summary>
    /// Every country's most listened stations that worked at radio-browser's last check, by ISO country code. The
    /// same stream, or a second entry with the same name, is listed once: the most listened one.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<PopularStation>> Build(IEnumerable<RadioBrowserStation> entries) =>
        entries
            .Where(e => e.LastCheckOk == 1)
            .Select(e => (Entry: e, Code: CountryCodeOf(e)))
            .Where(x => x.Code is not null)
            .GroupBy(x => x.Code!, StringComparer.Ordinal)
            .Select(g => (Code: g.Key, Stations: Top(g.Select(x => x.Entry))))
            .Where(x => x.Stations.Count > 0)
            .ToDictionary(x => x.Code, x => x.Stations, StringComparer.Ordinal);

    /// <summary>The most listened stations of one country, at most <see cref="PerCountry"/>.</summary>
    public static IReadOnlyList<PopularStation> Top(IEnumerable<RadioBrowserStation> entries)
    {
        var urls = new HashSet<string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<PopularStation>();
        foreach (var entry in entries
                     .OrderByDescending(e => e.ClickCount)
                     .ThenByDescending(e => e.Votes)
                     .ThenBy(e => e.StationUuid, StringComparer.Ordinal))
        {
            if (ToPopular(entry) is not { } station || !urls.Add(station.Url) || !names.Add(station.Name))
            {
                continue;
            }

            result.Add(station);
            if (result.Count == PerCountry)
            {
                break;
            }
        }

        return result;
    }

    /// <summary>
    /// The station as ZapperRadio TV lists it, or null without an id, a name or a stream it can play. The resolved
    /// stream is preferred: radio-browser has already followed the playlist (.pls, .m3u) to the stream in it.
    /// </summary>
    public static PopularStation? ToPopular(RadioBrowserStation entry)
    {
        var id = Clean(entry.StationUuid);
        var name = Clean(entry.Name);
        var url = Clean(entry.UrlResolved) is { Length: > 0 } resolved ? resolved : Clean(entry.Url);
        if (id.Length == 0 || name.Length == 0 || !IsWebAddress(url))
        {
            return null;
        }

        var logo = Clean(entry.Favicon);
        var tags = string.Join(",", Clean(entry.Tags).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase));
        return new PopularStation(id, name, url, IsWebAddress(logo) ? logo : null, tags);
    }

    /// <summary>Writes a file per country and the list of countries into <paramref name="folder"/>.</summary>
    public static void Write(string folder, IReadOnlyDictionary<string, IReadOnlyList<PopularStation>> popular, IReadOnlyDictionary<string, int> stationCounts)
    {
        Directory.CreateDirectory(folder);
        foreach (var (code, stations) in popular)
        {
            File.WriteAllText(Path.Combine(folder, FileName(code)), JsonSerializer.Serialize(stations.ToList(), Json.ListPopularStation));
        }

        var countries = popular.Keys
            .Order(StringComparer.Ordinal)
            .Select(code => new PopularCountry(code, stationCounts.GetValueOrDefault(code)))
            .ToList();
        File.WriteAllText(Path.Combine(folder, CountriesFileName), JsonSerializer.Serialize(countries, Json.ListPopularCountry));
    }

    /// <summary>How many working stations every country has, by ISO country code.</summary>
    public static IReadOnlyDictionary<string, int> CountStations(IEnumerable<RadioBrowserStation> entries) =>
        entries
            .Where(e => e.LastCheckOk == 1)
            .Select(CountryCodeOf)
            .OfType<string>()
            .GroupBy(code => code, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

    private static string? CountryCodeOf(RadioBrowserStation entry)
    {
        var code = Clean(entry.CountryCode).ToUpperInvariant();
        return code.Length == 2 && code.All(char.IsAsciiLetterUpper) ? code : null;
    }

    private static bool IsWebAddress(string text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private static string Clean(string? text) =>
        string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

/// <summary>A station in a country's popular list. <see cref="Id"/> is its stationuuid at radio-browser.info.</summary>
public sealed record PopularStation(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("logo")] string? Logo,
    [property: JsonPropertyName("tags")] string Tags);

/// <summary>A country that has a popular list, with how many working stations it has in all.</summary>
public sealed record PopularCountry(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("stations")] int Stations);

[JsonSourceGenerationOptions(WriteIndented = false, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(List<PopularStation>))]
[JsonSerializable(typeof(List<PopularCountry>))]
internal sealed partial class PopularStationsJsonContext : JsonSerializerContext;
