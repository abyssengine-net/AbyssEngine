using System.Numerics;
using System.Text.RegularExpressions;
using Abyss.Core;
using Abyss.DearImGui;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.Native;

namespace Abyss.Editor.App;

/// <summary>
/// A package's README in the Package Manager, laid out once for the width it is drawn at - and again when that changes,
/// or a picture's size becomes known - and drawn a line at a time where the window shows it; and the pictures of
/// READMEs and store pages, each in a paint texture of its own while it is drawn.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>
    /// The paint textures READMEs' and store pages' pictures are drawn in, <see cref="MediaSlots"/> of them, each given
    /// to the picture drawn least lately when another wants one: after the render texture's.
    /// </summary>
    internal const uint MediaTextures = RenderTextureTexture + 1;

    /// <summary>How many pictures of READMEs and store pages have a paint texture at once.</summary>
    internal const int MediaSlots = 48;

    /// <summary>The paint texture the engine plays a store page's video in, for its gallery's stage; see <see cref="StoreVideo"/>.</summary>
    internal const uint StoreVideoTexture = MediaTextures + MediaSlots;

    /// <summary>The paint texture the engine's Package Manager preview draws a store page's model in; see <see cref="StoreModel"/>.</summary>
    internal const uint StoreModelTexture = StoreVideoTexture + 1;

    /// <summary>The color a README's links are drawn in, as the About window draws its own.</summary>
    private static readonly Vector4 ReadmeLinkColor = new(0.48f, 0.73f, 1f, 1f);

    /// <summary>The pictures with a paint texture, by key: the texture, the reading of the picture in it, and the frame it was drawn last.</summary>
    private readonly Dictionary<string, (uint Texture, int Version, int Drawn)> _mediaTextures = new(StringComparer.Ordinal);

    /// <summary>The README laid out last, for the width it was laid out at; null before one.</summary>
    private ReadmeLayout? _readmeLayout;

    /// <summary>
    /// Draws a picture into a box, giving it a paint texture first where it has none or has an older reading of it:
    /// whether it was drawn. A texture another picture was drawn in this frame is not taken from it.
    /// </summary>
    private bool MediaPicture(string key, ShownPicture picture, Vector2 min, Vector2 max)
    {
        if (picture.Pixels is not { } pixels || UploadTexture is null)
        {
            return false;
        }

        int frame = ImGui.GetFrameCount();
        if (!_mediaTextures.TryGetValue(key, out (uint Texture, int Version, int Drawn) given) || given.Version != picture.Version)
        {
            uint texture = given.Texture;
            if (texture == 0)
            {
                if (_mediaTextures.Count < MediaSlots)
                {
                    texture = MediaTextures + (uint)_mediaTextures.Count;
                }
                else
                {
                    KeyValuePair<string, (uint Texture, int Version, int Drawn)> oldest = _mediaTextures.MinBy(each => each.Value.Drawn);
                    if (oldest.Value.Drawn == frame)
                    {
                        return false;
                    }

                    _mediaTextures.Remove(oldest.Key);
                    texture = oldest.Value.Texture;
                }
            }

            try
            {
                UploadTexture(texture, (uint)picture.Width, (uint)picture.Height, pixels);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, "packages", $"A picture could not be shown: {refused.Message}");
                _mediaTextures.Remove(key);
                return false;
            }

            given = (texture, picture.Version, frame);
        }

        _mediaTextures[key] = given with { Drawn = frame };
        ImGui.GetWindowDrawList().AddImage((IntPtr)given.Texture, min, max, Vector2.Zero, Vector2.One);
        return true;
    }

    /// <summary>
    /// Draws a README across the width left, its links opened in the browser with <paramref name="visit"/>, its
    /// pictures read with <paramref name="pictures"/>.
    /// </summary>
    private void DrawReadme(ShownReadme readme, MediaPictures pictures, Action<Uri> visit)
    {
        float width = MathF.Max(ImGui.GetContentRegionAvail().X, ImGui.GetFontSize() * 8f);
        float em = ImGui.GetFontSize();
        if (_readmeLayout is not { } layout || !ReferenceEquals(layout.Readme, readme) || layout.Width != width || layout.Em != em || layout.Stale)
        {
            Dictionary<string, Vector2> sizes = _readmeLayout is { } was && ReferenceEquals(was.Readme, readme) ? was.Sizes : new(StringComparer.Ordinal);
            layout = new ReadmeLayout(readme, width, em, sizes);
            layout.Lay();
            _readmeLayout = layout;
        }

        Vector2 origin = ImGui.GetCursorScreenPos();
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        Vector2 clipMin = draw.GetClipRectMin();
        Vector2 clipMax = draw.GetClipRectMax();
        Vector2 mouse = ImGui.GetMousePos();
        bool hovering = ImGui.IsWindowHovered();
        Uri? hovered = null;
        if (hovering)
        {
            foreach (ReadmePiece piece in layout.Pieces)
            {
                if (piece.Link is { } link && mouse.X >= origin.X + piece.Min.X && mouse.X < origin.X + piece.Max.X && mouse.Y >= origin.Y + piece.Min.Y && mouse.Y < origin.Y + piece.Max.Y)
                {
                    hovered = link;
                }
            }
        }

        foreach (ReadmePiece piece in layout.Pieces)
        {
            Vector2 min = origin + piece.Min;
            Vector2 max = origin + piece.Max;
            if (max.Y < clipMin.Y || min.Y > clipMax.Y)
            {
                continue;
            }

            switch (piece.Kind)
            {
                case ReadmePieceKind.Text:
                    DrawReadmeText(draw, piece, min, hovered is not null && hovered == piece.Link);
                    break;
                case ReadmePieceKind.Box:
                    draw.AddRectFilled(min, max, ImGui.GetColorU32(piece.Color), piece.Rounding);
                    break;
                case ReadmePieceKind.Frame:
                    draw.AddRect(min, max, ImGui.GetColorU32(piece.Color), piece.Rounding);
                    break;
                case ReadmePieceKind.Picture:
                    if (piece.Picture is { } source && pictures.Of(source) is { } read)
                    {
                        if (read.Pixels is null)
                        {
                            layout.Failed(piece.Path!);
                        }
                        else if (!layout.Knows(piece.Path!, read))
                        {
                            // Laid out again at its own size next frame.
                        }
                        else
                        {
                            MediaPicture(source.Key, read, min, max);
                        }
                    }
                    else
                    {
                        draw.AddRectFilled(min, max, ImGui.GetColorU32(ImGuiCol.FrameBg), em * 0.25f);
                    }

                    break;
            }
        }

        if (hovered is { } address)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                visit(address);
            }
        }

        foreach ((Uri link, Vector2 min, Vector2 max) in layout.Links)
        {
            _packagePlaces.TryAdd("readme-link:" + link.AbsoluteUri, (origin + min, origin + max));
        }

        _packagePlaces["readme"] = (origin, origin + new Vector2(width, layout.Height));
        ImGui.Dummy(new Vector2(width, layout.Height));
    }

    /// <summary>Draws a run of a README's text where it was laid out: bold drawn twice a little apart, italics leaned.</summary>
    private static void DrawReadmeText(ImDrawListPtr draw, ReadmePiece piece, Vector2 at, bool hovered)
    {
        uint color = ImGui.GetColorU32(piece.Link is not null ? ReadmeLinkColor : piece.Color);
        ImFontPtr font = ImGui.GetFont();
        int first = draw.VtxBuffer.Size;
        draw.AddText(font, piece.Size, at, color, piece.Text!);
        if ((piece.Style & ReadmeStyle.Strong) != 0)
        {
            float apart = MathF.Max(piece.Size * 0.05f, 1f / MathF.Max(ImGui.GetIO().DisplayFramebufferScale.X, 1f));
            draw.AddText(font, piece.Size, at + new Vector2(apart, 0f), color, piece.Text!);
        }

        if ((piece.Style & ReadmeStyle.Emphasis) != 0)
        {
            // The text's face has no italic, so its glyphs lean, each as far as it stands above the baseline.
            float baseline = at.Y + (piece.Size * 0.8f);
            ImPtrVector<ImDrawVertPtr> vertices = draw.VtxBuffer;
            for (int index = first; index < vertices.Size; index++)
            {
                ref Vector2 position = ref vertices[index].pos;
                position.X += (baseline - position.Y) * 0.2f;
            }
        }

        float width = piece.Max.X - piece.Min.X;
        if ((piece.Style & ReadmeStyle.Struck) != 0)
        {
            float middle = MathF.Round(at.Y + (piece.Size * 0.55f));
            draw.AddLine(new Vector2(at.X, middle), new Vector2(at.X + width, middle), color, MathF.Max(1f, piece.Size / 16f));
        }

        if (hovered)
        {
            float under = MathF.Round(at.Y + piece.Size);
            draw.AddLine(new Vector2(at.X, under), new Vector2(at.X + width, under), color, MathF.Max(1f, piece.Size / 16f));
        }
    }
}

