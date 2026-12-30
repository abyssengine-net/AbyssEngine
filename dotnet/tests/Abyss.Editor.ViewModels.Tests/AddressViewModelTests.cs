using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Addressable row under an asset's header - the tick, the address, Simplify and the labels,
/// each written to the sidecar at once - Window > Addressables listing every address, and a field
/// naming a prefab as the inspector's slot holds it.
/// </summary>
public sealed class AddressViewModelTests : IDisposable
{
    private const ulong Entity = 1;

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-address-vm-{Guid.NewGuid():N}");

    public AddressViewModelTests()
    {
        foreach (string file in new[] { "assets/prefabs/enemy.prefab", "assets/prefabs/boss.prefab", "assets/models/rock.gltf", "assets/textures/stone.png", "assets/materials/red.mat", "assets/scenes/level.scene", "assets/localization/dialogs.strings", "assets/videos/intro.mp4", "assets/fonts/round.ttf", "assets/notes.txt", "scripts/Mover.cs", "shaders/glow.wgsl" })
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

    /// <summary>
    /// Ticked, a file's address is its path, which can be typed over - trimmed, nothing typed putting
    /// the path back - or Simplified to its name; unticked, it has none. Each is in the sidecar at once.
    /// </summary>
    [Fact]
    public void TickedAnAddressIsThePathTypedOverOrSimplified()
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        var row = new AddressViewModel(database, "prefabs/enemy.prefab");
        Assert.False(row.Addressable);
        Assert.False(row.CanSimplify);
        Assert.Equal("prefabs/enemy.prefab", row.Address);
        Assert.False(row.Rename("enemy"));

        row.Addressable = true;
        Assert.Equal("prefabs/enemy.prefab", AssetDatabase.Open(Assets).AddressOf("prefabs/enemy.prefab")!.Address);
        Assert.True(row.CanSimplify);
        Assert.Equal("enemy", row.Simplified);

        row.Simplify();
        Assert.Equal("enemy", row.Address);
        Assert.False(row.CanSimplify);

        Assert.True(row.Rename("  the enemy "));
        Assert.Equal("the enemy", AssetDatabase.Open(Assets).AddressOf("prefabs/enemy.prefab")!.Address);

        Assert.True(row.Rename(""));
        Assert.Equal("prefabs/enemy.prefab", row.Address);

        int version = database.AddressVersion;
        Assert.True(row.Rename("prefabs/enemy.prefab"));
        Assert.Equal(version, database.AddressVersion);

        row.Addressable = false;
        Assert.Null(AssetDatabase.Open(Assets).AddressOf("prefabs/enemy.prefab"));
        row.Addressable = false;
        Assert.Equal(version + 1, database.AddressVersion);
    }

    /// <summary>An address with # in it is refused, saying why, and the one before is kept; the next change clears what was said.</summary>
    [Fact]
    public void AnAddressWithAHashIsRefused()
    {
        var row = new AddressViewModel(AssetDatabase.Open(Assets), "prefabs/enemy.prefab") { Addressable = true };

        Assert.False(row.Rename("enemy#1"));
        Assert.Equal("'enemy#1' was not kept: an address cannot hold #, which names a piece of a file after it", row.Problem);
        Assert.Equal("prefabs/enemy.prefab", row.Address);

        Assert.True(row.Rename("enemy"));
        Assert.Null(row.Problem);
    }

    /// <summary>
    /// Labels are ticked and unticked from every label the project's files have, and a new one given
    /// joins them; nothing typed, or a label it has, changes nothing.
    /// </summary>
    [Fact]
    public void LabelsComeFromTheProjectAndNewOnesJoinIt()
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        var boss = new AddressViewModel(database, "prefabs/boss.prefab") { Addressable = true };
        Assert.True(boss.AddLabel("wave2"));
        var row = new AddressViewModel(database, "prefabs/enemy.prefab");

        Assert.False(row.AddLabel("wave1"));
        row.Toggle("wave2");
        Assert.Empty(row.Labels);

        row.Addressable = true;
        Assert.Equal(["wave2"], row.AllLabels);

        row.Toggle("wave2");
        Assert.True(row.AddLabel(" wave1 "));
        Assert.True(row.AddLabel("wave1"));
        Assert.False(row.AddLabel("  "));
        Assert.Equal(["wave1", "wave2"], row.Labels);
        Assert.Equal(["wave1", "wave2"], AssetDatabase.Open(Assets).AddressOf("prefabs/enemy.prefab")!.Labels);

        row.Toggle("wave2");
        Assert.Equal(["wave1"], row.Labels);
        boss.Toggle("wave2");
        Assert.Equal(["wave1"], row.AllLabels);

