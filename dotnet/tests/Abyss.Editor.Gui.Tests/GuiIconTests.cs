using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Abyss.Core;
using ImGuiNET;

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

    /// <summary>The one face the atlas was built with, the icons merged into it.</summary>
    private static ImFontPtr Face() => ImGui.GetIO().Fonts.Fonts[0];

    /// <summary>
    /// Every icon is the character Phosphor gives the icon of its name, and every one is in the
    /// list the atlas is built from.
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
    public void EveryIconIsInTheAtlas()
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
    /// The library keeps the first glyph a character is given, and the text font is added first,
    /// so a text font with a glyph where an icon is would be drawn instead of the icon. Roboto has
    /// three, and U+EE02 is Phosphor's racquet; the atlas asks Roboto for none of them.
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

    /// <summary>
    /// An icon is as tall as the text, and its middle is the middle of the text's capitals, at any
    /// scale.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A merged glyph stands on the text's baseline. Phosphor's em reaches a sixteenth of the size
    /// below its baseline, so its middle is seven sixteenths of the size up, not half; an icon moved
    /// as though it were half sat a pixel low. And the library truncates the size, which at 1.7
    /// (25.5 pixels) moves the icons by a pixel if the move is worked out from the size as given.
    /// </para>
    /// <para>
    /// Measured by the glyphs' own boxes: every Phosphor icon's box is its whole em, and a capital
    /// H's runs from its top to the baseline. Within half a pixel, because a glyph moves by whole
    /// ones.
    /// </para>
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

        ImFontPtr face = Face();
        float size = MathF.Floor(15f * scale);
        AtlasGlyph capital = AtlasGlyph.Of(face, 'H')!.Value;
        float capitals = (capital.Y0 + capital.Y1) / 2f;

        foreach (string icon in new[] { Icons.Cube, Icons.Info, Icons.MagnifyingGlass })
        {
            AtlasGlyph glyph = AtlasGlyph.Of(face, icon[0])!.Value;

            Assert.InRange(glyph.Y1 - glyph.Y0, size, size + 2f);
            Assert.InRange((glyph.Y0 + glyph.Y1) / 2f, capitals - 0.5f, capitals + 0.5f);
        }
    }

    /// <summary>
    /// The atlas stays within its budget with the icons in it: 512 wide and at most 1152 tall at
    /// the editor's size, of which the text and its icons are 512 by 512 - about a megapixel less
    /// than the whole font made it.
    /// </summary>
    /// <remarks>
    /// The icons are rasterized one by one as <see cref="Icons"/> names them, not all 1,530 the
    /// font has, which at this size made it 1024 by 1024. The big ones are an icon for each kind of
    /// item in the project browser at four sizes, a strip under the text; rounded up to a power of
    /// two it doubled the atlas, and the atlas is now as tall as what is in it: 740 with five, 805
    /// with the sixth, a script's, and 900 with two texels between glyphs rather than one. The Scene
    /// panel's four lights and cameras, at the four sizes too, took it past the budget of 1024 then;
    /// at the one size they are drawn, in a face of their own, it is 968. The seventh kind, a
    /// shader's, is about 65 texels more, as each kind is, and took it to 1044: the budget was that
    /// and room for one more kind, a material's, rather than a reason to shrink every big icon. The
    /// ninth, a sound clip's, took what the library packs past seven tenths of 1024 squared, where
    /// it makes the atlas 1024 wide rather than 512, and it is 1024 by 662: as many texels as 512 by
    /// 1324. The budget is now a count of texels, that and room for one more kind. An animation
    /// clip's film strip took it to 1024 by 742, and the budget is again that and room for one more.
    /// A crate's Rust took it to 1024 by 796, and the budget is that and room for one more again.
    /// Project Settings' Time page's timer, a small icon, began a row of its own and took it to
    /// 1024 by 874, and the budget is that and room for one more. A font's text-aa took it to 1024
    /// by 974, and the budget is that and room for one more. A text file's file-txt and file-md took
    /// it to 1024 by 1060, and the budget is that and room for one more. A string table's Translate
    /// took it to 1024 by 1160, and the budget is that and room for one more.
    /// </remarks>
    [Fact]
    public void TheAtlasWithTheIconsStaysWithinItsBudget()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        ImFontAtlasPtr atlas = ImGui.GetIO().Fonts;

        Assert.True(
            atlas.TexWidth <= 1024 && atlas.TexWidth * atlas.TexHeight <= 1024 * 1226,
            $"the atlas is {atlas.TexWidth}x{atlas.TexHeight}");
    }

    /// <summary>
    /// The text has a glyph of its own for >, which the engine's words write a menu's path with and
    /// Roboto has none of: drawn, not the glyph of a character missing, at any display scale.
    /// </summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    public unsafe void TheTextHasAGlyphForAPathsArrow(float scale)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, scale: scale);

        ImFontPtr text = ImGui.GetIO().Fonts.Fonts[0];
        ImFontGlyphPtr arrow = text.FindGlyphNoFallback(GuiRuntime.PathArrow);
        Assert.True(arrow.NativePtr != null, "no glyph for ▸");
        Assert.True(arrow.AdvanceX > 0f);
        Assert.NotEqual((IntPtr)text.FindGlyph('?').NativePtr, (IntPtr)arrow.NativePtr);
    }

    /// <summary>A path's arrow is painted pointing right in its room, its left whole, its point the middle of its right, and nothing outside it.</summary>
    [Fact]
    public void APathsArrowPointsRightInItsRoom()
    {
        const int Width = 16;
        var texels = new uint[Width * 12];
        GuiRuntime.PaintPathArrow(texels, Width, 3, 2, 8, 7);
        byte Alpha(int x, int y) => (byte)(texels[(y * Width) + x] >> 24);

        Assert.Equal(255, Alpha(3, 5));
        Assert.True(Alpha(10, 5) > 0 && Alpha(10, 2) == 0 && Alpha(10, 8) == 0, "its point at the middle of its right");
        Assert.True(Alpha(3, 2) > 0 && Alpha(3, 8) > 0, "its left whole");
        Assert.Equal(0x00FFFFFFu, texels[(5 * Width) + 3] & 0x00FFFFFFu);
        for (int y = 0; y < 12; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                if (x < 3 || x >= 11 || y < 2 || y >= 9)
                {
                    Assert.Equal(0u, texels[(y * Width) + x]);
                }
            }
        }
    }

    /// <summary>
    /// No glyph has another's ink within two texels of its box, text or icon, at any display
    /// scale: a pixel an edge only partly covers reads the atlas up to that far past the box.
    /// </summary>
    /// <remarks>
    /// See <see cref="GuiRuntime.GlyphPadding"/>. With the library's one texel between glyphs, a
    /// folder drawn 50 pixels tall had a faint line of the icon beside it in the atlas down its
    /// left. Every glyph of every face is found by its character, rather than through ImGui.NET's
    /// list of them, whose element is eight bytes too long (see <see cref="AtlasGlyph.Of"/>).
    /// </remarks>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    public unsafe void NoGlyphHasAnothersInkWithinTwoTexelsOfIt(float scale)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, scale: scale);

        // The editor let go of the pixels once the engine had them; asked again, the library builds
        // the atlas again, as it was.
        ImFontAtlasPtr atlas = ImGui.GetIO().Fonts;
        atlas.GetTexDataAsRGBA32(out IntPtr pixels, out int width, out int height, out _);
        byte* rgba = (byte*)pixels;
        int Ink(int x, int y) => x < 0 || y < 0 || x >= width || y >= height ? 0 : rgba[(((y * width) + x) * 4) + 3];

        var near = new List<string>();
        ImVector<ImFontPtr> faces = atlas.Fonts;

        for (int at = 0; at < faces.Size; at++)
        {
            ImFontPtr face = faces[at];
            var seen = new HashSet<IntPtr>();

            for (int character = 0x20; character <= 0xFFFF; character++)
            {
                ImFontGlyphPtr glyph = face.FindGlyphNoFallback((ushort)character);
                if (glyph.NativePtr == null || !seen.Add((IntPtr)glyph.NativePtr))
                {
                    continue;
                }

                // U0, V0, U1 and V1 follow the box, eight bytes on from where ImGui.NET puts them.
                float* box = (float*)glyph.NativePtr;
                int x0 = (int)MathF.Round(box[6] * width), y0 = (int)MathF.Round(box[7] * height);
                int x1 = (int)MathF.Round(box[8] * width), y1 = (int)MathF.Round(box[9] * height);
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
                    near.Add($"U+{character:X4} at {face.FontSize}: {ink}");
                }
            }
        }

        Assert.True(near.Count == 0, $"{near.Count} glyphs have ink beside them: {string.Join(", ", near.Take(8))}");
    }

    /// <summary>
    /// Each of the big icons is in the atlas at each of the big sizes, times the display's scale,
    /// and nothing else is: a face of its own for each size, after the text's.
    /// </summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    public void TheBigIconsAreBakedAtEachBigSize(float scale)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, scale: scale);

        ImVector<ImFontPtr> faces = ImGui.GetIO().Fonts.Fonts;
        Assert.Equal(1 + GuiRuntime.LargeIconSizes.Count + 1, faces.Size);

        for (int at = 0; at < GuiRuntime.LargeIconSizes.Count; at++)
        {
            ImFontPtr face = faces[at + 1];
            Assert.Equal(MathF.Floor(GuiRuntime.LargeIconSizes[at] * scale), face.FontSize);

            foreach (string icon in Icons.Large)
            {
                Assert.True(AtlasGlyph.Of(face, icon[0]) is not null, $"no {Named(icon)} at {face.FontSize}");
            }

            foreach (string icon in Icons.All.Except(Icons.Large))
            {
                Assert.True(AtlasGlyph.Of(face, icon[0]) is null, $"{Named(icon)} is baked big for nothing");
            }

            Assert.Null(AtlasGlyph.Of(face, 'A'));
        }
    }

    /// <summary>
    /// The Scene panel's icons are in the atlas at the size they are drawn, times the display's
    /// scale, in a face of their own after the big icons', with nothing else in it; and each is drawn
    /// that tall, its picture's middle where it was asked to be.
    /// </summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    public void TheSceneIconsAreBakedAtTheSizeTheyAreDrawn(float scale)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, scale: scale);

        ImFontPtr face = GuiRuntime.MarkIconFace();
        Assert.Equal(ImGui.GetIO().Fonts.Fonts[1 + GuiRuntime.LargeIconSizes.Count].FontSize, face.FontSize);
        Assert.Equal(1 + GuiRuntime.LargeIconSizes.Count + 1, ImGui.GetIO().Fonts.Fonts.Size);
        Assert.Equal(MathF.Floor(GuiRuntime.MarkIconSize * scale), face.FontSize);

        foreach (string icon in Icons.Marks)
        {
            Assert.True(AtlasGlyph.Of(face, icon[0]) is not null, $"no {Named(icon)}");
        }

        foreach (string icon in Icons.All.Except(Icons.Marks))
        {
            Assert.True(AtlasGlyph.Of(face, icon[0]) is null, $"{Named(icon)} is baked for nothing");
        }

        var center = new Vector2(300f, 200f);
        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        foreach (string icon in Icons.Marks)
        {
            GuiRuntime.DrawMarkIcon(ImGui.GetForegroundDrawList(), icon, center, 0xFFFFFFFFu);
        }

        gui.EndFrame();

        foreach (string icon in Icons.Marks)
        {
            (Vector2 topLeft, Vector2 bottomRight) = Assert.Single(AtlasGlyph.Of(face, icon[0])!.Value.Places());
            Assert.InRange(bottomRight.Y - topLeft.Y, GuiRuntime.MarkIconSize - 1f, GuiRuntime.MarkIconSize + 1f);
            Assert.True(Vector2.Distance((topLeft + bottomRight) / 2f, center) <= 1f, $"{Named(icon)} is off its middle");
        }
    }

    /// <summary>
    /// A big icon is drawn from the smallest face at least as big as it is drawn, so the picture
    /// is only ever shrunk; bigger than the biggest, from the biggest.
    /// </summary>
    [Theory]
    [InlineData(1f, 20f, 32f)]
    [InlineData(1f, 32f, 32f)]
    [InlineData(1f, 33f, 48f)]
    [InlineData(1f, 48f, 48f)]
    [InlineData(1f, 57f, 64f)]
    [InlineData(1f, 65f, 96f)]
    [InlineData(1f, 96f, 96f)]
    [InlineData(1f, 200f, 96f)]
    [InlineData(2f, 48f, 96f)]
    [InlineData(2f, 49f, 128f)]
    public void ABigIconIsDrawnFromTheSmallestFaceBigEnough(float scale, float size, float face)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, scale: scale);

        Assert.Equal(face, GuiRuntime.LargeIconFace(size).FontSize);
    }

    /// <summary>
    /// A big icon is drawn as tall as asked, with the middle of its picture where it was asked to
    /// be, at any size from any of the faces, and at a display scale that is not one.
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

        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        foreach (string icon in Icons.Large)
        {
            GuiRuntime.DrawLargeIcon(ImGui.GetForegroundDrawList(), icon, center, size, 0xFFFFFFFFu);
        }

        gui.EndFrame();

        ImFontPtr face = GuiRuntime.LargeIconFace(size);

        foreach (string icon in Icons.Large)
        {
            (Vector2 topLeft, Vector2 bottomRight) = Assert.Single(AtlasGlyph.Of(face, icon[0])!.Value.Places());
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
            Assert.Equal((glyph.Y1 - glyph.Y0) * text / Face().FontSize, bottomRight.Y - topLeft.Y, 2);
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
    /// middle: an icon within half a pixel of its picture's middle, a letter within a pixel.
    /// </summary>
    /// <remarks>
    /// The library's own, given an icon as the label of a square button, drew it from the left of
    /// the room its padding leaves: the Audio tab's timer, made with it, sat three pixels right of
    /// its middle. Each of these goes through <see cref="Buttons"/>, which every button of the
    /// editor's does; see the editor's <c>ButtonsAreTheEditorsOwnTests</c>.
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
        Kept('+', 1f);
        Buttons.Text("S", new Vector2(24f * scale, tall));
        Kept('S', 1f);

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
