using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The scene panel's camera, and what the renderer reports back.
/// </summary>
/// <remarks>
/// <b>This knows nothing about the scene it looks at.</b> The panel moves <see cref="Camera"/> and
/// the editor puts the engine's camera where it says every frame — which is what lets it be driven
/// by a test with no engine behind it at all.
/// </remarks>
public sealed class SceneViewModel : ObservableObject
{
    private string _renderer = string.Empty;

    /// <summary>Where the camera the Scene panel looks through is, and the fly mode moving it.</summary>
    public FlyCamera Camera { get; } = new();

    /// <summary>The handles the Move, Rotate and Scale tools draw over what is picked.</summary>
    public SceneHandles Handles { get; } = new();

    /// <summary>The dots drawn on a picked light's or camera's shape, which change it when dragged.</summary>
    public SceneShapeHandles Shapes { get; } = new();

    /// <summary>A component a plugin edits in the Scene view, its handles on what is picked: a 2D collider, while its Edit Collider is on.</summary>
    public SceneEditing Editing { get; } = new();

    /// <summary>The orientation gizmo in the view's top-right corner, which turns the camera to look from a side.</summary>
    public SceneOrientation Orientation { get; } = new();

    /// <summary>What the GPU calls itself, once the device exists.</summary>
    public string Renderer
    {
        get => _renderer.Length == 0 ? "waiting for a GPU device..." : _renderer;
        set => Set(ref _renderer, value);
    }

    /// <summary>
    /// How the scene is asked to be drawn: shaded, as a wireframe, or shaded with its wireframe over
    /// it. Kept with the layout, so it is asked for on a machine whose GPU draws no lines too, and
    /// drawn where one does.
    /// </summary>
    public SceneDraw Draw { get; set; }

    /// <summary>How the scene is drawn: as asked, or shaded where the GPU draws no lines; see <see cref="Apply"/>.</summary>
    public SceneDraw Drawn { get; private set; }

    /// <summary>
    /// Whether every skin's bones are drawn over the scene, for a click on one to pick its joint; see
    /// <see cref="SceneBones"/>. Kept with the layout.
    /// </summary>
    public bool Bones { get; set; }

    /// <summary>
    /// Whether the world's grid is drawn: on the ground, or on the XY plane in the 2D view. On until
    /// it is switched off; kept with the layout.
    /// </summary>
    public bool Grid { get; set; } = true;

    /// <summary>
    /// Whether the Scene panel draws gizmos: the icons of lights, cameras and other components, the
    /// shapes of what is picked, and the lines the game draws with its gizmos. The outline of what is
    /// picked and its handles stay, so it can still be moved. On until it is switched off; kept with
    /// the layout.
    /// </summary>
    public bool Gizmos { get; set; } = true;

    /// <summary>
    /// Whether the Scene panel is lit by the scene's own lights, 2D lights included, as the game is,
    /// rather than by the editor's own, its 2D art drawn as it is: on until it is switched off; kept
    /// with the layout.
    /// </summary>
    public bool Lighting { get; set; } = true;

    /// <summary>
    /// Whether the Scene panel draws the sky the game's camera draws behind the scene, as the game
    /// does, rather than its clear color: on until it is switched off; kept with the layout.
    /// </summary>
    public bool Sky { get; set; } = true;

    /// <summary>
    /// Whether the handles snap without Ctrl held: the Scene row's magnet. On, Ctrl lets a drag go
    /// free; off, Ctrl snaps it. Kept with the layout, as whoever drags it works.
    /// </summary>
    public bool Snap { get; set; }

    /// <summary>The steps the handles snap to, the project's own; see <see cref="SceneSnapping"/>.</summary>
    public SceneSnapping Snapping { get; } = new();

    /// <summary>What a drag snaps to with Ctrl held or not, as <see cref="Snap"/> says; null for none.</summary>
    public SnapSteps? SnapsTo(bool ctrl) => Snap != ctrl ? Snapping.Steps : null;

    /// <summary>Whether the GPU draws no lines, as far as the world has said: a wireframe was asked for and the scene drawn shaded.</summary>
    public bool LinesRefused => Draw != SceneDraw.Shaded && Drawn == SceneDraw.Shaded;

    /// <summary>
    /// Has the world draw the scene as <see cref="Draw"/> says, its grid as <see cref="Grid"/> says,
    /// upright in the 2D view, its lighting as <see cref="Lighting"/> says and the game's sky as
    /// <see cref="Sky"/> does, through <paramref name="overlay"/>, and keeps how it is drawn: asked at
    /// every frame the panel is drawn, which costs the world nothing where nothing changed. See
    /// <see cref="ISceneOverlay.Draw"/>, <see cref="ISceneOverlay.Grid"/>,
    /// <see cref="ISceneOverlay.Lighting"/> and <see cref="ISceneOverlay.Sky"/>.
    /// </summary>
    public void Apply(ISceneOverlay overlay)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        Drawn = overlay.Draw(Draw);
        overlay.Grid(Grid, Camera.TwoD);
        overlay.Lighting(Lighting);
        overlay.Sky(Sky);
    }
}
