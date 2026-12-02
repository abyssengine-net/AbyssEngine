using Abyss.Core;

namespace Abyss.Purchases;

/// <summary>What buying a product gives the player.</summary>
public enum ProductKind
{
    /// <summary>Used up and bought again: coins, gems, a life. Granted once for each purchase, and never owned.</summary>
    Consumable,

    /// <summary>Bought once and kept: a level pack, no ads. Owned from then on, on each of the player's devices.</summary>
    NonConsumable,

    /// <summary>Owned while it is paid for, and renewed by the store: a season pass, a membership.</summary>
    Subscription,
}

/// <summary>
/// A product of Project Settings > Purchases as code names it: <c>Products.Gems100</c>, one of the keys
/// the game's build makes of the list, named by each product's <see cref="ProductDefinition.Name"/>.
/// </summary>
/// <param name="Name">Its name, as the list has it.</param>
public readonly record struct ProductKey(string Name)
{
    /// <summary>Its name.</summary>
    public override string ToString() => Name ?? string.Empty;
}

/// <summary>
/// The products the game sells, Project Settings > Purchases: each named for code, known to the
/// stores by one id, and of a kind. Kept in <c>settings/purchases.json</c>, which a built game carries.
/// </summary>
/// <remarks>
/// Nothing here belongs to one store. A store's own package keeps what only it needs on a page of its
/// own; each store sells a product by its <see cref="ProductDefinition.Id"/>, which is set up the same
/// in every store's console.
/// </remarks>
[ProjectSettings("Purchases")]
public sealed partial class PurchasesSettings
{
    /// <summary>The products, each a key of <c>Products</c> in the game's code.</summary>
    [Keys("Products", typeof(ProductKey))]
    [Tooltip("The products the game sells: each a key of Products in your code, sold by its id in every store.")]
    public List<ProductDefinition> Products { get; set; } = [];

    /// <summary>What the products give the player, each a key of <c>Rewards</c> in the game's code.</summary>
    [Keys("Rewards", typeof(RewardKey))]
    [Tooltip("What the products give: each a key of Rewards in your code, such as Rewards.Gems.")]
    public List<RewardDefinition> Rewards { get; set; } = [];

    /// <summary>The product named <paramref name="product"/>, or null where none is.</summary>
    public ProductDefinition? Of(ProductKey product) =>
        Products.FirstOrDefault(defined => string.Equals(defined.Name, product.Name, StringComparison.Ordinal));
}

/// <summary>
/// A reward of Project Settings > Purchases as code names it: <c>Rewards.Gems</c>, one of the keys the
/// game's build makes of the list, named by each reward's <see cref="RewardDefinition.Name"/>.
/// </summary>
/// <param name="Name">Its name, as the list has it.</param>
public readonly record struct RewardKey(string Name)
{
    /// <summary>Its name.</summary>
    public override string ToString() => Name ?? string.Empty;
}

/// <summary>Something a product gives the player, as Project Settings > Purchases lists it: what the game grants it as is the game's own.</summary>
public sealed partial class RewardDefinition
{
    /// <summary>What code calls it: <c>Gems</c>, for <c>Rewards.Gems</c>.</summary>
    [KeyName]
    [Tooltip("What your code calls it: Gems is Rewards.Gems.")]
    public string Name { get; set; } = string.Empty;
}

/// <summary>How much of a reward a product gives.</summary>
public sealed partial class RewardAmount
{
    /// <summary>The reward.</summary>
    [Unique]
    [Tooltip("The reward, one of Rewards.")]
    public RewardKey Reward { get; set; }

    /// <summary>How much of it: 100 gems; 1 for what is had or not, such as no ads.</summary>
    [Range(1, 1000000000)]
    [Tooltip("How much of it: 100 gems. 1 for what is had or not, such as no ads.")]
    public int Amount { get; set; } = 1;
}

/// <summary>A product the game sells, as Project Settings > Purchases lists it.</summary>
public sealed partial class ProductDefinition
{
    /// <summary>What code calls it: <c>Gems100</c>, for <c>Products.Gems100</c>.</summary>
    [KeyName]
    [Tooltip("What your code calls it: Gems100 is Products.Gems100.")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// What the stores know it by, the same in each: <c>gems_100</c>. Lowercase letters, digits,
    /// <c>_</c> and <c>.</c>, starting with a letter or a digit, which every store takes.
    /// </summary>
    [Required]
    [Unique]
    [Tooltip("What the stores know it by, set up the same in each store's console: gems_100. Lowercase letters, digits, _ and ., starting with a letter or a digit.")]
    public string Id { get; set; } = string.Empty;

    /// <summary>What buying it gives.</summary>
    [Tooltip("Consumable: used up and bought again. Non Consumable: bought once and kept. Subscription: owned while it is paid for.")]
    public ProductKind Kind { get; set; } = ProductKind.Consumable;

    /// <summary>The rewards it gives, and how much of each: what <see cref="Purchase.Gives"/> hands the game to grant.</summary>
    [Tooltip("The rewards it gives, and how much of each. A purchase hands them to OnBought to grant.")]
    public List<RewardAmount> Gives { get; set; } = [];

    /// <summary>What the editor's Test Store sells it as; a real store says its own.</summary>
    [Tooltip("What the editor's Test Store sells it as. A real store shows the title and price set up in its console.")]
    public TestListing Test { get; set; } = new();
}

/// <summary>What the editor's Test Store sells a product as: its title and its price.</summary>
public sealed partial class TestListing
{
    /// <summary>Its title, as the store shows it; its name where this is empty.</summary>
    [Tooltip("Its title, as the store shows it. Its name where this is empty.")]
    public string Title { get; set; } = string.Empty;

    /// <summary>What it costs, in <see cref="Currency"/>.</summary>
    [Range(0, 100000)]
    [Tooltip("What it costs.")]
    public double Price { get; set; } = 0.99;

    /// <summary>The currency, by its three-letter code: <c>USD</c>, <c>EUR</c>.</summary>
    [Tooltip("The currency, by its three-letter code: USD, EUR.")]
    public string Currency { get; set; } = "USD";
}

/// <summary>
/// What Project Settings > Purchases checks beyond its attributes: an id every store takes, and a
/// currency by its code.
/// </summary>
internal sealed class PurchasesRules : SettingsRules<PurchasesSettings>
{
    /// <inheritdoc/>
    public override void Check(PurchasesSettings settings, SettingsProblems problems)
    {
        foreach (ProductDefinition product in settings.Products)
        {
            if (product.Id.Length > 0 && !IsStoreId(product.Id))
            {
                problems.Add(product, nameof(ProductDefinition.Id), "Lowercase letters, digits, _ and . only, starting with a letter or a digit: what every store takes.");
            }

            if (product.Test.Currency.Length != 3 || !product.Test.Currency.All(char.IsAsciiLetterUpper))
            {
                problems.Add(product.Test, nameof(TestListing.Currency), "A currency's three capital letters: USD, EUR.");
            }
        }
    }

    // Google Play takes lowercase letters, digits, _ and . after a letter or a digit; the App Store
    // takes those and more. What both take is what a product sold in each by one id can be.
    private static bool IsStoreId(string id) =>
        (char.IsAsciiLetterLower(id[0]) || char.IsAsciiDigit(id[0]))
        && id.All(letter => char.IsAsciiLetterLower(letter) || char.IsAsciiDigit(letter) || letter is '_' or '.');
}
