# Buses and effects

Every sound your game plays goes through its mix, a set of buses. Each bus has a fader, effects, and a bus it sends to. For playing sounds, see [Sounds and audio sources](sources.md).

## The mix

**Master** comes first and sends to the speakers. Every other bus sends to Master or to a bus before it. A typical game has a bus each for music, sound effects and the interface, so the player can set each volume.

The mix is saved in `settings/audio.json`, and a build packs it. A game with no `audio.json` has Master alone.

## The Audio panel

**Window ▸ Audio** (Ctrl+8) shows each bus as a strip, Master first. To add a bus:

1. Click **+ Add Bus** after the last strip. The new bus sends to Master.
2. Click its name to rename it. Your code plays on a bus by its name, so no two buses share one.
3. Under **Send**, pick the bus it sends to.

On each strip, **S**, **M** and **B** are [Solo, Mute and Bypass](#solo-mute-and-bypass), **+** adds an [effect](#effects), and the timer makes its sounds [follow the time scale](#follow-the-time-scale). Right-click a strip for **Reset Volume** and **Delete Bus**. You hear each change as you make it, whether or not the game is playing.

### Faders and meters

A fader goes from -80 dB to +6 dB. 0 dB, the bus as it is, is three quarters of the way up, and -6 dB, about half as loud, is halfway. Hold Ctrl while you drag to move by whole decibels. At -60 dB and below, the bus is silent. The meters show the loudest sample of each channel as it leaves the bus.

### Solo, Mute and Bypass

**M** silences the bus, and **S** solos it. While any bus is soloed, you hear only soloed buses, the buses between them and Master, and buses that send to them. **B** turns each of the bus's effects dry, so you hear the bus without them.

Solo and Mute are saved in the mix, so turn them off before you build.

### Follow the time scale

Click a bus's timer to make its sounds follow the game's time scale. They then play at their pitch times the time scale, and are held while it's zero. Buses that send to it follow too.

Usually sound effects follow the time scale, and music and interface sounds don't. Set the time scale with `world.Time.Scale` (see [Systems at a fixed rate](../concepts/ecs.md#systems-at-a-fixed-rate)).

## Effects

A bus runs its effects in the order its strip lists them, before its fader.

1. Click **+** on a strip and pick an effect. It goes at the bottom of the list.
2. Click its row to edit its settings in the Inspector.
3. Drag the row to move it in the list, or click its tick to turn it off.

| Effect | Description | Settings |
| --- | --- | --- |
| **Reverb** | A room's reverberation | **Room Size**, **Damping**, **Stereo Width**, **Mix** |
| **Low Pass**, **High Pass** | Removes what is above, or below, a frequency | **Cutoff**, **Resonance**, **Mix** |
| **EQ** | Raises or lowers the lows, a middle band and the highs | **Low Gain** at **Low Frequency**, **Mid Gain** at **Mid Frequency** with **Mid Width**, **High Gain** at **High Frequency** |
| **Delay** | An echo that feeds back into itself | **Time**, **Feedback**, **Mix** |
| **Compressor** | Turns down what is louder than a threshold | **Threshold**, **Ratio**, **Attack**, **Release**, **Makeup Gain**, **Mix** |
| **Distortion** | Clips what is driven past full scale | **Kind** (**Hard Clip** or **Soft Clip**), **Drive**, **Mix** |

Rest the pointer on a setting's name to see its range and default. **Mix** is how much of the effect's output you hear. Changing a Delay's **Time** rebuilds the mix, which stops what's playing.

## Buses from code

An Audio Source plays on the bus its **Output** names, and a sound your code plays on the bus `PlayOptions.Bus` names. A sound on a bus the mix doesn't have plays on Master, and the log says so.

Your code can change the mix while the game plays, by bus name. Changes last until play ends.

```csharp
Sound click = world.Audio.Play(clickClip, new PlayOptions { Bus = "UI" });
world.Audio.SetBusVolume("Music", -12f);          // in decibels, from -80 to +6
world.Audio.SetBusVolumeLinear("SFX", 0.5f);      // from 0, silent, to 1, the fader at 0 dB
world.Audio.SetBusMute("Music", true);
world.Audio.SetBusEffect("SFX", 0, BusEffectValue.Cutoff, 600f, fade: 0.5f);   // the first effect, a Low Pass
world.Audio.SetBusEffectEnabled("Music", 1, false);
```

Use `SetBusVolumeLinear` for a settings slider from 0 to 1. An effect is named by its bus and its place in the list, from 0, and a setting takes a value in its own unit. Set a Mix as a share from 0 to 1. You can't change a Delay's Time from code.

`BusLevels()` returns how loud each bus has been since you last asked, from 0 to 1 for each channel. Use it to draw your own meter, or to make something pulse with the music.

## In the Scripting API

- [WorldAudio](../../api/abyss.core.worldaudio.md): buses and their effects changed from code, and their levels read.
- [BusEffectKind](../../api/abyss.core.buseffectkind.md) and [BusEffectValue](../../api/abyss.core.buseffectvalue.md): the kinds of effect, and the settings code changes.
- [Decibels](../../api/abyss.core.decibels.md): volumes as decibels and as shares.
- [BusLevel](../../api/abyss.core.buslevel.md): how loud a bus has been.
- [AudioMix](../../api/abyss.core.audiomix.md) and [AudioBus](../../api/abyss.core.audiobus.md): the mix and its buses, as `settings/audio.json` holds them.

## See also

- [Sounds and audio sources](sources.md)
