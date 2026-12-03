using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The Project panel: folders and their tree, icons and their size, files dragged in and onto
/// folders, named, deleted, made from the plus button and the right-click menu, and the keys,
/// duplicating, picking several and rectangles, scripts and the top folders.
/// </summary>
public sealed partial class PanelsTests
{
    private sealed class Folders : IDisposable
    {
        public Folders(params string[] files)
        {
            Home = Directory.CreateTempSubdirectory("abyss-project-").FullName;
            Root = Path.Combine(Home, "assets");
            Directory.CreateDirectory(Root);

            foreach (string file in files)
            {
                string full = Path.Combine(Root, file);
                if (file.EndsWith('/'))
                {
                    Directory.CreateDirectory(full);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, string.Empty);
            }
        }

        /// <summary>The folder the assets are in, and the scripts if there are any.</summary>
        public string Home { get; }

        /// <summary>The assets.</summary>
        public string Root { get; }

        /// <summary>Puts a script, or a folder ending in a slash, in <c>scripts</c> beside the assets.</summary>
        public void Script(string path)
        {
            string full = Path.Combine(Home, "scripts", path);
            Directory.CreateDirectory(path.EndsWith('/') ? full : Path.GetDirectoryName(full)!);
            if (!path.EndsWith('/'))
            {
                File.WriteAllText(full, string.Empty);
            }
        }

        public void Dispose()
        {
            try
            {
                // A repository's objects are read-only, as Git keeps them.
                foreach (string file in Directory.EnumerateFiles(Home, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        File.SetAttributes(file, FileAttributes.Normal);
                    }
                    catch (FileNotFoundException)
                    {
                        // An import still running renames its partial file as it finishes, in between.
                    }
                }

                Directory.Delete(Home, recursive: true);
            }
            catch (IOException)
            {
                // A test that cannot tidy up is not a test that failed.
            }
        }
    }

    /// <summary>The colors the last frame drew an icon big in, from whichever of the big faces.</summary>
    private static List<uint> BigDrawings(string icon)
    {
        var colors = new List<uint>();
        ImVector<ImFontPtr> faces = ImGui.GetIO().Fonts.Fonts;

        for (int at = 1; at < faces.Size; at++)
        {
            colors.AddRange(AtlasGlyph.Of(faces[at], icon[0])?.Drawings() ?? []);
        }

        return colors;
    }

