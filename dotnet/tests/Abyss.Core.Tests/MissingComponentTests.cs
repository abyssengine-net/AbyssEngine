using System.Runtime.InteropServices;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// A component no code declares any more keeps what it holds until one is declared by its name
/// again: kept on what carries it, written by a scene, and read from one.
/// </summary>
/// <remarks>
/// A component whose script is gone stays on what carries it, and what was written for a type no
/// longer there is kept. See <see cref="World.KeepMissing(ComponentId)"/>. <c>Bob</c> is the
/// game's component, as <see cref="ReloadTests"/> declares it before and after an edit.
/// </remarks>
public sealed class MissingComponentTests
{
    /// <summary>A prefab's identity, each half past 2^53, which a double would round.</summary>
    private static readonly AssetGuid Loot = AssetGuid.FromHalves(0xF00D_CAFE_1234_5679UL, 0xDEAD_BEEF_0BAD_F00DUL);

    /// <summary>A string table's identity, each half past 2^53 too.</summary>
    private static readonly AssetGuid Table = AssetGuid.FromHalves(0x9E37_79B9_7F4A_7C15UL, 0xBF58_476D_1CE4_E5B9UL);

    /// <summary>
    /// A component kept missing stays on everything that carries it, switched off or not, holding
    /// what it held; its name finds nothing and it is not offered to be added; and it is still
    /// called what it was, and found as missing by that.
    /// </summary>
    [Fact]
    public void AComponentKeptMissingStaysWithWhatItHolds()
    {
        using World world = World.Create();
        ComponentType<BobBefore> bob = BobBefore.Register(world);
        ulong one = Spawn(world, bob, new BobBefore { Height = 0.25f, Speed = 2f, Phase = 1.5f });
        ulong two = Spawn(world, bob, new BobBefore { Height = 0.5f, Speed = 3f });
        Assert.True(world.SetActive(two, false));

        Assert.Equal(2, world.KeepMissing(bob.Id));

        Assert.Equal(new BobBefore { Height = 0.25f, Speed = 2f, Phase = 1.5f }, Read(world, bob.Id, one));
        Assert.Equal(new BobBefore { Height = 0.5f, Speed = 3f }, Read(world, bob.Id, two));
        Assert.Null(world.ComponentByName("Bob"));
        Assert.DoesNotContain(world.AddableComponents(), addable => addable.Name == "Bob");
        Assert.Equal("Bob", world.NameOf(bob.Id));
        Assert.True(world.IsMissing(bob.Id));
        Assert.Equal(bob.Id, world.MissingNamed("Bob"));
        Assert.Equal([("Bob", bob.Id)], world.Missing);

        Assert.Equal(2, world.KeepMissing(bob.Id));
        Assert.Equal([("Bob", bob.Id)], world.Missing);

        // Taken off everything, nothing is kept for it any more.
        Assert.Equal(2, world.StripComponent(bob.Id));
        Assert.Empty(world.Missing);
    }

    /// <summary>
    /// Declared again, what was kept goes onto it by field name, as a rebuilt component's values
    /// do, and it is missing no more.
    /// </summary>
    [Fact]
    public void AComponentKeptMissingGoesBackOntoOneDeclaredByItsName()
    {
        using World world = World.Create();
        ComponentType<BobBefore> before = BobBefore.Register(world);
        ulong entity = Spawn(world, before, new BobBefore { Height = 0.25f, Speed = 2.75f });
        world.KeepMissing(before.Id);

        ComponentType<BobAfter> after = BobAfter.Register(world);
        ComponentMove move = world.MoveComponent(before.Id, after.Id);

        Assert.Equal(1, move.Entities);
        Assert.Equal(new BobAfter { Speed = 2, Height = 0.25f }, Read<BobAfter>(world, after.Id, entity));
        Assert.False(world.IsMissing(before.Id));
        Assert.Null(world.MissingNamed("Bob"));
        Assert.Empty(world.Missing);
    }

    /// <summary>A scene writes a component kept missing by its name, with what it holds.</summary>
    [Fact]
    public void ASceneWritesAComponentKeptMissingAsItHoldsIt()
    {
        using World world = World.Create();
        ComponentType<BobBefore> bob = BobBefore.Register(world);
        ulong entity = Spawn(world, bob, new BobBefore { Height = 0.25f, Speed = 2f, Phase = 1.5f });
        world.KeepMissing(bob.Id);

        SceneCapture captured = SceneFile.Capture(world, [entity]);
        SceneComponent written = Assert.Single(Assert.Single(captured.Document.Entities).Components, component => component.Name == "Bob");

        Assert.Empty(captured.Notes);
        Assert.Equal(["Height=0.25", "Phase=1.5", "Speed=2"], Said(written));
    }

