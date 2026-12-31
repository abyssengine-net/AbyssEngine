using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Changing a surface after it has been made.
/// </summary>
/// <remarks>
/// A material edit is the only write in the asset boundary and the only call that reaches more than
/// one entity: the entities drawn with a material share its handle instead of holding copies, so one
/// call changes them all, which these confirm. A surface loaded from a file stops being that file's
/// once edited, since otherwise a scene would write the path and silently drop the edit the next time
/// it was opened.
/// </remarks>
public sealed class MaterialEditTests
{
    private const string Surface = "models/pyramid.gltf#Material0";

    private static string Root => Path.Combine(AppContext.BaseDirectory, "assets");

    private static World Assets() =>
        World.Create(new WorldSetup { Assets = new AssetSetup(Root) });

    private static AssetState Settle(World world, MaterialId material)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);

        while (DateTime.UtcNow < deadline)
        {
            world.RunBevyFrame();
            world.Tick();
            AssetState state = world.StateOf(material);

            if (state is AssetState.Loaded or AssetState.Failed)
            {
                return state;
            }

            Thread.Sleep(2);
        }

        return world.StateOf(material);
    }

    /// <summary>A spec is the size the other side of the boundary believes it is, its fields where it believes they are.</summary>
    /// <remarks>
    /// <b>Nothing checks this per call.</b> The struct crosses by pointer, so a field added, moved or
    /// resized on one side and not the other would be a material read out of the wrong bytes rather
    /// than an error - the same failure a hand-written component mirror has, on the one struct here
    /// that is still mirrored by hand. The switches are one byte each, as Rust's <c>bool</c> is, and
    /// the four bytes after the UV1 textures are padding. Rust asserts the same numbers.
    /// </remarks>
    [Fact]
    public unsafe void AMaterialSpecIsTheSizeTheAbiNames()
    {
        MaterialSpec spec = default;
        int[] offsets =
        [
            At(ref spec, ref spec.Unlit),
            At(ref spec, ref spec.DoubleSided),
            At(ref spec, ref spec.FlipNormalMapY),
            At(ref spec, ref spec.VertexColors),
            At(ref spec, ref spec.Transparency),
            At(ref spec, ref spec.BaseColorTexture),
            At(ref spec, ref spec.Uv1Textures),
        ];

        Assert.Equal(120, sizeof(MaterialSpec));
        Assert.Equal([64, 65, 66, 67, 68, 72, 112], offsets);
    }

    /// <summary>Every number in a spec is described, at the offset the compiler chose.</summary>
    /// <remarks>
    /// Measured from the address of a real instance rather than written down, which is the rule
    /// the engine's own field tables follow. The offsets below are what a <c>Sequential</c> layout
    /// of four-byte members has to produce, so the assertion is really that nothing has been
    /// inserted, removed or reordered since the inspector was built against it.
    /// </remarks>
    [Fact]
    public void ASpecSaysWhereItsNumbersAre()
    {
        Assert.Equal(
            ["base_color", "emissive", "metallic", "perceptual_roughness", "reflectance", "alpha_cutoff", "tiling", "offset"],
            MaterialSpec.Fields.Select(field => field.Name));

        Assert.Equal([0, 16, 32, 36, 40, 44, 48, 56], MaterialSpec.Fields.Select(field => field.Offset));
        Assert.Equal([4, 4, 1, 1, 1, 1, 2, 2], MaterialSpec.Fields.Select(field => field.Count));
        Assert.All(MaterialSpec.Fields, field => Assert.Equal(FieldKind.F32, field.Kind));
    }

    /// <summary>A number goes in at an offset and comes back out of one.</summary>
    [Fact]
    public void ANumberGoesInAtAnOffsetAndComesBackOut()
    {
        MaterialField roughness = MaterialSpec.Fields.Single(field => field.Name == "perceptual_roughness");
        MaterialField color = MaterialSpec.Fields.Single(field => field.Name == "base_color");

        MaterialSpec spec = MaterialSpec.Default
            .With(roughness.Offset, roughness.Kind, 0.25)
            .With(color.Offset + (2 * sizeof(float)), color.Kind, 0.5);

        Assert.Equal(0.25f, spec.PerceptualRoughness);
        Assert.Equal(0.5f, spec.BaseColor.B);
        Assert.Equal(0.25, spec.Read(roughness, 0), 5);
        Assert.Equal(0.5, spec.Read(color, 2), 5);

        // Nothing else moved, which is the property an editor sending a whole description needs.
        Assert.Equal(MaterialSpec.Default.BaseColor.R, spec.BaseColor.R);
        Assert.Equal(MaterialSpec.Default.Reflectance, spec.Reflectance);
        Assert.Equal(MaterialSpec.Default.BaseColorTexture, spec.BaseColorTexture);
    }

    /// <summary>Two specs match when their bytes do, and not when a float was rounded.</summary>
    [Fact]
    public void TwoSpecsMatchWhenTheirBytesDo()
    {
        MaterialSpec one = MaterialSpec.Default;
        MaterialSpec same = MaterialSpec.Default;
        MaterialSpec other = MaterialSpec.Colored(new Color(1f, 0f, 0f));

        Assert.True(one.Matches(same));
        Assert.False(one.Matches(other));

        // A double that an f32 cannot hold is a different surface after the round trip, and
        // saying otherwise would leave a panel holding an edit the world never took.
        MaterialField metallic = MaterialSpec.Fields.Single(field => field.Name == "metallic");
        Assert.False(one.With(metallic.Offset, metallic.Kind, 0.1).Matches(one));
    }

    /// <summary>Every field of a spec counts when two are compared, so none sits in the bytes left out.</summary>
    [Fact]
    public void EveryFieldOfASpecIsCompared()
    {
        FieldInfo[] fields = typeof(MaterialSpec).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.NotEmpty(fields);

        foreach (FieldInfo field in fields)
        {
            object changed = MaterialSpec.Default;
            field.SetValue(changed, Other(field.GetValue(changed)!));
            Assert.False(MaterialSpec.Default.Matches((MaterialSpec)changed), field.Name);
        }
    }

    /// <summary>Two specs match whatever the padding after their last field holds, as Rust need not write it.</summary>
    [Fact]
    public void ThePaddingAfterTheLastFieldIsNotCompared()
    {
        MaterialSpec spec = MaterialSpec.Default;
        MaterialSpec written = spec;
        Span<byte> bytes = MemoryMarshal.AsBytes(new Span<MaterialSpec>(ref written));
        int end = At(ref written, ref written.Uv1Textures) + Unsafe.SizeOf<StandardTextures>();
        Assert.True(end < bytes.Length, "a spec has padding after its last field");

        bytes[end..].Fill(0xAB);

        Assert.True(spec.Matches(written));
        Assert.True(written.Matches(spec));
    }

    /// <summary>A material can be changed after it is made.</summary>
    [Fact]
    public void AMaterialCanBeChangedAfterItIsMade()
    {
        using World world = Assets();

        MaterialId material = world.CreateMaterial(MaterialSpec.Default);

        MaterialSpec wanted = MaterialSpec.Colored(new Color(0f, 0.5f, 1f));
        wanted.Metallic = 1f;
        wanted.Transparency = AlphaKind.Blend;

        world.UpdateMaterial(material, wanted);

        MaterialSpec described = world.SpecOf(material);
        Assert.True(described.Matches(wanted));
        Assert.Equal(AlphaKind.Blend, described.Transparency);
    }

    /// <summary>Everything drawn with it changes at once, without anything finding them.</summary>
    /// <remarks>
    /// The entities are never named by the edit. They carry the engine's handle, and the handle
    /// now names a different surface - which is the whole reason this is one call rather than one
    /// per entity.
    /// </remarks>
    [Fact]
    public void EverythingDrawnWithItChangesAtOnce()
    {
        using World world = Assets();

        MeshId mesh = world.CreateMesh(new MeshData
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Indices = [0, 1, 2],
        });

        MaterialId material = world.CreateMaterial(MaterialSpec.Default);

        var transform = world.Transform();
        var node = world.CreateArchetype(transform.Id);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(node, 2);
        batch.GetSpan<Transform>(0).Fill(Transform.Identity);
        ulong[] entities = batch.Entities.ToArray();
        world.Apply(commands);

        commands.SetMesh(entities, mesh, material);
        world.Apply(commands);

        world.UpdateMaterial(material, MaterialSpec.Colored(new Color(1f, 0f, 0f)));

        foreach (ulong entity in entities)
        {
            (MeshId Mesh, MaterialId Material)? drawn = world.MeshOf(entity);
            Assert.NotNull(drawn);
            Assert.Equal(material, drawn.Value.Material);
            Assert.Equal(1f, world.SpecOf(drawn.Value.Material).BaseColor.R);
        }
    }

    /// <summary>A description the engine cannot build leaves the material alone.</summary>
    [Fact]
    public void ADescriptionTheEngineCannotBuildIsRefused()
    {
        using World world = Assets();

        MaterialSpec original = MaterialSpec.Colored(new Color(0.25f, 0.25f, 0.25f));
        MaterialId material = world.CreateMaterial(original);

        MaterialSpec nonsense = original;
        nonsense.Transparency = (AlphaKind)99;
        Assert.Throws<AbyssException>(() => world.UpdateMaterial(material, nonsense));

        MaterialSpec missing = original.WithTexture(7);
        Assert.Throws<AbyssException>(() => world.UpdateMaterial(material, missing));

        Assert.Throws<AbyssException>(
            () => world.UpdateMaterial(new MaterialId(material.Value + 1), original));

        Assert.True(world.SpecOf(material).Matches(original));
    }

    /// <summary>Changing a material read out of a file takes it away from the file.</summary>
    /// <remarks>
    /// <b>Three things follow together and none is optional.</b> The description becomes the
    /// caller's; the path is dropped, so a scene writes the numbers rather than a path that would
    /// discard the edit on the next open; and the path is free again, so loading that file gives a
    /// second surface rather than this one.
    /// </remarks>
    [Fact]
    public void ChangingALoadedMaterialTakesItAwayFromTheFile()
    {
        using World world = Assets().WithModels(Root);

        MaterialId material = world.LoadMaterial(Surface);
        Assert.Equal(AssetState.Loaded, Settle(world, material));
        Assert.Equal(Surface, world.PathOf(material));

        MaterialSpec spec = world.SpecOf(material);
        spec.Metallic = 1f;
        world.UpdateMaterial(material, spec);

        Assert.Equal(string.Empty, world.PathOf(material));
        Assert.Equal(AssetState.NotLoaded, world.StateOf(material));
        Assert.True(world.SpecOf(material).Matches(spec));

        MaterialId reloaded = world.LoadMaterial(Surface);
        Assert.NotEqual(material, reloaded);
        Assert.Equal(Surface, world.PathOf(reloaded));
    }

    /// <summary>An edit made before the model's import lands wins rather than being overwritten.</summary>
    /// <remarks>
    /// The case that decides whether this is usable at all: a material loaded on the first frame
    /// is filled in as its model's import lands, so an edit made in between would be undone - and
    /// <i>whether</i> it was undone would depend on how fast the disk is.
    /// </remarks>
    [Fact]
    public void AnEditBeatsAFileThatHasNotLandedYet()
    {
        using World world = Assets();

        MaterialId material = world.LoadMaterial(Surface);

        MaterialSpec wanted = MaterialSpec.Colored(new Color(0f, 1f, 0f));
        world.UpdateMaterial(material, wanted);

        world.WithModels(Root);
        for (int frame = 0; frame < 20; frame++)
        {
            world.RunBevyFrame();
            world.Tick();
        }

        Assert.True(world.SpecOf(material).Matches(wanted));
        Assert.Equal(string.Empty, world.PathOf(material));
    }

    private static int At<T>(ref MaterialSpec spec, ref T field)
        where T : unmanaged => (int)Unsafe.ByteOffset(
            ref Unsafe.As<MaterialSpec, byte>(ref spec),
            ref Unsafe.As<T, byte>(ref field));

    /// <summary>A value of a spec's field that is not <paramref name="value"/>.</summary>
    private static object Other(object value) => value switch
    {
        bool on => !on,
        float number => number + 1f,
        ulong id => id ^ 1,
        Color color => color with { R = color.R + 1f },
        Enum rule => Enum.ToObject(rule.GetType(), Convert.ToUInt32(rule, CultureInfo.InvariantCulture) ^ 1),
        _ => throw new InvalidOperationException($"a spec's field of a kind this test cannot change: {value.GetType()}"),
    };
}
