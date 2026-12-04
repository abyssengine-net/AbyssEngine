using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// The scripts Roboto has no letters of, from faces merged into its own, each glyph made the first
/// time it is drawn.
/// </summary>
[Collection(GuiCollection.Name)]
public sealed class GuiFallbackTests
{
    private static string Fonts => Path.Combine(AppContext.BaseDirectory, "assets", "fonts");

    private static string FontPath => Path.Combine(Fonts, "Roboto", "Roboto-VariableFont_wdth,wght.ttf");

    private static string Noto(string family) => Path.Combine(Fonts, "Noto", family, $"{family}-Regular.ttf");

    /// <summary>Arabic with the joined forms, Hebrew, and Thai.</summary>
    private static readonly FallbackFont Arabic = new(Noto("NotoSansArabic"), [((char)0x0600, (char)0x06FF), ((char)0xFB50, (char)0xFBFF), ((char)0xFE70, (char)0xFEFF)]);
    private static readonly FallbackFont Hebrew = new(Noto("NotoSansHebrew"), [((char)0x0590, (char)0x05FF)]);
    private static readonly FallbackFont Thai = new(Noto("NotoSansThai"), [((char)0x0E00, (char)0x0E7F)]);

    private static World Painting()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        world.EnablePainting();
        return world;
    }

    private static GuiRuntime Start(World world, params FallbackFont[] fallbacks) =>
        GuiRuntime.Create(world, new GuiOptions { FontPath = FontPath, FontSize = 15f, FallbackFonts = fallbacks });

    private static void Frame(GuiRuntime gui, string? shown = null)
    {
        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        if (shown is not null)
        {
            ImGui.Begin("Shown");
            ImGui.TextUnformatted(shown);
            ImGui.End();
        }

        gui.EndFrame();
    }

    private static ImFontBakedPtr Baked => ImGui.GetIO().Fonts.Fonts[0].GetFontBaked(15f);

    /// <summary>
    /// A fallback's script is drawn from its face, the joined forms Arabic is drawn in included, and a
    /// letter of it is about as tall as Roboto's: at the text's size in pixels Noto Sans Arabic's taller
    /// line made its letters half as tall.
    /// </summary>
    [Fact]
    public void AFallbacksScriptIsDrawnFromItsFace()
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
    /// A fallback's glyph goes in the atlas the frame it is first drawn, and only what is drawn; the
    /// engine gets the atlas again then, and not on a frame that draws nothing new.
    /// </summary>
    [Fact]
    public void AGlyphIsMadeTheFrameItIsFirstDrawn()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, Thai);
        Frame(gui, "Hello");
        Assert.False(Baked.IsGlyphLoaded('ไ'));
        int uploads = gui.TextureUploads;

        Frame(gui, "ไทย");
        Assert.True(Baked.IsGlyphLoaded('ไ'));
        Assert.False(Baked.IsGlyphLoaded('ก'));
        Assert.Equal(uploads + 1, gui.TextureUploads);

        Frame(gui, "ไทย");
        Assert.Equal(uploads + 1, gui.TextureUploads);

        // What the Logs panel's text shows is made as it is drawn.
        var log = new SelectableText();
        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        ImGui.Begin("Logs");
        log.Draw("log", "ขอบคุณ");
        ImGui.End();
        gui.EndFrame();
        Assert.True(Baked.IsGlyphLoaded('ข'));
    }

    /// <summary>
    /// A character no fallback has, Hindi's, is not drawn by any; and one Roboto has, a hyphen, is
    /// drawn from Roboto though a fallback is for it too, as the text face keeps its characters.
    /// </summary>
    [Fact]
    public void TheTextFaceKeepsItsCharacters()
    {
        FallbackFont thaiAndHyphen = Thai with { Ranges = [((char)0x0E00, (char)0x0E7F), ((char)0x2010, (char)0x2010)] };
        using World world = Painting();
        using GuiRuntime gui = Start(world, thaiAndHyphen);
        Frame(gui, "हिन्दी ‐");

        Assert.False(GuiRuntime.Draws("हिन्दी"));
        Assert.True(GuiRuntime.Draws("‐"));
        Assert.Equal(0u, Baked.FindGlyphNoFallback((char)0x2010).SourceIdx);
    }

    /// <summary>
    /// A character no fallback had is drawn once one that has it is added; fallbacks taken out draw
    /// none of their characters from the next frame; put back, they draw them again.
    /// </summary>
    [Fact]
    public void ChangedFallbacksChangeWhatIsDrawn()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, Arabic);
        Frame(gui, "ไทย");
        Assert.False(GuiRuntime.Draws("ไทย"));

        gui.SetFallbackFonts([Arabic, Thai]);
        Frame(gui, "ไทย");
        Assert.True(GuiRuntime.Draws("ไทย") && GuiRuntime.Draws("مرحبا"));

        gui.SetFallbackFonts([]);
        Frame(gui);
        Assert.False(GuiRuntime.Draws("ไทย") || GuiRuntime.Draws("مرحبا"));

        gui.SetFallbackFonts([Arabic, Thai]);
        Frame(gui, "ไทย");
        Assert.True(GuiRuntime.Draws("ไทย") && GuiRuntime.Draws("مرحبا"));
    }

    /// <summary>
    /// With more fallbacks than the text's face can have, the first face there is of each script goes
    /// in, then others while there is room: every script is drawn, a source fewer than sixteen.
    /// </summary>
    [Fact]
    public void EveryScriptGetsAFaceWhenNotAllFit()
    {
        FallbackFont[] scripts =
        [
            Arabic,
            Hebrew,
            Thai,
            new(Noto("NotoSansLao"), [((char)0x0E80, (char)0x0EFF)]),
            new(Noto("NotoSansArmenian"), [((char)0x0530, (char)0x058F)]),
            new(Noto("NotoSansGeorgian"), [((char)0x10A0, (char)0x10FF)]),
            new(Noto("NotoSansEthiopic"), [((char)0x1200, (char)0x139F)]),
        ];

        // Each script's face again, named by its family, as a system offers more than one face for a
        // script: fourteen, after the text's face, its icons and the path arrow, three too many.
        FallbackFont[] seconds = [.. scripts.Select(font => font with { Family = "Noto Sans " + Path.GetFileNameWithoutExtension(font.Path)[8..^8] })];
        using World world = Painting();
        using GuiRuntime gui = GuiRuntime.Create(world, new GuiOptions
        {
            FontPath = FontPath,
            FontSize = 15f,
            IconFontPath = Path.Combine(Fonts, "Phosphor", "Phosphor-Fill.ttf"),
            FallbackFonts = [.. seconds.Take(4), .. scripts, .. seconds.Skip(4)],
        });
        Frame(gui);

        Assert.Equal(GuiRuntime.MostSources, ImGui.GetIO().Fonts.Fonts[0].Sources.Size);
        Assert.True(GuiRuntime.Draws("مرحبا שלום ไทย ລາວ Հայերեն ქართული ኢትዮጵያ"));
    }

    /// <summary>
    /// The atlas with a line of each of Noto's seven scripts drawn stays within its budget at the
    /// editor's size: a megabyte of RGBA, as Roboto's alone was when it held every glyph.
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
            Thai,
            Whole("NotoSansLao", 0x0E80, 0x0EFF),
            Whole("NotoSansArmenian", 0x0530, 0x058F),
            Whole("NotoSansGeorgian", 0x10A0, 0x10FF),
            Whole("NotoSansEthiopic", 0x1200, 0x139F));
        Frame(gui, "مرحبا بالعالم שלום עולם สวัสดีชาวโลก ສະບາຍດີ Բարեւ Ձեզ გამარჯობა ሰላም ለዓለም The quick brown fox");

        ImTextureDataPtr texture = ImGui.GetIO().Fonts.TexData;
        Assert.True(texture.Width * texture.Height <= 512 * 512, $"the atlas is {texture.Width}x{texture.Height}");
    }

    /// <summary>
    /// Where not all fit, the first face of each script goes in before a second of any, so the last
    /// script listed still has its face; the others fill what room is left, all kept in their order.
    /// </summary>
    [Fact]
    public void TheFirstFaceOfEachScriptFitsBeforeTheOthers()
    {
        FallbackFont Han(string name) => new(name, [((char)0x4E00, (char)0x9FFF)]);
        FallbackFont Hangul(string name) => new(name, [((char)0xAC00, (char)0xD7FF)]);
        FallbackFont[] fonts = [Han("yu"), Han("meiryo"), Han("gothic"), Hangul("malgun"), Hangul("gulim")];

        Assert.Equal([fonts[0], fonts[1], fonts[3]], GuiRuntime.Fitting(fonts, 3));
        Assert.Equal([fonts[0], fonts[3]], GuiRuntime.Fitting(fonts, 2));
        Assert.Equal(fonts, GuiRuntime.Fitting(fonts, 16));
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
