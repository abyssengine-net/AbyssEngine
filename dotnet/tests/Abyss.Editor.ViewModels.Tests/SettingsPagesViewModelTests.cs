using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The pages of Project Settings that code declares: one for each settings struct the world
/// registered, its fields as the Inspector's rows; each edit a change to undo, written to its file
/// at once and told to the world, a drag one change; which layers meet which ticked both ways;
/// told again at Play and Stop; a file that cannot be read left alone; listed and found among the
/// categories; and carried by the pack, which a game playing from it reads.
/// </summary>
public sealed class SettingsPagesViewModelTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-settings-pages-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public SettingsPagesViewModelTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
    }

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>Settings as a game's code would declare them, described by hand where the generator would.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Pace
    {
        public float Speed;
        public int Steps;
        public LayerMatrix Meets;
    }

    private static void Register(World world) => world.RegisterSettings(
        [new ComponentFieldSpec("Speed", 0, FieldKind.F32, 1), new ComponentFieldSpec("Steps", 4, FieldKind.I32, 1), new ComponentFieldSpec("Meets", 8, FieldKind.U32, 32)],
        [new FieldHint("Speed") { Range = new FieldRange(0, 10), Tooltip = "How fast." }, new FieldHint("Meets") { LayerMatrix = true }],
        "Tests.Pace",
        "Pace",
        "pace",
        new Pace { Speed = 2f, Steps = 4, Meets = LayerMatrix.All });

    /// <summary>An editor on a world with the game open and its settings registered, a capture having said so.</summary>
    private (EditorViewModel Editor, World World) Editor()
    {
        string assets = Path.Combine(_game, "assets");
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts"]);
        Register(world);
        editor.Refresh();
        editor.Show();
        return (editor, world);
    }

    private string FileOf => Path.Combine(_game, "settings", "pace.json");

    private static Pace Now(World world) => MemoryMarshal.Read<Pace>(world.SettingsBytes("pace"));

    /// <summary>
    /// The same settings, registered again with a field taken away — a package updated — keep their
    /// page, which shows their fields as they are now, the one gone gone from it.
    /// </summary>
    [Fact]
    public void SettingsRegisteredAgainShowTheirFieldsAsTheyAreNow()
    {
        (EditorViewModel editor, World world) = Editor();
        SettingsPageViewModel page = Assert.Single(editor.SettingsPages.Pages);
        Assert.Equal(["Speed", "Steps", "Meets"], page.Component.Fields.Select(field => field.Name));

        World updated = World.Create();
        _worlds.Add(updated);
        updated.RegisterSettings(
            [new ComponentFieldSpec("Speed", 0, FieldKind.F32, 1), new ComponentFieldSpec("Meets", 4, FieldKind.U32, 32)],
            [],
            "Tests.Pace",
            "Pace",
            "pace",
            new Paced { Speed = 3f, Meets = LayerMatrix.All });
        editor.SettingsPages.Use(updated.SettingsTypes());

        Assert.Same(page, Assert.Single(editor.SettingsPages.Pages));
        Assert.Equal(["Speed", "Meets"], page.Component.Fields.Select(field => field.Name));
        Assert.Equal(3.0, page.Component.Fields[0].Values[0].Value, 5);
    }

    /// <summary>Pace with its steps taken away.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Paced
    {
        public float Speed;
        public LayerMatrix Meets;
    }

    /// <summary>
    /// The page is the settings' fields as the Inspector's rows, what they start as where the project
    /// has no file; an edit writes the file and tells the world, and undone takes the file away again
    /// and the world back; a drag held is one change; the page is listed, and found by a field's name.
    /// </summary>
    [Fact]
    public void APageEditsItsFileAndTheWorldAsOneChangeEach()
    {
        (EditorViewModel editor, World world) = Editor();
        SettingsPageViewModel page = Assert.Single(editor.SettingsPages.Pages);
        Assert.Same(page, editor.SettingsPages.PageTitled("Pace"));
        Assert.Equal(["Speed", "Steps", "Meets"], page.Component.Fields.Select(field => field.Name));
        Assert.True(page.Component.Fields.Single(field => field.Name == "Meets").IsLayerMatrix);
        Assert.Equal("How fast.", page.Component.Fields.Single(field => field.Name == "Speed").Tooltip);
        Assert.Null(page.Text);
        Assert.False(File.Exists(FileOf));

        Assert.Contains("Pace", editor.ProjectSettings.Categories);
        editor.ProjectSettings.Search = "steps";
        Assert.Equal(["Pace"], editor.ProjectSettings.Categories);
        editor.ProjectSettings.Search = string.Empty;

        FieldViewModel speed = page.Component.Fields.Single(field => field.Name == "Speed");
        int before = editor.History.Count;
        speed.Values[0].Value = 5.0;
        Assert.Equal(before + 1, editor.History.Count);
        Assert.Equal("Undo Pace.Speed", editor.History.UndoName);
        Assert.Equal(5f, Now(world).Speed);
        Assert.Equal(5f, MemoryMarshal.Read<Pace>(ProjectSettingsFile.Read(world.SettingsTypes()[0], File.ReadAllText(FileOf)).Bytes).Speed);

        editor.History.Undo.Execute(null);
        Assert.False(File.Exists(FileOf));
        Assert.Equal(2f, Now(world).Speed);
        Assert.Equal(2.0, speed.Values[0].Value);
        editor.History.Redo.Execute(null);
        Assert.Equal(5f, Now(world).Speed);
        Assert.True(File.Exists(FileOf));

        // A drag, held from frame to frame, is one change.
        int dragged = editor.History.Count;
        speed.Values[0].Value = 6.0;
        editor.History.Hold(7);
        speed.Values[0].Value = 7.0;
        editor.History.Hold(7);
        editor.History.Hold(0);
        Assert.Equal(dragged + 1, editor.History.Count);
        Assert.Equal(7f, Now(world).Speed);
        editor.History.Undo.Execute(null);
        Assert.Equal(5f, Now(world).Speed);
    }

    /// <summary>Which layers meet which, ticked off and on both ways as one change each, the world told.</summary>
    [Fact]
    public void ALayerMatrixIsTickedBothWays()
    {
        (EditorViewModel editor, World world) = Editor();
        FieldViewModel meets = editor.SettingsPages.Pages[0].Component.Fields.Single(field => field.Name == "Meets");
        Assert.True(meets.Meet(3, 5));

        int before = editor.History.Count;
        Assert.True(meets.UseMeet(3, 5, meet: false));
        Assert.Equal(before + 1, editor.History.Count);
        Assert.Equal((false, false), (meets.Meet(3, 5), meets.Meet(5, 3)));
        Assert.Equal((false, false, true), (Now(world).Meets.Meet(3, 5), Now(world).Meets.Meet(5, 3), Now(world).Meets.Meet(3, 4)));

        Assert.True(meets.UseMeet(6, 6, meet: false));
        Assert.False(Now(world).Meets.Meet(6, 6));
        editor.History.Undo.Execute(null);
        editor.History.Undo.Execute(null);
        Assert.Equal(LayerMatrix.All, Now(world).Meets);
        Assert.False(meets.UseMeet(32, 0, meet: false));
        Assert.False(meets.UseMeet(0, 32, meet: false));
        Assert.Equal(LayerMatrix.All, Now(world).Meets);
        Assert.Null(meets.Meet(-1, 0));
    }

    /// <summary>
    /// What a game made of them as it played is not the project's: told again, the world has what the
    /// file says; a file that cannot be read is said and left alone, the world given what they start
    /// as; and registered again, as a game's scripts built again register them, the page is kept.
    /// </summary>
    [Fact]
    public void TheFileIsTheProjectsToldAgainAndLeftAloneWhereItCannotBeRead()
    {
        (EditorViewModel editor, World world) = Editor();
        SettingsPageViewModel page = editor.SettingsPages.Pages[0];
        page.Component.Fields.Single(field => field.Name == "Steps").Values[0].Value = 9.0;

        world.UseSettings("pace", """{"abyssSettings": 1, "fields": {"Steps": 100}}""");
        editor.SettingsPages.Retell();
        Assert.Equal(9, Now(world).Steps);

        // Registered again: the same page, what the file says.
        editor.SettingsPages.Use(world.SettingsTypes());
        Assert.Same(page, Assert.Single(editor.SettingsPages.Pages));
        Assert.Equal(9.0, page.Component.Fields.Single(field => field.Name == "Steps").Values[0].Value);

        // A file that cannot be read: said, and nothing changes it.
        File.WriteAllText(FileOf, """{"abyssSettings": 7}""");
        var other = new SettingsPagesViewModel(new Immediately(world));
        other.Open(_game);
        other.Use(world.SettingsTypes());
        SettingsPageViewModel broken = other.Pages[0];
        Assert.Contains("version 7", broken.Problem, StringComparison.Ordinal);
        Assert.Equal(4, Now(world).Steps);
        int changes = 0;
        other.Changed += _ => changes++;
        broken.Component.Fields.Single(field => field.Name == "Steps").Values[0].Value = 3.0;
        Assert.Equal(0, changes);
        Assert.Equal("""{"abyssSettings": 7}""", File.ReadAllText(FileOf));
    }

    /// <summary>
    /// A pack carries each settings file the project has, from part 9, and a game playing from it is
    /// given what it says; one that cannot be read is left out, and the build says why.
    /// </summary>
    [Fact]
    public void APackCarriesTheSettingsFilesAndAGameReadsThem()
    {
        (EditorViewModel editor, World world) = Editor();
        string bare = Path.Combine(_game, "bare", Pack.Main);
        Built(editor, bare);
        using (Pack pack = Pack.Open(bare))
        {
            Assert.Equal(PackEntryKind.None, pack.Find("settings/pace.json").Kind);
        }

        editor.SettingsPages.Pages[0].Component.Fields.Single(field => field.Name == "Steps").Values[0].Value = 11.0;
        string packed = Path.Combine(_game, "build", Pack.Main);
        Built(editor, packed);
        using (Pack pack = Pack.Open(packed))
        {
            Assert.Equal(PackEntryKind.Settings, pack.Find("settings/pace.json").Kind);
        }

        string assets = Path.Combine(_game, "build", "assets");
        Directory.CreateDirectory(assets);
        using (World played = World.Create(new WorldSetup { Assets = new AssetSetup(assets) }))
        {
            Register(played);
            played.MountPack(packed);
            (Pack held, PackEntryKind kind) = Assert.NotNull(played.Packed("settings/pace.json"));
            Assert.Equal(PackEntryKind.Settings, kind);
            played.UseSettings("pace", System.Text.Encoding.UTF8.GetString(held.Read("settings/pace.json")!));
            Assert.Equal(11, Now(played).Steps);
        }

        File.WriteAllText(FileOf, "not json");
        string broken = Path.Combine(_game, "broken", Pack.Main);
        Built(editor, broken);
        using (Pack pack = Pack.Open(broken))
        {
            Assert.Equal(PackEntryKind.None, pack.Find("settings/pace.json").Kind);
        }

        Assert.Contains(editor.Pack.Last!.Notes, note => note.StartsWith("settings/pace.json could not be read, so a game playing from the pack has Pace as they start", StringComparison.Ordinal));
    }

    /// <summary>A pack built at <paramref name="path"/>, once what it waits for has landed.</summary>
    private static void Built(EditorViewModel editor, string path)
    {
        editor.Pack.Start(path);
        editor.Pack.Pump();
        for (int round = 0; round < 2; round++)
        {
            editor.Textures.Finish();
            editor.Models.Finish();
            editor.Clips.Finish();
            editor.Variants.Finish();
            editor.Show();
        }

        editor.Pack.Finish();
        Assert.True(editor.Pack.Last?.Written is not null, string.Join("; ", editor.Pack.Last?.Notes ?? []));
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
