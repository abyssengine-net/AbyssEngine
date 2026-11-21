# Sounds and audio sources

Abyss plays sound with [Kira](https://github.com/tesselode/kira), through the buses of your game's mix. This page covers sound files, the Audio Source and Audio Listener, and playing sounds from code. For buses, see [Buses and effects](mixer.md).

## Sound files

A sound clip is a WAV, OGG Vorbis, MP3 or FLAC file in your assets. Drop it on an Audio Source's **Clip** slot, or load it from code by its key.

### Import settings

Pick a sound in the Project panel to see its import settings in the Inspector.

| Property | Description |
| --- | --- |
| **Force To Mono** | Mixes the channels into one. The sound is half as big, and the same from both sides. |
| **Load Type** | **Decompress On Load** (the default) decodes the whole clip, so it plays right away but uses the most memory. **Compressed In Memory** decodes as it plays. **Streaming** reads from the file as it plays, for music and other long sounds. |
| **Compression Format** | **As Encoded** (the default) uses the file as it is. **Vorbis**, **ADPCM** and **PCM** encode it into the cache, and the build packs that. |
| **Quality** | For Vorbis, from 1 (smallest) to 100 (closest to the file). The default is 70. |
| **Sample Rate Setting** | **Preserve Sample Rate** keeps the file's rate. **Override Sample Rate** resamples to the **Sample Rate** you pick, from 8,000 to 48,000 Hz. |

A line under the settings shows the size before and after import. Click **Apply** to import with the new settings, or **Revert** to go back. The original file plays until the new import is done.

In a web build, every clip is decoded whole whatever its **Load Type**.

### Listen in the Inspector

The Inspector shows the sound's waveform, a row for each channel. Click **Play** to play it, or click the waveform to play from that point. The loop button plays it over and over.

## Audio Source

An **Audio Source** plays a clip from its entity. Choose **Entity ▸ Audio ▸ Audio Source**, or add one with **Add Component**.

| Property | Description |
| --- | --- |
| **Clip** | The sound clip it plays. |
| **Output** | The bus it plays on. The default is **Master** (see [Buses and effects](mixer.md)). |
| **Mute** | Silences it while it keeps playing. |
| **Play On Awake** | Plays when the game starts, or when the entity spawns during play. On by default. |
| **Looping** | Plays again from the start each time it ends. |
| **Volume** | From 0 (silent) to 1 (the clip as it is). |
| **Pitch** | Speed, and so pitch, from 0.05 to 3. At 2 it's an octave up and twice as fast. |
| **Stereo Pan** | From -1 (left) to 1 (right). |
| **Spatial Blend** | From 0, a 2D sound heard the same anywhere, to 1, a 3D sound that pans and falls off with distance. The default is 0. |
| **Volume Rolloff** | **Logarithmic** or **Linear** (see [Sound in the world](#sound-in-the-world)). |
| **Min Distance** | Within this distance, the sound is at full volume. The default is 1. |
| **Max Distance** | Past this distance, the sound gets no quieter. The default is 500. |

A playing sound follows changes to these fields right away, also during Play.

When you select an Audio Source, the Scene panel draws **Min Distance** and **Max Distance** as two light blue spheres. Drag the dots on them to change the distances.

## Audio Listener

Sound is heard from the first entity with an **Audio Listener**, facing the way it faces. It has no fields. If no entity has one, sound is heard from the game's first camera.

The Main Camera of a scene made from the **Basic** or **2D** template, or from the Project panel, has an Audio Listener. To hear the world from where the player's character stands, move it to the character.

## Sound in the world

A 3D sound pans by which side of the listener it's on, and gets quieter with distance:

| Rolloff | Description |
| --- | --- |
| **Logarithmic** | Falls fast near the sound, then slowly, down to its volume at the maximum distance. |
| **Linear** | Falls in a straight line, from full volume at the minimum distance to silence at the maximum. |

**Spatial Blend** sets how much of this applies. An Audio Source starts at 0, so raise it to place the sound in the world. A sound your code plays at a point or on an entity starts at 1.

## Play sounds from code

Play and control sounds through `world.Audio`. In a flow, use `flow.World.Audio`. A plugin's systems use `schedule.World`.

### Load a clip

Make the sound Addressable and load it by its key (see [Keys in code](../concepts/assets.md#keys-in-code)). A flow can wait for the clip to arrive:

```csharp
AudioClipId hit = flow.Assets.LoadAudioClip(Addresses.Audio.Hit);   // audio/hit.wav
await flow.Loaded(hit);
```

You don't have to wait. A sound you play while its clip is loading starts once the clip arrives. Loads are counted, and `Release` gives one back.

### Play a sound

Each of these plays a clip and returns its `Sound` right away:

```csharp
Sound music = world.Audio.Play(theme, new PlayOptions { Loop = true, Volume = 0.5f, FadeIn = 2f, Bus = "Music" });
Sound boom = world.Audio.PlayAt(explosion, position, new PlayOptions { MaxDistance = 60f });
Sound hum = world.Audio.PlayOn(car, motor, new PlayOptions { Loop = true });
```

| Method | Plays the clip |
| --- | --- |
| `Play(clip, options)` | As a 2D sound |
| `PlayAt(clip, position, options)` | At a point in the world |
| `PlayOn(entity, clip, options)` | On an entity, following it, and stopping if the entity goes |

Leave out `PlayOptions` to play the clip once, as it is, on Master:

| Option | Description | Default |
| --- | --- | --- |
| `Volume` | From 0 (silent) to 1 (the clip as it is) | 1 |
| `Pitch` | Speed, and so pitch | 1 |
| `Pan` | From -1 (left) to 1 (right) | 0 |
| `Loop` | Plays again from the start each time it ends | `false` |
| `FadeIn` | Seconds to come up from silence | 0 |
| `Start` | Seconds into the clip where it starts | 0 |
| `Bus` | The bus's name, or `null` for Master | `null` |
| `SpatialBlend` | In the world, how much of a 3D sound it is | 1 |
| `MinDistance`, `MaxDistance` | In the world, where it's at full volume, and past where it gets no quieter | 1, 500 |
| `Rolloff` | In the world, `Rolloff.Logarithmic` or `Rolloff.Linear` | `Logarithmic` |

Sounds you play in the same frame start together. A sound on a bus the mix doesn't have plays on Master, and the log says so.

### Control a sound

A `Sound` is plain data, so you can keep one in a component or a resource. Change it while it plays:

```csharp
world.Audio.SetVolume(music, 0.2f, fade: 1f);     // from 0 to 1, over a second
world.Audio.SetPitch(hum, 1.4f, fade: 0.5f);
world.Audio.Pause(music, fadeOut: 0.3f);
world.Audio.Resume(music, fadeIn: 0.3f);
world.Audio.Stop(music, fadeOut: 3f);

bool playing = world.Audio.IsPlaying(hum);        // playing, or waiting for its clip
double at = world.Audio.PositionOf(music);        // seconds into its clip
```

`StateOf(sound)` returns `Waiting`, `Playing`, `Paused` or `Stopped`. `SetLooping` turns looping on or off.

### Play an Audio Source from code

`Play(entity)` plays the entity's Audio Source as its fields say, and stops what it played before. Turn **Play On Awake** off for a source that plays only when your code asks. `SoundOf(entity)` returns the sound it plays, or played last:

```csharp
Sound opened = world.Audio.Play(door);           // the door's Audio Source
world.Audio.Stop(world.Audio.SoundOf(radio), fadeOut: 0.5f);
```

### From Rust

Rust systems play sound through the `GameAudio` system parameter, which takes a clip by its path. Here `Struck` is a component of the game's own:

```rust
use abyss_ffi::{GameAudio, PlayOptions};
use bevy_ecs::prelude::*;
use bevy_transform::components::GlobalTransform;

fn chime(audio: GameAudio, struck: Query<&GlobalTransform, Added<Struck>>) {
    for at in &struck {
        audio.play_at("audio/chime.ogg", at.translation(), PlayOptions { pitch: 1.2, ..PlayOptions::default() });
    }
}
```

`GameAudio` also has `play`, `play_on`, `play_source`, `stop`, `pause`, `resume`, `set_volume`, `set_pitch` and `is_playing`. A clip played by its path still has to reach the build, by being Addressable or used in a scene. See [Rust in a game](../concepts/rust.md).

## Sound, pause and the game's time

In the editor, sounds pause when you pause the game, and stop when you press Stop. **Mute Audio**, in the Game panel's row, silences the game. In code, call `world.Audio.SetMuted(true)`.

Sounds play at their own speed whatever the game's time scale, unless their bus follows it (see [Follow the time scale](mixer.md#follow-the-time-scale)).

## In the Scripting API

- [WorldAudio](../../api/abyss.core.worldaudio.md): what `world.Audio` gives.
- [PlayOptions](../../api/abyss.core.playoptions.md) and [Rolloff](../../api/abyss.core.rolloff.md): how a sound is played.
- [Sound](../../api/abyss.core.sound.md) and [SoundState](../../api/abyss.core.soundstate.md): a sound, and its state.
- [AudioClipId](../../api/abyss.core.audioclipid.md) and [AudioAddress](../../api/abyss.core.audioaddress.md): a loaded clip, and its key.
- [AudioLoadType](../../api/abyss.core.audioloadtype.md) and [AudioCompression](../../api/abyss.core.audiocompression.md): how a clip is kept and encoded.

## See also

- [Buses and effects](mixer.md)
- [Assets, identities and addresses](../concepts/assets.md)
- [Rust in a game](../concepts/rust.md)
