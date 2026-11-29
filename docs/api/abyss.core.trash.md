# Trash

Class in `Abyss.Core`, from `Abyss.Core`.

The system's trash: the Recycle Bin on Windows, the Trash elsewhere. What the editor deletes goes there instead of being deleted permanently.

```csharp
public static class Trash
```

## Remarks

It is the engine's, since .NET has none (a file is either deleted or not). The engine asks the system as its own file manager does, so the file can be restored from there; see `abyss_core::recycle` for each platform. It waits for the system, which takes a while for a folder of thousands of files, on a thread the engine starts for the call, and the caller waits too.

## Properties

### Name

```csharp
public static string Name { get; }
```

What the platform calls its trash, as its file manager shows it.

## Methods

### Put

```csharp
public static void Put(string path)
```

Moves a file or a folder, and everything in it, to the platform's trash.

**Parameters**

- `path`: A whole path; a relative one is refused rather than guessed at.

**Exceptions**

- `IOException`: Nothing is there, or the platform refused - a file another program has open, a drive with no trash whose warning was answered no. Nothing was deleted, and the message says why.
- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).
