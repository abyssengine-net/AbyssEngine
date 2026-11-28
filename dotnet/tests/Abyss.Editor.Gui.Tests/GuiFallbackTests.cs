using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// The scripts Roboto has no letters of, from faces merged into its own: Noto Sans's, all of them from
/// the start, and an on-demand face's, a character at a time as it is asked for.
/// </summary>
[Collection(GuiCollection.Name)]
public sealed class GuiFallbackTests
{
    private static string Fonts => Path.Combine(AppContext.BaseDirectory, "assets", "fonts");

    private static string FontPath => Path.Combine(Fonts, "Roboto", "Roboto-VariableFont_wdth,wght.ttf");

    private static string Noto(string family) => Path.Combine(Fonts, "Noto", family, $"{family}-Regular.ttf");

    /// <summary>Arabic with the joined forms, and Hebrew, whole; Thai on demand, standing in for a system's CJK face.</summary>
    private static readonly FallbackFont Arabic = new(Noto("NotoSansArabic"), [((char)0x0600, (char)0x06FF), ((char)0xFB50, (char)0xFBFF), ((char)0xFE70, (char)0xFEFF)]);
    private static readonly FallbackFont Hebrew = new(Noto("NotoSansHebrew"), [((char)0x0590, (char)0x05FF)]);
    private static readonly FallbackFont Thai = new(Noto("NotoSansThai"), [((char)0x0E00, (char)0x0E7F)], OnDemand: true);

