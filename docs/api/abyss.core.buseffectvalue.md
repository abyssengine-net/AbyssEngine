# BusEffectValue

Enum in `Abyss.Core`, from `Abyss.Core`.

A setting of a bus's effect, by the engine's number for it: what a game's code changes with [`WorldAudio.SetBusEffect`](abyss.core.worldaudio.md#setbuseffect).

```csharp
public enum BusEffectValue : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `RoomSize` | 0 | How much a reverb's room reverberates, from 0 to 0.99: a bigger room the more. |
| `Damping` | 1 | How fast the highs leave a reverb, from 0 to 1. |
| `StereoWidth` | 2 | How stereo a reverb is, from 0, mono, to 1. |
| `Mix` | 3 | How much of what an effect makes is heard, from 0, none of it, to 1, all of it. |
| `Cutoff` | 4 | A filter's frequency, in hertz, from 20 to 20,000. |
| `Resonance` | 5 | How much a filter rings at its cutoff, from 0 to 1. |
| `LowGain` | 6 | An EQ's low shelf, in decibels, from -24 to +24. |
| `LowFrequency` | 7 | Where an EQ's low shelf turns, in hertz. |
| `MidGain` | 8 | An EQ's bell, in decibels, from -24 to +24. |
| `MidFrequency` | 9 | Where an EQ's bell is, in hertz. |
| `MidWidth` | 10 | How narrow an EQ's bell is: its Q, from 0.1 to 10. |
| `HighGain` | 11 | An EQ's high shelf, in decibels, from -24 to +24. |
| `HighFrequency` | 12 | Where an EQ's high shelf turns, in hertz. |
| `Time` | 13 | How long a delay is, in milliseconds; set as its bus's tracks are made, not from code. |
| `Feedback` | 14 | How much of a delay feeds back into it, in decibels, from -60 to 0. |
| `Threshold` | 15 | What a compressor turns down above, in decibels, from -60 to 0. |
| `Ratio` | 16 | How much a compressor turns down, from 1 to 20: four makes four decibels over its threshold one. |
| `Attack` | 17 | How fast a compressor comes in, in milliseconds. |
| `Release` | 18 | How fast a compressor lets go, in milliseconds. |
| `MakeupGain` | 19 | What a compressor turns what it made up by, in decibels, from 0 to 24. |
| `Clip` | 20 | How a distortion clips: 0 hard, 1 soft. |
| `Drive` | 21 | How far a distortion drives what it is given, in decibels, from 0 to 48. |
