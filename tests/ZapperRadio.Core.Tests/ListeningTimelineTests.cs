using ZapperRadio.Core.Models;
using ZapperRadio.Core.Playback;

namespace ZapperRadio.Core.Tests;

public class ListeningTimelineTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(1), "Test", "Test");
    private static readonly DateTimeOffset Evening = new(2026, 12, 3, 21, 30, 0, TimeSpan.FromHours(1));

    private static PlayedTrack Song(string title, string station, DateTimeOffset at) =>
        new(title, station, $"http://{station.ToLowerInvariant()}", at);

    private static Zap ZapAt(ZapKind kind, string from, string to, DateTimeOffset at) =>
        new(kind, from, $"http://{from.ToLowerInvariant()}", to, $"http://{to.ToLowerInvariant()}", at);

    [Fact]
    public void Heard_GroupsSongsOfOneStationIntoAStretch()
    {
        var songs = new[] { Song("B", "R2", Evening.AddMinutes(4)), Song("A", "R2", Evening) };

        var items = ListeningTimeline.Heard(songs, [], Zone);

        Assert.Collection(items,
            item => Assert.Equal(new DateOnly(2026, 12, 3), Assert.IsType<TimelineDay>(item).Date),
            item =>
            {
                var stretch = Assert.IsType<TimelineStretch>(item);
                Assert.Equal("R2", stretch.StationName);
                Assert.Equal(["B", "A"], stretch.Songs.Select(s => s.Title));
                Assert.Equal(Evening, stretch.Start);
            });
    }

    [Fact]
    public void Heard_PutsTheZapBetweenTheStretches()
    {
        var songs = new[]
        {
            Song("C", "R2", Evening.AddMinutes(10)),
            Song("B", "Q", Evening.AddMinutes(5)),
            Song("A", "R2", Evening),
        };
        var zaps = new[]
        {
            ZapAt(ZapKind.Back, "Q", "R2", Evening.AddMinutes(9)),
            ZapAt(ZapKind.AdBreak, "R2", "Q", Evening.AddMinutes(4)),
        };

        var items = ListeningTimeline.Heard(songs, zaps, Zone);

        Assert.Collection(items,
            item => Assert.IsType<TimelineDay>(item),
            item => Assert.Equal("R2", Assert.IsType<TimelineStretch>(item).StationName),
            item => Assert.Equal(ZapKind.Back, Assert.IsType<TimelineZap>(item).Zap.Kind),
            item => Assert.Equal("Q", Assert.IsType<TimelineStretch>(item).StationName),
            item => Assert.Equal(ZapKind.AdBreak, Assert.IsType<TimelineZap>(item).Zap.Kind),
            item =>
            {
                var stretch = Assert.IsType<TimelineStretch>(item);
                Assert.Equal("R2", stretch.StationName);
                // It ended where it was zapped away from.
                Assert.Equal(Evening.AddMinutes(4), stretch.End);
            });
    }

    [Fact]
    public void Heard_ShowsOnlyTheLastOfSeveralZapsWithNothingHeardBetween()
    {
        var songs = new[] { Song("B", "S", Evening.AddMinutes(6)), Song("A", "R2", Evening) };
        var zaps = new[]
        {
            ZapAt(ZapKind.AdBreak, "Q", "S", Evening.AddMinutes(5)),
            ZapAt(ZapKind.AdBreak, "R2", "Q", Evening.AddMinutes(4)),
        };

        var items = ListeningTimeline.Heard(songs, zaps, Zone);

        var zap = Assert.Single(items.OfType<TimelineZap>());
        Assert.Equal("S", zap.Zap.ToName);
        // The stretch before them ended at the first one.
        Assert.Equal(Evening.AddMinutes(4), items.OfType<TimelineStretch>().Last().End);
    }

    [Fact]
    public void Heard_SplitsAStretchOnAZapAwayAndBackToTheSameStation()
    {
        var songs = new[] { Song("B", "R2", Evening.AddMinutes(8)), Song("A", "R2", Evening) };
        var zaps = new[]
        {
            ZapAt(ZapKind.Back, "Q", "R2", Evening.AddMinutes(7)),
            ZapAt(ZapKind.Speech, "R2", "Q", Evening.AddMinutes(4)),
        };

        var items = ListeningTimeline.Heard(songs, zaps, Zone);

        Assert.Equal(2, items.OfType<TimelineStretch>().Count());
        Assert.Single(items.OfType<TimelineZap>());
    }

    [Fact]
    public void Heard_SplitsAStretchAfterALongSilence()
    {
        // Stopped and started again later, on the same station.
        var songs = new[] { Song("B", "R2", Evening.AddHours(2)), Song("A", "R2", Evening) };

        var items = ListeningTimeline.Heard(songs, [], Zone);

        Assert.Equal(2, items.OfType<TimelineStretch>().Count());
    }

    [Fact]
    public void Heard_StartsANewDayWithItsOwnHeading()
    {
        var songs = new[] { Song("B", "R2", Evening.AddHours(3)), Song("A", "R2", Evening.AddHours(2).AddMinutes(25)) };

        var items = ListeningTimeline.Heard(songs, [], Zone);

        Assert.Equal(
            [new DateOnly(2026, 12, 4), new DateOnly(2026, 12, 3)],
            items.OfType<TimelineDay>().Select(d => d.Date));
        Assert.Equal(2, items.OfType<TimelineStretch>().Count());
    }

    [Fact]
    public void Heard_ShowsAZapNewerThanAnySongAtTheTop()
    {
        var songs = new[] { Song("A", "R2", Evening) };
        var zaps = new[] { ZapAt(ZapKind.AdBreak, "R2", "Q", Evening.AddMinutes(4)) };

        var items = ListeningTimeline.Heard(songs, zaps, Zone);

        Assert.Collection(items,
            item => Assert.IsType<TimelineDay>(item),
            item => Assert.IsType<TimelineZap>(item),
            item => Assert.IsType<TimelineStretch>(item));
    }

    [Fact]
    public void Heard_LeavesOutZapsOlderThanAnySong()
    {
        var songs = new[] { Song("A", "R2", Evening) };
        var zaps = new[] { ZapAt(ZapKind.AdBreak, "Q", "R2", Evening.AddMinutes(-1)) };

        Assert.Empty(ListeningTimeline.Heard(songs, zaps, Zone).OfType<TimelineZap>());
    }

    [Fact]
    public void ByHour_GroupsSongsUnderTheHourTheyPlayedIn()
    {
        var songs = new[]
        {
            Song("C", "Q", new DateTimeOffset(2026, 12, 3, 22, 5, 0, TimeSpan.FromHours(1))),
            Song("B", "R2", new DateTimeOffset(2026, 12, 3, 21, 50, 0, TimeSpan.FromHours(1))),
            Song("A", "S", new DateTimeOffset(2026, 12, 3, 21, 10, 0, TimeSpan.FromHours(1))),
        };

        var items = ListeningTimeline.ByHour(songs, Zone);

        Assert.Collection(items,
            item => Assert.Equal(22, Assert.IsType<TimelineHour>(item).Start.Hour),
            item => Assert.Equal("C", Assert.IsType<TimelineSong>(item).Song.Title),
            item => Assert.Equal(21, Assert.IsType<TimelineHour>(item).Start.Hour),
            item => Assert.Equal("B", Assert.IsType<TimelineSong>(item).Song.Title),
            item => Assert.Equal("A", Assert.IsType<TimelineSong>(item).Song.Title));
    }
}
