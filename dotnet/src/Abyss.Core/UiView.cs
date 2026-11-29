namespace Abyss.Core;

/// <summary>
/// A UI document's class, half written by the build from the document: its elements by name, and a
/// <c>partial void</c> for each thing each can do, which the game's half fills in:
/// <c>partial void OnNewGameClicked() =&gt; StartGame();</c>.
/// </summary>
/// <remarks>
/// One is made for each document shown and dropped as it goes. Its code runs between frames on the engine
/// thread, so it may spawn, load and await; an await pending when the game stops never comes back. A
/// misspelt handler, or one whose element was renamed, is a compile error.
/// </remarks>
public abstract class UiView
{
    private GameUi? _ui;
    private Dictionary<ulong, UiElement> _elements = [];
    private UiElement _root = UiElement.None;
    private bool _shown;

    /// <summary>The world the document is shown in.</summary>
    /// <exception cref="InvalidOperationException">The document is not shown yet.</exception>
    public World World => _ui?.World ?? throw new InvalidOperationException("The document is not shown yet.");

    /// <summary>The entity at the top of the document shown.</summary>
    public ulong Root { get; private set; }

    /// <summary>The entity that shows it: the one its UI Document is on.</summary>
    public ulong Owner { get; private set; }

    /// <summary>Whether it is shown: attached to its elements, and not taken away since.</summary>
    public bool IsShown => _ui is not null && _shown;

    /// <summary>
    /// Takes this template's instance away, its class told it is hidden, and every instance made in
    /// it with it. Whether it was one: a document a UI Document shows goes as its UI Document does.
    /// </summary>
    public bool Remove() => _ui is { } ui && ui.Remove(this);

    /// <summary>The identity the document gave its top element: written by the build.</summary>
    protected virtual ulong RootId => 0;

    /// <summary>The identity the document gave its top element, as what shows it reads it.</summary>
    internal ulong TopId => RootId;

    /// <summary>
    /// The class of the template placed in the document as the element it gave the identity
    /// <paramref name="id"/>, made for it as the document is shown: written by the build.
    /// </summary>
    /// <exception cref="InvalidOperationException">None is shown there: the document is not shown, or not as the game plays.</exception>
    protected T Template<T>(ulong id)
        where T : UiView =>
        _ui?.PlacedAt(Element(id).Entity) as T
        ?? throw new InvalidOperationException($"No {typeof(T).Name} is shown there: the document is not shown, or not as the game plays.");

    /// <summary>The element the document gave the identity <paramref name="id"/>; none where it has no such element.</summary>
    protected UiElement Element(ulong id)
    {
        // The top of an instance carries the instance's mark rather than its identity in the document.
        if (id != 0 && id == RootId)
        {
            return _root;
        }

        return _elements.GetValueOrDefault(id, UiElement.None);
    }

    /// <summary>Hears what an element did; written by the build.</summary>
    /// <param name="element">The identity the document gave the element.</param>
    /// <param name="kind">What it did.</param>
    /// <param name="value">A value it carries: zero for a click.</param>
    protected internal virtual void Dispatch(ulong element, UiEventKind kind, float value)
    {
    }

    /// <summary>The document was shown; written by the build.</summary>
    protected internal virtual void Shown()
    {
    }

    /// <summary>The document goes; written by the build.</summary>
    protected internal virtual void Hidden()
    {
    }

    internal void Attach(GameUi ui, ulong root, ulong owner, IReadOnlyDictionary<ulong, ulong> elements)
    {
        _ui = ui;
        Root = root;
        Owner = owner;
        _root = new UiElement(ui, root);
        _elements = elements.ToDictionary(element => element.Key, element => new UiElement(ui, element.Value));
        _shown = true;
    }

    /// <summary>Takes it from its elements, as it goes: what it finds of them after is none.</summary>
    internal void Detach()
    {
        _shown = false;
        _root = UiElement.None;
        _elements = [];
    }
}
