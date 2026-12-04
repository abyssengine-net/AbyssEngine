using System.Runtime.InteropServices;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>The faces merged into the text's for the scripts it has no letters of; see <see cref="FallbackFont"/>.</summary>
public sealed unsafe partial class GuiRuntime
{
    /// <summary>
    /// How many sources the text's face can have: a glyph says which one it came from in four bits
    /// (<c>ImFontGlyph::SourceIdx</c>, imgui.h:3890 at v1.93.1-docking), and the library writes the
    /// number into it unchecked (imgui_draw.cpp:6148).
    /// </summary>
    internal const int MostSources = 16;

    /// <summary>The files read, by path and family, each once for the life of the process: CJK's are twenty megabytes.</summary>
    private static readonly Dictionary<(string Path, string? Family), FaceData?> s_faces = [];

    /// <summary>The fallbacks, in the order they are tried.</summary>
    private IReadOnlyList<FallbackFont> _fallbacks = [];

    /// <summary>
    /// Changes the fallbacks and the order they are tried in, as when a project's languages change
    /// which face a kanji is drawn from; the faces are added again before the next frame.
    /// </summary>
    public void SetFallbackFonts(IReadOnlyList<FallbackFont> fonts)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        if (fonts.SequenceEqual(_fallbacks))
        {
            return;
        }

        _fallbacks = fonts;
        _fontsChanged = true;
    }

    /// <summary>
    /// Merges the fallbacks into the text's face, in the order they are tried, each kept to the
    /// characters it is for.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The library loads a glyph the first time it is drawn, from the first source that has it, so a
    /// fallback costs nothing until a character of its script is shown. A source is kept to its
    /// characters by leaving out everything else (<c>GlyphExcludeRanges</c>), as its ranges are only
    /// read by renderers that cannot make textures (imgui_draw.cpp:4779-4791 at v1.93.1-docking).
    /// </para>
    /// <para>
    /// Fewer than all may fit (<see cref="MostSources"/>): the first face there is of each script goes
    /// in, then the others while there is room, all in the order they are tried. A face whose file is
    /// not there, or that the rasterizer cannot read, is passed over for the next.
    /// </para>
    /// </remarks>
    private void MergeFallbacks(ImFontAtlasPtr atlas)
    {
        List<FallbackFont> present = [.. _fallbacks.Distinct().Where(font => Face(font) is not null)];
        foreach (FallbackFont font in Fitting(present, MostSources - atlas.Fonts[0].Sources.Size))
        {
            FaceData face = Face(font)!;
            IntPtr outside = Ranges(Outside(font.Ranges));
            ImFontConfigPtr config = ImGuiNative.ImFontConfig_ImFontConfig();
            config.NativePtr->FontData = (void*)face.Data;
            config.FontDataSize = face.Length;
            config.FontDataOwnedByAtlas = false;
            config.FontNo = (uint)face.Index;
            config.MergeMode = true;
            config.ExtraSizeScale = _textEm / face.Em;
            config.GlyphExcludeRanges = outside;
            atlas.AddFont(config);
            config.Destroy();

            // The library keeps its own copy of the list (imgui_draw.cpp:4342).
            Marshal.FreeHGlobal(outside);
        }
    }

    /// <summary>
    /// Which of <paramref name="fonts"/> go in where there is <paramref name="room"/> for that many:
    /// the first of each script, then the others while there is room, all in their order.
    /// </summary>
    internal static IReadOnlyList<FallbackFont> Fitting(IReadOnlyList<FallbackFont> fonts, int room)
    {
        var scripts = new HashSet<string>(StringComparer.Ordinal);
        var chosen = new HashSet<FallbackFont>();
        foreach (FallbackFont font in fonts)
        {
            if (chosen.Count < room && scripts.Add(Script(font)))
            {
                chosen.Add(font);
            }
        }

        foreach (FallbackFont font in fonts)
        {
            if (chosen.Count < room)
            {
                chosen.Add(font);
            }
        }

        return [.. fonts.Where(chosen.Contains)];
    }

    /// <summary>Which script a fallback is for, by the characters it is for: faces for the same script have the same.</summary>
    private static string Script(FallbackFont font) => string.Join(',', font.Ranges.Select(run => $"{(int)run.First:X}-{(int)run.Last:X}"));

    /// <summary>Every character but <paramref name="runs"/>, as first and last of each run with a zero after.</summary>
    internal static ushort[] Outside(IEnumerable<(char First, char Last)> runs)
    {
        var flat = new List<ushort>();
        int next = 1;
        foreach ((char first, char last) in runs.OrderBy(run => run.First))
        {
            if (first > next)
            {
                flat.Add((ushort)next);
                flat.Add((ushort)(first - 1));
            }

            next = Math.Max(next, last + 1);
        }

        if (next <= char.MaxValue)
        {
            flat.Add((ushort)next);
            flat.Add(char.MaxValue);
        }

        flat.Add(0);
        return [.. flat];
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

                    // The library reads the file whenever a glyph of it is first drawn, so it stays for
                    // the life of the process, past any atlas that has it.
                    IntPtr data = Marshal.AllocHGlobal(file.Length);
                    Marshal.Copy(file, 0, data, file.Length);
                    read = new FaceData(data, file.Length, face, unitsPerEm / (float)(ascender - descender));
                }
            }

            s_faces[(font.Path, font.Family)] = read;
            return read;
        }
    }

    /// <summary>A fallback's file in memory the library reads, which face of it, and its em over its line.</summary>
    private sealed record FaceData(IntPtr Data, int Length, int Index, float Em);
}
