using System.Text.Json;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A color in the inspector as one swatch: Bevy's <c>Color</c> held by a component, a color a
/// variant holds, and a surface's two; each written back where and as it was kept, and a picker's
/// changes one entry to take back.
/// </summary>
public sealed class ColorFieldTests
{
    private const ulong Entity = 1;

    private static readonly ComponentChoice Color = new(
        "color",
        [
            new ChoiceVariant("Srgba", "{\"Srgba\":{\"red\":0.0,\"green\":0.0,\"blue\":0.0,\"alpha\":0.0}}"),
            new ChoiceVariant("LinearRgba", "{\"LinearRgba\":{\"red\":0.0,\"green\":0.0,\"blue\":0.0,\"alpha\":0.0}}"),
            new ChoiceVariant("Hsla", "{\"Hsla\":{\"hue\":0.0,\"saturation\":0.0,\"lightness\":1.0,\"alpha\":1.0}}"),
        ]);

    private static readonly ComponentChoice Clear = new(
        "clear_color",
        [
            new ChoiceVariant("Default", "\"Default\""),
            new ChoiceVariant("Custom", "{\"Custom\":{\"Srgba\":{\"red\":0.0,\"green\":0.0,\"blue\":0.0,\"alpha\":1.0}}}"),
            new ChoiceVariant("None", "\"None\""),
        ]);

    private static ComponentSnapshot Light(string color, params FieldHint[] hints) =>
        Snapshots.Described(7, "DirectionalLight", 64, Snapshots.Field("illuminance", 0, 10000)) with
        {
            Choices = [new ChoiceSnapshot(Color, color)],
            Hints = hints,
        };

