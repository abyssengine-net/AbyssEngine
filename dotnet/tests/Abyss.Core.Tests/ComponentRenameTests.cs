using System.Runtime.InteropServices;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// <c>Bob</c> renamed <c>Bobbing</c>, saying what it was called, with its height renamed as well:
/// <c>[FormerlySerializedAs("Height")] Lift</c>.
/// </summary>
[AbyssComponent(Name = "Bobbing")]
[FormerlySerializedAs("Bob")]
[StructLayout(LayoutKind.Sequential)]
public partial struct Bobbing
{
    /// <summary>How high, which was called Height.</summary>
    [FormerlySerializedAs("Height")]
    public float Lift;

    /// <summary>How fast.</summary>
    public float Speed;

    /// <summary>Where it is.</summary>
    public float Phase;
}

/// <summary>Another component that says it was <c>Bob</c>, so that the name finds two.</summary>
[AbyssComponent(Name = "Bouncing")]
[FormerlySerializedAs("Bob")]
[StructLayout(LayoutKind.Sequential)]
public partial struct Bouncing
{
    /// <summary>How high.</summary>
    public float Height;
}

/// <summary>
/// A game's component, named in full as a game's is: a scene written while it was named by its
/// struct's name alone names it <c>Hover</c>.
/// </summary>
[AbyssComponent(Name = "Acme.Game.Hover")]
[StructLayout(LayoutKind.Sequential)]
public partial struct Hover
{
    /// <summary>How high.</summary>
    public float Height;
}

/// <summary>
/// A component renamed keeps its values, as a field renamed does: it says what it was called with
/// <see cref="FormerlySerializedAsAttribute"/> on its struct, and a scene or a prefab written before
/// the rename, naming it as it was, is read into it.
/// </summary>
/// <remarks>
/// Without it a component renamed is another component: a reload takes the old one off, and a
/// scene naming it finds nothing by that name.
/// </remarks>
public sealed class ComponentRenameTests
{
    /// <summary>
    /// A component declared here is found by the name it had, and not by the one it has now or by a
    /// field's old name; once its code is let go of, it says nothing any more.
    /// </summary>
    [Fact]
    public void AComponentIsFoundByTheNameItHad()
    {
        using World world = World.Create();
        ComponentId bobbing = Bobbing.Register(world).Id;

        Assert.Equal([bobbing], world.ComponentsFormerlyNamed("Bob"));
        Assert.Empty(world.ComponentsFormerlyNamed("Bobbing"));
        Assert.Empty(world.ComponentsFormerlyNamed("Height"));
        Assert.Empty(world.ComponentsFormerlyNamed("Nowhere"));

        ComponentId bouncing = Bouncing.Register(world).Id;
        Assert.Equal([bobbing, bouncing], world.ComponentsFormerlyNamed("Bob"));

        world.ForgetTypesFrom(typeof(Bobbing).Assembly);
        Assert.Empty(world.ComponentsFormerlyNamed("Bob"));
    }

    /// <summary>
    /// A scene written before the rename opens with its values in the component as it is now, a
    /// field renamed with it; and saved, it names the component as it is now.
    /// </summary>
    [Fact]
    public void ASceneWrittenBeforeTheRenameOpensWithItsValues()
    {
        using World world = World.Create();
        ComponentType<Bobbing> bobbing = Bobbing.Register(world);

        SceneLoad load = SceneFile.Apply(world, Bobbed(new SceneField("Height", [0.5]), new SceneField("Speed", [3])));
        ulong entity = Assert.Single(load.Entities);

        Assert.Empty(load.Notes);
        Assert.Equal(new Bobbing { Lift = 0.5f, Speed = 3f }, Read(world, bobbing, entity));

        SceneCapture captured = SceneFile.Capture(world, [entity]);
        SceneEntity written = Assert.Single(captured.Document.Entities);
        Assert.DoesNotContain(written.Components, component => component.Name == "Bob");
        SceneComponent now = Assert.Single(written.Components, component => component.Name == "Bobbing");
        Assert.Equal(["Lift", "Speed"], now.Fields.Select(field => field.Name));
    }

