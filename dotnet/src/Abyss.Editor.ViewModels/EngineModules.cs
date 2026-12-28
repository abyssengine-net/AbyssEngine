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

    /// <summary>Clouds: a 3D camera's band of volumetric clouds, with the passes and the noise that draw them; 3D with it.</summary>
    public const string Clouds = "clouds";

    /// <summary>Video: what plays the videos a game packs, decoded by the platform's own decoders, their sound through the engine's audio.</summary>
    public const string Video = "video";

    /// <summary>
    /// The Profiler: the engine's record of its frames, which the editor's Profiler reads. Not one of
    /// <see cref="All"/>, which a game is found to use: a build has it where its profile asks for it
    /// (<see cref="BuildProfile.Profiler"/>).
    /// </summary>
    public const string Profiler = "profiler";

    /// <summary>Every module, in the build's order (<c>AbyssEngineModulesAll</c> in <c>dotnet/build/Abyss.Game.targets</c>).</summary>
    public static IReadOnlyList<string> All { get; } = [Audio, Gamepads, Ui, ThreeD, Clouds, Video];

    /// <summary>What the build says before the modules it builds a game's executable with.</summary>
    private const string Building = "abyss: the engine's modules in this build: ";

    /// <summary>
    /// The modules a build said it built a game's executable with, from what it wrote; none for
    /// <c>none</c>, and null where it said nothing of them.
    /// </summary>
    public static IReadOnlyList<string>? Said(string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        string? line = output.Split('\n').LastOrDefault(each => each.Contains(Building, StringComparison.Ordinal));
        if (line is null)
        {
            return null;
        }

        string list = line[(line.IndexOf(Building, StringComparison.Ordinal) + Building.Length)..].Trim();
        return list == "none" ? [] : [.. list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    }

    /// <summary>
    /// What a build says of a game's executable built with <paramref name="modules"/>: which of the
    /// engine's modules it has, and which it was built without, as nothing in it uses them.
    /// </summary>
    public static string Told(string? game, IReadOnlyList<string> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        static string Listed(IEnumerable<string> names) => names.ToList() switch
        {
            [] => "none",
            [var one] => one,
            var many => $"{string.Join(", ", many[..^1])} and {many[^1]}",
        };

        string[] without = [.. All.Where(module => !modules.Contains(module))];
        string with = $"{game ?? "the game"}'s executable has the engine's modules {Listed(modules)}";
        return without.Length == 0 ? with : $"{with}, and is built without {Listed(without)}, as nothing in it uses them";
    }

    /// <summary>
    /// What a scene holds that only 3D draws, by the name a scene writes a component under: a 3D camera,
    /// Bevy's lights and what they cast, the sun, the moon, the sky, the skybox, clouds, fog and a Terrain. A mesh and its material are an
    /// entity's own keys rather than components (<see cref="SceneEntity.Mesh"/>), and listed for a scene
    /// that writes them as components anyway.
    /// </summary>
    private static readonly HashSet<string> ThreeDComponents = new(StringComparer.Ordinal)
    {
        "Camera3d", "Mesh3d", "MeshMaterial3d", "DirectionalLight", "PointLight", "SpotLight", "AmbientLight",
        "EnvironmentMapLight", "LightProbe", "IrradianceVolume", "Skybox", "Sky", "FogVolume", "VolumetricFog",
        "VolumetricLight", "DistanceFog", "NotShadowCaster", "NotShadowReceiver", "TransmittedShadowReceiver",
        "ScreenSpaceAmbientOcclusion", "ScreenSpaceReflections", "Terrain", "Sun", "Moon", CloudsComponent,
    };

    /// <summary>The name a scene writes a camera's clouds under: what only the clouds module draws.</summary>
    private const string CloudsComponent = "Clouds";

    /// <summary>
    /// What draws in 3D unless its <c>flat</c> is on, which draws it among sprites instead: a particle
    /// emitter, a trail, a line and a UI panel.
    /// </summary>
    private static readonly HashSet<string> FlatOrThreeD = new(StringComparer.Ordinal) { "ParticleEmitter", "Trail", "Line", "UiPanel" };

    /// <summary>
    /// The modules a game uses by what its packs hold, every pack an add-on too, in the build's order: audio
    /// where any holds a sound clip or a video, whose sound it plays; gamepads always; the interface where any holds a UI document, a style
    /// sheet or a font, which only the interface draws text in; 3D where any holds a model, or a scene or
    /// prefab that needs it (<see cref="PackMade.Modules"/>); clouds where a scene or prefab needs them; video
    /// where any holds a video.
    /// </summary>
    public static IReadOnlyList<string> Found(PackBuilt built)
    {
        ArgumentNullException.ThrowIfNull(built);
        List<string> found = [];
        bool videos = built.Packs.Any(pack => pack.Held.Any(VideoFiles.Is));
        if (videos || built.Packs.Any(pack => pack.Held.Any(AudioImport.IsAudio)))
        {
            found.Add(Audio);
        }

        found.Add(Gamepads);
        if (built.Packs.Any(pack => pack.Held.Any(path => UiDocumentFiles.Is(path) || StyleSheetFiles.Is(path) || FontFiles.Is(path))))
        {
            found.Add(Ui);
        }

        bool clouds = built.Packs.Any(pack => pack.Modules.Contains(Clouds));
        if (clouds || built.Packs.Any(pack => pack.Modules.Contains(ThreeD) || pack.Held.Any(ModelImporter.IsModel)))
        {
            found.Add(ThreeD);
        }

        if (clouds)
        {
            found.Add(Clouds);
        }

        if (videos)
        {
            found.Add(Video);
        }

        return found;
    }

    /// <summary>
    /// The modules what a scene or a prefab holds needs, as it is packed, every instance in it written out:
    /// 3D for an entity drawn with a mesh or a material of its own, or one holding what only 3D draws
    /// (<see cref="ThreeDComponents"/>), or a particle emitter, a trail, a line or a UI panel not drawn flat;
    /// and clouds for a camera with clouds.
    /// </summary>
    public static IEnumerable<string> OfScene(SceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        bool threeD = document.Entities.Any(entity =>
            entity.Mesh is not null
            || entity.Material is not null
            || entity.Components.Any(component => ThreeDComponents.Contains(component.Name) || (FlatOrThreeD.Contains(component.Name) && !Flat(component))));
        bool clouds = document.Entities.Any(entity => entity.Components.Any(component => component.Name == CloudsComponent));
        return clouds ? [ThreeD, Clouds] : threeD ? [ThreeD] : [];
    }

    /// <summary>Whether a component that draws flat or in 3D says flat: its <c>flat</c> field on; a component that writes none is off, as by default.</summary>
    private static bool Flat(SceneComponent component) =>
        component.Fields.FirstOrDefault(field => field.Name == "flat") is { Values: [var on, ..] } && on.ToInt64() != 0;
}
