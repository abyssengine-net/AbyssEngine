using System.Runtime.InteropServices;

namespace Abyss.Core.Tests;

/// <summary>A component a networked game might declare, holding numbers of every kind: what to copy and what not.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Carrier
{
    /// <summary>Meters a second: the same number everywhere.</summary>
    public float Speed;

    /// <summary>What it follows: an entity, by this copy's number for it.</summary>
    public EntityRef Target;

    /// <summary>What it says: a text the engine keeps, by its handle.</summary>
    public SharedText Label;

    /// <summary>A body a native library made, by the number it gave out.</summary>
    public BodyHandle Body;

    /// <summary>More of them.</summary>
    public FixedList8<BodyHandle> Bodies;

    /// <summary>A struct of the game's, one of whose numbers is a handle.</summary>
    public Cargo Load;

    /// <summary>What it stands on: an entity's number, kept as a plain number.</summary>
    [ProcessLocal]
    public ulong Ground;

    /// <summary>A prefab, by its lasting identity: the same in every copy of the game.</summary>
    public PrefabRef Spawns;
}

/// <summary>A package's own handle: a plain number the generator describes, which means something only where it was made.</summary>
[ProcessLocal]
[StructLayout(LayoutKind.Sequential)]
public struct BodyHandle
{
    /// <summary>The library's number for the body.</summary>
    public ulong Value;
}

/// <summary>Something carried: a body, and how many.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Cargo
{
    /// <summary>The body.</summary>
    public BodyHandle Body;

    /// <summary>How many.</summary>
    public int Count;
}

/// <summary>
/// A component's fields that hold a number meaning something only in the running copy of the game that made it - an
/// entity's, a shared text's handle, a handle a native library gave out - are hinted so, for whatever copies a component
/// to another copy of the game.
/// </summary>
public sealed class ProcessLocalTests
{
    /// <summary>
    /// The generator hints every field marked <see cref="ProcessLocalAttribute"/> or of a type marked so, inside a struct of
    /// the game's and as a fixed list's items too, and none that is the same in every copy: a number, an asset by its
    /// identity.
    /// </summary>
    [Fact]
    public void ALocalNumberIsHintedSo()
    {
        string[] local = [.. Carrier.AbyssHints.ToArray().Where(hint => hint.ProcessLocal).Select(hint => hint.Field)];

        Assert.Equal(["Target", "Label", "Body", "Bodies", "Load.Body", "Ground"], local);

        using World world = World.Create();
        ComponentType<Carrier> carrier = Carrier.Register(world);
        Assert.Equal(local, world.HintsOf(carrier.Id).Where(hint => hint.ProcessLocal).Select(hint => hint.Field));
        Assert.Contains(world.LayoutOf(carrier.Id)!.Fields, field => field.Name == "Body.Value" && field.Kind == FieldKind.U64);
    }

    /// <summary>Every number the engine hands out while a game runs is marked as one; an asset's lasting identity is not.</summary>
    [Theory]
    [InlineData(typeof(EntityRef))]
    [InlineData(typeof(SharedText))]
    [InlineData(typeof(MeshId))]
    [InlineData(typeof(MaterialId))]
    [InlineData(typeof(ImageId))]
    [InlineData(typeof(ShaderId))]
    [InlineData(typeof(ClipId))]
    [InlineData(typeof(AudioClipId))]
    [InlineData(typeof(Sound))]
    [InlineData(typeof(PrefabId))]
    [InlineData(typeof(SceneId))]
    [InlineData(typeof(TweenId))]
    [InlineData(typeof(WindowId))]
    [InlineData(typeof(ComponentId))]
    [InlineData(typeof(ResourceId))]
    [InlineData(typeof(SystemId))]
    [InlineData(typeof(Archetype))]
    public void TheEnginesRunTimeNumbersAreMarked(Type type) =>
        Assert.Single(type.GetCustomAttributes(typeof(ProcessLocalAttribute), inherit: false));

    /// <summary>What names an asset by its lasting identity is the same in every copy of the game, so it is not marked.</summary>
    [Fact]
    public void AnAssetByItsIdentityIsNotMarked() =>
        Assert.Empty(typeof(PrefabRef).GetCustomAttributes(typeof(ProcessLocalAttribute), inherit: false));
}
