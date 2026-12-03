using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using ZapperRadio.Core.Playback;

namespace ZapperRadio.ViewModels;

/// <summary>
/// A line of the track history. Lines are matched by <see cref="Key"/> when the list is brought up to date, so a
/// line that stays is updated in place rather than drawn again (<see cref="ListSync"/>).
/// </summary>
public abstract class HistoryRow(string key) : ObservableObject
{
    public string Key { get; } = key;

    /// <summary>Takes over what may have changed from the line that replaces this one.</summary>
    public virtual void Update(HistoryRow newer)
    {
    }

    public static void Sync(IList<HistoryRow> target, IReadOnlyList<HistoryRow> source) =>
        ListSync.Sync(target, source, r => r.Key, (old, newer) => old.Update(newer));
}

/// <summary>The heading of a day, or of an hour.</summary>
public sealed partial class HistoryHeadingRow(string key, string text) : HistoryRow(key)
{
    [ObservableProperty]
    public partial string Text { get; set; } = text;

    public override void Update(HistoryRow newer) => Text = ((HistoryHeadingRow)newer).Text;
}

/// <summary>A zap between two stretches of listening, on the rail between their panels.</summary>
public sealed class HistoryZapRow(string key, string text) : HistoryRow(key)
{
    public string Text { get; } = text;
}

/// <summary>A panel of songs heard on one station, with the station and the time range top right.</summary>
public sealed partial class HistoryStretchRow(string key, string stationName, StationLogoViewModel logo) : HistoryRow(key)
{
    public string StationName { get; } = stationName;

    public StationLogoViewModel Logo { get; } = logo;

    [ObservableProperty]
    public partial string TimeRange { get; set; } = "";

    /// <summary>Whether this is the station being listened to, which the panel shows with an accent border.</summary>
    [ObservableProperty]
    public partial bool IsNow { get; set; }

    public ObservableCollection<HistoryRow> Songs { get; } = [];

    public override void Update(HistoryRow newer)
    {
        var stretch = (HistoryStretchRow)newer;
        TimeRange = stretch.TimeRange;
        IsNow = stretch.IsNow;
        Sync(Songs, stretch.Songs);
    }
}

/// <summary>A song on the rail: in a panel of what was heard, or under an hour of what every station played.</summary>
public sealed partial class HistorySongRow(string key, PlayedTrackViewModel entry, string time, bool showStation, StationLogoViewModel logo, bool inPlayedList) : HistoryRow(key)
{
    public PlayedTrackViewModel Entry { get; } = entry;

    /// <summary>The time it was heard or played, "HH:mm".</summary>
    public string Time { get; } = time;

    public string Song { get; } = Split(entry.Title).Song;

    /// <summary>The artist, or nothing when the station sent a title without one.</summary>
    public string Artist { get; } = Split(entry.Title).Artist;

    public bool HasArtist => Artist.Length > 0;

    /// <summary>Whether the line names the station, as it does in the list of every station; a panel names it once for all its songs.</summary>
    public bool ShowStation { get; } = showStation;

    public string StationName => Entry.Track.StationName;

    /// <summary>The line under the song: the artist, after the station when the line names it.</summary>
    public string Details => ShowStation && HasArtist ? $"{StationName} · {Artist}" : ShowStation ? StationName : Artist;

    public StationLogoViewModel Logo { get; } = logo;

    /// <summary>Whether it is a song a station played rather than one of the songs heard; those were all heard.</summary>
    public bool InPlayedList { get; } = inPlayedList;

    /// <summary>Whether it is the song being heard right now.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotNow))]
    [NotifyPropertyChangedFor(nameof(IsMarked))]
    public partial bool IsNow { get; set; }

    public bool IsNotNow => !IsNow;

    /// <summary>Whether it came out of the speakers; in the list of every station the others are dimmed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMarked))]
    [NotifyPropertyChangedFor(nameof(IsDimmed))]
    public partial bool IsHeard { get; set; } = true;

    /// <summary>Whether its dot on the rail is filled: the song heard now, and in the list of a station every song that was heard.</summary>
    public bool IsMarked => IsNow || (InPlayedList && IsHeard);

    public bool IsDimmed => InPlayedList && !IsHeard;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowActions))]
    public partial bool IsPointerOver { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowActions))]
    public partial bool HasFocus { get; set; }

    /// <summary>Whether finding and copying show: the panel is narrow, so only the heart stays put.</summary>
    public bool ShowActions => IsPointerOver || HasFocus;

    public override void Update(HistoryRow newer)
    {
        var song = (HistorySongRow)newer;
        IsNow = song.IsNow;
        IsHeard = song.IsHeard;
    }

    private static (string Song, string Artist) Split(string title) =>
        Core.Streaming.TrackDurations.SplitTitle(title) is { } parts ? (parts.Title, parts.Artist) : (title, "");
}

/// <summary>A button of the row above the track history: Heard, All, or one of the favorites.</summary>
public sealed partial class HistoryViewOption(string key, string label, StationLogoViewModel? logo) : ObservableObject
{
    public const string HeardKey = "heard";
    public const string AllKey = "all";

    /// <summary><see cref="HeardKey"/>, <see cref="AllKey"/>, or the stream URL of a favorite.</summary>
    public string Key { get; } = key;

    public string Label { get; } = label;

    public StationLogoViewModel? Logo { get; } = logo;

    public bool HasLogo => Logo is not null;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}
