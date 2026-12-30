# The window and display

A built game opens a window of its own. This page covers the window settings, how your code changes the display mode and frame rate while the game runs, and how the game quits.

## The window

Set up the window in **Edit ▸ Project Settings… ▸ Player**, under **Resolution**. These settings apply to Windows, Linux and macOS.

| Property | Description |
| --- | --- |
| **Fullscreen Mode** | **Windowed**; **Borderless Fullscreen**, a borderless window the size of the screen; or **Exclusive Fullscreen**, the screen alone at its resolution. |
| **Default Window Size** | Width and height in pixels. |
| **Resizable Window** | Whether the player can resize the window. |

The window's title is the **Product Name** from the same page, and its icon is the **Default Icon** (see [Player settings](../getting-started/build.md#player-settings)).

A built game uses VSync by default. Start it with `--no-vsync` to draw as fast as it can, for measuring performance, or with `--pack` to play from another pack than the one beside the executable:

```shell
SpaceRace.exe --no-vsync
SpaceRace.exe --pack path/to/game.abypack
```

### Without a window

On Windows, Linux and macOS, start a built game with `--headless` to play it with no window, renderer or sound. That's how a dedicated server runs, and how a test runs the game on a machine with no screen or GPU:

```shell
./SpaceRace --headless
```

Its frames are capped at its fixed rate (**Edit ▸ Project Settings… ▸ Time**), and its log goes to the terminal's standard error, so `./SpaceRace --headless 2> server.log` keeps it in a file. `world.Application.IsHeadless` is true, so the game can skip what only a player would see.

## The game as an application

`world.Application` describes the game and quits it:

