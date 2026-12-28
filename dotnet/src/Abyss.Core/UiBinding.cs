namespace Abyss.Core;

/// <summary>
/// An element of a shown document bound to what the game holds: brought to it between frames where
/// it says otherwise, and telling it what the player did; see <see cref="UiElement.Bind(Func{float}, Action{float}?)"/>.
/// </summary>
/// <remarks>
/// <b>Compared, not told.</b> Each binding reads what it is bound to between frames, after what the
/// elements did is heard, and writes its element only where that says otherwise than it was last
/// shown: any field or property can be bound, with nothing to raise as it changes, and an element
/// is never written while it is as it should be.
/// </remarks>
internal abstract class UiBinding(UiElement element)
{
    /// <summary>The element bound.</summary>
    public UiElement Element { get; } = element;

    /// <summary>Whether it was let go of: its element bound again or unbound, or gone with its document.</summary>
    public bool Gone { get; set; }

    /// <summary>The class of the document whose element it binds, as it was bound, whose code the Profiler counts it as; null for a document with none.</summary>
    public Type? Owner { get; set; }

    /// <summary>Brings the element to what the game holds, where that says otherwise than it was last shown.</summary>
    public abstract void Poll();

    /// <summary>Tells the game what the player did to the element: whether it was let go of, so a setting it is bound to is saved now.</summary>
    public virtual bool Heard(UiEventKind kind, float value) => false;
}

/// <summary>A slider bound both ways: moved as what it reads changes, and what the player moves it to written.</summary>
internal sealed class SliderBinding(UiElement element, Func<float> read, Action<float>? write) : UiBinding(element)
{
    private float? _shown;

    /// <inheritdoc/>
    public override void Poll()
    {
        float now = read();
        if (_shown != now)
        {
            Element.Value = now;
            _shown = now;
        }
    }

    /// <inheritdoc/>
    public override bool Heard(UiEventKind kind, float value)
    {
        if (kind is not (UiEventKind.Changed or UiEventKind.ChangeEnded))
        {
            return false;
        }

        _shown = value;
        write?.Invoke(value);
        return write is not null && kind == UiEventKind.ChangeEnded;
    }
}

/// <summary>A toggle bound both ways: turned as what it reads changes, and what the player turns it to written.</summary>
internal sealed class ToggleBinding(UiElement element, Func<bool> read, Action<bool>? write) : UiBinding(element)
{
    private bool? _shown;

    /// <inheritdoc/>
    public override void Poll()
    {
        bool now = read();
        if (_shown != now)
        {
            Element.Checked = now;
            _shown = now;
        }
    }

    /// <inheritdoc/>
    public override bool Heard(UiEventKind kind, float value)
    {
        if (kind != UiEventKind.Toggled)
        {
            return false;
        }

        bool on = value != 0f;
        _shown = on;
        write?.Invoke(on);
        return write is not null;
    }
}

/// <summary>A dropdown bound both ways: its option picked as what it reads changes, and the player's pick written.</summary>
internal sealed class DropdownBinding(UiElement element, Func<int> read, Action<int>? write) : UiBinding(element)
{
    private int? _shown;

    /// <inheritdoc/>
    public override void Poll()
    {
        int now = read();
        if (_shown != now)
        {
            Element.Picked = now;
            _shown = now;
        }
    }

    /// <inheritdoc/>
    public override bool Heard(UiEventKind kind, float value)
    {
        if (kind != UiEventKind.Changed)
        {
            return false;
        }

        int picked = (int)value;
        _shown = picked;
        write?.Invoke(picked);
        return write is not null;
    }
}

/// <summary>
/// A number field bound both ways: showing what it reads as that changes, and each number in its
/// range the player types written, read from the field itself as the event's value is a
/// <see cref="float"/>.
/// </summary>
internal sealed class NumberBinding(UiElement element, Func<double> read, Action<double>? write) : UiBinding(element)
{
    private double? _shown;

    /// <inheritdoc/>
    public override void Poll()
    {
        double now = read();
        if (_shown != now)
        {
            Element.Number = now;
            _shown = now;
        }
    }

