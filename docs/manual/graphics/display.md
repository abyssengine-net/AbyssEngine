# The window and display

A built game opens a window of its own. This page covers the window settings, how your code changes the display mode and frame rate while the game runs, and how the game quits.

## The window

Set up the window in **Edit ▸ Project Settings… ▸ Player**, under **Resolution**. These settings apply to Windows, Linux and macOS.

| Property | Description |
| --- | --- |
| **Fullscreen Mode** | **Windowed**, or **Borderless Fullscreen**, a borderless window the size of the screen. |
| **Default Window Size** | Width and height in pixels. |
| **Resizable Window** | Whether the player can resize the window. |

The window's title is the **Product Name** from the same page, and its icon is the **Default Icon** (see [Player settings](../getting-started/build.md#player-settings)).

A built game uses VSync by default. Start it with `--no-vsync` to draw as fast as it can, for measuring performance, or with `--pack` to play from another pack than the one beside the executable:

```shell
SpaceRace.exe --no-vsync
SpaceRace.exe --pack path/to/game.abypack
```

## The game as an application

`world.Application` describes the game and quits it:

| Member | Description |
| --- | --- |
| `Product`, `Company`, `Version` | Player's **Product Name** (or the project name), **Company Name** and **Version**. |
| `InEditor` | Whether the game is playing in the editor. |
| `Quit()` | Ends the game after this frame. In the editor, it stops Play. |
| `Quitting` | Whether something asked the game to quit, by `Quit` or the window's close button. |
| `CanQuit` | Whether `Quit` closes anything. False in a browser, where a game can't close its tab. |
| `IsWeb` | Whether the game plays in a browser. |
| `OpenLink(url)` | Opens an `https://` or `http://` address in the system's browser, or in a new browser tab. |

```csharp
bool showExit = world.Application.CanQuit;   // a menu leaves its Exit out in a browser
if (exitClicked)
{
    world.Application.Quit();
}
```

### How a game ends

After `Quit()` or the close button, each plugin's `Stopping` runs while the world still exists, so you can save there (see [Code that is not a system](../concepts/csharp.md#code-that-is-not-a-system)). Then the window closes.

## Display settings

`world.Display` holds what a settings screen changes. Each change applies from the next frame. In the editor, it keeps what you set without applying it. In a browser, `FrameRateCap` has no effect.

| Member | Description |
| --- | --- |
| `Mode` | `FullscreenMode.Windowed` or `FullscreenMode.Borderless`. |
| `VSync` | Whether each frame waits for the display to refresh. |
| `FrameRateCap` | The most frames a second, up to 1,000. 0 for no cap. Starts at 0 on a desktop and 60 on a phone. |
| `FrameRate` | Frames a second over the last half second, for a debug screen. |
| `RefreshRates` | The display's refresh rates, highest first. Empty where unknown. |
| `RefreshRate` | The display's current refresh rate, or 0 if unknown. |
| `Applies` | Whether changes take effect. False in the editor. |

```csharp
world.Display.Mode = fullscreen ? FullscreenMode.Borderless : FullscreenMode.Windowed;
world.Display.FrameRateCap = 144;
```

With VSync on, a cap above the display's rate has no effect. On a phone, a cap at one of its `RefreshRates` asks the display to refresh at that rate.

### Keep the player's choices

`world.Display` resets each time the game starts. Save the player's choices as [player preferences](../scripting/preferences.md) and apply them at start:

```csharp
[Preferences("video")]
public sealed partial class VideoSettings
{
    public bool Fullscreen;
    public int FrameRateCap;
}

// In your plugin's Started(World world):
VideoSettings video = world.Preferences.Load<VideoSettings>();
world.Display.Mode = video.Fullscreen ? FullscreenMode.Borderless : FullscreenMode.Windowed;
world.Display.FrameRateCap = video.FrameRateCap;
```

When the player changes a setting, set it on `world.Display` and call `world.Preferences.Save(video)`.

## See also

- [Build and run your game](../getting-started/build.md)
- [Player preferences](../scripting/preferences.md)
- [The Game view](../editor/game-view.md)
- Scripting API: [GameApplication](../../api/abyss.core.gameapplication.md), [GameDisplay](../../api/abyss.core.gamedisplay.md), [FullscreenMode](../../api/abyss.core.fullscreenmode.md), [PlayerSettings](../../api/abyss.core.playersettings.md), [Preferences](../../api/abyss.core.preferences.md)