        row.Addressable = false;
        Assert.Empty(row.Labels);
        row.Addressable = true;
        Assert.Empty(row.Labels);
    }

    /// <summary>
    /// An address another file has, or another file's path, is refused as a file is given it, saying
    /// why; and one a file came to have by other means - its sidecar written by hand, a folder ticked -
    /// is said on each file a build refuses it on.
    /// </summary>
    [Fact]
    public void AnAddressAnotherFileHasIsRefusedAndSaid()
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        var enemy = new AddressViewModel(database, "prefabs/enemy.prefab") { Addressable = true };
        var boss = new AddressViewModel(database, "prefabs/boss.prefab") { Addressable = true };
        Assert.Null(enemy.Refused);

        Assert.True(enemy.Rename("thing"));
        Assert.False(boss.Rename("thing"));
        Assert.Equal("'thing' was not kept: prefabs/enemy.prefab has it", boss.Problem);
        Assert.False(boss.Rename("Textures/Stone.png"));
        Assert.Equal("'Textures/Stone.png' was not kept: it is another file's path", boss.Problem);
        Assert.True(boss.Rename("prefabs/BOSS.prefab"));

        Assert.True(database.SetAddress("prefabs/boss.prefab", new AssetAddress("thing")));
        Assert.Equal(("prefabs/boss.prefab has this address too, so the game does not build", "prefabs/enemy.prefab has this address too, so the game does not build"), (enemy.Refused, boss.Refused));
        Assert.True(database.SetAddress("prefabs/boss.prefab", new AssetAddress("textures/stone.png")));
        Assert.Equal(((string?)null, "This address is another file's path, so the game does not build"), (enemy.Refused, boss.Refused));

        boss.Addressable = false;
        Assert.Null(boss.Refused);
    }

    /// <summary>A sidecar that cannot be written is said, and nothing changes.</summary>
    [Fact]
    public void ASidecarThatCannotBeWrittenIsSaid()
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        string sidecar = AssetDatabase.SidecarFor(Path.Combine(Assets, "prefabs", "enemy.prefab"));
        File.SetAttributes(sidecar, FileAttributes.ReadOnly);
        try
        {
            var row = new AddressViewModel(database, "prefabs/enemy.prefab") { Addressable = true };

            Assert.False(row.Addressable);
            Assert.Contains("could not be written", row.Problem, StringComparison.Ordinal);
        }
        finally
        {
            File.SetAttributes(sidecar, FileAttributes.Normal);
        }
    }

    /// <summary>
    /// What a pack holds is inspected with its Addressable row - an image, a model, a material, a
    /// prefab, a scene, a string table, a video and a font, though one that cannot be read - and a script, a
    /// shader and a file of no kind are not.
    /// </summary>
    [Fact]
    public void WhatAPackHoldsHasAnAddressRow()
    {
        var project = new ProjectViewModel { ShadersFolder = "shaders" };
        project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts", "shaders"]);

        AddressViewModel? Of(string path)
        {
            string folder = Path.GetDirectoryName(path)!.Replace('\\', '/');
            project.OpenFolder(project.FolderAt(folder)!);
            project.Picked = project.Entries.Single(entry => entry.Path == path);
            return project.Inspected?.Address;
        }

        Assert.Equal("prefabs/enemy.prefab", Of("assets/prefabs/enemy.prefab")?.Path);
        Assert.Equal("models/rock.gltf", Of("assets/models/rock.gltf")?.Path);
        Assert.Equal("textures/stone.png", Of("assets/textures/stone.png")?.Path);
        Assert.Equal("materials/red.mat", Of("assets/materials/red.mat")?.Path);
        Assert.Equal("scenes/level.scene", Of("assets/scenes/level.scene")?.Path);
        Assert.Equal("localization/dialogs.strings", Of("assets/localization/dialogs.strings")?.Path);
        Assert.Equal("videos/intro.mp4", Of("assets/videos/intro.mp4")?.Path);
        Assert.Equal("fonts/round.ttf", Of("assets/fonts/round.ttf")?.Path);
        Assert.Null(Of("assets/notes.txt"));
        Assert.Null(Of("scripts/Mover.cs"));
        Assert.Null(Of("shaders/glow.wgsl"));
    }

    /// <summary>
    /// Window > Addressables lists every addressable file by address and then path, an address two
    /// have marked with why a build refuses it; searched by address, file or label, case aside; and
    /// listed again when an address changes, wherever it changed.
    /// </summary>
    [Fact]
    public void TheWindowListsSearchesAndFollowsEveryAddress()
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        var window = new AddressablesViewModel(() => database);
        Assert.Equal(0, window.Count);
        Assert.Empty(window.Rows);

        database.SetAddress("prefabs/enemy.prefab", new AssetAddress("thing", ["Wave1"]));
        database.SetAddress("prefabs/boss.prefab", new AssetAddress("thing"));
        database.SetAddress("textures/stone.png", new AssetAddress("Alpha", ["ground"]));

        Assert.Equal(3, window.Count);
        Assert.Equal(
            [
                new AddressRow("Alpha", "textures/stone.png", ["ground"], null),
                new AddressRow("thing", "prefabs/boss.prefab", [], "prefabs/enemy.prefab has this address too, so the game does not build"),
                new AddressRow("thing", "prefabs/enemy.prefab", ["Wave1"], "prefabs/boss.prefab has this address too, so the game does not build"),
            ],
            window.Rows,
            (first, second) => first.Address == second.Address && first.Path == second.Path && first.Refused == second.Refused && first.Labels.SequenceEqual(second.Labels));

        window.Search = "WAVE";
        Assert.Equal(["prefabs/enemy.prefab"], window.Rows.Select(row => row.Path));
        window.Search = "stone";
        Assert.Equal(["textures/stone.png"], window.Rows.Select(row => row.Path));
        window.Search = "alp";
        Assert.Equal(["textures/stone.png"], window.Rows.Select(row => row.Path));
        window.Search = "nothing";
        Assert.Empty(window.Rows);
        Assert.Equal(3, window.Count);

        window.Search = " ";
        new AddressViewModel(database, "prefabs/boss.prefab").Addressable = false;
        Assert.Equal(["textures/stone.png", "prefabs/enemy.prefab"], window.Rows.Select(row => row.Path));
        Assert.Null(window.Rows.ElementAt(1).Refused);

        AssetDatabase other = AssetDatabase.Open(Assets);
        database = other;
        Assert.Equal(2, window.Count);
    }

    /// <summary>A component holding a <see cref="PrefabRef"/> and a number, as the world describes it.</summary>
    private static ComponentSnapshot Spawner(ulong low, ulong high, bool hinted = true) =>
        Snapshots.Described(
            9,
            "Spawner",
            24,
            Snapshots.Field("Every", 0, 2),
            new FieldSnapshot("Enemy", 8, FieldKind.U64, [FieldValue.Whole(low), FieldValue.Whole(high)])) with
        {
            Hints = hinted ? [new FieldHint("Enemy") { Asset = FieldAsset.Prefab }] : [],
        };

    private static FieldViewModel Row(InspectorViewModel inspector, string row) =>
        inspector.Components.Single(each => each.Name == "Spawner").Fields.Single(field => field.Name == row);

    /// <summary>
    /// A field naming a prefab is a row that knows it, holding the reference its two numbers make;
    /// set, both are written as one change, undone at once; a row that is not one cannot be.
    /// </summary>
    [Fact]
    public void AReferenceRowHoldsAPrefabAndIsSetAsOneChange()
    {
        var lamp = new PrefabRef(new AssetGuid(Guid.NewGuid()));
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: Entity, components: [Spawner(lamp.Low, lamp.High)]));
        List<Change> changes = Changes.All(inspector);

        FieldViewModel enemy = Row(inspector, "Enemy");
        Assert.Equal(FieldAsset.Prefab, enemy.Asset);
        Assert.Equal(lamp.Id, enemy.Referenced);
        Assert.Equal(FieldAsset.None, Row(inspector, "Every").Asset);
        Assert.Null(Row(inspector, "Every").Referenced);
        Assert.False(Row(inspector, "Every").Refer(AssetGuid.None));

        var post = new PrefabRef(new AssetGuid(Guid.NewGuid()));
        Assert.True(enemy.Refer(post.Id));

        ManyChange change = Assert.IsType<ManyChange>(Assert.Single(changes));
        List<FieldEdit> after = [.. change.Changes.Cast<FieldChange>().Select(each => each.After)];
        Assert.Equal([FieldValue.Whole(post.Low), FieldValue.Whole(post.High)], after.Select(edit => edit.Value));
        Assert.Equal([8, 16], after.Select(edit => edit.Offset));
        Assert.Equal(post.Id, enemy.Referenced);

        Assert.True(enemy.Refer(AssetGuid.None));
        Assert.Equal(AssetGuid.None, enemy.Referenced);

        // A field naming a sound clip is a reference row the same way, whatever kind of file it names.
        var clip = new PrefabRef(new AssetGuid(Guid.NewGuid()));
        var sounding = new InspectorViewModel();
        sounding.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: Entity, components: [Spawner(lamp.Low, lamp.High) with { Hints = [new FieldHint("Enemy") { Asset = FieldAsset.Audio }] }]));
        FieldViewModel sound = Row(sounding, "Enemy");
        Assert.Equal((FieldAsset.Audio, lamp.Id), (sound.Asset, sound.Referenced));
        Assert.True(sound.Refer(clip.Id));
        Assert.Equal(clip.Id, sound.Referenced);

        var plain = new InspectorViewModel();
        plain.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: Entity, components: [Spawner(lamp.Low, lamp.High, hinted: false)]));
        Assert.Equal(FieldAsset.None, Row(plain, "Enemy").Asset);
        Assert.Null(Row(plain, "Enemy").Referenced);
        Assert.False(Row(plain, "Enemy").Refer(post.Id));
    }
}
