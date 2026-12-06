using FieldKit.Readers.Screen;
using Xunit;

public class StockpileWindowFinderTests
{
    /// <summary>A drawn stockpile window like Foxhole's, at a given interface scale.</summary>
    static ScreenImage Window(double scale, int rows = 3, int columns = 6, bool titleBar = true, int screenW = 1600, int screenH = 1000)
    {
        int S(double v) => (int)Math.Round(v * scale);
        var image = ScreenImage.Blank(screenW, screenH, 119, 114, 101);        // map-coloured background
        int left = S(200), top = S(120), width = S(751);
        if (titleBar) image.Fill(new PixelRect(left, top, width, S(38)), 142, 143, 142);
        var body = top + S(40);
        image.Fill(new PixelRect(left, body, width, S(90) + rows * S(61) + S(60)), 1, 1, 1);
        image.Fill(new PixelRect(left, body + S(60), width, Math.Max(2, S(3))), 98, 98, 98);          // divider
        for (var r = 0; r < rows; r++)
            for (var c = 0; c < columns; c++)
            {
                int x = left + S(70) + c * S(123), y = body + S(72) + r * S(61);
                image.Fill(new PixelRect(x - S(52), y + S(4), S(40), S(32)), 230, 230, 230);           // item icon
                image.Fill(new PixelRect(x, y, S(53), S(40)), 98, 98, 98);                              // count box
            }
        image.Fill(new PixelRect(left, body + S(80) + rows * S(61), width, Math.Max(2, S(3))), 98, 98, 98); // divider
        return image;
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(0.6)]
    [InlineData(1.8)]
    public void Finds_a_stockpile_window_at_any_interface_scale(double scale)
    {
        var image = Window(scale, screenW: (int)(1100 * scale), screenH: (int)(700 * scale));
        var found = StockpileWindowFinder.Find(image);
        Assert.NotNull(found);
        Assert.Equal(18, found!.CountBoxes.Count);
        Assert.Equal(2, found.Dividers.Count);
        Assert.NotNull(found.TitleBar);
        Assert.InRange(found.Bounds.Left, (int)(200 * scale) - 2, (int)(200 * scale) + 2);
        Assert.InRange(found.Bounds.Top, (int)(120 * scale) - 2, (int)(120 * scale) + 2);
    }

    [Fact]
    public void Finds_it_without_the_title_bar_in_view() => Assert.NotNull(StockpileWindowFinder.Find(Window(1.0, titleBar: false)));

    [Fact]
    public void Ignores_a_screen_with_no_stockpile_window()
    {
        var image = ScreenImage.Blank(1200, 800, 119, 114, 101);
        image.Fill(new PixelRect(100, 100, 300, 200), 98, 98, 98);   // one big grey panel
        image.Fill(new PixelRect(500, 500, 53, 40), 98, 98, 98);     // a lone grey box
        image.Fill(new PixelRect(100, 400, 900, 3), 98, 98, 98);     // a lone grey line
        Assert.Null(StockpileWindowFinder.Find(image));
    }

    [Fact]
    public void Ignores_grey_boxes_that_are_not_in_a_dark_window()
    {
        var image = ScreenImage.Blank(1200, 800, 200, 200, 200);     // light background
        image.Fill(new PixelRect(50, 50, 900, 3), 98, 98, 98);
        for (var c = 0; c < 6; c++) image.Fill(new PixelRect(80 + c * 120, 80, 53, 40), 98, 98, 98);
        Assert.Null(StockpileWindowFinder.Find(image));
    }
}
