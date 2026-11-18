# GameDisplay

Class in `Abyss.Core`, from `Abyss.Core`.

How the game is shown as it plays, as a settings screen offers it: its window framed or across the screen ([`GameDisplay.Mode`](abyss.core.gamedisplay.md#mode)), waiting for the display to refresh before it shows a frame ([`GameDisplay.VSync`](abyss.core.gamedisplay.md#vsync)), and no more frames a second than [`GameDisplay.FrameRateCap`](abyss.core.gamedisplay.md#frameratecap), among the rates the display refreshes at ([`GameDisplay.RefreshRates`](abyss.core.gamedisplay.md#refreshrates)); and how many it is drawing ([`GameDisplay.FrameRate`](abyss.core.gamedisplay.md#framerate)), as a debug screen shows. [`World.Display`](abyss.core.world.md#display).

```csharp
public sealed class GameDisplay
```

## Remarks

**In a game on its own** a setting applies from the next frame: the window's mode and present mode as Bevy changes a window's, and the cap by holding each frame's end until its share of a second has passed. It starts as the Player settings opened the window.

**In the editor** the Game panel's window and pace are the editor's: a setting is kept and read back, not applied ([`GameDisplay.Applies`](abyss.core.gamedisplay.md#applies) is false). [`GameDisplay.FrameRate`](abyss.core.gamedisplay.md#framerate) is counted in both.

**On a phone** a cap at one of [`GameDisplay.RefreshRates`](abyss.core.gamedisplay.md#refreshrates) asks the display to refresh at it, so 60 on a 90 Hz display is not shown unevenly; another cap, such as 30, asks for its lowest whole multiple there, and no cap leaves the rate to the phone. A phone starts capped at [`GameDisplay.PhoneFrameRateCap`](abyss.core.gamedisplay.md#phoneframeratecap): steadier and cooler than the display's most, at which a phone soon lowers its GPU's clock and drops frames. A desktop's display is never asked.

## Properties

### Applies

```csharp
public bool Applies { get; private set; }
```

Whether what is set is applied: in a game on its own, and not in the editor, whose window the game's is not.

### Mode

```csharp
public FullscreenMode Mode { get; set; }
```

Its window framed, or borderless across the screen it is on, the desktop's resolution kept.

**Exceptions**

- `ArgumentOutOfRangeException`: A mode there is none of.

### VSync

```csharp
public bool VSync { get; set; }
```

Whether it waits for the display to refresh before showing a frame: no tearing, and no more frames than the display shows.

### FrameRateCap

```csharp
public int FrameRateCap { get; set; }
```

The most frames a second it draws; 0 for as many as it can. On a phone, the rate its display is asked for too, and [`GameDisplay.PhoneFrameRateCap`](abyss.core.gamedisplay.md#phoneframeratecap) as the game starts; see the remarks.

**Exceptions**

- `ArgumentOutOfRangeException`: Below 0, or above [`GameDisplay.MostFrames`](abyss.core.gamedisplay.md#mostframes).

### FrameRate

```csharp
public float FrameRate { get; }
```

How many frames a second are drawn, counted over the last half second.

### RefreshRates

```csharp
public IReadOnlyList<float> RefreshRates { get; }
```

The refresh rates the display the game is shown on can show at the resolution it shows, in hertz, highest first, each once: what a settings screen offers [`GameDisplay.FrameRateCap`](abyss.core.gamedisplay.md#frameratecap) among. Read as it is asked for, as the window may have moved to another monitor; empty where there is no display to read, as in a browser. On a phone 60 is among them whether it lists it or not, as some list a game only their highest rate.

### RefreshRate

```csharp
public float RefreshRate { get; }
```

The refresh rate the display the game is shown on shows now, in hertz; 0 where it is not known, as in a browser.

### SafeArea

```csharp
public SafeArea SafeArea { get; }
```

The part of the screen nothing covers, as how far in from each edge it starts: on an iPhone its notch or camera, its rounded corners and its home bar are outside it, which the game's window is drawn under; [`SafeArea.None`](abyss.core.safearea.md#none) on a desktop. Read as it is asked for, as it changes when the phone is turned. In the screen's logical pixels, an iPhone's points. A UI document's stylesheet reads it too, as `var(--safe-area-inset-top)` or `env(safe-area-inset-top)` and the other three sides, in the document's own pixels, as its reference resolution scales them, so it pads by as much of the screen.

## Methods

### Start

```csharp
public void Start(FullscreenMode mode, bool vsync, bool applies)
```

Starts as the window opened — `mode`, `vsync`, and on a phone [`GameDisplay.PhoneFrameRateCap`](abyss.core.gamedisplay.md#phoneframeratecap), elsewhere no cap — applied from now on where `applies`. The player's and the editor's to call, as a game starts or is played.

**Parameters**

- `mode`
- `vsync`
- `applies`

## Constants

### MostFrames

```csharp
public const int MostFrames = 1000
```

The most frames a second [`GameDisplay.FrameRateCap`](abyss.core.gamedisplay.md#frameratecap) can say.

### PhoneFrameRateCap

```csharp
public const int PhoneFrameRateCap = 60
```

The [`GameDisplay.FrameRateCap`](abyss.core.gamedisplay.md#frameratecap) a game on a phone starts at; see the remarks. A game on a desktop starts at none.
