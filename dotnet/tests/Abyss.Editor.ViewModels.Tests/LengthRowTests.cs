using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A length as the inspector's model keeps it: its unit and its number, chosen and typed as one
/// value, copied and pasted as <c>320px</c>; an optional number among them, auto where it holds
/// none; and a UI element's short layout lists as words.
/// </summary>
public sealed class LengthRowTests
{
    private const ulong A = 1;
    private const ulong B = 2;

    /// <summary>Bevy's <c>Val</c>, as the engine describes it.</summary>
    private static readonly ComponentChoice Width = new(
        "width",
        [
            new ChoiceVariant("Auto", "\"Auto\""),
            new ChoiceVariant("Px", "{\"Px\":0.0}"),
            new ChoiceVariant("Percent", "{\"Percent\":0.0}"),
            new ChoiceVariant("Vw", "{\"Vw\":0.0}"),
            new ChoiceVariant("Vh", "{\"Vh\":0.0}"),
            new ChoiceVariant("VMin", "{\"VMin\":0.0}"),
            new ChoiceVariant("VMax", "{\"VMax\":0.0}"),
        ]);

    /// <summary>An <c>Option&lt;f32&gt;</c>, as the engine describes it: none, which it makes no value of, and a number.</summary>
    private static readonly ComponentChoice Ratio = new("aspect_ratio", [new ChoiceVariant("None", null), new ChoiceVariant("Some", "0.0")]);

    private static readonly ComponentChoice Display = new(
        "display",
        [new ChoiceVariant("Flex", "\"Flex\""), new ChoiceVariant("Grid", "\"Grid\""), new ChoiceVariant("Block", "\"Block\""), new ChoiceVariant("None", "\"None\"")]);

    /// <summary>An enum one of whose variants holds more than a number: no length.</summary>
    private static readonly ComponentChoice Clear = new(
        "clear_color",
        [new ChoiceVariant("Default", "\"Default\""), new ChoiceVariant("Custom", "{\"Custom\":{\"Srgba\":{\"red\":0.0,\"green\":0.0,\"blue\":0.0,\"alpha\":1.0}}}")]);

    private static ComponentSnapshot Node(string width, string ratio = "null", string display = "\"Flex\"") =>
        Snapshots.Undescribed(9, "Node", 64) with
        {
            Choices = [new ChoiceSnapshot(Width, width), new ChoiceSnapshot(Ratio, ratio), new ChoiceSnapshot(Display, display)],
        };

