using System.Runtime.InteropServices;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// <c>Bob</c> after its height was renamed, saying what it was called:
/// <c>[FormerlySerializedAs("Height")] Lift</c>.
/// </summary>
[AbyssComponent(Name = "Bob")]
[StructLayout(LayoutKind.Sequential)]
public partial struct BobRenamed
{
    /// <summary>How high, as it is called now.</summary>
    [FormerlySerializedAs("Height")]
    public float Lift;

    /// <summary>How fast.</summary>
    public float Speed;

    /// <summary>Where it is.</summary>
    public float Phase;
}

/// <summary>
/// <c>Bob</c> once more, with a field given the old name back: <c>Height</c> is a field of its own again,
/// and <c>Lift</c> still says it was called <c>Height</c>.
/// </summary>
[AbyssComponent(Name = "Bob")]
[StructLayout(LayoutKind.Sequential)]
public partial struct BobGivenBack
{
    /// <summary>A new field, by the old name.</summary>
    public float Height;

    /// <summary>The renamed one.</summary>
    [FormerlySerializedAs("Height")]
    public float Lift;
}

/// <summary>A struct whose second field was renamed: <c>X</c> was <c>Y</c>.</summary>
public struct Pivot
{
    /// <summary>Across, which was called Y.</summary>
    [FormerlySerializedAs("Y")]
    public float X;

    /// <summary>Deep.</summary>
    public float Z;
}

/// <summary>A component holding a struct renamed as well: <c>Linear</c> was <c>Velocity</c>.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Swing
{
    /// <summary>Where it goes, which was called Velocity.</summary>
    [FormerlySerializedAs("Velocity")]
    public Pivot Linear;
}

/// <summary>
/// A field renamed keeps its value, by the old name <c>[FormerlySerializedAs]</c> gives it: across a
/// rebuild of the game's scripts, and when a scene or a prefab written before the rename is opened.
/// </summary>
/// <remarks>
/// Values follow their fields' names, so without it a field renamed starts again at zero, in the
/// running editor and in every scene that held it.
/// </remarks>
public sealed class FormerlySerializedAsTests
{
    /// <summary>
    /// The attribute comes back with the component's hints, a field inside a struct named under
    /// the struct's name as it is now.
    /// </summary>
    [Fact]
    public void TheAttributeComesBackAsTheFieldsOldNames()
    {
        using World world = World.Create();

        FieldHint lift = Assert.Single(world.HintsOf(BobRenamed.Register(world).Id));
        Assert.Equal("Lift", lift.Field);
        Assert.Equal(["Height"], lift.FormerNames);

        IReadOnlyList<FieldHint> swing = world.HintsOf(Swing.Register(world).Id);
        Assert.Equal(["Velocity"], swing.Single(hint => hint.Field == "Linear").FormerNames);
        Assert.Equal(["Linear.Y"], swing.Single(hint => hint.Field == "Linear.X").FormerNames);
    }

    /// <summary>
    /// A name is found where its field is now, the outermost rename first, so a struct renamed
    /// carries what is inside it and a field inside it renamed as well is found under both.
    /// </summary>
    [Fact]
    public void AFieldIsFoundByANameItHadBefore()
    {
        FieldHint[] hints =
        [
            new FieldHint("Linear.X") { FormerNames = ["Linear.Y"] },
            new FieldHint("Linear") { FormerNames = ["Velocity"] },
            new FieldHint("Health") { FormerNames = ["Hp", "Hitpoints"] },
        ];

        Assert.Equal("Health", FieldHint.Renamed(hints, "Hitpoints"));
        Assert.Equal("Health", FieldHint.Renamed(hints, "Hp"));
        Assert.Equal("Linear.X", FieldHint.Renamed(hints, "Velocity.Y"));
        Assert.Equal("Linear.Z", FieldHint.Renamed(hints, "Velocity.Z"));
        Assert.Equal("Linear.X", FieldHint.Renamed(hints, "Linear.Y"));

        Assert.Null(FieldHint.Renamed(hints, "Health"));
        Assert.Null(FieldHint.Renamed(hints, "Velocityless"));
        Assert.Null(FieldHint.Renamed([], "Hp"));
    }

