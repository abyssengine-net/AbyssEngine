using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Project Settings' Layers, its layers: the project's 32 by name, Default first and fixed,
/// each of the others named by typing it in, with what the game's code calls it.
/// </summary>
/// <remarks>
/// <para>
/// <b>They are <c>settings/layers.json</c></b> (<see cref="LayerSettings"/>), read as a game opens,
/// written as each name is let go of, and told to the world, whose <see cref="World.Layers"/> the
/// game's code reads them by. A file that cannot be read is left as it is, and the page says why and
/// changes nothing.
/// </para>
/// <para>
/// <b>What the game's code calls each</b> is the constant the build writes, <c>Layers.Player</c>
/// (<see cref="CodeNameOf"/>), so the page says it beside the name: a layer renamed is a constant
/// renamed, which the game's code is built against.
/// </para>
/// <para>Interface thread, but for the work it posts to the engine.</para>
/// </remarks>
public sealed class LayersViewModel : ObservableObject
{
    private const string Source = "layers";

    private readonly IEngineGateway _engine;
    private LayerSettings _settings = new();
    private string _home = string.Empty;
    private bool _opened;

    /// <param name="engine">The world whose layers these are.</param>
    public LayersViewModel(IEngineGateway engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
    }

    /// <summary>Whether a game is open, whose layers these are.</summary>
    public bool HasGame => _home.Length > 0;

    /// <summary>Why they cannot be changed now - no game open, or its file could not be read - or null when they can.</summary>
    public string? WhyNot => !HasGame ? "There is no game open, whose layers these would be" : Problem;

    /// <summary>Why the game's layers could not be read, said in amber on the page; null when they could.</summary>
    public string? Problem { get; private set; }

    /// <summary>The layers as they are, to read from; changed only through this.</summary>
    public LayerSettings Settings => _settings;

    /// <summary>What layer <paramref name="layer"/> is called; null for one not named.</summary>
    public string? NameOf(int layer) => _settings.NameOf(layer);

    /// <summary>Each named layer's number and name, Default first: what a layer is picked from.</summary>
    public IReadOnlyList<(int Layer, string Name)> Named => [.. _settings.Named()];

    /// <summary>What the game's code calls layer <paramref name="layer"/> - <c>Layers.Player</c> - or null for one not named.</summary>
    public string? CodeNameOf(int layer)
    {
        foreach ((int named, string code) in _settings.CodeNames())
        {
            if (named == layer)
            {
                return "Layers." + code;
            }
        }

        return null;
    }

    /// <summary>
    /// Reads the layers of the game at <paramref name="home"/> and tells them to the world: what
    /// opening a game does. The game open already is not read again.
    /// </summary>
    /// <param name="home">The game's folder; empty for none.</param>
    public void Open(string home)
    {
        ArgumentNullException.ThrowIfNull(home);

        if (_opened && home == _home)
        {
            return;
        }

        _opened = true;
        _home = home;
        Problem = null;
        try
        {
            _settings = home.Length > 0 ? LayerSettings.Read(home) : new LayerSettings();
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            _settings = new LayerSettings();
            Problem = $"{LayerSettings.PathName} could not be read, so it is left as it is and the layers have no names but Default: {refused.Message}";
        }

        Notify(nameof(Settings));
        Tell();
    }

    /// <summary>Why layer <paramref name="layer"/> cannot be called <paramref name="name"/>, said under its box; null where it can.</summary>
    public string? WhyNotNamed(int layer, string name) => WhyNot ?? _settings.WhyNot(layer, name);

    /// <summary>
    /// Calls layer <paramref name="layer"/> <paramref name="name"/>, or leaves it unnamed for an empty
    /// one: written and told at once.
    /// </summary>
    /// <returns>Whether it changed: false where it cannot be called that, or already was.</returns>
    public bool Rename(int layer, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (WhyNotNamed(layer, name) is not null || !_settings.Rename(layer, name))
        {
            return false;
        }

        try
        {
            _settings.Write(_home);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{LayerSettings.PathName} could not be written: {refused.Message}");
        }

        Notify(nameof(Settings));
        Tell();
        return true;
    }

    private void Tell()
    {
        LayerSettings told = _settings.Copy();
        _engine.Post(world => world.UseLayers(told));
    }
}
