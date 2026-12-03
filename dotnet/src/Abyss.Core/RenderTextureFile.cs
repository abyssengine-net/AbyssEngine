using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Abyss.Core;

/// <summary>How a render texture is sized.</summary>
public enum RenderTextureSize
{
    /// <summary>So many pixels across and down: <see cref="RenderTextureFile.Width"/> by <see cref="RenderTextureFile.Height"/>.</summary>
    Fixed,

    /// <summary>A share of the screen's size, <see cref="RenderTextureFile.Scale"/>, made again as the screen changes size.</summary>
    Screen,
}

/// <summary>How a render texture is sampled where it is drawn larger or smaller than it is.</summary>
public enum RenderTextureFilter
{
    /// <summary>Its pixels blended.</summary>
    Linear,

    /// <summary>Each pixel as it is, square: pixel art.</summary>
    Nearest,
}

/// <summary>
/// A render texture's file, <c>.rtex</c>: a picture a camera draws into each frame, which a material,
/// a UI image or a sprite shows as any image - a monitor in the level, a minimap, a portrait. The file
/// says only how big the picture is and how it is drawn; its pixels are never kept. A camera's Target
/// Texture names it, and so does a material's texture slot, by the file's identity.
/// </summary>
/// <remarks>
/// A camera draws into its picture while the editor edits as well as while the game plays. One sized
/// by the screen follows the window, or the Game view in the editor. Code makes one with no file by
/// <see cref="World.CreateRenderTexture"/> and points a camera at it by
/// <see cref="WorldCameras.SetTexture"/>. See <c>abyss_core::render_texture</c>.
/// </remarks>
public sealed record RenderTextureFile
{
    /// <summary>The extension a render texture's file has.</summary>
    public const string Extension = ".rtex";

    /// <summary>The format of the file this writes.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The longest side a render texture is made with, in pixels.</summary>
    public const int Largest = Assets.LargestImage;

    /// <summary>How it is sized.</summary>
    public RenderTextureSize Size { get; init; } = RenderTextureSize.Fixed;

    /// <summary>How many pixels across, where it is <see cref="RenderTextureSize.Fixed"/>: 1 to <see cref="Largest"/>.</summary>
    public int Width { get; init; } = 512;

    /// <summary>How many pixels down, where it is <see cref="RenderTextureSize.Fixed"/>: 1 to <see cref="Largest"/>.</summary>
    public int Height { get; init; } = 512;

    /// <summary>What share of the screen's size it is, where it is <see cref="RenderTextureSize.Screen"/>: 1 the whole of it, 0.5 half across and half down.</summary>
    public float Scale { get; init; } = 1f;

    /// <summary>Whether it holds colors brighter than white, 16 bits a channel, for a material that glows by them; 8 bits a channel in sRGB otherwise.</summary>
    public bool Hdr { get; init; }

    /// <summary>Whether it has mipmaps, made again from each picture its cameras draw, so it is smooth rather than grainy where it is shown small or far away; 16 bits a channel then.</summary>
    public bool Mipmaps { get; init; }

    /// <summary>How it is sampled.</summary>
    public RenderTextureFilter Filter { get; init; } = RenderTextureFilter.Linear;

    /// <summary>Whether a path names a render texture's file, by its extension.</summary>
    public static bool Is(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Reads a render texture's file; what it leaves out is as a new one has it.</summary>
    /// <exception cref="FormatException">The text is not a render texture's.</exception>
    public static RenderTextureFile Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            using JsonDocument document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("A render texture's file is a JSON object.");
            }

            var read = new RenderTextureFile();
            return read with
            {
                Size = root.TryGetProperty("size", out JsonElement size) && size.GetString() is { } sized
                    ? sized switch
                    {
                        "fixed" => RenderTextureSize.Fixed,
                        "screen" => RenderTextureSize.Screen,
                        _ => throw new FormatException($"A render texture's size is fixed or screen, not {sized}."),
                    }
                    : read.Size,
                Width = root.TryGetProperty("width", out JsonElement width) ? width.GetInt32() : read.Width,
                Height = root.TryGetProperty("height", out JsonElement height) ? height.GetInt32() : read.Height,
                Scale = root.TryGetProperty("scale", out JsonElement scale) ? scale.GetSingle() : read.Scale,
                Hdr = root.TryGetProperty("hdr", out JsonElement hdr) ? hdr.GetBoolean() : read.Hdr,
                Mipmaps = root.TryGetProperty("mipmaps", out JsonElement mipmaps) ? mipmaps.GetBoolean() : read.Mipmaps,
                Filter = root.TryGetProperty("filter", out JsonElement filter) && filter.GetString() is { } filtered
                    ? filtered switch
                    {
                        "linear" => RenderTextureFilter.Linear,
                        "nearest" => RenderTextureFilter.Nearest,
                        _ => throw new FormatException($"A render texture's filter is linear or nearest, not {filtered}."),
                    }
                    : read.Filter,
            };
        }
        catch (Exception unread) when (unread is JsonException or InvalidOperationException)
        {
            throw new FormatException($"A render texture's file cannot be read: {unread.Message}", unread);
        }
    }

    /// <summary>The file's text: what <see cref="Parse"/> reads back, every field written, lines ending in <c>\n</c>.</summary>
    public string ToJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, IndentSize = 2 }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssRenderTexture", CurrentVersion);
            writer.WriteString("size", Size == RenderTextureSize.Screen ? "screen" : "fixed");
            writer.WriteNumber("width", Width);
            writer.WriteNumber("height", Height);
            writer.WriteNumber("scale", Scale);
            writer.WriteBoolean("hdr", Hdr);
            writer.WriteBoolean("mipmaps", Mipmaps);
            writer.WriteString("filter", Filter == RenderTextureFilter.Nearest ? "nearest" : "linear");
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()).ReplaceLineEndings("\n") + "\n";
    }

    /// <summary>How big its picture is on a screen <paramref name="screenWidth"/> by <paramref name="screenHeight"/> pixels, as the engine makes it: a pixel at least each way, and no more than <see cref="Largest"/>.</summary>
    public (int Width, int Height) SizeOn(int screenWidth, int screenHeight)
    {
        (float across, float down) = Size == RenderTextureSize.Screen
            ? (MathF.Round(screenWidth * Math.Max(0f, float.IsFinite(Scale) ? Scale : 1f)), MathF.Round(screenHeight * Math.Max(0f, float.IsFinite(Scale) ? Scale : 1f)))
            : (Width, Height);
        return ((int)Math.Clamp(across, 1f, Largest), (int)Math.Clamp(down, 1f, Largest));
    }

    /// <summary>How big it is, as the Project panel and the Inspector say it: <c>512 x 512</c>, <c>Screen x 0.5</c>, with HDR after where it is.</summary>
    public string Described() =>
        (Size == RenderTextureSize.Screen
            ? string.Create(CultureInfo.InvariantCulture, $"Screen x {Scale:0.###}")
            : string.Create(CultureInfo.InvariantCulture, $"{Width} x {Height}"))
        + (Hdr ? ", HDR" : string.Empty);
}
