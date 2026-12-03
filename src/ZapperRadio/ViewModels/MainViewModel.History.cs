using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using ZapperRadio.Core.Models;
using ZapperRadio.Core.Playback;
using ZapperRadio.Demo;
using ZapperRadio.Playback;

namespace ZapperRadio.ViewModels;

/// <summary>
/// The track history tab: what you heard, as panels per station on one rail with the zaps between them, or what
/// every favorite played, per hour, with the songs you heard standing out. A row of buttons above it chooses
/// between Heard, All and each favorite; it opens on Heard.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The buttons above the track history: Heard, All, then a button per favorite.</summary>
    public ObservableCollection<HistoryViewOption> HistoryViews { get; } = [];

    /// <summary>The lines of the track history as shown: headings, panels, zaps and songs.</summary>
    public ObservableCollection<HistoryRow> HistoryRows { get; } = [];

    /// <summary>What the list says when it has nothing to show, or empty while it has.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHistoryEmptyText))]
    public partial string HistoryEmptyText { get; set; } = "";

    public bool HasHistoryEmptyText => HistoryEmptyText.Length > 0;

    /// <summary>Whether the track history is a panel of its own next to the favorites, which it is when the window is wide enough.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHistoryNotDocked))]
    [NotifyPropertyChangedFor(nameof(IsHistoryVisible))]
    public partial bool IsHistoryDocked { get; set; }

    public bool IsHistoryNotDocked => !IsHistoryDocked;

    /// <summary>Whether the track history is on screen: always as a panel, or while its tab is chosen.</summary>
    public bool IsHistoryVisible => IsHistoryDocked || SelectedTab == MainTab.PlayHistory;

    partial void OnIsHistoryDockedChanged(bool value) => RefreshHistoryRows();

    /// <summary>
    /// Whether the window should be widened once to make room for the track history next to the favorites, which a
    /// window left at the narrower size of before this panel has not. Asked once; after that the size is the user's.
    /// </summary>
    public bool TakeWidenForHistory()
    {
        if (_settings.WidenedForHistory)
        {
            return false;
        }

        _settings.WidenedForHistory = true;
        SaveSettings();
        return true;
    }

    /// <summary>The key of the chosen button (<see cref="HistoryViewOption.Key"/>).</summary>
    private string _historyView = HistoryViewOption.HeardKey;

    /// <summary>The rows of the heard songs, so a heart on one stays in step with the favorite tracks.</summary>
    private readonly Dictionary<PlayedTrack, PlayedTrackViewModel> _heardEntries = [];

    /// <summary>Logos of stations that are no longer favorites, shown as their initials.</summary>
    private readonly Dictionary<string, StationLogoViewModel> _otherLogos = new(StringComparer.Ordinal);

    private bool _listeningChanged;

    /// <summary>The song shown as being heard, so the list follows when that changes.</summary>
    private PlayedTrack? _shownCurrent;

    private void LoadListeningLog()
    {
        _listening.Load(_listeningStore.Load(), DateTimeOffset.Now);
        foreach (var song in _listening.Songs)
        {
            HeardEntry(song);
        }
    }

    private PlayedTrackViewModel HeardEntry(PlayedTrack song)
    {
        if (!_heardEntries.TryGetValue(song, out var entry))
        {
            entry = new PlayedTrackViewModel(song) { IsSaved = FavoriteTracks.Any(t => t.IsSameSong(song.Title)) };
            _heardEntries[song] = entry;
        }

        return entry;
    }

    /// <summary>
    /// Tells the listening log what is heard now: the song of the station being listened to, as heard, or nothing.
    /// Called whenever what is heard may have changed.
    /// </summary>
    private void FollowListening(StationStream? active, string? track)
    {
        if (DemoMode.IsOn)
        {
            return;
        }

        var now = DateTimeOffset.Now;
        if (active is null)
        {
            _listening.Listen(null, "", "", now);
        }
        else
        {
            _listening.Listen(track, active.Station.Name, active.Station.Url, now);
        }

        _listeningTimer.Stop();
        if (_listening.DueAt is { } due)
        {
            var wait = due - now;
            _listeningTimer.Interval = wait > TimeSpan.FromMilliseconds(50) ? wait : TimeSpan.FromMilliseconds(50);
            _listeningTimer.Start();
        }

        if (_listening.Current != _shownCurrent)
        {
            RefreshHistoryRows();
        }
    }

    /// <summary>The song being heard has been heard long enough to count.</summary>
    private void CommitListening()
    {
        if (_listening.Commit(DateTimeOffset.Now) is { } song)
        {
            HeardEntry(song);
            _listeningChanged = true;
            SaveHistoryLater();
            RefreshHistoryRows();
        }
    }

    /// <summary>Notes a change of the station being listened to, and why, for the zap shown between the panels.</summary>
    private void RecordZap(ZapKind kind, Station from, Station to)
    {
        if (DemoMode.IsOn || from.Url == to.Url)
        {
            return;
        }

        _listening.AddZap(new Zap(kind, from.Name, from.Url, to.Name, to.Url, DateTimeOffset.Now));
        _listeningChanged = true;
        SaveHistoryLater();
    }

    /// <summary>Puts Heard, All and a button per favorite above the track history, keeping the choice when it still exists.</summary>
    private void RefreshHistoryViews()
    {
        var options = new List<HistoryViewOption>
        {
            new(HistoryViewOption.HeardKey, Localizer.Get("HistoryHeard"), null),
            new(HistoryViewOption.AllKey, Localizer.Get("HistoryAll"), null),
        };
        options.AddRange(Favorites.Select(f => new HistoryViewOption(f.Station.Url, f.Station.Name, f.Logo)));

        if (options.All(o => o.Key != _historyView))
        {
            _historyView = HistoryViewOption.HeardKey;
        }

        HistoryViews.Clear();
        foreach (var option in options)
        {
            option.IsSelected = option.Key == _historyView;
            HistoryViews.Add(option);
        }

        RefreshHistoryRows();
    }

    /// <summary>One of the buttons above the track history was clicked.</summary>
    public void SelectHistoryView(HistoryViewOption option)
    {
        if (option.Key == _historyView)
        {
            return;
        }

        _historyView = option.Key;
        foreach (var other in HistoryViews)
        {
            other.IsSelected = other == option;
        }

        // Another list altogether, which starts at its top.
        HistoryRows.Clear();
        RefreshHistoryRows();
    }

    /// <summary>The tab opens on what you heard, whatever it showed last time.</summary>
    private void OnPlayHistoryShown()
    {
        if (HistoryViews.FirstOrDefault(o => o.Key == HistoryViewOption.HeardKey) is { } heard)
        {
            SelectHistoryView(heard);
        }

        RefreshHistoryRows();
    }

    /// <summary>Brings the shown lines up to date with the chosen button, the search and what was played and heard.</summary>
    private void RefreshHistoryRows()
    {
        _shownCurrent = _listening.Current;
        if (!IsHistoryVisible)
        {
            return;
        }

        var filter = new PlayedTrackFilter(HistorySearchText);
        var zone = TimeZoneInfo.Local;
        var rows = new List<HistoryRow>();
        if (_historyView == HistoryViewOption.HeardKey)
        {
            var songs = _listening.Songs.Where(filter.Matches).ToList();
            // Between the songs a search finds, a zap would point at songs that are not shown.
            var zaps = filter.IsEmpty ? _listening.Zaps : [];
            foreach (var item in ListeningTimeline.Heard(songs, zaps, zone))
            {
                rows.Add(item switch
                {
                    TimelineDay day => new HistoryHeadingRow($"day:{day.Date:yyyyMMdd}", DayText(day.Date)),
                    TimelineZap zap => new HistoryZapRow($"zap:{zap.Zap.At.UtcTicks}", ZapText(zap.Zap)),
                    TimelineStretch stretch => StretchRow(stretch),
                    _ => throw new InvalidOperationException(),
                });
            }
        }
        else
        {
            var station = _historyView == HistoryViewOption.AllKey ? null : _historyView;
            var entries = new Dictionary<PlayedTrack, PlayedTrackViewModel>();
            foreach (var entry in PlayHistory)
            {
                entries.TryAdd(entry.Track, entry);
            }

            var songs = PlayHistory
                .Select(e => e.Track)
                .Where(t => (station is null || t.StationUrl == station) && filter.Matches(t))
                .ToList();
            foreach (var item in ListeningTimeline.ByHour(songs, zone))
            {
                rows.Add(item switch
                {
                    TimelineHour hour => new HistoryHeadingRow($"hour:{hour.Start.UtcTicks}", HourText(hour.Start)),
                    TimelineSong song => PlayedRow(song.Song, entries.GetValueOrDefault(song.Song), showStation: station is null),
                    _ => throw new InvalidOperationException(),
                });
            }
        }

        HistoryRow.Sync(HistoryRows, rows);
        HistoryEmptyText = rows.Count > 0 ? ""
            : !filter.IsEmpty ? Localizer.Get("HistoryEmptySearch")
            : _historyView == HistoryViewOption.HeardKey ? Localizer.Get("HistoryEmptyHeard")
            : _historyView == HistoryViewOption.AllKey ? Localizer.Get("HistoryEmptyAll")
            : Localizer.Format("HistoryEmptyStation", HistoryViews.FirstOrDefault(o => o.Key == _historyView)?.Label ?? "");
    }

    private HistoryStretchRow StretchRow(TimelineStretch stretch)
    {
        var isNow = _listening.Current is { } current && stretch.Songs.Contains(current);
        var row = new HistoryStretchRow($"stretch:{stretch.StationUrl}:{stretch.Start.UtcTicks}", stretch.StationName, LogoOf(stretch.StationUrl, stretch.StationName))
        {
            IsNow = isNow,
            TimeRange = TimeRange(stretch.Start, isNow ? null : stretch.End),
        };
        foreach (var song in stretch.Songs)
        {
            row.Songs.Add(new HistorySongRow(
                $"heard:{song.StationUrl}:{song.PlayedAt.UtcTicks}", HeardEntry(song), Clock(song.PlayedAt), showStation: false, row.Logo, inPlayedList: false)
            {
                IsNow = song == _listening.Current,
            });
        }

        return row;
    }

    private HistorySongRow PlayedRow(PlayedTrack track, PlayedTrackViewModel? entry, bool showStation)
    {
        entry ??= new PlayedTrackViewModel(track);
        return new HistorySongRow($"played:{track.StationUrl}:{track.PlayedAt.UtcTicks}", entry, Clock(track.PlayedAt), showStation, LogoOf(track.StationUrl, track.StationName), inPlayedList: true)
        {
            IsHeard = _listening.WasHeard(track),
            IsNow = _listening.Current is { } current && current.StationUrl == track.StationUrl
                    && string.Equals(current.Title, track.Title, StringComparison.OrdinalIgnoreCase)
                    && current.PlayedAt >= track.PlayedAt - TimeSpan.FromMinutes(2),
        };
    }

    /// <summary>The logo of a favorite, or the initials of a station that no longer is one.</summary>
    private StationLogoViewModel LogoOf(string url, string name)
    {
        if (Favorites.FirstOrDefault(f => f.Station.Url == url) is { } favorite)
        {
            return favorite.Logo;
        }

        if (!_otherLogos.TryGetValue(url, out var logo))
        {
            logo = new StationLogoViewModel();
            logo.Reset(name);
            _otherLogos[url] = logo;
        }

        return logo;
    }

    /// <summary>"21:34 – 21:52", "21:34 – now" while it lasts (no end), or one time when it starts and ends in the same minute.</summary>
    private static string TimeRange(DateTimeOffset start, DateTimeOffset? end) =>
        end is not { } until ? $"{Clock(start)} – {Localizer.Get("HistoryNow")}"
        : Clock(start) == Clock(until) ? Clock(start)
        : $"{Clock(start)} – {Clock(until)}";

    /// <summary>A time on the 24-hour clock, as the history shows it in every language.</summary>
    private static string Clock(DateTimeOffset at) => at.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture);

    private static string DayText(DateOnly date)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        if (date == today)
        {
            return Localizer.Get("HistoryToday");
        }

        if (date == today.AddDays(-1))
        {
            return Localizer.Get("HistoryYesterday");
        }

        // The weekday and the date the way the language writes them, such as "Monday, December 1" or "maandag 1 december".
        var day = date.ToDateTime(TimeOnly.MinValue);
        var text = $"{day.ToString("dddd", CultureInfo.CurrentCulture)} {day.ToString("M", CultureInfo.CurrentCulture)}";
        return CultureInfo.CurrentCulture.TextInfo.ToUpper(text[0]) + text[1..];
    }

    private static string HourText(DateTimeOffset start)
    {
        var range = TimeRange(start, start.AddHours(1) > DateTimeOffset.Now ? null : start.AddHours(1));
        var date = DateOnly.FromDateTime(start.DateTime);
        return date == DateOnly.FromDateTime(DateTime.Now) ? range : $"{DayText(date)} · {range}";
    }

    private static string ZapText(Zap zap) => zap.Kind switch
    {
        ZapKind.AdBreak => Localizer.Format("ZapAdBreak", zap.ToName, zap.FromName),
        ZapKind.Speech => Localizer.Format("ZapSpeech", zap.ToName, zap.FromName),
        ZapKind.Back => Localizer.Format("ZapBack", zap.ToName),
        _ => Localizer.Format("ZapPicked", zap.ToName),
    };
}