/// <summary>What a piece of a laid-out README is.</summary>
internal enum ReadmePieceKind
{
    /// <summary>A run of text, on one line.</summary>
    Text,

    /// <summary>A filled box: code's ground, a quote's bar, a rule, a table's heading.</summary>
    Box,

    /// <summary>A box's outline: a table's cell, a task's box.</summary>
    Frame,

    /// <summary>A picture.</summary>
    Picture,
}

/// <summary>A piece of a laid-out README, where it is from the README's top left.</summary>
internal sealed record ReadmePiece(ReadmePieceKind Kind, Vector2 Min, Vector2 Max)
{
    /// <summary>A text's text.</summary>
    public string? Text { get; init; }

    /// <summary>A text's size, in pixels.</summary>
    public float Size { get; init; }

    /// <summary>A text's style.</summary>
    public ReadmeStyle Style { get; init; }

    /// <summary>Where a text or picture links to; null for none.</summary>
    public Uri? Link { get; init; }

    /// <summary>Its color.</summary>
    public Vector4 Color { get; init; }

    /// <summary>A box's corners' roundness.</summary>
    public float Rounding { get; init; }

    /// <summary>A picture's path in the package.</summary>
    public string? Path { get; init; }

    /// <summary>Where a picture is read from.</summary>
    public PictureSource? Picture { get; init; }
}

