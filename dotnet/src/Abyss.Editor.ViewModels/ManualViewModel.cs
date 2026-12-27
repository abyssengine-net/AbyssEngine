using System.Reflection;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The Abyss Manual on the website, at this editor's own version: Help > Manual and Scripting API, the <b>?</b> on a
/// component's header in the Inspector, and F1, which opens the page of what the pointer is over.
/// </summary>
/// <remarks>
/// The manual is written beside the engine's code, and the website reads each release's at its tag. The editor is
/// built with the same tree and Scripting API index, so every page it opens is one its version's manual has: a
/// component's or a panel's own, or, where it has none yet, the page of what it is part of. A component of a game or a
/// package names its own, as <see cref="AbyssComponentAttribute.Page"/>.
/// </remarks>
public sealed class ManualViewModel
{
    /// <summary>The manual's first page.</summary>
    public const string Home = "manual";

    /// <summary>The Scripting API's first page, its types listed by namespace.</summary>
    public const string ScriptingApi = "api";

    /// <summary>What a component of the engine's with no page of its own opens: the manual's page on components.</summary>
    public const string Components = "manual/concepts/ecs#components";

    /// <summary>
    /// Where the manual is, each version's under its own folder: the website's <c>/docs</c>, or that of the site
    /// <c>ABYSS_SITE</c> names for trying the website out (<see cref="AbyssSite.FromEnvironment"/>).
    /// </summary>
    public static Uri Site { get; } = AbyssSite.FromEnvironment().Page("docs/");

    /// <summary>
    /// The page of each of the engine's own components, by the name its section in the Inspector is known by: its
    /// editor's title, or the component's name.
    /// </summary>
    public static IReadOnlyDictionary<string, string> BuiltIn { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Transform"] = "manual/scripting/transforms#transform",

        ["Camera"] = "manual/graphics/cameras#camera",
        ["Sky"] = "manual/graphics/cameras#sky",
        ["Skybox"] = "manual/graphics/cameras#skybox",
        ["Clouds"] = "manual/graphics/clouds",
        ["DistanceFog"] = "manual/graphics/cameras#distance-fog",
        ["Volumetric Fog"] = "manual/graphics/cameras#volumetric-fog",
        ["Fog Volume"] = "manual/graphics/cameras#fog-volume",
        ["Hdr"] = "manual/graphics/cameras#hdr",
        ["Bloom"] = "manual/graphics/cameras#bloom",
        ["DepthOfField"] = "manual/graphics/cameras#depth-of-field",
        ["MotionBlur"] = "manual/graphics/cameras#motion-blur",
        ["ChromaticAberration"] = "manual/graphics/cameras#chromatic-aberration",
        ["Vignette"] = "manual/graphics/cameras#vignette",
        ["AutoExposure"] = "manual/graphics/cameras#auto-exposure",
        ["Directional Light"] = "manual/graphics/lights#directional-light",
        ["Sun"] = "manual/graphics/sun",
        ["Moon"] = "manual/graphics/moon",
        ["CascadeShadowConfig"] = "manual/graphics/lights#cascade-shadow-config",
        ["Point Light"] = "manual/graphics/lights#point-light",
        ["Spot Light"] = "manual/graphics/lights#spot-light",
        ["ContactShadows"] = "manual/graphics/lights#contact-shadows",
        ["AmbientLight"] = "manual/graphics/lights#ambient-light",
        ["Mesh 3D"] = "manual/graphics/meshes-and-materials#mesh-3d",
        ["Mesh Material 3D"] = "manual/graphics/meshes-and-materials#mesh-material-3d",
        ["Terrain"] = "manual/graphics/terrain#terrain",

        ["Sprite"] = "manual/2d/sprites#sprite",
        ["Sorting Group"] = "manual/2d/sprites#sorting-group",
        ["Unlit2D"] = "manual/2d/sprites#unlit-2d",
        ["Tilemap"] = "manual/2d/tilemaps#tilemap",
        ["PointLight2D"] = "manual/2d/lights-2d#point-light-2d",
        ["GlobalLight2D"] = "manual/2d/lights-2d#global-light-2d",
        ["ShadowCaster2D"] = "manual/2d/lights-2d#shadow-caster-2d",
        ["PixelPerfectCamera"] = "manual/2d/cameras-2d#pixel-perfect-camera",
        ["CameraFollow2D"] = "manual/2d/cameras-2d#camera-follow-2d",
        ["CameraBounds2D"] = "manual/2d/cameras-2d#camera-bounds-2d",
        ["Parallax2D"] = "manual/2d/cameras-2d#parallax-2d",

        ["Networked"] = "manual/multiplayer/replication#a-networked-prefab",

        ["Animator"] = "manual/animation/animator#animator",
        ["AudioSource"] = "manual/audio/sources#audio-source",
        ["AudioListener"] = "manual/audio/sources#audio-listener",

        ["Particle Emitter"] = "manual/effects/particle-emitter#particle-emitter",
        ["ParticlePlane"] = "manual/effects/particle-emitter#particle-plane",
        ["Trail"] = "manual/effects/trail#trail",
        ["Line"] = "manual/effects/line#line",
        ["Spline"] = "manual/animation/splines#spline",
        ["SplineFollower"] = "manual/animation/splines#spline-follower",
        ["Particle Force Field"] = "manual/effects/force-field#particle-force-field",

        ["Node"] = "manual/ui/documents#node",
        ["UI Transform"] = "manual/ui/documents#transform-and-opacity",
        ["Style Sheets"] = "manual/ui/documents#style-sheets",
        ["UI Panel"] = "manual/ui/documents#ui-panel",
        ["Material"] = "manual/ui/documents#material",
        ["UiDocument"] = "manual/ui/documents#ui-document",
        ["UiFollow"] = "manual/ui/documents#ui-follow",
        ["Text"] = "manual/ui/documents#text",
        ["TextFont"] = "manual/ui/documents#text",
        ["TextColor"] = "manual/ui/documents#text",
        ["TextLayout"] = "manual/ui/documents#text",
        ["LineHeight"] = "manual/ui/documents#text",
        ["LetterSpacing"] = "manual/ui/documents#text",
        ["Button"] = "manual/ui/documents#control-components",
        ["Checkbox"] = "manual/ui/documents#control-components",
        ["Slider"] = "manual/ui/documents#slider",
        ["SliderValue"] = "manual/ui/documents#slider",
        ["SliderRange"] = "manual/ui/documents#slider",
        ["SliderStep"] = "manual/ui/documents#slider",
        ["SliderThumb"] = "manual/ui/documents#slider",
        ["ScrollArea"] = "manual/ui/documents#control-components",
        ["UiScrollbar"] = "manual/ui/documents#control-components",
        ["UiTextField"] = "manual/ui/documents#ui-text-field",
        ["UiNumberField"] = "manual/ui/documents#ui-number-field",
        ["UiDropdown"] = "manual/ui/documents#ui-dropdown",
        ["UiDropdownList"] = "manual/ui/documents#ui-dropdown",
        ["UiDropdownLabel"] = "manual/ui/documents#ui-dropdown",
        ["UiDropdownOption"] = "manual/ui/documents#ui-dropdown",
        ["LocalizedText"] = "manual/localization/strings#text-in-a-ui-document",
        ["UiClasses"] = "manual/ui/documents#ui-classes",
        ["UiPreviewClasses"] = "manual/ui/documents#ui-preview-classes",
        ["UiOpacity"] = "manual/ui/documents#transform-and-opacity",
        ["UiTransformOrigin"] = "manual/ui/documents#transform-and-opacity",
        ["UiSounds"] = "manual/ui/style-sheets#sounds",
        ["BackdropFilter"] = "manual/ui/style-sheets#frosted-and-liquid-glass",
        ["TargetTexture"] = "manual/graphics/render-textures",
        ["UiNavigation"] = "manual/ui/documents#keys-and-a-gamepad",
        ["UiFocusFirst"] = "manual/ui/documents#keys-and-a-gamepad",
    };

