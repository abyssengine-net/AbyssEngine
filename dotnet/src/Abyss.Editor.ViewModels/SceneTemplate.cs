using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What a new scene can start as, in the New Scene window: its name, what it says it holds, and the
/// entities it is made with.
/// </summary>
/// <remarks>
/// <b>Basic, 2D and Empty</b>, the three every project has: a Main Camera and a Directional Light,
/// as a scene made in the Project panel holds (<see cref="NewEntity.NewScene"/>); a Main Camera that
/// is a 2D camera, for sprites, opened in the Scene panel's 2D view
/// (<see cref="NewEntity.NewScene2D"/>); or nothing at all.
/// </remarks>
public sealed class SceneTemplate
{
    private readonly Func<SceneDocument> _document;

    private SceneTemplate(string name, string description, Func<SceneDocument> document, bool twoD = false)
    {
        Name = name;
        Description = description;
        _document = document;
        TwoD = twoD;
    }

    /// <summary>A Main Camera and a Directional Light: what a new scene is, unless another is picked.</summary>
    public static SceneTemplate Basic { get; } = new("Basic", "A Main Camera and a Directional Light.", NewEntity.NewScene);

    /// <summary>A Main Camera that is a 2D camera, for sprites, which the Scene panel opens in its 2D view.</summary>
    public static SceneTemplate TwoDimensional { get; } =
        new("2D", "A Main Camera that is a 2D camera, for sprites.", NewEntity.NewScene2D, twoD: true);

    /// <summary>Nothing: a scene with no entities in it.</summary>
    public static SceneTemplate Empty { get; } = new("Empty", "Nothing in it.", static () => new SceneDocument());

    /// <summary>Every template, in the order the New Scene window lists them, the one picked first at the top.</summary>
    public static IReadOnlyList<SceneTemplate> All { get; } = [Basic, TwoDimensional, Empty];

    /// <summary>What it is called in the New Scene window.</summary>
    public string Name { get; }

    /// <summary>What it holds, as the New Scene window says beside its name.</summary>
    public string Description { get; }

    /// <summary>Whether a scene made from it is for sprites, so the Scene panel opens it in its 2D view.</summary>
    public bool TwoD { get; }

    /// <summary>A document of what a scene made from it holds: a new one each time, to build from.</summary>
    public SceneDocument Document() => _document();
}
