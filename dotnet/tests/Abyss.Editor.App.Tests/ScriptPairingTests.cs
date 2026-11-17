using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// Which component of a rebuilt game each of the old build's becomes (<see cref="GameScripts.Pair"/>):
/// the one of its name, or the one that says it was called that, as a renamed field's value
/// follows its old name.
/// </summary>
public sealed class ScriptPairingTests
{
    private static readonly ComponentFieldSpec[] Height = [new("Height", 0, FieldKind.F32, 1)];

    /// <summary>A component renamed from <c>Bob</c> is what <c>Bob</c> becomes, and what a name still there becomes is itself.</summary>
    [Fact]
    public void AComponentRenamedIsWhatItsOldNameBecomes()
    {
        using World world = World.Create();
        ComponentId bob = world.RegisterComponent<Plain>(Height, "Bob").Id;
        ComponentId spin = world.RegisterComponent<Plain>(Height, "Spin").Id;
        ComponentId bobbing = world.RegisterComponent<WasBob>(Height, "Bobbing").Id;
        ComponentId spinAgain = world.RegisterComponent<Plain>(Height, "Spin").Id;

        var paired = GameScripts.Pair(world, [("Bob", bob), ("Spin", spin)], [("Bobbing", bobbing), ("Spin", spinAgain)]);

        Assert.Equal([("Bob", bob, (ComponentId?)bobbing, (string?)null), ("Spin", spin, spinAgain, null)], paired);
    }

    /// <summary>
    /// A name the new build still has comes first: <c>Bob</c> becomes <c>Bob</c>, though another
    /// component says it was called that; and an old name is followed only into a component nothing
    /// became by its own name.
    /// </summary>
    [Fact]
    public void ANameStillThereComesFirst()
    {
        using World world = World.Create();
        ComponentId bob = world.RegisterComponent<Plain>(Height, "Bob").Id;
        ComponentId bobbing = world.RegisterComponent<Plain>(Height, "Bobbing").Id;
        ComponentId bobAgain = world.RegisterComponent<Plain>(Height, "Bob").Id;
        ComponentId bobbingAgain = world.RegisterComponent<WasBob>(Height, "Bobbing").Id;

        Assert.Equal(
            [("Bob", bob, (ComponentId?)bobAgain, (string?)null), ("Bobbing", bobbing, bobbingAgain, null)],
            GameScripts.Pair(world, [("Bob", bob), ("Bobbing", bobbing)], [("Bob", bobAgain), ("Bobbing", bobbingAgain)]));

        Assert.Equal(
            [("Bobbing", bobbing, (ComponentId?)bobbingAgain, (string?)null), ("Bob", bob, null, null)],
            GameScripts.Pair(world, [("Bobbing", bobbing), ("Bob", bob)], [("Bobbing", bobbingAgain)]));
    }

    /// <summary>A name two of the new build's components say they had becomes neither, and why is said.</summary>
    [Fact]
    public void ANameTwoComponentsHadBecomesNeither()
    {
        using World world = World.Create();
        ComponentId bob = world.RegisterComponent<Plain>(Height, "Bob").Id;
        ComponentId bobbing = world.RegisterComponent<WasBob>(Height, "Bobbing").Id;
        ComponentId bouncing = world.RegisterComponent<AlsoWasBob>(Height, "Bouncing").Id;

        var paired = GameScripts.Pair(world, [("Bob", bob)], [("Bobbing", bobbing), ("Bouncing", bouncing)]);

        Assert.Equal(
            [("Bob", bob, (ComponentId?)null, (string?)"'Bob' is what 'Bobbing' and 'Bouncing' each say they were called")],
            paired);
    }

    /// <summary>
    /// A component nothing in the new build says it was is none of them, and one of the old build
    /// saying it had the name is not asked: only what the code declares now.
    /// </summary>
    [Fact]
    public void AComponentGoneBecomesNothing()
    {
        using World world = World.Create();
        ComponentId bob = world.RegisterComponent<Plain>(Height, "Bob").Id;
        ComponentId wasBob = world.RegisterComponent<WasBob>(Height, "Bobbing").Id;
        ComponentId spin = world.RegisterComponent<Plain>(Height, "Spin").Id;

        Assert.Equal(
            [("Bob", bob, (ComponentId?)null, (string?)null)],
            GameScripts.Pair(world, [("Bob", bob)], [("Spin", spin)]));
        Assert.Equal([wasBob], world.ComponentsFormerlyNamed("Bob"));
    }

    /// <summary>
    /// A component renamed with its file in the Project panel says nothing on its struct: the
    /// rename the editor said is what its old name becomes.
    /// </summary>
    [Fact]
    public void AComponentRenamedWithItsFileIsWhatItsOldNameBecomes()
    {
        using World world = World.Create();
        ComponentId wobble = world.RegisterComponent<Plain>(Height, "Wobble").Id;
        world.SayRenamed("Wobble", "Bobbing");
        ComponentId bobbing = world.RegisterComponent<Plain>(Height, "Bobbing").Id;

        Assert.Equal(
            [("Wobble", wobble, (ComponentId?)bobbing, (string?)null)],
            GameScripts.Pair(world, [("Wobble", wobble)], [("Bobbing", bobbing)]));
    }

