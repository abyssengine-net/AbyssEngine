using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A Rust component's field renamed keeps its value, as a C# one's does: the engine says what its
/// fields were called — <c>#[reflect(@FormerlySerializedAs("..."))]</c>, see
/// <c>abyss_core::hint</c> — and a scene reads them by the rule a C# field's old names are read.
/// </summary>
/// <remarks>
/// <para>
/// The engine's own library declares no component with a field renamed, so these stand in
/// for a game's with Bevy's <c>DirectionalLight</c>, told what the engine would say of one
/// (<see cref="World.SayHints"/>): its <c>illuminance</c> was <c>brightness</c>, a number,
/// and its <c>color</c> was <c>colour</c>, an enum. What the engine says of a real one is proven
/// on the Rust side, across the boundary included.
/// </para>
/// </remarks>
public sealed class RustFormerNameTests
{
    private const string Orange = "{\"Srgba\":{\"red\":1.0,\"green\":0.5,\"blue\":0.0,\"alpha\":1.0}}";
    private const string Blue = "{\"Srgba\":{\"red\":0.0,\"green\":0.0,\"blue\":1.0,\"alpha\":1.0}}";

    /// <summary>
    /// The engine's answer becomes one hint a field, in the order its fields are declared, holding
    /// all it says — the shape the generator gives a C# component's.
    /// </summary>
    [Fact]
    public void TheEnginesAnswerIsOneHintAField()
    {
        FieldHint[] hints = FieldHint.FromEngine(
            """
            [{"field":"radius","tooltip":"How far.","was":"distance"},
             {"field":"speed","range":[0.0,10.0]},
             {"field":"center.x","hidden":true,"was":"center.left"},
             {"field":"glow","color":{"alpha":false,"hdr":true}},
             {"field":"clip","asset":"audio"},
             {"field":"spawn","asset":"prefab"},
             {"field":"image","asset":"texture"}]
            """);

        Assert.Equal(
            [
                new FieldHint("radius") { Tooltip = "How far.", FormerNames = ["distance"] },
                new FieldHint("speed") { Range = new FieldRange(0, 10) },
                new FieldHint("center.x") { Hidden = true, FormerNames = ["center.left"] },
                new FieldHint("glow") { Color = new FieldColor(ShowAlpha: false, Hdr: true) },
                new FieldHint("clip") { Asset = FieldAsset.Audio },
                new FieldHint("spawn") { Asset = FieldAsset.Prefab },
                new FieldHint("image"),
            ],
            hints,
            Same);
        Assert.Empty(FieldHint.FromEngine("[]"));

        // A record's list compares by reference, so the names are compared as lists.
        static bool Same(FieldHint expected, FieldHint actual) =>
            expected with { FormerNames = [] } == actual with { FormerNames = [] }
            && expected.FormerNames.SequenceEqual(actual.FormerNames);
    }

    /// <summary>
    /// A component Bevy declared is asked of the engine, which says nothing of one whose fields say
    /// nothing; an id that names nothing is refused, as the engine's other answers about one are.
    /// </summary>
    [Fact]
    public void BevysComponentsSayNothingOfTheirFields()
    {
        using World world = World.Create();

        Assert.Empty(world.HintsOf(world.LayoutOf("DirectionalLight").Id));
        Assert.Empty(world.HintsOf(world.Transform().Id));
        Assert.Throws<AbyssException>(() => world.HintsOf(new ComponentId(uint.MaxValue)));
    }

    /// <summary>A scene written before the rename opens with its values, a number's and an enum's.</summary>
    [Fact]
    public void ASceneWrittenBeforeTheRenameOpensWithItsValues()
    {
        using World world = World.Create();
        ComponentLayout light = Renamed(world);

        SceneLoad load = SceneFile.Apply(world, Lit(new SceneField("brightness", [1234]), new SceneField("colour", [], Orange)));
        ulong entity = Assert.Single(load.Entities);

        Assert.Empty(load.Notes);
        Assert.Equal(1234f, Read(world, entity, light, "illuminance"));
        Assert.Equal(Orange, world.ChoicesIn(entity, light.Id)["color"]);
    }

