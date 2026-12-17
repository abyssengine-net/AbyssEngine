using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// One of the engine's previews (<see cref="EditorPreview"/>): the Inspector's, which a model's
/// Inspector and a material's share, or the Package Manager's. Which of those sharing it last had it
/// show what it built, and whether its light is on.
/// </summary>
/// <remarks>
/// <b>Who holds it</b> is kept by work posted to the engine, in the order it was posted: a preview
/// letting go of what it built takes it off the preview only while the preview still shows it, so the
/// one let go of as another is picked, later in the same frame, does not take the new one off.
/// </remarks>
public sealed class PreviewStage
{
    private readonly IEngineGateway _engine;

    internal PreviewStage(IEngineGateway engine, EditorPreview preview)
    {
        _engine = engine;
        Preview = preview;
    }

    /// <summary>Which of the engine's previews it is.</summary>
    public EditorPreview Preview { get; }

    /// <summary>The preview that last had the engine's preview show what it built; null for none. Engine thread only.</summary>
    internal object? Holder { get; set; }

    /// <summary>Whether the preview's light is on; off, its studio alone lights what it shows.</summary>
    public bool Lit { get; private set; } = true;

    /// <summary>Switches the preview's light off where it is on, and on where it is off.</summary>
    public void SwitchLight()
    {
        Lit = !Lit;
        bool on = Lit;
        _engine.Post(world => world.LightPreview(Preview, on));
    }
}
