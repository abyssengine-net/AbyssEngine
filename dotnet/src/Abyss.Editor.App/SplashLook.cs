using System.Numerics;

namespace Abyss.Editor.App;

/// <summary>One line of the splash's text, where it goes in the window's pixels and how it looks.</summary>
/// <param name="Text">What it says.</param>
/// <param name="Left">Its box's left edge, in pixels from the window's.</param>
/// <param name="Top">Its box's top.</param>
/// <param name="Width">How wide its box is; the text is centered in it, and cut short with an ellipsis where it is wider.</param>
/// <param name="Height">How tall.</param>
/// <param name="Size">How big its letters are, in pixels.</param>
/// <param name="Bold">Whether it is semibold.</param>
/// <param name="Color">Its color, <c>0xRRGGBB</c>.</param>
internal readonly record struct SplashLine(string Text, int Left, int Top, int Width, int Height, int Size, bool Bold, uint Color);

/// <summary>
/// How the editor's splash looks, worked out in pixels at a scale: everything but its text painted
/// into a picture the window shows as it is, and its text's lines placed for the platform to draw.
/// See <see cref="Splash"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>A dark square</b>, 360 by 360 at a scale of one, its corners rounded, a soft shadow round it:
/// the logo at the top on the dark ground as it is drawn, a faint violet ring and glow round it
/// so its black edge does not melt into the ground; the engine's name, the editor's version and the
/// copyright under it; what the editor is doing and the game it is opening at the foot; a bar along
/// the bottom whose light runs across while it works; and a close button in the top right corner.
/// </para>
/// <para>
/// <b>Premultiplied</b>, four bytes a pixel, blue, green, red and alpha, rows from the top: what a
/// window drawn with its own transparency is given on Windows (<c>UpdateLayeredWindow</c>), which is
/// what makes the rounded corners and the shadow smooth. The text is drawn by the platform after,
/// over a part of the square that is opaque, and <see cref="Seal"/> makes it opaque again where
/// the platform's text left its alpha at nought, as GDI does.
/// </para>
/// </remarks>
internal sealed class SplashLook
{
    /// <summary>How wide and tall the square is at a scale of one.</summary>
    public const int Side = 360;

    /// <summary>How much room the shadow has round the square at a scale of one.</summary>
    public const int Margin = 16;

    private const float Radius = 10f;
    private const float LogoSize = 128f;
    private const float LogoTop = 40f;
    private const float RingWidth = 2f;
    private const float GlowReach = 22f;
    private const float BarHeight = 3f;
    private const float CloseSize = 26f;
    private const float CloseInset = 10f;

    /// <summary>How long the bar's light takes to run across, in seconds.</summary>
    public const double BarSeconds = 1.6;

    private static readonly Vector3 Ground = Rgb(0x111318);
    private static readonly Vector3 Edge = Rgb(0x262A33);
    private static readonly Vector3 Violet = Rgb(0x6F6AE6);
    private static readonly Vector3 Track = Rgb(0x1D2028);
    private static readonly Vector3 CloseGround = Rgb(0x2A2E39);
    private static readonly Vector3 CloseMark = Rgb(0x7C8196);
    private static readonly Vector3 CloseMarkLit = Rgb(0xECECF2);

    private readonly PngPicture? _logo;

    /// <summary>The look at <paramref name="scale"/>, the screen's pixels for each of the design's, with <paramref name="logo"/> drawn at the top, or none.</summary>
    public SplashLook(float scale, PngPicture? logo)
    {
        Scale = float.IsFinite(scale) && scale >= 0.5f ? MathF.Min(scale, 4f) : 1f;
        _logo = logo;
        Size = (int)MathF.Round((Side + (2 * Margin)) * Scale);
    }

    /// <summary>The screen's pixels for each of the design's.</summary>
    public float Scale { get; }

    /// <summary>How wide and tall the window is, in pixels, the shadow's room round the square in it.</summary>
    public int Size { get; }

    /// <summary>Where the square's top left corner is in the window, in pixels.</summary>
    private float Corner => Margin * Scale;