/// <summary>
/// A README laid out across a width: its pieces, each where it is drawn from the README's top left, and how tall it
/// is. Pictures whose size is not known yet keep a box of their own until it is, and are laid out again then.
/// </summary>
internal sealed partial class ReadmeLayout
{
    private readonly List<ReadmePiece> _pieces = [];
    private readonly List<(Uri Link, Vector2 Min, Vector2 Max)> _links = [];
    private readonly HashSet<string> _failed = new(StringComparer.Ordinal);
    private ImFontPtr _font;
    private float _y;

    public ReadmeLayout(ShownReadme readme, float width, float em, Dictionary<string, Vector2> sizes)
    {
        Readme = readme;
        Width = width;
        Em = em;
        Sizes = sizes;
    }

    public ShownReadme Readme { get; }

    public float Width { get; }

    public float Em { get; }

    /// <summary>The pictures' sizes in pixels, as read so far, by path.</summary>
    public Dictionary<string, Vector2> Sizes { get; }

    /// <summary>Whether a picture's size became known, or one could not be read, since it was laid out.</summary>
    public bool Stale { get; private set; }

    public IReadOnlyList<ReadmePiece> Pieces => _pieces;

    /// <summary>Each link's first piece, where it is.</summary>
    public IReadOnlyList<(Uri Link, Vector2 Min, Vector2 Max)> Links => _links;

