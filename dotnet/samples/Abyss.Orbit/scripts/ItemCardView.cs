namespace Abyss.Orbit;

/// <summary>
/// A card of the inventory, an instance of <c>item-card.ui</c> made under the inventory's Cards
/// panel for an item of its list: its own class for each card, hearing its own clicks.
/// </summary>
partial class ItemCardView
{
    private InventoryView? _inventory;

    /// <summary>The item it shows.</summary>
    internal Item Item { get; private set; } = new("Item", 0, "blue");

    /// <summary>Shows <paramref name="item"/>, telling <paramref name="inventory"/> as it is picked or taken away.</summary>
    internal void Show(Item item, InventoryView inventory)
    {
        Item = item;
        _inventory = inventory;
        Title.Text = item.Name;
        Price.SetText($"{item.Price} g");
        Icon.AddClass(item.Color);
    }

    /// <summary>Lights its border as it is picked, and puts it out as another is.</summary>
    internal void Light(bool on) => Card.ToggleClass("picked", on);

    partial void OnCardClicked() => _inventory?.Pick(this);

    partial void OnDiscardClicked() => _inventory?.Discard(this);
}
