using System.Numerics;

namespace Abyss.DearImGui.Tests;

/// <summary>The binding with a context of the library's own and its default font, drawing nothing: what it reads of the library, and what it passes it.</summary>
public sealed class ContextTests
{
    /// <summary>
    /// A glyph's bitfields and its box read as the library keeps them: its three bitfields share one
    /// 32-bit field, and taken for three fields they would put its box eight bytes on.
    /// </summary>
    [Fact]
    public void AGlyphReadsAsTheLibraryKeepsIt()
    {
        WithContext(() =>
        {
            ImFontGlyphPtr glyph = ImGui.GetFontBaked().FindGlyphNoFallback('A');

            Assert.Equal('A', (char)glyph.Codepoint);
            Assert.Equal(1u, glyph.Visible);
            Assert.True(glyph.X1 > glyph.X0 && glyph.Y1 > glyph.Y0, $"the box {glyph.X0}, {glyph.Y0} to {glyph.X1}, {glyph.Y1}");
            Assert.True(glyph.U1 > glyph.U0 && glyph.V1 > glyph.V0, $"the atlas' corners {glyph.U0}, {glyph.V0} to {glyph.U1}, {glyph.V1}");
        });
    }

    /// <summary>
    /// A progress bar given no size is as wide as what is left of its window, as C++'s default of
    /// <c>-FLT_MIN</c> asks, the negative float nearest zero, not the negation of C#'s
    /// <c>float.MinValue</c>, 3.4e38, which would make the bar that wide.
    /// </summary>
    [Fact]
    public void AProgressBarOfTheDefaultSizeFillsItsWindow()
    {
        WithContext(() =>
        {
            ImGui.SetNextWindowSize(new Vector2(300, 200));
            ImGui.Begin("Progress");
            float room = ImGui.GetContentRegionAvail().X;
            ImGui.ProgressBar(0.5f);
            Vector2 size = ImGui.GetItemRectSize();
            ImGui.End();

            Assert.InRange(size.X, room - 1f, room + 1f);
        });
    }

    /// <summary>
    /// A call that reads its text as a format prints it as it is: <c>% o</c> is no octal number read from an argument
    /// nobody passed, and <c>%%</c> stays two. The binding passes C no arguments, so its text is written with each %
    /// doubled.
    /// </summary>
    [Fact]
    public unsafe void TextACallReadsAsAFormatIsPrintedAsItIs()
    {
        ImGuiTextBufferPtr buffer = ImGuiNative.ImGuiTextBuffer_ImGuiTextBuffer();
        try
        {
            const string said = "Sale: 50% off, 100%% sure, été 50% de plus";
            buffer.appendf(said);
            buffer.appendf(said.AsSpan());
            Assert.Equal(said + said, buffer.c_str());
        }
        finally
        {
            buffer.Destroy();
        }
    }

    /// <summary>Runs <paramref name="frame"/> in one frame of a new context of the library's, with its default font, whose glyphs are made as they are drawn.</summary>
    private static void WithContext(Action frame)
    {
        nint context = ImGui.CreateContext();
        try
        {
            ImGuiIOPtr io = ImGui.GetIO();
            io.DisplaySize = new Vector2(800, 600);
            io.DeltaTime = 1f / 60f;
            io.Fonts.AddFontDefault();
            io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures;

            ImGui.NewFrame();
            frame();
            ImGui.EndFrame();
        }
        finally
        {
            ImGui.DestroyContext(context);
        }
    }
}
