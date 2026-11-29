using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>What a file opened on its own is, which says how it is shown and whether it is saved.</summary>
public enum StageKind
{
    /// <summary>A UI document: its elements a draft the Scene panel's canvas draws, saved to its file.</summary>
    UiDocument,

    /// <summary>
    /// A prefab: its entities in a scene of their own, drawn in the Scene panel's 3D or 2D view while the
    /// open scene is set aside as a draft, and saved to its file; the scene's instances follow it.
    /// </summary>
    Prefab,

    /// <summary>A model's prefab, as its import made it: looked at, picked and inspected, never changed or saved.</summary>
    Model,
}

/// <summary>
/// A file opened on its own (a UI document, a prefab, or a model's prefab to look at): the open scene
/// set aside, the file's entities listed by the hierarchy and edited by the Inspector, and the Scene
/// panel drawing them alone.
/// </summary>
/// <remarks>
/// <para>
/// A UI document's elements are a draft scene (<see cref="World.SetSceneDraft"/>) built from the file
/// as a scene is, so everything the hierarchy does to a scene's entities works on them (renaming,
/// duplicating, copying, dragging rows, adding components, Ctrl+Z), and the scene writer saves it. A
/// prefab's or model's entities are an ordinary scene, drawn as any scene is, while the set-aside
/// scene becomes the draft, so none of it is drawn, selected or seen by a system.
/// </para>
/// <para>
/// The set-aside scene stays loaded, with its changes and its history, and is given back when the
/// file closes; see <see cref="EditorViewModel.EnterStage"/>.
/// </para>
/// </remarks>
/// <param name="Path">The file under the asset root: <c>ui/main-menu.ui</c>, <c>prefabs/tower.prefab</c>.</param>
/// <param name="Scene">The scene its entities are in.</param>
public sealed record DocumentStage(string Path, SceneId Scene)
{
    /// <summary>
    /// The states each element is held in on the canvas, by its entity, as the canvas's row holds
    /// them; an element held in none is not here.
    /// </summary>
    public Dictionary<ulong, UiStates> Held { get; } = [];

    /// <summary>What the file is called: <c>main-menu.ui</c>.</summary>
    public string Name => System.IO.Path.GetFileName(Path);

    /// <summary>What is open: a UI document unless said otherwise.</summary>
    public StageKind Kind { get; init; } = StageKind.UiDocument;

    /// <summary>Whether it is a UI document, drawn on the canvas, whose rules are a document's.</summary>
    public bool IsUi => Kind == StageKind.UiDocument;

    /// <summary>Whether nothing in it is changed or saved: a model's prefab, which its import makes.</summary>
    public bool ReadOnly => Kind == StageKind.Model;

    /// <summary>The class the build makes of a UI document, which its file keeps; null for none, and for anything else.</summary>
    public string? Class { get; set; }

    /// <summary>What the scene set aside is called, which the way back names.</summary>
    public string SetAside { get; init; } = "Untitled";
}
