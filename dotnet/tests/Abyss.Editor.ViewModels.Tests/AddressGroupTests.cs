using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Groups and addressable folders in the editor: Window > Addressables as groups, each with its pack,
/// made, renamed and deleted, an entry moved between them or a file added by dropping it; a folder's
/// Addressable row and the grayed one of a file inside it; and a folder's sidecar going with it.
/// </summary>
public sealed class AddressGroupTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-address-groups-{Guid.NewGuid():N}");

    public AddressGroupTests()
    {
        foreach (string file in new[] { "assets/enemies/grunt.prefab", "assets/enemies/fast/runner.prefab", "assets/bosses/boss.prefab", "assets/textures/stone.png", "assets/scenes/level2.scene" })
        {
            string full = Path.Combine(_game, file);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, "x");
        }
    }

    private string Assets => Path.Combine(_game, "assets");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private AddressablesViewModel Window(AssetDatabase database) => new(() => database, () => _game);

    /// <summary>
    /// The groups are listed the default first, then the game's file's, then any a file names, each
    /// with the pack it is built into; a folder is one row with its files under it; and the search
    /// finds by a group's name too.
    /// </summary>
    [Fact]
    public void GroupsAreListedWithTheirPacksAndFolders()
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        var settings = new AddressableSettings();
        settings.Add("Level 2");
        settings.Add("Empty");
        settings.Write(_game);
        database.SetAddress("textures/stone.png", new AssetAddress("stone"));
        database.SetAddress("enemies", new AssetAddress("enemies", ["wave1"], "Enemies"));
        database.SetAddress("scenes/level2.scene", new AssetAddress("level 2", null, "Level 2"));
        AddressablesViewModel window = Window(database);

        Assert.Equal([AssetAddress.DefaultGroup, "Level 2", "Empty", "Enemies"], window.Groups.Select(group => group.Name));
        Assert.Equal([Pack.Main, "level2.abypack", "empty.abypack", "enemies.abypack"], window.Groups.Select(group => group.Pack));
        Assert.True(window.Groups[0].IsDefault);
        Assert.False(window.Groups[1].IsDefault);
        Assert.Empty(window.Groups[2].Rows);
        Assert.Equal(4, window.Count);

        AddressRow enemies = Assert.Single(window.Groups[3].Rows);
        Assert.True(enemies.Folder);
        Assert.Equal(("enemies", "enemies"), (enemies.Address, enemies.Path));
        Assert.Equal(["enemies/fast/runner.prefab", "enemies/grunt.prefab"], enemies.Inside.Select(row => row.Address));
        Assert.All(enemies.Inside, row => Assert.Equal(["wave1"], row.Labels));
        Assert.Equal(["stone", "level 2", "enemies"], window.Rows.Select(row => row.Address));

        window.Search = "runner";
        AddressRow found = Assert.Single(window.Groups[3].Rows);
        Assert.Equal(["enemies/fast/runner.prefab"], found.Inside.Select(row => row.Path));
        Assert.Empty(window.Groups[0].Rows);

        window.Search = "level 2";
        Assert.Single(window.Groups[1].Rows);
        window.Search = "enemies";
        Assert.Equal(2, Assert.Single(window.Groups[3].Rows).Inside.Count);
    }

    /// <summary>
    /// New Group makes one numbered after any of its name; a group renamed takes what is in it, in its
    /// sidecars, and keeps its place; one deleted sends what was in it to the default; the default is
    /// neither renamed nor deleted, nor a group given a name another has.
    /// </summary>
    [Fact]
    public void GroupsAreMadeRenamedAndDeleted()
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        AddressablesViewModel window = Window(database);

        Assert.Equal(AddressablesViewModel.NewGroupName, window.NewGroup());
        Assert.Equal("New Group 2", window.NewGroup());
        Assert.Equal(["New Group", "New Group 2"], AddressableSettings.Read(_game).Groups);

        database.SetAddress("bosses/boss.prefab", new AssetAddress("boss", null, "New Group"));
        Assert.True(window.Rename("New Group", " Bosses "));
        Assert.Equal(["Bosses", "New Group 2"], AddressableSettings.Read(_game).Groups);
        Assert.Equal("Bosses", AssetDatabase.Open(Assets).AddressOf("bosses/boss.prefab")!.Group);
        Assert.Equal([AssetAddress.DefaultGroup, "Bosses", "New Group 2"], window.Groups.Select(group => group.Name));

        Assert.False(window.Rename("Bosses", "New Group 2"));
        Assert.Equal("There is a group called New Group 2 already", window.Problem);
        Assert.False(window.Rename(AssetAddress.DefaultGroup, "Main"));
        Assert.NotNull(window.WhyNotRenamed(AssetAddress.DefaultGroup, "Main"));
        Assert.False(window.Rename("Bosses", "  "));
        Assert.True(window.Rename("Bosses", "Bosses"));
        Assert.Null(window.WhyNotRenamed("Bosses", "Bosses"));

        Assert.True(window.Delete("Bosses"));
        Assert.True(AssetDatabase.Open(Assets).AddressOf("bosses/boss.prefab")!.InDefault);
        Assert.Equal(["New Group 2"], AddressableSettings.Read(_game).Groups);
        Assert.False(window.Delete(AssetAddress.DefaultGroup));
        Assert.Equal("The default group is the main pack's, and cannot be deleted", window.Problem);

        var none = new AddressablesViewModel(() => database);
        Assert.Null(none.NewGroup());
        Assert.Equal("There is no game open, so it has no groups", none.Problem);
    }

    /// <summary>
    /// A group is made an add-on and a pack that ships with the game again, the window saying so, and
    /// keeps being one as it is renamed; one only a file names is listed as it is made one; and the
    /// default group, whose pack is the main one, is never one.
    /// </summary>
    [Fact]
    public void AGroupIsMadeAnAddOn()
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        AddressablesViewModel window = Window(database);
        window.NewGroup();

        Assert.True(window.SetAddOn("New Group", addOn: true));
        Assert.Equal(["New Group"], AddressableSettings.Read(_game).AddOns);
        Assert.True(window.Groups.Single(group => group.Name == "New Group").AddOn);
        Assert.True(window.Rename("New Group", "Bonus"));
        Assert.Equal(["Bonus"], AddressableSettings.Read(_game).AddOns);
        Assert.True(window.SetAddOn("Bonus", addOn: false));
        Assert.Empty(AddressableSettings.Read(_game).AddOns);
        Assert.False(window.Groups.Single(group => group.Name == "Bonus").AddOn);

        database.SetAddress("bosses/boss.prefab", new AssetAddress("boss", null, "Bosses"));
        Assert.True(window.SetAddOn("Bosses", addOn: true));
        Assert.Equal(["Bonus", "Bosses"], AddressableSettings.Read(_game).Groups);
        Assert.True(window.Delete("Bosses"));
        Assert.Empty(AddressableSettings.Read(_game).AddOns);

        Assert.False(window.SetAddOn(AssetAddress.DefaultGroup, addOn: true));
        Assert.Equal("The default group is the main pack's, which ships with the game", window.Problem);
        Assert.False(window.Groups[0].AddOn);
    }

    /// <summary>
    /// An entry is moved into a group, a folder taking its files; a file inside an addressable folder is
    /// not moved on its own, and one not addressable is not moved; a file or folder dropped on a group is
    /// made addressable in it, its path its address, or moved there if it is already.
    /// </summary>
    [Fact]
    public void EntriesAreMovedAndAdded()
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        AddressablesViewModel window = Window(database);
        database.SetAddress("enemies", new AssetAddress("enemies"));

        Assert.True(window.Move("enemies", "Enemies"));
        Assert.Equal("Enemies", database.AddressOf("enemies/grunt.prefab")!.Group);
        Assert.True(window.Move("enemies", "Enemies"));

        Assert.False(window.Move("enemies/grunt.prefab", "Other"));
        Assert.Equal("enemies/grunt.prefab is in its group through its folder, enemies", window.Problem);
        Assert.False(window.Move("textures/stone.png", "Other"));
        Assert.Equal("textures/stone.png is not addressable", window.Problem);

        Assert.True(window.Add("textures/stone.png", "Ground"));
        Assert.Equal(new AssetAddress("textures/stone.png", null, "Ground"), database.AddressOf("textures/stone.png"));
        Assert.True(window.Add("textures/stone.png", AssetAddress.DefaultGroup));
        Assert.True(database.AddressOf("textures/stone.png")!.InDefault);
        Assert.True(window.Add("bosses", "Bosses"));
        Assert.Equal("bosses/boss.prefab", database.AddressOf("bosses/boss.prefab")!.Address);
        Assert.False(window.Add("enemies/fast/runner.prefab", "Other"));
        Assert.False(window.Add("nothing.prefab", "Other"));
        Assert.NotNull(window.Problem);
    }

    /// <summary>
    /// A file inside an addressable folder is ticked through it, grayed: its address the folder's and
    /// its path inside, the folder's labels and group, and nothing of it changed from its row.
    /// </summary>
    [Fact]
    public void AFileInsideAFolderIsAddressableThroughIt()
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        var folder = new AddressViewModel(database, "enemies", _game);
        Assert.True(folder.IsFolder);
        Assert.Empty(folder.Inside);

        folder.Addressable = true;
        Assert.True(folder.AddLabel("wave1"));
        folder.Group = "Enemies";
        Assert.Equal(("enemies", "Enemies"), (folder.Address, folder.Group));
        Assert.Equal(["enemies/fast/runner.prefab", "enemies/grunt.prefab"], folder.Inside.Select(held => held.Path));
        Assert.Empty(folder.SharedWith);
        Assert.Null(folder.Found);
        Assert.Contains("Enemies", folder.Groups);
        Assert.Equal(AssetAddress.DefaultGroup, folder.Groups[0]);

        var grunt = new AddressViewModel(database, "enemies/grunt.prefab", _game);
        Assert.False(grunt.IsFolder);
        Assert.Equal("enemies", grunt.Through);
        Assert.True(grunt.Addressable);
        Assert.Equal("enemies/grunt.prefab", grunt.Address);
        Assert.Equal(["wave1"], grunt.Labels);
        Assert.Equal("Enemies", grunt.Group);
        Assert.False(grunt.CanSimplify);

        grunt.Addressable = false;
        Assert.False(grunt.Rename("grunt"));
        grunt.Toggle("wave1");
        Assert.False(grunt.AddLabel("more"));
        grunt.Group = AssetAddress.DefaultGroup;
        Assert.Equal(new AssetAddress("enemies/grunt.prefab", ["wave1"], "Enemies"), database.AddressOf("enemies/grunt.prefab"));

        folder.Addressable = false;
        Assert.Null(grunt.Through);
        Assert.False(grunt.Addressable);
    }

    /// <summary>A folder picked in the Project panel is inspected: its Addressable row, and every file under it.</summary>
    [Fact]
    public void AFolderPickedIsInspected()
    {
        var project = new ProjectViewModel();
        project.Scan(Assets, AssetDatabase.Open(Assets), []);

        project.Picked = project.FolderAt("assets/enemies");
        FolderInspectionViewModel folder = Assert.IsType<FolderInspectionViewModel>(project.Inspected);
        Assert.Equal(("Folder", "enemies"), (folder.Kind, folder.AssetPath));
        Assert.Equal("enemies", folder.Address?.Path);
        Assert.Equal(["enemies/fast/runner.prefab", "enemies/grunt.prefab"], folder.Files);

        project.Picked = project.FolderAt("assets");
        Assert.Null(project.Inspected);

        Assert.True(project.ShowFolder("enemies/fast"));
        Assert.Equal("assets/enemies/fast", Assert.Single(project.PickedItems).Path);
        Assert.False(project.ShowFolder("nowhere"));
    }

    /// <summary>A folder's sidecar goes with it, moved, renamed and deleted, so it keeps its address; a copy of it has none.</summary>
    [Fact]
    public void AFoldersSidecarGoesWithIt()
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        database.SetAddress("enemies", new AssetAddress("foes"));

        Assert.Null(AssetFiles.Rename(Assets, "enemies", "baddies", out string renamed));
        Assert.Equal("baddies", renamed);
        Assert.True(File.Exists(Path.Combine(Assets, "baddies.abyss")));
        Assert.False(File.Exists(Path.Combine(Assets, "enemies.abyss")));

        Assert.Null(AssetFiles.Move(Assets, "baddies", "bosses", out string moved));
        Assert.Equal("bosses/baddies", moved);
        database.Refresh();
        Assert.Equal("foes/grunt.prefab", database.AddressOf("bosses/baddies/grunt.prefab")?.Address);

        Assert.Null(AssetFiles.Copy(Assets, "bosses/baddies", string.Empty, null, out string copied, out _));
        database.Refresh();
        Assert.Null(database.AddressOf(copied + "/grunt.prefab"));

        // A sidecar left where a folder is going, from one that has gone, is not taken on.
        File.WriteAllText(Path.Combine(Assets, "taken.abyss"), "{}");
        Assert.NotNull(AssetFiles.Rename(Assets, copied, "taken", out _));

        var trashed = new List<string>();
        Assert.Null(AssetFiles.Delete(Assets, "bosses/baddies", path =>
        {
            trashed.Add(Path.GetFileName(path));
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
            else
            {
                File.Delete(path);
            }
        }));
        Assert.Equal(["baddies", "baddies.abyss"], trashed);
    }
}
