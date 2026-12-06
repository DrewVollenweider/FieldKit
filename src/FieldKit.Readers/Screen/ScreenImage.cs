namespace FieldKit.Readers.Screen;

/// <summary>
/// A picture of the Foxhole window, held in memory only: 4 bytes a pixel in blue, green, red,
/// alpha order (what Windows screen capture produces), rows <see cref="Stride"/> bytes apart.
/// FieldKit never writes these to disk, except in a testing build when its tester asks for
/// samples.
/// </summary>
public sealed class ScreenImage(int width, int height, byte[] pixels, int stride)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public int Stride { get; } = stride;
    public byte[] Pixels { get; } = pixels;

    public static ScreenImage Blank(int width, int height, byte r = 0, byte g = 0, byte b = 0)
    {
        var image = new ScreenImage(width, height, new byte[width * height * 4], width * 4);
        image.Fill(new PixelRect(0, 0, width, height), r, g, b);
        return image;
    }

    public (byte R, byte G, byte B) this[int x, int y]
    {
        get { var i = y * Stride + x * 4; return (Pixels[i + 2], Pixels[i + 1], Pixels[i]); }
    }

    /// <summary>Paints a rectangle; used to build test pictures.</summary>
    public void Fill(PixelRect r, byte red, byte green, byte blue)
    {
        for (var y = Math.Max(0, r.Top); y < Math.Min(Height, r.Bottom); y++)
            for (var x = Math.Max(0, r.Left); x < Math.Min(Width, r.Right); x++)
            {
                var i = y * Stride + x * 4;
                Pixels[i] = blue; Pixels[i + 1] = green; Pixels[i + 2] = red; Pixels[i + 3] = 255;
            }
    }
}

/// <summary>A rectangle in pixels: Left and Top inclusive, Right and Bottom exclusive.</summary>
public readonly record struct PixelRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;
    public int Bottom => Top + Height;
    public static PixelRect FromEdges(int left, int top, int right, int bottom) => new(left, top, right - left, bottom - top);
}
