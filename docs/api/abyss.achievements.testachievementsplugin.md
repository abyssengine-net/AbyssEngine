# TestAchievementsPlugin

Class in `Abyss.Achievements`, from `Abyss.Achievements`.

The editor's Test Achievements, which keep the game's achievements as it plays there, and its window, Window \> Achievements \> Test Achievements: each achievement, unlocked or not, locked again to try it once more.

```csharp
public sealed class TestAchievementsPlugin : IPlugin
```

## Remarks

Built as the editor opens the game, and kept while it plays, so what it keeps, in the project's cache, outlives each Play.

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`