    /// <summary>The page of each of the editor's panels and windows, by its title.</summary>
    public static IReadOnlyDictionary<string, string> Panels { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Scene"] = "manual/editor/scene-view",
        ["Game"] = "manual/editor/game-view",
        ["Hierarchy"] = "manual/editor/hierarchy",
        ["Inspector"] = "manual/editor/inspector",
        ["Project"] = "manual/editor/project-panel",
        ["Logs"] = "manual/getting-started/editor#logs",
        ["Profiler"] = "manual/editor/profiler",
        ["Animation"] = "manual/animation/clips#the-animation-window",
        ["Animator"] = "manual/animation/animator#the-animator-panel",
        ["Audio"] = "manual/audio/mixer#the-audio-panel",
        ["Sprite Editor"] = "manual/2d/sprites#sprite-sheets-and-the-sprite-editor",
        ["Tile Palette"] = "manual/2d/tilemaps#the-tile-palette",
        ["Style Sheets"] = "manual/ui/style-sheets#the-style-sheets-panel",
        ["Localization"] = "manual/localization/strings#the-localization-window",
        ["Package Manager"] = "manual/packages/using#the-package-manager",
        ["Project Settings"] = "manual/getting-started/editor#settings-windows",
        ["Preferences"] = "manual/getting-started/editor#settings-windows",
        ["Build Settings"] = "manual/getting-started/build#build-with-build-settings",
        ["Addressables"] = "manual/concepts/assets#the-addressables-window",
    };

    private static readonly Lazy<(HashSet<string> Pages, Dictionary<string, string> Types)> s_manual = new(Read);

    /// <summary>Raised with a page to open in the browser.</summary>
    public event Action<Uri>? Browse;

    /// <summary>
    /// Every page of this version's manual by its path, without the anchor: <c>manual</c>,
    /// <c>manual/getting-started/editor</c>, <c>api</c>, <c>api/abyss.core.world</c>.
    /// </summary>
    public static IReadOnlySet<string> Pages => s_manual.Value.Pages;

