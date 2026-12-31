using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The surface the selected entity is drawn with, and what changing it costs.
/// </summary>
/// <remarks>
/// <b>The thing worth testing is that an edit leaves the rest of the surface alone.</b> A
/// component edit names the bytes it touches and the engine refuses anything else; a material edit
/// hands over a whole new description, so every field the person did not touch has to survive the
/// round trip intact. That is the one way this mechanism can quietly lose somebody's work, and it
/// is what most of these are about.
/// </remarks>
public sealed class MaterialViewModelTests
{
    private static readonly MaterialSpec Stone = new()
    {
        Red = 0.8f,
        Green = 0.75f,
        Blue = 0.7f,
        Alpha = 1f,
        EmissiveAlpha = 1f,
        Metallic = 0.25f,
        PerceptualRoughness = 0.9f,
        Reflectance = 0.5f,
        AlphaCutoff = 0.5f,
        TilingX = 1f,
        TilingY = 1f,
        DoubleSided = 1,
        AlphaMode = (uint)AlphaKind.Mask,
        BaseColorTexture = Assets.None,
        EmissiveTexture = Assets.None,
        MetallicRoughnessTexture = Assets.None,
        NormalMapTexture = Assets.None,
        OcclusionTexture = Assets.None,
    };

    private static (InspectorViewModel Panel, List<MaterialEdit> Edits) Showing(MaterialSnapshot material)
    {
        var panel = new InspectorViewModel();
        List<MaterialEdit> edits = Changes.Surfaces(panel);
        panel.Apply(Snapshots.Of(1, [], 7, material: material));
        return (panel, edits);
    }

    /// <summary>An entity that is drawn gets a section for what it is drawn with.</summary>
    [Fact]
    public void AnEntityThatIsDrawnShowsItsSurface()
    {
        (InspectorViewModel panel, _) = Showing(Snapshots.Surface(spec: Stone));

        Assert.True(panel.HasMaterial);
        MaterialViewModel material = Assert.IsType<MaterialViewModel>(panel.Material);

        Assert.Equal("material 0", material.Name);
        Assert.Equal("created in this world", material.Source);
        Assert.True(material.Described);

        // The eight rows the engine's own spec describes, in the order it describes them.
        Assert.Equal(
            ["base_color", "emissive", "metallic", "perceptual_roughness", "reflectance", "alpha_cutoff", "tiling", "offset"],
            material.Fields.Select(row => row.Name));

        // A color is one row of four boxes labeled for color channels rather than for axes.
        FieldViewModel color = material.Fields[0];
        Assert.Equal(["r", "g", "b", "a"], color.Values.Select(value => value.Label));
        Assert.Equal(0.8, color.Values[0].Value, 5);
        Assert.Equal(0.9, material.Fields[3].Values[0].Value, 5);

        // Where the textures are laid: two boxes along U and V, shown after the texture slots.
        FieldViewModel tiling = material.Fields.Single(row => row.Name == "tiling");
        Assert.Equal(["x", "y"], tiling.Values.Select(value => value.Label));
        Assert.Equal([1.0, 1.0], tiling.Values.Select(value => value.Value));
        Assert.Equal(["tiling", "offset"], material.Fields.Select(row => row.Name).Where(MaterialViewModel.PlacesTextures));
    }

    /// <summary>The flags and the transparency rule come through as themselves.</summary>
    /// <remarks>
    /// The one enum in the inspector shown as an enum, because it is the engine's own with
    /// explicit values rather than a Bevy discriminant the panel would be guessing at.
    /// </remarks>
    [Fact]
    public void TheFlagsAndTheRuleAreNamedRatherThanNumbered()
    {
        (InspectorViewModel panel, _) = Showing(Snapshots.Surface(spec: Stone));
        MaterialViewModel material = panel.Material!;

        Assert.False(material.Unlit);
        Assert.True(material.DoubleSided);
        Assert.Equal(AlphaKind.Mask, material.Transparency);
        Assert.Contains(AlphaKind.Premultiplied, material.TransparencyOptions);
    }

    /// <summary>Changing one number changes one number, and sends the whole surface.</summary>
    /// <remarks>
    /// <b>The failure this exists to catch is a silent one.</b> What crosses is a whole
    /// description, so a bug that rebuilt the spec from defaults rather than from what the world
    /// last said would look exactly right on the field somebody edited and would quietly reset
    /// every other one.
    /// </remarks>
    [Fact]
    public void ChangingOneNumberLeavesTheRestOfTheSurfaceAlone()
    {
        (InspectorViewModel panel, List<MaterialEdit> edits) = Showing(Snapshots.Surface(spec: Stone));

        panel.Material!.Fields[2].Values[0].Value = 1.0;

        MaterialEdit edit = Assert.Single(edits);
        Assert.Equal(new MaterialId(2UL << 56), edit.Material);
        Assert.Equal(1f, edit.Spec.Metallic);

        // Everything else is what the world said it was.
        Assert.Equal(Stone.Red, edit.Spec.Red);
        Assert.Equal(Stone.PerceptualRoughness, edit.Spec.PerceptualRoughness);
        Assert.Equal(Stone.DoubleSided, edit.Spec.DoubleSided);
        Assert.Equal(Stone.AlphaMode, edit.Spec.AlphaMode);
        Assert.Equal(Stone.BaseColorTexture, edit.Spec.BaseColorTexture);
    }

