# GameCursor

Class in `Abyss.Core`, from `Abyss.Core`.

The cursor as a game asks for it: [`GameCursor.Lock`](abyss.core.gamecursor.md#lock) holds it still for a camera turned by the mouse - whose motion still arrives - and [`GameCursor.Hide`](abyss.core.gamecursor.md#hide) hides it.

```csharp
public sealed class GameCursor
```

## Remarks

A game on its own holds it inside its window, while that window is in front. In the editor it is held in the Game panel while the panel has focus; Escape lets it go there, and a click into the panel takes it again. Play starts with it free and shown.

## Properties

### IsLocked

```csharp
public bool IsLocked { get; }
```

Whether the game has asked for it held.

### IsHidden

```csharp
public bool IsHidden { get; }
```

Whether the game has asked for it hidden.

## Methods

### Lock

```csharp
public void Lock()
```

Holds it where it is, from the next frame.

### Unlock

```csharp
public void Unlock()
```

Lets it go.

### Hide

```csharp
public void Hide()
```

Hides it over the game, from the next frame.

### Show

```csharp
public void Show()
```

Shows it again.