    /// <summary>
    /// What a game's or a package's C# component is, by the name the engine knows it by: its type's full name and the
    /// page it names, or null for one no C# declares.
    /// </summary>
    public Func<string, (string Type, string? Page)?>? Declared { get; set; }

    /// <summary>The page of the Scripting API of a type, by its full name, <c>Abyss.Core.World</c>; null for a type it has none of.</summary>
    public static string? ApiPageOf(string type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return s_manual.Value.Types.TryGetValue(type, out string? page) ? page : null;
    }

    /// <summary>Whether a page and anchor is this version's manual's: its page there, the anchor not looked at.</summary>
    public static bool Has(string page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return Pages.Contains(page.Split('#')[0]);
    }

    /// <summary>Where a page of the manual is on the website, at this editor's version: <c>.../docs/0.1.5/manual</c>.</summary>
    public static Uri AddressOf(string page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return new Uri(Site, $"{EngineVersion.Current}/{page}");
    }

    /// <summary>Opens a page in the browser.</summary>
    public void Open(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        Browse?.Invoke(address);
    }

    /// <summary>Help > Manual: the manual's first page.</summary>
    public void OpenManual() => Open(AddressOf(Home));

    /// <summary>Help > Scripting API: its first page.</summary>
    public void OpenScriptingApi() => Open(AddressOf(ScriptingApi));

    /// <summary>
    /// The page a section of the Inspector opens: a game's or a package's component's, as it names one or else its
    /// type's in the Scripting API; one of the engine's own, its page or the manual's page on components. Null for a
    /// game's component that names none, whose header has no <b>?</b>.
    /// </summary>
    public Uri? PageOf(InspectorSection section)
    {
        ArgumentNullException.ThrowIfNull(section);
        if (Declared?.Invoke(section.Title) is { } declared)
        {
            if (declared.Page is { Length: > 0 } named)
            {
                if (Uri.TryCreate(named, UriKind.Absolute, out Uri? whole) && whole.Scheme is "https" or "http")
                {
                    return whole;
                }

                if (Has(named))
                {
                    return AddressOf(named);
                }
            }

            return ApiPageOf(declared.Type) is { } api ? AddressOf(api) : null;
        }

        return AddressOf(BuiltIn.TryGetValue(section.Title, out string? page) ? page : Components);
    }

    /// <summary>What resting on a section's <b>?</b> says of the page it opens, <paramref name="page"/>.</summary>
    public static string TipOf(InspectorSection section, Uri page)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(page);
        if (page.AbsoluteUri == AddressOf(Components).AbsoluteUri)
        {
            return $"Components, in the manual: {section.Header} has no page of its own yet";
        }

        if (page.Host != Site.Host)
        {
            return $"{section.Header}'s page, at {page.Host}";
        }

        return page.AbsolutePath.Contains($"/{ScriptingApi}/", StringComparison.Ordinal)
            ? $"{section.Header} in the Scripting API"
            : $"{section.Header} in the manual";
    }

    /// <summary>The page a panel or window opens, by its title: its part of the page on the editor's windows, or the manual's first page for one it has no part for.</summary>
    public static Uri PageOfPanel(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return AddressOf(Panels.TryGetValue(title, out string? page) ? page : Home);
    }

    /// <summary>The pages of the manual's tree and of the Scripting API's index, built in with the editor.</summary>
    private static (HashSet<string> Pages, Dictionary<string, string> Types) Read()
    {
        var pages = new HashSet<string>(StringComparer.Ordinal);
        var types = new Dictionary<string, string>(StringComparer.Ordinal);
        Assembly assembly = typeof(ManualViewModel).Assembly;

        using (Stream tree = assembly.GetManifestResourceStream("Abyss.Editor.ViewModels.Manual.manual.json")!)
        using (JsonDocument json = JsonDocument.Parse(tree))
        {
            foreach (JsonElement section in json.RootElement.GetProperty("sections").EnumerateArray())
            {
                string slug = section.GetProperty("slug").GetString()!;
                pages.Add(slug);
                foreach (JsonElement group in section.GetProperty("groups").EnumerateArray())
                {
                    foreach (JsonElement page in group.GetProperty("pages").EnumerateArray())
                    {
                        pages.Add($"{slug}/{page.GetProperty("path").GetString()}");
                    }
                }
            }
        }

        using (Stream index = assembly.GetManifestResourceStream("Abyss.Editor.ViewModels.Manual.api.json")!)
        using (JsonDocument json = JsonDocument.Parse(index))
        {
            pages.Add(ScriptingApi);
            foreach (JsonElement ns in json.RootElement.GetProperty("namespaces").EnumerateArray())
            {
                string name = ns.GetProperty("name").GetString()!;
                foreach (JsonElement type in ns.GetProperty("types").EnumerateArray())
                {
                    string page = $"{ScriptingApi}/{type.GetProperty("page").GetString()}";
                    pages.Add(page);
                    types[$"{name}.{type.GetProperty("title").GetString()}"] = page;
                }
            }
        }

        return (pages, types);
    }
}
