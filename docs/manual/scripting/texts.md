# Texts

A `SharedText` field holds a string of any length in a component or a list item, such as a sign's caption or a quest's description.

## Declaring a text field

Give a component a `SharedText` field:

```csharp
[AbyssComponent]
public partial struct Sign
{
    public float Size;
    public SharedText Caption;
}
```

A component can't hold a C# `string`. A `SharedText` is a handle to a string the engine keeps, and a new component's text is empty. A [list](lists.md) item can hold one too. For short text with a known maximum length, a `FixedText32` to `FixedText256` field keeps the bytes in the component itself.

## Making and reading a text

`world.Text("Exit")` makes a text, and `world.TextOf(sign.Caption)` reads it. A system does the same through its context:

```csharp
[AbyssSystem]
[MethodImpl(MethodImplOptions.AggressiveInlining)]
private static void Label(ref Sign sign, in Health health, in SystemContext context)
{
    sign.Caption = context.Text($"{health.Points} HP");
}
```

Texts are immutable. To change what a component says, make a new text and assign it. Equal strings share one copy, so a hundred signs saying `Exit` hold one text. `SharedText.Empty` is the empty string.

An interpolated string such as `$"{health.Points} HP"` is written straight into the text, so making one every frame makes no garbage.

A system with `Parallel = true` can't make or read texts in its slices, and the build reports `context.Text` and `context.TextOf` there (`ABYSS018`). Make the texts in a separate system that runs next.

## How long a text lives

A text lives while a component or a list item holds it, and through the frame it was made in. The engine frees the rest between frames.

A handle kept anywhere else, such as a class field, a static or a resource, doesn't hold its text. Once the text is freed, `world.TextOf` throws an `AbyssException`, and `world.TryTextOf` returns null. Keep the `string` there instead, and make the text when it goes into a component. The build reports a `SharedText` in a resource, an animation event, project settings, a data asset or a window's state (`ABYSS041`).

## In the editor and scenes

The Inspector shows a text as a text box, with room for 16,384 bytes. A scene file writes a text as its string, and leaves out an empty one:

```json
"Sign": { "Size": 2, "Caption": "Mind the gap" }
```

When you rebuild the game's code, a text field keeps its text by name. Changing a field from `FixedText64` to `SharedText` keeps its text, and changing it back keeps as much as fits. Animation clips can't key a text, and conditions can't read one.

## In the Scripting API

- [SharedText](../../api/abyss.core.sharedtext.md): a text a component holds.
- [World](../../api/abyss.core.world.md): `Text`, `TextOf` and `TryTextOf`.
- [SystemContext](../../api/abyss.core.systemcontext.md): `Text` and `TextOf`, for a system.

## See also

- [Lists](lists.md)
- [C# in a game](../concepts/csharp.md)
- [The Inspector](../editor/inspector.md)
