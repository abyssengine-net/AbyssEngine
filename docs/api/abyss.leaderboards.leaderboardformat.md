# LeaderboardFormat

Enum in `Abyss.Leaderboards`, from `Abyss.Leaderboards`.

What a leaderboard's scores count, so a service shows them as such: a number, or a time.

```csharp
public enum LeaderboardFormat
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Number` | 0 | A number, such as points: 12500. |
| `Seconds` | 1 | A time in whole seconds: 83 is 1:23. |
| `Milliseconds` | 2 | A time in milliseconds: 83456 is 1:23.456. |