    /// <summary>Ticking a flag sends the surface too, and keeps the numbers.</summary>
    [Fact]
    public void TickingAFlagSendsTheSurface()
    {
        (InspectorViewModel panel, List<MaterialEdit> edits) = Showing(Snapshots.Surface(spec: Stone));

        panel.Material!.Unlit = true;

        MaterialEdit edit = Assert.Single(edits);
        Assert.Equal(1u, edit.Spec.Unlit);
        Assert.Equal(Stone.Metallic, edit.Spec.Metallic);
        Assert.True(panel.Material!.Unlit);
    }

    /// <summary>Choosing a transparency rule sends it as the number the engine named.</summary>
    [Fact]
    public void ChoosingARuleSendsItByTheNumberTheEngineNamed()
    {
        (InspectorViewModel panel, List<MaterialEdit> edits) = Showing(Snapshots.Surface(spec: Stone));

        panel.Material!.Transparency = AlphaKind.Blend;

        MaterialEdit edit = Assert.Single(edits);
        Assert.Equal((uint)AlphaKind.Blend, edit.Spec.AlphaMode);
        Assert.Equal(AlphaKind.Blend, panel.Material!.Transparency);
    }

    /// <summary>
    /// Ticking a texture to lay by the second UV set sends the surface with it, and the row names what it holds:
    /// Nothing, the textures in their slots' order, or Everything.
    /// </summary>
    [Fact]
    public void TickingATextureForTheSecondUvSetSendsTheSurface()
    {
        (InspectorViewModel panel, List<MaterialEdit> edits) = Showing(Snapshots.Surface(spec: Stone));
        Assert.Equal("Nothing", panel.Material!.Uv1Text);

        panel.Material!.Uv1Textures = StandardTextures.Occlusion | StandardTextures.Color;

        MaterialEdit edit = Assert.Single(edits);
        Assert.Equal(StandardTextures.Occlusion | StandardTextures.Color, edit.Spec.Uv1Textures);
        Assert.Equal(Stone.Metallic, edit.Spec.Metallic);
        Assert.Equal("Base Color, Occlusion", panel.Material!.Uv1Text);
        panel.Material!.Uv1Textures = MaterialViewModel.AllUv1Textures;
        Assert.Equal("Everything", panel.Material!.Uv1Text);
        Assert.Equal(["Base Color", "Emissive", "Metallic Roughness", "Normal Map", "Occlusion"], MaterialViewModel.Uv1Choices.Select(choice => choice.Name));
    }

    /// <summary>Setting a value to what it already is sends nothing.</summary>
    /// <remarks>
    /// A binding pushes on every capture, and a material write rebuilds an asset and re-extracts
    /// it into the render world. Posting one for a value nobody changed would be a rebuild of
    /// everything drawn with the surface, ten times a second, for nothing.
    /// </remarks>
    [Fact]
    public void SettingAValueToWhatItAlreadyIsSendsNothing()
    {
        (InspectorViewModel panel, List<MaterialEdit> edits) = Showing(Snapshots.Surface(spec: Stone));

        panel.Material!.DoubleSided = true;
        panel.Material!.Transparency = AlphaKind.Mask;

        Assert.Empty(edits);
    }

    /// <summary>A capture arriving before the write lands does not undo it.</summary>
    /// <remarks>
    /// The write goes to the engine thread and comes back through a capture, so there is a window
    /// where the panel knows something the world has not been told. Without the hold a ticked
    /// checkbox flicks back for a tenth of a second, which reads as the click not registering.
    /// </remarks>
    [Fact]
    public void ACaptureArrivingBeforeTheWriteLandsDoesNotUndoIt()
    {
        (InspectorViewModel panel, _) = Showing(Snapshots.Surface(spec: Stone));

        panel.Material!.Unlit = true;
        Assert.True(panel.Material!.Held);

        // The world, still saying what it said before the write reached it.
        panel.Apply(Snapshots.Of(2, [], 7, material: Snapshots.Surface(spec: Stone)));
        Assert.True(panel.Material!.Unlit);

        // And then reporting it back, which ends the hold.
        MaterialSpec lit = Stone;
        lit.Unlit = 1;
        panel.Apply(Snapshots.Of(3, [], 7, material: Snapshots.Surface(spec: lit)));

        Assert.True(panel.Material!.Unlit);
        Assert.False(panel.Material!.Held);
    }