    /// <summary>
    /// A scene opened while a component is kept missing is read into the one kept: every entity
    /// naming it carries the same component, and nothing new is made.
    /// </summary>
    [Fact]
    public void ASceneOpenedWhileAComponentIsKeptIsReadIntoIt()
    {
        using World world = World.Create();
        ComponentType<BobBefore> bob = BobBefore.Register(world);
        Spawn(world, bob, default);
        world.KeepMissing(bob.Id);

        SceneLoad load = SceneFile.Apply(world, Bobbed(new SceneField("Height", [0.5]), new SceneField("Speed", [3])));
        ulong entity = Assert.Single(load.Entities);

        Assert.Empty(load.Notes);
        Assert.Contains(bob.Id, world.ComponentsOf(entity));
        Assert.Equal(new BobBefore { Height = 0.5f, Speed = 3f }, Read(world, bob.Id, entity));
        Assert.Equal([("Bob", bob.Id)], world.Missing);
    }

    /// <summary>
    /// A scene naming a component nothing declares keeps what it holds on its entities, says so,
    /// and writes it back as it read it; and a component declared by that name later takes it, by
    /// field name, converted to what each field is declared as.
    /// </summary>
    [Fact]
    public void ASceneNamingAComponentNothingDeclaresKeepsWhatItHolds()
    {
        using World world = World.Create();
        world.Transform();
        world.GlobalTransform();

        // A tenth, which a double holds as the scene wrote it and a float does not; and three
        // values in one field.
        SceneLoad load = SceneFile.Apply(
            world,
            Bobbed(new SceneField("Height", [0.1]), new SceneField("Speed", [2.75]), new SceneField("Tint", [1, 0.5, 0.25])));
        ulong entity = Assert.Single(load.Entities);

        Assert.Equal(
            ["nothing in this world declares 'Bob', so what the scene holds of it is kept on its entities, and is its again once something does"],
            load.Notes);
        (string name, ComponentId kept) = Assert.Single(world.Missing);
        Assert.Equal("Bob", name);
        Assert.Contains(kept, world.ComponentsOf(entity));
        Assert.Null(world.ComponentByName("Bob"));

        SceneCapture captured = SceneFile.Capture(world, [entity]);
        Assert.Empty(captured.Notes);
        Assert.Equal(
            ["Height=0.1", "Speed=2.75", "Tint=1,0.5,0.25"],
            Said(Assert.Single(Assert.Single(captured.Document.Entities).Components, component => component.Name == "Bob")));

        ComponentType<BobAfter> after = BobAfter.Register(world);
        world.MoveComponent(kept, after.Id);

        Assert.Equal(new BobAfter { Speed = 2, Height = 0.1f }, Read<BobAfter>(world, after.Id, entity));
        Assert.Empty(world.Missing);
    }

    /// <summary>
    /// What a save compares a prefab's component with makes nothing to keep it in, though the
    /// prefab names one nothing declares: a save changes no world.
    /// </summary>
    [Fact]
    public void ASaveMakesNothingToKeep()
    {
        using World world = World.Create();
        world.Transform();
        world.GlobalTransform();
        ComponentType<BobBefore> bob = BobBefore.Register(world);

        var shelf = new Shelf(Prefabbed(new SceneField("Height", [0.5])));
        SceneId id = world.CreateScene();
        SceneFile.Apply(world, Instanced(shelf), id, AssetDatabase.Empty, shelf);

        // Taken out of the code and off everything: nothing is kept, and nothing is called Bob.
        world.StripComponent(bob.Id);
        SceneFile.Capture(world, SceneFile.EntitiesIn(world, id), AssetDatabase.Empty, shelf);

        Assert.Empty(world.Missing);
    }

