namespace Abyss.Analytics;

// The events most games send, which services know and chart on their own: a level played through, a
// currency earned and spent, and a purchase with real money. A service sends each as its own kind,
// where it has one, and as any other event where it has none.

/// <summary>The player started a level: sent as <c>level_started</c>, the start of a level's funnel in a service's dashboard.</summary>
/// <param name="Level">The level, as the game names it: <c>Caves 3</c>. The same in each of the three level events.</param>
[AnalyticsEvent]
public readonly partial record struct LevelStarted(string Level);

/// <summary>The player completed a level: sent as <c>level_completed</c>.</summary>
/// <param name="Level">The level, as <see cref="LevelStarted"/> named it.</param>
/// <param name="Score">The score it was completed with; null for none.</param>
[AnalyticsEvent]
public readonly partial record struct LevelCompleted(string Level, int? Score = null);

/// <summary>The player failed a level: sent as <c>level_failed</c>.</summary>
/// <param name="Level">The level, as <see cref="LevelStarted"/> named it.</param>
/// <param name="Score">The score it was failed with; null for none.</param>
[AnalyticsEvent]
public readonly partial record struct LevelFailed(string Level, int? Score = null);

/// <summary>The player earned some of a game's currency: sent as <c>currency_earned</c>.</summary>
/// <param name="Currency">The currency: <c>Gems</c>. Letters only, as some services take no other.</param>
/// <param name="Amount">How much was earned.</param>
/// <param name="Category">What kind of thing gave it: <c>Reward</c>, <c>Purchase</c>.</param>
/// <param name="Item">What gave it: <c>DailyBonus</c>, <c>gems_100</c>.</param>
[AnalyticsEvent]
public readonly partial record struct CurrencyEarned(string Currency, double Amount, string Category, string Item);

/// <summary>The player spent some of a game's currency: sent as <c>currency_spent</c>.</summary>
/// <param name="Currency">The currency: <c>Gems</c>. Letters only, as some services take no other.</param>
/// <param name="Amount">How much was spent.</param>
/// <param name="Category">What kind of thing it was spent on: <c>Weapons</c>, <c>Boosts</c>.</param>
/// <param name="Item">What it was spent on: <c>Sword</c>.</param>
[AnalyticsEvent]
public readonly partial record struct CurrencySpent(string Currency, double Amount, string Category, string Item);

/// <summary>The player bought something with real money: sent as <c>purchased</c>, what a service counts the game's revenue by.</summary>
/// <param name="Product">What was bought, by its store id: <c>gems_100</c>.</param>
/// <param name="Category">What kind of product it is: <c>Gems</c>, <c>LevelPacks</c>.</param>
/// <param name="Price">What it cost, in <paramref name="Currency"/>: <c>0.99</c>.</param>
/// <param name="Currency">The currency it cost in, by its three-letter code: <c>USD</c>.</param>
[AnalyticsEvent]
public readonly partial record struct Purchased(string Product, string Category, decimal Price, string Currency);
