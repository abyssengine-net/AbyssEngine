# GameDisplay

Class in `Abyss.Core`, from `Abyss.Core`.

How the game is displayed, as a settings screen offers it: windowed or fullscreen ([`GameDisplay.Mode`](abyss.core.gamedisplay.md#mode)) on which screen ([`GameDisplay.Screen`](abyss.core.gamedisplay.md#screen)), whether frames wait for the display's refresh ([`GameDisplay.VSync`](abyss.core.gamedisplay.md#vsync)), and a frame rate cap ([`GameDisplay.FrameRateCap`](abyss.core.gamedisplay.md#frameratecap)) among the rates the display supports ([`GameDisplay.RefreshRates`](abyss.core.gamedisplay.md#refreshrates)); and the current frame rate ([`GameDisplay.FrameRate`](abyss.core.gamedisplay.md#framerate)), for a debug overlay. [`World.Display`](abyss.core.world.md#display).

```csharp
public sealed class GameDisplay
```

## Remarks

In a standalone game a setting applies from the next frame: the window mode and present mode as Bevy changes a window's, and the cap by holding each frame's end until its share of a second has passed. It starts as the Player settings opened the window. In the editor the Game panel's window and pacing are the editor's, so settings are stored and read back but not applied ([`GameDisplay.Applies`](abyss.core.gamedisplay.md#applies) is false); [`GameDisplay.FrameRate`](abyss.core.gamedisplay.md#framerate) is measured in both.

On a phone, a cap matching one of [`GameDisplay.RefreshRates`](abyss.core.gamedisplay.md#refreshrates) asks the display to refresh at that rate, so 60 on a 90 Hz display is not shown unevenly; another cap, such as 30, asks for its lowest whole multiple there, and no cap leaves the rate to the phone. A phone starts capped at [`GameDisplay.PhoneFrameRateCap`](abyss.core.gamedisplay.md#phoneframeratecap), steadier and cooler than the display's maximum, at which a phone soon throttles its GPU and drops frames. A desktop display's rate is never changed.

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

Its window framed, borderless across the screen it is on at the desktop's resolution, or the screen's alone at [`GameDisplay.Resolution`](abyss.core.gamedisplay.md#resolution).

**Exceptions**

- `ArgumentOutOfRangeException`: A mode there is none of.
- `AbyssException`: In a game on its own, exclusive at a [`GameDisplay.Resolution`](abyss.core.gamedisplay.md#resolution) the screen does not show; the mode left as it was.

### WindowSize

```csharp
public WindowSize? WindowSize { get; set; }
```

The window's size while [`GameDisplay.Mode`](abyss.core.gamedisplay.md#mode) is [`FullscreenMode.Windowed`](abyss.core.fullscreenmode.md), in logical pixels; null for the size it has, as Player opened it or the player dragged it to.

**Exceptions**

- `ArgumentOutOfRangeException`: A side of 0 or less.

### Resolution

```csharp
public Resolution? Resolution { get; set; }
```

The screen's resolution while [`GameDisplay.Mode`](abyss.core.gamedisplay.md#mode) is [`FullscreenMode.Exclusive`](abyss.core.fullscreenmode.md): one of [`GameDisplay.Resolutions`](abyss.core.gamedisplay.md#resolutions); null for the one the desktop shows.

**Exceptions**

- `ArgumentOutOfRangeException`: A side of 0 or less, or a refresh rate below 0.
- `AbyssException`: In a game on its own, set while exclusive, a resolution the screen does not show; the resolution left as it was.

### Resolutions

```csharp
public IReadOnlyList<Resolution> Resolutions { get; }
```

The resolutions the screen the game is on can be shown at, largest first, the fastest refresh first at each size, for a settings screen to offer as [`GameDisplay.Resolution`](abyss.core.gamedisplay.md#resolution). Read as it is asked for, as the window may have moved to another monitor; empty where there is no screen to read, and on a phone and in a browser.

### Screens

```csharp
public IReadOnlyList<Screen> Screens { get; }
```

The screens the game can be shown on, the primary first, then the rest from left to right, for a settings screen to offer as [`GameDisplay.Screen`](abyss.core.gamedisplay.md#screen). Read as it is asked for, as a monitor may be plugged in or out; empty where there is no screen to read, and on a phone and in a browser.

### Screen

```csharp
public int? Screen { get; set; }
```

The screen the game is shown on, as its place in [`GameDisplay.Screens`](abyss.core.gamedisplay.md#screens): the one set, or else the one its window is on now; null where there is none to read. Set, the game moves there - fullscreen across it, or its window to its middle - and [`GameDisplay.Resolutions`](abyss.core.gamedisplay.md#resolutions) and [`GameDisplay.RefreshRates`](abyss.core.gamedisplay.md#refreshrates) are of it; null leaves the game where it is.

**Exceptions**

- `ArgumentOutOfRangeException`: Below 0.
- `AbyssException`: In a game on its own, a screen there is none of; the screen left as it was.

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

The part of the screen nothing covers, as how far in from each edge it starts: on an iPhone its notch or camera, its rounded corners and its home bar are outside it, which the game's window is drawn under; on an Android phone its camera's cutout, and the system bars where they are shown; in a browser what the page's CSS says of the game's canvas; [`SafeArea.None`](abyss.core.safearea.md#none) on a desktop. A view of the game's own over the screen, as a banner ad, is outside it too, as [`GameDisplay.SetCovered`](abyss.core.gamedisplay.md#setcovered) tells. Read as it is asked for, as it changes when the phone is turned. In the screen's logical pixels, an iPhone's points. A UI document's stylesheet reads it too, as `var(--safe-area-inset-top)` or `env(safe-area-inset-top)` and the other three sides, in the document's own pixels, as its reference resolution scales them, so it pads by as much of the screen.

### DeviceSafeArea

```csharp
public SafeArea DeviceSafeArea { get; }
```

The part of the screen the device itself leaves: [`GameDisplay.SafeArea`](abyss.core.gamedisplay.md#safearea) without what the game's own views over it cover. What such a view places itself inside, as a banner at the bottom sits above a phone's home bar.

### OnScreenKeyboard

```csharp
public float OnScreenKeyboard { get; }
```

How far up from the bottom of the screen a phone's on-screen keyboard reaches, in the screen's logical pixels: 0 while none is shown, and on a desktop. What is in the documents on the screen is moved up by itself to show the field being typed into, while each document's root stays, as the screen it is drawn on; a UI panel in the world, or a document that follows an entity, is the game's to move, by this.

## Methods

### SetCovered

```csharp
public void SetCovered(string by, SafeArea covered)
```

Tells what a view of the game's own over the screen covers of it, as a banner ad a package shows: how far in from each edge it reaches, the device's safe area beside it included, in the screen's logical pixels. [`GameDisplay.SafeArea`](abyss.core.gamedisplay.md#safearea) and the stylesheets' safe area variables keep clear of it from then on, so an interface that keeps to the safe area keeps clear of it by itself. [`SafeArea.None`](abyss.core.safearea.md#none) once it covers nothing; a side below none is none.

**Parameters**

- `by`: The view's own name, which keeps what two views cover apart, as `ads`.
- `covered`: What it covers.

### Start

```csharp
public void Start(FullscreenMode mode, bool vsync, bool applies)
```

Starts as the window opened - `mode`, `vsync`, and on a phone [`GameDisplay.PhoneFrameRateCap`](abyss.core.gamedisplay.md#phoneframeratecap), elsewhere no cap - applied from now on where `applies`. The player's and the editor's to call, as a game starts or is played.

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