    /// <summary>
    /// An entity naming a field the kept component lacks is given one with both, since a component
    /// cannot gain a field: each entity keeps all it named, and both are written by the one name.
    /// </summary>
    /// <remarks>
    /// The third entity names only what the first did, and is read into the second: the one with
    /// both holds it, so nothing more is made.
    /// </remarks>
    [Fact]
    public void AFieldTheKeptComponentLacksIsKeptToo()
    {
        using World world = World.Create();
        SceneDocument document = Scene(
            [new SceneField("Speed", [2])],
            [new SceneField("Height", [0.5]), new SceneField("Phase", [1.5])],
            [new SceneField("Speed", [3])]);

        SceneLoad load = SceneFile.Apply(world, document);

        Assert.Equal(2, world.Missing.Count);
        Assert.Equal(world.Missing[1].Id, world.MissingNamed("Bob"));

        SceneCapture captured = SceneFile.Capture(world, [.. load.Entities]);
        Assert.Empty(captured.Notes);
        Assert.Equal(
            [["Speed=2"], ["Height=0.5", "Phase=1.5"], ["Speed=3"]],
            captured.Document.Entities.Select(entity => Said(Assert.Single(entity.Components, component => component.Name == "Bob"))));
    }

    /// <summary>A field holding more values than the kept component's is kept whole, in one that holds them all.</summary>
    [Fact]
    public void AFieldHoldingMoreValuesIsKeptWhole()
    {
        using World world = World.Create();
        SceneDocument document = Scene([new SceneField("Tint", [1, 0.5])], [new SceneField("Tint", [1, 0.5, 0.25])]);

        SceneLoad load = SceneFile.Apply(world, document);
        SceneCapture captured = SceneFile.Capture(world, [.. load.Entities]);

        Assert.Equal(
            [["Tint=1,0.5"], ["Tint=1,0.5,0.25"]],
            captured.Document.Entities.Select(entity => Said(Assert.Single(entity.Components, component => component.Name == "Bob"))));
    }

    /// <summary>
    /// A scene naming a component nothing declares, whose fields name a prefab, a string of the game's and
    /// an entity, keeps each to its last bit, writes each back as the file, the string and the entity it
    /// read, and gives each to the component declared by that name later.
    /// </summary>
    [Fact]
    public void AKeptComponentsFilesStringsAndEntitiesAreKeptExactly()
    {
        using World world = World.Create();
        world.Transform();
        world.GlobalTransform();

        SceneDocument document = new();
        document.Entities.Add(new SceneEntity
        {
            Id = 1001,
            Name = "Holder",
            Components =
            [
                new SceneComponent
                {
                    Name = "Bob",
                    Fields =
                    [
                        SceneField.Prefab("Loot", Loot, "prefabs/loot.prefab"),
                        SceneField.Localizing("Title", Table, 7, "Menu.Play"),
                        SceneField.Naming("Target", 1002),
                    ],
                },
            ],
        });
        document.Entities.Add(new SceneEntity { Id = 1002, Name = "Target" });

        SceneLoad load = SceneFile.Apply(world, document);
        ComponentId kept = Assert.Single(world.Missing).Id;
        ulong holder = Assert.Single(load.Entities, entity => world.ComponentsOf(entity).Contains(kept));
        ulong target = Assert.Single(load.Entities, entity => entity != holder);

        SceneCapture captured = SceneFile.Capture(world, [.. load.Entities]);
        SceneComponent bob = Assert.Single(
            Assert.Single(captured.Document.Entities, entity => entity.Name == "Holder").Components,
            component => component.Name == "Bob");
        Assert.Equal(Loot, Field(bob, "Loot").Reference?.Guid);
        Assert.Equal((Table, 7u), Field(bob, "Title").Localized is { } said ? (said.Table, said.Entry) : default);
        SceneField pointing = Field(bob, "Target");
        Assert.True(pointing.Entity);
        Assert.Equal(Assert.Single(captured.Document.Entities, entity => entity.Name == "Target").Id, pointing.Values[0].ToUInt64());

        ComponentType<BobNaming> declared = BobNaming.Register(world);
        world.MoveComponent(kept, declared.Id);
        BobNaming given = Read<BobNaming>(world, declared.Id, holder);
        Assert.Equal(Loot, given.Loot.Id);
        Assert.Equal((Table, 7u), (given.Title.Table, given.Title.Entry));
        Assert.Equal(target, given.Target.Entity);
    }