    /// <summary>
    /// A component named in full was named by its struct's name before, and a scene written then
    /// is read into it and saved names it in full; a component named its struct's name was called
    /// nothing else.
    /// </summary>
    [Fact]
    public void AComponentNamedInFullIsFoundByItsStructsName()
    {
        using World world = World.Create();
        ComponentType<Hover> hover = Hover.Register(world);
        Bobbing.Register(world);

        Assert.Equal([hover.Id], world.ComponentsFormerlyNamed("Hover"));
        Assert.Empty(world.ComponentsFormerlyNamed("Acme.Game.Hover"));
        Assert.Empty(world.ComponentsFormerlyNamed("Game.Hover"));

        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Components = [new SceneComponent { Name = "Hover", Fields = [new SceneField("Height", [0.5])] }],
        });
        SceneLoad load = SceneFile.Apply(world, document);
        ulong entity = Assert.Single(load.Entities);

        Assert.Empty(load.Notes);
        Assert.Equal(0.5f, Read(world, hover, entity).Height);
        SceneEntity written = Assert.Single(SceneFile.Capture(world, [entity]).Document.Entities);
        Assert.Contains(written.Components, component => component.Name == "Acme.Game.Hover");
        Assert.DoesNotContain(written.Components, component => component.Name == "Hover");
    }

    /// <summary>
    /// What is said of a component found by its old name says the name it is shown by now: a field
    /// the file holds and the component no longer has.
    /// </summary>
    [Fact]
    public void WhatIsSaidOfItSaysTheNameItHasNow()
    {
        using World world = World.Create();
        Bobbing.Register(world);

        SceneLoad load = SceneFile.Apply(world, Bobbed(new SceneField("Wobbliness", [2])));

        Assert.Equal(["'Bobbing' has no field called 'Wobbliness' in this world, so that value was dropped"], load.Notes);
    }

    /// <summary>
    /// A name a component has now comes first: a file naming <c>Bob</c> is read into the <c>Bob</c>
    /// this world has, and not into what says it was called that.
    /// </summary>
    [Fact]
    public void ANameAComponentHasNowComesFirst()
    {
        using World world = World.Create();
        ComponentType<BobBefore> bob = BobBefore.Register(world);
        ComponentType<Bobbing> bobbing = Bobbing.Register(world);

        SceneLoad load = SceneFile.Apply(world, Bobbed(new SceneField("Height", [0.5])));
        ulong entity = Assert.Single(load.Entities);

        Assert.Empty(load.Notes);
        Assert.Equal(0.5f, Read(world, bob, entity).Height);
        Assert.DoesNotContain(bobbing.Id, world.ComponentsOf(entity));
    }

    /// <summary>
    /// A name two components say they had is read into neither, since nothing says which was meant,
    /// and the note names both.
    /// </summary>
    [Fact]
    public void ANameTwoComponentsHadIsReadIntoNeither()
    {
        using World world = World.Create();
        ComponentId bobbing = Bobbing.Register(world).Id;
        ComponentId bouncing = Bouncing.Register(world).Id;

        SceneLoad load = SceneFile.Apply(world, Bobbed(new SceneField("Height", [0.5])));
        ulong entity = Assert.Single(load.Entities);

        Assert.Equal(["'Bob' is what 'Bobbing' and 'Bouncing' each say they were called, so it was not restored"], load.Notes);
        Assert.DoesNotContain(bobbing, world.ComponentsOf(entity));
        Assert.DoesNotContain(bouncing, world.ComponentsOf(entity));
    }

    /// <summary>
    /// Built again under another name, what the old name found is gone from it: the name finds
    /// nothing, and a scene naming it is read into the component that says it was called that. The
    /// move says both names.
    /// </summary>
    [Fact]
    public void AComponentMovedOntoItsNewNameIsNoLongerFoundByItsOld()
    {
        using World world = World.Create();
        ComponentId bob = BobBefore.Register(world).Id;
        ComponentType<Bobbing> bobbing = Bobbing.Register(world);
        Assert.Equal(bob, world.ComponentByName("Bob"));

        ComponentMove move = world.MoveComponent(bob, bobbing.Id);

        Assert.Equal(("Bob", "Bobbing"), (move.FromName, move.ToName));
        Assert.Null(world.ComponentByName("Bob"));
        Assert.Equal("Bob", world.NameOf(bob));

        SceneLoad load = SceneFile.Apply(world, Bobbed(new SceneField("Height", [0.25])));
        Assert.Empty(load.Notes);
        Assert.Equal(0.25f, Read(world, bobbing, Assert.Single(load.Entities)).Lift);
    }

    /// <summary>
    /// An instance written after the rename, overriding a prefab written before it, is one
    /// component: the instance's values under the new name, the prefab's rest under the old one, a
    /// field both hold being the instance's, and nothing said. Saved again, it overrides only what
    /// it did.
    /// </summary>
    [Fact]
    public void AnInstanceWrittenAfterTheRenameOfAPrefabWrittenBeforeIsOneComponent()
    {
        using World world = World.Create();
        world.Transform();
        world.GlobalTransform();
        ComponentType<Bobbing> bobbing = Bobbing.Register(world);

        var shelf = new Shelf(Prefab(new SceneField("Height", [0.5]), new SceneField("Speed", [3]), new SceneField("Phase", [1])));
        SceneDocument scene = Instance(shelf, new SceneComponent { Name = "Bobbing", Fields = [new SceneField("Lift", [0.75]), new SceneField("Speed", [4])] });

        SceneId id = world.CreateScene();
        SceneLoad load = SceneFile.Apply(world, scene, id, AssetDatabase.Empty, shelf);

        Assert.Empty(load.Notes);
        Assert.Equal(new Bobbing { Lift = 0.75f, Speed = 4f, Phase = 1f }, Read(world, bobbing, Assert.Single(load.Entities)));

        SceneCapture captured = SceneFile.Capture(world, SceneFile.EntitiesIn(world, id), AssetDatabase.Empty, shelf);
        SceneEntity written = Assert.Single(captured.Document.Entities);
        SceneComponent over = Assert.Single(written.Components, component => component.Name == "Bobbing");
        Assert.Equal(["Lift", "Speed"], over.Fields.Select(field => field.Name));
        Assert.DoesNotContain(written.Components, component => component.Name == "Bob");
    }

    /// <summary>
    /// An untouched instance of a prefab written before the rename overrides nothing: the prefab's
    /// component under its old name is the one the instance holds.
    /// </summary>
    [Fact]
    public void AnInstanceOfAPrefabWrittenBeforeTheRenameOverridesNothing()
    {
        using World world = World.Create();
        world.Transform();
        world.GlobalTransform();
        Bobbing.Register(world);

        var shelf = new Shelf(Prefab(new SceneField("Height", [0.5]), new SceneField("Speed", [3]), new SceneField("Phase", [1])));
        SceneId id = world.CreateScene();
        SceneLoad load = SceneFile.Apply(world, Instance(shelf), id, AssetDatabase.Empty, shelf);
        Assert.Empty(load.Notes);

        SceneCapture captured = SceneFile.Capture(world, SceneFile.EntitiesIn(world, id), AssetDatabase.Empty, shelf);
        SceneEntity written = Assert.Single(captured.Document.Entities);

        Assert.DoesNotContain(written.Components, component => component.Name is "Bobbing" or "Bob");
    }

    /// <summary>
    /// A Rust component the engine says was called something else is read by that name, as a C#
    /// one is; and the engine is asked, and says nothing of a name its own library never had.
    /// </summary>
    /// <remarks>
    /// The engine's own library declares no component renamed, so Bevy's <c>DirectionalLight</c>
    /// stands in for a game's, told what the engine would say of one
    /// (<see cref="World.SayFormerName"/>). What the engine says of a real one is proven on the Rust
    /// side, across the boundary included.
    /// </remarks>
    [Fact]
    public void ARustComponentIsFoundByTheNameItHad()
    {
        using World world = World.Create();
        Assert.Empty(world.ComponentsFormerlyNamed("Sunlight"));

        ComponentLayout light = world.LayoutOf("DirectionalLight");
        world.SayFormerName(light.Id, "Sunlight");
        Assert.Equal([light.Id], world.ComponentsFormerlyNamed("Sunlight"));

        // Said of it by an editor as well, it is one answer still.
        world.SayRenamed("Sunlight", "DirectionalLight");
        Assert.Equal([light.Id], world.ComponentsFormerlyNamed("Sunlight"));

        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Components = [new SceneComponent { Name = "Sunlight", Fields = [new SceneField("illuminance", [1234])] }],
        });

        SceneLoad load = SceneFile.Apply(world, document);
        ulong entity = Assert.Single(load.Entities);

        Assert.Empty(load.Notes);
        var bytes = new byte[world.SizeOf(light.Id)!.Value];
        world.ReadComponent(entity, light.Id, bytes);
        Assert.Equal(1234f, BitConverter.ToSingle(bytes, light["illuminance"].Offset));
    }

    /// <summary>
    /// A rename an editor says goes both ways: before the build declaring the new name, the new
    /// name finds the component by the old one, and after it, the old name finds the new one. A
    /// name nobody renamed finds nothing.
    /// </summary>
    [Fact]
    public void ARenameSaidFindsTheComponentByEitherName()
    {
        using World world = World.Create();
        ComponentId wobble = world.RegisterComponent<Plain>(Height, "Wobble").Id;

        world.SayRenamed("Wobble", "Bobbing");

        Assert.Equal([wobble], world.ComponentsFormerlyNamed("Bobbing"));
        Assert.Empty(world.ComponentsFormerlyNamed("Wobble"));
        Assert.Empty(world.ComponentsFormerlyNamed("Spin"));

        ComponentId bobbing = world.RegisterComponent<Plain>(Height, "Bobbing").Id;
        world.MoveComponent(wobble, bobbing);

        Assert.Equal([bobbing], world.ComponentsFormerlyNamed("Wobble"));
        Assert.Empty(world.ComponentsFormerlyNamed("Bobbing"));
    }

    /// <summary>
    /// A component renamed twice before a build is found by each name it had, whichever build has
    /// loaded.
    /// </summary>
    [Fact]
    public void AComponentRenamedTwiceIsFoundByEachName()
    {
        using World world = World.Create();
        ComponentId wobble = world.RegisterComponent<Plain>(Height, "Wobble").Id;

        world.SayRenamed("Wobble", "Bobbing");
        world.SayRenamed("Bobbing", "Lifting");

        Assert.Equal([wobble], world.ComponentsFormerlyNamed("Bobbing"));
        Assert.Equal([wobble], world.ComponentsFormerlyNamed("Lifting"));

        ComponentId lifting = world.RegisterComponent<Plain>(Height, "Lifting").Id;
        world.MoveComponent(wobble, lifting);

        Assert.Equal([lifting], world.ComponentsFormerlyNamed("Wobble"));
        Assert.Equal([lifting], world.ComponentsFormerlyNamed("Bobbing"));
    }

    /// <summary>
    /// A rename said of a component whose struct says the same is one answer, not two that cancel
    /// each other out; and the rename said comes before what another struct says.
    /// </summary>
    [Fact]
    public void ARenameSaidAndDeclaredIsOneAnswer()
    {
        using World world = World.Create();
        ComponentId bobbing = Bobbing.Register(world).Id;

        world.SayRenamed("Bob", "Bobbing");
        Assert.Equal([bobbing], world.ComponentsFormerlyNamed("Bob"));

        using World other = World.Create();
        ComponentId bobbingThere = Bobbing.Register(other).Id;
        ComponentId bouncingThere = Bouncing.Register(other).Id;

        other.SayRenamed("Bob", "Bouncing");
        Assert.Equal([bouncingThere, bobbingThere], other.ComponentsFormerlyNamed("Bob"));
    }

    /// <summary>
    /// A scene an editor rewrote to the new name before the build declaring it has loaded opens
    /// into the component as it is still called, with its values, saying nothing.
    /// </summary>
    [Fact]
    public void ASceneRewrittenBeforeTheBuildOpensIntoTheOldName()
    {
        using World world = World.Create();
        ComponentType<Plain> wobble = world.RegisterComponent<Plain>(Height, "Wobble");
        world.SayRenamed("Wobble", "Bobbing");

        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Components = [new SceneComponent { Name = "Bobbing", Fields = [new SceneField("Height", [0.75])] }],
        });

        SceneLoad load = SceneFile.Apply(world, document);

        Assert.Empty(load.Notes);
        Assert.Equal(0.75f, Read(world, wobble, Assert.Single(load.Entities)).Height);
    }

    private static readonly ComponentFieldSpec[] Height = [new("Height", 0, FieldKind.F32, 1)];

    [StructLayout(LayoutKind.Sequential)]
    private struct Plain
    {
        public float Height;
    }

    /// <summary>A scene of one entity whose <c>Bob</c> holds these fields, as a file written before the rename would.</summary>
    private static SceneDocument Bobbed(params SceneField[] fields)
    {
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Components = [new SceneComponent { Name = "Bob", Fields = [.. fields] }],
        });

        return document;
    }

    /// <summary>A prefab of one entity whose <c>Bob</c> holds these fields, written before the rename.</summary>
    private static SceneDocument Prefab(params SceneField[] fields)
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

    /// <summary>A scene holding one instance of the shelf's prefab, overriding these.</summary>
    private static SceneDocument Instance(Shelf shelf, params SceneComponent[] overrides)
    {
        var scene = new SceneDocument();
        scene.Assets.Add(new SceneAsset { Name = "bobber", Kind = SceneAssetKind.Prefab, Path = "prefabs/bobber.prefab", Guid = shelf.Id });
        scene.Entities.Add(new SceneEntity { Prefab = "bobber", Components = [.. overrides] });
        return scene;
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

    private static T Read<T>(World world, ComponentType<T> component, ulong entity)
        where T : unmanaged
    {
        var bytes = new byte[Marshal.SizeOf<T>()];
        world.ReadComponent(entity, component.Id, bytes);
        return MemoryMarshal.Read<T>(bytes);
    }
}
