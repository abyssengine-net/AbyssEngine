using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// The interface draws Phosphor's filled icons as characters of its text font.
/// </summary>
/// <remarks>
/// At the editor's own size, fifteen pixels, as <see cref="GuiTextTests"/> is, and with the
/// editor's own files: Roboto for the text and Phosphor 2.1.2's Fill for the icons.
/// </remarks>
[Collection(GuiCollection.Name)]
public sealed partial class GuiIconTests
{
    private static string Fonts => Path.Combine(AppContext.BaseDirectory, "assets", "fonts");

    private static string FontPath => Path.Combine(Fonts, "Roboto", "Roboto-VariableFont_wdth,wght.ttf");

    private static string IconFontPath => Path.Combine(Fonts, "Phosphor", "Phosphor-Fill.ttf");

    /// <summary>One icon of Phosphor's stylesheet: its name, and the character in hexadecimal.</summary>
    [GeneratedRegex(@"[.]ph-fill[.]ph-([a-z0-9-]+):before [{]\s*content: ""[^0-9a-f]([0-9a-f]+)"";")]
    private static partial Regex StylesheetIcon();

    private static World Painting()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        world.EnablePainting();
        return world;
    }

    private static GuiRuntime Start(World world, bool icons = true, float scale = 1f) =>
        GuiRuntime.Create(world, new GuiOptions
        {
            FontPath = FontPath,
            IconFontPath = icons ? IconFontPath : null,
            FontSize = 15f,
            DpiScale = scale,
        });

    /// <summary>The text's face, the icons merged into it.</summary>
    private static ImFontPtr Face() => ImGui.GetIO().Fonts.Fonts[0];

    /// <summary>
    /// Every icon is the character Phosphor gives the icon of its name, and every one is in the
    /// list the icon checks go through.
    /// </summary>
    /// <remarks>
    /// The names are from Phosphor's own stylesheet for the font, <c>style.css</c>, from the release
    /// the font came from, which gives each icon's character as <c>.ph-fill.ph-play:before</c>'s
    /// content. A constant with a mistyped number would draw some other icon, and nothing but this
    /// would say so.
    /// </remarks>
    [Fact]
    public void EveryIconIsPhosphorsIconOfItsName()
    {
        Dictionary<string, int> phosphor = StylesheetIcon()
            .Matches(File.ReadAllText(Path.Combine(Fonts, "Phosphor", "style.css")))
            .ToDictionary(
                match => match.Groups[1].Value,
                match => int.Parse(match.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture));

        Assert.Equal(1530, phosphor.Count);

        FieldInfo[] declared = typeof(Icons)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral)
            .ToArray();

        Assert.NotEmpty(declared);

        foreach (FieldInfo field in declared)
        {
            string icon = (string)field.GetRawConstantValue()!;
            string name = Kebab(field.Name);

            Assert.True(phosphor.TryGetValue(name, out int character), $"Phosphor has no icon called {name}");
            Assert.True(icon.Length == 1, $"{field.Name} is {icon.Length} characters");
            Assert.True(icon[0] == character, $"{field.Name} is U+{(int)icon[0]:X4}; Phosphor's {name} is U+{character:X4}");
        }

        Assert.Equal(declared.Select(field => (string)field.GetRawConstantValue()!).Order(StringComparer.Ordinal), Icons.All);
    }

    /// <summary>Every icon has a glyph once the icon font is given.</summary>
    [Fact]
    public void EveryIconHasAGlyph()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        ImFontPtr face = Face();
        string[] missing = [.. Icons.All.Where(icon => AtlasGlyph.Of(face, icon[0]) is null).Select(Named)];

        Assert.True(missing.Length == 0, $"no glyph for {string.Join(", ", missing)}");
    }

    /// <summary>
    /// Without the icon font nothing is at an icon's place, and nor is anything the text font
    /// keeps in the Private Use Area.
    /// </summary>
    /// <remarks>
    /// The library draws a character from the first source that has it, and the text font is added
    /// first, so a text font with a glyph where an icon is would be drawn instead of the icon. Roboto
    /// has three, and U+EE02 is Phosphor's racquet; Roboto is kept out of the area.
    /// </remarks>
    [Fact]
    public void TheTextFontLeavesThePrivateUseAreaToTheIcons()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, icons: false);

        ImFontPtr face = Face();

        foreach (string icon in Icons.All)
        {
            Assert.True(AtlasGlyph.Of(face, icon[0]) is null, $"the text font draws {Named(icon)}");
        }

        foreach (char roboto in "\uEE01\uEE02\uF6C3")
        {
            Assert.True(AtlasGlyph.Of(face, roboto) is null, $"the text font draws U+{(int)roboto:X4}");
        }

        // The block's neighbors, which are ordinary characters, are still asked for.
        Assert.NotNull(AtlasGlyph.Of(face, '\uFB01'));
    }

    /// <summary>The icons the Project panel's tiles draw big: one for each kind of item in it.</summary>
    private static readonly string[] Tiles =
    [
        Icons.Blueprint, Icons.Bone, Icons.Cpu, Icons.Cube, Icons.CubeFocus, Icons.FileAudio, Icons.FileCode, Icons.FileCSharp,
        Icons.FileCss, Icons.FileDashed, Icons.FileJs, Icons.FileMd, Icons.FileRs, Icons.FileTxt, Icons.FilmSlate, Icons.FilmStrip,
        Icons.Folder, Icons.Globe, Icons.Image, Icons.Layout, Icons.MonitorPlay, Icons.PersonSimpleRun, Icons.Sphere, Icons.TextAa,
        Icons.Translate,
    ];

    /// <summary>The icons the Scene panel marks its lights, cameras, sounds and effects with.</summary>
    private static readonly string[] Marks =
    [
        Icons.BoundingBox, Icons.CloudFog, Icons.Flashlight, Icons.Globe, Icons.Hurricane, Icons.LineSegments, Icons.Lightbulb,
        Icons.Rectangle, Icons.ShootingStar, Icons.Sparkle, Icons.SpeakerHigh, Icons.Sun, Icons.VideoCamera,
    ];

    /// <summary>A frame drawing nothing, which sets the density glyphs are made at to the display's scale.</summary>
    private static void Frame(GuiRuntime gui)
    {
        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        gui.EndFrame();
    }

    /// <summary>
    /// An icon is as tall as the text, and its middle is the middle of the text's capitals, at any scale.
    /// </summary>
    /// <remarks>
    /// A merged glyph stands on the text's baseline. Phosphor's em reaches a sixteenth of the size below
    /// its baseline, so its middle is seven sixteenths of the size up, not half; treating it as half puts
    /// the icon a pixel low. Measured by the glyphs' boxes (every Phosphor icon's box is its whole em,
    /// and a capital H's runs from its top to the baseline), within half a pixel, since glyphs move by
    /// whole pixels; at a scale that is not one, rasterized that much denser, the boxes are still in the
    /// text's own pixels.
    /// </remarks>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    [InlineData(1.7f)]
    [InlineData(2f)]
    public void AnIconIsCenteredOnTheCapitals(float scale)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, scale: scale);
        Frame(gui);

        ImFontPtr face = Face();
        AtlasGlyph capital = AtlasGlyph.Of(face, 'H')!.Value;
        float capitals = (capital.Y0 + capital.Y1) / 2f;

        foreach (string icon in new[] { Icons.Cube, Icons.Info, Icons.MagnifyingGlass })
        {
            AtlasGlyph glyph = AtlasGlyph.Of(face, icon[0])!.Value;

            Assert.InRange(glyph.Y1 - glyph.Y0, 15f, 17f);
            Assert.InRange((glyph.Y0 + glyph.Y1) / 2f, capitals - 0.5f, capitals + 0.5f);
        }
    }

    /// <summary>
    /// The atlas with every icon drawn at the text's size, and the Project panel's tiles at their
    /// biggest, stays within its budget: 1024 by 1024 texels.
    /// </summary>
    /// <remarks>
    /// A glyph goes in the atlas the first time it is drawn, so the atlas holds what the editor shows,
    /// not the 1,530 icons the font has at every size; a padding or an oversampling that made each
    /// glyph many times the room it needs would pass every other test here.
    /// </remarks>
    [Fact]
    public void TheAtlasWithTheIconsStaysWithinItsBudget()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        ImDrawListPtr list = ImGui.GetForegroundDrawList();
        foreach (string icon in Icons.All)
        {
            GuiRuntime.DrawTextIcon(list, icon, new Vector2(100f), 0xFFFFFFFFu);
        }

        foreach (string icon in Tiles)
        {
            GuiRuntime.DrawLargeIcon(list, icon, new Vector2(300f), 96f, 0xFFFFFFFFu);
        }

        gui.EndFrame();

        ImTextureDataPtr texture = ImGui.GetIO().Fonts.TexData;
        Assert.True(
            texture.Width <= 1024 && texture.Width * texture.Height <= 1024 * 1024,
            $"the atlas is {texture.Width}x{texture.Height}");
    }

    /// <summary>
    /// The text has a glyph of its own for >, which the engine's words write a menu's path with and
    /// Roboto has none of: drawn, not the glyph of a character missing, at any display scale, its
    /// inside whole in the atlas.
    /// </summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    public unsafe void TheTextHasAGlyphForAPathsArrow(float scale)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, scale: scale);
        Frame(gui);

        Assert.True(GuiRuntime.Draws("Project Settings ▸ Navigation"));

        // Found once every glyph asked for is loaded: one loaded grows the baked font's glyph list,
        // which moves its glyphs and leaves a pointer to one found before it pointing at freed memory.
        ImFontBakedPtr text = Face().GetFontBaked(15f);
        text.FindGlyph('?');
        ImFontGlyphPtr arrow = text.FindGlyphNoFallback(GuiRuntime.PathArrow);
        Assert.True(arrow.NativePtr != null, "no glyph for ▸");
        Assert.True(arrow.AdvanceX > 0f);
        Assert.NotEqual((IntPtr)text.FindGlyph('?').NativePtr, (IntPtr)arrow.NativePtr);

        ImTextureDataPtr texture = ImGui.GetIO().Fonts.TexData;
        int x0 = (int)MathF.Round(arrow.U0 * texture.Width), y0 = (int)MathF.Round(arrow.V0 * texture.Height);
        int x1 = (int)MathF.Round(arrow.U1 * texture.Width), y1 = (int)MathF.Round(arrow.V1 * texture.Height);
        Assert.InRange((y1 - y0) / scale, 4f, 7f);
        byte inside = texture.NativePtr->Pixels[((((y0 + y1) / 2 * texture.Width) + x0) * 4) + 3];
        Assert.Equal(255, inside);
    }

    /// <summary>A path's arrow is painted pointing right in its room, its left whole, its point the middle of its right; odd in height, so its point is a texel's middle.</summary>
    [Fact]
    public void APathsArrowPointsRightInItsRoom()
    {
        const int Wide = 8;
        const int Tall = 7;
        var alpha = new byte[Wide * Tall];
        PathArrowLoader.Paint(alpha, Wide, Tall);
        byte Alpha(int x, int y) => alpha[(y * Wide) + x];

        Assert.Equal(255, Alpha(0, 3));
        Assert.True(Alpha(7, 3) > 0 && Alpha(7, 0) == 0 && Alpha(7, 6) == 0, "its point at the middle of its right");
        Assert.True(Alpha(0, 0) > 0 && Alpha(0, 6) > 0, "its left whole");

        foreach (float size in new[] { 10f, 15f, 22.5f, 30f })
        {
            (int wide, int tall, int side) = PathArrowLoader.Measure(size);
            Assert.True(tall % 2 == 1 && wide >= 2 && side >= 1, $"{wide}x{tall} beside {side} at {size}");
        }
    }

    /// <summary>
    /// No glyph has another's ink within two texels of its box, text or icon, at any display
    /// scale: a pixel an edge only partly covers reads the atlas up to that far past the box.
    /// </summary>
    /// <remarks>
    /// See <see cref="GuiRuntime.GlyphPadding"/>. With the library's one texel between glyphs, a
    /// folder drawn 50 pixels tall had a faint line of the icon beside it in the atlas down its
    /// left. Every glyph drawn, of the text and the icons at their sizes, is found by its character.
    /// </remarks>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    public unsafe void NoGlyphHasAnothersInkWithinTwoTexelsOfIt(float scale)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, scale: scale);
        float[] sizes = [32f, 50f, 96f];

        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        ImDrawListPtr list = ImGui.GetForegroundDrawList();
        list.AddText(new Vector2(10f), 0xFFFFFFFFu, "The quick brown fox jumps over the lazy dog 0123456789 Ёлка № 5 ▸");
        foreach (string icon in Icons.All)
        {
            GuiRuntime.DrawTextIcon(list, icon, new Vector2(100f), 0xFFFFFFFFu);
        }

        foreach (float size in sizes)
        {
            foreach (string icon in Tiles)
            {
                GuiRuntime.DrawLargeIcon(list, icon, new Vector2(300f), size, 0xFFFFFFFFu);
            }
        }

        gui.EndFrame();

        ImTextureDataPtr texture = ImGui.GetIO().Fonts.TexData;
        int width = texture.Width, height = texture.Height;
        byte* rgba = texture.NativePtr->Pixels;
        int Ink(int x, int y) => x < 0 || y < 0 || x >= width || y >= height ? 0 : rgba[(((y * width) + x) * 4) + 3];

        var near = new List<string>();
        var bakeds = new List<(ImFontBakedPtr Baked, float Size)> { (Face().GetFontBaked(15f), 15f) };
        bakeds.AddRange(sizes.Select(size => (GuiRuntime.IconFace().GetFontBaked(size), size)));
        foreach ((ImFontBakedPtr baked, float size) in bakeds)
        {
            for (int character = 0x20; character <= 0xFFFF; character++)
            {
                if (!baked.IsGlyphLoaded((ushort)character) || baked.FindGlyphNoFallback((ushort)character) is not { NativePtr: not null } glyph)
                {
                    continue;
                }

                int x0 = (int)MathF.Round(glyph.U0 * width), y0 = (int)MathF.Round(glyph.V0 * height);
                int x1 = (int)MathF.Round(glyph.U1 * width), y1 = (int)MathF.Round(glyph.V1 * height);
                if (x1 <= x0 || y1 <= y0)
                {
                    continue;
                }

                int ink = 0;
                for (int y = y0 - 2; y < y1 + 2; y++)
                {
                    for (int x = x0 - 2; x < x1 + 2; x++)
                    {
                        bool inside = x >= x0 && x < x1 && y >= y0 && y < y1;
                        ink += inside ? 0 : Ink(x, y);
                    }
                }

                if (ink > 0)
                {
                    near.Add($"U+{character:X4} at {size}: {ink}");
                }
            }
        }

        Assert.True(near.Count == 0, $"{near.Count} glyphs have ink beside them: {string.Join(", ", near.Take(8))}");
    }

    /// <summary>
    /// A big icon is rasterized at the size it is drawn times the display's scale, so it is sharp at
    /// any size of the Project panel's slider: its glyph's texels as many as its box's pixels times the
    /// scale.
    /// </summary>
    [Theory]
    [InlineData(1f, 32f)]
    [InlineData(1f, 77f)]
    [InlineData(1.5f, 48f)]
    [InlineData(2f, 96f)]
    public void ABigIconIsRasterizedAtTheSizeItIsDrawn(float scale, float size)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, scale: scale);

        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        GuiRuntime.DrawLargeIcon(ImGui.GetForegroundDrawList(), Icons.Folder, new Vector2(300f), size, 0xFFFFFFFFu);
        gui.EndFrame();

        ImFontGlyphPtr glyph = GuiRuntime.IconFace().GetFontBaked(size).FindGlyphNoFallback(Icons.Folder[0]);
        float texels = (glyph.V1 - glyph.V0) * ImGui.GetIO().Fonts.TexData.Height;
        Assert.InRange(texels, ((glyph.Y1 - glyph.Y0) * scale) - 1.5f, ((glyph.Y1 - glyph.Y0) * scale) + 1.5f);
    }

    /// <summary>
    /// The Scene panel's icons are each drawn as tall as they are drawn, their picture's middle where
    /// it was asked to be, at any display scale.
    /// </summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    public void TheSceneIconsAreDrawnAtTheirSize(float scale)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, scale: scale);

        var center = new Vector2(300f, 200f);

        // Twice, the second measured, as a big icon's are (ABigIconIsDrawnWhereItIsAskedFor).
        for (int frame = 0; frame < 2; frame++)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, default);
            foreach (string icon in Marks)
            {
                GuiRuntime.DrawMarkIcon(ImGui.GetForegroundDrawList(), icon, center, 0xFFFFFFFFu);
            }

            gui.EndFrame();
        }

        foreach (string icon in Marks)
        {
            (Vector2 topLeft, Vector2 bottomRight) = Assert.Single(AtlasGlyph.Of(GuiRuntime.IconFace(), icon[0], GuiRuntime.MarkIconSize)!.Value.Places());
            Assert.InRange(bottomRight.Y - topLeft.Y, GuiRuntime.MarkIconSize - 1f, GuiRuntime.MarkIconSize + 1f);
            Assert.True(Vector2.Distance((topLeft + bottomRight) / 2f, center) <= 1f, $"{Named(icon)} is off its middle");
        }
    }

    /// <summary>
    /// A big icon is drawn as tall as asked, with the middle of its picture where it was asked to
    /// be, at any size, and at a display scale that is not one.
    /// </summary>
    /// <remarks>
    /// Measured from the quad the library drew, whose corners are the glyph's box: Phosphor's icons
    /// fill their em from top to bottom, so the quad's height is the icon's, and its middle is the
    /// picture's middle. Centering the advance instead put every icon to the left of its name.
    /// </remarks>
    [Theory]
    [InlineData(1f, 32f)]
    [InlineData(1f, 40f)]
    [InlineData(1f, 48f)]
    [InlineData(1f, 77f)]
    [InlineData(1f, 96f)]
    [InlineData(1.5f, 48f)]
    public void ABigIconIsDrawnWhereItIsAskedFor(float scale, float size)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, scale: scale);

        var center = new Vector2(300f, 200f);

        // Twice, the second measured: the first may fill the atlas and move it to a bigger texture,
        // which moves the glyphs' place in it after the vertices that read them were written.
        for (int frame = 0; frame < 2; frame++)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, default);
            foreach (string icon in Tiles)
            {
                GuiRuntime.DrawLargeIcon(ImGui.GetForegroundDrawList(), icon, center, size, 0xFFFFFFFFu);
            }

            gui.EndFrame();
        }

        foreach (string icon in Tiles)
        {
            (Vector2 topLeft, Vector2 bottomRight) = Assert.Single(AtlasGlyph.Of(GuiRuntime.IconFace(), icon[0], size)!.Value.Places());
            Vector2 middle = (topLeft + bottomRight) / 2f;

            Assert.InRange(bottomRight.Y - topLeft.Y, size - 1f, size + 1f);
            Assert.True(Vector2.Distance(middle, center) <= 1f, $"{Named(icon)} at {size} has its middle at {middle}");
        }
    }

    /// <summary>
    /// A button that is an icon has the middle of the icon's picture in its middle, square or wide,
    /// at any scale, and as big as an icon in a line of text; in the text's color, and faded while
    /// it cannot be pressed.
    /// </summary>
    /// <remarks>
    /// Within half a pixel, since a glyph is put on a whole one. The library's own button, given the
    /// icon as its label, put it in the room its padding leaves, at the room's left edge where the
    /// icon is wider than the room: a square button's icon sat three pixels and more to the right of
    /// its middle. See <see cref="Buttons"/>.
    /// </remarks>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    [InlineData(2f)]
    public void AnIconButtonHasTheIconInItsMiddle(float scale)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, scale: scale);

        string[] icons = [Icons.Plus, Icons.X, Icons.Copy, Icons.Play, Icons.Pause, Icons.SkipForward, Icons.ArrowsOutCardinal];
        var buttons = new List<(string Icon, Vector2 Min, Vector2 Max)>();
        (Vector2 Min, Vector2 Max) off = default;

        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        ImGui.SetNextWindowPos(new Vector2(100f, 100f));
        ImGui.SetNextWindowSize(new Vector2(800f, 200f));
        ImGui.Begin("Buttons", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoSavedSettings);

        float tall = ImGui.GetFrameHeight();
        float text = ImGui.GetFontSize();
        foreach (string icon in icons)
        {
            // Square, as the panels' are, and as wide as the Play controls.
            Vector2 size = icon == Icons.Play ? new Vector2(tall * 1.6f, tall) : new Vector2(tall, icon == Icons.Plus ? 0f : tall);
            Buttons.Icon(Named(icon), icon, size);
            buttons.Add((icon, ImGui.GetItemRectMin(), ImGui.GetItemRectMax()));
            ImGui.SameLine();
        }

        ImGui.BeginDisabled();
        Buttons.Icon("off", Icons.Trash, new Vector2(tall));
        off = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.EndDisabled();

        ImGui.End();
        gui.EndFrame();

        foreach ((string icon, Vector2 min, Vector2 max) in buttons)
        {
            AtlasGlyph glyph = AtlasGlyph.Of(Face(), icon[0])!.Value;
            (Vector2 topLeft, Vector2 bottomRight) = Assert.Single(glyph.Places());
            Assert.Equal((glyph.Y1 - glyph.Y0) * text / Face().LegacySize, bottomRight.Y - topLeft.Y, 2);
            Vector2 apart = ((topLeft + bottomRight) / 2f) - ((min + max) / 2f);

            Assert.True(
                MathF.Abs(apart.X) <= 0.5f && MathF.Abs(apart.Y) <= 0.5f,
                $"{Named(icon)} at {scale} is {apart} from the middle of its button");
            Assert.Equal([ImGui.GetColorU32(ImGuiCol.Text)], glyph.Drawings());
        }

        Assert.Equal(tall, buttons[0].Max.Y - buttons[0].Min.Y, 3);

        AtlasGlyph trash = AtlasGlyph.Of(Face(), Icons.Trash[0])!.Value;
        Assert.Equal([ImGui.GetColorU32(ImGuiCol.Text, ImGui.GetStyle().DisabledAlpha)], trash.Drawings());
        (Vector2 corner, Vector2 end) = Assert.Single(trash.Places());
        Assert.True(Vector2.Distance((corner + end) / 2f, (off.Min + off.Max) / 2f) <= 0.75f, "the disabled one is not in its middle");
    }

    /// <summary>
    /// Whichever way the editor makes a button - a label that is an icon alone, a small one, a
    /// selectable grip, a letter in a square too narrow for the padding - what it shows is in its
    /// middle: an icon within half a pixel of its picture's middle, a letter within a pixel and a quarter.
    /// </summary>
    /// <remarks>
    /// The library's own, given an icon as the label of a square button, drew it from the left of
    /// the room its padding leaves: the Audio tab's timer, made with it, sat three pixels right of
    /// its middle. Each of these goes through <see cref="Buttons"/>, which every button of the
    /// editor's does; see the editor's <c>ButtonsAreTheEditorsOwnTests</c>. A letter is placed by the
    /// library: centered by its advance rounded up to a whole pixel, then put on a whole pixel
    /// (imgui_draw.cpp:7317-7321 at v1.93.1-docking), which at scale 2 puts a + a pixel and an eighth
    /// left of its middle.
    /// </remarks>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    [InlineData(2f)]
    public void EveryWayToMakeAButtonPutsWhatItShowsInItsMiddle(float scale)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, scale: scale);
        var drawn = new List<(char Shown, Vector2 Min, Vector2 Max, float Within)>();

        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        ImGui.SetNextWindowPos(new Vector2(100f, 100f));
        ImGui.SetNextWindowSize(new Vector2(800f, 200f));
        ImGui.Begin("Buttons", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoSavedSettings);
        float tall = ImGui.GetFrameHeight();

        void Kept(char shown, float within)
        {
            drawn.Add((shown, ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), within));
            ImGui.SameLine();
        }

        Buttons.Text($"{Icons.Timer}##timer", new Vector2(24f * scale, tall));
        Kept(Icons.Timer[0], 0.5f);
        Buttons.Text(Icons.Copy, new Vector2(tall * 3f, tall));
        Kept(Icons.Copy[0], 0.5f);
        Buttons.Small($"{Icons.Pause}##pause");
        Kept(Icons.Pause[0], 0.5f);
        Buttons.IconSelectable("grip", Icons.DotsSixVertical, false, ImGuiSelectableFlags.None, new Vector2(tall));
        Kept(Icons.DotsSixVertical[0], 0.5f);
        Buttons.Text("+", new Vector2(tall));
        Kept('+', 1.25f);
        Buttons.Text("S", new Vector2(24f * scale, tall));
        Kept('S', 1.25f);

        ImGui.End();
        gui.EndFrame();

        foreach ((char shown, Vector2 min, Vector2 max, float within) in drawn)
        {
            AtlasGlyph glyph = AtlasGlyph.Of(Face(), shown)!.Value;
            (Vector2 topLeft, Vector2 bottomRight) = Assert.Single(glyph.Places());
            float apart = ((topLeft.X + bottomRight.X) / 2f) - ((min.X + max.X) / 2f);
            Assert.True(MathF.Abs(apart) <= within, $"U+{(int)shown:X4} at {scale} is {apart} across from the middle of its button");
        }
    }

    /// <summary>A missing icon font is a startup failure, as a missing text font is.</summary>
    /// <remarks>
    /// An interface without its icons would render, and every button that is only an icon would
    /// be an empty box with a replacement character in it.
    /// </remarks>
    [Fact]
    public void AMissingIconFontIsRefused()
    {
        using World world = Painting();

        FileNotFoundException refused = Assert.Throws<FileNotFoundException>(() =>
            GuiRuntime.Create(world, new GuiOptions
            {
                FontPath = FontPath,
                IconFontPath = Path.Combine(AppContext.BaseDirectory, "nope.ttf"),
            }));

        Assert.Contains("icon font", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Text for somewhere the icon font does not reach loses its icons, and the space after each,
    /// and nothing else.
    /// </summary>
    /// <remarks>
    /// Any character of the Private Use Area, not only Phosphor's: U+F8FF is Apple's logo in Apple's
    /// fonts, and whatever a system font has there is not what the editor meant.
    /// </remarks>
    [Theory]
    [InlineData(Icons.Wrench + " Inspector", "Inspector")]
    [InlineData("Inspector", "Inspector")]
    [InlineData("a " + Icons.X + " b", "a b")]
    [InlineData(Icons.Play + Icons.Pause, "")]
    [InlineData("\uF8FF Apple", "Apple")]
    [InlineData("Куб № 3 — ✓", "Куб № 3 — ✓")]
    [InlineData("two  spaces " + Icons.Folder + "  stay", "two  spaces  stay")]
    public void TextTheSystemDrawsHasNoIcons(string text, string shown) =>
        Assert.Equal(shown, Icons.Without(text));

    /// <summary>A constant's name as Phosphor writes it: <c>SkipForward</c> is <c>skip-forward</c>.</summary>
    private static string Kebab(string pascal)
    {
        var name = new StringBuilder();
        foreach (char c in pascal)
        {
            if (char.IsUpper(c) && name.Length > 0)
            {
                name.Append('-');
            }

            name.Append(char.ToLowerInvariant(c));
        }

        return name.ToString();
    }

    /// <summary>An icon by the name of its constant, for a failure message.</summary>
    private static string Named(string icon) =>
        typeof(Icons)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && (string)field.GetRawConstantValue()! == icon)
            .Select(field => field.Name)
            .FirstOrDefault() ?? $"U+{(int)icon[0]:X4}";
}