    /// <summary>The text: the engine's name, the editor's version, the copyright, what is happening and the game being opened.</summary>
    /// <param name="version">The editor's version, <c>0.1.0</c>.</param>
    /// <param name="status">What the editor is doing.</param>
    /// <param name="game">The game being opened, or null for none.</param>
    public IReadOnlyList<SplashLine> Lines(string version, string status, string? game)
    {
        int left = (int)MathF.Round(Corner + (16f * Scale));
        int width = (int)MathF.Round((Side - 32f) * Scale);
        SplashLine Line(string text, float top, float height, float size, bool bold, uint color) =>
            new(text, left, (int)MathF.Round(Corner + (top * Scale)), width, (int)MathF.Round(height * Scale), (int)MathF.Round(size * Scale), bold, color);

        List<SplashLine> lines =
        [
            Line("AbyssEngine", 190f, 32f, 24f, bold: true, 0xECECF2),
            Line($"Editor {version}", 226f, 16f, 12f, bold: false, 0x858AA0),
            Line("© Null Software LLC, 2026", 245f, 16f, 11f, bold: false, 0x5F6477),
            Line(status, Side - 52f - 16f, 16f, 12f, bold: false, 0xA3A8BB),
        ];

        if (game is { Length: > 0 })
        {
            lines.Add(Line(game, Side - 30f - 16f, 16f, 12f, bold: false, 0x6D7286));
        }

        return lines;
    }

    /// <summary>Whether a point of the window, in pixels, is on the close button.</summary>
    public bool OnClose(float x, float y)
    {
        (Vector2 min, Vector2 max) = CloseBox();
        return x >= min.X && x < max.X && y >= min.Y && y < max.Y;
    }

