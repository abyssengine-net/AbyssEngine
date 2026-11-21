# Buses and effects

Every sound your game plays goes through its mix, a set of buses. Each bus has a fader, effects, and a bus it sends to. For playing sounds, see [Sounds and audio sources](sources.md).

## The mix

**Master** comes first and sends to the speakers. Every other bus sends to Master or to a bus before it. A typical game has a bus each for music, sound effects and the interface, so the player can set each volume.

The mix is saved in `settings/audio.json`, and a build packs it. A game with no `audio.json` has Master alone.

## The Audio panel

Open it with **Window ▸ Audio** (Ctrl+8). It shows each bus as a strip, Master first. Click **+ Add Bus** after the last strip to add a bus called **New Bus** that sends to Master.

Each strip, from the top:

| Part | Description |
| --- | --- |
| The name | Click it to rename the bus. Your code plays on a bus by its name, so no two buses share one. Master can't be renamed. |
| **S**, **M**, **B** | Solo, Mute and Bypass (see [Solo, Mute and Bypass](#solo-mute-and-bypass)). |
| **+** | Adds an effect at the bottom of the bus's list. |
| The fader | The bus's volume, in decibels. |
| Two meters | How loud each channel is as it leaves the bus. |
| The reading | The volume, such as `-6.0 dB`. |
| Effects | One row for each, in the order they run. |
| Send | The bus it sends to, Master or a bus to its left. Master's says **Speakers**. |
| The timer | Whether its sounds follow the game's time scale (see [Follow the time scale](#follow-the-time-scale)). |

Right-click a strip for **Reset Volume**, which sets the fader to 0 dB, and **Delete Bus**. You can't delete Master. When you delete a bus, the buses that sent to it send to Master.

You hear each change as you make it, whether or not the game is playing. It's saved to `settings/audio.json` when you finish it, so it stays after you stop. If the file can't be read, the panel says why and changes nothing.

### Faders and meters

A fader goes from -80 dB to +6 dB. 0 dB, the bus as it is, is three quarters of the way up, and -6 dB, about half as loud, is halfway. Hold Ctrl while you drag to move it a whole decibel at a time. At -60 dB and below, the bus is silent.

The two meters show the loudest sample of the left and right channels as they leave the bus, after its effects and fader.

### Solo, Mute and Bypass

**M** silences the bus. **S** solos it. While any bus is soloed, you hear only soloed buses, the buses between them and Master, and buses that send to them. So soloing the music bus plays the music alone, through Master.

**B** turns each of the bus's effects dry, so you hear the bus without them. Nothing stops playing.

Solo and Mute are saved in the mix, so turn them off before you build.

### Follow the time scale

Sounds play at their own speed whatever the game's time does. Click a bus's timer to make its sounds follow the game's time scale. They then play at their pitch times the time scale, and are held while it's zero. Buses that send to it follow too, and their timers are dimmed.

Usually sound effects follow the time scale, and music and interface sounds don't. A sound held at a time scale of zero carries on when the scale comes back, but a sound your code paused stays paused. Set the time scale with `world.Time.Scale` (see [Systems at a fixed rate](../concepts/ecs.md#systems-at-a-fixed-rate)).

## Effects

A bus runs its effects in the order its strip lists them, before its fader. To add one, click **+** on a strip and pick a kind.

Each effect is a row in its strip, with a grip, a tick and its name.

- Drag a row to move it in the list.
- Click the tick to turn the effect off or on. An effect that's off is dry.
- Right-click a row for **Move Up**, **Move Down**, **Reset to Defaults** and **Remove**.
- Click a row to edit the effect's settings in the Inspector. You hear a slider as you drag it, and it's saved when you let go.

Rest the pointer on a setting's name to see its range and default.

| Effect | Description | Settings, with defaults in parentheses |
| --- | --- | --- |
| **Reverb** | A room's reverberation | **Room Size** 0 to 0.99 (0.9); **Damping** 0 to 1 (0.1), how fast the highs fade; **Stereo Width** 0 (mono) to 1 (1); **Mix** (50%) |
| **Low Pass** | Removes what is above a frequency | **Cutoff** 20 Hz to 20 kHz (1 kHz); **Resonance** 0 to 1 (0), how much it rings at the cutoff; **Mix** (100%) |
| **High Pass** | Removes what is below a frequency | As Low Pass |
| **EQ** | Raises or lowers the lows, a middle band and the highs | **Low Gain** -24 to +24 dB (0) at **Low Frequency** 20 Hz to 1 kHz (200 Hz); **Mid Gain** (0) at **Mid Frequency** 100 Hz to 10 kHz (1 kHz), with **Mid Width** 0.1 to 10 (1); **High Gain** (0) at **High Frequency** 1 kHz to 20 kHz (5 kHz) |
| **Delay** | An echo that feeds back into itself | **Time** 10 to 2,000 ms (500 ms); **Feedback** -60 to 0 dB (-6 dB); **Mix** (50%) |
| **Compressor** | Turns down what is louder than a threshold | **Threshold** -60 to 0 dB (-20 dB); **Ratio** 1:1 to 20:1 (4:1); **Attack** 0.1 to 100 ms (10 ms); **Release** 10 to 1,000 ms (100 ms); **Makeup Gain** 0 to 24 dB (0); **Mix** (100%) |
| **Distortion** | Clips what is driven past full scale | **Kind**, **Hard Clip** or **Soft Clip** (Hard Clip); **Drive** 0 to 48 dB (0); **Mix** (100%) |

**Mix** is how much of the effect's output you hear, from none to all. A ratio of 4:1 turns a sound 4 dB over the threshold down to 1 dB over.

Changing a Delay's **Time** rebuilds the mix, which stops what's playing.

## Sounds on a bus

An Audio Source plays on the bus its **Output** names. In code, set `PlayOptions.Bus`:

```csharp
Sound click = world.Audio.Play(clickClip, new PlayOptions { Bus = "UI" });
```

Renaming a bus keeps every Audio Source on it. An Audio Source whose bus was deleted plays on Master, and so does a sound your code plays on a bus the mix doesn't have. The log says when that happens.

## Buses from code

Your code can change the mix while the game plays, by bus name. Changes last until play ends, and then the mix is the project's again:

```csharp
world.Audio.SetBusVolume("Music", -12f);          // in decibels, from -80 to +6
world.Audio.SetBusVolumeLinear("SFX", 0.5f);      // as a share, from 0, silent, to 1, the fader at 0 dB
world.Audio.SetBusMute("Music", true);
world.Audio.SetBusBypass("SFX", true);
```

Use `SetBusVolumeLinear` for a settings slider that goes from 0 to 1. `Decibels.FromLinear` and `Decibels.ToLinear` convert between the two. A half is about -6 dB, and a tenth is -20 dB.

An effect is named by its bus and its place in the bus's list, starting at 0. You can turn it off or on, or fade a setting to a value in the setting's own unit:

```csharp
// The camera went under water: muffle the SFX bus's first effect, a Low Pass.
world.Audio.SetBusEffect("SFX", 0, BusEffectValue.Cutoff, 600f, fade: 0.5f);
world.Audio.SetBusEffectEnabled("Music", 1, false);
```

Set a Mix as a share from 0 to 1. A value outside a setting's range is clamped to it. You can't change a Delay's Time from code. A bus, effect or setting the mix doesn't have changes nothing, and the log says so. `HasBus(name)` says whether the mix has a bus of that name.

`BusLevels()` returns how loud each bus has been since you last asked, from 0 to 1 for each channel after the bus's fader. Use it to draw your own meter, or to make something pulse with the music.

## The mix file

`settings/audio.json` holds each bus by its identity and name, with only the values that differ from a new bus:

```json
{
  "abyssAudio": 2,
  "next": 3,
  "buses": [
    { "id": 0, "name": "Master" },
    { "id": 1, "name": "Music", "volume": -6, "send": 0 },
    { "id": 2, "name": "SFX", "send": 0, "followsTimeScale": true, "effects": [ { "kind": "lowPass", "on": false, "cutoff": 2400 } ] }
  ]
}
```

`next` is the identity the next bus gets. Identities aren't reused, so a new bus isn't mistaken for a deleted one.

## In the Scripting API

- [WorldAudio](../../api/abyss.core.worldaudio.md): buses turned, muted, bypassed and their effects changed from code, and their levels read.
- [BusEffectKind](../../api/abyss.core.buseffectkind.md) and [BusEffectValue](../../api/abyss.core.buseffectvalue.md): the kinds of effect, and the settings code changes.
- [Decibels](../../api/abyss.core.decibels.md): volumes as decibels and as shares.
- [BusLevel](../../api/abyss.core.buslevel.md): how loud a bus has been.
- [AudioMix](../../api/abyss.core.audiomix.md) and [AudioBus](../../api/abyss.core.audiobus.md): the mix and its buses, as `settings/audio.json` holds them.

## See also

- [Sounds and audio sources](sources.md)
