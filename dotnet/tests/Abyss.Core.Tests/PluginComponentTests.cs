using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>A component a game declares under a name Bevy also uses.</summary>
public struct Shadowing
{
    /// <summary>Something for it to hold.</summary>
    public float Value;
}

/// <summary>
/// Covers components the engine names nowhere: Bevy's own, and - through the probe that stands in
/// for one - a plugin's.
/// </summary>
/// <remarks>
/// <para>
/// Until now a Rust component was reachable from C# only if the engine listed it, and the list
/// was the transforms and three probes. Bevy's light, camera and visibility were on an entity and
/// the inspector could say how big they were and nothing else. Every test here uses a component
/// that is on no list: the name is found through Bevy's type registry, which holds every type
/// that derives <c>Reflect</c>, and the table is recovered the way the transform's was.
/// </para>
/// <para>
/// What a component with a Rust type of its own <i>cannot</i> do is be made out of bytes, and
/// half of these tests are that rule: a spawn, a command buffer and a whole-row span refuse it,
/// and <see cref="World.AddComponent"/> gives it its own default instead. A scene uses the same
/// door; see <see cref="ScenePluginComponentTests"/>.
/// </para>
/// </remarks>
public sealed class PluginComponentTests
{
    /// <summary>Bevy's light is described by name, and nobody wrote a line for it.</summary>
    [Fact]
    public void BevysOwnLightIsDescribedByName()
    {
        using var world = World.Create();
        ComponentLayout light = world.LayoutOf("DirectionalLight");

        Assert.Equal(FieldKind.F32, light["illuminance"].Kind);
        Assert.Equal(FieldKind.Bool, light["shadow_maps_enabled"].Kind);

        // Its color is a Rust enum over color spaces, so it is absent from the layout rather than
        // misread - and kept whole, by name, as a choice.
        Assert.False(light.Has("color"));
        Assert.Contains(world.ChoicesOf(light.Id), choice => choice.Path == "color");

        // A Rust type with a default to add it with, and nothing left out of it.
        Assert.Equal(ComponentTraits.Rust | ComponentTraits.CanBeAdded, world.TraitsOf(light.Id));
        Assert.False(world.IsEngineComponent(light.Id));
    }

    /// <summary>The three kinds of component say what they are.</summary>
    [Fact]
    public void EachKindOfComponentSaysWhatItIs()
    {
        using var world = World.Create();
        ComponentId declared = world.RegisterComponent<Shadowing>("Declared").Id;

        const ComponentTraits Engines = ComponentTraits.Rust | ComponentTraits.PlainData
            | ComponentTraits.Engine | ComponentTraits.CanBeAdded;

        Assert.Equal(ComponentTraits.PlainData | ComponentTraits.CanBeAdded, world.TraitsOf(declared));
        Assert.Equal(Engines, world.TraitsOf(world.Transform().Id));
        Assert.Equal(Engines | ComponentTraits.Computed, world.TraitsOf(world.GlobalTransform().Id));
        Assert.Equal(
            ComponentTraits.Rust | ComponentTraits.CanBeAdded,
            world.TraitsOf(world.LayoutOf("ReflectProbe").Id));
        Assert.Equal(
            ComponentTraits.Rust | ComponentTraits.CanBeAdded,
            world.TraitsOf(world.LayoutOf("Node").Id));
        Assert.Equal(
            ComponentTraits.Rust | ComponentTraits.CanBeAdded | ComponentTraits.Partial,
            world.TraitsOf(world.LayoutOf("BoxShadow").Id));
        Assert.Equal(
            ComponentTraits.Rust | ComponentTraits.CanBeAdded | ComponentTraits.Computed,
            world.TraitsOf(world.LayoutOf("ViewVisibility").Id));
        Assert.Equal(ComponentTraits.None, world.TraitsOf(new ComponentId(uint.MaxValue)));
    }

    /// <summary>
    /// Adding a component gives it what its type says a new one is, and adding it again changes
    /// nothing.
    /// </summary>
    [Fact]
    public void AddingAComponentGivesItItsTypesDefault()
    {
        using var world = World.Create();
        ulong entity = ReflectProbes.Spawn(world, 1)[0];
        ComponentLayout probe = world.LayoutOf("ReflectProbe");

        // The probe's default weighs one, so it cannot be mistaken for zeroes.
        Assert.Equal(1.0, ReadDouble(world, entity, probe, "weight"));

        world.WriteComponent(entity, probe.Id, probe["weight"].Offset, BitConverter.GetBytes(7.0));
        Assert.False(world.AddComponent(entity, probe.Id));
        Assert.Equal(7.0, ReadDouble(world, entity, probe, "weight"));
    }

