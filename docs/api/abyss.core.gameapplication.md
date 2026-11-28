# GameApplication

Class in `Abyss.Core`, from `Abyss.Core`.

The game as an application: what it is called, who makes it and its version, as its Player settings say; whether it is played in the editor; its end, asked for from its code - a main menu's Exit - and whether there is one; and a web page opened from it, an About screen's link. [`World.Application`](abyss.core.world.md#application).

```csharp
public sealed class GameApplication
```

## Remarks

**Quit** ends a game on its own after the frame it is asked in: its plugins told they are stopping, with the world still there, so what they save is saved, and then the window closed. Its window's close button and Alt+F4 end it the same way. In the editor it stops Play, as the Stop button does.

**Asking first.** While [`GameApplication.HoldQuit`](abyss.core.gameapplication.md#holdquit) is set, the player's own ways to quit - the window's close button, Alt+F4, and on a Mac Cmd+Q and the Dock's Quit - end nothing: they set [`GameApplication.QuitAsked`](abyss.core.gameapplication.md#quitasked), for the game to ask in its own words ("Save before quitting?") and answer with [`GameApplication.Quit`](abyss.core.gameapplication.md#quit) or [`GameApplication.KeepPlaying`](abyss.core.gameapplication.md#keepplaying). A game's own Exit asks the same with [`GameApplication.AskToQuit`](abyss.core.gameapplication.md#asktoquit). In a browser, which lets no page ask in its own words, the browser asks its own question before the tab is closed or reloaded. The editor's Stop asks nothing.

**What it is called** is what the build was given: Product, or the game's assembly's name where Player names none, as its window's title is; in the editor, read from Player as Play starts.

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

### InEditor

```csharp
public bool InEditor { get; private set; }
```

Whether it is played in the editor, rather than on its own.

### Quitting

```csharp
public bool Quitting { get; private set; }
```

Whether its end has been asked for, by [`GameApplication.Quit`](abyss.core.gameapplication.md#quit), or by its window's close while it holds no quit: what ends it after this frame.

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
public void Start(PlayerSettings player, string product, bool inEditor)
```

Says what the game is, from its Player settings, as it starts: in the editor where `inEditor`. The player's and the editor's to call, as a game starts or is played.

**Parameters**

- `player`
- `product`
- `inEditor`

### TakeQuit

```csharp
public bool TakeQuit()
```

Whether its end was asked for since this was last asked: once a quit. The editor's, which stops Play for it.