    private static InspectorViewModel Inspecting(ComponentSnapshot component, params (ulong Entity, ComponentSnapshot Component)[] others)
    {
        var inspector = new InspectorViewModel();
        if (others.Length > 0)
        {
            inspector.Inspect(A, [.. others.Select(other => other.Entity)]);
        }

        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1), Snapshots.Entity(2)], selected: A, components: [component]) with
        {
            Also = [.. others.Select(other => new InspectionSnapshot(1, other.Entity, 2, 0, [], [other.Component]))],
        });
        return inspector;
    }

    private static ChoiceViewModel Choice(InspectorViewModel inspector, string path) =>
        inspector.Components.Single(each => each.Name == "Node").Choices.Single(choice => choice.Path == path);

    /// <summary>Every value a choice was given, in turn, as the change after it, a change of several picked each of theirs.</summary>
    private static List<string> Written(InspectorViewModel inspector)
    {
        List<string> written = [];
        inspector.Changed += change =>
        {
            foreach (Change each in change is ManyChange many ? many.Changes : [change])
            {
                if (each is ChoiceChange chosen)
                {
                    written.Add(chosen.After);
                }
            }
        };

        return written;
    }

    /// <summary>
    /// A <c>Val</c> is a length: its units as CSS writes them, the one it holds, and its number a box;
    /// a unit chosen keeps the number, auto drops it, and a number typed into auto is given in px. An
    /// enum a variant of which holds more than a number is none.
    /// </summary>
    [Fact]
    public void AValIsANumberAndAUnit()
    {
        InspectorViewModel inspector = Inspecting(Node("{\"Px\":320.0}"));
        ChoiceViewModel width = Choice(inspector, "width");
        List<string> written = Written(inspector);

        Assert.Equal(["auto", "px", "%", "vw", "vh", "vmin", "vmax"], width.Units!.Select(unit => unit.Label));
        Assert.Equal(new UnitChoice("Px", "px", true), width.Unit);
        Assert.Equal(320, Assert.Single(width.Fields).Shown.Single().Value);
        Assert.False(width.AsWords);

        Assert.True(width.ChooseUnit("Percent"));
        Assert.False(width.ChooseUnit("Percent"), "the unit it holds");
        Assert.True(width.ChooseUnit("Auto"));
        Assert.True(width.SetNumber(12));
        Assert.Equal(["{\"Percent\":320}", "\"Auto\"", "{\"Px\":12}"], written);

        var other = new InspectorViewModel();
        other.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: A, components: [Snapshots.Undescribed(3, "Camera", 8) with { Choices = [new ChoiceSnapshot(Clear, "\"Default\"")] }]));
        Assert.Null(Assert.Single(other.Components.Single().Choices).Units);
    }

    /// <summary>
    /// An optional number is a length whose units are auto, holding none, and a number: read off what
    /// it holds, written bare or as nothing, and its number edited as any number is.
    /// </summary>
    [Fact]
    public void AnOptionalNumberIsAutoOrANumber()
    {
        InspectorViewModel inspector = Inspecting(Node("\"Auto\"", ratio: "1.5"));
        ChoiceViewModel ratio = Choice(inspector, "aspect_ratio");
        List<string> written = Written(inspector);

        Assert.Equal(["auto", "number"], ratio.Units!.Select(unit => unit.Label));
        Assert.All(ratio.Units!, unit => Assert.True(ratio.CanChooseUnit(unit), unit.Label));
        Assert.Equal("Some", ratio.Variant);
        FieldValueViewModel box = Assert.Single(ratio.Fields).Shown.Single();
        Assert.Equal(1.5, box.Value);

        box.Value = 2;
        Assert.True(ratio.ChooseUnit("None"));
        Assert.Equal(["2", "null"], written);

        inspector = Inspecting(Node("\"Auto\"", ratio: "null"));
        ratio = Choice(inspector, "aspect_ratio");
        written = Written(inspector);
        Assert.Equal("None", ratio.Variant);
        Assert.Empty(ratio.Fields);
        Assert.True(ratio.SetNumber(1.78));
        Assert.Equal(["1.78"], written);

        // What no length can hold — the library's text box reads "nan" as a number — asks nothing.
        Assert.False(ratio.SetNumber(double.NaN));
        Assert.False(ratio.SetNumber(double.PositiveInfinity));
        Assert.Equal(["1.78"], written);
    }

    /// <summary>
    /// A length is copied as its number and its unit, <c>320px</c>, or its unit alone, <c>auto</c>;
    /// pasted so, or as a number alone, which keeps its unit; anything else refused.
    /// </summary>
    [Fact]
    public void ALengthIsCopiedAndPastedWithItsUnit()
    {
        InspectorViewModel inspector = Inspecting(Node("{\"Px\":320.0}"));
        ChoiceViewModel width = Choice(inspector, "width");
        ICopyable copy = width.LengthCopy!;
        List<string> written = Written(inspector);

        Assert.Equal("320px", copy.Copied);
        Assert.NotNull(copy.WhyNotPasted("wide"));
        Assert.NotNull(copy.WhyNotPasted("12auto"));
        Assert.True(copy.Paste("50%"));
        Assert.True(copy.Paste("auto"));
        Assert.True(copy.Paste("7"));
        Assert.Equal(["{\"Percent\":50}", "\"Auto\"", "{\"Px\":7}"], written);

        Assert.Equal("auto", Choice(Inspecting(Node("\"Auto\"")), "width").LengthCopy!.Copied);
        Assert.Equal("1.5", Choice(Inspecting(Node("\"Auto\"", ratio: "1.5")), "aspect_ratio").LengthCopy!.Copied);
    }

    /// <summary>
    /// Picked with another in another unit, a length's unit is a dash, and a number typed is given to
    /// each in its own unit, as one change.
    /// </summary>
    [Fact]
    public void ANumberTypedIsGivenToEachPickedInItsOwnUnit()
    {
        InspectorViewModel inspector = Inspecting(Node("{\"Px\":320.0}"), (B, Node("{\"Percent\":50.0}")));
        ChoiceViewModel width = Choice(inspector, "width");
        List<string> written = Written(inspector);

        Assert.True(width.Mixed);
        Assert.Null(width.LengthCopy!.Copied);
        Assert.True(width.SetNumber(10));
        Assert.Equal(["{\"Px\":10}", "{\"Percent\":10}"], written);
    }

    /// <summary>A UI element's Display is shown as words; the same path on another component is not.</summary>
    [Fact]
    public void ANodesShortListsAreWords()
    {
        Assert.True(Choice(Inspecting(Node("\"Auto\"")), "display").AsWords);

        var other = new InspectorViewModel();
        other.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: A, components: [Snapshots.Undescribed(3, "Panel", 8) with { Choices = [new ChoiceSnapshot(Display, "\"Flex\"")] }]));
        Assert.False(Assert.Single(other.Components.Single().Choices).AsWords);
    }
}