    /// <summary>A light added from C# arrives lit, with the transform it requires.</summary>
    [Fact]
    public void ALightAddedFromCSharpComesWithWhatItRequires()
    {
        using var world = World.Create();
        ulong entity = ReflectProbes.Spawn(world, 1)[0];
        ComponentLayout light = world.LayoutOf("DirectionalLight");

        Assert.True(world.AddComponent(entity, light.Id));

        Assert.Contains(world.Transform().Id, world.ComponentsOf(entity));

        var bytes = new byte[light.Size];
        world.ReadComponent(entity, light.Id, bytes);
        Assert.True(BitConverter.ToSingle(bytes, light["illuminance"].Offset) > 0f, "a default light is lit");
    }

    /// <summary>Zeroes are not a value of a component that owns a string.</summary>
    [Fact]
    public void ASpawnWillNotMakeABevyComponentOutOfZeroes()
    {
        using var world = World.Create();
        ComponentId probe = world.LayoutOf("ReflectProbe").Id;

        var direct = Assert.Throws<AbyssException>(() => world.Spawn(1, probe));
        Assert.Equal(AbyssStatus.ComponentNotPlainData, direct.Status);

        CommandBuffer commands = world.CreateCommandBuffer();
        commands.Spawn(world.CreateArchetype(probe), 1);

        var buffered = Assert.Throws<AbyssException>(() => world.Apply(commands));
        Assert.Equal(AbyssStatus.ComponentNotPlainData, buffered.Status);
    }

    /// <summary>
    /// A whole row of Bevy's component cannot be written from C#; its fields can, and are
    /// published.
    /// </summary>
    /// <remarks>
    /// A plugin's systems watch its components through change detection the way Bevy's propagation
    /// watches a transform, so a write that is not published did not happen as far as they can
    /// tell. The engine cannot know who is watching a plugin's component, so the rule is the type:
    /// Rust might be looking.
    /// </remarks>
    [Fact]
    public void ABevyComponentIsWrittenAFieldAtATimeAndPublished()
    {
        using var world = World.Create();
        ReflectProbes.Spawn(world, 2);
        ComponentLayout probe = world.LayoutOf("ReflectProbe");
        ComponentId declared = world.ComponentByName("ProbeHost")!.Value;

        using var query = world.CreateQuery(probe.Write());
        Assert.True(query.PublishesWrites);

        using (ChunkCollection chunks = query.Resolve())
        {
            InvalidOperationException? refused = null;
            try
            {
                chunks[0].GetSpan<byte>(0);
            }
            catch (InvalidOperationException error)
            {
                refused = error;
            }

            Assert.NotNull(refused);
            Assert.Contains("GetFieldView", refused.Message);

            chunks[0].GetFieldView<double>(0, probe["weight"])[1] = 3.5;
        }

        using var reader = world.CreateQuery(probe.Read());
        Assert.False(reader.PublishesWrites, "nothing written, nothing to publish");

        using var plain = world.CreateQuery(new QueryTerm(declared, ComponentAccess.Write, sizeof(int)));
        Assert.False(plain.PublishesWrites, "nothing in Rust can be watching a declared component");
    }

    /// <summary>The inspector's write gate holds for Bevy's components as it does for the engine's.</summary>
    [Fact]
    public void AWriteOutsideADescribedFieldIsRefused()
    {
        using var world = World.Create();
        ulong entity = ReflectProbes.Spawn(world, 1)[0];
        ComponentLayout light = world.LayoutOf("DirectionalLight");
        world.AddComponent(entity, light.Id);

        world.WriteComponent(entity, light.Id, light["illuminance"].Offset, BitConverter.GetBytes(123f));

        var bytes = new byte[light.Size];
        world.ReadComponent(entity, light.Id, bytes);
        Assert.Equal(123f, BitConverter.ToSingle(bytes, light["illuminance"].Offset));

        // The whole row, color enum and all, is not the caller's to write.
        var error = Assert.Throws<AbyssException>(
            () => world.WriteComponent(entity, light.Id, 0, new byte[light.Size]));
        Assert.Equal(AbyssStatus.ComponentNotWritable, error.Status);
    }

    /// <summary>
    /// A game's own component keeps a name Bevy also uses, and Bevy's is written in full beside it.
    /// </summary>
    [Fact]
    public void AGameThatDeclaresABevyNameKeepsIt()
    {
        using var world = World.Create();
        ComponentId bevys = world.LayoutOf("PointLight").Id;
        ComponentId ours = world.RegisterComponent<Shadowing>("PointLight").Id;

        Assert.Equal(ours, world.ComponentByName("PointLight"));
        Assert.Equal("PointLight", world.NameOf(ours));

        string written = world.NameOf(bevys);
        Assert.Contains("::", written, StringComparison.Ordinal);
        Assert.EndsWith("::PointLight", written, StringComparison.Ordinal);
        Assert.Equal(bevys, world.ComponentByName(written));
    }

    private static double ReadDouble(World world, ulong entity, ComponentLayout layout, string field)
    {
        var bytes = new byte[layout.Size];
        world.ReadComponent(entity, layout.Id, bytes);
        return BitConverter.ToDouble(bytes, layout[field].Offset);
    }
}