    /// <inheritdoc/>
    public override bool Heard(UiEventKind kind, float value)
    {
        if (kind != UiEventKind.Changed)
        {
            return false;
        }

        double number = Element.Number;
        _shown = number;
        write?.Invoke(number);
        return write is not null;
    }
}

/// <summary>
/// Text bound: a label's, or a text field's both ways - what the player types written, a letter at a
/// time.
/// </summary>
internal sealed class TextBinding(UiElement element, Func<string> read, Action<string>? write) : UiBinding(element)
{
    private string? _shown;

    /// <inheritdoc/>
    public override void Poll()
    {
        string now = read() ?? string.Empty;
        if (!string.Equals(_shown, now, StringComparison.Ordinal))
        {
            Element.Text = now;
            _shown = now;
        }
    }

    /// <inheritdoc/>
    public override bool Heard(UiEventKind kind, float value)
    {
        if (kind != UiEventKind.TextChanged)
        {
            return false;
        }

        string typed = Element.Text;
        _shown = typed;
        write?.Invoke(typed);
        return write is not null;
    }
}

/// <summary>
/// A panel bound to a list: one instance of <typeparamref name="TView"/>'s document under it per item,
/// in list order, each shown its item once it is shown itself.
/// </summary>
/// <remarks>
/// An item keeps its card while it is in the list: items are told apart as the list's own type tells
/// them apart (a class by identity, a record by value), and equal items by order. An added item gets a
/// new card, a removed one loses its card, and cards are reordered where the list changed; a card
/// removed from code while its item is still listed is recreated. Like every binding it compares
/// between frames, reading the whole list only where something changed.
/// </remarks>
internal sealed class ListBinding<TView, TItem>(GameUi ui, UiElement under, IReadOnlyList<TItem> items, Action<TView, TItem> show) : UiBinding(under)
    where TView : UiView
{
    private static readonly EqualityComparer<TItem> Alike = EqualityComparer<TItem>.Default;
    private List<Card> _cards = [];

    /// <inheritdoc/>
    public override void Poll()
    {
        if (!Same())
        {
            Follow();
        }

        // Each card shown its item once it is shown itself: at once where its document had loaded.
        foreach (Card card in _cards)
        {
            if (!card.Told && card.View.IsShown)
            {
                card.Told = true;
                show(card.View, card.Item);
            }
        }
    }

    /// <summary>Whether the cards are the list's as it is: one for each item, in its order, none taken away.</summary>
    private bool Same()
    {
        if (_cards.Count != items.Count)
        {
            return false;
        }

        for (int at = 0; at < items.Count; at++)
        {
            if (Taken(_cards[at]) || !Alike.Equals(_cards[at].Item, items[at]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A card taken away from code: shown its item once, and not shown now.</summary>
    private static bool Taken(Card card) => card.Told && !card.View.IsShown;

    /// <summary>Makes the cards the list's: each item's kept, made where it has none, the rest taken away, in its order.</summary>
    private void Follow()
    {
        List<Card> left = [.. _cards.Where(card => !Taken(card))];
        bool[] kept = new bool[left.Count];
        var next = new List<Card>(items.Count);
        foreach (TItem item in items)
        {
            int found = -1;
            for (int at = 0; at < left.Count && found < 0; at++)
            {
                if (!kept[at] && Alike.Equals(left[at].Item, item))
                {
                    found = at;
                }
            }

            if (found >= 0)
            {
                kept[found] = true;
                next.Add(left[found]);
            }
            else
            {
                next.Add(new Card(item, ui.Add<TView>(Element)));
            }
        }

        for (int at = 0; at < left.Count; at++)
        {
            if (!kept[at])
            {
                left[at].View.Remove();
            }
        }

        _cards = next;

        // In the list's order: each put last under the panel in turn, after whatever else is in it.
        foreach (Card card in next)
        {
            ui.PutLast(card.View, Element.Entity);
        }
    }

    private sealed class Card(TItem item, TView view)
    {
        public TItem Item { get; } = item;

        public TView View { get; } = view;

        /// <summary>Whether it was shown its item.</summary>
        public bool Told { get; set; }
    }
}