    /// <summary>
    /// A field one entity wrote as numbers and another as a file is kept in one that names the file:
    /// the first kept is no place for it, as its doubles would round the file's identity.
    /// </summary>
    [Fact]
    public void AFieldNamingAFileAfterOneOfNumbersIsKeptExactly()
    {
        using World world = World.Create();
        SceneDocument document = Scene(
            [new SceneField("Loot", [3, 4])],
            [SceneField.Prefab("Loot", Loot, "prefabs/loot.prefab")]);

        SceneLoad load = SceneFile.Apply(world, document);
        SceneCapture captured = SceneFile.Capture(world, [.. load.Entities]);

        Assert.Equal(
            [null, Loot],
            captured.Document.Entities.Select(entity => Field(Assert.Single(entity.Components, component => component.Name == "Bob"), "Loot").Reference?.Guid));
    }

    private static SceneField Field(SceneComponent component, string name) =>
        Assert.Single(component.Fields, field => field.Name == name);

    /// <summary>A scene of an entity a list of fields, each entity's <c>Bob</c> holding them.</summary>
    private static SceneDocument Scene(params SceneField[][] entities)
    {
        var document = new SceneDocument();
        foreach (SceneField[] fields in entities)
        {
            document.Entities.Add(new SceneEntity { Components = [new SceneComponent { Name = "Bob", Fields = [.. fields] }] });
        }

        return document;
    }

    /// <summary>
    /// A component the scene wrote with nothing in it, every field at zero, is kept as that: there,
    /// and written by its name alone.
    /// </summary>
    [Fact]
    public void AComponentWrittenWithNothingInItIsKeptAsThat()
    {
        using World world = World.Create();

        SceneLoad load = SceneFile.Apply(world, Bobbed());
        ulong entity = Assert.Single(load.Entities);
        ComponentId kept = Assert.Single(world.Missing).Id;
        Assert.Contains(kept, world.ComponentsOf(entity));

        SceneCapture captured = SceneFile.Capture(world, [entity]);
        Assert.Empty(captured.Notes);
        Assert.Empty(Assert.Single(Assert.Single(captured.Document.Entities).Components, component => component.Name == "Bob").Fields);

        ComponentType<BobBefore> declared = BobBefore.Register(world);
        world.MoveComponent(kept, declared.Id);
        Assert.Equal(default, Read(world, declared.Id, entity));
    }

    /// <summary>
    /// A component kept from a scene while nothing declared it, declared later with field
    /// initializers, has each field the scene left out as a new one starts - its initializer, not
    /// zero - since a file leaves out what a load gives; and each the scene wrote, as written.
    /// </summary>
    /// <remarks>
    /// A build that fails as the editor opens keeps the game's components from the scene, and the
    /// build after brings them back.
    /// </remarks>
    [Fact]
    public void AFieldTheSceneLeftOutStartsAsItsDeclarationSays()
    {
        using World world = World.Create();
        world.Transform();
        world.GlobalTransform();

        SceneLoad load = SceneFile.Apply(world, Bobbed(new SceneField("Height", [0.5])));
        ulong entity = Assert.Single(load.Entities);
        ComponentId kept = Assert.Single(world.Missing).Id;

        ComponentType<BobStarting> declared = BobStarting.Register(world);
        world.MoveComponent(kept, declared.Id);

        BobStarting given = Read<BobStarting>(world, declared.Id, entity);
        Assert.Equal(new BobStarting { Height = 0.5f }, given);
        Assert.Equal((2.5f, 1f), (given.Speed, given.Phase));
    }

    /// <summary>
    /// A component holding an enum's value written as an object is not kept, as it is read through a
    /// type nothing here has; the note says why. A plain string is a text's, which one is kept as.
    /// </summary>
    [Fact]
    public void AComponentHoldingAnEnumIsNotKept()
    {
        using World world = World.Create();

        SceneLoad load = SceneFile.Apply(world, Bobbed(new SceneField("Height", [0.25]), new SceneField("Mood", [], "{\"Happy\":{\"level\":2}}")));
        ulong entity = Assert.Single(load.Entities);

        Assert.Equal(
            ["nothing in this world is called 'Bob', and what the scene holds of it is not all numbers, so it was not restored — register it before loading the scene"],
            load.Notes);
        Assert.Empty(world.Missing);
        Assert.DoesNotContain(world.ComponentsOf(entity), component => world.NameOf(component) == "Bob");
    }

