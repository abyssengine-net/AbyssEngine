# SettingsProblems

Class in `Abyss.Core`, from `Abyss.Core`.

What [`SettingsRules<T>`](abyss.core.settingsrules-1.md) says is wrong, each problem beside the member it is of.

```csharp
public sealed class SettingsProblems
```

## Methods

### Add

```csharp
public void Add(string message)
```

A problem with the settings as a whole, said at the top of their page.

**Parameters**

- `message`

### Add

```csharp
public void Add(object holder, string member, string message)
```

A problem with one member: of the settings themselves, or of a class they hold, an item of a list among them.

**Parameters**

- `holder`: The settings, or the class held, whose member it is.
- `member`: The member's name: `nameof(ShopItem.Price)`.
- `message`: What is wrong.