    private static World Painting()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        world.EnablePainting();
        return world;
    }

    private static GuiRuntime Start(World world, params FallbackFont[] fallbacks) =>
        GuiRuntime.Create(world, new GuiOptions { FontPath = FontPath, FontSize = 15f, FallbackFonts = fallbacks });

    private static void Frame(GuiRuntime gui, ReadOnlySpan<uint> typed = default)
    {
        gui.BeginFrame(1f / 60f, 1280f, 720f, default, typed);
        gui.EndFrame();
    }

    private static unsafe bool Has(char character) => ImGui.GetIO().Fonts.Fonts[0].FindGlyphNoFallback(character).NativePtr != null;

    /// <summary>
    /// A whole fallback's script is in the atlas from the start, the joined forms Arabic is drawn in
    /// included, and a letter of it is about as tall as Roboto's: at the text's size in pixels Noto
    /// Sans Arabic's taller line made its letters half as tall.
    /// </summary>
    [Fact]
    public void AWholeFallbacksScriptIsThereFromTheStart()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, Arabic, Hebrew);

        Assert.True(GuiRuntime.Draws("مرحبا بالعالم"));
        Assert.True(GuiRuntime.Draws(TextOrder.Visual("مرحبا بالعالم")));
        Assert.True(GuiRuntime.Draws("שלום עולם"));
        Assert.False(GuiRuntime.Draws("ไทย"));

        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];
        AtlasGlyph alef = AtlasGlyph.Of(face, (char)0x0627)!.Value;
        AtlasGlyph ell = AtlasGlyph.Of(face, 'l')!.Value;
        float ratio = (alef.Y1 - alef.Y0) / (ell.Y1 - ell.Y0);
        Assert.InRange(ratio, 0.8f, 1.2f);
    }

    /// <summary>
    /// An on-demand fallback's character is in the atlas the frame after it is asked for, and only
    /// what was asked; one typed is there the frame it is typed.
    /// </summary>
    [Fact]
    public void AnOnDemandCharacterIsThereOnceAskedFor()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, Thai);
        Frame(gui);
        Assert.False(GuiRuntime.Draws("ไทย"));
        int uploads = gui.AtlasUploads;

        GuiRuntime.Want("ไทย");
        Frame(gui);
        Assert.True(GuiRuntime.Draws("ไทย"));
        Assert.False(Has('ก'));
        Assert.Equal(uploads + 1, gui.AtlasUploads);

        // Asked again, it is there, and the atlas is not built again.
        GuiRuntime.Want("ไทย");
        Frame(gui);
        Assert.Equal(uploads + 1, gui.AtlasUploads);

        gui.BeginFrame(1f / 60f, 1280f, 720f, default, [(uint)'ก']);
        Assert.True(Has('ก'));
        gui.EndFrame();

        // What the Logs panel's text shows is asked for as it changes.
        var log = new SelectableText();
        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        ImGui.Begin("Logs");
        log.Draw("log", "ขอบคุณ");
        ImGui.End();
        gui.EndFrame();
        Frame(gui);
        Assert.True(GuiRuntime.Draws("ขอบคุณ"));
    }

    /// <summary>
    /// A character no fallback has, Hindi's, stays missing and costs no build of the atlas, then or
    /// when it is asked for again; nor does one Roboto has, a hyphen, though a fallback has it too.
    /// </summary>
    [Fact]
    public void ACharacterNoFallbackHasCostsNothing()
    {
        FallbackFont thaiAndHyphen = Thai with { Ranges = [((char)0x0E00, (char)0x0E7F), ((char)0x2010, (char)0x2010)] };
        using World world = Painting();
        using GuiRuntime gui = Start(world, thaiAndHyphen);
        Frame(gui);
        int uploads = gui.AtlasUploads;

        GuiRuntime.Want("हिन्दी");
        Frame(gui);
        GuiRuntime.Want("हिन्दी");
        GuiRuntime.Want([(char)0x2010]);
        Frame(gui);

        Assert.False(GuiRuntime.Draws("हिन्दी"));
        Assert.True(Has((char)0x2010));
        Assert.Equal(uploads, gui.AtlasUploads);
    }

    /// <summary>
    /// A character asked for that no fallback had is there once one that has it is added; fallbacks
    /// taken out give the atlas none of their characters, whole or asked for, from the next frame; put
    /// back, an asked-for character is there again without being asked.
    /// </summary>
    [Fact]
    public void ChangedFallbacksChangeTheAtlas()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, Arabic);
        GuiRuntime.Want("ไทย");
        Frame(gui);
        Assert.False(GuiRuntime.Draws("ไทย"));

        gui.SetFallbackFonts([Arabic, Thai]);
        Frame(gui);
        Assert.True(GuiRuntime.Draws("ไทย") && GuiRuntime.Draws("مرحبا"));

        gui.SetFallbackFonts([]);
        Frame(gui);
        Assert.False(GuiRuntime.Draws("ไทย") || GuiRuntime.Draws("مرحبا"));

        gui.SetFallbackFonts([Arabic, Thai]);
        Frame(gui);
        Assert.True(GuiRuntime.Draws("ไทย") && GuiRuntime.Draws("مرحبا"));
    }

    /// <summary>
    /// A text box holding Arabic shows it as it reads over itself: its letters joined, the word's
    /// first letter at the right, against the box's right edge, and the letters as typed not drawn.
    /// One holding Latin shows its own text.
    /// </summary>
    [Fact]
    public void ABoxShowsArabicAsItReads()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, Arabic);
        string arabic = "مرحبا";
        string latin = "Hello";
        float right = 0f;
        for (int frame = 0; frame < 2; frame++)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, default);
            ImGui.SetNextWindowPos(new System.Numerics.Vector2(10f, 10f));
            ImGui.SetNextWindowSize(new System.Numerics.Vector2(400f, 200f));
            ImGui.Begin("Boxes");
            ImGui.SetNextItemWidth(300f);
            bool covered = ShownText.BeginBox("##arabic", arabic);
            ImGui.InputText("##arabic", ref arabic, 64);
            ShownText.EndBox(covered, arabic);
            right = ImGui.GetItemRectMax().X - ImGui.GetStyle().FramePadding.X;
            bool plain = ShownText.BeginBox("##latin", latin);
            ImGui.InputText("##latin", ref latin, 64);
            ShownText.EndBox(plain, latin);
            ImGui.End();
            gui.EndFrame();
            Assert.True(covered && !plain);
        }

        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];
        Assert.Empty(AtlasGlyph.Of(face, (char)0x0645)!.Value.Places());
        var meem = AtlasGlyph.Of(face, (char)0xFEE3)!.Value.Places();
        var alef = AtlasGlyph.Of(face, (char)0xFE8E)!.Value.Places();
        Assert.True(meem.Count == 1 && alef.Count == 1, $"meem {meem.Count}, alef {alef.Count}");
        Assert.True(alef[0].TopLeft.X < meem[0].TopLeft.X);
        Assert.InRange(right - meem[0].BottomRight.X, -1f, 4f);
        Assert.Single(AtlasGlyph.Of(face, 'H')!.Value.Places());

        // Typed in, the box shows its letters as they are typed, the order the caret goes through.
        bool shown = true;
        for (int frame = 0; frame < 3; frame++)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, default);
            ImGui.Begin("Boxes");
            if (frame == 0)
            {
                ImGui.SetKeyboardFocusHere();
            }

            shown = ShownText.BeginBox("##arabic", arabic);
            ImGui.InputText("##arabic", ref arabic, 64);
            ShownText.EndBox(shown, arabic);
            ImGui.End();
            gui.EndFrame();
        }

        Assert.False(shown);
        Assert.NotEmpty(AtlasGlyph.Of(face, (char)0x0645)!.Value.Places());
    }

    /// <summary>
    /// A box said to read right to left, as a cell of a Hebrew column, reads so whatever it starts
    /// with: <c>abc שלום</c> has its English word at the right, where by its first letter it would be
    /// at the left.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABoxReadsTheWayItIsSaidTo(bool rightToLeft)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, Hebrew);
        string text = "abc שלום";
        for (int frame = 0; frame < 2; frame++)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, default);
            ImGui.SetNextWindowPos(new System.Numerics.Vector2(10f, 10f));
            ImGui.SetNextWindowSize(new System.Numerics.Vector2(400f, 200f));
            ImGui.Begin("Cells");
            bool covered = ShownText.BeginBox("##cell", text);
            ImGui.InputText("##cell", ref text, 64);
            ShownText.EndBox(covered, text, rightToLeft ? true : null);
            ImGui.End();
            gui.EndFrame();
        }

        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];
        float english = AtlasGlyph.Of(face, 'a')!.Value.Places().Single().TopLeft.X;
        float hebrew = AtlasGlyph.Of(face, (char)0x05E9)!.Value.Places().Single().TopLeft.X;
        Assert.Equal(rightToLeft, english > hebrew);
    }

    /// <summary>
    /// The atlas with Noto's seven scripts stays within its budget at the editor's size: two megabytes
    /// of RGBA, where Roboto's alone is one.
    /// </summary>
    [Fact]
    public void TheAtlasWithTheScriptsStaysWithinItsBudget()
    {
        FallbackFont Whole(string family, int first, int last) => new(Noto(family), [((char)first, (char)last)]);
        using World world = Painting();
        using GuiRuntime gui = Start(
            world,
            Arabic,
            Hebrew,
            Whole("NotoSansThai", 0x0E00, 0x0E7F),
            Whole("NotoSansLao", 0x0E80, 0x0EFF),
            Whole("NotoSansArmenian", 0x0530, 0x058F),
            Whole("NotoSansGeorgian", 0x10A0, 0x10FF),
            Whole("NotoSansEthiopic", 0x1200, 0x139F));

        ImFontAtlasPtr atlas = ImGui.GetIO().Fonts;
        Assert.True(atlas.TexWidth * atlas.TexHeight <= 1024 * 512, $"the atlas is {atlas.TexWidth}x{atlas.TexHeight}");
    }

    /// <summary>
    /// A font file is read for its faces, a collection's by family name, its em, and which characters
    /// it has; a missing fallback file is passed over.
    /// </summary>
    [Fact]
    public void AFontFileIsReadForWhatItHas()
    {
        byte[] file = File.ReadAllBytes(Noto("NotoSansArabic"));
        Assert.Equal(1, FontFile.FaceCount(file));
        Assert.Equal(0, FontFile.FaceNamed(file, "Noto Sans Arabic"));
        Assert.Null(FontFile.FaceNamed(file, "Yu Gothic UI"));
        Assert.Equal((1000, (short)1374, (short)-738), FontFile.Metrics(file, 0));

        var has = new bool[0x10000];
        FontFile.Characters(file, 0, has);
        Assert.True(has[0x0627] && has[0xFEFB] && has[0x06CC]);
        Assert.False(has[0x0436] || has[0x0E44]);

        using World world = Painting();
        using GuiRuntime gui = Start(world, new FallbackFont(Path.Combine(Fonts, "Noto", "none.ttf"), [((char)0x0E00, (char)0x0E7F)]), Hebrew);
        Assert.True(GuiRuntime.Draws("שלום"));
    }

    /// <summary>
    /// A face with no outlines the rasterizer reads, as macOS's PingFang has only Apple's hvgl, is
    /// passed over for the next, where built into the atlas it would stop the editor.
    /// </summary>
    [Fact]
    public void AFaceTheRasterizerCannotReadIsPassedOver()
    {
        byte[] file = File.ReadAllBytes(Noto("NotoSansHebrew"));
        int tables = (file[4] << 8) | file[5];
        for (int at = 0; at < tables; at++)
        {
            int record = 12 + (16 * at);
            if (file.AsSpan(record, 4).SequenceEqual("glyf"u8))
            {
                "hvgl"u8.CopyTo(file.AsSpan(record, 4));
            }
        }

        Assert.False(FontFile.HasOutlines(file, 0));
        Assert.True(FontFile.HasOutlines(File.ReadAllBytes(Noto("NotoSansHebrew")), 0));
        string unreadable = Path.Combine(Path.GetTempPath(), $"abyss-hvgl-{Guid.NewGuid():N}.ttf");
        File.WriteAllBytes(unreadable, file);
        try
        {
            using World world = Painting();
            using GuiRuntime gui = Start(world, new FallbackFont(unreadable, [((char)0x0590, (char)0x05FF)]), Hebrew);
            Frame(gui);
            Assert.True(GuiRuntime.Draws("שלום"));
        }
        finally
        {
            File.Delete(unreadable);
        }
    }
}
