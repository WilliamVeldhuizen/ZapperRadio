using System.Text.Json;
using System.Text.Json.Serialization;
using ZapperRadio.Core.Models;

namespace ZapperRadio.Core.Playback;

/// <summary>
/// What you actually heard, newest first: the songs that came out of the speakers, and the zaps between the stations
/// they came from. Where <see cref="PlayHistory"/> keeps what every favorite played, this keeps only the station being
/// listened to, as heard, so a song played from the time-shift buffer is dated to when you heard it.
/// A song counts once it was heard for <see cref="MinHeard"/>: one zapped past in a few seconds was not listened to.
/// It is only a few dozen songs a day, so it is kept for a week.
/// </summary>
public sealed class ListeningLog
{
    /// <summary>How long a song has to be heard before it counts as heard.</summary>
    public static readonly TimeSpan MinHeard = TimeSpan.FromSeconds(15);

    /// <summary>How long a song or zap stays in the log.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    /// <summary>A ceiling on top of <see cref="Retention"/>, so a station that changes its title every few seconds cannot fill the file.</summary>
    public const int MaxEntries = 5000;

    /// <summary>How long after a song was kept hearing it again on the same station is still that same playing of it.</summary>
    private static readonly TimeSpan SamePlaying = TimeSpan.FromMinutes(10);

    /// <summary>How far apart the moment a station announced a song and the moment it was heard can be, with the buffer in between.</summary>
    private static readonly TimeSpan HeardWithin = TimeSpan.FromMinutes(60);

    private readonly List<PlayedTrack> _songs = [];
    private readonly List<Zap> _zaps = [];

    /// <summary>The song being heard and since when, not yet kept or already kept as <see cref="Current"/>.</summary>
    private PlayedTrack? _hearing;

    /// <summary>The songs heard, newest first.</summary>
    public IReadOnlyList<PlayedTrack> Songs => _songs;

    /// <summary>The zaps between stations, newest first.</summary>
    public IReadOnlyList<Zap> Zaps => _zaps;

    /// <summary>The kept song that is still being heard, or null.</summary>
    public PlayedTrack? Current { get; private set; }

    /// <summary>When the song being heard counts as heard, so the caller knows when to <see cref="Commit"/>; null when nothing is waiting.</summary>
    public DateTimeOffset? DueAt => _hearing is { } hearing && Current is null ? hearing.PlayedAt + MinHeard : null;

    /// <summary>
    /// Tells what is heard now: a song (its title as the station sends it) on a station, or nothing (null) during a
    /// break, while stopped, or while a station plays something without a title.
    /// </summary>
    public void Listen(string? title, string stationName, string stationUrl, DateTimeOffset now)
    {
        var text = TrackTitle.Normalize(title);
        if (text.Length == 0 || IsSameText(text, stationName))
        {
            _hearing = null;
            Current = null;
            return;
        }

        if (_hearing is { } hearing && hearing.StationUrl == stationUrl && IsSameText(hearing.Title, text))
        {
            return;
        }

        // Back to the song that was just kept, after a moment away from it: still the same playing of it.
        if (_songs.FirstOrDefault(s => s.StationUrl == stationUrl) is { } last
            && IsSameText(last.Title, text) && now - last.PlayedAt < SamePlaying)
        {
            _hearing = last;
            Current = last;
            return;
        }

        _hearing = new PlayedTrack(text, stationName, stationUrl, now);
        Current = null;
    }

    /// <summary>Keeps the song being heard once it has been heard long enough, and returns it; null when there is nothing (new) to keep.</summary>
    public PlayedTrack? Commit(DateTimeOffset now)
    {
        if (_hearing is not { } hearing || Current is not null || now - hearing.PlayedAt < MinHeard)
        {
            return null;
        }

        _songs.Insert(0, hearing);
        Current = hearing;
        Prune(now);
        return hearing;
    }

    public void AddZap(Zap zap)
    {
        _zaps.Insert(0, zap);
        Prune(zap.At);
    }

    /// <summary>Whether a song a station played, from <see cref="PlayHistory"/>, is one that was heard.</summary>
    public bool WasHeard(PlayedTrack played) =>
        _songs.Any(s => s.StationUrl == played.StationUrl
                        && IsSameText(s.Title, played.Title)
                        && s.PlayedAt >= played.PlayedAt - TimeSpan.FromMinutes(2)
                        && s.PlayedAt <= played.PlayedAt + HeardWithin);

    /// <summary>Drops what has grown too old. Only ever removes from the end of the lists.</summary>
    public void Prune(DateTimeOffset now)
    {
        var oldest = now - Retention;
        while (_songs.Count > 0 && (_songs.Count > MaxEntries || _songs[^1].PlayedAt < oldest))
        {
            _songs.RemoveAt(_songs.Count - 1);
        }

        while (_zaps.Count > 0 && (_zaps.Count > MaxEntries || _zaps[^1].At < oldest))
        {
            _zaps.RemoveAt(_zaps.Count - 1);
        }
    }

    /// <summary>Fills the log from a saved one, keeping only what is still recent enough.</summary>
    public void Load(ListeningLogData data, DateTimeOffset now)
    {
        _songs.Clear();
        _zaps.Clear();
        _hearing = null;
        Current = null;
        _songs.AddRange(data.Songs.OrderByDescending(s => s.PlayedAt));
        _zaps.AddRange(data.Zaps.OrderByDescending(z => z.At));
        Prune(now);
    }

    private static bool IsSameText(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}

/// <summary>The listening log as it is saved.</summary>
public sealed record ListeningLogData(List<PlayedTrack> Songs, List<Zap> Zaps);

/// <summary>Keeps the listening log in its own file next to the settings, like the play history.</summary>
public sealed class ListeningLogStore(string path)
{
    public ListeningLogData Load()
    {
        try
        {
            if (File.Exists(path))
            {
                using var stream = File.OpenRead(path);
                if (JsonSerializer.Deserialize(stream, ListeningLogJsonContext.Default.ListeningLogData) is { } data)
                {
                    return new ListeningLogData(data.Songs ?? [], data.Zaps ?? []);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Like the history, a convenience; losing it is never worth an error.
        }

        return new ListeningLogData([], []);
    }

    public void Save(IReadOnlyList<PlayedTrack> songs, IReadOnlyList<Zap> zaps)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        using (var stream = File.Create(temp))
        {
            JsonSerializer.Serialize(stream, new ListeningLogData(songs.ToList(), zaps.ToList()), ListeningLogJsonContext.Default.ListeningLogData);
        }

        File.Move(temp, path, overwrite: true);
    }
}

[JsonSourceGenerationOptions(WriteIndented = false, IgnoreReadOnlyProperties = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(ListeningLogData))]
internal sealed partial class ListeningLogJsonContext : JsonSerializerContext;