    /// <summary>
    /// An item in the project browser is drawn as a big icon of what it is - a folder in amber, a
    /// file in the color of its name, faint when the engine cannot read it - and in a list, at the
    /// slider's left end, as a small one in the same colors. The tree's folders are amber too.
    /// </summary>
    [Fact]
    public void AnItemInTheProjectHasTheIconOfWhatItIs()
    {
        using var folder = new Folders("checker.png", "pyramid.gltf", "ring.scene", "notes.txt", "data.bin", "sounds/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        var panels = new Panels(editor);
        Settle(gui, panels);
        Assert.True(panels.IsShowing(Panels.Project));

        editor.Project.Scan(folder.Root);
        Settle(gui, panels);

        uint text = ImGui.GetColorU32(ImGuiCol.Text);
        uint amber = ImGui.GetColorU32(Panels.FolderColor);
        uint faint = ImGui.GetColorU32(Panels.FaintText);

        Assert.Equal([text], BigDrawings(Icons.Image));
        Assert.Equal([text], BigDrawings(Icons.Cube));
        Assert.Equal([text], BigDrawings(Icons.FilmSlate));
        Assert.Equal([faint], BigDrawings(Icons.FileDashed));
        Assert.Equal([text], BigDrawings(Icons.FileTxt));
        Assert.Equal([amber], BigDrawings(Icons.Folder));

        // The tree's two rows: the root, open, and the folder in it.
        Assert.Equal([amber, amber], Drawings(Icons.Folder));

        int cubes = Drawings(Icons.Cube).Count;
        editor.Project.IconSize = 0;
        Settle(gui, panels);

        Assert.Empty(BigDrawings(Icons.Image));
        Assert.Empty(BigDrawings(Icons.Folder));
        Assert.Equal([text], Drawings(Icons.Image));
        Assert.Equal(cubes + 1, Drawings(Icons.Cube).Count);
        Assert.Equal([text], Drawings(Icons.FilmSlate));
        Assert.Equal([faint], Drawings(Icons.FileDashed));
        Assert.Equal([text], Drawings(Icons.FileTxt));
        Assert.Equal([amber, amber, amber], Drawings(Icons.Folder));
    }

    /// <summary>The Project panel's corner and size, once it has been drawn.</summary>
    private static (Vector2 Corner, Vector2 Size) ProjectPlace(Panels panels) => Assert.NotNull(panels.PlaceOf(Panels.Project));

    /// <summary>
    /// A click on a folder in the tree shows what is in it, and the path along the top has a
    /// button for each folder down to it that goes back.
    /// </summary>
    /// <remarks>
    /// Found by clicking down the tree's side of the panel until what is shown changes: the first
    /// row below the root is the first folder in it.
    /// </remarks>
    [Fact]
    public void AClickInTheTreeShowsTheFolder()
    {
        using var folder = new Folders("models/pyramid.gltf", "textures/checker.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        var panels = new Panels(editor);
        editor.Project.Scan(folder.Root);
        Settle(gui, panels);

        ProjectViewModel project = editor.Project;
        (Vector2 corner, Vector2 size) = ProjectPlace(panels);

        for (float y = corner.Y + 30f; y < corner.Y + size.Y - 10f && project.Open == project.Tops[0]; y += 3f)
        {
            Click(gui, panels, corner.X + 60f, y);
        }

        Assert.Equal("models", project.Open.Name);
        Assert.Equal(["pyramid.gltf"], project.Contents.Select(item => item.Name));

        // Back up by the path's first button, the root's, just past the + button at the start of
        // the top line.
        (Vector2 make, Vector2 makeEnd) = Assert.NotNull(panels.PlaceOfProjectItem("make"));
        Click(gui, panels, makeEnd.X + 12f, MathF.Floor((make.Y + makeEnd.Y) / 2f));

        Assert.Same(project.Tops[0], project.Open);
    }

    /// <summary>
    /// A click on an icon picks it; a double-click on a folder's opens it.
    /// </summary>
    [Fact]
    public void ADoubleClickOnAFolderOpensIt()
    {
        using var folder = new Folders("models/pyramid.gltf", "notes.txt");
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        var panels = new Panels(editor);
        editor.Project.Scan(folder.Root);
        Settle(gui, panels);

        ProjectViewModel project = editor.Project;
        (Vector2 corner, Vector2 size) = ProjectPlace(panels);

        // The middle of the first tile across: past the tree and the bar beside it.
        float x = corner.X + ImGui.GetStyle().WindowPadding.X + panels.TreeWidth + 40f;
        float y = corner.Y + 30f;

        for (; y < corner.Y + size.Y - 10f && project.Picked is not FolderViewModel; y += 4f)
        {
            Click(gui, panels, x, y);
        }

        Assert.Equal("models", Assert.IsType<FolderViewModel>(project.Picked).Name);
        Assert.Same(project.Tops[0], project.Open);

        // Long enough that the clicks of the search are not counted with the two that follow:
        // the library counts a click as the next of a run while it comes within its double-click
        // time of the last, and the run above is a click every four frames.
        y -= 4f;
        for (int frame = 0; frame < 30; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(x, y));
        }

        Frame(gui, panels, GuiInputProbe.At(x, y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(x, y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Frame(gui, panels, GuiInputProbe.At(x, y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(x, y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);

        Assert.Equal("models", project.Open.Name);
        Assert.Null(project.Picked);
    }

    /// <summary>
    /// The bar between the tree and the icons is dragged to make the tree wider, and how wide it
    /// is and how big the icons are are kept with the layout.
    /// </summary>
    [Fact]
    public void TheTreeWidthAndTheIconSizeAreKept()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            EditorViewModel editor = Editor();
            var first = new Panels(editor);

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, first))
            {
                Settle(gui, first);
                (Vector2 corner, Vector2 size) = ProjectPlace(first);
                float y = corner.Y + (size.Y * 0.7f);
                float x = corner.X + ImGui.GetStyle().WindowPadding.X + Panels.DefaultTreeWidth - 6f;

                for (; x < corner.X + Panels.DefaultTreeWidth + 30f && gui.Cursor != CursorShape.ResizeEW; x += 1f)
                {
                    Frame(gui, first, GuiInputProbe.At(x, y));
                    Frame(gui, first, GuiInputProbe.At(x, y));
                }

                Assert.Equal(CursorShape.ResizeEW, gui.Cursor);

                Frame(gui, first, GuiInputProbe.At(x, y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
                Frame(gui, first, GuiInputProbe.At(x + 60f, y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
                Frame(gui, first, GuiInputProbe.At(x + 60f, y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
                Frame(gui, first, GuiInputProbe.At(x + 60f, y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
                Settle(gui, first);

                Assert.InRange(first.TreeWidth, Panels.DefaultTreeWidth + 50f, Panels.DefaultTreeWidth + 70f);
                editor.Project.IconSize = 60;
            }

            string[] kept = File.ReadAllLines(file);
            Assert.Single(kept, line => line == "ProjectTree=" + first.TreeWidth.ToString("0", System.Globalization.CultureInfo.InvariantCulture));
            Assert.Single(kept, line => line == "ProjectIcons=60");

            EditorViewModel again = Editor();
            var second = new Panels(again);

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, second))
            {
                Assert.Equal(first.TreeWidth, second.TreeWidth);
                Assert.Equal(60, again.Project.IconSize);
            }
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
    /// <summary>
    /// A file dragged in from the desktop brings the Project panel forward from behind Logs, lit to
    /// say where it will go; taken away, the panel stays in front and says nothing more.
    /// </summary>
    [Fact]
    public void AFileDraggedInBringsTheProjectPanelForward()
    {
        using var folder = new Folders("textures/wall.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        editor.Project.Scan(folder.Root);
        Panels panels = ShowingLogs(gui, editor);
        Assert.False(panels.IsShowing(Panels.Project));
        Assert.False(panels.DropShown);

        editor.Project.Take([new FileDrop(FileDropKind.Hovered, @"C:\desktop\rock.png")]);
        Settle(gui, panels);

        Assert.True(panels.IsShowing(Panels.Project));
        Assert.True(panels.DropShown);

        editor.Project.Take([new FileDrop(FileDropKind.Canceled, string.Empty)]);
        Settle(gui, panels);

        Assert.True(panels.IsShowing(Panels.Project));
        Assert.False(panels.DropShown);
    }

    /// <summary>A closed Project panel is opened for a drag, as the Window menu would open it.</summary>
    [Fact]
    public void AFileDraggedInOpensAClosedProjectPanel()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        var panels = new Panels(editor);
        Settle(gui, panels);
        panels.Close(Panels.Project);
        Settle(gui, panels);
        Assert.False(panels.IsOpen(Panels.Project));

        editor.Project.Take([new FileDrop(FileDropKind.Hovered, "/home/ann/rock.png")]);
        Settle(gui, panels);

        Assert.True(panels.IsOpen(Panels.Project) && panels.IsShowing(Panels.Project));
        Assert.True(panels.DropShown);
    }

    /// <summary>
    /// The Project panel showing a project of the files named, each given its identity, and its
    /// scripts if it has any, with a trash that deletes and remembers what it was given, in order.
    /// </summary>
    private static (EditorViewModel Editor, Panels Panels) Browsing(GuiRuntime gui, Folders folder, List<string> trashed)
    {
        EditorViewModel editor = Editor();
        editor.Project.PutInTrash = path =>
        {
            trashed.Add(path);
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
            else
            {
                File.Delete(path);
            }
        };

        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor);
        Settle(gui, panels);
        return (editor, panels);
    }

    /// <summary>The middle of something of the Project panel, as it was last drawn; see <see cref="Panels.PlaceOfProjectItem"/>.</summary>
    private static Vector2 Middle(Panels panels, string key)
    {
        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfProjectItem(key));
        return new Vector2(MathF.Floor((min.X + max.X) / 2f), MathF.Floor((min.Y + max.Y) / 2f));
    }

    /// <summary>Presses at one point, moves to another a tenth of the way a frame with the button held, and lets go there.</summary>
    /// <remarks>
    /// Half a second of rest first, so a press where the last drag began is not the second click
    /// of a double-click, which the library counts within its double-click time.
    /// </remarks>
    private static void DragTo(GuiRuntime gui, Panels panels, Vector2 from, Vector2 to)
    {
        for (int frame = 0; frame < 30; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(from.X, from.Y));
        }

        Frame(gui, panels, GuiInputProbe.At(from.X, from.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));

        for (int step = 1; step <= 10; step++)
        {
            Vector2 at = Vector2.Lerp(from, to, step / 10f);
            Frame(gui, panels, GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        Frame(gui, panels, GuiInputProbe.At(to.X, to.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
    }

    /// <summary>Presses and lets go of the right button at a point: a right-click, which opens a menu.</summary>
    private static void RightClick(GuiRuntime gui, Panels panels, Vector2 at)
    {
        Frame(gui, panels, GuiInputProbe.At(at.X, at.Y));
        Frame(gui, panels, GuiInputProbe.At(at.X, at.Y, MouseButtons.Right, MouseButtons.Right, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(at.X, at.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Right));
        Settle(gui, panels);
    }

    /// <summary>Clicks the middle of something of the Project panel, and lets the frames after it settle.</summary>
    private static void ClickOn(GuiRuntime gui, Panels panels, string key)
    {
        Vector2 at = Middle(panels, key);
        Click(gui, panels, at.X, at.Y);
        Settle(gui, panels);
    }

    /// <summary>Types text into whatever has the keyboard, in one frame, and lets it settle.</summary>
    private static void Type(GuiRuntime gui, Panels panels, string text)
    {
        uint[] typed = [.. text.Select(letter => (uint)letter)];
        gui.BeginFrame(1f / 60f, Width, Height, default, typed);
        panels.Draw(false);
        gui.EndFrame();
        Settle(gui, panels);
    }

    /// <summary>
    /// A name box of the Project panel that never had the keyboard - begun as a file was being
    /// dragged, which the library gives no keyboard during - is closed by a click elsewhere all the
    /// same, as the hierarchy's is.
    /// </summary>
    [Fact]
    public void AProjectNameBoxWithoutTheKeyboardIsClosedByAClickElsewhere()
    {
        using var folder = new Folders("notes.txt", "rock.png", "textures/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        ProjectViewModel project = editor.Project;

        Vector2 notes = Middle(panels, "assets/notes.txt");
        for (int frame = 0; frame < 30; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(notes.X, notes.Y));
        }

        Frame(gui, panels, GuiInputProbe.At(notes.X, notes.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        for (int step = 1; step <= 8; step++)
        {
            Frame(gui, panels, GuiInputProbe.At(notes.X + (step * 3f), notes.Y + (step * 3f), MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        project.BeginRename(project.Contents.Single(item => item.Name == "rock.png"));
        Frame(gui, panels, GuiInputProbe.At(notes.X + 24f, notes.Y + 24f, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(notes.X, notes.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Assert.Equal("rock.png", project.Renaming?.Name);
        Assert.False(ImGui.GetIO().WantTextInput, "the box is shown, but never had the keyboard");

        ClickOn(gui, panels, "assets/textures");
        Assert.Null(project.Renaming);
    }

    /// <summary>
    /// A file dragged onto a folder's icon moves into it, sidecar and all, and stays picked there;
    /// a folder can be dragged onto a folder in the tree, and nothing can be let go of where it
    /// already is.
    /// </summary>
    [Fact]
    public void AFileDraggedOntoAFolderMovesIntoIt()
    {
        using var folder = new Folders("notes.txt", "textures/", "models/pyramid.gltf");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);

        DragTo(gui, panels, Middle(panels, "assets/notes.txt"), Middle(panels, "assets/textures"));

        Assert.True(File.Exists(Path.Combine(folder.Root, "textures", "notes.txt")));
        Assert.True(File.Exists(Path.Combine(folder.Root, "textures", "notes.txt" + AssetDatabase.Sidecar)));
        Assert.False(File.Exists(Path.Combine(folder.Root, "notes.txt")));
        Assert.Equal("assets/textures/notes.txt", editor.Project.Picked?.Path);

        DragTo(gui, panels, Middle(panels, "assets/models"), Middle(panels, "tree:assets/textures"));
        Assert.True(File.Exists(Path.Combine(folder.Root, "textures", "models", "pyramid.gltf")));

        DragTo(gui, panels, Middle(panels, "assets/textures"), Middle(panels, "tree:assets/textures"));
        Assert.True(Directory.Exists(Path.Combine(folder.Root, "textures")));
        Assert.Equal(["textures"], editor.Project.Contents.Select(item => item.Name));
    }

    /// <summary>
    /// F2 types a new name where the picked file's name is, with the name before its extension
    /// chosen, so typing replaces it; Enter gives it. Escape leaves the name as it was.
    /// </summary>
    [Fact]
    public void F2NamesThePickedFileWhereItsNameIs()
    {
        using var folder = new Folders("pyramid.gltf");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        ProjectViewModel project = editor.Project;

        ClickOn(gui, panels, "assets/pyramid.gltf");
        Keys(gui, panels, RenameKeys);

        Assert.Same(project.Picked, project.Renaming);
        Assert.True(ImGui.GetIO().WantTextInput);

        Type(gui, panels, "cone");
        Assert.Equal("cone", project.RenameText);

        Press(gui, panels, Key.Escape);
        Assert.Null(project.Renaming);
        Assert.True(File.Exists(Path.Combine(folder.Root, "pyramid.gltf")));

        Keys(gui, panels, RenameKeys);
        Type(gui, panels, "cone");
        Press(gui, panels, Key.Enter);

        Assert.Null(project.Renaming);
        Assert.False(ImGui.GetIO().WantTextInput);
        Assert.True(File.Exists(Path.Combine(folder.Root, "cone.gltf")));
        Assert.True(File.Exists(Path.Combine(folder.Root, "cone.gltf" + AssetDatabase.Sidecar)));
        Assert.Equal("assets/cone.gltf", project.Picked?.Path);
    }

    /// <summary>
    /// Delete asks first, over the panel; Cancel is no, and Enter is yes, which puts the file and
    /// its sidecar in the trash.
    /// </summary>
    [Fact]
    public void DeleteAsksFirst()
    {
        using var folder = new Folders("notes.txt", "rock.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        List<string> trashed = [];
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, trashed);

        ClickOn(gui, panels, "assets/notes.txt");
        Keys(gui, panels, DeleteKeys);

        Assert.True(panels.DeleteShown);
        Assert.Equal("notes.txt", Assert.Single(editor.Project.Deleting).Name);

        ClickOn(gui, panels, "delete:no");
        Assert.False(panels.DeleteShown);
        Assert.Empty(editor.Project.Deleting);
        Assert.Empty(trashed);

        ClickOn(gui, panels, "assets/notes.txt");
        Keys(gui, panels, DeleteKeys);
        Press(gui, panels, Key.Enter);

        Assert.False(panels.DeleteShown);
        Assert.Equal(
            [Path.Combine(folder.Root, "notes.txt"), Path.Combine(folder.Root, "notes.txt" + AssetDatabase.Sidecar)],
            trashed);
        Assert.Equal(["rock.png"], editor.Project.Contents.Select(item => item.Name));
    }

    /// <summary>
    /// The + button's Folder makes a folder in the open one, with its name being typed where its
    /// name is.
    /// </summary>
    [Fact]
    public void ThePlusButtonMakesAFolderToName()
    {
        using var folder = new Folders("rock.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);

        ClickOn(gui, panels, "make");
        ClickOn(gui, panels, "menu:folder");

        Assert.True(Directory.Exists(Path.Combine(folder.Root, "New Folder")));
        Assert.Equal("New Folder", editor.Project.Renaming?.Name);
        Assert.True(ImGui.GetIO().WantTextInput);

        Type(gui, panels, "Stones");
        Press(gui, panels, Key.Enter);

        Assert.True(Directory.Exists(Path.Combine(folder.Root, "Stones")));
        Assert.Equal(["Stones", "rock.png"], editor.Project.Contents.Select(item => item.Name));
    }

    /// <summary>
    /// The + button's C# Script makes a script in the open folder of the scripts, holding
    /// what the editor writes for its name, with the name being typed without its <c>.cs</c>. In
    /// the assets it is there, grayed, and makes nothing.
    /// </summary>
    [Fact]
    public void ThePlusButtonMakesAScriptToNameInTheScripts()
    {
        using var folder = new Folders("rock.png");
        folder.Script("Program.cs");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        editor.Project.Scripts = new ScriptTemplate("scripts", (_, name) => $"struct {name} {{ }}\n");
        string scripts = Path.Combine(folder.Home, "scripts");

        ClickOn(gui, panels, "make");
        ClickOn(gui, panels, "menu:script");
        Assert.Empty(Directory.GetFiles(folder.Home, "NewScript*", SearchOption.AllDirectories));
        Assert.Null(editor.Project.Renaming);

        // A grayed item leaves the menu open, and a click anywhere else puts it away.
        Assert.NotNull(panels.PlaceOfProjectItem("menu:script"));
        ClickOn(gui, panels, "make");
        Assert.Null(panels.PlaceOfProjectItem("menu:script"));

        editor.Project.OpenFolder(editor.Project.Tops[1]);
        Settle(gui, panels);
        ClickOn(gui, panels, "make");
        ClickOn(gui, panels, "menu:script");

        Assert.Equal("struct NewScript { }\n", File.ReadAllText(Path.Combine(scripts, "NewScript.cs")));
        Assert.Equal("NewScript.cs", editor.Project.Renaming?.Name);
        Assert.True(ImGui.GetIO().WantTextInput);

        Type(gui, panels, "Health");
        Press(gui, panels, Key.Enter);

        Assert.True(File.Exists(Path.Combine(scripts, "Health.cs")));
        Assert.Equal(["Health.cs", "Program.cs"], editor.Project.Contents.Select(item => item.Name));
    }

    /// <summary>
    /// A right-click on a folder of the scripts in the tree opens it, and its Create offers a script,
    /// made in it; on a folder of the assets the script is grayed and makes nothing.
    /// </summary>
    [Fact]
    public void AFolderOfTheScriptsOffersAScript()
    {
        using var folder = new Folders("rock.png");
        folder.Script("components/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        editor.Project.Scripts = new ScriptTemplate("scripts", (_, name) => $"struct {name} {{ }}\n");
        editor.Project.OpenFolder(editor.Project.Tops[1]);
        Settle(gui, panels);

        RightClick(gui, panels, Middle(panels, "tree:assets"));
        Assert.Equal("assets", editor.Project.Open.Path);
        ClickOn(gui, panels, "menu:create");
        ClickOn(gui, panels, "menu:script");
        Assert.Empty(Directory.GetFiles(folder.Home, "NewScript*", SearchOption.AllDirectories));
        Press(gui, panels, Key.Escape);

        RightClick(gui, panels, Middle(panels, "tree:scripts/components"));
        Assert.Equal("scripts/components", editor.Project.Open.Path);
        ClickOn(gui, panels, "menu:create");
        ClickOn(gui, panels, "menu:script");

        Assert.True(File.Exists(Path.Combine(folder.Home, "scripts", "components", "NewScript.cs")));
        Assert.Equal("scripts/components", editor.Project.Open.Path);
        Assert.Equal("NewScript.cs", editor.Project.Renaming?.Name);
    }

    /// <summary>
    /// A right-click on a file picks it and offers Rename and Delete; on a folder in the tree it opens
    /// the folder, which the contents then do not show, so Rename types its name in the tree, and the
    /// folder stays open under its new name.
    /// </summary>
    [Fact]
    public void ARightClickOffersRenameAndDelete()
    {
        using var folder = new Folders("rock.png", "models/pyramid.gltf", "textures/wall.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        ProjectViewModel project = editor.Project;

        RightClick(gui, panels, Middle(panels, "assets/rock.png"));
        Assert.Equal("assets/rock.png", project.Picked?.Path);

        ClickOn(gui, panels, "menu:delete");
        Assert.Equal("rock.png", Assert.Single(project.Deleting).Name);
        ClickOn(gui, panels, "delete:no");

        project.OpenFolder(project.FolderAt("assets/textures")!);
        Settle(gui, panels);

        RightClick(gui, panels, Middle(panels, "tree:assets/models"));
        ClickOn(gui, panels, "menu:rename");

        Assert.Equal("models", project.Renaming?.Name);
        Assert.True(ImGui.GetIO().WantTextInput);

        Type(gui, panels, "meshes");
        Press(gui, panels, Key.Enter);

        Assert.True(File.Exists(Path.Combine(folder.Root, "meshes", "pyramid.gltf")));
        Assert.Equal("assets/meshes", project.Open.Path);
    }

    /// <summary>
    /// A right-click on a file, on a folder in the tree or on nothing offers to show it in the
    /// platform's file manager, which is asked for by its whole path: the open folder's on nothing.
    /// </summary>
    [Fact]
    public void ARightClickShowsAFileOrAFolderOnTheDisk()
    {
        using var folder = new Folders("rock.png", "models/pyramid.gltf", "textures/wall.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        List<string> shown = [];
        editor.Project.RevealRequested += shown.Add;

        RightClick(gui, panels, Middle(panels, "assets/rock.png"));
        ClickOn(gui, panels, "menu:reveal");

        (Vector2 _, Vector2 tileEnd) = Assert.NotNull(panels.PlaceOfProjectItem("assets/rock.png"));
        (Vector2 corner, Vector2 room) = ProjectPlace(panels);
        Vector2 nothing = Middle(panels, "assets/rock.png") with { X = tileEnd.X + 30f };
        Assert.True(nothing.X < corner.X + room.X - 30f, "no room beside the icons");
        RightClick(gui, panels, nothing);
        ClickOn(gui, panels, "menu:reveal");

        RightClick(gui, panels, Middle(panels, "tree:assets/models"));
        ClickOn(gui, panels, "menu:reveal");

        Assert.Equal(
            [Path.Combine(folder.Root, "rock.png"), folder.Root, Path.Combine(folder.Root, "models")],
            shown);
    }

    /// <summary>
    /// A right-click on a file or on a folder in the tree copies its whole path on the disk, or its
    /// path from the project's folder; with several files picked, each, a line each.
    /// </summary>
    [Fact]
    public void ARightClickCopiesAFilesPath()
    {
        using var folder = new Folders("rock.png", "stone.png", "models/pyramid.gltf");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);

        RightClick(gui, panels, Middle(panels, "assets/rock.png"));
        ClickOn(gui, panels, "menu:copy-path");
        Assert.Equal(Path.Combine(folder.Root, "rock.png"), gui.Clipboard.Text);
        RightClick(gui, panels, Middle(panels, "assets/rock.png"));
        ClickOn(gui, panels, "menu:copy-relative-path");
        Assert.Equal("assets/rock.png", gui.Clipboard.Text);

        ProjectViewModel project = editor.Project;
        project.Press(project.Contents.Single(item => item.Path == "assets/rock.png"));
        project.Press(project.Contents.Single(item => item.Path == "assets/stone.png"), toggle: true);
        RightClick(gui, panels, Middle(panels, "assets/stone.png"));
        ClickOn(gui, panels, "menu:copy-relative-path");
        Assert.Equal($"assets/rock.png{Environment.NewLine}assets/stone.png", gui.Clipboard.Text);

        RightClick(gui, panels, Middle(panels, "tree:assets/models"));
        ClickOn(gui, panels, "menu:copy-path");
        Assert.Equal(Path.Combine(folder.Root, "models"), gui.Clipboard.Text);
        RightClick(gui, panels, Middle(panels, "tree:assets/models"));
        ClickOn(gui, panels, "menu:copy-relative-path");
        Assert.Equal("assets/models", gui.Clipboard.Text);
    }

    /// <summary>
    /// The + button's Material makes a material anywhere in the assets, white, with its name being
    /// typed, and shows it as a sky-blue sphere; in the shaders it is grayed and makes nothing.
    /// </summary>
    [Fact]
    public void ThePlusButtonMakesAMaterialInTheAssets()
    {
        using var folder = new Folders("rock.png");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(folder.Home, "shaders")).FullName, "glow.wgsl"), "// glow");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts", "shaders"]);
        editor.Project.ShadersFolder = "shaders";

        editor.Project.OpenFolder(editor.Project.FolderAt("shaders")!);
        Settle(gui, panels);
        ClickOn(gui, panels, "make");
        ClickOn(gui, panels, "menu:material");
        Assert.Empty(Directory.GetFiles(folder.Home, "NewMaterial*", SearchOption.AllDirectories));
        ClickOn(gui, panels, "make");

        editor.Project.OpenFolder(editor.Project.Tops[0]);
        Settle(gui, panels);
        ClickOn(gui, panels, "make");
        ClickOn(gui, panels, "menu:material");

        Assert.Equal(MaterialFiles.New, File.ReadAllText(Path.Combine(folder.Root, "NewMaterial.mat")));
        Assert.Equal("NewMaterial.mat", editor.Project.Renaming?.Name);
        Press(gui, panels, Key.Enter);

        Assert.Equal([ImGui.GetColorU32(Panels.MaterialColor)], BigDrawings(Icons.Sphere));
    }

    /// <summary>
    /// The + button's Animation Clip makes a clip with nothing on it anywhere in the assets, its name
    /// being typed, shown as a film strip in the clips' orange; in the shaders it is grayed and makes
    /// nothing. Picked, the Inspector says what is on it.
    /// </summary>
    [Fact]
    public void ThePlusButtonMakesAnAnimationClipInTheAssets()
    {
        using var folder = new Folders("rock.png");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(folder.Home, "shaders")).FullName, "glow.wgsl"), "// glow");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts", "shaders"]);
        editor.Project.ShadersFolder = "shaders";

        editor.Project.OpenFolder(editor.Project.FolderAt("shaders")!);
        Settle(gui, panels);
        ClickOn(gui, panels, "make");
        ClickOn(gui, panels, "menu:group:animation");
        Assert.Null(panels.PlaceOfProjectItem("menu:animation-clip"));
        Assert.Empty(Directory.GetFiles(folder.Home, "NewAnimation*", SearchOption.AllDirectories));
        ClickOn(gui, panels, "make");

        editor.Project.OpenFolder(editor.Project.Tops[0]);
        Settle(gui, panels);
        ClickOn(gui, panels, "make");
        ClickOn(gui, panels, "menu:group:animation");
        ClickOn(gui, panels, "menu:animation-clip");

        Assert.Equal(AnimationClipFiles.New, File.ReadAllText(Path.Combine(folder.Root, "NewAnimation.anim")));
        Assert.Equal("NewAnimation.anim", editor.Project.Renaming?.Name);
        Press(gui, panels, Key.Enter);

        Assert.Equal([ImGui.GetColorU32(Panels.ClipColor)], BigDrawings(Icons.FilmStrip));
        Assert.IsType<AnimationClipFileViewModel>(editor.Project.Inspected);
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfInspectorItem("clip-frames"));

        // Its Loop and Samples edited there, each taken back with Ctrl+Z.
        string clip = Path.Combine(folder.Root, "NewAnimation.anim");
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("clip-loop"))));
        Settle(gui, panels);
        Assert.False(AnimationClipDocument.Parse(File.ReadAllText(clip)).Loop, "a new clip loops");
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("clip-samples"))));
        Settle(gui, panels);
        Type(gui, panels, "24");
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);
        Assert.Equal(24f, AnimationClipDocument.Parse(File.ReadAllText(clip)).Samples);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.Z);
        Settle(gui, panels);
        Assert.Equal(AnimationClipFiles.Samples, AnimationClipDocument.Parse(File.ReadAllText(clip)).Samples);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.Z);
        Settle(gui, panels);
        Assert.Equal(AnimationClipFiles.New, File.ReadAllText(clip));
    }

    /// <summary>
    /// The + button's Scene makes a scene in the assets with a Main Camera and a Directional Light,
    /// its name being typed, shown as a scene is; a folder's own menu makes one in that folder; in
    /// the shaders the + button's is grayed and makes nothing.
    /// </summary>
    [Fact]
    public void ASceneIsMadeInTheAssetsFromTheProjectPanel()
    {
        using var folder = new Folders("rock.png", "models/pyramid.gltf");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(folder.Home, "shaders")).FullName, "glow.wgsl"), "// glow");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts", "shaders"]);
        editor.Project.ShadersFolder = "shaders";

        editor.Project.OpenFolder(editor.Project.FolderAt("shaders")!);
        Settle(gui, panels);
        ClickOn(gui, panels, "make");
        ClickOn(gui, panels, "menu:scene");
        Assert.Empty(Directory.GetFiles(folder.Home, "NewScene*", SearchOption.AllDirectories));
        ClickOn(gui, panels, "make");

        editor.Project.OpenFolder(editor.Project.Tops[0]);
        Settle(gui, panels);
        ClickOn(gui, panels, "make");
        ClickOn(gui, panels, "menu:scene");

        string made = SceneJson.ToJson(NewEntity.NewScene());
        Assert.Equal(made, File.ReadAllText(Path.Combine(folder.Root, "NewScene.scene")));
        Assert.Equal("NewScene.scene", editor.Project.Renaming?.Name);
        Press(gui, panels, Key.Enter);
        Assert.Single(BigDrawings(Icons.FilmSlate));

        RightClick(gui, panels, Middle(panels, "tree:assets/models"));
        ClickOn(gui, panels, "menu:create");
        ClickOn(gui, panels, "menu:scene");

        Assert.Equal(made, File.ReadAllText(Path.Combine(folder.Root, "models", "NewScene.scene")));
        Assert.Equal("assets/models", editor.Project.Open.Path);
        Assert.Equal("NewScene.scene", editor.Project.Renaming?.Name);
    }

    /// <summary>
    /// The + button keeps shaders, textures, animation and UI under their menus, not beside the rest:
    /// in the assets Shader is grayed and UI > Style Sheet makes a stylesheet; in the shaders Shader >
    /// Lit makes a lit shader. A right-click on a file keeps them all under Create, first, which
    /// makes a material beside it; one on a folder in the tree opens it, and its Create makes there:
    /// Shader > Unlit in a folder of the shaders, UI > Style Sheet in one of the assets.
    /// </summary>
    [Fact]
    public void CreateKeepsShadersTexturesAnimationAndUiUnderMenus()
    {
        using var folder = new Folders("rock.png", "styles/");
        Directory.CreateDirectory(Path.Combine(folder.Home, "shaders", "water"));
        File.WriteAllText(Path.Combine(folder.Home, "shaders", "water", "glow.wgsl"), "// glow");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts", "shaders"]);
        editor.Project.ShadersFolder = "shaders";

        editor.Project.OpenFolder(editor.Project.Tops[0]);
        Settle(gui, panels);
        ClickOn(gui, panels, "make");
        Assert.NotNull(panels.PlaceOfProjectItem("menu:material"));
        foreach (string under in new[] { "lit-shader", "noise", "packed-texture", "render-texture", "controller", "animation-clip", "ui-document", "style-sheet" })
        {
            Assert.Null(panels.PlaceOfProjectItem("menu:" + under));
        }

        ClickOn(gui, panels, "menu:group:shader");
        Assert.Null(panels.PlaceOfProjectItem("menu:lit-shader"));
        ClickOn(gui, panels, "menu:group:ui");
        ClickOn(gui, panels, "menu:style-sheet");
        Assert.True(File.Exists(Path.Combine(folder.Root, AssetFiles.NewStyleSheetName + StyleSheetFiles.Extension)));
        Press(gui, panels, Key.Enter);

        RightClick(gui, panels, Middle(panels, "assets/rock.png"));
        Assert.Null(panels.PlaceOfProjectItem("menu:material"));
        ClickOn(gui, panels, "menu:create");
        ClickOn(gui, panels, "menu:material");
        Assert.True(File.Exists(Path.Combine(folder.Root, "NewMaterial.mat")));
        Press(gui, panels, Key.Enter);

        editor.Project.OpenFolder(editor.Project.FolderAt("shaders")!);
        Settle(gui, panels);
        ClickOn(gui, panels, "make");
        ClickOn(gui, panels, "menu:group:shader");
        ClickOn(gui, panels, "menu:lit-shader");
        Assert.Equal(ShaderTemplates.Lit, File.ReadAllText(Path.Combine(folder.Home, "shaders", AssetFiles.NewLitShaderName + ShaderFiles.Extension)));
        Assert.Equal(AssetFiles.NewLitShaderName + ShaderFiles.Extension, editor.Project.Renaming?.Name);
        Press(gui, panels, Key.Enter);

        RightClick(gui, panels, Middle(panels, "tree:shaders/water"));
        Assert.Equal("shaders/water", editor.Project.Open.Path);
        ClickOn(gui, panels, "menu:create");
        ClickOn(gui, panels, "menu:group:shader");
        ClickOn(gui, panels, "menu:unlit-shader");
        Assert.Equal(ShaderTemplates.Unlit, File.ReadAllText(Path.Combine(folder.Home, "shaders", "water", AssetFiles.NewUnlitShaderName + ShaderFiles.Extension)));
        Press(gui, panels, Key.Enter);

        RightClick(gui, panels, Middle(panels, "tree:assets/styles"));
        Assert.Equal("assets/styles", editor.Project.Open.Path);
        ClickOn(gui, panels, "menu:create");
        ClickOn(gui, panels, "menu:group:shader");
        Assert.Null(panels.PlaceOfProjectItem("menu:unlit-shader"));
        ClickOn(gui, panels, "menu:group:ui");
        ClickOn(gui, panels, "menu:style-sheet");
        Assert.True(File.Exists(Path.Combine(folder.Root, "styles", AssetFiles.NewStyleSheetName + StyleSheetFiles.Extension)));
    }

    /// <summary>A material file in the assets, Bevy's own surface, in a browser that has shaders too.</summary>
    private static (EditorViewModel Editor, Panels Panels) MaterialProject(GuiRuntime gui, Folders folder)
    {
        File.WriteAllText(Path.Combine(folder.Root, "Red.mat"), """{ "abyssMaterial": 1, "values": { "metallic": 0.25 } }""");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(folder.Home, "shaders")).FullName, "glow.wgsl"), "// glow");

        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts", "shaders"]);
        editor.Project.ShadersFolder = "shaders";
        Settle(gui, panels);
        return (editor, panels);
    }

