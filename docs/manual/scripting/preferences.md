# Player preferences

`world.Preferences` keeps what belongs to the player, such as their settings, rebound keys and save files, in a folder the engine picks for each platform. Settings that are the same for every player are [project settings declared in code](../concepts/csharp.md#project-settings-declared-in-code).

## Where a player's data is kept

| Platform | Folder |
| --- | --- |
| Windows | `%LOCALAPPDATA%\Company\Product` |
| macOS | `~/Library/Application Support/Company/Product` |
| Linux | `$XDG_DATA_HOME/Company/Product`, or `~/.local/share/Company/Product` if `XDG_DATA_HOME` isn't set |
| Android | `Company/Product` in the app's internal storage, private to the game and removed on uninstall |
| iOS | `Library/Application Support/Company/Product` in the app's container, kept in device backups and removed with the app |
| Browser | The browser's storage for the game's page |
| The editor, or `dotnet run` from the game's folders | The project's `cache/preferences` |

`Company` and `Product` are the **Company Name** and **Product Name** in **Edit ▸ Project Settings ▸ Player** (see [Player settings](../getting-started/build.md#player-settings)). Without a Company Name there's no company folder, and without a Product Name the game's own name is used. Characters a folder name can't have become `_`. `world.Preferences.Folder` gives the folder's path.

## Settings as a class

Mark a `partial` class `[Preferences("name")]` to keep it as `name.json` in the player's folder. The build generates the code that saves and reads it, so you don't type any keys.

```csharp
[Preferences("graphics")]                       // kept as graphics.json
public sealed partial class GraphicsSettings
{
    public float Brightness = 1f;
    public Quality Quality = Quality.High;      // an enum, kept by its name
    public bool Vsync = true;

    [FormerlySerializedAs("vol")]
    public float Volume = 0.8f;                 // a file that still says vol is read here
}

public enum Quality { Low, Medium, High }
```

```csharp
GraphicsSettings graphics = world.Preferences.Load<GraphicsSettings>();   // as the class starts if never saved
graphics.Brightness = 1.2f;
world.Preferences.Save(graphics);

world.Preferences.Forget<GraphicsSettings>();   // deletes it: the next Load has the class's own values
```

The file is JSON, with each member under its name:

```json
{
  "abyssPreferences": 1,
  "Brightness": 1.2,
  "Quality": "High",
  "Vsync": true,
  "Volume": 0.8
}
```

### What a class can hold

Public fields, and public properties with a getter and a setter, are kept when they're one of these:

- a number (`sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong`, `float`, `double`), a `bool` or a `string`
- an enum, kept by its name
- a `Vector2`, `Vector3`, `Vector4` or `Quaternion`
- an array or a `List<T>` of these
- a class marked `[Preferences]` with no name, kept inside this one

```csharp
[Preferences("controls")]
public sealed partial class ControlsSettings
{
    public float LookSpeed = 1f;
    public bool InvertY;
    public List<string> RecentServers = [];
    public WindowPlace Window = new();
}

[Preferences]                                   // no name: kept inside another class
public sealed partial class WindowPlace
{
    public int X = 100;
    public int Y = 100;
}
```

The build reports what doesn't fit, at the declaration:

| Code | Cause |
| --- | --- |
| `ABYSS019` | Error: the engine can't create the class. It must be a `partial` class with a constructor that takes nothing, not abstract, static or generic, and inside `partial` types if it's nested. |
| `ABYSS020` | Warning: a public member's type can't be kept, so it's left out of the file. |
| `ABYSS021` | Error: the name can't be a player's file. |

A property with no setter is left out without a warning.

The name is a path under the player's folder, with parts joined by `/`, such as `[Preferences("profiles/main")]`. No part can be empty, `.` or `..`, end with a dot or a space, or contain a character a Windows file name can't have. These rules apply on every platform. The engine uses `input-bindings` itself.

### A file from an older version of the class

Files written before you changed the class still load:

- A member the file lacks, or holds as the wrong type, keeps the class's starting value.
- A member the file has and the class doesn't is ignored.
- A renamed member keeps its value if you add `[FormerlySerializedAs("Old")]` with its old name.
- A file that isn't JSON loads as the class's starting values, with a message in the Logs panel.

The file name stays the one in the attribute, even if you rename the class.

## One copy the game shares

`Load` returns a new copy each time. `world.Preferences.Use<T>()` returns the one copy the whole game shares, read from the file the first time you ask. Bind a settings screen to this copy, and each element saves it when the player lets go of it, such as releasing a slider.

```csharp
[Preferences("settings")]
public sealed partial class GameSettings
{
    public float Volume = 0.8f;
}

// The class of a settings screen's UI document, which has a slider called Volume.
partial class Settings
{
    partial void OnShown()
    {
        GameSettings settings = World.Preferences.Use<GameSettings>();
        Volume.Bind(() => settings.Volume, value => settings.Volume = value);
    }
}
```

`world.Preferences.SaveUsed()` saves each shared copy that differs from its file, and returns how many it saved. The game also saves them when it stops. A browser game doesn't stop when its page closes, so call `SaveUsed` after you change a shared copy from code. See [Settings kept between runs](../ui/binding.md#settings-kept-between-runs).

## Files of your own

For anything that isn't settings, such as a save game or a replay, name a file yourself:

```csharp
world.Preferences.Write("saves/slot1.bin", bytes);              // whole, or not at all
byte[]? saved = world.Preferences.Read("saves/slot1.bin");      // null where there is none

world.Preferences.WriteText("notes.txt", "Remember the blue door.");
string? notes = world.Preferences.ReadText("notes.txt");        // UTF-8

bool was = world.Preferences.Delete("saves/slot1.bin");         // whether there was one
```

Folders in the name are created as needed. Names follow the same rules as a class's.

## Keys the player rebinds

The engine keeps the player's rebound input actions as `input-bindings.json` in the same folder, and reads them back when the game starts. **Forget Players' Bindings**, at the top of **Edit ▸ Project Settings ▸ Input**, deletes what you rebound while testing in the editor. See [Rebinding](../input/actions.md#rebinding).

## Clear the player's data while you test

**Edit ▸ Player Data** clears what the game saved while you played it in the editor, so the next Play starts like a fresh install. Both clear commands ask first, and are grayed out while the game plays.

| Command | Description |
| --- | --- |
| **Clear Preferences** | Deletes the settings classes' files, the rebound keys and the language the player picked. Files of your own, such as saves, stay. |
| **Clear All** | Deletes everything in the folder, saves and downloaded add-ons included. |
| **Show Folder** | Opens the folder in your file manager. |

The built game's data on your computer is in another folder, so these commands don't touch it.

## Notes

- The editor keeps player data in the project's cache, so trying a Controls screen in the editor doesn't change what the built game has saved, yours included.
- A file is written as `name.writing`, then moved over the old one, so a game stopped mid-save keeps the old file.
- The calls run on the engine thread and use the disk right away. Make them when the player changes something, in a hook or a flow, rather than every frame.
- They throw an `AbyssException` when the platform has no folder or won't read or write the file, and an `ArgumentException` for a name with a null character. A file that isn't JSON doesn't throw. `Load` and `Use` return the class's starting values and log a message.

## In the Scripting API

- [Preferences](../../api/abyss.core.preferences.md): the player's folder, settings and files.
- [PreferencesAttribute](../../api/abyss.core.preferencesattribute.md): a class kept as a player's settings.
- [FormerlySerializedAsAttribute](../../api/abyss.core.formerlyserializedasattribute.md): a member's old name, read from older files.

## See also

- [UI from code](../ui/binding.md)
- [Input actions](../input/actions.md)
- [A game's start, flows and services](lifecycle.md)