    /// <summary>
    /// An untouched instance of a prefab holding a component nothing declares overrides nothing:
    /// the instance holds what the prefab does.
    /// </summary>
    [Fact]
    public void AnInstanceOfAPrefabWithAComponentNothingDeclaresOverridesNothing()
    {
        using World world = World.Create();
        world.Transform();
        world.GlobalTransform();

        var shelf = new Shelf(Prefabbed(new SceneField("Height", [0.5]), new SceneField("Speed", [3])));
        SceneId id = world.CreateScene();
        SceneFile.Apply(world, Instanced(shelf), id, AssetDatabase.Empty, shelf);
        Assert.Single(world.Missing);

        SceneCapture captured = SceneFile.Capture(world, SceneFile.EntitiesIn(world, id), AssetDatabase.Empty, shelf);
        SceneEntity written = Assert.Single(captured.Document.Entities);

        Assert.DoesNotContain(written.Components, component => component.Name == "Bob");
    }

    /// <summary>A prefab of one entity whose <c>Bob</c> holds these fields.</summary>
    private static SceneDocument Prefabbed(params SceneField[] fields)
    {
        var prefab = new SceneDocument();
        prefab.Entities.Add(new SceneEntity
        {
            Id = 1001,
            Name = "Bobber",
            Components = [new SceneComponent { Name = "Bob", Fields = [.. fields] }],
        });

        return prefab;
    }

    /// <summary>A scene holding one untouched instance of the shelf's prefab.</summary>
    private static SceneDocument Instanced(Shelf shelf)
    {
        var scene = new SceneDocument();
        scene.Assets.Add(new SceneAsset { Name = "bobber", Kind = SceneAssetKind.Prefab, Path = "prefabs/bobber.prefab", Guid = shelf.Id });
        scene.Entities.Add(new SceneEntity { Prefab = "bobber" });
        return scene;
    }

    /// <summary>A scene of one entity whose <c>Bob</c> holds these fields.</summary>
    private static SceneDocument Bobbed(params SceneField[] fields)
    {
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity { Components = [new SceneComponent { Name = "Bob", Fields = [.. fields] }] });
        return document;
    }

    /// <summary>A component's fields as a scene writes them, one <c>name=value</c> each, by name.</summary>
    private static string[] Said(SceneComponent component) =>
        [.. component.Fields
            .Select(field => $"{field.Name}={string.Join(',', field.Values.Select(value => value.ToString()))}")
            .Order(StringComparer.Ordinal)];

    private static ulong Spawn<T>(World world, ComponentType<T> component, T value)
        where T : unmanaged
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(component.Id), 1);
        batch.GetSpan<T>(0)[0] = value;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    private static T Read<T>(World world, ComponentId component, ulong entity)
        where T : unmanaged
    {
        var bytes = new byte[Marshal.SizeOf<T>()];
        world.ReadComponent(entity, component, bytes);
        return MemoryMarshal.Read<T>(bytes);
    }

    private static BobBefore Read(World world, ComponentId component, ulong entity) => Read<BobBefore>(world, component, entity);

    /// <summary>One prefab, by an identity made up for it.</summary>
    private sealed class Shelf(SceneDocument prefab) : IPrefabSource
    {
        public AssetGuid Id { get; } = new(Guid.NewGuid());

        public SceneDocument? Open(AssetGuid id, string? path, out string why)
        {
            why = id == Id ? string.Empty : "nothing on this shelf has that identity";
            return id == Id ? prefab : null;
        }
    }
}

/// <summary><c>Bob</c> declared with what it names: a prefab, a string of the game's and an entity.</summary>
[AbyssComponent(Name = "Bob")]
[StructLayout(LayoutKind.Sequential)]
public partial struct BobNaming
{
    /// <summary>What it drops.</summary>
    public PrefabRef Loot;

    /// <summary>What it is called on screen.</summary>
    public LocalizedString Title;

    /// <summary>What it follows.</summary>
    public EntityRef Target;
}

/// <summary><c>Bob</c> declared with what a new one starts as: a speed and a phase of its own.</summary>
[AbyssComponent(Name = "Bob")]
[StructLayout(LayoutKind.Sequential)]
public partial struct BobStarting
{
    /// <summary>How high.</summary>
    public float Height;

    /// <summary>How fast, unless a scene says otherwise.</summary>
    public float Speed = 2.5f;

    /// <summary>Where it is, unless a scene says otherwise.</summary>
    public float Phase = 1f;
}