    /// <summary>An old name that is no name is refused when a table written by hand is registered.</summary>
    [Fact]
    public void AnOldNameThatIsNoNameIsRefused()
    {
        using World world = World.Create();
        ComponentFieldSpec[] fields = [new("Lift", 0, FieldKind.F32, 1)];

        Assert.Throws<ArgumentException>(() => world.RegisterComponent<float>(fields, [new FieldHint("Lift") { FormerNames = [""] }], "Lifted"));
        Assert.Throws<ArgumentException>(() => world.RegisterComponent<float>(fields, [new FieldHint("Lift") { FormerNames = ["Height."] }], "Lifted"));
        world.RegisterComponent<float>(fields, [new FieldHint("Lift") { FormerNames = ["Height"] }], "Lifted");
    }

    /// <summary>
    /// A rebuild whose component renamed a field carries the value across, and says it did; the
    /// field is not among what was dropped.
    /// </summary>
    [Fact]
    public void AReloadCarriesAValueAcrossARename()
    {
        using World world = World.Create();
        ComponentType<BobBefore> before = BobBefore.Register(world);
        ulong entity = Spawn(world, before, new BobBefore { Height = 0.25f, Speed = 2f, Phase = 1f });
        ComponentType<BobRenamed> after = BobRenamed.Register(world);

        ComponentMove move = world.MoveComponent(before.Id, after.Id);

        Assert.Equal([("Height", "Lift")], move.Renamed);
        Assert.Empty(move.Dropped);
        Assert.Equal(new BobRenamed { Lift = 0.25f, Speed = 2f, Phase = 1f }, Read(world, after, entity));
        Assert.Equal((0, FieldKind.F32), move.Find(0));
    }

