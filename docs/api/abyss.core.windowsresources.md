# WindowsResources

Class in `Abyss.Core`, from `Abyss.Core`.

The resources a built game's Windows executable carries (version information and icon) as a compiled resource file, `.res`, which the linker takes like an object file.

```csharp
public static class WindowsResources
```

## Remarks

It is written here instead of by the resource compiler, whose input is a script language of its own. The file is a sequence of entries, each a header with its type, id and size followed by its bytes, all on four-byte boundaries; version information is a tree of blocks, each with its length, its value's length, a UTF-16 key and its value.

The icon is a PNG at every size, which icons may hold since Windows Vista: one image resource per size, plus the group naming them all as resource 1, which Explorer shows for the executable and the game's window uses ([`World.SetWindowIconFromExecutable`](abyss.core.world.md#setwindowiconfromexecutable)).

There is no manifest: a game shows no Windows dialogs, and winit sets its window's scale at runtime, so it would change nothing. A game that does show one (a crash box, as the editor does) needs a manifest entry here requesting version 6 of the common controls, as the editor's `app.manifest` does, or the box uses Windows' classic look.

## Methods

### Write

```csharp
public static void Write(string path, WindowsDetails details, IReadOnlyList<(int Size, byte[] Png)> icons)
```

Writes the resources: the version information, and the icon at the sizes given, the largest first.

**Parameters**

- `path`: The `.res` file, its whole path.
- `details`: What the executable says of itself.
- `icons`: The icon at each size, as a PNG; none for an executable with no icon of its own.

## Constants

### IconGroup

```csharp
public const int IconGroup = 1
```

The number the icon group is written as, which Explorer and the game's window read.
