# InputComposition

Record struct in `Abyss.Core`, from `Abyss.Core`.

What an input method is composing in a window and has not typed yet, as [`World.CompositionOf`](abyss.core.world.md#compositionof) says it.

```csharp
public readonly record struct InputComposition
```

## Remarks

Japanese's kana before they are made kanji, a Korean syllable before it is finished: shown at the caret by whoever draws the text field, and typed once the method commits it.

## Constructors

### InputComposition

```csharp
public InputComposition(string Text, int CaretStart, int CaretEnd)
```

What an input method is composing in a window and has not typed yet, as [`World.CompositionOf`](abyss.core.world.md#compositionof) says it.

**Parameters**

- `Text`: What it is so far, never empty.
- `CaretStart`: Where in `Text` the method's caret or selection starts, in UTF-16 units; -1 where it shows none.
- `CaretEnd`: Where it ends: `CaretStart` again for a caret; -1 where it shows none.

Japanese's kana before they are made kanji, a Korean syllable before it is finished: shown at the caret by whoever draws the text field, and typed once the method commits it.

## Properties

### Text

```csharp
public string Text { get; init; }
```

What it is so far, never empty.

### CaretStart

```csharp
public int CaretStart { get; init; }
```

Where in `Text` the method's caret or selection starts, in UTF-16 units; -1 where it shows none.

### CaretEnd

```csharp
public int CaretEnd { get; init; }
```

Where it ends: `CaretStart` again for a caret; -1 where it shows none.
