using System.Runtime.InteropServices;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>The faces merged into the text's for the scripts it has no letters of; see <see cref="FallbackFont"/>.</summary>
public sealed unsafe partial class GuiRuntime
{
    /// <summary>The files read, by path and family, each once for the life of the process: CJK's are twenty megabytes.</summary>
    private static readonly Dictionary<(string Path, string? Family), FaceData?> s_faces = [];

    /// <summary>The runtime whose context is current, which <see cref="Want"/> asks of.</summary>
    private static GuiRuntime? s_current;

    /// <summary>The fallbacks, in the order they are tried.</summary>
    private IReadOnlyList<FallbackFont> _fallbacks = [];

    /// <summary>Each fallback in the atlas: the font configuration it was added as, and the characters it was last asked for.</summary>
    private readonly Dictionary<FallbackFont, Slot> _slots = [];

    /// <summary>Characters asked for since the last frame that the atlas has no glyph of.</summary>
    private readonly HashSet<char> _asked = [];

    /// <summary>Characters an on-demand fallback has, to be in the atlas.</summary>
    private readonly SortedSet<char> _wanted = [];

    /// <summary>Characters no fallback has, not looked for again until the fallbacks change.</summary>
    private readonly HashSet<char> _nowhere = [];

    /// <summary>Whether the atlas is to be built again before the next frame.</summary>
    private bool _fallbacksChanged;

    /// <summary>The text face's size in physical pixels, and its units per em over its ascender to descender.</summary>
    private float _textSize;
    private float _textEm;

    /// <summary>The path arrow's room among the atlas's own rectangles.</summary>
    private int _arrow;

    /// <summary>How many times the atlas was given to the engine: once as the interface starts, then once a change.</summary>
    internal int AtlasUploads { get; private set; }

