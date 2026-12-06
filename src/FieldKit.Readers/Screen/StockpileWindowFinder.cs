namespace FieldKit.Readers.Screen;

/// <summary>A stockpile window found in a picture of the Foxhole window.</summary>
/// <param name="Bounds">The whole window, title bar included when it was found.</param>
/// <param name="TitleBar">The light grey bar with the stockpile type, if found.</param>
/// <param name="Dividers">The full-width grey lines between item sections, top to bottom.</param>
/// <param name="CountBoxes">The grey boxes holding item counts, top to bottom, left to right.</param>
public sealed record StockpileWindow(PixelRect Bounds, PixelRect? TitleBar, IReadOnlyList<PixelRect> Dividers, IReadOnlyList<PixelRect> CountBoxes);

/// <summary>
/// Finds an open stockpile window by its shape alone: flat grey count boxes of one size in
/// rows on a near-black body, full-width grey divider lines between sections, and a light
/// grey title bar above. It doesn't read item icons or numbers; that comes later, from
/// these boxes. Works at any screen size and interface scale, because it compares the
/// parts with each other rather than with fixed pixel sizes.
/// </summary>
public static class StockpileWindowFinder
{
    /// <summary>The most count boxes looked at, so a strange picture can't take long.</summary>
    private const int MaxParts = 4000;

    public static StockpileWindow? Find(ScreenImage image)
    {
        var (boxes, dividers) = Parts(image);
        StockpileWindow? best = null;
        // Group dividers that share a left edge and width: one window's sections.
        foreach (var group in dividers.GroupBy(d => (Bin(d.Left, d.Width), Bin(d.Width, d.Width))))
        {
            var lines = group.OrderBy(d => d.Top).ToList();
            var left = lines.Min(d => d.Left); var right = lines.Max(d => d.Right);
            var top = lines[0].Top; var bottom = lines[^1].Bottom;

            // Count boxes inside the dividers' width, near the dividers.
            var inside = boxes.Where(b => b.Left >= left && b.Right <= right).ToList();
            if (inside.Count == 0) continue;
            var height = Median(inside.Select(b => b.Height));
            var reach = height * 8;
            inside = inside.Where(b => Math.Abs(b.Height - height) <= Math.Max(2, height / 8)
                                       && b.Top >= top - reach && b.Bottom <= bottom + reach).ToList();
            if (inside.Count < 3) continue;
            if (!OnAGrid(inside)) continue;

            top = Math.Min(top, inside.Min(b => b.Top));
            bottom = Math.Max(bottom, inside.Max(b => b.Bottom));
            var title = TitleBar(image, left, right, top, height);
            var bounds = PixelRect.FromEdges(left, title?.Top ?? top, right, bottom + Math.Max(4, height / 4));
            var window = new StockpileWindow(bounds, title, lines, inside.OrderBy(b => b.Top / Math.Max(1, height / 2)).ThenBy(b => b.Left).ToList());
            if (best is null || window.CountBoxes.Count > best.CountBoxes.Count) best = window;
        }
        return best;
    }

    private static int Bin(int value, int scale) => (int)Math.Round(value / Math.Max(8.0, scale * 0.02));

    private static int Median(IEnumerable<int> values)
    {
        var v = values.OrderBy(x => x).ToList();
        return v[v.Count / 2];
    }

    /// <summary>Count boxes sit in columns: most share their left edge with another box.</summary>
    private static bool OnAGrid(List<PixelRect> boxes)
    {
        var tolerance = Math.Max(2, boxes[0].Height / 10);
        var aligned = boxes.Count(b => boxes.Any(o => o != b && Math.Abs(o.Left - b.Left) <= tolerance && Math.Abs(o.Top - b.Top) > b.Height / 2));
        return aligned >= boxes.Count / 2 || boxes.Count < 6 && boxes.Select(b => b.Top).Distinct().Count() == 1;
    }

    /// <summary>The light grey title bar: the nearest band above the window's top that is light grey across most of its width.</summary>
    private static PixelRect? TitleBar(ScreenImage image, int left, int right, int top, int boxHeight)
    {
        var width = right - left;
        int? bottom = null;
        for (var y = top - 1; y >= Math.Max(0, top - boxHeight * 4); y--)
        {
            var light = 0;
            for (var x = left; x < right; x += 3) if (IsTitleGrey(image[x, y])) light++;
            if (light * 3 >= width * 0.7) { bottom ??= y + 1; }
            else if (bottom is not null) return PixelRect.FromEdges(left, y + 1, right, bottom.Value);
        }
        return bottom is null ? null : PixelRect.FromEdges(left, Math.Max(0, top - boxHeight * 4), right, bottom.Value);
    }

    private static bool Neutral((byte R, byte G, byte B) p, int tolerance) =>
        Math.Max(p.R, Math.Max(p.G, p.B)) - Math.Min(p.R, Math.Min(p.G, p.B)) <= tolerance;

    /// <summary>The flat grey of count boxes and dividers.</summary>
    private static bool IsBoxGrey((byte R, byte G, byte B) p) => p.G >= 82 && p.G <= 116 && Neutral(p, 6);
    private static bool IsTitleGrey((byte R, byte G, byte B) p) => p.G >= 124 && p.G <= 170 && Neutral(p, 10);
    private static bool IsDark((byte R, byte G, byte B) p) => Math.Max(p.R, Math.Max(p.G, p.B)) < 40;

    /// <summary>Every flat grey patch shaped like a count box or a divider line.</summary>
    private static (List<PixelRect> Boxes, List<PixelRect> Dividers) Parts(ScreenImage image)
    {
        int w = image.Width, h = image.Height;
        var seen = new bool[w * h];
        var queue = new int[w * h];
        var boxes = new List<PixelRect>(); var dividers = new List<PixelRect>();
        for (var start = 0; start < seen.Length && boxes.Count < MaxParts; start++)
        {
            if (seen[start] || !IsBoxGrey(image[start % w, start / w])) continue;
            int head = 0, tail = 0, x0 = w, y0 = h, x1 = -1, y1 = -1;
            queue[tail++] = start; seen[start] = true;
            while (head < tail)
            {
                var p = queue[head++]; int x = p % w, y = p / w;
                if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
                if (x > 0) Visit(p - 1); if (x < w - 1) Visit(p + 1);
                if (y > 0) Visit(p - w); if (y < h - 1) Visit(p + w);
            }
            int rw = x1 - x0 + 1, rh = y1 - y0 + 1;
            double fill = tail / (double)(rw * rh), aspect = rw / (double)rh;
            var rect = new PixelRect(x0, y0, rw, rh);
            if (rh >= 10 && aspect >= 1.05 && aspect <= 1.8 && fill >= 0.8 && DarkToTheRight(image, rect)) boxes.Add(rect);
            else if (rw >= 150 && rh <= 8 && rw >= rh * 40 && fill >= 0.9) dividers.Add(rect);

            void Visit(int n)
            {
                if (seen[n] || !IsBoxGrey(image[n % w, n / w])) return;
                seen[n] = true; queue[tail++] = n;
            }
        }
        return (boxes, dividers);
    }

    /// <summary>The window body is near-black, so just right of a count box is dark (or the window's edge).</summary>
    private static bool DarkToTheRight(ScreenImage image, PixelRect box)
    {
        var x = box.Right + Math.Max(2, box.Height / 8);
        if (x >= image.Width) return true;
        var dark = 0;
        for (var y = box.Top + box.Height / 4; y < box.Bottom - box.Height / 4; y++) if (IsDark(image[x, y])) dark++;
        return dark >= box.Height / 3;
    }
}
