# GameTime

Class in `Abyss.Core`, from `Abyss.Core`.

The game's clock, from [`World.Time`](abyss.core.world.md#time): how much game time this frame took, how much has passed since the game started, how often its fixed systems run, and its time scale.

```csharp
public sealed class GameTime
```

## Remarks

This is game time, not real time: it stands still while the game is paused, runs at [`GameTime.Scale`](abyss.core.gametime.md#scale), and advances at most the project's Maximum Allowed Timestep per frame. [`GameTime.UnscaledDeltaTime`](abyss.core.gametime.md#unscaleddeltatime) is the real time that passed, for things that run at their own pace whatever game time does, such as a pause menu's animation.

It is read from the engine once, as the frame starts, so every system in a frame sees the same values, from any thread. Inside a fixed step, while the fixed systems run, [`GameTime.DeltaTime`](abyss.core.gametime.md#deltatime) is the step and [`GameTime.ElapsedTime`](abyss.core.gametime.md#elapsedtime) the fixed clock's, matching each fixed system's [`SystemContext.DeltaTime`](abyss.core.systemcontext.md#deltatime). A world whose frames the engine does not run ([`RunFrameLoop`](abyss.core.world.md#runframeloop)) has no clock: [`GameTime.HasClock`](abyss.core.gametime.md#hasclock) is false, and whatever runs it supplies the elapsed time.

## Properties

### HasClock

```csharp
public bool HasClock { get; }
```

Whether the engine runs this world's frames, and so gives it a clock to read.

### DeltaTime

```csharp
public float DeltaTime { get; }
```

Seconds of the game's time this frame: none while the game is paused, scaled, and no more than the largest step. Inside a fixed step, the step.

### UnscaledDeltaTime

```csharp
public float UnscaledDeltaTime { get; }
```

Seconds that really passed since the previous frame, whatever the game's time did.

### ElapsedTime

```csharp
public double ElapsedTime { get; }
```

Seconds of the game's time since it started: since Play, in the editor. Inside a fixed step, the fixed clock's.

### FixedDeltaTime

```csharp
public float FixedDeltaTime { get; }
```

Seconds between two runs of the game's fixed systems: the project's Fixed Timestep.

### FixedOverstep

```csharp
public float FixedOverstep { get; }
```

How far the game's time is past its last fixed step, as a part of a step from 0 to 1: how far between where the last two steps put something to draw it, so it moves smoothly at any frame rate. 0 inside a fixed step.

### InFixedStep

```csharp
public bool InFixedStep { get; }
```

Whether the game's fixed systems are running: inside a fixed step.

### FixedSteps

```csharp
public long FixedSteps { get; }
```

How many fixed steps the game has taken since it started: since Play, in the editor. Inside a fixed step, this one's number, counting from 1. Unlike [`GameTime.ElapsedTime`](abyss.core.gametime.md#elapsedtime), a whole number that is the same on every machine for the same step: what a server and its players name a step by.

### Scale

```csharp
public float Scale { get; set; }
```

How fast the game's time runs: 1 as fast as time passes, 0.5 at half speed, 0 not at all. Set, it runs at that from the next frame; the project's Time Scale is what it starts at.

**Exceptions**

- `ArgumentOutOfRangeException`: Below 0, above [`TimeSettings.Fastest`](abyss.core.timesettings.md#fastest), or not a number.
