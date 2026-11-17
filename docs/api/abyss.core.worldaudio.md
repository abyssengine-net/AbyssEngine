# WorldAudio

Struct in `Abyss.Core`, from `Abyss.Core`.

Sound, as a game plays it from its code: a clip played as a 2D sound, at a place in the world, or on an entity, and each sound asked to stop, pause, resume or change. What [`World.Audio`](abyss.core.world.md#audio) gives.

```csharp
public readonly struct WorldAudio
```

## Remarks

**A sound is given its [`Sound`](abyss.core.sound.md) at once** and starts at the next frame its clip has landed by; sounds asked for in one frame start together.

**A 3D sound** pans by its side of the listener and falls off with distance by [`PlayOptions.Rolloff`](abyss.core.playoptions.md#rolloff) between [`PlayOptions.MinDistance`](abyss.core.playoptions.md#mindistance) and [`PlayOptions.MaxDistance`](abyss.core.playoptions.md#maxdistance), as much as [`PlayOptions.SpatialBlend`](abyss.core.playoptions.md#spatialblend) says. It is heard from the first entity with an `AudioListener`, else from the game's first camera.

**An entity's `AudioSource`** plays its clip on the entity at play start where it plays on awake, and whenever [`WorldAudio.Play`](abyss.core.worldaudio.md#play-1) asks, following what it says as that changes.

**Every sound plays on a bus of the game's mix** ([`AudioMix`](abyss.core.audiomix.md)): Master, or the one its options or its Audio Source's Output name. Code turns and mutes a bus by name until play ends.

In the editor, sounds pause while play is paused and stop when it stops.

## Constructors

### WorldAudio

```csharp
public WorldAudio(World world)
```

Sound, as a game plays it from its code: a clip played as a 2D sound, at a place in the world, or on an entity, and each sound asked to stop, pause, resume or change. What [`World.Audio`](abyss.core.world.md#audio) gives.

**Parameters**

- `world`: The world it plays in.

**A sound is given its [`Sound`](abyss.core.sound.md) at once** and starts at the next frame its clip has landed by; sounds asked for in one frame start together.

**A 3D sound** pans by its side of the listener and falls off with distance by [`PlayOptions.Rolloff`](abyss.core.playoptions.md#rolloff) between [`PlayOptions.MinDistance`](abyss.core.playoptions.md#mindistance) and [`PlayOptions.MaxDistance`](abyss.core.playoptions.md#maxdistance), as much as [`PlayOptions.SpatialBlend`](abyss.core.playoptions.md#spatialblend) says. It is heard from the first entity with an `AudioListener`, else from the game's first camera.

**An entity's `AudioSource`** plays its clip on the entity at play start where it plays on awake, and whenever [`WorldAudio.Play`](abyss.core.worldaudio.md#play-1) asks, following what it says as that changes.

**Every sound plays on a bus of the game's mix** ([`AudioMix`](abyss.core.audiomix.md)): Master, or the one its options or its Audio Source's Output name. Code turns and mutes a bus by name until play ends.

In the editor, sounds pause while play is paused and stop when it stops.

## Properties

### IsMuted

```csharp
public bool IsMuted { get; }
```

Whether every sound the game plays is muted; see [`WorldAudio.SetMuted`](abyss.core.worldaudio.md#setmuted). Never in a world with no sound.

## Methods

### Play

```csharp
public Sound Play(AudioClipId clip, PlayOptions? options = null)
```

Plays a clip as a 2D sound, heard the same wherever the listener is.

**Parameters**

- `clip`
- `options`

**Exceptions**

- `AbyssException`: The id names no clip, or the world has no sound.

### PlayAt

```csharp
public Sound PlayAt(AudioClipId clip, Vector3 position, PlayOptions? options = null)
```

Plays a clip at a point in the world.

**Parameters**

- `clip`
- `position`
- `options`

**Exceptions**

- `AbyssException`: The id names no clip, or the world has no sound.

### PlayOn

```csharp
public Sound PlayOn(ulong entity, AudioClipId clip, PlayOptions? options = null)
```

Plays a clip on an entity, following it as it moves and stopping if it goes.

**Parameters**

- `entity`
- `clip`
- `options`

**Exceptions**

- `AbyssException`: The id names no clip, the entity does not exist, or the world has no sound.

### Play

```csharp
public Sound Play(ulong entity)
```

Plays the `AudioSource` on an entity, as it says, stopping what it played before; the sound it will be, which [`WorldAudio.SoundOf`](abyss.core.worldaudio.md#soundof) gives too.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: The id packs no entity, or the world has no sound.

### SoundOf

```csharp
public Sound SoundOf(ulong entity)
```

The sound the `AudioSource` on an entity plays, or played last; none for one that has played none.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: The id packs no entity.

### SetMuted

```csharp
public void SetMuted(bool muted)
```

Mutes every sound the game plays, which go on silent, or lifts the mute: the editor's Mute Audio.

**Parameters**

- `muted`

### HasBus

```csharp
public bool HasBus(string name)
```

Whether the game's mix has a bus called `name`, as it is written.

**Parameters**

- `name`

### SetBusVolume

```csharp
public void SetBusVolume(string bus, float decibels)
```

Turns the bus called `bus` to `decibels`, held from -80 to +6 so minus infinity silences it, until play ends; a bus the mix has not is said in the log, and a volume that is no number changes nothing.

**Parameters**

- `bus`
- `decibels`

### SetBusVolumeLinear

```csharp
public void SetBusVolumeLinear(string bus, float linear)
```

Turns the bus called `bus` to `linear`, a share of the whole from 0, silent, to 1, its fader at zero decibels, until play ends: what a settings menu's slider gives; see [`Decibels.FromLinear`](abyss.core.decibels.md#fromlinear).

**Parameters**

- `bus`
- `linear`

### SetBusMute

```csharp
public void SetBusMute(string bus, bool muted)
```

Mutes the bus called `bus`, or lifts its mute, until play ends; a bus the mix has not is said in the log.

**Parameters**

- `bus`
- `muted`

### SetBusBypass

```csharp
public void SetBusBypass(string bus, bool bypassed)
```

Bypasses the effects of the bus called `bus`, each turned dry, or lifts it, until play ends: what its B button does. A bus the mix has not is said in the log.

**Parameters**

- `bus`
- `bypassed`

### SetBusEffectEnabled

```csharp
public void SetBusEffectEnabled(string bus, int index, bool on)
```

Ticks the effect `index` of the bus called `bus` on or off, the top one 0, until play ends; one off is turned dry. A bus or an effect there is not is said in the log.

**Parameters**

- `bus`
- `index`
- `on`

### SetBusEffect

```csharp
public void SetBusEffect(string bus, int index, BusEffectValue value, float amount, float fade = 0)
```

Turns the setting `value` of the effect `index` of the bus called `bus`, the top one 0, to `amount`, in the setting's own unit and kept to its range, over `fade` seconds, until play ends: a Low Pass's cutoff lowered as the camera goes under water.

**Parameters**

- `bus`
- `index`
- `value`
- `amount`
- `fade`

A bus or an effect there is not, a setting its kind has not, and a Delay's [`BusEffectValue.Time`](abyss.core.buseffectvalue.md), which is set as the bus's tracks are made, change nothing, and the log says so.

### BusLevels

```csharp
public IReadOnlyList<BusLevel> BusLevels()
```

How loud each bus has been since this was last asked, in the mix's order: the loudest sample of each channel as it leaves its fader. Empty in a world with no sound.

### Stop

```csharp
public void Stop(Sound sound, float fadeOut = 0)
```

Stops a sound, fading it out over `fadeOut` seconds. One that is over is asked nothing.

**Parameters**

- `sound`
- `fadeOut`

### Pause

```csharp
public void Pause(Sound sound, float fadeOut = 0)
```

Pauses a sound, fading it out over `fadeOut` seconds.

**Parameters**

- `sound`
- `fadeOut`

### Resume

```csharp
public void Resume(Sound sound, float fadeIn = 0)
```

Resumes a paused sound, fading it in over `fadeIn` seconds.

**Parameters**

- `sound`
- `fadeIn`

### SetVolume

```csharp
public void SetVolume(Sound sound, float volume, float fade = 0)
```

Makes a sound this loud, from 0 to 1, over `fade` seconds.

**Parameters**

- `sound`
- `volume`
- `fade`

### SetPitch

```csharp
public void SetPitch(Sound sound, float pitch, float fade = 0)
```

Makes a sound this fast and high, 1 as its clip is, over `fade` seconds.

**Parameters**

- `sound`
- `pitch`
- `fade`

### SetLooping

```csharp
public void SetLooping(Sound sound, bool looping)
```

Has a sound loop from now on, or end where its clip does.

**Parameters**

- `sound`
- `looping`

### PositionOf

```csharp
public double PositionOf(Sound sound)
```

How many seconds into its clip a sound is, playing or paused; zero for one that has not started or is over.

**Parameters**

- `sound`

### StateOf

```csharp
public SoundState StateOf(Sound sound)
```

How far along a sound is.

**Parameters**

- `sound`

### IsPlaying

```csharp
public bool IsPlaying(Sound sound)
```

Whether a sound is playing, or waiting for its clip to start.

**Parameters**

- `sound`
