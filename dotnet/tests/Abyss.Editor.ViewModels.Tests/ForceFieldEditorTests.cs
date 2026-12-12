using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Particle Force Field's Inspector: its shape and reach, a cylinder's Length while it is one;
/// then Direction, Gravity, Rotation, Drag and Vector Field, each a group of its own, their numbers a
/// constant, a curve or random between two as the emitter's are.
/// </summary>
public sealed class ForceFieldEditorTests
{
    private static readonly ChoiceVariant[] Numbers =
    [
        new("Constant", """{"Constant":0.0}"""),
        new("RandomBetween", """{"RandomBetween":{"min":0.0,"max":0.0}}"""),
        new("Curve", """{"Curve":{"keys":[]}}"""),
        new("RandomBetweenCurves", """{"RandomBetweenCurves":{"min":{"keys":[]},"max":{"keys":[]}}}"""),
    ];

    private static readonly ChoiceVariant[] Shapes =
        [new("Sphere", "\"Sphere\""), new("Hemisphere", "\"Hemisphere\""), new("Cylinder", "\"Cylinder\""), new("Box", "\"Box\"")];

    /// <summary>A field's snapshot, every value as the engine starts one, its shape <paramref name="shape"/>.</summary>
    private static ComponentSnapshot Field(string shape)
    {
        static ChoiceSnapshot Number(string path, string value = """{"Constant":0.0}""") => new(new ComponentChoice(path, Numbers), value);

        return Snapshots.Described(
            33,
            ForceFieldEditor.Component,
            24,
            Snapshots.Field("start_range", 0, 0d),
            Snapshots.Field("end_range", 4, 1d),
            Snapshots.Field("length", 8, 1d),
            Snapshots.Field("gravity_focus", 12, 0d),
            Snapshots.Field("rotation_randomness", 16, 0d),
            Snapshots.Field("drag_by_size", 20, 1d, FieldKind.Bool),
            Snapshots.Field("drag_by_speed", 21, 1d, FieldKind.Bool)) with
        {
            Choices =
            [
                new(new ComponentChoice("shape", Shapes), $"\"{shape}\""),
                Number("direction_x"),
                Number("direction_y"),
                Number("direction_z"),
                Number("gravity"),
                Number("rotation_speed"),
                Number("rotation_attraction", """{"Constant":0.5}"""),
                Number("drag"),
                new(new ComponentChoice(ForceFieldEditor.VectorField, []), "null"),
                Number("vector_field_speed", """{"Constant":1.0}"""),
                Number("vector_field_attraction", """{"Constant":0.5}"""),
            ],
        };
    }

    private static List<string> Shown(string shape)
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: 1, components: [Field(shape)]));
        IReadOnlyList<InspectorRow> rows = inspector.Sections.Single(section => section.Title == "Particle Force Field").Rows!;
        Assert.Equal(["Direction", "Gravity", "Rotation", "Drag", "Vector Field"], rows.OfType<GroupRow>().Select(group => group.Label));
        Assert.Equal(9, rows.OfType<ParticleNumberRow>().Count());
        return [.. rows.Where(row => row is not ShownWhileRow { Shown: false }).Select(row => row.Code)];
    }

    /// <summary>
    /// Its shape and reach first, a cylinder's Length while it is one; then each force in its group:
    /// Direction's X, Y and Z, Gravity's Strength and Focus, Rotation's Speed, Attraction and
    /// Randomness, Drag's Strength, by size and by speed, and Vector Field's 3D texture, Speed and
    /// Attraction.
    /// </summary>
    [Fact]
    public void ItsShapeAndEachForceAreShownInTheirGroups()
    {
        string[] forces =
        [
            "Direction", "direction_x", "direction_y", "direction_z",
            "Gravity", "gravity", "gravity_focus",
            "Rotation", "rotation_speed", "rotation_attraction", "rotation_randomness",
            "Drag", "drag", "drag_by_size", "drag_by_speed",
            "Vector Field", ForceFieldEditor.VectorField, "vector_field_speed", "vector_field_attraction",
        ];
        Assert.Equal(["shape", "start_range", "end_range", .. forces], Shown("Sphere"));
        Assert.Equal(["shape", "start_range", "end_range", "length", .. forces], Shown("Cylinder"));
    }

    /// <summary>
    /// The engine's own field and emitter, captured as the editor captures them, are shown by their
    /// editors: the field's every row, and the emitter's External Forces with its Multiplier and the
    /// layers it counts.
    /// </summary>
    [Fact]
    public void TheEnginesFieldAndEmitterAreShownByTheirEditors()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Field", "transform": {}, "components": { "ParticleForceField": { "shape": "Cylinder" } } },
                { "name": "Sparks", "transform": {}, "components": { "ParticleEmitter": { "external_forces": { "multiplier": 2.0 } } } }
              ]
            }
            """), world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        world.RunBevyFrame();

        IReadOnlyList<InspectorRow> RowsOf(ulong entity, string title)
        {
            var capture = new WorldInspector { Selected = entity };
            var inspector = new InspectorViewModel();
            inspector.Apply(capture.Capture(world));
            return inspector.Sections.Single(section => section.Title == title).Rows!;
        }

        IReadOnlyList<InspectorRow> field = RowsOf(loaded.Entities[0], "Particle Force Field");
        Assert.Contains(field, row => row.Code == "length" && row is ShownWhileRow { Shown: true });
        Assert.Equal(9, field.OfType<ParticleNumberRow>().Count());
        SpriteImageRow vectors = field.OfType<SpriteImageRow>().Single();
        Assert.Equal(("Volume Texture", ForceFieldEditor.VectorField, "None"), (vectors.Label, vectors.Code, vectors.Empty));
        Assert.True(vectors.Volumes);
        Assert.False(vectors.OffersShapes || vectors.Cubemaps);

        IReadOnlyList<InspectorRow> emitter = RowsOf(loaded.Entities[1], "Particle Emitter");
        ParticleModuleRow forces = emitter.OfType<ParticleModuleRow>().Single(row => row.Code == "external_forces");
        Assert.True(forces.On);
        Assert.Contains(emitter, row => row.Code == "influenced_by");
    }
}
