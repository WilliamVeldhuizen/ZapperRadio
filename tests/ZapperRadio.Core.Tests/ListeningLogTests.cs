using ZapperRadio.Core.Models;
using ZapperRadio.Core.Playback;

namespace ZapperRadio.Core.Tests;

public class ListeningLogTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 21, 0, 0, TimeSpan.FromHours(1));

    [Fact]
    public void Commit_KeepsASongOnlyOnceItWasHeardLongEnough()
    {
        var log = new ListeningLog();
        log.Listen("Toto - Africa", "Radio 2", "http://radio2", Now);

        Assert.Null(log.Commit(Now.AddSeconds(14)));
        var song = log.Commit(Now.AddSeconds(15));

        Assert.Equal(new PlayedTrack("Toto - Africa", "Radio 2", "http://radio2", Now), song);
        Assert.Equal([song!], log.Songs);
    }

    [Fact]
    public void Commit_LeavesOutASongZappedPastSooner()
    {
        var log = new ListeningLog();
        log.Listen("Toto - Africa", "Radio 2", "http://radio2", Now);
        log.Listen("ABBA - Waterloo", "Qmusic", "http://qmusic", Now.AddSeconds(5));

        Assert.Null(log.Commit(Now.AddSeconds(16)));
        Assert.NotNull(log.Commit(Now.AddSeconds(20)));
        Assert.Equal(["ABBA - Waterloo"], log.Songs.Select(s => s.Title));
    }

    [Fact]
    public void Listen_ToNothingDropsTheSongBeingHeard()
    {
        var log = new ListeningLog();
        log.Listen("Toto - Africa", "Radio 2", "http://radio2", Now);
        log.Listen(null, "Radio 2", "http://radio2", Now.AddSeconds(10));

        Assert.Null(log.Commit(Now.AddSeconds(30)));
        Assert.Empty(log.Songs);
    }

    [Fact]
    public void Listen_IgnoresTheStationsOwnName()
    {
        var log = new ListeningLog();
        log.Listen("Radio 2", "Radio 2", "http://radio2", Now);

        Assert.Null(log.Commit(Now.AddMinutes(1)));
    }

    [Fact]
    public void Listen_ToTheSameSongAgainDoesNotRestartIt()
    {
        var log = new ListeningLog();
        log.Listen("Toto - Africa", "Radio 2", "http://radio2", Now);
        log.Listen("TOTO - Africa", "Radio 2", "http://radio2", Now.AddSeconds(10));

        Assert.NotNull(log.Commit(Now.AddSeconds(15)));
    }

    [Fact]
    public void Commit_KeepsASongOnce()
    {
        var log = new ListeningLog();
        log.Listen("Toto - Africa", "Radio 2", "http://radio2", Now);
        log.Commit(Now.AddSeconds(20));

        Assert.Null(log.Commit(Now.AddSeconds(40)));
        Assert.Single(log.Songs);
    }

    [Fact]
    public void Listen_BackToASongJustKeptDoesNotKeepItTwice()
    {
        // A short zap away and back, or a title that drops for a moment, is still the same song.
        var log = new ListeningLog();
        log.Listen("Toto - Africa", "Radio 2", "http://radio2", Now);
        log.Commit(Now.AddSeconds(20));
        log.Listen(null, "Radio 2", "http://radio2", Now.AddSeconds(30));
        log.Listen("Toto - Africa", "Radio 2", "http://radio2", Now.AddSeconds(40));

        Assert.Null(log.Commit(Now.AddMinutes(1)));
        Assert.Single(log.Songs);
        Assert.Equal(log.Songs[0], log.Current);
    }

    [Fact]
    public void Current_IsTheKeptSongStillBeingHeard()
    {
        var log = new ListeningLog();
        log.Listen("Toto - Africa", "Radio 2", "http://radio2", Now);
        Assert.Null(log.Current);

        var song = log.Commit(Now.AddSeconds(15));
        Assert.Equal(song, log.Current);

        log.Listen(null, "Radio 2", "http://radio2", Now.AddMinutes(4));
        Assert.Null(log.Current);
    }

    [Fact]
    public void DueAt_IsWhenTheSongBeingHeardCounts()
    {
        var log = new ListeningLog();
        Assert.Null(log.DueAt);

        log.Listen("Toto - Africa", "Radio 2", "http://radio2", Now);
        Assert.Equal(Now + ListeningLog.MinHeard, log.DueAt);

        log.Commit(Now.AddSeconds(15));
        Assert.Null(log.DueAt);
    }

    [Fact]
    public void AddZap_KeepsTheNewestFirst()
    {
        var log = new ListeningLog();
        log.AddZap(new Zap(ZapKind.AdBreak, "Radio 2", "http://radio2", "Qmusic", "http://qmusic", Now));
        log.AddZap(new Zap(ZapKind.Back, "Qmusic", "http://qmusic", "Radio 2", "http://radio2", Now.AddMinutes(3)));

        Assert.Equal([ZapKind.Back, ZapKind.AdBreak], log.Zaps.Select(z => z.Kind));
    }

    [Fact]
    public void Prune_DropsWhatIsOlderThanAWeek()
    {
        var log = new ListeningLog();
        log.Listen("Toto - Africa", "Radio 2", "http://radio2", Now);
        log.Commit(Now.AddSeconds(15));
        log.AddZap(new Zap(ZapKind.AdBreak, "Radio 2", "http://radio2", "Qmusic", "http://qmusic", Now.AddMinutes(4)));

        log.Prune(Now.AddDays(7));
        Assert.Single(log.Songs);
        Assert.Single(log.Zaps);

        log.Prune(Now.AddDays(7).AddMinutes(5));
        Assert.Empty(log.Songs);
        Assert.Empty(log.Zaps);
    }

    [Fact]
    public void Load_SortsAndPrunes()
    {
        var log = new ListeningLog();
        var old = new PlayedTrack("Toto - Africa", "Radio 2", "http://radio2", Now.AddDays(-8));
        var older = new PlayedTrack("Oasis - Wonderwall", "Radio 2", "http://radio2", Now.AddHours(-2));
        var newer = new PlayedTrack("ABBA - Waterloo", "Qmusic", "http://qmusic", Now.AddHours(-1));

        log.Load(new ListeningLogData([old, older, newer], []), Now);

        Assert.Equal([newer, older], log.Songs);
    }

    [Fact]
    public void WasHeard_MatchesTheSameSongOnTheSameStationAroundTheSameTime()
    {
        var log = new ListeningLog();
        // Played from the buffer, so heard two minutes after the station announced it.
        log.Listen("Toto - Africa", "Radio 2", "http://radio2", Now.AddMinutes(2));
        log.Commit(Now.AddMinutes(3));

        Assert.True(log.WasHeard(new PlayedTrack("Toto - Africa", "Radio 2", "http://radio2", Now)));
        Assert.False(log.WasHeard(new PlayedTrack("Toto - Africa", "Qmusic", "http://qmusic", Now)));
        Assert.False(log.WasHeard(new PlayedTrack("Toto - Africa", "Radio 2", "http://radio2", Now.AddHours(-3))));
        Assert.False(log.WasHeard(new PlayedTrack("Oasis - Wonderwall", "Radio 2", "http://radio2", Now)));
    }

    [Fact]
    public void Store_RoundTrips()
    {
        var path = Path.Combine(Path.GetTempPath(), $"listening-{Guid.NewGuid():N}.json");
        try
        {
            var store = new ListeningLogStore(path);
            var song = new PlayedTrack("Toto - Africa", "Radio 2", "http://radio2", Now);
            var zap = new Zap(ZapKind.Speech, "Radio 2", "http://radio2", "Qmusic", "http://qmusic", Now.AddMinutes(4));

            store.Save([song], [zap]);
            var data = store.Load();

            Assert.Equal([song], data.Songs);
            Assert.Equal([zap], data.Zaps);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Store_LoadsNothingFromAMissingOrBrokenFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"listening-{Guid.NewGuid():N}.json");
        try
        {
            Assert.Empty(new ListeningLogStore(path).Load().Songs);
            File.WriteAllText(path, "{ not json");
            Assert.Empty(new ListeningLogStore(path).Load().Songs);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