| Member | Description |
| --- | --- |
| `Product`, `Company`, `Version` | Player's **Product Name** (or the project name), **Company Name** and **Version**. |
| `InEditor` | Whether the game is playing in the editor. |
| `IsHeadless` | Whether the game plays with no window, renderer or sound: started with `--headless`. |
| `Quit()` | Ends the game after this frame. In the editor, it stops Play. |
| `Quitting` | Whether something asked the game to quit: `Quit`, the window's close button, or a graphics error the game can't go on after. |
| `HoldQuit` | Whether closing the window asks the game first instead of quitting. False when the game starts. |
| `QuitAsked` | Whether the player asked to quit while `HoldQuit` was on, and the game hasn't answered yet. |
| `AskToQuit()` | Asks to quit as the close button does: sets `QuitAsked` while `HoldQuit` is on, and otherwise quits. |
| `KeepPlaying()` | Answers `QuitAsked` with no. |
| `InBackground` | Whether the game is in the background on a phone. See [In the background](#in-the-background). |
| `InBackgroundChanged` | Raised as the game goes to the background and as it comes back. |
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

After `Quit()` or the close button, each plugin's `Stopping` runs while the world still exists, so you can save there (see [Code that is not a system](../concepts/csharp.md#code-that-is-not-a-system)). Then the window closes. A graphics error the game can't go on after ends it the same way, so what `Stopping` saves is kept (see [Crashes in a built game](../editor/logs-and-crash-reports.md#crashes-in-a-built-game)).

On a Mac, Quit in the game's menu, Cmd+Q, the Dock's **Quit** and logging out end the game the same way, `Stopping` first.

On Windows, Linux and macOS, Ctrl+C in the terminal the game was started from, and the system asking it to stop (`SIGTERM`, which `docker stop` sends), ask the game to quit as the close button does. The log says so. A second Ctrl+C ends the game at once.

### Asking before the game ends

To ask "Save before quitting?", turn on `HoldQuit` while there's progress to lose. Closing the window, Alt+F4, and Cmd+Q or the Dock's **Quit** on a Mac then don't end the game. They set `QuitAsked`, and the game shows its own question and answers it:

```csharp
world.Application.HoldQuit = true;   // after the player changes something; false once it's saved

schedule.AddFlow("Ask before quitting", async flow =>
{
    while (true)
    {
        await flow.Until(() => flow.World.Application.QuitAsked);
        // Show the question, and wait for its answer.
        if (stay)
        {
            flow.World.Application.KeepPlaying();
        }
        else
        {
            flow.World.Application.Quit();   // Stopping still runs, and can save
        }
    }
});
```

Call `AskToQuit()` from the game's own Exit button so it asks too. That's also how you try the question in the editor, whose **Stop** never asks. On a Mac, while `HoldQuit` is on, logging out is canceled when the game asks.

In a browser, a page can't ask in its own words. While `HoldQuit` is on, the browser asks its own "Leave site?" before the tab is closed or reloaded.

### In the background

On a phone, the game goes to the background when the player switches to another app or turns off the screen. The system may then stop it without a word, so a phone game rarely quits the way a computer game does. `InBackgroundChanged` is raised as the game goes and as it comes back, and `InBackground` says which. Going, the game has one more frame: save there.

```csharp
world.Application.InBackgroundChanged += () =>
{
    if (world.Application.InBackground)
    {
        world.Preferences.Save(progress);
    }
};
```

On a computer, a game plays on behind other windows, and in a browser a hidden tab gets no frames, so `InBackground` stays false there.

## Display settings

`world.Display` holds what a settings screen changes. Each change applies from the next frame. In the editor, it keeps what you set without applying it. In a browser, `FrameRateCap` has no effect.

| Member | Description |
| --- | --- |
| `Mode` | `FullscreenMode.Windowed`, `Borderless` or `Exclusive`. On a phone and in a browser, `Exclusive` is the same as `Borderless`. |
| `WindowSize` | The window's size while `Windowed`, in logical pixels. `null` keeps the size it has. |
| `Resolution` | The screen's resolution and refresh rate while `Exclusive`, one of `Resolutions`. `null` for the desktop's. A refresh rate of 0 takes the fastest at that size. |
| `Resolutions` | The resolutions the screen can show, largest first, the fastest refresh first at each size. Empty on a phone and in a browser. |
| `Screens` | The screens the game can be shown on, the primary first, then left to right. Each has a `Name`, `Width`, `Height`, `RefreshRate` and `IsPrimary`. Empty on a phone and in a browser. |
| `Screen` | The screen the game is on, as an index into `Screens`. Setting it moves the game there: fullscreen across that screen, or the window to its middle. `Resolutions` and `RefreshRates` then list that screen's. |
| `VSync` | Whether each frame waits for the display to refresh. |
| `FrameRateCap` | The most frames a second, up to 1,000. 0 for no cap. Starts at 0 on a desktop and 60 on a phone. |
| `FrameRate` | Frames a second over the last half second, for a debug screen. |
| `RefreshRates` | The display's refresh rates, highest first. Empty where unknown. |
| `RefreshRate` | The display's current refresh rate, or 0 if unknown. |
| `Applies` | Whether changes take effect. False in the editor. |

```csharp
world.Display.Mode = fullscreen ? FullscreenMode.Borderless : FullscreenMode.Windowed;
world.Display.WindowSize = new WindowSize(1280, 720);
world.Display.FrameRateCap = 144;
```

A settings screen offers `Screens`, and `Resolutions` for exclusive fullscreen:

```csharp
int screens = world.Display.Screens.Count;
string[] displays = Enumerable.Range(1, screens).Select(n => $"Display {n}").ToArray();
IReadOnlyList<Resolution> resolutions = world.Display.Resolutions;
string[] names = resolutions.Select(r => $"{r.Width} × {r.Height} at {r.RefreshRate:0.##} Hz").ToArray();

// When the player picks:
world.Display.Screen = pickedDisplay;
world.Display.Resolution = world.Display.Resolutions[pickedResolution];
world.Display.Mode = FullscreenMode.Exclusive;
```

A screen's `Name` is the platform's: on Windows it's `\\.\DISPLAY1`, so menus usually number the screens instead. A screen or resolution that isn't there throws `AbyssException`, and the display stays as it was. Check a saved screen against `Screens.Count` before you set it, as a monitor may have been unplugged.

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
- Scripting API: [GameApplication](../../api/abyss.core.gameapplication.md), [GameDisplay](../../api/abyss.core.gamedisplay.md), [FullscreenMode](../../api/abyss.core.fullscreenmode.md), [WindowSize](../../api/abyss.core.windowsize.md), [Resolution](../../api/abyss.core.resolution.md), [Screen](../../api/abyss.core.screen.md), [PlayerSettings](../../api/abyss.core.playersettings.md), [Preferences](../../api/abyss.core.preferences.md)
