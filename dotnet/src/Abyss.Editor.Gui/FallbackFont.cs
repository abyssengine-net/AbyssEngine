namespace Abyss.Editor.Gui;

/// <summary>
/// A face merged into the text's for characters it lacks: Noto Sans Arabic for Arabic, a system
/// Japanese face for kanji.
/// </summary>
/// <remarks>
/// Merged, so a line mixes faces as needed: Dear ImGui keeps the first glyph a character gets (Dear
/// ImGui 1.91.6, <c>imgui_draw.cpp:2910</c>), so the text face keeps its characters and a fallback only
/// fills gaps (<see cref="GuiRuntime.Want"/>). Each is sized by its letters, not its line: a pixel
/// size is a face's ascender to descender (<see cref="FontFile.VerticalMetrics"/>), and a face made for
/// Arabic's marks spans twice Roboto's for letters of the same height, so at Roboto's size its letters
/// would be half as tall. Each goes in the atlas at the size that makes its em match Roboto's.
/// </remarks>
/// <param name="Path">The font file, a collection (<c>.ttc</c>) or a single face.</param>
/// <param name="Ranges">The characters it is merged for, as first and last of each run.</param>
/// <param name="OnDemand">
/// Whether only requested characters go in the atlas, as for CJK's tens of thousands; otherwise every
/// character of <paramref name="Ranges"/> the face has, from the start.
/// </param>
/// <param name="Family">The face of a collection to use, by family name; the first when null.</param>
public sealed record FallbackFont(string Path, IReadOnlyList<(char First, char Last)> Ranges, bool OnDemand = false, string? Family = null)
{
    /// <summary>Whether <paramref name="character"/> is among the characters it is merged for.</summary>
    public bool Covers(char character)
    {
        foreach ((char first, char last) in Ranges)
        {
            if (character >= first && character <= last)
            {
                return true;
            }
        }

        return false;
    }
}