    /// <summary>
    /// A capture reading <c>Red.mat</c>'s material as Bevy's own surface, with its five slots: of
    /// the file picked, or of the entity picked, whose Mesh Material 3D section has its slot.
    /// </summary>
    private static void RedRead(EditorViewModel editor, ulong selected = 0, bool asTheEntitys = false)
    {
        string[] slots = ["base_color_texture", "emissive_texture", "metallic_roughness_texture", "normal_map_texture", "occlusion_texture"];
        var red = new MaterialSnapshot(
            new MaterialId((2UL << 56) | 1),
            "Red.mat",
            AssetState.Loaded,
            true,
            MaterialSpec.Default with { Metallic = 0.25f },
            [.. slots.Select(slot => new TextureSnapshot(slot, Assets.None, string.Empty))]);

        List<EntitySnapshot> tree = Tree();
        ComponentSnapshot[] carried = asTheEntitys
            ? [new ComponentSnapshot(new ComponentId(11), "MeshMaterial3d<StandardMaterial>", 24, false, true, [])]
            : [];
        editor.Apply(new InspectionSnapshot(
            2, selected, tree.Count, 0, tree, carried, asTheEntitys ? red : null, File: asTheEntitys ? null : red));
    }

    /// <summary>
    /// F2 and Delete are the Project panel's only while it has the keyboard: not while another
    /// panel has it, and not while its own search box is being typed in, where Delete deletes a
    /// letter.
    /// </summary>
    [Fact]
    public void TheKeysAreTheProjectPanelsOnlyWhileItHasTheKeyboard()
    {
        using var folder = new Folders("rock.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        ProjectViewModel project = editor.Project;

        // The hierarchy given the keyboard, and the file picked from here, since a row picked there
        // lets go of it, as one selection at a time has it.
        Click(gui, panels, NameX, 150f);
        Settle(gui, panels);
        project.Picked = project.Entries.Single();
        Settle(gui, panels);

        Keys(gui, panels, RenameKeys);
        Keys(gui, panels, DeleteKeys);
        Assert.Null(project.Renaming);
        Assert.Empty(project.Deleting);

        ClickOn(gui, panels, "search");
        Type(gui, panels, "ro");
        Keys(gui, panels, DeleteKeys);
        Keys(gui, panels, RenameKeys);
        Assert.Empty(project.Deleting);
        Assert.Null(project.Renaming);
        Assert.True(File.Exists(Path.Combine(folder.Root, "rock.png")));
    }

    /// <summary>
    /// The Project panel's Ctrl+D duplicates what is picked, Ctrl+C and Ctrl+X hold it and Ctrl+V
    /// pastes it into the open folder; what was cut is drawn at half its strength, among the icons
    /// and in the tree, until Escape lets go of it. Its menus do the same, a folder's in the tree
    /// pasting into that folder; and the Edit menu pastes a file with nothing picked while the panel
    /// had the keyboard after the hierarchy, and not after.
    /// </summary>
    [Fact]
    public void TheProjectPanelDuplicatesCutsCopiesAndPastes()
    {
        using var folder = new Folders("rock.png", "models/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        ProjectViewModel project = editor.Project;
        List<FileChange> files = [];
        project.Changed += files.Add;
        uint text = ImGui.GetColorU32(ImGuiCol.Text);
        uint amber = ImGui.GetColorU32(Panels.FolderColor);

        ClickOn(gui, panels, "assets/rock.png");
        Chord(gui, panels, Key.D);
        Assert.Equal("assets/rock 1.png", project.Picked?.Path);
        Assert.True(File.Exists(Path.Combine(folder.Root, "rock 1.png")));

        Chord(gui, panels, Key.C);
        Assert.Equal(["assets/rock 1.png"], project.Held);
        ClickOn(gui, panels, "tree:assets/models");
        Chord(gui, panels, Key.V);
        Assert.Equal("assets/models/rock 1.png", project.Picked?.Path);
        Assert.True(File.Exists(Path.Combine(folder.Root, "models", "rock 1.png")));

        Chord(gui, panels, Key.X);
        Assert.True(project.HeldIsCut);
        Assert.Equal([Half(text)], BigDrawings(Icons.Image));
        Press(gui, panels, Key.Escape);
        Assert.Empty(project.Held);
        Assert.Equal([text], BigDrawings(Icons.Image));

        ClickOn(gui, panels, "tree:assets");
        ClickOn(gui, panels, "assets/models");
        Chord(gui, panels, Key.X);
        Assert.Equal([Half(amber)], BigDrawings(Icons.Folder));
        Assert.Equal([amber, Half(amber)], Drawings(Icons.Folder));
        Press(gui, panels, Key.Escape);
        Assert.Equal([amber, amber], Drawings(Icons.Folder));

        RightClick(gui, panels, Middle(panels, "assets/rock.png"));
        ClickOn(gui, panels, "menu:copy");
        Assert.Equal(["assets/rock.png"], project.Held);
        RightClick(gui, panels, Middle(panels, "tree:assets/models"));
        ClickOn(gui, panels, "menu:paste");
        Assert.Equal("assets/models", project.Open.Path);
        Assert.Equal("assets/models/rock.png", project.Picked?.Path);

        project.Picked = null;
        Settle(gui, panels);
        OnEdit(gui, panels, "Edit/Paste");
        Assert.Equal("assets/models/rock 2.png", files[^1].To);
        Assert.Equal(4, files.Count);

        // The hierarchy given the keyboard, and nothing picked in either, so what is picked does not
        // say whose the menu is.
        Click(gui, panels, NameX, 150f);
        Settle(gui, panels);
        editor.Hierarchy.Deselect();
        project.Picked = null;
        Settle(gui, panels);
        Assert.Empty(editor.Hierarchy.PickedIds);
        OnEdit(gui, panels, "Edit/Paste");
        Assert.Equal(4, files.Count);
    }

    /// <summary>A color at half its strength: its alpha halved, and its red, green and blue as they are.</summary>
    private static uint Half(uint color) => (color & 0x00FF_FFFFu) | ((uint)((color >> 24) / 2) << 24);

    /// <summary>The paths of what the Project panel has picked, in the order picked.</summary>
    private static string[] PickedPaths(ProjectViewModel project) => [.. project.PickedItems.Select(item => item.Path)];

    /// <summary>
    /// In the Project panel's list, Ctrl+click adds a file to what is picked and Shift+click the
    /// files between, which the inspector shows - images, their import settings together; one Delete
    /// asks about all of them, and one yes puts each in the trash.
    /// </summary>
    [Fact]
    public void SeveralFilesArePickedWithCtrlAndShiftAndDeletedAfterOneQuestion()
    {
        using var folder = new Folders("a.png", "b.png", "c.png", "d.png", "models/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        List<string> trashed = [];
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, trashed);
        ProjectViewModel project = editor.Project;
        project.IconSize = 0;
        Settle(gui, panels);

        ClickOn(gui, panels, "assets/a.png");
        ClickAt(gui, panels, Middle(panels, "assets/c.png"), GuiInputProbe.Shortcut);
        Assert.Equal(["assets/a.png", "assets/c.png"], PickedPaths(project));
        Assert.Equal("2 texture importers", editor.Inspector.Header);
        Assert.IsType<ImportsViewModel>(editor.Inspector.File);

        ClickAt(gui, panels, Middle(panels, "assets/d.png"), Key.ShiftLeft);
        Assert.Equal(["assets/a.png", "assets/c.png", "assets/d.png"], PickedPaths(project));

        Keys(gui, panels, DeleteKeys);
        Assert.Equal("Delete 3 files?", project.DeleteQuestion);
        ClickOn(gui, panels, "delete:yes");

        foreach (string gone in new[] { "a.png", "c.png", "d.png" })
        {
            Assert.False(File.Exists(Path.Combine(folder.Root, gone)));
            Assert.Contains(Path.Combine(folder.Root, gone), trashed);
        }

        Assert.True(File.Exists(Path.Combine(folder.Root, "b.png")));
        Assert.Empty(project.PickedItems);
        Assert.Empty(project.Deleting);
    }

    /// <summary>
    /// A drag from the Project panel's empty space is a rectangle, which picks the icons it touches
    /// as it is dragged, drawn in the accent where it is dragged and nowhere else. With Shift it adds
    /// them; with Ctrl each one it touches is added or taken away. Escape during it puts back what was
    /// picked, and does not also let go of what was cut, as Escape on its own does. A Ctrl+click on
    /// nothing keeps what is picked, where a click lets go; and in the list, a rectangle from below
    /// the last row picks the rows it reaches.
    /// </summary>
    [Fact]
    public void ARectangleOverTheProjectsItemsPicksWhatItTouches()
    {
        using var folder = new Folders("a.png", "b.png", "c.png", "d.png", "e.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        ProjectViewModel project = editor.Project;
        Settle(gui, panels);

        Vector2 Of(string name) => Middle(panels, $"assets/{name}.png");
        (Vector2 _, Vector2 tileEnd) = Assert.NotNull(panels.PlaceOfProjectItem("assets/e.png"));
        (Vector2 corner, Vector2 room) = ProjectPlace(panels);
        uint edge = ImGui.ColorConvertFloat4ToU32(Panels.BoxEdge);

        // Beside the last icon, on the row's own empty space.
        Vector2 from = Of("e") with { X = tileEnd.X + 30f };
        Assert.True(from.X < corner.X + room.X - 30f, "no room beside the icons");
        DragBox(gui, panels, from, Of("c") + new Vector2(0f, 4f), letGo: false);
        Assert.Equal(["assets/c.png", "assets/d.png", "assets/e.png"], PickedPaths(project));
        (Vector2, Vector2) drawn = (Of("c") - new Vector2(2f), from + new Vector2(2f, 6f));
        Assert.True(PaintedIn(edge, drawn) >= 4, "no rectangle where it is dragged");
        Assert.Equal(Painted(edge), PaintedIn(edge, drawn));

        Frame(gui, panels, GuiInputProbe.At(Of("c").X, Of("c").Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), []);
        Settle(gui, panels);
        Assert.Equal(["assets/c.png", "assets/d.png", "assets/e.png"], PickedPaths(project));
        Assert.Equal(0, Painted(edge));

        // Ctrl turns each it touches over; Shift adds, the one looked at before still looked at.
        DragBox(gui, panels, from, Of("d") + new Vector2(0f, 4f), letGo: true, GuiInputProbe.Shortcut);
        Assert.Equal(["assets/c.png"], PickedPaths(project));

        DragBox(gui, panels, from, Of("d") + new Vector2(0f, 4f), letGo: true, Key.ShiftLeft);
        Assert.Equal(["assets/d.png", "assets/e.png", "assets/c.png"], PickedPaths(project));

        DragBox(gui, panels, from, Of("b") + new Vector2(0f, 4f), letGo: true, GuiInputProbe.Shortcut);
        Assert.Equal(["assets/b.png"], PickedPaths(project));

        // Escape puts it back, and what was cut stays cut until Escape on its own.
        project.Cut();
        Assert.True(project.IsCut(project.PickedItems[0]));
        DragBox(gui, panels, from, Of("a") + new Vector2(0f, 4f), letGo: false);
        Assert.Equal(5, project.PickedItems.Count);
        Frame(gui, panels, GuiInputProbe.At(Of("a").X, Of("a").Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, true)]);
        Frame(gui, panels, GuiInputProbe.At(Of("d").X, Of("d").Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, false)]);
        Frame(gui, panels, GuiInputProbe.At(Of("d").X, Of("d").Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), []);
        Settle(gui, panels);
        Assert.Equal(["assets/b.png"], PickedPaths(project));
        Assert.True(project.IsCut(project.PickedItems[0]), "Escape let go of what was cut too");
        Assert.Equal(0, Painted(edge));

        // The rectangles brought the panel forward, as a click does, so its keys reach it.
        Press(gui, panels, Key.Escape);
        Assert.False(project.IsCut(project.PickedItems[0]), "Escape on its own did not reach the panel");

        ClickAt(gui, panels, from, GuiInputProbe.Shortcut);
        Assert.Equal(["assets/b.png"], PickedPaths(project));
        ClickAt(gui, panels, from);
        Assert.Empty(project.PickedItems);

        project.IconSize = 0;
        Settle(gui, panels);
        (Vector2 _, Vector2 lastEnd) = Assert.NotNull(panels.PlaceOfProjectItem("assets/e.png"));
        Assert.True(lastEnd.Y + 10f < corner.Y + room.Y - 40f, "no room under the list");
        DragBox(gui, panels, new Vector2(Of("e").X, lastEnd.Y + 10f), Of("b"));
        Assert.Equal(["assets/b.png", "assets/c.png", "assets/d.png", "assets/e.png"], PickedPaths(project));
    }

    /// <summary>
    /// A rectangle dragged past the top of the Project panel's icons scrolls them toward the pointer,
    /// and grows over what scrolls in, keeping what it covered that has scrolled out of sight: pressed
    /// on the empty end of the last row, under the last column, with the panel scrolled to the bottom,
    /// and dragged past the top-left, it picks every icon by the time the first has scrolled back into
    /// sight.
    /// </summary>
    [Fact]
    public void ARectanglePastTheIconsScrollsThemAndKeepsWhatScrolledAway()
    {
        string[] names = [.. Enumerable.Range(0, 37).Select(at => $"f{at:00}.png")];
        using var folder = new Folders(names);
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        ProjectViewModel project = editor.Project;
        Settle(gui, panels);

        (Vector2 first, _) = Assert.NotNull(panels.PlaceOfProjectItem("assets/f00.png"));
        Assert.Null(panels.PlaceOfProjectItem("assets/f36.png"));

        Vector2 over = first + new Vector2(10f, 10f);
        for (int frame = 0; frame < 20; frame++)
        {
            Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(over.X, over.Y), -5f), []);
        }

