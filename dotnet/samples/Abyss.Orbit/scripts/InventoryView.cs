using Abyss.Core;

namespace Abyss.Orbit;

/// <summary>
/// The inventory: a panel of cards bound to a list of items as the game plays, a card for each.
/// Three items as it is shown, one more as Add is clicked, and none after Clear; a card picked by a
/// click on it, and its item taken out of the list by the card's own x. Each card is an instance of
/// <c>item-card.ui</c>, its class <see cref="ItemCardView"/>.
/// </summary>
partial class InventoryView
{
    /// <summary>What Add makes items of, in turn.</summary>
    private static readonly (string Name, int Price, string Color)[] Stock =
    [
        ("Sword", 120, "red"),
        ("Shield", 90, "blue"),
        ("Herbs", 8, "green"),
        ("Lantern", 25, "violet"),
        ("Map", 40, "blue"),
        ("Rope", 12, "green"),
    ];

    /// <summary>The items, which the cards follow.</summary>
    private readonly List<Item> _items = [];

    private int _next;
    private ItemCardView? _picked;

    partial void OnShown()
    {
        for (int made = 0; made < 3; made++)
        {
            AddItem();
        }

        // A card for each item, in its order, made and taken away as the list changes.
        Cards.Bind(_items, (ItemCardView card, Item item) => card.Show(item, this));
    }

    partial void OnAddClicked() => AddItem();

    partial void OnClearClicked()
    {
        _items.Clear();
        _picked = null;
        Hint.Text = "Cleared: Add makes a card again.";
    }

    private void AddItem()
    {
        (string name, int price, string color) = Stock[_next++ % Stock.Length];
        _items.Add(new Item(name, price, color));
        Hint.SetText($"{_items.Count} items. Click one to pick it; its × takes it away.");
    }

    /// <summary>Picks <paramref name="card"/>: its border lit, the card picked before put out.</summary>
    internal void Pick(ItemCardView card)
    {
        _picked?.Light(false);
        _picked = card;
        card.Light(true);
        Hint.SetText($"Picked: {card.Item.Name}, {card.Item.Price} g.");
    }

    /// <summary>Takes <paramref name="card"/>'s item out of the list, which takes the card away.</summary>
    internal void Discard(ItemCardView card)
    {
        _items.Remove(card.Item);
        if (_picked == card)
        {
            _picked = null;
        }

        Hint.SetText($"{card.Item.Name} taken away; {_items.Count} left.");
    }
}

/// <summary>
/// An item of the inventory: its name, its price, and the color of its card's icon. A class, so two
/// swords are two items, each with a card of its own.
/// </summary>
internal sealed class Item(string name, int price, string color)
{
    public string Name { get; } = name;

    public int Price { get; } = price;

    public string Color { get; } = color;
}