    /// <summary>
    /// Asks for <paramref name="text"/>'s characters to be in the atlas, from a fallback that has them,
    /// before the next frame: kanji in a string table, a name typed in Korean. A panel asks for what it
    /// shows of a project's own words; a character typed is asked for as it is typed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why it is asked rather than found.</b> This build of Dear ImGui puts every glyph in the atlas
    /// before a frame (sizes and glyphs on demand arrived in 1.92), and CJK is tens of thousands of
    /// characters: at the editor's size, the whole of it would be an atlas of eighty megabytes. So a
    /// face marked <see cref="FallbackFont.OnDemand"/> is put in only for what is asked of it, and the
    /// atlas is built again, before the next frame, as something new is.
    /// </para>
    /// <para>
    /// A character the atlas has already, or one no fallback has, costs a lookup.
    /// </para>
    /// </remarks>
    public static void Want(ReadOnlySpan<char> text)
    {
        if (s_current is not { _context: not 0 } current)
        {
            return;
        }

        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];
        foreach (char each in text)
        {
            if (each < 0x0530 || char.IsSurrogate(each) || current._wanted.Contains(each) || current._nowhere.Contains(each))
            {
                continue;
            }

            if (face.FindGlyphNoFallback(each).NativePtr == null)
            {
                current._asked.Add(each);
            }
        }
    }

    /// <summary>
    /// Changes the fallbacks and the order they are tried in, as when a project's languages change
    /// which face a kanji is drawn from; the atlas is built again before the next frame.
    /// </summary>
    public void SetFallbackFonts(IReadOnlyList<FallbackFont> fonts)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        if (fonts.SequenceEqual(_fallbacks))
        {
            return;
        }

        _fallbacks = fonts;
        _asked.UnionWith(_nowhere);
        _nowhere.Clear();
        _fallbacksChanged = true;
    }

    /// <summary>
    /// Adds each fallback that puts all of its characters in, merged into the text's face, as the
    /// atlas is first built; an on-demand one is added when a character is first wanted of it.
    /// </summary>
    private void AddFallbacks(ImGuiIOPtr io, string textPath, float size, IReadOnlyList<FallbackFont> fonts)
    {
        byte[] text = File.ReadAllBytes(textPath);
        (int unitsPerEm, short ascender, short descender) = FontFile.Metrics(text, 0);
        _textSize = size;
        _textEm = unitsPerEm / (float)(ascender - descender);
        _fallbacks = fonts;
        PlaceFallbacks(io);
    }

    /// <summary>
    /// Looks for what was asked since the last frame, and builds the atlas again where a fallback
    /// has any of it or the fallbacks changed. Between frames, where the atlas can change.
    /// </summary>
    private void TakeWanted()
    {
        if (_asked.Count > 0)
        {
            foreach (char each in _asked)
            {
                if (OnDemandFaceOf(each) is not null)
                {
                    _wanted.Add(each);
                    _fallbacksChanged = true;
                }
                else
                {
                    _nowhere.Add(each);
                }
            }

            _asked.Clear();
        }

        if (!_fallbacksChanged)
        {
            return;
        }

        _fallbacksChanged = false;
        ImGuiIOPtr io = ImGui.GetIO();
        PlaceFallbacks(io);
        UploadAtlas(io);
    }

    /// <summary>
    /// Gives each fallback the characters it is to put in the atlas: a whole one its ranges, while it
    /// is among the fallbacks; an on-demand one each wanted character that no fallback before it has.
    /// One no longer among them is given none, as the library has no way to take a face out.
    /// </summary>
    private void PlaceFallbacks(ImGuiIOPtr io)
    {
        var assigned = new Dictionary<FallbackFont, List<char>>();
        foreach (char each in _wanted)
        {
            if (OnDemandFaceOf(each) is { } font)
            {
                (assigned.TryGetValue(font, out List<char>? list) ? list : assigned[font] = []).Add(each);
            }
        }

        foreach (FallbackFont font in _fallbacks.Concat(_slots.Keys).Distinct().ToList())
        {
            bool listed = _fallbacks.Contains(font);
            IntPtr ranges;
            if (!font.OnDemand)
            {
                ranges = listed ? RangesOf(font.Ranges) : RangesOf([]);
            }
            else
            {
                ranges = RangesOf(assigned.TryGetValue(font, out List<char>? chars) ? chars.Select(each => (each, each)) : []);
            }

            if (_slots.TryGetValue(font, out Slot? slot))
            {
                ImFontConfig* config = (ImFontConfig*)io.Fonts.NativePtr->ConfigData.Data + slot.Config;
                config->GlyphRanges = (ushort*)ranges;
                Marshal.FreeHGlobal(slot.Ranges);
                slot.Ranges = ranges;
            }
            else if (listed && (!font.OnDemand || assigned.ContainsKey(font)) && Face(font) is { } face)
            {
                ImFontConfigPtr config = ImGuiNative.ImFontConfig_ImFontConfig();
                config.FontData = face.Data;
                config.FontDataSize = face.Length;
                config.FontDataOwnedByAtlas = false;
                config.FontNo = face.Index;
                config.SizePixels = MathF.Floor(_textSize * _textEm / face.Em);
                config.MergeMode = true;
                config.NativePtr->DstFont = io.Fonts.Fonts[0].NativePtr;
                config.GlyphRanges = ranges;

                // CJK's square glyphs gain little from being rasterized at twice their width, and
                // would take twice the atlas (Dear ImGui 1.91.6, docs/FONTS.md).
                config.OversampleH = font.OnDemand ? 1 : 2;
                io.Fonts.AddFont(config);
                config.Destroy();
                _slots[font] = new Slot(io.Fonts.ConfigData.Size - 1, ranges);
            }
            else
            {
                Marshal.FreeHGlobal(ranges);
            }
        }
    }

    /// <summary>The first on-demand fallback that is for <paramref name="character"/> and has it, its file read the first time it is looked in.</summary>
    private FallbackFont? OnDemandFaceOf(char character)
    {
        foreach (FallbackFont font in _fallbacks)
        {
            if (font.OnDemand && font.Covers(character) && Face(font) is { } face && face.Has[character])
            {
                return font;
            }
        }

        return null;
    }

    /// <summary>
    /// A fallback's file, read once for the life of the process; null where it is not there, has no
    /// such face, or has no outlines the rasterizer reads (<see cref="FontFile.HasOutlines"/>), so the
    /// next fallback is tried in its place.
    /// </summary>
    private static FaceData? Face(FallbackFont font)
    {
        lock (s_faces)
        {
            if (s_faces.TryGetValue((font.Path, font.Family), out FaceData? known))
            {
                return known;
            }

            FaceData? read = null;
            if (File.Exists(font.Path))
            {
                byte[] file = File.ReadAllBytes(font.Path);
                int? index = font.Family is { } family ? FontFile.FaceNamed(file, family) : 0;
                if (index is { } face && FontFile.HasOutlines(file, face))
                {
                    (int unitsPerEm, short ascender, short descender) = FontFile.Metrics(file, face);
                    var has = new bool[0x10000];
                    FontFile.Characters(file, face, has);

                    // The library keeps the pointer for as long as the atlas has the face, and the face
                    // stays for the life of the process, as the atlas has no way to let one go.
                    IntPtr data = Marshal.AllocHGlobal(file.Length);
                    Marshal.Copy(file, 0, data, file.Length);
                    read = new FaceData(data, file.Length, face, unitsPerEm / (float)(ascender - descender), has);
                }
            }

            s_faces[(font.Path, font.Family)] = read;
            return read;
        }
    }

    /// <summary>Character runs as the library takes them: first and last of each, a zero after, in memory it can keep.</summary>
    private static IntPtr RangesOf(IEnumerable<(char First, char Last)> runs)
    {
        var flat = new List<ushort>();
        foreach ((char first, char last) in runs.OrderBy(run => run.First))
        {
            if (flat.Count > 0 && first <= flat[^1] + 1)
            {
                flat[^1] = Math.Max(flat[^1], last);
                continue;
            }

            flat.Add(first);
            flat.Add(last);
        }

        flat.Add(0);
        return Ranges(CollectionsMarshal.AsSpan(flat));
    }

    /// <summary>
    /// Builds the atlas, paints the path arrow into it, and gives it to the engine: as the interface
    /// starts, and again each time a fallback's characters change.
    /// </summary>
    private void UploadAtlas(ImGuiIOPtr io)
    {
        io.Fonts.GetTexDataAsRGBA32(out IntPtr pixels, out int width, out int height, out int perPixel);
        ImFontAtlasCustomRectPtr room = io.Fonts.GetCustomRectByIndex(_arrow);
        PaintPathArrow(new Span<uint>((void*)pixels, width * height), width, room.X, room.Y, room.Width, room.Height);

        _world.SetPaintTexture(
            FontTexture,
            (uint)width,
            (uint)height,
            new ReadOnlySpan<byte>((void*)pixels, width * height * perPixel));

        io.Fonts.SetTexID((IntPtr)FontTexture);
        AtlasUploads++;

        // The pixels are the library's and are only needed until the engine has them. Dropping
        // them here rather than keeping them for the life of the editor is worth a megabyte at a
        // typical atlas size.
        io.Fonts.ClearTexData();
    }

    /// <summary>A fallback's file in memory the library reads, which face of it, its em over its line, and which characters it has.</summary>
    private sealed record FaceData(IntPtr Data, int Length, int Index, float Em, bool[] Has);

    /// <summary>A fallback's configuration among the atlas's, by its index, and the ranges it was last given.</summary>
    private sealed class Slot(int config, IntPtr ranges)
    {
        public int Config { get; } = config;

        public IntPtr Ranges { get; set; } = ranges;
    }
}
