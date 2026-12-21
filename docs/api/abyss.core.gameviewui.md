# GameViewUi

Class in `Abyss.Core`, from `Abyss.Core`.

What a plugin draws over the editor's Game view with ([`Schedule.GameViewOverlay`](abyss.core.schedule.md#gameviewoverlay)): rectangles, text and buttons on the game's screen, placed in its logical pixels from its top-left corner, as [`GameDisplay.SafeArea`](abyss.core.gamedisplay.md#safearea) measures; drawn over the game's picture, as a phone draws its own views over a game - an ad, a store's sheet - which the game never draws itself. Called from the overlay's draw, once a frame while the Game view shows the game; the editor supplies it.

```csharp
public abstract class GameViewUi
```

## Remarks

It is the editor's alone: none of it is in the game's world, its picture, a screenshot or a video, as none of a phone's own views is in what the game draws. What it covers of the game still gets the pointer, but for [`GameViewUi.CoverGame`](abyss.core.gameviewui.md#covergame).

## Properties

### Screen

```csharp
public abstract Vector2 Screen { get; }
```

How wide and high the game's screen is, in its logical pixels: what a place on it is measured in.

## Methods

### Rect

```csharp
public abstract void Rect(Vector2 at, Vector2 size, Vector4 color)
```

Fills a rectangle, `size` big at `at`, with `color`, in sRGB from 0 to 1 with its alpha.

**Parameters**

- `at`
- `size`
- `color`

### Text

```csharp
public abstract void Text(Vector2 at, Vector2 size, string text, Vector4 color)
```

`text` in the editor's font, of the editor's size, centered in a rectangle `size` big at `at`, and cut at its edges; a line to each line of the text.

**Parameters**

- `at`
- `size`
- `text`
- `color`

### Button

```csharp
public abstract bool Button(Vector2 at, Vector2 size, string label)
```

A button as the editor draws one, filling a rectangle `size` big at `at`. A label is its identity among the overlay's buttons, as a window's is: two of one label are told apart by `##` and a suffix, which is not shown.

**Parameters**

- `at`
- `size`
- `label`

**Returns** Whether it was pressed this frame.

### CoverGame

```csharp
public abstract void CoverGame()
```

Covers the whole game this frame, as a phone's own view over all of it does: the game gets no keyboard, mouse or gamepad from the Game view while it is covered, and the overlay's buttons are what is pressed.
