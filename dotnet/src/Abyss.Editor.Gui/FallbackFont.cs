namespace Abyss.Editor.Gui;

/// <summary>
/// A face merged into the text's for characters it has none of: Noto Sans Arabic for Arabic, a
/// system's Japanese face for kanji.
/// </summary>
/// <remarks>
/// <para>
/// <b>Merged, so a line mixes them as it needs.</b> Dear ImGui keeps the first glyph a character is
/// given (Dear ImGui 1.91.6, <c>imgui_draw.cpp:2910</c>), so the text's face keeps its own characters
/// and a fallback fills in only what it lacks; see <see cref="GuiRuntime.Want"/>.
/// </para>
/// <para>
/// <b>As big as the text's letters, not as its line.</b> A size in pixels is a face's ascender to its
/// descender (see <see cref="FontFile.VerticalMetrics"/>), and a face made for Arabic's marks reaches
/// twice as far as Roboto's for letters of the same height: at Roboto's size its letters would be half
/// as tall. Each is put in the atlas at the size that makes its em Roboto's.
/// </para>
/// </remarks>
/// <param name="Path">The font file, a collection (<c>.ttc</c>) or a single face.</param>
/// <param name="Ranges">The characters it is merged for, each run first and last.</param>
/// <param name="OnDemand">
/// Whether only the characters asked for are put in the atlas, as for CJK's tens of thousands; else
/// every one of <paramref name="Ranges"/> the face has, from the start.
/// </param>
/// <param name="Family">The face of a collection to use, by its family name; the first where null.</param>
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
