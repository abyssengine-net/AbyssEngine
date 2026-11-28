using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Core.Tests;

/// <summary>A game's component that says how its fields are shown.</summary>
[AbyssComponent]
public partial struct Gauge
{
    /// <summary>A number with a slider and a tooltip.</summary>
    [Range(0f, 10f)]
    [Tooltip("How fast it goes.")]
    public float Speed;

    /// <summary>A whole number with ends that are not whole.</summary>
    [Range(-1.5, 3.5)]
    public int Level;

    /// <summary>Something the inspector leaves out.</summary>
    [HideInInspector]
    public bool Secret;

    /// <summary>A struct with a tooltip of its own.</summary>
    [Tooltip("Where it points.")]
    public Axes Aim;
}

/// <summary>
/// What a component says about showing its fields - <c>[Range]</c>, <c>[Tooltip]</c>,
/// <c>[HideInInspector]</c> - from the attribute, through the generator, to where an inspector
/// asks for it.
/// </summary>
public sealed class FieldHintTests
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Pair
    {
        public float Amount;
        public bool On;
        public Axes Aim;
    }

    private static readonly ComponentFieldSpec[] PairFields =
    [
        new("Amount", 0, FieldKind.F32, 1),
        new("On", 4, FieldKind.Bool, 1),
        new("Aim.X", 8, FieldKind.F32, 1),
        new("Aim.Y", 12, FieldKind.F32, 1),
    ];

    /// <summary>The attributes come back as the component's hints, by its id, in the order written.</summary>
    [Fact]
    public void AComponentsAttributesComeBackAsItsHints()
    {
        using World world = World.Create();
        ComponentType<Gauge> gauge = Gauge.Register(world);

        Assert.Equal(
            [
                new FieldHint("Speed") { Range = new FieldRange(0, 10), Tooltip = "How fast it goes." },
                new FieldHint("Level") { Range = new FieldRange(-1.5, 3.5) },
                new FieldHint("Secret") { Hidden = true },
                new FieldHint("Aim") { Tooltip = "Where it points." },
            ],
            world.HintsOf(gauge.Id));
    }

    /// <summary>A component that said nothing has nothing to say, and nor has one Bevy declared.</summary>
    [Fact]
    public void AComponentThatSaidNothingHasNoHints()
    {
        using World world = World.Create();

        Assert.Empty(world.HintsOf(Thrust.Register(world).Id));
        Assert.Empty(world.HintsOf(world.Transform().Id));
    }

    /// <summary>A hint may name a struct as well as a number, and names only what the table has.</summary>
    [Fact]
    public void AHintNamesAFieldOrAStructAndNothingElse()
    {
        using World world = World.Create();

        ComponentType<Pair> pair = world.RegisterComponent<Pair>(PairFields, [new FieldHint("Aim") { Hidden = true }], "Pair");
        Assert.True(Assert.Single(world.HintsOf(pair.Id)).Hidden);

        Assert.Throws<ArgumentException>(() => world.RegisterComponent<Pair>(PairFields, [new FieldHint("Ai") { Hidden = true }], "Pair"));
        Assert.Throws<ArgumentException>(() => world.RegisterComponent<Pair>(PairFields, [new FieldHint("Speed") { Tooltip = "?" }], "Pair"));
    }

    /// <summary>
    /// A hint's lists are kept as arrays of the engine's own, whatever list they were given as: a
    /// collection expression's is a type of the assembly it is written in, which a game rebuilt could
    /// not be unloaded past while the world held it.
    /// </summary>
    [Fact]
    public void AHintsListsAreKeptAsTheEnginesOwnArrays()
    {
        using World world = World.Create();
        var choices = new List<FieldChoice> { new("Up", 0), new("Down", 1) };
        var named = new List<string> { "Was" };
        var ints = new ComponentFieldSpec[] { new("Way", 0, FieldKind.I32, 1) };

        ComponentType<int> way = world.RegisterComponent<int>(ints, [new FieldHint("Way") { Choices = choices, FormerNames = named }], "Way");

        FieldHint kept = Assert.Single(world.HintsOf(way.Id));
        Assert.IsType<FieldChoice[]>(kept.Choices);
        Assert.IsType<string[]>(kept.FormerNames);
        Assert.Equal(choices, kept.Choices);
        Assert.Equal(named, kept.FormerNames);
    }

    /// <summary>
    /// A range is refused on what is not a number, and on a whole-number field with no whole number
    /// in it - the generator's three complaints, made of a table written by hand.
    /// </summary>
    [Fact]
    public void ARangeThatCannotBoundItsFieldIsRefused()
    {
        using World world = World.Create();
        var nothingWhole = new ComponentFieldSpec[] { new("Count", 0, FieldKind.I32, 1) };

        Assert.Throws<ArgumentException>(() => world.RegisterComponent<Pair>(PairFields, [new FieldHint("On") { Range = new FieldRange(0, 1) }], "Pair"));
        Assert.Throws<ArgumentException>(() => world.RegisterComponent<Pair>(PairFields, [new FieldHint("Aim") { Range = new FieldRange(0, 1) }], "Pair"));
        Assert.Throws<ArgumentException>(() => world.RegisterComponent<Pair>(PairFields, [new FieldHint("Amount") { Range = new FieldRange(2, 1) }], "Pair"));
        Assert.Throws<ArgumentException>(() => world.RegisterComponent<int>(nothingWhole, [new FieldHint("Count") { Range = new FieldRange(0.2, 0.8) }], "Count"));
    }

    /// <summary>A hint covers its own field and what is inside it, and not a field whose name merely starts the same.</summary>
    [Fact]
    public void AHintCoversItsFieldAndWhatIsInsideIt()
    {
        var aim = new FieldHint("Aim");

        Assert.True(aim.Covers("Aim"));
        Assert.True(aim.Covers("Aim.X"));
        Assert.False(aim.Covers("Aimless"));
        Assert.False(aim.Covers("Ai"));
    }

    /// <summary>On a whole-number field a range is the whole numbers inside it; on a float, itself.</summary>
    [Fact]
    public void ARangeOnAWholeNumberIsTheWholeNumbersInsideIt()
    {
        var range = new FieldRange(0.5, 7.5);

        Assert.Equal(new FieldRange(1, 7), range.For(FieldKind.I32));
        Assert.Equal(new FieldRange(1, 7), range.For(FieldKind.U8));
        Assert.Equal(range, range.For(FieldKind.F32));
        Assert.Null(new FieldRange(0.2, 0.8).For(FieldKind.I64));
    }
}
