# SettingsRules\<T\>

Class in `Abyss.Core`, from `Abyss.Core`.

Checks project settings that are a class past what their attributes ask: what depends on more than one member, or on the game. The editor runs it each time their file changes, and shows each problem it says beside its member; Play and Build wait until there are none. A game that is built does not run it.

```csharp
public abstract class SettingsRules<T> where T : class, ISettingsData, new()
```

## Remarks

It is found beside the settings it checks, in the same game or package, and made with a constructor that takes nothing.

## Type parameters

- `T`: The settings it checks.

## Methods

### Check

```csharp
public abstract void Check(T settings, SettingsProblems problems)
```

Says what is wrong with `settings` into `problems`: nothing where nothing is.

**Parameters**

- `settings`: The settings as their file says them, made for this check alone.
- `problems`: Where each problem is said, beside the member it is of.
