using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A scene's heading in the hierarchy, over the entities in it; or the heading of the entities in
/// no scene.
/// </summary>
/// <remarks>
/// <para>
/// <b>A heading, not a row.</b> A scene is an entity, but nothing a row does - picking, dragging,
/// renaming, deleting - is something to do to a scene, so the hierarchy lists the entities as rows
/// and heads each scene's with this. The panel draws it before the row it comes before
/// (<see cref="At"/>), and folding it hides the scene's rows.
/// </para>
/// <para>
/// The entities in no scene are headed too, when there are any: what a game spawned without a
/// scene, which no unload takes, and the engine's own when they are shown.
/// </para>
/// </remarks>
public sealed class SceneHeadingViewModel : ObservableObject
{
    private string _name;
    private string _path = string.Empty;
    private bool _expanded = true;
    private int _at;
    private int _count;
    private SceneState _state = SceneState.Active;
    private float _progress = 1f;

    /// <summary>Creates the heading of a scene, or of the entities in none for <see cref="SceneId.None"/>.</summary>
    internal SceneHeadingViewModel(SceneId scene, string name)
    {
        Scene = scene;
        _name = name;
    }

    /// <summary>Which scene, or <see cref="SceneId.None"/> for the entities in none.</summary>
    public SceneId Scene { get; }

    /// <summary>What heads the game's interface, its documents' entities, shown on asking as the game plays: no scene.</summary>
    public static readonly SceneId InterfaceScene = new(ulong.MaxValue);

    /// <summary>Whether this heads the entities in no scene rather than a scene: those in none, or the game's interface.</summary>
    public bool IsOutside => Scene == SceneId.None || IsInterface;

    /// <summary>Whether this heads the game's interface: the UI documents it shows, which are no scene's.</summary>
    public bool IsInterface => Scene == InterfaceScene;

    /// <summary>What it reads: the scene's name, or <see cref="HierarchyViewModel.OutsideScenes"/>.</summary>
    public string Name
    {
        get => _name;
        internal set => Set(ref _name, value);
    }

    /// <summary>The file the scene was read from or last written to; empty for one never saved, and for the entities in none.</summary>
    public string Path
    {
        get => _path;
        internal set => Set(ref _path, value);
    }

    /// <summary>Whether its entities are shown; see <see cref="HierarchyViewModel.Fold(SceneHeadingViewModel, bool)"/>.</summary>
    public bool IsExpanded
    {
        get => _expanded;
        internal set => Set(ref _expanded, value);
    }

    /// <summary>
    /// Where it comes among the rows: before the row at this place in
    /// <see cref="HierarchyViewModel.Entities"/>, or after them all at their count.
    /// </summary>
    public int At
    {
        get => _at;
        internal set => Set(ref _at, value);
    }

    /// <summary>How many of the scene's entities with no parent are listed under it.</summary>
    public int Count
    {
        get => _count;
        internal set => Set(ref _count, value);
    }

    /// <summary>Where it is in being loaded and unloaded; its entities are listed only while it is shown.</summary>
    public SceneState State
    {
        get => _state;
        internal set
        {
            if (Set(ref _state, value))
            {
                Notify(nameof(Busy));
            }
        }
    }

    /// <summary>How far its load has got, from nothing to all of it.</summary>
    public float Progress
    {
        get => _progress;
        internal set
        {
            if (Set(ref _progress, value))
            {
                Notify(nameof(Busy));
            }
        }
    }

    /// <summary>
    /// What its heading says at its end while it is not simply shown: <c>Loading 45%</c>,
    /// <c>Ready · held</c> for one the game holds, <c>Unloading</c>; null while it is shown.
    /// </summary>
    public string? Busy => _state switch
    {
        SceneState.Loading => $"Loading {(int)MathF.Floor(_progress * 100f)}%",
        SceneState.Ready => "Ready · held",
        SceneState.Unloading => "Unloading",
        _ => null,
    };
}
