using FieldKit.Readers;
using Xunit;

public class ClipboardReaderTests
{
    const string Depot = "Deadlands - Abandoned Ward - Storage Depot - Public - X: 0.412 Y: 0.633, 2026-11-30 14:02\nBasic Materials,1200\n";

    [Theory]
    [InlineData("my password is hunter2")]
    [InlineData("https://example.com/private")]
    [InlineData("")]
    [InlineData(null)]
    public void Everything_that_is_not_a_stockpile_is_ignored(string? text)
    {
        var reader = new ClipboardReader();
        Assert.Equal(ClipboardOutcome.Ignored, reader.Read(text, out var s, out var problem));
        Assert.Null(s); Assert.Null(problem);
        Assert.Equal(1, reader.Ignored);
    }

    [Fact]
    public void A_stockpile_copy_is_read_once()
    {
        var reader = new ClipboardReader();
        Assert.Equal(ClipboardOutcome.Stockpile, reader.Read(Depot, out var s, out _));
        Assert.Equal("Abandoned Ward", s!.Town);
        Assert.Equal(ClipboardOutcome.Repeated, reader.Read(Depot, out _, out _));
        Assert.Equal(0, reader.Ignored);
    }

    [Fact]
    public void A_damaged_stockpile_copy_keeps_only_the_reason()
    {
        var reader = new ClipboardReader();
        Assert.Equal(ClipboardOutcome.Unreadable, reader.Read("A - B - Seaport - X: 1.4 Y: 0.5, now\nX,1", out var s, out var problem));
        Assert.Null(s);
        Assert.False(string.IsNullOrEmpty(problem));
        Assert.DoesNotContain("Seaport", problem);
    }
}
