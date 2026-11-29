# SystemClipboard

Class in `Abyss.Core`, from `Abyss.Core`.

The system clipboard, as text: what the editor or a game copies goes there for any program to paste, and what other programs copied comes from there.

```csharp
public static class SystemClipboard
```

## Remarks

It is the engine's, through Bevy's clipboard crate, since .NET has none except Windows Forms' and WPF's on Windows; see `abyss_core::clipboard` for each platform. It is released automatically when the program ends: on X11 copied data stays with the program and reaches the desktop's clipboard manager only when the program releases it, so otherwise the last copy would be lost.

## Properties

### Text

```csharp
public static string? Text { get; set; }
```

The text on the clipboard, or null when it holds none: nothing, or something that is not text, as an image is. Set, it takes the place of whatever was there.

**Exceptions**

- `IOException`: The platform would not let the clipboard be read or written - another program has it open, or there is no clipboard to reach, as with no X server - and the message says what it said. A text that was not written leaves what was there.
- `ArgumentNullException`: Set to null, which is not a text.
