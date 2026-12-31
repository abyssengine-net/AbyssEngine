namespace Abyss.Editor.ViewModels;

/// <summary>One mesh the inspector's Mesh slot offers.</summary>
/// <param name="Key">What a scene names it by: <c>Cube</c>, or <c>models/pyramid.gltf#Mesh0/Primitive0</c>.</param>
/// <param name="Shown">What the slot calls it: <c>Cube</c>, or <c>pyramid › Pyramid</c>.</param>
public sealed record MeshChoice(string Key, string Shown);

/// <summary>
/// Bevy's <c>Mesh3d</c> as a Mesh slot holding the entity's mesh (a built-in one or a model's), and
/// whether it casts and receives shadows, as two switches.
/// </summary>
/// <remarks>
/// The component holds only an asset, which the engine's field tables cannot describe, so without
/// this editor it would be listed as not shown. A mesh dropped or chosen goes to every selected
/// entity, each keeping its material (<see cref="EditorViewModel.SetMesh"/>). Cast Shadows and
/// Receive Shadows stand for Bevy's <c>NotShadowCaster</c> and <c>NotShadowReceiver</c> markers
/// (bevy_light 0.20.1, <c>src/lib.rs:261-272</c>): on while the entity lacks them, adding and removing
/// them as they are switched. The markers belong to this section, so neither has a section of its
/// own or is offered by Add Component.
/// </remarks>
public sealed class MeshEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "Mesh3d";

    /// <summary>Bevy's marker for a mesh that casts no shadow.</summary>
    public const string NoShadowCast = "NotShadowCaster";

    /// <summary>Bevy's marker for a mesh no shadow falls on.</summary>
    public const string NoShadowReceived = "NotShadowReceiver";

    /// <inheritdoc/>
    public override string Title => "Mesh 3D";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component, NoShadowCast, NoShadowReceived];

    /// <inheritdoc/>
    protected internal override bool Optional(string component) => component is NoShadowCast or NoShadowReceived;

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows) =>
    [
        new AssetSlotRow("Mesh", Component, AssetSlotKind.Mesh),
        new MarkerSwitchRow("Cast Shadows", NoShadowCast),
        new MarkerSwitchRow("Receive Shadows", NoShadowReceived),
    ];
}

/// <summary>
/// Bevy's <c>MeshMaterial3d</c> as one Material slot holding the material the entity is drawn with:
/// Bevy's own surface or one running a game's shader, as the header says.
/// </summary>
/// <remarks>
/// One section for either of the engine's two kinds, since an entity has one or the other and setting
/// one removes the other; the header names the type on its right. The material's contents are at the
/// foot of the Inspector under its name, since a material is an asset other entities may share and is
/// edited as itself.
/// </remarks>
public sealed class MeshMaterialEditor : ComponentEditor
{
    /// <summary>The engine's name for the component holding Bevy's own surface, as a game's material extends it.</summary>
    public const string Standard = "MeshMaterial3d<ExtendedMaterial<StandardMaterial, SurfaceExtension>>";

    /// <summary>The engine's name for the component holding a material running a game's shader.</summary>
    public const string Shaded = "MeshMaterial3d<ShaderMaterial>";

    /// <inheritdoc/>
    public override string Title => "Mesh Material 3D";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Standard, Shaded];

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows) =>
        [new AssetSlotRow("Material", "material", AssetSlotKind.Material)];

    /// <inheritdoc/>
    protected internal override string? Detail(IReadOnlyList<ComponentViewModel> members) =>
        members.Count == 0 ? null : members[0].Name == Shaded ? "Shader Material" : "Standard Material";
}

/// <summary>
/// A UI element's material, as a slot: a material file running a UI shader, dropped on it or picked
/// from a list of those, which draws the element above its background and its image and below its
/// text.
/// </summary>
/// <remarks>
/// What the material holds is at the foot of the inspector, under its name, as a mesh's is.
/// </remarks>
public sealed class UiMaterialEditor : ComponentEditor
{
    /// <summary>The engine's name for the component drawing an element with a material running a game's shader.</summary>
    public const string Component = "MaterialNode<ShaderMaterial>";

    /// <inheritdoc/>
    public override string Title => "Material";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows) =>
        [new AssetSlotRow("Material", "material", AssetSlotKind.UiMaterial)];
}
