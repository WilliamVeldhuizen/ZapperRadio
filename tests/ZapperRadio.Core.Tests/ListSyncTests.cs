using ZapperRadio.Core.Playback;

namespace ZapperRadio.Core.Tests;

public class ListSyncTests
{
    private sealed class Row(string key, string text)
    {
        public string Key { get; } = key;

        public string Text { get; set; } = text;
    }

    private static void Sync(List<Row> target, params Row[] source) =>
        ListSync.Sync(target, source, r => r.Key, (old, @new) => old.Text = @new.Text);

    [Fact]
    public void Sync_InsertsNewItemsAtTheTopAndKeepsTheRest()
    {
        var b = new Row("b", "B");
        var target = new List<Row> { b };

        Sync(target, new Row("a", "A"), new Row("b", "B2"));

        Assert.Equal(["a", "b"], target.Select(r => r.Key));
        Assert.Same(b, target[1]);
        Assert.Equal("B2", b.Text);
    }

    [Fact]
    public void Sync_RemovesWhatIsGone()
    {
        var target = new List<Row> { new("a", "A"), new("b", "B"), new("c", "C") };

        Sync(target, new Row("a", "A"), new Row("c", "C"));

        Assert.Equal(["a", "c"], target.Select(r => r.Key));
    }

    [Fact]
    public void Sync_FillsAnEmptyListAndEmptiesAFullOne()
    {
        var target = new List<Row>();
        Sync(target, new Row("a", "A"), new Row("b", "B"));
        Assert.Equal(["a", "b"], target.Select(r => r.Key));

        Sync(target);
        Assert.Empty(target);
    }

    [Fact]
    public void Sync_InsertsInTheMiddle()
    {
        var target = new List<Row> { new("a", "A"), new("c", "C") };

        Sync(target, new Row("a", "A"), new Row("b", "B"), new Row("c", "C"));

        Assert.Equal(["a", "b", "c"], target.Select(r => r.Key));
    }
}
