using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// Lines of the caller's own are kept in the layout file, beside the arrangement, and read back.
/// </summary>
/// <remarks>
/// For what the layout includes and Dear ImGui does not keep - which panels are closed. Through a
/// real file, because the file is the claim: the library writes it on its own schedule and reads
/// it once, and the section has to be in it both times.
/// </remarks>
[Collection(GuiCollection.Name)]
public sealed class LayoutSectionTests : IDisposable
{
    private readonly string _folder =
        Path.Combine(Path.GetTempPath(), "abyss-layout-" + Guid.NewGuid().ToString("N"));

    private string LayoutFile => Path.Combine(_folder, "layout.ini");

    private static string FontPath =>
        Path.Combine(
            AppContext.BaseDirectory,
            "assets",
            "fonts",
            "Roboto",
            "Roboto-VariableFont_wdth,wght.ttf");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private static World Painting()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        world.EnablePainting();
        return world;
    }

    private GuiRuntime Start(World world, params LayoutSection[] sections) =>
        GuiRuntime.Create(world, new GuiOptions
        {
            FontPath = FontPath,
            FontSize = 16f,
            LayoutPath = LayoutFile,
            LayoutSections = sections,
        });

    private static void Frame(GuiRuntime gui)
    {
        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        ImGui.Begin("Somewhere");
        ImGui.End();
        gui.EndFrame();
    }

    /// <summary>A section's lines are in the file after the interface closes, and come back.</summary>
    [Fact]
    public void ASectionIsKeptInTheFileAndReadBack()
    {
        string[] kept = ["Closed=Hierarchy,Project", "Width=3"];

        using (World world = Painting())
        using (GuiRuntime gui = Start(world, new LayoutSection("Panels", () => kept, _ => { })))
        {
            Frame(gui);
        }

        string text = File.ReadAllText(LayoutFile).ReplaceLineEndings("\n");
        Assert.Contains("[Abyss][Panels]\nClosed=Hierarchy,Project\nWidth=3\n", text);
        Assert.Contains("[Window][Somewhere]", text);

        IReadOnlyList<string>? read = null;

        using (World world = Painting())
        using (Start(world, new LayoutSection("Panels", () => [], lines => read = lines)))
        {
        }

        Assert.Equal(kept, read);
    }

    /// <summary>
    /// A file written before the section existed reads as no lines at all, rather than not at all.
    /// </summary>
    /// <remarks>
    /// Which is what lets a caller treat "nothing kept" and "an old file" the same way: every
    /// panel open, say.
    /// </remarks>
    [Fact]
    public void AFileWithoutTheSectionReadsAsNothing()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(LayoutFile, "[Window][Somewhere]\nPos=10,10\nSize=100,100\n\n");

        IReadOnlyList<string>? read = null;

        using World world = Painting();
        using GuiRuntime gui = Start(world, new LayoutSection("Panels", () => [], lines => read = lines));

        Assert.NotNull(read);
        Assert.Empty(read);
    }

    /// <summary>
    /// A line the file cannot hold is refused, from the frame after the library tried to save it.
    /// </summary>
    /// <remarks>
    /// A line starting with a square bracket would be read back as a section of its own, and a line
    /// break would split one line into two. The library is in the middle of writing when it asks,
    /// so the failure cannot be thrown there; it surfaces from the next frame instead of never.
    /// </remarks>
    [Fact]
    public void ALineTheFileCannotHoldIsRefused()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, new LayoutSection("Panels", () => ["[Window][Oops]"], _ => { }));

        Frame(gui);
        ImGui.SaveIniSettingsToMemory();

        Assert.Throws<InvalidOperationException>(() => Frame(gui));
    }

    /// <summary>A name the file's own brackets would break is refused at once.</summary>
    [Fact]
    public void ANameWithBracketsIsRefused()
    {
        Assert.Throws<ArgumentException>(() => new LayoutSection("Pan]els", () => [], _ => { }));
    }
}