    public float Height => _y;

    private Vector4 TextColor => ImGui.GetStyle().Colors[(int)ImGuiCol.Text];

    private Vector4 DimColor => ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled];

    private Vector4 LineColor => ImGui.GetStyle().Colors[(int)ImGuiCol.Separator];

    private Vector4 GroundColor => ImGui.GetStyle().Colors[(int)ImGuiCol.FrameBg];

    /// <summary>Whether <paramref name="read"/> is the size the picture at <paramref name="path"/> was laid out at; else it is laid out again.</summary>
    public bool Knows(string path, ShownPicture read)
    {
        var size = new Vector2(read.Width, read.Height);
        if (Sizes.TryGetValue(path, out Vector2 known) && known == size)
        {
            return true;
        }

        Sizes[path] = size;
        Stale = true;
        return false;
    }

    /// <summary>Says a picture could not be read: it is said in words, laid out again.</summary>
    public void Failed(string path)
    {
        if (_failed.Add(path))
        {
            Sizes[path] = Vector2.Zero;
            Stale = true;
        }
    }

    public void Lay()
    {
        _font = ImGui.GetFont();
        foreach ((string path, Vector2 size) in Sizes)
        {
            if (size == Vector2.Zero)
            {
                _failed.Add(path);
            }
        }

        _y = 0f;
        Blocks(Readme.Document.Blocks, 0f, Width, TextColor, tight: false);
        _y = MathF.Max(_y - Gap(tight: false), 0f);
    }

    /// <summary>The room under a block: less in a list's items, which sit close.</summary>
    private float Gap(bool tight) => Em * (tight ? 0.25f : 0.75f);

    private float LineHeight(float size) => MathF.Round(size * 1.4f);

    private void Blocks(IReadOnlyList<ReadmeBlock> blocks, float left, float width, Vector4 color, bool tight)
    {
        foreach (ReadmeBlock block in blocks)
        {
            switch (block)
            {
                case ReadmeText { Heading: > 0 } heading:
                    Heading(heading, left, width);
                    break;
                case ReadmeText text:
                    Runs(text.Runs, left, width, Em, ReadmeStyle.None, color);
                    _y += Gap(tight);
                    break;
                case ReadmeCode code:
                    Code(code, left, width);
                    _y += Gap(tight);
                    break;
                case ReadmeRule:
                    _y += Em * 0.5f;
                    Box(left, _y, left + width, _y + MathF.Max(1f, Em / 8f), LineColor);
                    _y += Em * 0.5f + Gap(tight);
                    break;
                case ReadmePicture picture:
                    Picture(picture, left, width);
                    _y += Gap(tight);
                    break;
                case ReadmeList list:
                    List(list, left, width, color);
                    _y += tight ? 0f : Gap(tight);
                    break;
                case ReadmeQuote quote:
                    Quote(quote, left, width);
                    break;
                case ReadmeTable table:
                    Table(table, left, width);
                    _y += Gap(tight);
                    break;
            }
        }
    }

    // A level's size, as large as the store's page draws its own beside its text; the first two underlined.
    private void Heading(ReadmeText heading, float left, float width)
    {
        float size = Em * heading.Heading switch { 1 => 1.5f, 2 => 1.3f, 3 => 1.15f, _ => 1f };
        if (_y > 0f)
        {
            _y += Em * 0.5f;
        }

        Runs(heading.Runs, left, width, size, ReadmeStyle.Strong, TextColor);
        if (heading.Heading <= 2)
        {
            _y += Em * 0.2f;
            Box(left, _y, left + width, _y + 1f, LineColor);
            _y += 1f;
        }

        _y += Gap(tight: false);
    }

    private void Code(ReadmeCode code, float left, float width)
    {
        float pad = Em * 0.6f;
        float top = _y;
        int ground = _pieces.Count;
        _y += pad;
        foreach (string line in code.Text.Split('\n'))
        {
            Runs([new ReadmeRun(line.TrimEnd('\r').Length == 0 ? " " : line.TrimEnd('\r'), ReadmeStyle.None, null)], left + pad, width - (pad * 2f), Em * 0.95f, ReadmeStyle.None, TextColor, keepSpaces: true);
        }

        _y += pad;
        _pieces.Insert(ground, new ReadmePiece(ReadmePieceKind.Box, new Vector2(left, top), new Vector2(left + width, _y)) { Color = GroundColor, Rounding = Em * 0.3f });
    }

    private void Picture(ReadmePicture picture, float left, float width)
    {
        if (!Readme.Pictures.TryGetValue(picture.Path, out PictureSource? source) || _failed.Contains(picture.Path))
        {
            // Not the package's own, or not to be read: what it shows, in words, as the store's page says it.
            if (picture.Alt.Length > 0)
            {
                Runs([new ReadmeRun($"[{picture.Alt}]", ReadmeStyle.None, picture.Link)], left, width, Em, ReadmeStyle.None, DimColor);
            }

            return;
        }

        // Drawn as large as it is read, a pixel a pixel, and no wider than the README; until its size is known, a box
        // as wide as a picture is likely to be.
        Vector2 size = Sizes.TryGetValue(picture.Path, out Vector2 known) && known.X > 0f ? known : new Vector2(width, width * 9f / 16f);
        float scale = MathF.Min(1f, width / size.X);
        var shown = new Vector2(MathF.Round(size.X * scale), MathF.Round(size.Y * scale));
        var min = new Vector2(left, _y);
        _pieces.Add(new ReadmePiece(ReadmePieceKind.Picture, min, min + shown) { Path = picture.Path, Picture = source, Link = picture.Link });
        if (picture.Link is { } link)
        {
            _links.Add((link, min, min + shown));
        }

        _y += shown.Y;
    }

    private void List(ReadmeList list, float left, float width, Vector4 color)
    {
        float indent = Em * 1.6f;
        int number = list.Start ?? 1;
        foreach (ReadmeItem item in list.Items)
        {
            float top = _y;
            float line = LineHeight(Em);
            if (item.Checked is { } ticked)
            {
                float side = MathF.Round(Em * 0.8f);
                var min = new Vector2(left + ((indent - side) / 2f), top + ((line - side) / 2f));
                _pieces.Add(new ReadmePiece(ReadmePieceKind.Frame, min, min + new Vector2(side)) { Color = DimColor, Rounding = Em * 0.15f });
                if (ticked)
                {
                    Vector2 glyph = _font.CalcTextSizeA(Em * 0.8f, float.MaxValue, 0f, Icons.Check);
                    _pieces.Add(Text(Icons.Check, min + ((new Vector2(side) - glyph) / 2f), glyph, Em * 0.8f, ReadmeStyle.None, null, color));
                }
            }
            else
            {
                string marker = list.Start is null ? "•" : $"{number++}.";
                Vector2 measured = _font.CalcTextSizeA(Em, float.MaxValue, 0f, marker);
                var at = new Vector2(left + indent - measured.X - (Em * 0.4f), top + ((line - Em) / 2f));
                _pieces.Add(Text(marker, at, measured, Em, ReadmeStyle.None, null, list.Start is null ? DimColor : color));
            }

            Blocks(item.Blocks, left + indent, width - indent, color, tight: true);
            _y = MathF.Max(_y, top + line);
        }
    }

    private void Quote(ReadmeQuote quote, float left, float width)
    {
        float top = _y;
        float bar = MathF.Max(2f, Em * 0.2f);
        Blocks(quote.Blocks, left + (Em * 1f), width - Em, DimColor, tight: false);
        _pieces.Add(new ReadmePiece(ReadmePieceKind.Box, new Vector2(left, top), new Vector2(left + bar, _y - Gap(tight: false))) { Color = LineColor });
    }

    private void Table(ReadmeTable table, float left, float width)
    {
        int columns = table.Columns.Count;
        if (columns == 0)
        {
            return;
        }

        float pad = Em * 0.5f;
        float[] natural = new float[columns];
        foreach (IReadOnlyList<IReadOnlyList<ReadmeRun>> row in table.Rows)
        {
            for (int column = 0; column < columns; column++)
            {
                float one = row[column].Sum(run => _font.CalcTextSizeA(Em, float.MaxValue, 0f, run.Text).X);
                natural[column] = MathF.Max(natural[column], one + (pad * 2f) + (Em * 0.1f));
            }
        }

        // As wide as its cells' text where that fits; else each column a share as large as its text, none narrower
        // than a few letters, the text wrapped in it.
        float total = natural.Sum();
        float[] widths = total <= width
            ? natural
            : [.. natural.Select(each => MathF.Max(Em * 3f, MathF.Floor(each * width / total)))];
        float shown = MathF.Min(widths.Sum(), width);
        float top = _y;
        for (int row = 0; row < table.Rows.Count; row++)
        {
            bool heading = table.Headed && row == 0;
            float rowTop = _y;
            float bottom = rowTop;
            float x = left;
            int ground = _pieces.Count;
            for (int column = 0; column < columns; column++)
            {
                _y = rowTop + pad;
                Runs(table.Rows[row][column], x + pad, widths[column] - (pad * 2f), Em, heading ? ReadmeStyle.Strong : ReadmeStyle.None, TextColor, align: table.Columns[column]);
                bottom = MathF.Max(bottom, _y + pad);
                x += widths[column];
            }

            if (heading)
            {
                _pieces.Insert(ground, new ReadmePiece(ReadmePieceKind.Box, new Vector2(left, rowTop), new Vector2(left + shown, bottom)) { Color = GroundColor });
            }

            _y = bottom;
            _pieces.Add(new ReadmePiece(ReadmePieceKind.Box, new Vector2(left, bottom - 1f), new Vector2(left + shown, bottom)) { Color = LineColor });
        }

        _pieces.Add(new ReadmePiece(ReadmePieceKind.Frame, new Vector2(left, top), new Vector2(left + shown, _y)) { Color = LineColor });
    }

    /// <summary>
    /// Lays runs of text out in lines across <paramref name="width"/>, from <paramref name="left"/>, each line under
    /// the last: a line broken between words, and a word longer than a line broken between its letters.
    /// </summary>
    private void Runs(IReadOnlyList<ReadmeRun> runs, float left, float width, float size, ReadmeStyle add, Vector4 color, ReadmeAlign align = ReadmeAlign.Left, bool keepSpaces = false)
    {
        float line = LineHeight(size);
        float lift = (line - size) / 2f;
        width = MathF.Max(width, size);
        List<ReadmePiece> onLine = [];
        float x = 0f;

        void Break()
        {
            float used = onLine.Count == 0 ? 0f : onLine[^1].Max.X - left;
            float shift = align switch { ReadmeAlign.Center => MathF.Floor((width - used) / 2f), ReadmeAlign.Right => width - used, _ => 0f };
            foreach (ReadmePiece piece in onLine)
            {
                ReadmePiece moved = shift == 0f ? piece : piece with { Min = piece.Min + new Vector2(shift, 0f), Max = piece.Max + new Vector2(shift, 0f) };
                if (moved.Style.HasFlag(ReadmeStyle.Code))
                {
                    _pieces.Add(new ReadmePiece(ReadmePieceKind.Box, moved.Min - new Vector2(size * 0.2f, 0f), moved.Max + new Vector2(size * 0.2f, 0f)) { Color = GroundColor, Rounding = size * 0.2f });
                }

                _pieces.Add(moved);
                if (moved.Link is { } link && !_links.Any(each => each.Link == link))
                {
                    _links.Add((link, moved.Min, moved.Max));
                }
            }

            onLine.Clear();
            x = 0f;
            _y += line;
        }

        void Place(string text, ReadmeStyle style, Uri? link)
        {
            float bold = style.HasFlag(ReadmeStyle.Strong) ? MathF.Max(size * 0.05f, 1f) : 0f;
            float code = style.HasFlag(ReadmeStyle.Code) ? size * 0.4f : 0f;
            float Measured(string part) => _font.CalcTextSizeA(size, float.MaxValue, 0f, part).X + bold;
            float Inked(string part) => Measured(keepSpaces ? part : part.TrimEnd()) + code;

            if (x > 0f && x + Inked(text) > width)
            {
                Break();
                if (!keepSpaces && (text = text.TrimStart()).Length == 0)
                {
                    return;
                }
            }

            // Longer than a whole line: as many of its letters as fit, the rest on the lines under it.
            while (x + Inked(text) > width && text.Length > 1)
            {
                int fits = Fitting(text, width - x - code, size, bold);
                if (fits == 0)
                {
                    if (x > 0f)
                    {
                        Break();
                        continue;
                    }

                    fits = char.IsHighSurrogate(text[0]) ? 2 : 1;
                }

                string part = text[..fits];
                Join(part, Measured(part), style, link);
                Break();
                text = text[fits..];
                if (!keepSpaces && (text = text.TrimStart()).Length == 0)
                {
                    return;
                }
            }

            Join(text, Measured(text), style, link);
        }

        // Joined to the line's last piece where it is of the same style and link, so a line is a few pieces.
        void Join(string text, float measured, ReadmeStyle style, Uri? link)
        {
            float code = style.HasFlag(ReadmeStyle.Code) ? size * 0.2f : 0f;
            if (onLine.Count > 0 && onLine[^1] is { } last && last.Style == style && last.Link == link)
            {
                onLine[^1] = last with { Text = last.Text + text, Max = last.Max + new Vector2(measured, 0f) };
                x += measured;
                return;
            }

            var min = new Vector2(left + x + code, _y + lift);
            onLine.Add(Text(text, min, new Vector2(measured, size), size, style, link, color));
            x += measured + (code * 2f);
        }

        foreach (ReadmeRun run in runs)
        {
            ReadmeStyle style = run.Style | add;
            if (run.Text == "\n")
            {
                Break();
                continue;
            }

            foreach (Match word in Words().Matches(run.Text))
            {
                Place(word.Value, style, run.Link);
            }
        }

        if (onLine.Count > 0 || x == 0f)
        {
            Break();
        }
    }

    /// <summary>How many of a text's first characters fit across <paramref name="room"/>, a pair of surrogates never parted.</summary>
    private int Fitting(string text, float room, float size, float bold)
    {
        int fits = 0;
        for (int end = 1; end <= text.Length; end++)
        {
            if (end < text.Length && char.IsHighSurrogate(text[end - 1]))
            {
                continue;
            }

            if (_font.CalcTextSizeA(size, float.MaxValue, 0f, text.AsSpan(0, end)).X + bold > room)
            {
                break;
            }

            fits = end;
        }

        return fits;
    }

    private static ReadmePiece Text(string text, Vector2 min, Vector2 size, float fontSize, ReadmeStyle style, Uri? link, Vector4 color) =>
        new(ReadmePieceKind.Text, min, min + size) { Text = text, Size = fontSize, Style = style, Link = link, Color = color };

    private void Box(float left, float top, float right, float bottom, Vector4 color) =>
        _pieces.Add(new ReadmePiece(ReadmePieceKind.Box, new Vector2(left, top), new Vector2(right, bottom)) { Color = color });

    /// <summary>A word and the spaces after it, or spaces alone: where a line may break.</summary>
    [GeneratedRegex(@"\S+\s*|\s+")]
    private static partial Regex Words();
}