    /// <summary>A scene written before the rename opens with its values where the fields are now.</summary>
    [Fact]
    public void ASceneWrittenBeforeTheRenameOpensWithItsValues()
    {
        using World world = World.Create();
        ComponentType<BobRenamed> bob = BobRenamed.Register(world);
        ComponentType<Swing> swing = Swing.Register(world);

        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Components =
            [
                new SceneComponent { Name = "Bob", Fields = [new SceneField("Height", [0.5]), new SceneField("Speed", [3])] },
                new SceneComponent { Name = "Swing", Fields = [new SceneField("Velocity.Y", [7]), new SceneField("Velocity.Z", [9])] },
            ],
        });

        SceneLoad load = SceneFile.Apply(world, document);
        ulong entity = Assert.Single(load.Entities);

        Assert.Empty(load.Notes);
        Assert.Equal(new BobRenamed { Lift = 0.5f, Speed = 3f }, Read(world, bob, entity));
        Assert.Equal(new Swing { Linear = new Pivot { X = 7f, Z = 9f } }, Read(world, swing, entity));
    }

    /// <summary>
    /// A file that names the field as it is now is read by the names it holds: the old name is not
    /// asked about, and is passed over without a note, since a file written after the rename is
    /// current and the value it holds for the field is under the name it has now.
    /// </summary>
    [Fact]
    public void AFileNamingTheFieldAsItIsNowIsReadByItsNames()
    {
        using World world = World.Create();
        ComponentType<BobRenamed> bob = BobRenamed.Register(world);

        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Components =
            [
                new SceneComponent { Name = "Bob", Fields = [new SceneField("Lift", [2]), new SceneField("Height", [1])] },
            ],
        });

        SceneLoad load = SceneFile.Apply(world, document);

        Assert.Equal(2f, Read(world, bob, Assert.Single(load.Entities)).Lift);
        Assert.Empty(load.Notes);
    }

    /// <summary>A field given the old name back is its own field, in a file as in a reload.</summary>
    [Fact]
    public void AFieldGivenTheOldNameBackIsItsOwnField()
    {
        using World world = World.Create();
        ComponentType<BobGivenBack> bob = BobGivenBack.Register(world);

        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Components = [new SceneComponent { Name = "Bob", Fields = [new SceneField("Height", [0.5])] }],
        });

        SceneLoad load = SceneFile.Apply(world, document);

        Assert.Empty(load.Notes);
        Assert.Equal(new BobGivenBack { Height = 0.5f, Lift = 0f }, Read(world, bob, Assert.Single(load.Entities)));
    }

    /// <summary>
    /// An instance of a prefab written before the rename is not an override of it: the instance's
    /// value came from the prefab's old name, and saving the scene writes nothing for it.
    /// </summary>
    [Fact]
    public void AnInstanceOfAPrefabWrittenBeforeTheRenameOverridesNothing()
    {
        using World world = World.Create();
        world.Transform();
        world.GlobalTransform();
        BobRenamed.Register(world);

        var prefab = new SceneDocument();
        prefab.Entities.Add(new SceneEntity
        {
            Id = 1001,
            Name = "Bobber",
            Components = [new SceneComponent { Name = "Bob", Fields = [new SceneField("Height", [0.5]), new SceneField("Speed", [3]), new SceneField("Phase", [0])] }],
        });

        var shelf = new Shelf(prefab);
        var scene = new SceneDocument();
        scene.Assets.Add(new SceneAsset { Name = "bobber", Kind = SceneAssetKind.Prefab, Path = "prefabs/bobber.prefab", Guid = shelf.Id });
        scene.Entities.Add(new SceneEntity { Prefab = "bobber" });

        SceneId id = world.CreateScene();
        SceneLoad load = SceneFile.Apply(world, scene, id, AssetDatabase.Empty, shelf);
        Assert.Empty(load.Notes);

        SceneCapture captured = SceneFile.Capture(world, SceneFile.EntitiesIn(world, id), AssetDatabase.Empty, shelf);
        SceneEntity written = Assert.Single(captured.Document.Entities);

        Assert.DoesNotContain(written.Components, component => component.Name == "Bob");
    }

    /// <summary>
    /// An instance written after the rename, overriding the field of a prefab written before it,
    /// holds its own value, and the prefab's under the old name is passed over without a note:
    /// nothing was lost.
    /// </summary>
    [Fact]
    public void AnInstanceOverridingAFieldAPrefabHoldsUnderItsOldNameSaysNothingIsLost()
    {
        using World world = World.Create();
        world.Transform();
        world.GlobalTransform();
        ComponentType<BobRenamed> bob = BobRenamed.Register(world);

        var prefab = new SceneDocument();
        prefab.Entities.Add(new SceneEntity
        {
            Id = 1001,
            Name = "Bobber",
            Components = [new SceneComponent { Name = "Bob", Fields = [new SceneField("Height", [0.5]), new SceneField("Speed", [3])] }],
        });

        var shelf = new Shelf(prefab);
        var scene = new SceneDocument();
        scene.Assets.Add(new SceneAsset { Name = "bobber", Kind = SceneAssetKind.Prefab, Path = "prefabs/bobber.prefab", Guid = shelf.Id });
        scene.Entities.Add(new SceneEntity
        {
            Prefab = "bobber",
            Components = [new SceneComponent { Name = "Bob", Fields = [new SceneField("Lift", [0.75])] }],
        });

        SceneId id = world.CreateScene();
        SceneLoad load = SceneFile.Apply(world, scene, id, AssetDatabase.Empty, shelf);

        Assert.Equal(new BobRenamed { Lift = 0.75f, Speed = 3f }, Read(world, bob, Assert.Single(load.Entities)));
        Assert.Empty(load.Notes);
    }

    /// <summary>
    /// A prefab that names a field by both names is read by the name it has now, at a save as at a
    /// load: its instance, untouched, overrides nothing.
    /// </summary>
    [Fact]
    public void APrefabNamingAFieldByBothNamesIsComparedByTheOneItHasNow()
    {
        using World world = World.Create();
        world.Transform();
        world.GlobalTransform();
        ComponentType<BobRenamed> bob = BobRenamed.Register(world);

        var prefab = new SceneDocument();
        prefab.Entities.Add(new SceneEntity
        {
            Id = 1001,
            Name = "Bobber",
            Components = [new SceneComponent { Name = "Bob", Fields = [new SceneField("Height", [0.5]), new SceneField("Lift", [0.75])] }],
        });

        var shelf = new Shelf(prefab);
        var scene = new SceneDocument();
        scene.Assets.Add(new SceneAsset { Name = "bobber", Kind = SceneAssetKind.Prefab, Path = "prefabs/bobber.prefab", Guid = shelf.Id });
        scene.Entities.Add(new SceneEntity { Prefab = "bobber" });

        SceneId id = world.CreateScene();
        SceneLoad load = SceneFile.Apply(world, scene, id, AssetDatabase.Empty, shelf);
        Assert.Equal(0.75f, Read(world, bob, Assert.Single(load.Entities)).Lift);

        SceneCapture captured = SceneFile.Capture(world, SceneFile.EntitiesIn(world, id), AssetDatabase.Empty, shelf);

        Assert.DoesNotContain(Assert.Single(captured.Document.Entities).Components, component => component.Name == "Bob");
    }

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

    private static T Read<T>(World world, ComponentType<T> component, ulong entity)
        where T : unmanaged
    {
        var bytes = new byte[Marshal.SizeOf<T>()];
        world.ReadComponent(entity, component.Id, bytes);
        return MemoryMarshal.Read<T>(bytes);
    }
}
