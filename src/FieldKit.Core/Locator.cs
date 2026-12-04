namespace FieldKit.Core;

/// <summary>How much to trust a stockpile copy, by its age.</summary>
public enum Freshness { Fresh, Aging, Stale }

public static class Age
{
    /// <summary>Under an hour: fresh. Under six hours: aging. Older: stale.</summary>
    public static Freshness Of(TimeSpan age) =>
        age < TimeSpan.FromHours(1) ? Freshness.Fresh : age < TimeSpan.FromHours(6) ? Freshness.Aging : Freshness.Stale;

    /// <summary>"just now", "47m ago", "3h 10m ago", "2d ago".</summary>
    public static string Ago(TimeSpan age)
    {
        var minutes = (long)Math.Max(0, age.TotalMinutes);
        if (minutes < 1) return "just now";
        if (minutes < 60) return $"{minutes}m ago";
        var hours = minutes / 60;
        if (hours < 48) return $"{hours}h {minutes % 60}m ago";
        return $"{hours / 24}d ago";
    }
}

/// <summary>One item in one captured stockpile.</summary>
public sealed record ItemLocation(StockpileItem Item, StockpileEntry Entry);

/// <summary>Finds which captured stockpiles hold an item.</summary>
public static class Locator
{
    /// <summary>
    /// Every item whose name contains <paramref name="query"/> (any case; empty matches all),
    /// optionally only in the stockpile with key <paramref name="stockpileKey"/>.
    /// Freshest copy first, then the larger quantity.
    /// </summary>
    public static IReadOnlyList<ItemLocation> Find(IEnumerable<StockpileEntry> entries, string? query, string? stockpileKey = null)
    {
        var q = query?.Trim() ?? "";
        return entries
            .Where(e => stockpileKey is null || e.Key == stockpileKey)
            .SelectMany(e => e.Stockpile.Items.Select(i => new ItemLocation(i, e)))
            .Where(l => q.Length == 0 || l.Item.Item.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(l => l.Entry.CapturedAt)
            .ThenByDescending(l => l.Item.Quantity)
            .ThenBy(l => l.Item.Item, StringComparer.Ordinal)
            .ToList();
    }
}
