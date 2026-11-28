using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The Layers page's Sorting Layers: the game's sorting layers, top to bottom in the order they are
/// drawn - Default first, each other drawn over those above it - added, renamed, dragged into place
/// and taken away, and the axis that decides between two sprites of one layer and one order.
/// </summary>
/// <remarks>
/// <para>
/// <b>The list is <c>settings/sorting.json</c></b> (<see cref="SortingLayers"/>), read as a game opens,
/// written as each change is finished - a name typed, a row let go of, a button pressed - and told to
/// the world as it changes, so the Scene and Game panels draw by it at once, a game playing or not.
/// A file that cannot be read is left as it is, and the page says why and changes nothing.
/// </para>
/// <para>
/// A sprite's Sorting Layer is a list of these by their names (<see cref="FieldViewModel.IsSortingLayer"/>).
/// </para>
/// <para>Interface thread, but for the work it posts to the engine.</para>
/// </remarks>
public sealed class SortingLayersViewModel
{
    private const string Source = "sorting";

    private readonly IEngineGateway _engine;
    private SortingLayers _layers = new();
    private string _home = string.Empty;
    private bool _opened;

    /// <param name="engine">The world sprites are sorted in.</param>
    public SortingLayersViewModel(IEngineGateway engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
    }

    /// <summary>Whether a game is open, whose layers these are; the editor's own scene has Default alone, and nothing to change it in.</summary>
    public bool HasGame => _home.Length > 0;

    /// <summary>Why the layers cannot be changed now - no game open, or its file could not be read - or null when they can.</summary>
    public string? WhyNot => !HasGame ? "There is no game open, whose sorting layers these would be" : Problem;

    /// <summary>Why the game's layers could not be read, said in amber on the page; null when they could.</summary>
    public string? Problem { get; private set; }

    /// <summary>The layers, in the order they are drawn, Default first.</summary>
    public IReadOnlyList<SortingLayer> Layers => _layers.Layers;

    /// <summary>What decides between two sprites of one layer and one order.</summary>
    public SortAxis Axis => _layers.Axis;

    /// <summary>The layer picked on the page, which Remove takes away; null while none is.</summary>
    public uint? Picked { get; private set; }

    /// <summary>What the layer of identity <paramref name="id"/> is called; null for one the list has not.</summary>
    public string? NameOf(uint id) => _layers.Find(id)?.Name;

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
        Picked = null;
        try
        {
            _layers = home.Length > 0 ? SortingLayers.Read(home) : new SortingLayers();
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            _layers = new SortingLayers();
            Problem = $"{SortingLayers.PathName} could not be read, so it is left as it is and every sprite is drawn on Default: {refused.Message}";
        }

        Tell();
    }

    /// <summary>Picks a layer on the page, for Remove; nothing for one the list has not.</summary>
    public bool Pick(uint id)
    {
        if (_layers.Find(id) is null)
        {
            return false;
        }

        Picked = id;
        return true;
    }

    /// <summary>Adds a layer after the others, drawn over them, and picks it; see <see cref="SortingLayers.Add"/>.</summary>
    /// <returns>The layer added, or null where the layers cannot be changed (<see cref="WhyNot"/>).</returns>
    public SortingLayer? Add()
    {
        if (WhyNot is not null)
        {
            return null;
        }

        SortingLayer added = _layers.Add();
        Picked = added.Id;
        Changed();
        return added;
    }

    /// <summary>
    /// Takes a layer away - never Default - the one after it picked in its place, or the one before
    /// where it was last; a sprite on it is drawn on Default.
    /// </summary>
    public bool Remove(uint id)
    {
        int at = _layers.Layers.ToList().FindIndex(layer => layer.Id == id);
        if (WhyNot is not null || !_layers.Remove(id))
        {
            return false;
        }

        if (Picked == id)
        {
            Picked = at < _layers.Layers.Count ? _layers.Layers[at].Id : _layers.Layers.Count > 1 ? _layers.Layers[^1].Id : null;
        }

        Changed();
        return true;
    }

    /// <summary>Calls a layer <paramref name="name"/>; see <see cref="SortingLayers.Rename"/>.</summary>
    /// <returns>What it is called now, or null for a layer there is not or layers that cannot be changed.</returns>
    public string? Rename(uint id, string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        string? before = NameOf(id);
        if (WhyNot is not null || before is null)
        {
            return before;
        }

        string? now = _layers.Rename(id, name);
        if (now != before)
        {
            Changed();
        }

        return now;
    }

    /// <summary>Moves a layer to <paramref name="to"/> in the list; see <see cref="SortingLayers.Move"/>.</summary>
    public bool Move(uint id, int to)
    {
        if (WhyNot is not null || !_layers.Move(id, to))
        {
            return false;
        }

        Changed();
        return true;
    }

    /// <summary>Sorts on <paramref name="axis"/> between two sprites of one layer and one order.</summary>
    public bool SetAxis(SortAxis axis)
    {
        if (WhyNot is not null || _layers.Axis == axis)
        {
            return false;
        }

        _layers.Axis = axis;
        Changed();
        return true;
    }

    /// <summary>Writes the layers and tells them to the world.</summary>
    private void Changed()
    {
        try
        {
            _layers.Write(_home);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{SortingLayers.PathName} could not be written: {refused.Message}");
        }

        Tell();
    }

    private void Tell()
    {
        SortingLayers told = _layers.Copy();
        _engine.Post(world =>
        {
            try
            {
                world.UseSortingLayers(told);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, Source, $"the world could not use the sorting layers: {refused.Message}");
            }
        });
    }
}
