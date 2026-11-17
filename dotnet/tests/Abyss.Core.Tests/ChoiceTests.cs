using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// The enums a component holds, through the ABI: found, read and set by name, as JSON as Bevy's
/// reflection writes it — <c>Visibility</c> and a light's color among them.
/// </summary>
public sealed class ChoiceTests
{
    private static ulong Spawned(World world)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    private static ComponentId Named(World world, string name) =>
        world.ComponentByName(name) ?? throw new Xunit.Sdk.XunitException($"no component called {name}");

    /// <summary>
    /// <c>Visibility</c> is an enum itself, at the empty path, and every variant it has starts as
    /// itself.
    /// </summary>
    [Fact]
    public void VisibilityIsAChoiceOfThree()
    {
        using World world = World.Create();

        ComponentChoice visibility = Assert.Single(world.ChoicesOf(Named(world, "Visibility")));

        Assert.Equal(string.Empty, visibility.Path);
        Assert.Equal(
            [new ChoiceVariant("Inherited", "\"Inherited\""), new ChoiceVariant("Hidden", "\"Hidden\""), new ChoiceVariant("Visible", "\"Visible\"")],
            visibility.Variants);
    }

    /// <summary>
    /// A light's color is an enum over color spaces, at the path its field has, and choosing sRGB
    /// starts from sRGB's own default with its fields in the order the type declares them.
    /// </summary>
    [Fact]
    public void ALightsColorIsAChoiceOfColorSpaces()
    {
        using World world = World.Create();

        ComponentChoice color = Assert.Single(world.ChoicesOf(Named(world, "DirectionalLight")), choice => choice.Path == "color");
        ChoiceVariant srgba = Assert.Single(color.Variants, variant => variant.Name == "Srgba");

        Assert.StartsWith("{\"Srgba\":{\"red\":", srgba.Value);
        Assert.Equal("Srgba", ComponentChoice.VariantOf(srgba.Value!));
    }

    /// <summary>
    /// A camera's projection can be made orthographic: Bevy gives an orthographic projection no
    /// default, and its <c>FromWorld</c> starts it as Bevy's 3D one, a world unit to a pixel, which
    /// set on a camera makes it orthographic.
    /// </summary>
    [Fact]
    public void AProjectionCanBeMadeOrthographic()
    {
        using World world = World.Create();
        ulong entity = Spawned(world);
        ComponentId projection = Named(world, "Projection");
        world.AddComponent(entity, projection);

        ComponentChoice choice = Assert.Single(world.ChoicesOf(projection));
        ChoiceVariant orthographic = Assert.Single(choice.Variants, variant => variant.Name == "Orthographic");

        Assert.NotNull(orthographic.Value);
        Assert.Contains("\"scaling_mode\":\"WindowSize\",\"scale\":1.0", orthographic.Value, StringComparison.Ordinal);

        world.SetChoice(entity, projection, string.Empty, orthographic.Value);
        Assert.Equal("Orthographic", ComponentChoice.VariantOf(world.ChoicesIn(entity, projection)[string.Empty]));
    }

    /// <summary>A value set by name is the value read back, and the entity is hidden by it.</summary>
    [Fact]
    public void AValueSetIsTheValueRead()
    {
        using World world = World.Create();
        ulong entity = Spawned(world);
        ComponentId visibility = Named(world, "Visibility");
        ComponentId light = Named(world, "DirectionalLight");
        world.AddComponent(entity, light);

        const string orange = "{\"Srgba\":{\"red\":1.0,\"green\":0.5,\"blue\":0.0,\"alpha\":1.0}}";
        world.SetChoice(entity, visibility, string.Empty, "\"Hidden\"");
        world.SetChoice(entity, light, "color", orange);

        Assert.Equal("\"Hidden\"", world.ChoicesIn(entity, visibility)[string.Empty]);
        Assert.Equal(orange, world.ChoicesIn(entity, light)["color"]);
    }

    /// <summary>What is not a value of the enum is refused, and a path that names none is refused as that.</summary>
    [Fact]
    public void WhatIsNotAValueIsRefused()
    {
        using World world = World.Create();
        ulong entity = Spawned(world);
        ComponentId visibility = Named(world, "Visibility");
        world.AddComponent(entity, visibility);

        AbyssException wrong = Assert.Throws<AbyssException>(() => world.SetChoice(entity, visibility, string.Empty, "\"Purple\""));
        Assert.Equal(AbyssStatus.InvalidChoice, wrong.Status);

        AbyssException nowhere = Assert.Throws<AbyssException>(() => world.SetChoice(entity, visibility, "color", "\"Hidden\""));
        Assert.Equal(AbyssStatus.ChoiceNotFound, nowhere.Status);

        Assert.Equal("\"Inherited\"", world.ChoicesIn(entity, visibility)[string.Empty]);
    }

    /// <summary>A component declared from C# holds no enum: its fields are numbers, all of them.</summary>
    [Fact]
    public void ADeclaredComponentHoldsNoChoice()
    {
        using World world = World.Create();

        Assert.Empty(world.ChoicesOf(Thrust.Register(world).Id));
    }

    /// <summary>A value names its variant: itself when it holds nothing, its one key when it does.</summary>
    [Fact]
    public void AValueNamesItsVariant()
    {
        Assert.Equal("Hidden", ComponentChoice.VariantOf("\"Hidden\""));
        Assert.Equal("Srgba", ComponentChoice.VariantOf("{\"Srgba\":{\"red\":1.0}}"));
        Assert.Null(ComponentChoice.VariantOf("1.5"));
        Assert.Null(ComponentChoice.VariantOf("{"));
    }
}
