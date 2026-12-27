# GameApplication

Class in `Abyss.Core`, from `Abyss.Core`.

The game as an application: its name, maker and version from its Player settings, and the build profile it was built with; whether it is running in the editor, or in the background on a phone; quitting from its code (a main menu's Exit) and whether quitting is possible; and opening a web page (an About screen's link). [`World.Application`](abyss.core.world.md#application).

```csharp
public sealed class GameApplication
```

## Remarks

[`GameApplication.Quit`](abyss.core.gameapplication.md#quit) ends a standalone game after the frame it is called in: its plugins are told they are stopping while the world still exists, so they can save, and then the window closes. The window's close button and Alt+F4 end it the same way, and so does the engine where it cannot go on, as after a graphics error: [`GameApplication.Quitting`](abyss.core.gameapplication.md#quitting) is set as that last frame starts. In the editor it stops Play, as the Stop button does.

On a computer, Ctrl+C in the terminal it was started from, and the system asking it to stop (`SIGTERM`, as `docker stop` sends), ask it to quit as its window's close button does. A second ends it at once.

While [`GameApplication.HoldQuit`](abyss.core.gameapplication.md#holdquit) is set, the player's own ways to quit (the close button, Alt+F4, and on a Mac Cmd+Q and the Dock's Quit) end nothing: they set [`GameApplication.QuitAsked`](abyss.core.gameapplication.md#quitasked), so the game can ask in its own words ("Save before quitting?") and answer with [`GameApplication.Quit`](abyss.core.gameapplication.md#quit) or [`GameApplication.KeepPlaying`](abyss.core.gameapplication.md#keepplaying). A game's own Exit asks the same way with [`GameApplication.AskToQuit`](abyss.core.gameapplication.md#asktoquit). A browser does not let a page ask in its own words, so it asks its own question before the tab closes or reloads. The editor's Stop asks nothing.

The name is what the build was given: Product, or the game assembly's name when Player names none, as in the window title; in the editor it is read from Player when Play starts.

## Properties

### Product

```csharp
public string Product { get; private set; }
```

What the game is called: Player's Product, or the game's own name where it says none.

### Company

```csharp
public string Company { get; private set; }
```

Who makes it, as Player says; empty where it says no one.

### Version

```csharp
public string Version { get; private set; }
```

Its version, as Player says: `major.minor.patch`.

### Profile

```csharp
public string Profile { get; private set; }
```

The build profile it was built with, by its id - `android-google`, `win64-demo` - as Build Settings lists it; in the editor, the one picked. Empty where none is known: a game played from its folder.

### InEditor

```csharp
public bool InEditor { get; private set; }
```

Whether it is played in the editor, rather than on its own.

### IsHeadless

```csharp
public bool IsHeadless { get; private set; }
```

Whether it plays with no window, renderer or sound, as a dedicated server does: a built game started with `--headless`. Its frames are capped at its fixed rate, and its log goes to the terminal.

### Arguments

```csharp
public IReadOnlyList<string> Arguments { get; internal set; }
```

The command line it was started with, without the program: a built game's, or `dotnet run`'s, such as `--headless --port 7777`. Empty in the editor and in a browser, which start a game with none.

### Quitting

```csharp
public bool Quitting { get; private set; }
```

Whether its end has been asked for, by [`GameApplication.Quit`](abyss.core.gameapplication.md#quit), by its window's close while it holds no quit, or by the engine where it cannot go on: what ends it after this frame.

### HoldQuit

```csharp
public bool HoldQuit { get; set; }
```

Whether the player's own ways to quit ask the game first, setting [`GameApplication.QuitAsked`](abyss.core.gameapplication.md#quitasked), rather than end it: set while there is something to lose, such as progress not saved. In a browser, the browser asks before its tab is closed or reloaded. False as the game starts.

### QuitAsked

```csharp
public bool QuitAsked { get; private set; }
```

Whether the player asked to quit while [`GameApplication.HoldQuit`](abyss.core.gameapplication.md#holdquit) was set, and the game has not answered: [`GameApplication.Quit`](abyss.core.gameapplication.md#quit) ends it, [`GameApplication.KeepPlaying`](abyss.core.gameapplication.md#keepplaying) plays on.

### InBackground

```csharp
public bool InBackground { get; private set; }
```

Whether the game is in the background: on a phone, another app in front of it or its screen off. Never on a computer, where a game plays on behind other windows, nor in a browser, whose hidden tab has no frames to be told in.

### CanQuit

```csharp
public bool CanQuit { get; }
```

Whether [`GameApplication.Quit`](abyss.core.gameapplication.md#quit) ends anything a player sees: false in a browser, where a game cannot close the tab it plays in, so a menu leaves its Quit out.

### IsWeb

```csharp
public bool IsWeb { get; }
```

Whether the game plays in a browser: where its [`JSImportAttribute`](abyss.core.jsimportattribute.md) methods call its page.

## Methods

### Quit

```csharp
public void Quit()
```

Ends the game after this frame: a game on its own closes, its plugins told first; the editor stops Play.

### AskToQuit

```csharp
public void AskToQuit()
```

Asks to quit as the window's close button does: sets [`GameApplication.QuitAsked`](abyss.core.gameapplication.md#quitasked) while [`GameApplication.HoldQuit`](abyss.core.gameapplication.md#holdquit) is set, and otherwise quits.

### KeepPlaying

```csharp
public void KeepPlaying()
```

Answers [`GameApplication.QuitAsked`](abyss.core.gameapplication.md#quitasked) with no: the game plays on.

### OpenLink

```csharp
public void OpenLink(string url)
```

Opens a web page: in the system's browser, or in a new tab where the game plays in a browser - where the browser refuses a tab no click or key asked for, on the player's next click or key. Nothing waits for it.

**Parameters**

- `url`: The page's link: `https://` or `http://` and a site, as `https://abyssengine.net`.

**Exceptions**

- `ArgumentNullException`: `url` is null.
- `AbyssException`: `AbyssStatus.InvalidLink` for what is not a web page's link - another scheme, no site, a space - which is never opened, so a game cannot start another program through one.

### Start

```csharp
public void Start(PlayerSettings player, string product, bool inEditor, string profile = "", bool headless = false, Guid? onlineProject = null)
```

Says what the game is, from its Player settings, as it starts: in the editor where `inEditor`. The player's and the editor's to call, as a game starts or is played.

**Parameters**

- `player`: Its Player, as the profile built or picked makes it.
- `product`: What it is called.
- `inEditor`: Whether it is played in the editor.
- `profile`: The build profile it is, by its id; empty for none known.
- `headless`: Whether it plays with no window, renderer or sound.
- `onlineProject`: The online project it is linked to (`settings/project.json`), which the engine's relay and lobbies know it by; null for none.

### TakeQuit

```csharp
public bool TakeQuit()
```

Whether its end was asked for since this was last asked: once a quit. The editor's, which stops Play for it.

## Events

### InBackgroundChanged

```csharp
public Action? InBackgroundChanged
```

Raised on the engine thread as the game goes to the background, in its last frame before the system may stop it - to save, or send what it keeps - and as it comes back, in its first. [`GameApplication.InBackground`](abyss.core.gameapplication.md#inbackground) says which.
