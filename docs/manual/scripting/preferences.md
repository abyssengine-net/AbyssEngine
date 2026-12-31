# Player preferences

`world.Preferences` keeps what belongs to the player, such as their settings, rebound keys and save files, in a folder the engine picks for each platform. Settings that are the same for every player are [project settings declared in code](../concepts/csharp.md#project-settings-declared-in-code).

## Where a player's data is kept

| Platform | Folder |
| --- | --- |
| Windows | `%LOCALAPPDATA%\Company\Product` |
| macOS | `~/Library/Application Support/Company/Product` |
| Linux | `$XDG_DATA_HOME/Company/Product`, or `~/.local/share/Company/Product` without it |
| Android | `Company/Product` in the app's internal storage |
| iOS | `Library/Application Support/Company/Product` in the app's container |
| Browser | The browser's storage for the game's page |
| The editor | The project's `cache/preferences` |

`Company` and `Product` are the **Company Name** and **Product Name** in **Edit ▸ Project Settings ▸ Player** (see [Player settings](../getting-started/build.md#player-settings)). `world.Preferences.Folder` gives the folder's path.

## Settings as a class

Mark a `partial` class `[Preferences("name")]` to keep it as `name.json` in the player's folder. The build generates the code that saves and reads it.

```csharp
[Preferences("graphics")]                       // kept as graphics.json
public sealed partial class GraphicsSettings
{
    public float Brightness = 1f;
    public bool Vsync = true;

    [FormerlySerializedAs("vol")]
    public float Volume = 0.8f;                 // a file that still says vol is read here
}
```

```csharp
GraphicsSettings graphics = world.Preferences.Load<GraphicsSettings>();   // as the class starts if never saved
graphics.Brightness = 1.2f;
world.Preferences.Save(graphics);

world.Preferences.Forget<GraphicsSettings>();   // deletes the file
```

Public fields, and public properties with a getter and a setter, are kept when they're a number, a `bool`, a `string`, an enum, a `Vector2`, `Vector3`, `Vector4`, a `Quaternion`, an array or `List<T>` of these, or a class marked `[Preferences]` with no name. The build reports what doesn't fit:

| Code | Cause |
| --- | --- |
| `ABYSS019` | Error: the class must be `partial`, with a constructor that takes nothing, not abstract, static or generic, and inside `partial` types if it's nested. |
| `ABYSS020` | Warning: a public member's type can't be kept, so it's left out of the file. |
| `ABYSS021` | Error: the name can't be a player's file. |

The name is a path under the player's folder, such as `profiles/main`. On every platform, each part must be a valid Windows file name, and can't be `.` or `..`. The engine uses `input-bindings` and `language` itself, and keeps the packages' files in the `packages` folder.

A package's classes are kept apart from the game's, in a folder named by the package's id. Acme Inventory's `[Preferences("settings")]` is `packages/acme.inventory/settings.json`, and the game's own `[Preferences("settings")]` stays `settings.json`. See [The player's data](../packages/making.md#the-players-data).

A file from an older version of the class still loads. Members it lacks keep the class's starting values, members the class lacks are ignored, and `[FormerlySerializedAs("Old")]` finds a renamed member or enum value. An enum is kept by its value's name, and a value with no name by its number.

## Private settings

For a player's private settings, such as the account they signed in with and its session token, add `Protected = true`. The class is kept as `name.protected`, encrypted, and loads, saves and shares exactly like any other.

```csharp
[Preferences("auth", Protected = true)]         // kept as auth.protected
public sealed partial class AuthData
{
    public string Username { get; set; } = "";
    public string SessionToken { get; set; } = "";
}
```

The key it's encrypted with is made the first time one is saved, and the platform keeps it, so only the player's own account on their device can read the file:

| Platform | Where the key is kept |
| --- | --- |
| Windows | Wrapped by DPAPI, which only the same Windows user on the same computer can unwrap |
| macOS | The Keychain, on this Mac only, when the game is signed with your team (see [Before you build](../getting-started/build.md#before-you-build)); otherwise the player's folder, with no extra protection |
| iOS | The Keychain, on this device only |
| Android | Wrapped by a key in Android's keystore, which never leaves the phone |
| Linux | The player's folder, readable by the player's account alone |
| The browser | The browser's storage, encrypted with a key the page can use but can't read, so storage copied out of the browser opens nowhere else. A page served over plain HTTP keeps it as it is |
| The editor | The project's `cache/preferences`, so testing never touches your own Keychain |

`world.Preferences.IsProtected` says whether the platform keeps the key, so a game can choose not to keep a sign-in where it doesn't. It's false in the browser too: a script on the game's page could still use the page's key. A protected file that was changed, or copied from another device, loads as the class starts. Don't put your server's own keys here: anything a game ships with can be taken out of it.

## One copy the game shares

`Load` returns a new copy each time, and `world.Preferences.Use<T>()` the one copy the whole game shares. Bind a settings screen to it, and each element saves it when the player lets go of it.

```csharp
// In a UI document's class, with a slider called Volume:
GameSettings settings = World.Preferences.Use<GameSettings>();
Volume.Bind(() => settings.Volume, value => settings.Volume = value);
```

The game saves the shared copies when it stops. A browser game doesn't stop when its page closes, so call `world.Preferences.SaveUsed()` after you change a shared copy from code. See [Settings kept between runs](../ui/binding.md#settings-kept-between-runs).

## Files of your own

For anything that isn't settings, such as a save game or a replay, name a file yourself:

```csharp
world.Preferences.Write("saves/slot1.bin", bytes);              // whole, or not at all
byte[]? saved = world.Preferences.Read("saves/slot1.bin");      // null where there is none
bool was = world.Preferences.Delete("saves/slot1.bin");
```

`WriteText` and `ReadText` do the same with UTF-8 text. Folders in the name are created as needed, and names follow the same rules as a class's.

These calls use the disk on the engine thread, so make them when the player changes something rather than every frame. They throw an `AbyssException` when the platform won't read or write the file.

## Keys the player rebinds

The engine keeps the player's rebound input actions as `input-bindings.json` in the same folder. **Forget Players' Bindings**, in **Edit ▸ Project Settings ▸ Input**, deletes what you rebound while testing. See [Rebinding](../input/actions.md#rebinding).

## Clear the player's data while you test

**Edit ▸ Player Data** clears what the game saved while you played it in the editor. It doesn't touch the built game's data.

| Command | Description |
| --- | --- |
| **Clear Preferences** | Deletes the settings files, protected ones included, the rebound keys and the language the player picked. Saves stay. |
| **Clear All** | Deletes everything in the folder, saves and downloaded add-ons included. |
| **Show Folder** | Opens the folder in your file manager. |

## In the Scripting API

- [Preferences](../../api/abyss.core.preferences.md): the player's folder, settings and files.
- [PreferencesAttribute](../../api/abyss.core.preferencesattribute.md): a class kept as a player's settings.
- [FormerlySerializedAsAttribute](../../api/abyss.core.formerlyserializedasattribute.md): a member's old name, read from older files.

## See also

- [UI from code](../ui/binding.md)
- [Input actions](../input/actions.md)
- [A game's start, flows and services](lifecycle.md)