    private static InspectorViewModel Inspecting(long sequence, params ComponentSnapshot[] components)
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(sequence, [Snapshots.Entity(1)], selected: Entity, components: components));
        return inspector;
    }

    private static ChoiceViewModel Choice(InspectorViewModel inspector) =>
        Assert.Single(inspector.Components.Single().Choices);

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

    private static string Srgba(double r, double g, double b, double a) =>
        JsonSerializer.Serialize(new { Srgba = new { red = r, green = g, blue = b, alpha = a } });

    private static bool SameJson(string left, string right)
    {
        using var a = JsonDocument.Parse(left);
        using var b = JsonDocument.Parse(right);
        return JsonElement.DeepEquals(a.RootElement, b.RootElement);
    }

    /// <summary>
    /// A light's color kept as sRGB is one swatch, read as light adds up; picked, it is written
    /// back as sRGB, the four channels as the engine's 32-bit numbers, as one change named for the
    /// field.
    /// </summary>
    [Fact]
    public void ALightsColorIsOneSwatchWrittenBackAsItWasKept()
    {
        InspectorViewModel inspector = Inspecting(1, Light(Srgba(1, 0.5, 0.25, 1)));
        List<ChoiceChange> changes = Changes(inspector);
        ChoiceViewModel choice = Choice(inspector);

        Assert.True(choice.IsColor);
        ColorViewModel color = Assert.IsType<ColorViewModel>(choice.Color);
        Assert.Equal("color", color.Name);
        Assert.True(color.ShowsAlpha);
        Assert.False(color.Hdr);
        Assert.Equal(new LinearColor(1, ColorSpace.ToLinear(0.5), ColorSpace.ToLinear(0.25), 1), color.Value);

        // The numbers are still there, for the Debug view.
        Assert.Equal(["red", "green", "blue", "alpha"], choice.Fields.Select(field => field.Name));

        color.Set(new LinearColor(ColorSpace.ToLinear(0.2), 1, 0, 0.5));

        ChoiceChange change = Assert.Single(changes);
        Assert.Equal("DirectionalLight.color", change.Name);
        Assert.True(SameJson(Srgba(1, 0.5, 0.25, 1), change.Before), change.Before);
        Assert.True(SameJson($"{{\"Srgba\":{{\"red\":{0.2f},\"green\":1,\"blue\":0,\"alpha\":0.5}}}}", change.After), change.After);
    }

    /// <summary>A color kept linear, as Bevy's white is, is written back linear.</summary>
    [Fact]
    public void ALinearColorIsWrittenBackLinear()
    {
        const string white = "{\"LinearRgba\":{\"red\":1.0,\"green\":1.0,\"blue\":1.0,\"alpha\":1.0}}";
        InspectorViewModel inspector = Inspecting(1, Light(white));
        List<ChoiceChange> changes = Changes(inspector);
        ColorViewModel color = Assert.IsType<ColorViewModel>(Choice(inspector).Color);

        Assert.Equal(new LinearColor(1, 1, 1, 1), color.Value);
        color.Set(new LinearColor(0.25, 0.5, 1, 1));

        Assert.True(
            SameJson("{\"LinearRgba\":{\"red\":0.25,\"green\":0.5,\"blue\":1,\"alpha\":1}}", Assert.Single(changes).After),
            changes[0].After);
    }

    /// <summary>
    /// A color kept in any other of Bevy's spaces is shown as its numbers, as before; a camera's
    /// Custom clear color is a swatch under its list, named for the variant, written back inside it.
    /// </summary>
    [Fact]
    public void AColorAVariantHoldsIsASwatchUnderItsList()
    {
        InspectorViewModel hsla = Inspecting(1, Light("{\"Hsla\":{\"hue\":0.0,\"saturation\":0.0,\"lightness\":1.0,\"alpha\":1.0}}"));
        Assert.Null(Choice(hsla).Color);
        Assert.False(Choice(hsla).IsColor);

        // Nor is one missing a channel, which Bevy never writes and a swatch would read as clear.
        Assert.Null(Choice(Inspecting(9, Light("{\"Srgba\":{\"red\":1.0,\"green\":1.0,\"blue\":1.0}}"))).Color);

        ComponentSnapshot camera = Snapshots.Described(8, "Camera", 16, Snapshots.Field("order", 0, 0)) with
        {
            Choices = [new ChoiceSnapshot(Clear, "\"Default\"")],
        };
        InspectorViewModel inspector = Inspecting(2, camera);
        List<ChoiceChange> changes = Changes(inspector);
        ChoiceViewModel clear = Choice(inspector);
        Assert.Null(clear.Color);

        clear.Choose("Custom");
        ColorViewModel color = Assert.IsType<ColorViewModel>(clear.Color);
        Assert.False(clear.IsColor);
        Assert.Equal("Custom", color.Name);
        Assert.Equal(new LinearColor(0, 0, 0, 1), color.Value);

        color.Set(new LinearColor(1, 1, 1, 1));
        Assert.True(
            SameJson("{\"Custom\":{\"Srgba\":{\"red\":1,\"green\":1,\"blue\":1,\"alpha\":1}}}", changes[^1].After),
            changes[^1].After);

        clear.Choose("None");
        Assert.Null(clear.Color);
    }

    /// <summary>
    /// A field's <c>@ColorUsage</c> says whether its alpha is picked and whether it is HDR; a
    /// color holding light past 1 is HDR whatever was said; a computed one is not picked.
    /// </summary>
    [Fact]
    public void AColorIsShownAsItsFieldSays()
    {
        ColorViewModel said = Choice(Inspecting(1, Light(Srgba(1, 1, 1, 1), new FieldHint("color") { Color = new FieldColor(false, true), Tooltip = "What it shines." }))).Color!;
        Assert.False(said.ShowsAlpha);
        Assert.True(said.Hdr);
        Assert.Equal("What it shines.", said.Tooltip);

        ColorViewModel bright = Choice(Inspecting(2, Light("{\"LinearRgba\":{\"red\":4.0,\"green\":1.0,\"blue\":1.0,\"alpha\":1.0}}"))).Color!;
        Assert.True(bright.ShowsAlpha);
        Assert.True(bright.Hdr);

        // A hint on something inside it is not the color's.
        ColorViewModel inner = Choice(Inspecting(3, Light(Srgba(1, 1, 1, 1), new FieldHint("color.red") { Color = new FieldColor(false, true) }))).Color!;
        Assert.True(inner.ShowsAlpha);
        Assert.False(inner.Hdr);
    }

    /// <summary>
    /// While its picker is open the color is held against what the world says, as a list open
    /// holds an enum; closing puts back what the world said meanwhile.
    /// </summary>
    [Fact]
    public void APickerOpenHoldsTheColorAgainstTheWorld()
    {
        InspectorViewModel inspector = Inspecting(1, Light(Srgba(1, 0, 0, 1)));
        ChoiceViewModel choice = Choice(inspector);
        ColorViewModel color = choice.Color!;
        var picker = new ColorPickerViewModel(color);

        inspector.Apply(Snapshots.Of(2, [Snapshots.Entity(1)], selected: Entity, components: [Light(Srgba(0, 0, 1, 1))]));
        Assert.Equal(new LinearColor(1, 0, 0, 1), color.Value);

        picker.Close();
        Assert.Equal(new LinearColor(0, 0, 1, 1), color.Value);
    }

    /// <summary>
    /// A C# component's <c>Color</c> is one swatch of the color its numbers hold as a screen shows
    /// them, with no alpha where its <c>[ColorUsage]</c> says so; a color picked is its four numbers
    /// written as one change, the three of light back as a screen shows them.
    /// </summary>
    [Fact]
    public void ACSharpColorIsOneSwatch()
    {
        ComponentSnapshot area = Snapshots.Described(
            9,
            "Area",
            32,
            [
                Snapshots.Field("Tint.R", 0, 1),
                Snapshots.Field("Tint.G", 4, 0.5),
                Snapshots.Field("Tint.B", 8, 0),
                Snapshots.Field("Tint.A", 12, 0.25),
                Snapshots.Field("Glow.R", 16, 0),
                Snapshots.Field("Glow.G", 20, 0),
                Snapshots.Field("Glow.B", 24, 1),
                Snapshots.Field("Glow.A", 28, 1),
            ]) with
        {
            Hints = [new FieldHint("Tint") { Color = new FieldColor(true, false) }, new FieldHint("Glow") { Color = new FieldColor(false, true) }],
        };
        InspectorViewModel inspector = Inspecting(1, area);
        List<string> titles = [];
        List<FieldEdit> edits = [];
        inspector.Changed += change =>
        {
            titles.Add(change is ManyChange many ? many.Title : change.GetType().Name);
            foreach (Change one in change is ManyChange several ? several.Changes : [change])
            {
                if (one is FieldChange field)
                {
                    edits.Add(field.After);
                }
            }
        };

        ComponentViewModel shown = inspector.Components.Single();
        ColorViewModel tint = shown.Fields.Single(field => field.Name == "Tint").Color!;
        ColorViewModel glow = shown.Fields.Single(field => field.Name == "Glow").Color!;
        Assert.Equal(new LinearColor(1, ColorSpace.ToLinear(0.5), 0, 0.25), tint.Value);
        Assert.True(tint.ShowsAlpha);
        Assert.False(glow.ShowsAlpha, "its [ColorUsage] says not");
        Assert.True(glow.Hdr);

        // What the world says it holds now, the swatch shows.
        inspector.Apply(Snapshots.Of(2, [Snapshots.Entity(1)], selected: Entity, components: [area with { Fields = [.. area.Fields.Select(field => field.Name == "Tint.R" ? Snapshots.Field("Tint.R", 0, 0) : field)] }]));
        Assert.Equal(0, tint.Value.R);

        tint.Set(new LinearColor(ColorSpace.ToLinear(0.2), 0, 1, 0.5));
        Assert.Equal(["Area.Tint"], titles);
        Assert.Equal([0, 4, 8, 12], edits.Select(edit => edit.Offset));
        Assert.Equal(0.2, edits[0].Value.Number, 5);
        Assert.Equal([0d, 1d, 0.5d], edits.Skip(1).Select(edit => Math.Round(edit.Value.Number, 5)));

    }

    /// <summary>
    /// A C# component's Quaternion, a turn, is three angles in degrees as a transform's rotation is:
    /// 90 about Y read from its four numbers, following what the world says; an angle typed is its four
    /// numbers written as one change. A Vector4 beside it is its numbers.
    /// </summary>
    [Fact]
    public void ACSharpQuaternionIsItsAngles()
    {
        float half = MathF.Sqrt(0.5f);
        ComponentSnapshot aim = Snapshots.Described(
            9,
            "Aim",
            32,
            [
                Snapshots.Field("Turn.X", 0, 0),
                Snapshots.Field("Turn.Y", 4, half),
                Snapshots.Field("Turn.Z", 8, 0),
                Snapshots.Field("Turn.W", 12, half),
                Snapshots.Field("Box.X", 16, 1),
                Snapshots.Field("Box.Y", 20, 2),
                Snapshots.Field("Box.Z", 24, 3),
                Snapshots.Field("Box.W", 28, 4),
            ]) with
        {
            Hints = [new FieldHint("Turn") { Turn = true }],
        };
        InspectorViewModel inspector = Inspecting(1, aim);
        List<string> titles = [];
        List<FieldEdit> edits = [];
        inspector.Changed += change =>
        {
            titles.Add(change is FieldsChange many ? many.Name : change.GetType().Name);
            edits.AddRange(change is FieldsChange fields ? fields.After : []);
        };

        ComponentViewModel shown = inspector.Components.Single();
        AnglesRow turn = shown.Fields.Single(field => field.Name == "Turn").Angles!;
        Assert.Null(shown.Fields.Single(field => field.Name == "Box").Angles);
        Assert.Equal((0d, 90d, 0d), (Math.Round(turn[0], 2), Math.Round(turn[1], 2), Math.Round(turn[2], 2)));

        // What the world says it holds now, the angles show: none.
        inspector.Apply(Snapshots.Of(2, [Snapshots.Entity(1)], selected: Entity, components: [aim with
        {
            Fields = [.. aim.Fields.Select(field => field.Name switch
            {
                "Turn.Y" => Snapshots.Field("Turn.Y", 4, 0),
                "Turn.W" => Snapshots.Field("Turn.W", 12, 1),
                _ => field,
            })],
        }]));
        Assert.Equal(0d, Math.Round(turn[1], 2));

        turn.Set(0, 90);
        Assert.Equal(["Aim.Turn"], titles);
        Assert.Equal([0, 4, 8, 12], edits.Select(edit => edit.Offset));
        double[] wanted = [half, 0, 0, half];
        Assert.All(edits.Zip(wanted), each => Assert.Equal(each.Second, each.First.Value.Number, 5));
    }

    /// <summary>
    /// A surface's base color is a swatch with its alpha, and its emission an HDR one with none; a
    /// color picked is one description with all four channels, kept linear.
    /// </summary>
    [Fact]
    public void ASurfacesColorsAreSwatchesAndAPickIsOneDescription()
    {
        var panel = new InspectorViewModel();
        List<MaterialEdit> edits = Tests.Changes.Surfaces(panel);
        MaterialSpec spec = MaterialSpec.Default with { BaseColor = new Color(0.5f, 0.25f, 1f), Emissive = new Color(0.5f, 0f, 0f) };
        panel.Apply(Snapshots.Of(1, [], 7, material: Snapshots.Surface(spec: spec)));
        MaterialViewModel material = panel.Material!;

        ColorViewModel base_ = Assert.IsType<ColorViewModel>(material.ColorOf("base_color"));
        ColorViewModel emissive = Assert.IsType<ColorViewModel>(material.ColorOf("emissive"));
        Assert.Null(material.ColorOf("metallic"));

        // The surface says its colors in sRGB, and a swatch holds them as light adds up.
        Assert.Equal(new LinearColor(ColorSpace.ToLinear(0.5f), ColorSpace.ToLinear(0.25f), 1, 1), base_.Value);
        Assert.True(base_.ShowsAlpha);
        Assert.False(base_.Hdr);
        Assert.False(emissive.ShowsAlpha);
        Assert.True(emissive.Hdr);
        Assert.Equal(ColorSpace.ToLinear(0.5f), emissive.Value.R);

        // What the world says the surface is, the swatches show.
        panel.Apply(Snapshots.Of(2, [], 7, material: Snapshots.Surface(spec: spec with { BaseColor = spec.BaseColor with { R = 0.75f } })));
        Assert.Equal(ColorSpace.ToLinear(0.75f), base_.Value.R);

        base_.Set(new LinearColor(0.1, 0.2, 0.3, 0.4));

        MaterialEdit edit = Assert.Single(edits);
        Assert.Equal(new Color((float)ColorSpace.ToSrgb(0.1), (float)ColorSpace.ToSrgb(0.2), (float)ColorSpace.ToSrgb(0.3), 0.4f), edit.Spec.BaseColor);
        Assert.Equal(0.5f, edit.Spec.Emissive.R);
    }

    /// <summary>
    /// Everything a picker changes, while the panel says it is held, is one entry, from the color
    /// it opened with to the one it closed on; put back with Escape, there is no entry at all.
    /// </summary>
    [Fact]
    public void APickersChangesAreOneEntryAndEscapeLeavesNone()
    {
        var editor = new EditorViewModel(new Nowhere());
        editor.Inspector.Inspect(Entity);
        editor.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: Entity, components: [Light(Srgba(1, 0.5, 0.25, 1))]));
        ColorViewModel color = Choice(editor.Inspector).Color!;
        const uint held = 42;

        var picker = new ColorPickerViewModel(color);
        picker.SetRgb(0, 1, 0);
        editor.History.Hold(held);
        picker.SetRgb(0, 0, 1);
        editor.History.Hold(held);
        picker.SetHsv(0.5, 1, 1);
        editor.History.Hold(held);
        picker.Close();
        editor.History.Hold(0);

        ChoiceChange entry = Assert.IsType<ChoiceChange>(Assert.Single(Entries(editor.History)));
        Assert.True(SameJson(Srgba(1, 0.5, 0.25, 1), entry.Before), entry.Before);
        Assert.True(SameJson(Srgba(0, 1, 1, 1), entry.After), entry.After);

        var again = new ColorPickerViewModel(color);
        again.SetRgb(1, 1, 1);
        editor.History.Hold(held);
        again.SetRgb(0, 0, 0);
        editor.History.Hold(held);
        again.Close(keep: false);
        editor.History.Hold(0);

        Assert.Single(Entries(editor.History));
        Assert.Equal("Undo DirectionalLight.color", editor.History.UndoName);
    }

    /// <summary>
    /// A drag back to where it began is no entry, whatever made it: a number, several at once, an
    /// enum or a surface.
    /// </summary>
    [Fact]
    public void AnEntryFoldedBackToWhereItBeganIsForgotten()
    {
        var history = new History();
        var one = new FieldEdit(1, new ComponentId(2), 0, FieldKind.F32, 1);
        var two = one with { Value = 2 };

        foreach (Change[] pair in new[]
        {
            new Change[] { new FieldChange(one, two, "x"), new FieldChange(two, one, "x") },
            [new FieldsChange([one, one with { Offset = 4 }], [two, two with { Offset = 4 }], "q"), new FieldsChange([two, two with { Offset = 4 }], [one, one with { Offset = 4 }], "q")],
            [new ChoiceChange(1, new ComponentId(2), "color", "{\"a\":1}", "{\"a\":2}", "c"), new ChoiceChange(1, new ComponentId(2), "color", "{\"a\":2}", "{\"a\":1.0}", "c")],
            [
                new SurfaceChange(new MaterialEdit(new MaterialId(5), MaterialSpec.Default), new MaterialEdit(new MaterialId(5), MaterialSpec.Default with { Metallic = 1 }), "s"),
                new SurfaceChange(new MaterialEdit(new MaterialId(5), MaterialSpec.Default with { Metallic = 1 }), new MaterialEdit(new MaterialId(5), MaterialSpec.Default), "s"),
            ],
        })
        {
            history.Record(pair[0]);
            history.Hold(7);
            history.Record(pair[1]);
            history.Hold(0);

            Assert.False(history.CanUndo, $"{pair[0].GetType().Name} back where it began was kept");
        }

        // Not folded, a change back is a change of its own.
        history.Record(new FieldChange(one, two, "x"));
        history.Hold(0);
        history.Record(new FieldChange(two, one, "x"));
        Assert.Equal(2, history.Count);
    }

    /// <summary>Every entry, oldest first: taken back one by one to see each, and done again.</summary>
    private static List<Change> Entries(History history)
    {
        var seen = new List<Change>();
        void Saw(Change change, bool forward)
        {
            if (!forward)
            {
                seen.Insert(0, change);
            }
        }

        history.Replay += Saw;
        int count = history.Count;
        for (int at = 0; at < count; at++)
        {
            history.Undo.Execute();
        }

        for (int at = 0; at < count; at++)
        {
            history.Redo.Execute();
        }

        history.Replay -= Saw;
        return seen;
    }

    /// <summary>Somewhere work is posted to and never done.</summary>
    private sealed class Nowhere : IEngineGateway
    {
        public void Post(Action<World> work)
        {
        }
    }
}