    /// <summary>A write the world never takes runs out of patience and the world wins.</summary>
    /// <remarks>
    /// The engine refuses a description it cannot build, and a refusal is an outcome rather than a
    /// failure: the panel goes back to showing what is actually there rather than lying about it
    /// for ever.
    /// </remarks>
    [Fact]
    public void AWriteTheWorldNeverTakesEventuallyGivesUp()
    {
        (InspectorViewModel panel, _) = Showing(Snapshots.Surface(spec: Stone));

        panel.Material!.Unlit = true;

        for (int capture = 0; capture < MaterialViewModel.Patience; capture++)
        {
            panel.Apply(Snapshots.Of(capture + 2, [], 7, material: Snapshots.Surface(spec: Stone)));
        }

        Assert.False(panel.Material!.Unlit);
        Assert.False(panel.Material!.Held);
    }

    /// <summary>A material whose file has not arrived says so rather than showing white.</summary>
    [Fact]
    public void AMaterialThatHasNotArrivedShowsNothing()
    {
        (InspectorViewModel panel, _) = Showing(Snapshots.Waiting());
        MaterialViewModel material = panel.Material!;

        Assert.False(material.Described);
        Assert.Empty(material.Fields);
        Assert.Equal("models/x.gltf#Material0 — waiting for the file", material.Source);

        // And it fills in when the file lands, in place, without the section being rebuilt.
        panel.Apply(Snapshots.Of(
            2,
            [],
            7,
            material: Snapshots.Surface(spec: Stone, path: "models/x.gltf#Material0", state: AssetState.Loaded)));

        Assert.Same(material, panel.Material);
        Assert.True(material.Described);
        Assert.Equal("models/x.gltf#Material0", material.Source);
    }

    /// <summary>A texture slot says what is in it, and says when nothing is.</summary>
    [Fact]
    public void ATextureSlotSaysWhatIsInIt()
    {
        (InspectorViewModel panel, _) = Showing(Snapshots.Surface(
            spec: Stone,
            textures:
            [
                Snapshots.Slot("base_color_texture", 3UL << 56, "models/x.gltf#Texture0"),
                Snapshots.Slot("normal_map_texture"),
                Snapshots.Slot("occlusion_texture", (3UL << 56) + 1),
            ]));

        IReadOnlyList<TextureViewModel> slots = panel.Material!.Textures;

        Assert.Equal("models/x.gltf#Texture0", slots[0].Path);
        Assert.True(slots[0].Filled);

        Assert.Equal("none", slots[1].Path);
        Assert.False(slots[1].Filled);

        // Filled, and from no file: an image somebody generated has no path and saying nothing
        // would read as an empty slot.
        Assert.Equal("an image that came from no file", slots[2].Path);
        Assert.True(slots[2].Filled);
    }

    /// <summary>An entity that stops being drawn loses the section.</summary>
    /// <remarks>
    /// Which a person can cause from the inspector itself, by moving the entity out of the world
    /// or by something else despawning what it was drawn with.
    /// </remarks>
    [Fact]
    public void AnEntityThatStopsBeingDrawnLosesTheSection()
    {
        (InspectorViewModel panel, _) = Showing(Snapshots.Surface(spec: Stone));

        panel.Apply(Snapshots.Of(2, [], 7));

        Assert.False(panel.HasMaterial);
        Assert.Null(panel.Material);
    }

    /// <summary>A different material is a different section, because it is different numbers.</summary>
    [Fact]
    public void ADifferentMaterialIsADifferentSection()
    {
        (InspectorViewModel panel, _) = Showing(Snapshots.Surface(spec: Stone));
        MaterialViewModel first = panel.Material!;

        panel.Apply(Snapshots.Of(2, [], 7, material: Snapshots.Surface((2UL << 56) + 1, Stone)));
        Assert.NotSame(first, panel.Material);

        // The same one is updated in place, which is what keeps a half-typed number where it was.
        MaterialViewModel second = panel.Material!;
        panel.Apply(Snapshots.Of(3, [], 7, material: Snapshots.Surface((2UL << 56) + 1, Stone)));
        Assert.Same(second, panel.Material);
    }

    /// <summary>Selecting another entity forgets the surface the last one was drawn with.</summary>
    [Fact]
    public void SelectingAnotherEntityForgetsTheSurface()
    {
        (InspectorViewModel panel, _) = Showing(Snapshots.Surface(spec: Stone));

        panel.Apply(Snapshots.Of(2, [], 9));

        Assert.Null(panel.Material);
        Assert.Equal(9ul, panel.Entity);
    }
}
