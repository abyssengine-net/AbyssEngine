# Sounds and audio sources

Abyss plays sound with [Kira](https://github.com/tesselode/kira), through the buses of your game's mix (see [Buses and effects](mixer.md)).

## Sound files

A sound clip is a WAV, OGG Vorbis, MP3 or FLAC file in your assets. Drop it on an Audio Source's **Clip** slot, or load it from code by its key.

### Import settings

| Property | Description |
| --- | --- |
| **Force To Mono** | Mixes the channels into one, half as big. |
| **Load Type** | **Decompress On Load** (the default) decodes the whole clip and uses the most memory. **Compressed In Memory** decodes as it plays. **Streaming** reads the file as it plays, for long sounds. |
| **Compression Format** | **As Encoded** (the default) uses the file as it is. **Vorbis**, **ADPCM** and **PCM** encode it into the cache, and the build packs that. |
| **Quality** | For Vorbis, from 1 (smallest) to 100 (closest to the file). The default is 70. |
| **Sample Rate Setting** | **Preserve Sample Rate** keeps the file's rate. **Override Sample Rate** resamples to the **Sample Rate** you pick. |

Click **Apply** to import with new settings. In a web build, every clip is decoded whole whatever its **Load Type**.

## Audio Source

An **Audio Source** plays a clip from its entity. Choose **Entity ▸ Audio ▸ Audio Source**, or add one with **Add Component**.

| Property | Description |
| --- | --- |
| **Clip** | The sound clip it plays. |
| **Output** | The [bus](mixer.md) it plays on. The default is **Master**. |
| **Mute** | Silences it while it keeps playing. |
| **Play On Awake** | Plays when the game starts or the entity spawns. On by default. |
| **Looping** | Plays again from the start each time it ends. |
| **Volume** | From 0 (silent) to 1 (the clip as it is). |
| **Pitch** | Speed, and so pitch, from 0.05 to 3. At 2 it's an octave up. |
| **Stereo Pan** | From -1 (left) to 1 (right). |
| **Spatial Blend** | From 0 (the default), a 2D sound, to 1, a 3D sound that pans and falls off with distance. |
| **Volume Rolloff** | **Logarithmic** falls fast near the sound, then slowly. **Linear** falls in a straight line to silence. |
| **Min Distance**, **Max Distance** | Within the first, the sound is at full volume. Past the second, it gets no quieter. The defaults are 1 and 500. |
| **Video** | A [Video Player](../graphics/videos.md#sound-kept-apart-from-the-video) it plays along with: it starts, pauses, seeks and stops with the video, whatever its Play On Awake says. |
| **Video Start** | Where in the video its clip starts, in seconds. |

When you select an Audio Source, the Scene panel draws its two distances as spheres, with dots you drag to change them.

## Audio Listener

Sound is heard from the first entity with an **Audio Listener**, facing the way it faces. If no entity has one, sound is heard from the game's first camera. A new scene's Main Camera has one. To hear the world from where the player's character stands, move it to the character.

## Play sounds from code

Play and control sounds through `world.Audio`. In a flow, use `flow.World.Audio`. A plugin's systems use `schedule.World`. Make the sound Addressable and load it by its key (see [Keys in code](../concepts/assets.md#keys-in-code)):

```csharp
AudioClipId hit = flow.Assets.LoadAudioClip(Addresses.Audio.Hit);   // audio/hit.wav
await flow.Loaded(hit);
```

You don't have to wait. A sound you play while its clip is loading starts once the clip arrives. `Release` gives a load back.

To pick the sound in the Inspector instead, give your component an `AudioClipRef` field and drop the sound on its slot. Load it with `flow.Assets.LoadAudioClip(weapon.Fire)`. The sound doesn't need to be Addressable: a build packs every sound a scene's fields name.

### Play a sound

Each of these returns the `Sound` it plays:

```csharp
Sound music = world.Audio.Play(theme, new PlayOptions { Loop = true, Volume = 0.5f, FadeIn = 2f, Bus = "Music" });
Sound boom = world.Audio.PlayAt(explosion, position, new PlayOptions { MaxDistance = 60f });
Sound hum = world.Audio.PlayOn(car, motor, new PlayOptions { Loop = true });
```

`Play` plays a 2D sound, `PlayAt` plays at a point in the world, and `PlayOn` follows an entity and stops if it goes. Leave out `PlayOptions` to play the clip once, as it is, on Master:

| Option | Description |
| --- | --- |
| `Volume`, `Pitch`, `Pan`, `Loop` | As on an Audio Source. |
| `FadeIn` | Seconds to come up from silence. |
| `Start` | Seconds into the clip where it starts. |
| `Bus` | The bus's name, or `null` for Master. |
| `SpatialBlend`, `MinDistance`, `MaxDistance`, `Rolloff` | As on an Audio Source, for a sound in the world. `SpatialBlend` is 1 there by default. |

### Control a sound

A `Sound` is plain data, so you can keep one in a component or a resource:

```csharp
world.Audio.SetVolume(music, 0.2f, fade: 1f);     // from 0 to 1, over a second
world.Audio.Pause(music, fadeOut: 0.3f);
world.Audio.Resume(music, fadeIn: 0.3f);
world.Audio.Stop(music, fadeOut: 3f);
bool playing = world.Audio.IsPlaying(hum);        // playing, or waiting for its clip
```

`SetPitch`, `SetLooping`, `PositionOf` and `StateOf` change and read the rest of a sound. `world.Audio.Play(entity)` plays the entity's Audio Source, and `SoundOf(entity)` returns the sound it plays. Turn **Play On Awake** off for a source that plays only when your code asks.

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

In the editor, sounds pause when you pause the game, and stop when you press Stop. **Mute Audio**, in the Game panel's row, silences the game, as does `world.Audio.SetMuted(true)`. Sounds play at their own speed whatever the game's time scale, unless their bus [follows it](mixer.md#follow-the-time-scale).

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
