# Ease

Enum in `Abyss.Core`, from `Abyss.Core`.

How a tween eases from where it starts to where it goes: Robert Penner's eases, each `In` (slow at first), `Out` (slowing at the end) or `InOut` (slow at both ends).

```csharp
public enum Ease
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Linear` | 0 | At an even pace. |
| `InQuad` | 1 | Slow at first, by the square of the time. |
| `OutQuad` | 2 | Fast at first, slowing by the square of the time: what a tween eases by unless told. |
| `InOutQuad` | 3 | Slow at both ends, by the square of the time. |
| `InCubic` | 4 | Slow at first, by the cube of the time. |
| `OutCubic` | 5 | Fast at first, slowing by the cube of the time. |
| `InOutCubic` | 6 | Slow at both ends, by the cube of the time. |
| `InQuart` | 7 | Slow at first, by the fourth power of the time. |
| `OutQuart` | 8 | Fast at first, slowing by the fourth power of the time. |
| `InOutQuart` | 9 | Slow at both ends, by the fourth power of the time. |
| `InQuint` | 10 | Slow at first, by the fifth power of the time. |
| `OutQuint` | 11 | Fast at first, slowing by the fifth power of the time. |
| `InOutQuint` | 12 | Slow at both ends, by the fifth power of the time. |
| `InSine` | 13 | Slow at first, along a quarter of a sine. |
| `OutSine` | 14 | Fast at first, slowing along a quarter of a sine. |
| `InOutSine` | 15 | Slow at both ends, along half a sine. |
| `InExpo` | 16 | Barely moving, then very fast. |
| `OutExpo` | 17 | Very fast at first, then barely moving. |
| `InOutExpo` | 18 | Barely moving at both ends, very fast between. |
| `InCirc` | 19 | Slow at first, along a quarter of a circle. |
| `OutCirc` | 20 | Fast at first, slowing along a quarter of a circle. |
| `InOutCirc` | 21 | Slow at both ends, along two quarters of a circle. |
| `InBack` | 22 | Backing off a little before it goes. |
| `OutBack` | 23 | Going a little past the end, then back to it. |
| `InOutBack` | 24 | Backing off before it goes, and past the end before it settles. |
| `InElastic` | 25 | Winding up like a spring before it goes. |
| `OutElastic` | 26 | Springing past the end and back, settling on it. |
| `InOutElastic` | 27 | Springing at both ends. |
| `InBounce` | 28 | Bouncing off the start before it goes. |
| `OutBounce` | 29 | Bouncing on the end, as a dropped ball does. |
| `InOutBounce` | 30 | Bouncing at both ends. |
| `SmoothStep` | 31 | Slow at both ends, by smoothstep. |
| `SmootherStep` | 32 | Slow at both ends, more gently, by smootherstep. |
