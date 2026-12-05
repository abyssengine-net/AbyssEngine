using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The engine's modules - each left out of a game's executable that uses nothing of it, its crates and
/// systems with it (see <c>rust/crates/abyss-core/Cargo.toml</c>) - and which of them a build finds a game
/// uses in what it packs. The build adds those its compiled C# calls (<c>dotnet/build/AbyssEngineModulesOf.cs</c>).
/// </summary>
public static class EngineModules
{
    /// <summary>Sound: what plays the clips a game packs, or that its code plays.</summary>
    public const string Audio = "audio";

    /// <summary>Gamepads, read through gilrs: in every build, as a game binds them in code as well as in its input actions.</summary>
    public const string Gamepads = "gamepads";

    /// <summary>The interface: its documents, style sheets and fonts, laid out, styled, shaped and drawn.</summary>
    public const string Ui = "ui";

    /// <summary>3D: Bevy's renderer of meshes, lit by 3D lights, with the engine's sky, skybox, fog and 3D particles.</summary>
    public const string ThreeD = "3d";

    /// <summary>
    /// What a scene holds that only 3D draws, by the name a scene writes a component under: a 3D camera,
    /// Bevy's lights and what they cast, the sky, the skybox and fog. A mesh and its material are an
    /// entity's own keys rather than components (<see cref="SceneEntity.Mesh"/>), and listed for a scene
    /// that writes them as components anyway.
    /// </summary>
    private static readonly HashSet<string> ThreeDComponents = new(StringComparer.Ordinal)
    {
        "Camera3d", "Mesh3d", "MeshMaterial3d", "DirectionalLight", "PointLight", "SpotLight", "AmbientLight",
        "EnvironmentMapLight", "LightProbe", "IrradianceVolume", "Skybox", "Sky", "FogVolume", "VolumetricFog",
        "VolumetricLight", "DistanceFog", "NotShadowCaster", "NotShadowReceiver", "TransmittedShadowReceiver",
        "ScreenSpaceAmbientOcclusion", "ScreenSpaceReflections",
    };

    /// <summary>
    /// What draws in 3D unless its <c>flat</c> is on, which draws it among sprites instead: a particle
    /// emitter, a trail, a line and a UI panel.
    /// </summary>
    private static readonly HashSet<string> FlatOrThreeD = new(StringComparer.Ordinal) { "ParticleEmitter", "Trail", "Line", "UiPanel" };

    /// <summary>
    /// The modules a game uses by what its packs hold, every pack an add-on too, in the build's order: audio
    /// where any holds a sound clip; gamepads always; the interface where any holds a UI document, a style
    /// sheet or a font, which only the interface draws text in; 3D where any holds a model, or a scene or
    /// prefab that needs it (<see cref="PackMade.Modules"/>).
    /// </summary>
    public static IReadOnlyList<string> Found(PackBuilt built)
    {
        ArgumentNullException.ThrowIfNull(built);
        List<string> found = [];
        if (built.Packs.Any(pack => pack.Held.Any(AudioImport.IsAudio)))
        {
            found.Add(Audio);
        }

        found.Add(Gamepads);
        if (built.Packs.Any(pack => pack.Held.Any(path => UiDocumentFiles.Is(path) || StyleSheetFiles.Is(path) || FontFiles.Is(path))))
        {
            found.Add(Ui);
        }

        if (built.Packs.Any(pack => pack.Modules.Contains(ThreeD) || pack.Held.Any(ModelImporter.IsModel)))
        {
            found.Add(ThreeD);
        }

        return found;
    }

    /// <summary>
    /// The modules what a scene or a prefab holds needs, as it is packed, every instance in it written out:
    /// 3D for an entity drawn with a mesh or a material of its own, or one holding what only 3D draws
    /// (<see cref="ThreeDComponents"/>), or a particle emitter, a trail, a line or a UI panel not drawn flat.
    /// </summary>
    public static IEnumerable<string> OfScene(SceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        bool threeD = document.Entities.Any(entity =>
            entity.Mesh is not null
            || entity.Material is not null
            || entity.Components.Any(component => ThreeDComponents.Contains(component.Name) || (FlatOrThreeD.Contains(component.Name) && !Flat(component))));
        return threeD ? [ThreeD] : [];
    }

    /// <summary>Whether a component that draws flat or in 3D says flat: its <c>flat</c> field on; a component that writes none is off, as by default.</summary>
    private static bool Flat(SceneComponent component) =>
        component.Fields.FirstOrDefault(field => field.Name == "flat") is { Values: [var on, ..] } && on.ToInt64() != 0;
}
