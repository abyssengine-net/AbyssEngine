# GameAnalytics

The **Analytics: GameAnalytics** package sends your game's [analytics](analytics.md) events to [GameAnalytics](https://gameanalytics.com), an analytics service made for games. It sends from every platform the engine builds for, with no code of its own: the same `Send` calls the editor's Console shows.

## Set it up

1. Add **Analytics: GameAnalytics** in the Package Manager. It adds Analytics too.
2. In GameAnalytics, add your game once for each platform you build for. Each has its own **Game Key** and **Secret Key**, in its settings there.
3. In **Edit ▸ Project Settings ▸ Analytics ▸ GameAnalytics**, add the keys of each platform under **Keys**.
4. Ask the player's [consent](analytics.md#the-players-consent), or turn off **Wait for Consent**.

To try it, turn on **Send in Editor** under **Analytics** and press Play: the game sends with the keys of the platform the editor runs on.

| Property | Description |
| --- | --- |
| **Platform** | Windows, macOS, Linux, Android, iOS or Web. |
| **Game Key** | The game's key in GameAnalytics, 32 letters and digits. |
| **Secret Key** | Its secret key, 40 letters and digits. It signs what the game sends. |

A platform with no keys sends nothing, and the log says so as the game starts.

## How events are sent

Each event is sent as GameAnalytics' own kind, so its dashboards chart it:

| Event | In GameAnalytics |
| --- | --- |
| `LevelStarted` | A progression event, **Start**. |
| `LevelCompleted` | A progression event, **Complete**, with the score and how many tries the player took. |
| `LevelFailed` | A progression event, **Fail**, with the score and the tries so far. |
| `CurrencyEarned` | A resource event, **Source**. |
| `CurrencySpent` | A resource event, **Sink**. |
| `Purchased` | A business event, with the price in cents, which GameAnalytics counts as revenue. |
| Your own | A design event, by the event's name. |

A design event's field named `value` that holds a number is the event's value, which GameAnalytics sums and averages. The other fields are its custom fields: a `bool` as `true` or `false`, and text cut to 256 characters.

A level's parts, such as `"World1:Level3"`, are GameAnalytics' progression steps, at most three. A level, category or item that has characters GameAnalytics doesn't take, such as `/`, has them sent as `_`, and is cut to 64. A currency earned or spent keeps only its letters.

Sessions are sent as GameAnalytics' session starts and session ends. With each event go the device's system and its version, its maker and model, and the game's **Version** from **Player** settings, so GameAnalytics can filter by them.

## Sending

The package keeps events in a file in the player's folder, so none are lost when the game quits or the device has no network. It sends what it keeps every 20 seconds, and at once as the game goes to the background or stops. As a computer game quits, it waits up to two seconds for the last of them to be sent; what's left is sent the next time the game runs.

Without the network, it tries again later, waiting longer each time, up to five minutes. It keeps at most 2000 events and lets the oldest go.

GameAnalytics checks each event. The log says once which events it refused and why, such as a currency that isn't a three-letter code. Keys GameAnalytics doesn't know are an error in the log, and nothing more is sent in that run.

## In the Scripting API

- [GameAnalyticsSettings](../../api/abyss.analytics.gameanalytics.gameanalyticssettings.md): Project Settings ▸ Analytics ▸ GameAnalytics.

## See also

- [Analytics](analytics.md)
- [Player settings](../getting-started/build.md#player-settings)
