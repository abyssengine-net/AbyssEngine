# The window and display

A built game opens a window of its own. This page covers the window settings, how your code changes the display mode and frame rate while the game runs, and how the game quits.

## The window

Set up the window in **Edit ▸ Project Settings… ▸ Player**, under **Resolution**. These settings apply to Windows, Linux and macOS.

| Property | Description |
| --- | --- |
| **Fullscreen Mode** | **Windowed**, with the system's frame, or **Borderless Fullscreen**, a borderless window the size of the screen. |
| **Default Window Size** | Width and height in pixels. Starts at 1280 × 720. Grayed when borderless. |
| **Resizable Window** | Whether the player can resize the window. On by default. Grayed when borderless. |

The window's title is the **Product Name** from the same page, or your project name if that's empty. Its icon is the **Default Icon**. On macOS the icon shows in the Dock. See [Player settings](../getting-started/build.md#player-settings).

The settings are saved in `settings/player.json`, under `window`:

```json
{
  "abyssPlayer": 1,
  "product": "Orbit",
  "window": {
    "fullscreen": "windowed",
    "width": 1280,
    "height": 720,
    "resizable": true
  }
}
```

A built game uses VSync by default. Start it with `--no-vsync` to draw as fast as it can, for measuring performance. Use `--pack` with a path to play from another pack than the one beside the executable:

```shell
SpaceRace.exe --no-vsync
SpaceRace.exe --pack path/to/game.abypack
```

## The game as an application

`world.Application` describes the game and quits it:

| Member | Description |
| --- | --- |
| `Product` | The game's name: Player's **Product Name**, or the project name if that's empty. |
| `Company` | Player's **Company Name**, or empty. |
| `Version` | Player's **Version**, as `major.minor.patch`. |
| `InEditor` | Whether the game is playing in the editor. |
| `Quit()` | Ends the game after this frame. |
| `Quitting` | Whether something asked the game to quit, by `Quit` or the window's close button. |
| `CanQuit` | Whether `Quit` closes anything. False in a browser, where a game can't close its tab. |
| `IsWeb` | Whether the game plays in a browser. |
| `OpenLink(url)` | Opens an `https://` or `http://` address in the system's browser, or in a new browser tab. |

```csharp
string title = $"{world.Application.Product} {world.Application.Version}";   // "Space Race 1.2.0"

bool showExit = world.Application.CanQuit;   // a menu leaves its Exit out in a browser
if (exitClicked)                             // your menu's Exit button
{
    world.Application.Quit();
}
```

`OpenLink` refuses anything that isn't a web address, including a link with a space in it. In a browser, the page opens at the player's next click or key press.

### How a game ends

After `Quit()`, each plugin's `Stopping` runs while the world still exists, so you can save there. Then the window closes. The close button, and Alt+F4 on Windows, do the same. In the editor, `Quit()` stops Play. See [Code that is not a system](../concepts/csharp.md#code-that-is-not-a-system).

## Display settings

`world.Display` holds what a settings screen changes. Each change applies from the next frame:

| Member | Description |
| --- | --- |
| `Mode` | `FullscreenMode.Windowed` or `FullscreenMode.Borderless`. Starts as Player's **Fullscreen Mode**. |
| `VSync` | Whether each frame waits for the display to refresh. On by default. |
| `FrameRateCap` | The most frames a second, up to 1,000. 0 for no cap. Starts at 0 on a desktop and 60 on a phone (`GameDisplay.PhoneFrameRateCap`). |
| `FrameRate` | Frames a second over the last half second, for a debug screen. |
| `RefreshRates` | The display's refresh rates at its current resolution, highest first. Empty where unknown, as in a browser. |
| `RefreshRate` | The display's current refresh rate, or 0 if unknown. |
| `Applies` | Whether changes take effect. True in a built game, false in the editor. |

```csharp
world.Display.Mode = fullscreen ? FullscreenMode.Borderless : FullscreenMode.Windowed;
world.Display.VSync = vsync;
world.Display.FrameRateCap = 144;
string fps = $"{world.Display.FrameRate:F0} fps";   // for a debug screen
```

With VSync on, a cap above the display's rate has no effect. A late frame isn't made up for, so a stall isn't followed by a burst of frames. An unknown mode, or a cap below 0 or above 1,000, throws an `ArgumentOutOfRangeException`.

A settings screen can offer the display's rates, and 30:

```csharp
int[] caps = [.. world.Display.RefreshRates.Select(rate => (int)MathF.Round(rate)).Append(30).Distinct()];
FrameRateMenu.SetOptions(caps.Select(cap => $"{cap} fps"));
FrameRateMenu.Bind(
    () => Math.Max(Array.IndexOf(caps, world.Display.FrameRateCap), 0),
    picked => world.Display.FrameRateCap = caps[picked]);
```

### On a phone

A phone's display can refresh at several rates, such as 60 and 120. Its `RefreshRates` always include 60. A cap at one of those rates asks the display to refresh at that rate, so frames show evenly. Any other cap asks for the lowest rate it divides, such as 60 for a cap of 30. A cap of 0 leaves the rate to the phone.

A game on a phone starts capped at 60, which keeps frames steady and the phone cooler. At 90 or 120, a phone soon lowers its GPU clock and drops frames. To let players pick a faster rate, offer the phone's `RefreshRates`. A desktop display's rate isn't changed.

### Keep the player's choices

`world.Display` resets each time the game starts. To keep the player's choices, save them as [player preferences](../scripting/preferences.md) and apply them at start:

```csharp
[Preferences("video")]
public sealed partial class VideoSettings
{
    public bool Fullscreen;
    public bool VSync = true;
    public int FrameRateCap;
}

public sealed class VideoPlugin : IPlugin
{
    public void Build(Schedule schedule)
    {
    }

    public void Started(World world)
    {
        VideoSettings video = world.Preferences.Load<VideoSettings>();
        world.Display.Mode = video.Fullscreen ? FullscreenMode.Borderless : FullscreenMode.Windowed;
        world.Display.VSync = video.VSync;
        world.Display.FrameRateCap = video.FrameRateCap;
    }
}
```

When the player changes a setting, set it on `world.Display` and call `world.Preferences.Save(video)`.

## In the editor

In Play, the game draws in the **Game** panel, whose window and frame rate belong to the editor. `world.Display` keeps and returns what you set but doesn't apply it, and `Applies` is false. `FrameRate` still counts. To see the game at a screen or phone size, pick a size in the Game panel (see [The Game view](../editor/game-view.md)).

## In a browser

In a web build, `FrameRateCap` has no effect, since the browser decides how often to draw, and `CanQuit` is false. See [Build for the web](../getting-started/build.md#build-for-the-web) and [JavaScript](../web/javascript.md).

## Notes

- On Windows, a game keeps running while you drag its window by the title bar. It draws again when you let go.

## See also

- [Build and run your game](../getting-started/build.md)
- [Player preferences](../scripting/preferences.md)
- [The Game view](../editor/game-view.md)
- Scripting API: [GameApplication](../../api/abyss.core.gameapplication.md), [GameDisplay](../../api/abyss.core.gamedisplay.md), [FullscreenMode](../../api/abyss.core.fullscreenmode.md), [PlayerSettings](../../api/abyss.core.playersettings.md), [Preferences](../../api/abyss.core.preferences.md)
