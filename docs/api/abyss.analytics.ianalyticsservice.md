# IAnalyticsService

Interface in `Abyss.Analytics`, from `Abyss.Analytics`.

An analytics service the game's events are sent to, such as GameAnalytics: what a service's package gives [`Analytics.AddService`](abyss.analytics.analytics.md#addservice) as its plugin builds.

```csharp
public interface IAnalyticsService
```

## Remarks

Analytics decides what is sent, and when: nothing before the player's consent allows it, nothing from Play in the editor unless Project Settings says so, and a session from the game's start to its end, or until it has been in the background for 20 seconds. A service only sends.

Its members are called one at a time, mostly on the engine thread, and none may wait: a service keeps what it is given and sends it on threads of its own, keeping what it could not send for the next time the game runs.

## Properties

### Name

```csharp
string Name { get; }
```

What it is called, in the log: `GameAnalytics`.

### RunsHere

```csharp
bool RunsHere { get; }
```

Whether it sends from where the game runs: false where it has no way to, or is not set up for this platform.

## Methods

### SessionStarted

```csharp
void SessionStarted(AnalyticsSession session)
```

A session started: the first thing a service is told, once the player's consent allows sending, and again each time the game comes back from a long time in the background.

**Parameters**

- `session`: The session.

### SessionEnded

```csharp
void SessionEnded(AnalyticsSession session, TimeSpan length, DateTimeOffset ended)
```

A session ended: as the game stops, after a long time in the background, or as the game starts again after it was ended without a word - the system stopped it, or it crashed - with the last time it was seen playing. A service may be told of a session it was never told started.

**Parameters**

- `session`: The session.
- `length`: How long the game was played in it, time in the background left out.
- `ended`: When it ended.

### Record

```csharp
void Record(AnalyticsRecord sent)
```

An event the game sent, in the session it was sent in.

**Parameters**

- `sent`: The event.

### Flush

```csharp
void Flush()
```

Sends what it keeps now, without waiting: the game is going to the background, or stopping.

### Forget

```csharp
void Forget()
```

Forgets the player: what it keeps unsent, and anything of its own it knows them by. The player refused their consent; nothing more is sent unless it is given again.
