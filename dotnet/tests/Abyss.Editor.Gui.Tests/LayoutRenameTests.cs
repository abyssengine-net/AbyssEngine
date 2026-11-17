using System.Numerics;
using Abyss.Core;
using ImGuiNET;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// A window renamed since a layout was saved keeps what the layout says about it.
/// </summary>
/// <remarks>
/// Through a real file, as <see cref="LayoutSectionTests"/> is, and with the window renamed the
/// way the editor's panels were when their tabs were given icons: a new name drawn, and after
/// <c>###</c> the old one. Which tab is in front of a dock is the editor's to show, with its own
/// docks; see its panels' tests.
/// </remarks>
[Collection(GuiCollection.Name)]
public sealed class LayoutRenameTests : IDisposable
{
    private const string Then = "Somewhere";

    private const string Now = Icons.Folder + " Somewhere###Somewhere";

    private readonly string _folder =
        Path.Combine(Path.GetTempPath(), "abyss-layout-" + Guid.NewGuid().ToString("N"));

    private string LayoutFile => Path.Combine(_folder, "layout.ini");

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

    private GuiRuntime Start(World world, bool renamed = true, params LayoutSection[] sections) =>
        GuiRuntime.Create(world, new GuiOptions
        {
            FontPath = Path.Combine(AppContext.BaseDirectory, "assets", "fonts", "Roboto", "Roboto-VariableFont_wdth,wght.ttf"),
            FontSize = 16f,
            LayoutPath = LayoutFile,
            RenamedWindows = renamed ? new Dictionary<string, string> { [Then] = Now, ["Logs"] = Icons.Scroll + " Logs###Logs" } : null,
            LayoutSections = sections,
        });

    /// <summary>Draws the window by its name now, and says where it was.</summary>
    private static (Vector2 Corner, Vector2 Size) Frame(GuiRuntime gui)
    {
        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        ImGui.Begin(Now);
        (Vector2, Vector2) place = (ImGui.GetWindowPos(), ImGui.GetWindowSize());
        ImGui.End();
        gui.EndFrame();
        return place;
    }

    private void Write(string ini)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(LayoutFile, ini);
    }

    /// <summary>
    /// A window saved under its old name is where the file says, and is saved under its new one.
    /// </summary>
    /// <remarks>
    /// Written with the line ends Dear ImGui writes on Windows, which opens the file as text.
    /// Without the rename the window has no settings and the library puts it at its own default
    /// corner, 60 by 60.
    /// </remarks>
    [Fact]
    public void AWindowSavedUnderItsOldNameIsWhereItWas()
    {
        Write("[Window][Somewhere]\r\nPos=210,140\r\nSize=330,220\r\nCollapsed=0\r\n\r\n");

        using (World world = Painting())
        using (GuiRuntime gui = Start(world))
        {
            Assert.Equal((new Vector2(210f, 140f), new Vector2(330f, 220f)), Frame(gui));
        }

        string saved = File.ReadAllText(LayoutFile);
        Assert.Contains("[Window][###Somewhere]", saved, StringComparison.Ordinal);
        Assert.DoesNotContain("[Window][Somewhere]", saved, StringComparison.Ordinal);
    }

    /// <summary>Without the rename, the same file is lost on the window, as it was before there was one.</summary>
    [Fact]
    public void WithoutTheRenameTheWindowIsNew()
    {
        Write("[Window][Somewhere]\r\nPos=210,140\r\nSize=330,220\r\nCollapsed=0\r\n\r\n");

        using World world = Painting();
        using GuiRuntime gui = Start(world, renamed: false);

        Assert.NotEqual(new Vector2(210f, 140f), Frame(gui).Corner);
    }

    /// <summary>
    /// A file saved since the rename is read as it is, even with the old name still in it.
    /// </summary>
    /// <remarks>
    /// The library keeps a window it did not see this time in the file, so a file saved by this
    /// version can hold both; what is under the new name is the newer. The old one is last, where
    /// read as the new one it would win, since the library lets a later section over an earlier
    /// one of the same window (<c>imgui.cpp:15386-15388</c> at <c>v1.91.6-docking</c>).
    /// </remarks>
    [Fact]
    public void AFileSavedSinceTheRenameIsReadAsItIs()
    {
        Write(
            "[Window][###Somewhere]\nPos=420,300\nSize=250,160\nCollapsed=0\n\n" +
            "[Window][Somewhere]\nPos=210,140\nSize=330,220\nCollapsed=0\n\n");

        using World world = Painting();
        using GuiRuntime gui = Start(world);

        Assert.Equal((new Vector2(420f, 300f), new Vector2(250f, 160f)), Frame(gui));
    }

    /// <summary>
    /// Only the dock tree's tabs are renamed: a line of the caller's own that reads like one is
    /// kept as it was written.
    /// </summary>
    /// <remarks>
    /// 0xD7907EC4 is the identity of the Logs panel's tab before it had an icon, as the dock it was
    /// in front of named it in a file the editor wrote then.
    /// </remarks>
    [Fact]
    public void ACallersOwnLinesAreKeptAsWritten()
    {
        Write(
            "[Window][Logs]\nPos=10,10\nSize=100,100\nCollapsed=0\n\n" +
            "[Abyss][Panels]\nSelected=0xD7907EC4\n\n");

        IReadOnlyList<string>? read = null;

        using World world = Painting();
        using GuiRuntime gui = Start(world, renamed: true, new LayoutSection("Panels", () => [], lines => read = lines));

        Assert.Equal(["Selected=0xD7907EC4"], read);
    }
}
