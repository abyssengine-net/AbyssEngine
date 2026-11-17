namespace Abyss.Editor.ViewModels;

/// <summary>One mesh the inspector's Mesh slot offers.</summary>
/// <param name="Key">What a scene names it by: <c>Cube</c>, or <c>models/pyramid.gltf#Mesh0/Primitive0</c>.</param>
/// <param name="Shown">What the slot calls it: <c>Cube</c>, or <c>pyramid › Pyramid</c>.</param>
public sealed record MeshChoice(string Key, string Shown);

/// <summary>
/// Bevy's <c>Mesh3d</c> as a slot, Mesh, holding the mesh an entity carries — a built-in one, or
/// one of a model's — and whether it casts and receives shadows, as two switches.
/// </summary>
/// <remarks>
/// <para>
/// The component holds an asset and nothing else, which the engine's field tables cannot describe,
/// so without this it is named at the foot of the inspector as not shown. A mesh dropped or picked
/// is given to every entity picked, what each is drawn with staying; see
/// <see cref="EditorViewModel.SetMesh"/>.
/// </para>
/// <para>
/// <b>Cast Shadows and Receive Shadows</b> stand for Bevy's markers <c>NotShadowCaster</c> and
/// <c>NotShadowReceiver</c> (bevy_light 0.19.1, <c>src/lib.rs:261-272</c>), on while the entity does
/// not carry them, putting them on and taking them off as they are switched; the markers are this
/// section's, so neither is a section of its own nor offered by Add Component.
/// </para>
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
/// Bevy's <c>MeshMaterial3d</c> as one slot, Material, holding the material an entity is drawn
/// with: Bevy's own surface, or one running a game's shader, the header saying which.
/// </summary>
/// <remarks>
/// <para>
/// One section for either of the engine's two kinds — an entity carries one or the other, since
/// giving it either takes the other away — headed in words without the type it is of, which the
/// header says on its right.
/// </para>
/// <para>
/// What the material holds is not here but at the foot of the inspector, under the material's
/// name, where it was before: a material is an asset of its own that other entities may be drawn
/// with too, and is edited as itself.
/// </para>
/// </remarks>
public sealed class MeshMaterialEditor : ComponentEditor
{
    /// <summary>The engine's name for the component holding Bevy's own surface.</summary>
    public const string Standard = "MeshMaterial3d<StandardMaterial>";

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
