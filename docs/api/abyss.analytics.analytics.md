# Analytics

Class in `Abyss.Analytics`, from `Abyss.Analytics`.

The game's analytics: the events it sends to the analytics services its packages add, such as GameAnalytics, and the player's consent. `world.Services.Get<Analytics>()`.

```csharp
public sealed class Analytics
```

## Remarks

An event is a type marked [`AnalyticsEventAttribute`](abyss.analytics.analyticseventattribute.md), sent with [`Analytics.Send`](abyss.analytics.analytics.md#sendt), which never waits and never throws; the services send it on their own threads, and keep what they could not send until the game runs again.

A session is sent from the game's start to its end, or to its going to the background for 20 seconds on a phone: coming back later starts another. One the system ended without a word, or a crash, is ended as the game starts again, as it was last seen playing.

With Project Settings \> Analytics \> Wait for Consent on, as it is by default, nothing leaves the device until the game sets [`Analytics.Consent`](abyss.analytics.analytics.md#consent) from the player's answer: the events wait in memory, and are sent once the player says yes, or dropped if they say no. Their answer is kept on the device, so the game asks only once.

In Play in the editor, each event is shown in the Console with its fields and sent nowhere, unless Project Settings says to send from the editor too. [`Analytics.Send`](abyss.analytics.analytics.md#sendt) may be called from any thread.

## Properties

### Consent

```csharp
public AnalyticsConsent Consent { get; set; }
```

The player's answer to whether the game may send analytics: set it from the game's own question, once they answer. Kept on the device, so it is the player's answer from then on, as the game starts again too. [`AnalyticsConsent.Denied`](abyss.analytics.analyticsconsent.md) forgets what was kept of them.

### Services

```csharp
public IReadOnlyList<string> Services { get; }
```

The names of the services the game's events go to from where it runs, as they were when the game started: `GameAnalytics`.

## Methods

### Send\<T\>

```csharp
public void Send<T>(T sent) where T : IAnalyticsEvent
```

Sends `sent`, an event of a type marked [`AnalyticsEventAttribute`](abyss.analytics.analyticseventattribute.md), to every service, in the session going: now, or once the player's consent allows. Never waits, and never throws.

**Type parameters**

- `T`: The event's type.

**Parameters**

- `sent`: The event.

### AddService

```csharp
public void AddService(IAnalyticsService service)
```

Adds a service the game's events are sent to: what a service's package does as its plugin builds, after Analytics' own, before the game starts.

**Parameters**

- `service`: The service.

**Exceptions**

- `InvalidOperationException`: The game has started, or a service of that name is added.
