# Analytics

The Analytics package sends what players do in your game to analytics services, such as [GameAnalytics](gameanalytics.md): where they quit, which levels they fail, what they buy. Your code sends an event in one line, and each service's package sends it on in that service's own form.

## The Analytics package

Analytics is the package `abyss.analytics`. Install it from **Window ▸ Package Manager** (see [Using packages](../packages/using.md)), with the package of each service you send to, such as **Analytics: GameAnalytics**, which adds Analytics too.

Analytics alone sends nowhere. In Play in the editor, the Console shows each event your game sends, so you can check events before any service is set up.

## Events

An event is a record of your own, marked `[AnalyticsEvent]`. Send it with `Send`:

```csharp
[AnalyticsEvent]
public readonly partial record struct BossDefeated(string Boss, float Seconds, bool Flawless);

Analytics analytics = world.Services.Get<Analytics>();
analytics.Send(new BossDefeated("Wyrm", 74.5f, Flawless: false));
```

It's sent as `boss_defeated`, with the fields `boss`, `seconds` and `flawless`. To keep the name in your dashboards when you rename the type, give it: `[AnalyticsEvent("boss_defeated")]`.

A field holds text, a number, a `bool` or an enum, which is sent as its member's name, such as `Hard`. A field that is `null` is left out. An event has at most 25 fields, and each name is at most 40 lowercase letters, digits and `_`, starting with a letter.

`Send` never waits and never throws, and you can call it from any thread. The services send on their own threads, and keep what they couldn't send, such as with no network, until the game runs again.

## Standard events

The package has the events most games send. Services chart these on their own, such as a level's funnel or the game's revenue, so send them instead of your own for the same thing:

| Event | Sent when |
| --- | --- |
| `LevelStarted(Level)` | The player starts a level. |
| `LevelCompleted(Level, Score)` | The player completes it. `Score` can be left out. |
| `LevelFailed(Level, Score)` | The player fails it. |
| `CurrencyEarned(Currency, Amount, Category, Item)` | The player earns some of the game's currency, such as 50 `Gems` for a `Reward`, `DailyChest`. |
| `CurrencySpent(Currency, Amount, Category, Item)` | The player spends it, such as 300 `Gems` on a `Weapon`, `FireSword`. |
| `Purchased(Product, Category, Price, Currency)` | The player buys something with real money. `Currency` is the price's ISO 4217 code, such as `USD`. |

A level can have parts: `"World1:Level3"`. A service that charts levels in steps, as GameAnalytics does, shows each part as a step.

With the [Purchases](../purchases/purchases.md) package, send `Purchased` with the price the store showed, in the player's currency:

```csharp
ProductInfo gems = listed.Of(Products.Gems100)!;   // from purchases.Products(), as the shop opened
BuyResult result = await purchases.Buy(Products.Gems100);
if (result.Outcome == BuyOutcome.Bought)
{
    analytics.Send(new Purchased(gems.Id, "Gems", gems.Amount, gems.Currency));
}
```

## The player's consent

Many players must be asked before a game sends anything about how they play, such as players in the EU under the GDPR. By default, nothing leaves the device until your code sets `Consent` from the player's answer:

```csharp
analytics.Consent = answeredYes ? AnalyticsConsent.Granted : AnalyticsConsent.Denied;
```

Until then, events wait in memory: they're sent once the player says yes, and dropped if they say no. The answer is kept on the device, so ask only while `Consent` is `Unknown`. `Denied` also makes each service forget what it kept of the player.

If no player of your game has to be asked, turn off **Wait for Consent**.

## Sessions

Analytics sends sessions by itself, so services can chart how long and how often people play. A session runs from the game's start to its end. On a phone, a session ends once the game has been [in the background](../graphics/display.md#in-the-background) for 20 seconds, and coming back starts another. A session the system ended without a word, or that a crash ended, is ended as the game starts again, at the time it was last seen playing.

Each player has a random id, made on the device as their consent is first given. It holds nothing personal and is forgotten if they refuse.

## Project settings

**Edit ▸ Project Settings ▸ Analytics** has:

| Property | Description |
| --- | --- |
| **Wait for Consent** | Send nothing until your code sets `Consent`. On by default. |
| **Send in Editor** | Send from Play in the editor too, to try a service. Off, the Console only shows each event. |

Each service's settings are a page under it, such as **Analytics ▸ GameAnalytics**.

## Build errors

| Code | Cause |
| --- | --- |
| `ABYSS080` | An event must be a `partial` struct or class, not generic or static, inside `partial` types. |
| `ABYSS081` | A service would refuse an event's or field's name: it must be at most 40 lowercase letters, digits and `_`, starting with a letter. |
| `ABYSS082` | A field holds something no service can be sent. Hold text, a number, a `bool` or an enum. |
| `ABYSS083` | An event has more than 25 fields. Send two events. |

## In the Scripting API

- [Analytics](../../api/abyss.analytics.analytics.md): sending events and the player's consent.
- [AnalyticsEventAttribute](../../api/abyss.analytics.analyticseventattribute.md): a type sent as an event.
- [AnalyticsSettings](../../api/abyss.analytics.analyticssettings.md): Project Settings ▸ Analytics.
- [IAnalyticsService](../../api/abyss.analytics.ianalyticsservice.md): what a service's package implements.

## See also

- [GameAnalytics](gameanalytics.md)
- [In the background](../graphics/display.md#in-the-background)
- [In-app purchases](../purchases/purchases.md)
