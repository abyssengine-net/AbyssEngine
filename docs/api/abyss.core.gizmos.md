# Gizmos

Class in `Abyss.Core`, from `Abyss.Core`.

What a system draws lines with in the editor's Scene panel: the lines, loops, cubes, circles and spheres of Bevy's `Gizmos`, under the same names, for a game's C\#.

```csharp
public sealed class Gizmos
```

## Remarks

Each system gets its own as [`SystemContext.Gizmos`](abyss.core.systemcontext.md#gizmos), like its own [`CommandBuffer`](abyss.core.commandbuffer.md), so systems running at once draw without a lock. What a system draws is kept until it runs again, and the editor draws what every system drew in its last run, so while the game is paused, what it drew before the pause stays on screen.

Drawings are kept only in the editor: the schedules the editor runs keep them ([`Schedule.DrawsGizmos`](abyss.core.schedule.md#drawsgizmos)), and in a standalone game every call returns at once. A system that only draws belongs in a plugin marked [`EditorOnlyAttribute`](abyss.core.editoronlyattribute.md), which a standalone game never builds and the editor runs whether the game is edited, played or paused.

The shapes match Bevy's: each call names its color, a circle is [`Gizmos.DefaultResolution`](abyss.core.gizmos.md#defaultresolution) lines unless told otherwise, a sphere is a circle around each of its axes, and a cube is the edges of a unit cube through the given transform (bevy\_gizmos 0.20.1, MIT OR Apache-2.0, `src/gizmos.rs:403-409`, `:424-436`, `:451-456`, `:497-510`, `:525-545` and `:632-655`; `src/circles.rs:11-19`, `:128-141`, `:207-220` and `:342-354`). Colors here are sRGB red, green, blue and alpha, as the editor's interface uses, and every line is [`Gizmos.LineWidth`](abyss.core.gizmos.md#linewidth) pixels wide, the width of Bevy's default group (`src/config.rs:276`), so a game's C\# and Rust draw alike.

## Properties

### Enabled

```csharp
public bool Enabled { get; internal set; }
```

Whether what is drawn is kept, for the editor to draw: the schedule's [`Schedule.DrawsGizmos`](abyss.core.schedule.md#drawsgizmos). Not, and every call returns at once.

## Methods

### Line

```csharp
public void Line(Vector3 start, Vector3 end, Vector4 color)
```

Draws a line from `start` to `end`.

**Parameters**

- `start`
- `end`
- `color`

### LineGradient

```csharp
public void LineGradient(Vector3 start, Vector3 end, Vector4 startColor, Vector4 endColor)
```

Draws a line from `start` to `end`, its color going from `startColor` to `endColor` along it.

**Parameters**

- `start`
- `end`
- `startColor`
- `endColor`

### Ray

```csharp
public void Ray(Vector3 start, Vector3 vector, Vector4 color)
```

Draws a line from `start` as far and as long as `vector`.

**Parameters**

- `start`
- `vector`
- `color`

### Linestrip

```csharp
public void Linestrip(ReadOnlySpan<Vector3> positions, Vector4 color)
```

Draws a line from each of `positions` to the next.

**Parameters**

- `positions`
- `color`

### Lineloop

```csharp
public void Lineloop(ReadOnlySpan<Vector3> positions, Vector4 color)
```

Draws a line from each of `positions` to the next, and from the last back to the first when there are more than two.

**Parameters**

- `positions`
- `color`

### Cube

```csharp
public void Cube(Matrix4x4 transform, Vector4 color)
```

Draws the twelve edges of a cube a unit across with its middle where it is, through `transform`: moved, turned and scaled by it.

**Parameters**

- `transform`
- `color`

### Circle

```csharp
public void Circle(Vector3 position, Quaternion rotation, float radius, Vector4 color, int resolution = 32)
```

Draws a circle of `radius` round `position`, across the X and Y axes as `rotation` turns them, with `resolution` lines.

**Parameters**

- `position`
- `rotation`
- `radius`
- `color`
- `resolution`

**Exceptions**

- `ArgumentOutOfRangeException`: `resolution` is less than three, which is not a circle.

### Sphere

```csharp
public void Sphere(Vector3 position, Quaternion rotation, float radius, Vector4 color, int resolution = 32)
```

Draws a sphere of `radius` round `position` as three circles, one round each of its axes as `rotation` turns them.

**Parameters**

- `position`
- `rotation`
- `radius`
- `color`
- `resolution`

**Exceptions**

- `ArgumentOutOfRangeException`: `resolution` is less than three.

## Constants

### DefaultResolution

```csharp
public const int DefaultResolution = 32
```

How many lines a circle is drawn with unless it is told otherwise: Bevy's.

### LineWidth

```csharp
public const float LineWidth = 2
```

How wide every line is drawn, in pixels: as wide as Bevy's default group draws.