        Settle(gui, panels);
        Assert.Null(panels.PlaceOfProjectItem("assets/f00.png"));
        Vector2 last = Middle(panels, "assets/f36.png");

        // The last column's middle, from the icons drawn; with 37 icons, prime, the last row is short.
        float lastColumn = names
            .Select(name => panels.PlaceOfProjectItem($"assets/{name}"))
            .OfType<(Vector2 Min, Vector2 Max)>()
            .Max(place => MathF.Floor((place.Min.X + place.Max.X) / 2f));
        Assert.True(lastColumn > last.X + 100f, "one icon to a row");

        Vector2 above = new(first.X + 2f, first.Y - 30f);
        DragBox(gui, panels, new Vector2(lastColumn, last.Y), above, letGo: false);
        for (int frame = 0; frame < 150; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(above.X, above.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), []);
        }

        Assert.NotNull(panels.PlaceOfProjectItem("assets/f00.png"));
        Assert.Equal(names.Select(name => $"assets/{name}"), PickedPaths(project));

        Frame(gui, panels, GuiInputProbe.At(above.X, above.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), []);
        Settle(gui, panels);
        Assert.Equal(37, project.PickedItems.Count);
    }

    /// <summary>
    /// A right-click on one of several files picked keeps them all for its menu, which duplicates
    /// them together and renames one at a time; they are dragged onto a folder together; Ctrl+A
    /// picks everything shown, and a button of the inspector's picks those of one kind alone.
    /// </summary>
    [Fact]
    public void SeveralFilesAreDuplicatedDraggedAndNarrowedTogether()
    {
        using var folder = new Folders("a.png", "b.png", "notes.bin", "models/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        ProjectViewModel project = editor.Project;

        ClickOn(gui, panels, "assets/a.png");
        ClickAt(gui, panels, Middle(panels, "assets/b.png"), GuiInputProbe.Shortcut);

        RightClick(gui, panels, Middle(panels, "assets/b.png"));
        Assert.Equal(["assets/a.png", "assets/b.png"], PickedPaths(project));
        ClickOn(gui, panels, "menu:rename");
        Assert.Null(project.Renaming);
        ClickOn(gui, panels, "menu:duplicate");

        Assert.Equal(["assets/a 1.png", "assets/b 1.png"], PickedPaths(project));
        Assert.True(File.Exists(Path.Combine(folder.Root, "a 1.png")) && File.Exists(Path.Combine(folder.Root, "b 1.png")));

        DragTo(gui, panels, Middle(panels, "assets/b 1.png"), Middle(panels, "assets/models"));
        Assert.True(File.Exists(Path.Combine(folder.Root, "models", "a 1.png")) && File.Exists(Path.Combine(folder.Root, "models", "b 1.png")));
        Assert.Equal(["assets/models/a 1.png", "assets/models/b 1.png"], PickedPaths(project));

        Chord(gui, panels, Key.A);
        Assert.Equal(["assets/models", "assets/a.png", "assets/b.png", "assets/notes.bin"], PickedPaths(project));
        Assert.Equal("3 files and 1 folder", editor.Inspector.Header);

        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfPickedKind("1 other file"));
        Click(gui, panels, (min.X + max.X) / 2f, (min.Y + max.Y) / 2f);
        Settle(gui, panels);
        Assert.Equal(["assets/notes.bin"], PickedPaths(project));
    }

    /// <summary>
    /// A script picked in the Project panel is shown in the inspector: the lines of its text in
    /// view, from the first, and no others; a line wider than the panel, to be scrolled to rather
    /// than wrapped, within the panel; and its Open opens it, as a double-click does.
    /// </summary>
    [Fact]
    public void APickedScriptIsShownInTheInspector()
    {
        using var folder = new Folders();
        folder.Script("Spin.cs");
        string path = Path.Combine(folder.Home, "scripts", "Spin.cs");
        File.WriteAllText(path, string.Join('\n', Enumerable.Range(1, 200).Select(line => line == 7 ? "// " + new string('x', 400) : $"// line {line}")));
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        List<string> opened = [];
        editor.Project.OpenRequested += opened.Add;

        editor.Project.Picked = editor.Project.Entries.Single(entry => entry.IsScript);
        Settle(gui, panels);

        Panels.ScriptDrawing? drawn = panels.ScriptDrawn;
        Assert.NotNull(drawn);
        (float left, float right) = InspectorEdges(panels);
        Assert.Equal(0, drawn.First);
        Assert.InRange(drawn.Last, 10, 150);
        Assert.InRange(drawn.Text.Min.X, left, right);
        Assert.InRange(drawn.Text.Max.X, left, right);
        Assert.True(drawn.Wide > 2f * (drawn.Text.Max.X - drawn.Text.Min.X), $"the text is {drawn.Wide} wide in {drawn.Text}");
        Assert.True(drawn.Reach > drawn.Wide / 2f, $"the text scrolls {drawn.Reach} of its {drawn.Wide}");

        Vector2 open = (drawn.Open.Min + drawn.Open.Max) / 2f;
        Click(gui, panels, open.X, open.Y);
        Assert.Equal([path], opened);

        // Written again where it is, as a code editor or a rename writes it, it is drawn as it now
        // reads within a third of a second, though nothing came or went.
        File.WriteAllText(path, "// one\n// two\n// three\n");
        for (int frame = 0; frame < 20; frame++)
        {
            Frame(gui, panels, default);
        }

        Assert.Equal(2, panels.ScriptDrawn?.Last);

        // Put down, it is drawn no more.
        editor.Project.Picked = null;
        Settle(gui, panels);
        Assert.Null(panels.ScriptDrawn);
    }

    /// <summary>How many of the last frame's vertices are in <paramref name="color"/>.</summary>
    private static int Painted(uint color)
    {
        ImDrawDataPtr data = ImGui.GetDrawData();
        int count = 0;

        for (int list = 0; list < data.CmdListsCount; list++)
        {
            ImPtrVector<ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
            for (int vertex = 0; vertex < vertices.Size; vertex++)
            {
                if (vertices[vertex].col == color)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>How far apart up and down the last frame's vertices in <paramref name="color"/> are.</summary>
    private static float Across(uint color)
    {
        ImDrawDataPtr data = ImGui.GetDrawData();
        float top = float.MaxValue;
        float bottom = float.MinValue;

        for (int list = 0; list < data.CmdListsCount; list++)
        {
            ImPtrVector<ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
            for (int vertex = 0; vertex < vertices.Size; vertex++)
            {
                if (vertices[vertex].col == color)
                {
                    top = MathF.Min(top, vertices[vertex].pos.Y);
                    bottom = MathF.Max(bottom, vertices[vertex].pos.Y);
                }
            }
        }

        return bottom - top;
    }

    /// <summary>How many of the last frame's vertices are in <paramref name="color"/> inside <paramref name="place"/>.</summary>
    private static int PaintedIn(uint color, (Vector2 Min, Vector2 Max) place)
    {
        ImDrawDataPtr data = ImGui.GetDrawData();
        int count = 0;

        for (int list = 0; list < data.CmdListsCount; list++)
        {
            ImPtrVector<ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
            for (int vertex = 0; vertex < vertices.Size; vertex++)
            {
                Vector2 at = vertices[vertex].pos;
                if (vertices[vertex].col == color
                    && at.X >= place.Min.X - 1f && at.X <= place.Max.X + 1f
                    && at.Y >= place.Min.Y - 1f && at.Y <= place.Max.Y + 1f)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>Presses at one point and moves to another with the button held, and stays there, not letting go.</summary>
    private static void HoldOver(GuiRuntime gui, Panels panels, Vector2 from, Vector2 to)
    {
        for (int frame = 0; frame < 30; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(from.X, from.Y));
        }

        Frame(gui, panels, GuiInputProbe.At(from.X, from.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));

        for (int step = 1; step <= 10; step++)
        {
            Vector2 at = Vector2.Lerp(from, to, step / 10f);
            Frame(gui, panels, GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        Frame(gui, panels, GuiInputProbe.At(to.X, to.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
    }

    /// <summary>
    /// Something dragged lights up, in the accent, the folder it would go into; where it cannot go -
    /// the folder it is already in, itself - nothing lights up. Let go of there, nothing moves,
    /// and nothing is being dragged any more.
    /// </summary>
    [Fact]
    public void OnlyWhereItCanGoLightsUp()
    {
        using var folder = new Folders("rock.png", "textures/wall.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        uint accent = ImGui.GetColorU32(new Vector4(0.48f, 0.73f, 1.00f, 1.00f));
        Assert.Equal(accent, ImGui.GetColorU32(ImGuiCol.DragDropTarget));

        // The accent at rest, with the panel in front: the line along its tab.
        ClickOn(gui, panels, "assets/rock.png");
        int resting = Painted(accent);

        HoldOver(gui, panels, Middle(panels, "assets/rock.png"), Middle(panels, "assets/textures"));
        Assert.True(Painted(accent) > resting);
        Frame(gui, panels, GuiInputProbe.At(Middle(panels, "assets/rock.png").X, Middle(panels, "assets/rock.png").Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);

        HoldOver(gui, panels, Middle(panels, "assets/textures"), Middle(panels, "tree:assets/textures"));
        Assert.Equal(resting, Painted(accent));
        HoldOver(gui, panels, Middle(panels, "assets/rock.png"), Middle(panels, "tree:assets"));
        Assert.Equal(resting, Painted(accent));

        Vector2 there = Middle(panels, "tree:assets");
        Frame(gui, panels, GuiInputProbe.At(there.X, there.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);

        Assert.True(File.Exists(Path.Combine(folder.Root, "rock.png")));
        Assert.True(Directory.Exists(Path.Combine(folder.Root, "textures")));
        Assert.Empty(editor.Project.Deleting);

        // And the drag is over, so nothing is being dragged, and the tooltips it hid are back.
        Assert.False(panels.ProjectDragging);
    }

    /// <summary>Double-clicks the middle of something of the Project panel, after a rest that no earlier click counts across.</summary>
    private static void DoubleClickOn(GuiRuntime gui, Panels panels, string key)
    {
        Vector2 at = Middle(panels, key);
        for (int frame = 0; frame < 30; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(at.X, at.Y));
        }

        for (int click = 0; click < 2; click++)
        {
            Frame(gui, panels, GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
            Frame(gui, panels, GuiInputProbe.At(at.X, at.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        }

        Settle(gui, panels);
    }

    /// <summary>
    /// A game's scripts are a folder of their own in the tree, below the assets: clicked, they show
    /// their scripts as Phosphor's C# file in the color of a name, and a double-click on one asks
    /// for it to be opened, by its whole path.
    /// </summary>
    [Fact]
    public void TheScriptsAreAFolderOfTheirOwnInTheTree()
    {
        using var folder = new Folders("textures/wall.png");
        folder.Script("Wobble.cs");
        folder.Script("components/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        ProjectViewModel project = editor.Project;
        List<string> opened = [];
        project.OpenRequested += opened.Add;

        (Vector2 assets, _) = Assert.NotNull(panels.PlaceOfProjectItem("tree:assets"));
        (Vector2 scripts, _) = Assert.NotNull(panels.PlaceOfProjectItem("tree:scripts"));
        Assert.True(scripts.Y > assets.Y);
        Assert.NotNull(panels.PlaceOfProjectItem("tree:scripts/components"));

        // The top-level folders at the tree's left edge, and a folder in one a step in.
        float Left(string path) => Assert.NotNull(panels.PlaceOfProjectItem("tree-icon:" + path)).Min.X;
        Assert.Equal(Left("assets"), Left("scripts"));
        Assert.Equal(Left("assets/textures"), Left("scripts/components"));
        Assert.True(Left("scripts/components") > Left("scripts"));

        // Not a step in from the row's own start, as the tree's single top folder never was: only
        // the fold's arrow and a gap either side of it before the icon.
        float row = Assert.NotNull(panels.PlaceOfProjectItem("tree:assets")).Min.X;
        Assert.True(Left("assets") - row < ImGui.GetStyle().IndentSpacing + ImGui.GetFrameHeight(), $"assets' icon is {Left("assets") - row} in");
        Assert.Empty(BigDrawings(Icons.FileCSharp));

        ClickOn(gui, panels, "tree:scripts");
        Assert.Same(project.Tops[1], project.Open);

        // In green, big and in a list, where a folder is amber.
        uint green = ImGui.GetColorU32(Panels.ScriptColor);
        Assert.Equal([green], BigDrawings(Icons.FileCSharp));

        DoubleClickOn(gui, panels, "scripts/Wobble.cs");
        Assert.Equal([Path.Combine(folder.Home, "scripts", "Wobble.cs")], opened);
        Assert.Equal("scripts/Wobble.cs", project.Picked?.Path);

        project.IconSize = 0;
        Settle(gui, panels);
        Assert.Equal([green], Drawings(Icons.FileCSharp));
    }

    /// <summary>
    /// Nothing is dragged out of its top-level folder into another, and a top-level folder is not
    /// dragged at all; in the tree, a top-level folder's menu has no Rename or Delete, where a
    /// folder inside one has.
    /// </summary>
    [Fact]
    public void TheTopLevelFoldersKeepTheirOwn()
    {
        using var folder = new Folders("textures/wall.png");
        folder.Script("Wobble.cs");
        folder.Script("components/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        ProjectViewModel project = editor.Project;
        List<FileChange> changes = [];
        project.Changed += changes.Add;

        ClickOn(gui, panels, "tree:scripts");
        DragTo(gui, panels, Middle(panels, "scripts/Wobble.cs"), Middle(panels, "tree:assets/textures"));

        // A top-level folder does not come away from the tree at all.
        Vector2 textures = Middle(panels, "tree:assets/textures");
        HoldOver(gui, panels, Middle(panels, "tree:scripts"), textures);
        Assert.False(panels.ProjectDragging);
        Frame(gui, panels, GuiInputProbe.At(textures.X, textures.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Assert.Empty(changes);
        Assert.True(File.Exists(Path.Combine(folder.Home, "scripts", "Wobble.cs")));
        Assert.True(Directory.Exists(Path.Combine(folder.Home, "scripts", "components")));

        DragTo(gui, panels, Middle(panels, "scripts/Wobble.cs"), Middle(panels, "scripts/components"));
        Assert.Equal("moved Wobble.cs into scripts/components", Assert.Single(changes).Said);
        Assert.True(File.Exists(Path.Combine(folder.Home, "scripts", "components", "Wobble.cs")));

        RightClick(gui, panels, Middle(panels, "tree:scripts"));
        Assert.Null(panels.PlaceOfProjectItem("menu:rename"));
        Assert.Null(panels.PlaceOfProjectItem("menu:delete"));
        Press(gui, panels, Key.Escape);

        RightClick(gui, panels, Middle(panels, "tree:scripts/components"));
        Assert.NotNull(panels.PlaceOfProjectItem("menu:rename"));
        Assert.NotNull(panels.PlaceOfProjectItem("menu:delete"));
    }
}