    /// <summary>
    /// A file naming the fields as they are now is read by the names it holds, the enum's as well:
    /// the old names are passed over without a note, since a file written after the rename is
    /// current.
    /// </summary>
    [Fact]
    public void AFileNamingTheFieldsAsTheyAreNowIsReadByItsNames()
    {
        using World world = World.Create();
        ComponentLayout light = Renamed(world);

        SceneLoad load = SceneFile.Apply(
            world,
            Lit(
                new SceneField("color", [], Blue),
                new SceneField("colour", [], Orange),
                new SceneField("illuminance", [2]),
                new SceneField("brightness", [1])));
        ulong entity = Assert.Single(load.Entities);

        Assert.Equal(2f, Read(world, entity, light, "illuminance"));
        Assert.Equal(Blue, world.ChoicesIn(entity, light.Id)["color"]);
        Assert.Empty(load.Notes);
    }

    /// <summary>
    /// A name the component has by no name, old or new, is still said: the number's as a field that
    /// is gone, the enum's as one the engine could not set.
    /// </summary>
    [Fact]
    public void ANameNothingHadIsStillSaid()
    {
        using World world = World.Create();
        Renamed(world);

        SceneLoad load = SceneFile.Apply(world, Lit(new SceneField("glare", [1]), new SceneField("tint", [], Orange)));

        Assert.Contains(load.Notes, note => note.Contains("no field called 'glare'", StringComparison.Ordinal));
        Assert.Contains(load.Notes, note => note.Contains("'DirectionalLight.tint' could not be set", StringComparison.Ordinal));
    }

    /// <summary>
    /// An instance of a prefab written before the rename is not an override of it: its values came
    /// from the prefab's old names, the enum's included, and saving the scene writes nothing for it.
    /// </summary>
    [Fact]
    public void AnInstanceOfAPrefabWrittenBeforeTheRenameOverridesNothing()
    {
        using World world = World.Create();
        world.Transform();
        world.GlobalTransform();
        Renamed(world);

        var prefab = new SceneDocument();
        prefab.Entities.Add(new SceneEntity
        {
            Id = 1001,
            Name = "Sun",
            Components = Lit(new SceneField("brightness", [1234]), new SceneField("colour", [], Orange)).Entities[0].Components,
        });

        var shelf = new Shelf(prefab);
        var scene = new SceneDocument();
        scene.Assets.Add(new SceneAsset { Name = "sun", Kind = SceneAssetKind.Prefab, Path = "prefabs/sun.prefab", Guid = shelf.Id });
        scene.Entities.Add(new SceneEntity { Prefab = "sun" });

        SceneId id = world.CreateScene();
        SceneLoad load = SceneFile.Apply(world, scene, id, AssetDatabase.Empty, shelf);
        Assert.Empty(load.Notes);

        SceneCapture captured = SceneFile.Capture(world, SceneFile.EntitiesIn(world, id), AssetDatabase.Empty, shelf);
        SceneEntity written = Assert.Single(captured.Document.Entities);

        Assert.DoesNotContain(written.Components, component => component.Name == "DirectionalLight");
    }

    /// <summary>A world whose <c>DirectionalLight</c> says what two of its fields were called.</summary>
    private static ComponentLayout Renamed(World world)
    {
        ComponentLayout light = world.LayoutOf("DirectionalLight");
        world.SayHints(
            light.Id,
            new FieldHint("color") { FormerNames = ["colour"] },
            new FieldHint("illuminance") { FormerNames = ["brightness"] });
        return light;
    }

    /// <summary>A scene of one entity with a light holding <paramref name="fields"/>.</summary>
    private static SceneDocument Lit(params SceneField[] fields)
    {
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Components = [new SceneComponent { Name = "DirectionalLight", Fields = [.. fields] }],
        });
        return document;
    }

    private static float Read(World world, ulong entity, ComponentLayout layout, string field)
    {
        var bytes = new byte[layout.Size];
        world.ReadComponent(entity, layout.Id, bytes);
        return System.Runtime.InteropServices.MemoryMarshal.Read<float>(bytes.AsSpan(layout[field].Offset));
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
}
