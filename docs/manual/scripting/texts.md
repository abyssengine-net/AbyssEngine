# Texts

A `SharedText` field holds a string of any length in a component or a list item, such as a sign's caption or a quest's description.

## Declaring a text field

Give a component a `SharedText` field:

```csharp
using Abyss.Core;

[AbyssComponent]
public partial struct Sign
{
    public float Size;
    public SharedText Caption;
}
```

A component is plain data, so it can't hold a C# `string`. A `SharedText` is an eight-byte handle to a string the engine keeps. A new component's text is empty. A [list](lists.md) item can hold one too.

For short text with a known maximum length, a `FixedText32` to `FixedText256` field keeps the bytes in the component itself. Use `SharedText` for text of any length, or text many entities share, since equal strings share one copy.

## Making and reading a text

`world.Text("Exit")` makes a text, and `world.TextOf(sign.Caption)` reads it. A system does the same through its context:

```csharp
public static partial class Labels
{
    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Label(ref Sign sign, in Health health, in SystemContext context)
    {
        sign.Caption = context.Text($"{health.Points} HP");
    }
}
```

Texts are immutable. To change what a component says, make a new text and assign it. Making a string that's already held returns the same handle, so a hundred signs saying `Exit` share one copy. Copying a component, in C# or with Duplicate, shares its text with the copy.

A system with `Parallel = true` can't make or read texts in its slices. The build reports `context.Text` and `context.TextOf` there (`ABYSS018`). Make the texts in a separate system that runs next.

`SharedText.Empty` is the empty string, and needs no making.

## How long a text lives

A text lives while a component or a list item holds it. Every so often, between frames, the engine frees the texts nothing holds. A text is kept through the frame it was made in, so one that a command gives to an entity in the same frame is held by then. In the editor, Play's snapshot and the undo history also hold texts.

A handle kept anywhere else, such as a class field, a static or a resource, doesn't hold its text. Once the text is freed, `world.TextOf` throws an `AbyssException` saying it's gone, and `world.TryTextOf` returns null. Keep the `string` there instead, and make the text when it goes into a component. The build reports a `SharedText` in a resource, an animation event, project settings, a data asset or a window's state (`ABYSS041`).

## In the editor and scenes

The Inspector shows a text as a text box, like a fixed text, with room for 16,384 bytes. What you type applies when you leave the box, as one change that Ctrl+Z undoes. With several entities selected, each gets the text.

A scene file writes a text as its string, and leaves out an empty one:

```json
"Sign": { "Size": 2, "Caption": "Mind the gap" }
```

A fixed text is written the same way. A list item writes its text under the item's index, such as `"[0].Said": "Hi"`. A prefab instance writes a text only where it differs from the prefab, and you revert or apply it in the Inspector like any field.

When you rebuild the game's code, a text field keeps its text by name. Changing a field from `FixedText64` to `SharedText` keeps its text, and changing it back keeps as much as fits. A component whose code is broken or gone keeps its texts until the code is back. Animation clips can't key a text, and conditions can't read one.

## In the Scripting API

- [SharedText](../../api/abyss.core.sharedtext.md): a text a component holds.
- [World](../../api/abyss.core.world.md): `Text`, `TextOf` and `TryTextOf`.
- [SystemContext](../../api/abyss.core.systemcontext.md): `Text` and `TextOf`, for a system.

## See also

- [Lists](lists.md)
- [C# in a game](../concepts/csharp.md)
- [The Inspector](../editor/inspector.md)
