using System.Text.Json;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// An enum a component holds, as the inspector's model keeps it: a list to choose a variant from,
/// the numbers of the variant chosen under it, and every change a whole value by name.
/// </summary>
public sealed class ChoiceViewModelTests
{
    private const ulong Entity = 1;

    private const string White = "{\"Srgba\":{\"red\":1.0,\"green\":1.0,\"blue\":1.0,\"alpha\":1.0}}";

    private static readonly ComponentChoice Shown = new(
        string.Empty,
        [new ChoiceVariant("Inherited", "\"Inherited\""), new ChoiceVariant("Hidden", "\"Hidden\""), new ChoiceVariant("Visible", "\"Visible\"")]);

    private static readonly ComponentChoice Color = new(
        "color",
        [
            new ChoiceVariant("Srgba", "{\"Srgba\":{\"red\":0.0,\"green\":0.0,\"blue\":0.0,\"alpha\":0.0}}"),
            new ChoiceVariant("Hsla", "{\"Hsla\":{\"hue\":0.0,\"saturation\":0.0,\"lightness\":1.0,\"alpha\":1.0}}"),
            new ChoiceVariant("Oklcha", null),
        ]);

    private static readonly ComponentChoice Samples = new(
        string.Empty,
        [new ChoiceVariant("Standing", "\"Standing\""), new ChoiceVariant("Crouching", "\"Crouching\""), new ChoiceVariant("Prone", "\"Prone\"")]);

    private static ComponentSnapshot Stance(string value) =>
        Snapshots.Undescribed(8, "Stance", 1) with { Choices = [new ChoiceSnapshot(Samples, value)] };

    private static ComponentSnapshot Visibility(string value) =>
        Snapshots.Undescribed(6, "Visibility", 1) with { Choices = [new ChoiceSnapshot(Shown, value)] };

    private static ComponentSnapshot Light(string color) =>
        Snapshots.Described(7, "DirectionalLight", 64, Snapshots.Field("illuminance", 0, 10000)) with
        {
            Choices = [new ChoiceSnapshot(Color, color)],
        };

