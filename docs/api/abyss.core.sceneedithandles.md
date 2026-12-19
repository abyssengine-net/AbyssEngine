# SceneEditHandles

Class in `Abyss.Core`, from `Abyss.Core`.

A component's handles in the editor's Scene view while it is edited there, as an editor-only plugin says they are ([`Schedule.EditInScene`](abyss.core.schedule.md#editinscenet)): the dots a person drags, the lines a dot can be added on, and whether a dot can be deleted, each in the entity's own units on its XY plane, where its Transform puts it; and the points a person moves anywhere, in its own units, by the Move tool's arrows and squares.

```csharp
public sealed class SceneEditHandles
```

## Remarks

Given afresh, empty, each time the editor asks: a frame drawn, a press, a step of a drag.

## Properties

### Dots

```csharp
public IReadOnlyList<Vector2> Dots { get; }
```

The dots, in the order they were said: a dot's index is its place here.

### Points

```csharp
public IReadOnlyList<Vector3> Points { get; }
```

The points, those that slide among them, in the order they were said: a point's index is its place here.

### Ways

```csharp
public IReadOnlyList<Vector3> Ways { get; }
```

The line each of [`SceneEditHandles.Points`](abyss.core.sceneedithandles.md#points) slides along, in the entity's own units; none for one a Move handle moves anywhere.

### Lines

```csharp
public IReadOnlyList<(Vector2 From, Vector2 To)> Lines { get; }
```

The lines a dot can be added on, in the order they were said: a line's index is its place here.

### Spans

```csharp
public IReadOnlyList<(Vector3 From, Vector3 To)> Spans { get; }
```

The lines a point can be added on, in 3D, in the order they were said: a line's index is its place here.

### PickOne

```csharp
public bool PickOne { get; set; }
```

Whether its points are picked one at a time: each drawn as a dot, a click on which picks it, and the one picked moved by the Move tool's handle; with Ctrl held a click on a dot deletes it, where [`SceneEditHandles.Deletable`](abyss.core.sceneedithandles.md#deletable) says one can be. A Line's points in 3D.

### InWorld

```csharp
public bool InWorld { get; set; }
```

Whether its dots, lines and points are in the world's units, rather than its entity's own: a Line's in World Space.

### Deletable

```csharp
public bool Deletable { get; set; }
```

Whether a click on a dot with Ctrl held deletes it: false where there are as few as there may be.

### TwoD

```csharp
public bool TwoD { get; set; }
```

Whether the Scene view is 2D, seen straight along the world's Z, as the editor says before it asks: a plugin may give dots on the entity's XY plane, dragged at once, where in 3D it gives points picked one at a time, as a Spline's knots are. Kept as the editor said it when emptied.

### Color

```csharp
public Vector4 Color { get; set; }
```

What the dots and lines are drawn in, red, green, blue and alpha from 0 to 1.

## Methods

### Dot

```csharp
public void Dot(Vector2 at)
```

A dot at `at`, in the entity's own units.

**Parameters**

- `at`

### Dot

```csharp
public void Dot(Vector2 at, bool deletable)
```

A dot at `at`, in the entity's own units, which a click with Ctrl held deletes only where `deletable` says it can be, and [`SceneEditHandles.Deletable`](abyss.core.sceneedithandles.md#deletable) does: a spline's handle, which is no knot.

**Parameters**

- `at`
- `deletable`

### DeletesDot

```csharp
public bool DeletesDot(int dot)
```

Whether a click with Ctrl held deletes dot `dot`: where [`SceneEditHandles.Deletable`](abyss.core.sceneedithandles.md#deletable) says one can be, and it was not said to be kept.

**Parameters**

- `dot`

### DeletesPoint

```csharp
public bool DeletesPoint(int point)
```

Whether a click with Ctrl held deletes point `point`, of those picked one at a time: as [`SceneEditHandles.DeletesDot`](abyss.core.sceneedithandles.md#deletesdot) says of a dot.

**Parameters**

- `point`

### Line

```csharp
public void Line(Vector2 from, Vector2 to)
```

A line from `from` to `to`, a dot added on which the plugin is told of.

**Parameters**

- `from`
- `to`

### Span

```csharp
public void Span(Vector3 from, Vector3 to)
```

A line in 3D from `from` to `to`, a point added on which is told of as [`SceneEditKind.PointAdded`](abyss.core.sceneeditkind.md).

**Parameters**

- `from`
- `to`

### Point

```csharp
public void Point(Vector3 at)
```

A point at `at`, in the entity's own units, moved anywhere by a handle of the Move tool's - its arrows, its squares, and with Shift its middle - turned as the Scene row's Local or Global says, and snapped as the Move tool is: a joint's anchor.

**Parameters**

- `at`

### Point

```csharp
public void Point(Vector3 at, bool deletable)
```

A point at `at`, as [`SceneEditHandles.Point`](abyss.core.sceneedithandles.md#point) says, which a click with Ctrl held deletes, where its points are picked one at a time, only where `deletable` says it can be: a spline's handle, which is no knot.

**Parameters**

- `at`
- `deletable`

### Slide

```csharp
public void Slide(Vector3 at, Vector3 along)
```

A point at `at`, in the entity's own units, drawn as a dot and dragged along the line through it the way `along` goes alone, the pointer's place taken on that line, and snapped to the Move tool's step along it: a box collider's face. One that goes no way is a point a Move handle moves.

**Parameters**

- `at`
- `along`
