using ZapperRadio.Core.Models;

namespace ZapperRadio.Core.Playback;

/// <summary>A line of the track history as it is shown, newest first.</summary>
public abstract record TimelineItem;

/// <summary>The heading of a day.</summary>
public sealed record TimelineDay(DateOnly Date) : TimelineItem;

/// <summary>The heading of an hour, in local time.</summary>
public sealed record TimelineHour(DateTimeOffset Start) : TimelineItem;

/// <summary>
/// A stretch of listening to one station: the songs heard on it, newest first, from <see cref="Start"/>, when the
/// first of them was heard, to <see cref="End"/>, when it was zapped away from, or else when its last song began.
/// </summary>
public sealed record TimelineStretch(string StationName, string StationUrl, DateTimeOffset Start, DateTimeOffset End, IReadOnlyList<PlayedTrack> Songs) : TimelineItem;

/// <summary>The zap between two stretches.</summary>
public sealed record TimelineZap(Zap Zap) : TimelineItem;

/// <summary>A song on its own, under an hour.</summary>
public sealed record TimelineSong(PlayedTrack Song) : TimelineItem;

/// <summary>Lays out the track history: what was heard as stretches per station, and what every station played per hour.</summary>
public static class ListeningTimeline
{
    /// <summary>Songs heard further apart than this on the same station, with no zap between, were two separate times of listening.</summary>
    public static readonly TimeSpan StretchGap = TimeSpan.FromMinutes(30);

    /// <summary>
    /// What was heard, by day, as stretches of listening to one station with the zap between them. A stretch ends
    /// at a zap, at a change of station, after a long silence and at midnight. Of several zaps with nothing heard
    /// between them only the last is shown, the one that led to the station that was then listened to.
    /// </summary>
    /// <param name="songs">The songs heard, newest first.</param>
    /// <param name="zaps">The zaps, newest first.</param>
    public static IReadOnlyList<TimelineItem> Heard(IReadOnlyList<PlayedTrack> songs, IReadOnlyList<Zap> zaps, TimeZoneInfo zone)
    {
        var items = new List<object>();
        DateOnly? day = null;
        Stretch? current = null;
        Zap? newestZap = null;
        Zap? oldestZap = null;

        void EnsureDay(DateTimeOffset at)
        {
            var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);
            if (date != day)
            {
                items.Add(new TimelineDay(date));
                day = date;
                current = null;
            }
        }

        var zapIndex = 0;
        foreach (var song in songs)
        {
            // Every zap newer than this song lies between it and the stretch above it.
            while (zapIndex < zaps.Count && zaps[zapIndex].At > song.PlayedAt)
            {
                newestZap ??= zaps[zapIndex];
                oldestZap = zaps[zapIndex];
                zapIndex++;
            }

            if (newestZap is { } zap)
            {
                EnsureDay(zap.At);
                items.Add(new TimelineZap(zap));
                current = null;
            }

            EnsureDay(song.PlayedAt);
            if (current is null || current.Url != song.StationUrl || current.Start - song.PlayedAt > StretchGap)
            {
                current = new Stretch(song, oldestZap?.At ?? song.PlayedAt);
                items.Add(current);
            }
            else
            {
                current.Add(song);
            }

            newestZap = null;
            oldestZap = null;
        }

        return items.Select(item => item switch
        {
            Stretch s => new TimelineStretch(s.Name, s.Url, s.Start, s.End, s.Songs),
            _ => (TimelineItem)item,
        }).ToList();
    }

    /// <summary>Songs under the hour they played in, as the list of everything every favorite played shows them.</summary>
    /// <param name="songs">The songs, newest first.</param>
    public static IReadOnlyList<TimelineItem> ByHour(IReadOnlyList<PlayedTrack> songs, TimeZoneInfo zone)
    {
        var items = new List<TimelineItem>();
        DateTimeOffset? hour = null;
        foreach (var song in songs)
        {
            var local = TimeZoneInfo.ConvertTime(song.PlayedAt, zone);
            var start = new DateTimeOffset(local.Year, local.Month, local.Day, local.Hour, 0, 0, local.Offset);
            if (start != hour)
            {
                items.Add(new TimelineHour(start));
                hour = start;
            }

            items.Add(new TimelineSong(song));
        }

        return items;
    }

    private sealed class Stretch(PlayedTrack newest, DateTimeOffset end)
    {
        public string Name { get; } = newest.StationName;

        public string Url { get; } = newest.StationUrl;

        public DateTimeOffset End { get; } = end;

        public DateTimeOffset Start { get; private set; } = newest.PlayedAt;

        public List<PlayedTrack> Songs { get; } = [newest];

        public void Add(PlayedTrack older)
        {
            Songs.Add(older);
            Start = older.PlayedAt;
        }
    }
}