    /// <summary>
    /// Paints what does not move into <paramref name="pixels"/>, <see cref="Size"/> by
    /// <see cref="Size"/>: the shadow, the square and its edge, and the logo with its ring and glow.
    /// </summary>
    public void PaintStill(Span<uint> pixels)
    {
        if (pixels.Length < Size * Size)
        {
            throw new ArgumentException($"{Size * Size} pixels are needed", nameof(pixels));
        }

        float s = Scale;
        Vector2 middle = new(Corner + (Side * s / 2f), Corner + ((LogoTop + (LogoSize / 2f)) * s));
        float logoRadius = LogoSize * s / 2f;

        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                var at = new Vector2(x + 0.5f, y + 0.5f);
                float inside = Coverage(SquareDistance(at));
                Vector4 color = Vector4.Zero;

                // The shadow, a little below the square, under it.
                float below = SquareDistance(at - new Vector2(0f, 3f * s));
                float shadow = 0.38f * Fade(below, Margin * s);
                color = Over(color, Layer(Vector3.Zero, shadow));

                if (inside > 0f)
                {
                    // The ground, its edge a pixel of the design's in from the rim.
                    float rim = Coverage(SquareDistance(at) + s);
                    Vector3 ground = Vector3.Lerp(Edge, Ground, rim);

                    // The logo's glow and ring, under the logo.
                    float fromMiddle = Vector2.Distance(at, middle);
                    float glow = 0.28f * Fade(fromMiddle - logoRadius - (RingWidth * s), GlowReach * s);
                    ground = Vector3.Lerp(ground, Violet, glow);
                    float ring = Coverage(MathF.Abs(fromMiddle - logoRadius - (RingWidth * s / 2f)) - (RingWidth * s / 2f));
                    ground = Vector3.Lerp(ground, Violet, 0.55f * ring);

                    color = Over(color, Layer(ground, inside));
                    if (Logo(at - (middle - new Vector2(logoRadius))) is { } logo)
                    {
                        color = Over(color, logo * inside);
                    }
                }

                pixels[(y * Size) + x] = Pack(color);
            }
        }
    }

    /// <summary>
    /// Paints what moves over what <see cref="PaintStill"/> painted: the bar along the bottom, its
    /// light where it is <paramref name="seconds"/> after the splash showed, and the close button,
    /// lit under the pointer.
    /// </summary>
    public void PaintMoving(Span<uint> pixels, double seconds, bool closeLit)
    {
        float s = Scale;
        (int top, int bottom) = BarRows();
        (float lightFrom, float lightTo) = Light(seconds);

        for (int y = Math.Max(top, 0); y < Math.Min(bottom, Size); y++)
        {
            for (int x = 0; x < Size; x++)
            {
                var at = new Vector2(x + 0.5f, y + 0.5f);
                float inside = Coverage(SquareDistance(at));
                if (inside <= 0f)
                {
                    continue;
                }

                float across = (at.X - Corner) / (Side * s);
                Vector3 bar = across >= lightFrom && across < lightTo ? Violet : Track;
                pixels[(y * Size) + x] = Pack(Over(Unpack(pixels[(y * Size) + x]), Layer(bar, inside)));
            }
        }

        (Vector2 min, Vector2 max) = CloseBox();
        Vector2 center = (min + max) / 2f;
        float arm = 6f * s;
        float thickness = 1.5f * s;
        for (int y = (int)min.Y; y < (int)MathF.Ceiling(max.Y); y++)
        {
            for (int x = (int)min.X; x < (int)MathF.Ceiling(max.X); x++)
            {
                var at = new Vector2(x + 0.5f, y + 0.5f);
                Vector4 color = Unpack(pixels[(y * Size) + x]);
                if (closeLit)
                {
                    float ground = Coverage(RoundedBoxDistance(at, center, (max - min) / 2f, 5f * s));
                    color = Over(color, Layer(CloseGround, ground));
                }

                Vector2 offset = at - center;
                float mark = MathF.Min(
                    SegmentDistance(offset, new Vector2(-arm), new Vector2(arm)),
                    SegmentDistance(offset, new Vector2(-arm, arm), new Vector2(arm, -arm)));
                color = Over(color, Layer(closeLit ? CloseMarkLit : CloseMark, Coverage(mark - (thickness / 2f))));
                pixels[(y * Size) + x] = Pack(color);
            }
        }
    }

    /// <summary>Makes the square's inside opaque again wherever the platform's text left it otherwise.</summary>
    public void Seal(Span<uint> pixels)
    {
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                if (SquareDistance(new Vector2(x + 0.5f, y + 0.5f)) <= -1.5f * Scale)
                {
                    pixels[(y * Size) + x] |= 0xFF000000;
                }
            }
        }
    }

    /// <summary>
    /// Where the bar's light is, <paramref name="seconds"/> after the splash showed, as shares of the
    /// bar's width from its left: a third of it wide, running in from the left and out at the right
    /// every <see cref="BarSeconds"/>, slow at either end.
    /// </summary>
    public static (float From, float To) Light(double seconds)
    {
        const float Wide = 0.34f;
        double through = seconds / BarSeconds % 1.0;
        float eased = (float)(through < 0.5 ? 2 * through * through : 1 - (Math.Pow((-2 * through) + 2, 2) / 2));
        float from = -Wide + (eased * (1f + Wide));
        return (from, from + Wide);
    }

    /// <summary>The rows of the window's pixels the bar is painted in, the first and the one after the last; nothing else moves in them.</summary>
    public (int Top, int Bottom) BarRows() =>
        ((int)MathF.Floor(Corner + ((Side - BarHeight) * Scale)), Math.Min((int)MathF.Ceiling(Corner + (Side * Scale)), Size));

    /// <summary>The close button's box, in the window's pixels.</summary>
    private (Vector2 Min, Vector2 Max) CloseBox()
    {
        var min = new Vector2(Corner + ((Side - CloseInset - CloseSize) * Scale), Corner + (CloseInset * Scale));
        return (min, min + new Vector2(CloseSize * Scale));
    }

    /// <summary>How far a point is outside the rounded square, in pixels; less than nought inside it.</summary>
    private float SquareDistance(Vector2 at)
    {
        float half = Side * Scale / 2f;
        return RoundedBoxDistance(at, new Vector2(Corner + half), new Vector2(half), Radius * Scale);
    }

    /// <summary>How far a point is outside a box with rounded corners, in pixels; less than nought inside it.</summary>
    private static float RoundedBoxDistance(Vector2 at, Vector2 center, Vector2 half, float radius)
    {
        Vector2 q = Vector2.Abs(at - center) - half + new Vector2(radius);
        return Vector2.Max(q, Vector2.Zero).Length() + MathF.Min(MathF.Max(q.X, q.Y), 0f) - radius;
    }

    /// <summary>How far a point is from a line between two others.</summary>
    private static float SegmentDistance(Vector2 at, Vector2 from, Vector2 to)
    {
        Vector2 along = to - from;
        float t = Math.Clamp(Vector2.Dot(at - from, along) / along.LengthSquared(), 0f, 1f);
        return Vector2.Distance(at, from + (along * t));
    }

    /// <summary>How much of a pixel a shape covers, from how far its middle is outside the shape: all of it a half pixel inside, none a half pixel out.</summary>
    private static float Coverage(float distance) => Math.Clamp(0.5f - distance, 0f, 1f);

    /// <summary>A soft falloff: all of it at the shape's edge and inside, none <paramref name="reach"/> pixels out, easing between.</summary>
    private static float Fade(float distance, float reach)
    {
        float t = Math.Clamp(1f - (distance / reach), 0f, 1f);
        return t * t;
    }

    /// <summary>The logo's color at a point of its box, in pixels, premultiplied; null outside it, or with no logo.</summary>
    private Vector4? Logo(Vector2 at)
    {
        float size = LogoSize * Scale;
        if (_logo is not { } logo || at.X < 0f || at.Y < 0f || at.X >= size || at.Y >= size)
        {
            return null;
        }

        // Each of the window's pixels is the average of the picture's under it: as many samples as
        // the picture has pixels for one of the window's, bilinear between them.
        float step = logo.Width / size;
        int samples = Math.Clamp((int)MathF.Ceiling(step), 1, 4);
        Vector4 sum = Vector4.Zero;
        for (int j = 0; j < samples; j++)
        {
            for (int i = 0; i < samples; i++)
            {
                var sample = new Vector2(
                    (at.X - 0.5f + ((i + 0.5f) / samples)) * step,
                    (at.Y - 0.5f + ((j + 0.5f) / samples)) * step);
                sum += Bilinear(logo, sample - new Vector2(0.5f));
            }
        }

        return sum / (samples * samples);
    }

    /// <summary>A picture's color between its pixels, premultiplied; clamped at its edges.</summary>
    private static Vector4 Bilinear(PngPicture picture, Vector2 at)
    {
        int x0 = (int)MathF.Floor(at.X);
        int y0 = (int)MathF.Floor(at.Y);
        float fx = at.X - x0;
        float fy = at.Y - y0;

        Vector4 Pixel(int x, int y)
        {
            x = Math.Clamp(x, 0, picture.Width - 1);
            y = Math.Clamp(y, 0, picture.Height - 1);
            int i = ((y * picture.Width) + x) * 4;
            float alpha = picture.Rgba[i + 3] / 255f;
            return new Vector4(picture.Rgba[i] / 255f * alpha, picture.Rgba[i + 1] / 255f * alpha, picture.Rgba[i + 2] / 255f * alpha, alpha);
        }

        Vector4 top = Vector4.Lerp(Pixel(x0, y0), Pixel(x0 + 1, y0), fx);
        Vector4 bottom = Vector4.Lerp(Pixel(x0, y0 + 1), Pixel(x0 + 1, y0 + 1), fx);
        return Vector4.Lerp(top, bottom, fy);
    }

    /// <summary>A color, as much of it as <paramref name="alpha"/> says, premultiplied.</summary>
    private static Vector4 Layer(Vector3 color, float alpha) => new(color * alpha, alpha);

    /// <summary><paramref name="top"/> over <paramref name="under"/>, both premultiplied.</summary>
    private static Vector4 Over(Vector4 under, Vector4 top) => top + (under * (1f - top.W));

    private static uint Pack(Vector4 premultiplied)
    {
        Vector4 c = Vector4.Clamp(premultiplied, Vector4.Zero, Vector4.One) * 255f;
        return ((uint)MathF.Round(c.W) << 24) | ((uint)MathF.Round(c.X) << 16) | ((uint)MathF.Round(c.Y) << 8) | (uint)MathF.Round(c.Z);
    }

    private static Vector4 Unpack(uint pixel) =>
        new(((pixel >> 16) & 0xFF) / 255f, ((pixel >> 8) & 0xFF) / 255f, (pixel & 0xFF) / 255f, (pixel >> 24) / 255f);

    private static Vector3 Rgb(uint rgb) => new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);
}