    /// <summary>
    /// A component the new build does not declare stays where it was with what it held, said once;
    /// a build after that one says nothing of it; and a build that declares it again has what it
    /// held, and says so.
    /// </summary>
    [Fact]
    public void AComponentNotDeclaredIsKeptUntilItIsBack()
    {
        using World world = World.Create();
        ComponentId bob = world.RegisterComponent<Plain>(Height, "Bob").Id;
        ulong entity = Carrying(world, bob, 0.75f);

        List<string> notes = [];
        List<string> told = [];
        (List<ComponentMove> moves, List<ComponentId> kept) = GameScripts.Carry(world, "Orbit", [("Bob", bob)], [], notes, told);

        Assert.Empty(moves);
        Assert.Equal([bob], kept);
        Assert.Equal(["'Bob' is not in Orbit any more: what it holds on the one entity is kept until it is back."], notes);
        Assert.Empty(told);
        Assert.True(world.IsMissing(bob));
        Assert.Equal(0.75f, HeightOf(world, bob, entity));

        notes.Clear();
        (moves, kept) = GameScripts.Carry(world, "Orbit", [], [], notes, told);

        Assert.Empty(moves);
        Assert.Empty(kept);
        Assert.Empty(notes);
        Assert.True(world.IsMissing(bob), "still kept, through a build that did not declare it either");

        ComponentId back = world.RegisterComponent<Plain>(Height, "Bob").Id;
        notes.Clear();
        (moves, kept) = GameScripts.Carry(world, "Orbit", [], [("Bob", back)], notes, told);

        Assert.Equal(bob, Assert.Single(moves).From);
        Assert.Empty(kept);
        Assert.Empty(notes);
        Assert.Equal(["'Bob' is in Orbit again, with what it held on the one entity."], told);
        Assert.Equal(0.75f, HeightOf(world, back, entity));
        Assert.Empty(world.Missing);
    }

    /// <summary>What was kept goes onto a component that says it was called that, as a rebuilt one's would.</summary>
    [Fact]
    public void AComponentKeptGoesOntoOneThatSaysItHadItsName()
    {
        using World world = World.Create();
        ComponentId bob = world.RegisterComponent<Plain>(Height, "Bob").Id;
        ulong entity = Carrying(world, bob, 0.5f);
        GameScripts.Carry(world, "Orbit", [("Bob", bob)], [], [], []);

        ComponentId bobbing = world.RegisterComponent<WasBob>(Height, "Bobbing").Id;
        List<string> notes = [];
        List<string> told = [];
        (List<ComponentMove> moves, _) = GameScripts.Carry(world, "Orbit", [], [("Bobbing", bobbing)], notes, told);

        Assert.Equal((bob, bobbing), (Assert.Single(moves).From, moves[0].To));
        Assert.Empty(notes);
        Assert.Equal(["'Bob' is in Orbit again, with what it held on the one entity."], told);
        Assert.Equal(0.5f, HeightOf(world, bobbing, entity));
    }

    /// <summary>
    /// A component two of the new build's say they had is kept, rather than taken off, and why is
    /// said.
    /// </summary>
    [Fact]
    public void ANameTwoComponentsHadIsKept()
    {
        using World world = World.Create();
        ComponentId bob = world.RegisterComponent<Plain>(Height, "Bob").Id;
        ulong entity = Carrying(world, bob, 0.25f);
        ComponentId bobbing = world.RegisterComponent<WasBob>(Height, "Bobbing").Id;
        ComponentId bouncing = world.RegisterComponent<AlsoWasBob>(Height, "Bouncing").Id;

        List<string> notes = [];
        (_, List<ComponentId> kept) = GameScripts.Carry(world, "Orbit", [("Bob", bob)], [("Bobbing", bobbing), ("Bouncing", bouncing)], notes, []);

        Assert.Equal([bob], kept);
        Assert.Equal(["'Bob' is what 'Bobbing' and 'Bouncing' each say they were called: what it holds on the one entity is kept until it is back."], notes);
        Assert.Equal(0.25f, HeightOf(world, bob, entity));
    }

    /// <summary>
    /// A scene opened with a component nothing declared keeps it, and the build that declares it
    /// has what the scene held, as it would a component a build left behind.
    /// </summary>
    [Fact]
    public void WhatASceneKeptGoesOntoTheComponentABuildDeclares()
    {
        using World world = World.Create();
        var document = new Abyss.Core.Scenes.SceneDocument();
        document.Entities.Add(new Abyss.Core.Scenes.SceneEntity
        {
            Components = [new Abyss.Core.Scenes.SceneComponent { Name = "Bob", Fields = [new Abyss.Core.Scenes.SceneField("Height", [0.625])] }],
        });

        ulong entity = Assert.Single(Abyss.Core.Scenes.SceneFile.Apply(world, document).Entities);
        ComponentId bob = world.RegisterComponent<Plain>(Height, "Bob").Id;

        List<string> notes = [];
        List<string> told = [];
        (List<ComponentMove> moves, _) = GameScripts.Carry(world, "Orbit", [], [("Bob", bob)], notes, told);

        Assert.Single(moves);
        Assert.Empty(notes);
        Assert.Equal(["'Bob' is in Orbit again, with what it held on the one entity."], told);
        Assert.Equal(0.625f, HeightOf(world, bob, entity));
    }

    /// <summary>An entity carrying a component whose one float, its height, holds this.</summary>
    private static ulong Carrying(World world, ComponentId component, float height)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(component), 1).Entities[0];
        world.Apply(commands);
        world.WriteComponent(entity, component, 0, BitConverter.GetBytes(height));
        return entity;
    }

    private static float HeightOf(World world, ComponentId component, ulong entity)
    {
        var bytes = new byte[4];
        world.ReadComponent(entity, component, bytes);
        return BitConverter.ToSingle(bytes);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Plain
    {
        public float Height;
    }

    [FormerlySerializedAs("Bob")]
    [StructLayout(LayoutKind.Sequential)]
    private struct WasBob
    {
        public float Height;
    }

    [FormerlySerializedAs("Bob")]
    [StructLayout(LayoutKind.Sequential)]
    private struct AlsoWasBob
    {
        public float Height;
    }
}
