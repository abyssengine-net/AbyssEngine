# Analytics

Game analytics for AbyssEngine games: what players do, sent to the analytics services the game's
packages add, such as GameAnalytics, with the same code whichever receive it.

An event is a record of the game's own, marked `[AnalyticsEvent]` and sent with `Send`:

```csharp
[AnalyticsEvent]
public readonly partial record struct BossDefeated(string Boss, float Seconds, bool Flawless);

world.Services.Get<Analytics>().Send(new BossDefeated("Wyrm", 74.5f, Flawless: false));
```

It is sent as `boss_defeated`, with each field named the same way. A field the services can't take,
or a name they would refuse, fails the build. The package also has the events most games send, which
services chart on their own: levels started, completed and failed, a currency earned and spent, and
purchases with real money.

Sessions are sent by themselves: from the game's start to its end, or until a phone has had it in the
background for 20 seconds. Nothing leaves the device until the game sets the player's consent, unless
Project Settings > Analytics says the game need not ask. In Play in the editor, each event is shown in
the Console and sent nowhere.

A service's package implements `IAnalyticsService` and gives it to `Analytics.AddService` as its
plugin builds.

© Null Software LLC, 2026. MIT OR Apache-2.0.
