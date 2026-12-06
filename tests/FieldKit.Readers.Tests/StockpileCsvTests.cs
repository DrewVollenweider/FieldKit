using FieldKit.Readers;
using Xunit;

public class StockpileCsvTests
{
    // Format as read by the Navigator's existing parser (stockpile.mjs). Replace with
    // real copies from the game once available.
    const string Depot = "Deadlands - Abandoned Ward - Storage Depot - Public - X: 0.412 Y: 0.633, 2026-11-30 14:02\n" +
                         "Basic Materials,1200\nRefined Materials (crate),15\n\"Rifle, Long\",40\nShirts (crate),0\n";

    [Fact]
    public void Reads_header_and_items()
    {
        var s = StockpileCsv.Parse(Depot);
        Assert.Equal(("Deadlands", "Abandoned Ward", "Storage Depot", "Public"), (s.Hex, s.Town, s.Type, s.Name));
        Assert.Equal(0.412, s.X, 6); Assert.Equal(0.633, s.Y, 6);
        Assert.Equal(3, s.Items.Count); // zero counts dropped
        Assert.Contains(s.Items, i => i.Item == "Refined Materials" && i.Crated && i.Quantity == 15);
        Assert.Contains(s.Items, i => i.Item == "Rifle, Long" && i.Quantity == 40);
    }

    [Theory]
    [InlineData("hello")]
    [InlineData("my password is hunter2")]
    [InlineData("A - B - X: 0.5 Y: 0.5, now")] // fewer than three fields
    [InlineData("")]
    public void Ignores_text_that_is_not_a_stockpile(string text) => Assert.False(StockpileCsv.LooksLikeStockpile(text));

    [Fact]
    public void Rejects_positions_outside_the_hex() =>
        Assert.False(StockpileCsv.TryParse("A - B - Seaport - X: 1.4 Y: 0.5, now\nX,1", out _, out var e) && e is null);

    [Fact]
    public void Public_and_reserve_at_one_seaport_are_different_stockpiles()
    {
        var a = StockpileCsv.Parse("Hex - Town - Seaport - Public - X: 0.5 Y: 0.5, t\nA,1");
        var b = StockpileCsv.Parse("Hex - Town - Seaport - Reserve Alpha - X: 0.5 Y: 0.5, t\nA,1");
        Assert.NotEqual(a.Key, b.Key);
    }

    [Fact]
    public void Windows_line_endings_and_a_byte_order_mark() =>
        Assert.Equal(2, StockpileCsv.Parse("﻿" + Depot.Replace("\n", "\r\n")).Items.Count - 1);
}
