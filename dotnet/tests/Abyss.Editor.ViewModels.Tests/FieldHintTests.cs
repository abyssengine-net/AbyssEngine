using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// What a component's author said about its fields - <c>[Range]</c>, <c>[Tooltip]</c> and
/// <c>[HideInInspector]</c> - as the inspector's model keeps it.
/// </summary>
public sealed class FieldHintTests
{
    private const ulong Entity = 1;

    /// <summary>A game's component: a speed with a range and a tooltip, and a switch nobody should see.</summary>
    private static ComponentSnapshot Tuned(double speed = 2, double count = 3) =>
        Snapshots.Described(
            5,
            "Tuned",
            16,
            Snapshots.Field("Speed", 0, speed),
            Snapshots.Field("Count", 4, count, FieldKind.I32),
            Snapshots.Field("Secret", 8, 1, FieldKind.Bool)) with
        {
            Hints =
            [
                new FieldHint("Speed") { Range = new FieldRange(0, 10), Tooltip = "How fast it goes." },
                new FieldHint("Count") { Range = new FieldRange(0.5, 7.5) },
                new FieldHint("Secret") { Hidden = true },
            ],
        };

    /// <summary>A component holding a struct: a row of boxes, one of them hidden, and a tooltip on each level.</summary>
    private static ComponentSnapshot Carried(params FieldHint[] hints) =>
        Snapshots.Described(
            6,
            "Carried",
            12,
            Snapshots.Field("Stats.Health", 0, 100, FieldKind.I32),
            Snapshots.Field("Stats.Mana", 4, 50, FieldKind.I32),
            Snapshots.Field("Stats.Seed", 8, 7, FieldKind.U32)) with
        {
            Hints = hints,
        };

    private static InspectorViewModel Inspecting(params ComponentSnapshot[] components)
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: Entity, components: components));
        return inspector;
    }

    private static FieldViewModel Row(InspectorViewModel inspector, string component, string row) =>
        inspector.Components.Single(each => each.Name == component).Fields.Single(field => field.Name == row);

    /// <summary>
    /// A number with a range holds what a person sets inside it, typed or dragged - and still shows
    /// what the world holds past its ends.
    /// </summary>
    [Fact]
    public void ARangeHoldsAnEditInsideItButShowsTheWorldAsItIs()
    {
        InspectorViewModel inspector = Inspecting(Tuned());
        List<FieldEdit> edits = Changes.Fields(inspector);
        FieldValueViewModel speed = Row(inspector, "Tuned", "Speed").Values[0];

        Assert.Equal(new FieldRange(0, 10), speed.Range);

        speed.Text = "25";
        Assert.Equal(10, speed.Value);

        speed.Value = -3;
        Assert.Equal(0, speed.Value);

        Assert.Equal([10d, 0d], edits.Select(edit => edit.Value));

        // A system that pushed it past the end is shown doing so, once the edit has landed.
        inspector.Apply(Snapshots.Of(2, [Snapshots.Entity(1)], selected: Entity, components: [Tuned(speed: 0)]));
        inspector.Apply(Snapshots.Of(3, [Snapshots.Entity(1)], selected: Entity, components: [Tuned(speed: 42)]));
        Assert.Equal(42, speed.Value);
    }

    /// <summary>On a whole-number field the range is the whole numbers inside it.</summary>
    [Fact]
    public void OnAWholeNumberTheRangeIsTheWholeNumbersInsideIt()
    {
        InspectorViewModel inspector = Inspecting(Tuned());
        FieldValueViewModel count = Row(inspector, "Tuned", "Count").Values[0];

        Assert.Equal(new FieldRange(1, 7), count.Range);

        count.Value = 0.6;
        Assert.Equal(1, count.Value);
    }

    /// <summary>
    /// A hidden field is out of what the normal view shows and still in what Debug shows, which is
    /// everything.
    /// </summary>
    [Fact]
    public void AHiddenFieldIsLeftOutOfTheNormalViewOnly()
    {
        InspectorViewModel inspector = Inspecting(Tuned());
        FieldViewModel secret = Row(inspector, "Tuned", "Secret");

        Assert.True(secret.Hidden);
        Assert.Empty(secret.Shown);
        Assert.Single(secret.Values);
        Assert.False(Row(inspector, "Tuned", "Speed").Hidden);
    }

    /// <summary>
    /// The row's tooltip is the one on the field it stands for, and on a row of one number it is
    /// the row's alone - on the name, and not on the box as well.
    /// </summary>
    /// <remarks>
    /// Over the slider too, it would cover the row under it while somebody reads the number.
    /// </remarks>
    [Fact]
    public void ATooltipIsOnItsFieldsRow()
    {
        InspectorViewModel inspector = Inspecting(Tuned());
        FieldViewModel speed = Row(inspector, "Tuned", "Speed");

        Assert.Equal("How fast it goes.", speed.Tooltip);
        Assert.Null(speed.Values[0].Tooltip);
        Assert.Null(Row(inspector, "Tuned", "Count").Tooltip);
    }

    /// <summary>
    /// On a struct, the struct's tooltip is its row's and a field's own is its box's; hiding the
    /// struct hides the row, and hiding one field inside it leaves the others.
    /// </summary>
    [Fact]
    public void AStructsHintsAreItsRowsAndItsFieldsAreTheirBoxes()
    {
        InspectorViewModel inspector = Inspecting(Carried(
            new FieldHint("Stats") { Tooltip = "What it has left." },
            new FieldHint("Stats.Health") { Tooltip = "Hit points.", Range = new FieldRange(0, 100) },
            new FieldHint("Stats.Seed") { Hidden = true }));

        FieldViewModel stats = Row(inspector, "Carried", "Stats");

        Assert.Equal("What it has left.", stats.Tooltip);
        Assert.Equal(["Health", "Mana"], stats.Shown.Select(box => box.Label));
        Assert.Equal(3, stats.Values.Count);
        Assert.Equal("Hit points.", stats.Values[0].Tooltip);
        Assert.Equal(new FieldRange(0, 100), stats.Values[0].Range);
        Assert.Null(stats.Values[1].Range);

        InspectorViewModel hidden = Inspecting(Carried(new FieldHint("Stats") { Hidden = true }));
        Assert.True(Row(hidden, "Carried", "Stats").Hidden);
    }

    /// <summary>A component that said nothing is shown as it always was.</summary>
    [Fact]
    public void AComponentThatSaidNothingIsUnchanged()
    {
        InspectorViewModel inspector = Inspecting(Carried());
        FieldViewModel stats = Row(inspector, "Carried", "Stats");

        Assert.Null(stats.Tooltip);
        Assert.False(stats.Hidden);
        Assert.Equal(3, stats.Shown.Count);
        Assert.All(stats.Values, box => Assert.Null(box.Range));
    }
}