    private static InspectorViewModel Inspecting(long sequence, params ComponentSnapshot[] components)
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(sequence, [Snapshots.Entity(1)], selected: Entity, components: components));
        return inspector;
    }

    private static ChoiceViewModel Choice(InspectorViewModel inspector, string component) =>
        Assert.Single(inspector.Components.Single(each => each.Name == component).Choices);

    private static List<ChoiceChange> Changes(InspectorViewModel inspector)
    {
        List<ChoiceChange> changes = [];
        inspector.Changed += change =>
        {
            if (change is ChoiceChange chosen)
            {
                changes.Add(chosen);
            }
        };

        return changes;
    }

    /// <summary>
    /// Text alone — a choice with no variants holding a string, an element's <c>Text</c> — is text,
    /// given as one change written as JSON, quotes and letters beyond ASCII as they are; given again,
    /// nothing. An enum, though a variant with nothing in it is written as a string, is not text, and
    /// neither is what the engine keeps of an image.
    /// </summary>
    [Fact]
    public void TextAloneIsTypedAndAnEnumIsNot()
    {
        var text = new ComponentChoice("0", []);
        var image = new ComponentChoice("image", []);
        InspectorViewModel inspector = Inspecting(
            1,
            Snapshots.Undescribed(9, "Text", 1) with { Choices = [new ChoiceSnapshot(text, "\"Menu\"")] },
            Snapshots.Undescribed(10, "ImageNode", 1) with { Choices = [new ChoiceSnapshot(image, "{\"image\":\"ui/logo.png\"}")] },
            Stance("\"Crouching\""));
        List<ChoiceChange> changes = Changes(inspector);

        ChoiceViewModel title = Choice(inspector, "Text");
        Assert.Equal("Menu", title.Text);
        Assert.Equal("Text", title.ComponentName);
        Assert.Null(Choice(inspector, "Stance").Text);
        Assert.Null(Choice(inspector, "ImageNode").Text);
        Assert.False(Choice(inspector, "Stance").SetText("Prone"));

        Assert.True(title.SetText("Ölç \"go\""));
        ChoiceChange change = Assert.Single(changes);
        using (var written = JsonDocument.Parse(change.After))
        {
            Assert.Equal("Ölç \"go\"", written.RootElement.GetString());
        }

        Assert.Contains("Ölç", change.After, StringComparison.Ordinal);
        Assert.Equal("\"Menu\"", change.Before);
        Assert.Equal("Ölç \"go\"", title.Text);
        Assert.False(title.SetText("Ölç \"go\""));
    }

    private static bool SameJson(string left, string right)
    {
        using var a = JsonDocument.Parse(left);
        using var b = JsonDocument.Parse(right);
        return JsonElement.DeepEquals(a.RootElement, b.RootElement);
    }

    /// <summary>
    /// A component that is an enum has a section of its own with a choice in it — but Visibility,
    /// which the header's eye shows.
    /// </summary>
    [Fact]
    public void AnEnumComponentIsAChoiceInItsOwnSection()
    {
        InspectorViewModel inspector = Inspecting(1, Stance("\"Crouching\""), Visibility("\"Hidden\""));

        Assert.Equal(["Stance"], inspector.Sections.Select(section => section.Title));
        Assert.Empty(inspector.Unshown);

        ChoiceViewModel samples = Choice(inspector, "Stance");
        Assert.Equal("Stance", samples.Name);
        Assert.Equal("Crouching", samples.Variant);
        Assert.Equal(["Standing", "Crouching", "Prone"], samples.Variants.Select(variant => variant.Name));
        Assert.Empty(samples.Fields);
        Assert.Equal(string.Empty, inspector.Components[0].Note);
    }

    /// <summary>
    /// Choosing a variant asks for the value the engine said it starts as, and holds it on screen
    /// until the world reports it back.
    /// </summary>
    [Fact]
    public void ChoosingAVariantAsksForItsStartingValueAndHoldsIt()
    {
        InspectorViewModel inspector = Inspecting(1, Visibility("\"Hidden\""));
        List<ChoiceChange> changes = Changes(inspector);
        ChoiceViewModel visibility = Choice(inspector, "Visibility");

        Assert.True(visibility.Choose("Visible"));

        ChoiceChange chosen = Assert.Single(changes);
        Assert.Equal((Entity, string.Empty, "\"Hidden\"", "\"Visible\""), (chosen.Entity, chosen.Path, chosen.Before, chosen.After));
        Assert.Equal("Visibility to Visible", chosen.Name);

        // A capture from before the write landed does not take it back.
        inspector.Apply(Snapshots.Of(2, [Snapshots.Entity(1)], selected: Entity, components: [Visibility("\"Hidden\"")]));
        Assert.Equal("Visible", visibility.Variant);

        // And one after it has, followed by the world changing it, shows the world.
        inspector.Apply(Snapshots.Of(3, [Snapshots.Entity(1)], selected: Entity, components: [Visibility("\"Visible\"")]));
        inspector.Apply(Snapshots.Of(4, [Snapshots.Entity(1)], selected: Entity, components: [Visibility("\"Inherited\"")]));
        Assert.Equal("Inherited", visibility.Variant);
    }

    /// <summary>The variant already chosen, and one the engine cannot make from nothing, ask for nothing.</summary>
    [Fact]
    public void WhatCannotBeChosenAsksForNothing()
    {
        InspectorViewModel inspector = Inspecting(1, Light(White));
        List<ChoiceChange> changes = Changes(inspector);
        ChoiceViewModel color = Choice(inspector, "DirectionalLight");

        Assert.False(color.Choose("Srgba"));
        Assert.False(color.Choose("Oklcha"));
        Assert.False(color.Choose("Purple"));
        Assert.False(ChoiceViewModel.CanChoose(color.Variants[2]));
        Assert.Empty(changes);
    }

    /// <summary>
    /// The numbers a variant holds are rows under the choice, and changing one asks for the whole
    /// value with that one number changed — the others as they were, in their order.
    /// </summary>
    [Fact]
    public void ANumberInAVariantIsARowAndChangingItWritesTheWholeValue()
    {
        InspectorViewModel inspector = Inspecting(1, Light(White));
        List<ChoiceChange> changes = Changes(inspector);
        ChoiceViewModel color = Choice(inspector, "DirectionalLight");

        Assert.Equal("color", color.Name);
        Assert.Equal(["red", "green", "blue", "alpha"], color.Fields.Select(field => field.Name));

        color.Fields.Single(field => field.Name == "green").Values[0].Value = 0.25;

        ChoiceChange changed = Assert.Single(changes);
        Assert.Equal("color", changed.Path);
        Assert.Equal("DirectionalLight.color.green", changed.Name);
        Assert.True(SameJson("{\"Srgba\":{\"red\":1.0,\"green\":0.25,\"blue\":1.0,\"alpha\":1.0}}", changed.After));
        Assert.Contains("\"red\":1.0,\"green\":0.25", changed.After);
        Assert.Equal(White, changed.Before);
    }

    /// <summary>
    /// What Bevy works out inside a variant — a projection's aspect ratio — is a row shown and not
    /// edited, as a computed number beside it is, and the rest of the variant is edited as ever.
    /// Only while the enum holds that variant: the engine names it with the variant's name.
    /// </summary>
    [Fact]
    public void WhatBevyWorksOutInsideAVariantIsShownAndNotEdited()
    {
        var shape = new ComponentChoice(
            string.Empty,
            [
                new ChoiceVariant("Perspective", "{\"Perspective\":{\"fov\":0.785,\"aspect_ratio\":1.0}}"),
                new ChoiceVariant("Wide", "{\"Wide\":{\"aspect_ratio\":1.0}}"),
            ]);
        ComponentSnapshot projection = Snapshots.Undescribed(8, "Projection", 48) with
        {
            Choices = [new ChoiceSnapshot(shape, "{\"Perspective\":{\"fov\":0.785,\"aspect_ratio\":1.6}}")],
            ComputedFields = ["Perspective.aspect_ratio"],
        };

        InspectorViewModel inspector = Inspecting(1, projection);
        List<ChoiceChange> changes = Changes(inspector);
        ChoiceViewModel choice = Choice(inspector, "Projection");

        Assert.False(choice.Computed);
        Assert.Equal([false, true], choice.Fields.Select(field => field.Computed));

        choice.Fields.Single(field => field.Name == "aspect_ratio").Values[0].Value = 2.0;
        Assert.Empty(changes);

        choice.Fields.Single(field => field.Name == "fov").Values[0].Value = 0.5;
        Assert.True(SameJson("{\"Perspective\":{\"fov\":0.5,\"aspect_ratio\":1.6}}", Assert.Single(changes).After));

        Assert.True(choice.Choose("Wide"));
        Assert.False(Assert.Single(choice.Fields).Computed);
    }

    /// <summary>Another variant lays the rows out again, for the numbers that one holds.</summary>
    [Fact]
    public void AnotherVariantHasItsOwnRows()
    {
        InspectorViewModel inspector = Inspecting(1, Light(White));
        ChoiceViewModel color = Choice(inspector, "DirectionalLight");

        Assert.True(color.Choose("Hsla"));

        Assert.Equal(["hue", "saturation", "lightness", "alpha"], color.Fields.Select(field => field.Name));
        Assert.Equal(1, color.Fields.Single(field => field.Name == "lightness").Values[0].Value);
    }

    /// <summary>
    /// The world agrees when it reports the same value, however it writes its numbers: <c>1.0</c>
    /// where the panel wrote <c>1</c> is not a disagreement to wait out.
    /// </summary>
    [Fact]
    public void TheWorldAgreesWhenItWritesTheSameValueItsOwnWay()
    {
        InspectorViewModel inspector = Inspecting(1, Light(White));
        ChoiceViewModel color = Choice(inspector, "DirectionalLight");

        color.Fields.Single(field => field.Name == "red").Values[0].Value = 0.5;

        // The world writes the value back as the engine writes floats, and then changes it.
        const string landed = "{\"Srgba\":{\"red\":0.5,\"green\":1.0,\"blue\":1.0,\"alpha\":1.0}}";
        const string moved = "{\"Srgba\":{\"red\":0.75,\"green\":1.0,\"blue\":1.0,\"alpha\":1.0}}";
        inspector.Apply(Snapshots.Of(2, [Snapshots.Entity(1)], selected: Entity, components: [Light(landed)]));
        inspector.Apply(Snapshots.Of(3, [Snapshots.Entity(1)], selected: Entity, components: [Light(moved)]));

        Assert.Equal(moved, color.Value);
        Assert.Equal(0.75, color.Fields.Single(field => field.Name == "red").Values[0].Value);
    }

    /// <summary>A whole number in a variant is written whole, and a nested one keeps its place.</summary>
    [Fact]
    public void AWholeNumberIsWrittenWholeAndANestedOneWhereItWas()
    {
        var mode = new ComponentChoice("mode", [new ChoiceVariant("Grid", "{\"Grid\":{\"cells\":4,\"origin\":{\"x\":0.0,\"y\":0.0}}}")]);
        ComponentSnapshot spread = Snapshots.Undescribed(8, "Spread", 16) with
        {
            Choices = [new ChoiceSnapshot(mode, "{\"Grid\":{\"cells\":4,\"origin\":{\"x\":0.0,\"y\":0.0}}}")],
        };

        InspectorViewModel inspector = Inspecting(1, spread);
        List<ChoiceChange> changes = Changes(inspector);
        ChoiceViewModel grid = Choice(inspector, "Spread");

        Assert.Equal(["cells", "origin"], grid.Fields.Select(field => field.Name));
        Assert.Equal(["x", "y"], grid.Fields[1].Values.Select(value => value.Label));

        grid.Fields[0].Values[0].Value = 6.6;
        grid.Fields[1].Values[1].Value = 2.5;

        Assert.Contains("\"cells\":7", changes[0].After);
        Assert.Contains("\"origin\":{\"x\":0.0,\"y\":2.5}", changes[1].After);
    }

    /// <summary>
    /// An enum says how it is shown as a number does: its own tooltip, and hidden where it or the
    /// struct it is inside is hidden. Only a Rust component holds one, and its fields say these
    /// with Bevy's attributes (<c>#[reflect(@Tooltip("..."))]</c>, <c>@HideInInspector</c>).
    /// </summary>
    [Fact]
    public void AnEnumTakesItsTooltipAndIsHiddenAsANumberIs()
    {
        var mode = new ComponentChoice("look.mode", Shown.Variants);
        ComponentSnapshot Lamp(params FieldHint[] hints) =>
            Light(White) with { Choices = [new ChoiceSnapshot(Color, White), new ChoiceSnapshot(mode, "\"Hidden\"")], Hints = hints };

        InspectorViewModel said = Inspecting(
            1,
            Lamp(
                new FieldHint("color") { Tooltip = "What it shines." },
                new FieldHint("look") { Tooltip = "The struct's own, not its enum's.", Hidden = true }));
        ChoiceViewModel[] choices = [.. said.Components.Single().Choices];

        Assert.Equal("What it shines.", choices[0].Tooltip);
        Assert.False(choices[0].Hidden);
        Assert.Null(choices[1].Tooltip);
        Assert.True(choices[1].Hidden);

        ChoiceViewModel[] plain = [.. Inspecting(2, Lamp()).Components.Single().Choices];
        Assert.All(plain, choice => Assert.Null(choice.Tooltip));
        Assert.All(plain, choice => Assert.False(choice.Hidden));

        // A component that is an enum itself has no field to say anything on.
        ComponentSnapshot hiddenWhole = Visibility("\"Inherited\"") with { Hints = [new FieldHint("x") { Hidden = true }] };
        Assert.False(Choice(Inspecting(3, hiddenWhole), "Visibility").Hidden);
    }
}
