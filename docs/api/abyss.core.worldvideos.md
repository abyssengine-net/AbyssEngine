# WorldVideos

Struct in `Abyss.Core`, from `Abyss.Core`.

The world's Video Players, from code: their videos played, held, sought and stopped, their sound tracks muted and set, and sounds played along with them.

```csharp
public readonly struct WorldVideos
```

## Remarks

A Video Player plays an MP4 into a render texture, which a material, a sprite or a UI image shows. Its video's sound tracks are heard through the engine's audio, on its Output bus, from where it is; each can be muted or set louder or softer on its own, and a track the file does not play by default starts muted. Track settings are kept for the player, so a track muted before its video starts stays muted as it does, until code plays another video on it. An addressable video has a key the build writes, `Addresses.Cutscenes.Intro`, which [`WorldVideos.Play`](abyss.core.worldvideos.md#play-1) plays, with a key for each of its sound tracks: `Addresses.Cutscenes.Intro.Tracks.Music`.

A sound kept apart from its video plays along with it: an Audio Source whose Video names the player, or a clip [`WorldVideos.AddSound`](abyss.core.worldvideos.md#addsound) adds. It starts as the video reaches it, holds, seeks and stops with the video, and keeps in step with it. Every call takes the entity the Video Player is on.

## Constructors

### WorldVideos

```csharp
public WorldVideos(World world)
```

The world's Video Players, from code: their videos played, held, sought and stopped, their sound tracks muted and set, and sounds played along with them.

**Parameters**

- `world`: The world the players are in.

A Video Player plays an MP4 into a render texture, which a material, a sprite or a UI image shows. Its video's sound tracks are heard through the engine's audio, on its Output bus, from where it is; each can be muted or set louder or softer on its own, and a track the file does not play by default starts muted. Track settings are kept for the player, so a track muted before its video starts stays muted as it does, until code plays another video on it. An addressable video has a key the build writes, `Addresses.Cutscenes.Intro`, which [`WorldVideos.Play`](abyss.core.worldvideos.md#play-1) plays, with a key for each of its sound tracks: `Addresses.Cutscenes.Intro.Tracks.Music`.

A sound kept apart from its video plays along with it: an Audio Source whose Video names the player, or a clip [`WorldVideos.AddSound`](abyss.core.worldvideos.md#addsound) adds. It starts as the video reaches it, holds, seeks and stops with the video, and keeps in step with it. Every call takes the entity the Video Player is on.

## Methods

### Play

```csharp
public void Play(ulong player)
```

Plays the player's video from its start, as soon as it is found; what it played before stops.

**Parameters**

- `player`

**Exceptions**

- `AbyssException`: The entity has no Video Player.

### Play

```csharp
public void Play(ulong player, VideoAddress video)
```

Plays `video` on the player from its start, as soon as it is found: the player's Video is it from then on, and what it played before stops. Its sound tracks as code set them for another video are forgotten.

**Parameters**

- `player`: The entity the Video Player is on.
- `video`: The video's key: `Addresses.Cutscenes.Intro`.

**Exceptions**

- `ArgumentException`: No video has the key's address.
- `AbyssException`: The entity has no Video Player.

### Pause

```csharp
public void Pause(ulong player)
```

Holds the player's video where it is.

**Parameters**

- `player`

**Exceptions**

- `AbyssException`: The entity has no Video Player.

### Resume

```csharp
public void Resume(ulong player)
```

Plays on the player's video from where it is held; one at its end, or not playing, from its start.

**Parameters**

- `player`

**Exceptions**

- `AbyssException`: The entity has no Video Player.

### Stop

```csharp
public void Stop(ulong player)
```

Stops the player's video; its picture stays where it was drawn.

**Parameters**

- `player`

**Exceptions**

- `AbyssException`: The entity has no Video Player.

### Seek

```csharp
public void Seek(ulong player, double seconds)
```

Moves the player's video to `seconds` from its start, playing or held as it was.

**Parameters**

- `player`
- `seconds`

**Exceptions**

- `AbyssException`: The entity has no Video Player.

### StateOf

```csharp
public VideoState StateOf(ulong player)
```

Whether the player's video plays.

**Parameters**

- `player`

**Exceptions**

- `AbyssException`: The entity has no Video Player.

### IsPlaying

```csharp
public bool IsPlaying(ulong player)
```

Whether the player's video is playing, or waiting to.

**Parameters**

- `player`

**Exceptions**

- `AbyssException`: The entity has no Video Player.

### TimeOf

```csharp
public double TimeOf(ulong player)
```

How far into its video the player is, in seconds.

**Parameters**

- `player`

**Exceptions**

- `AbyssException`: The entity has no Video Player.

### LengthOf

```csharp
public double LengthOf(ulong player)
```

How long the player's video is, in seconds; 0 until it is found.

**Parameters**

- `player`

**Exceptions**

- `AbyssException`: The entity has no Video Player.

### SizeOf

```csharp
public Vector2 SizeOf(ulong player)
```

The size of the player's video's picture, in pixels; zero until it is found.

**Parameters**

- `player`

**Exceptions**

- `AbyssException`: The entity has no Video Player.

### TrackCountOf

```csharp
public int TrackCountOf(ulong player)
```

How many sound tracks the player's video has; 0 until it is found.

**Parameters**

- `player`

**Exceptions**

- `AbyssException`: The entity has no Video Player.

### TrackOf

```csharp
public VideoTrack? TrackOf(ulong player, int track)
```

One of the player's video's sound tracks, by its place among them in the file; null until its video is found.

**Parameters**

- `player`
- `track`

**Exceptions**

- `AbyssException`: The entity has no Video Player, or its video has no such track.

### TrackOf

```csharp
public VideoTrack? TrackOf(ulong player, VideoTrackKey track)
```

One of the player's video's sound tracks, by its key: `Addresses.Cutscenes.Intro.Tracks.Music`; null until its video is found.

**Parameters**

- `player`
- `track`

**Exceptions**

- `AbyssException`: The entity has no Video Player, or its Video is another than the key's.

### SetTrackMuted

```csharp
public void SetTrackMuted(ulong player, int track, bool muted)
```

Mutes one of the player's video's sound tracks, or lets it be heard; kept for the player whether its video plays yet or not.

**Parameters**

- `player`
- `track`
- `muted`

**Exceptions**

- `AbyssException`: The entity has no Video Player, or its video has no such track.

### SetTrackMuted

```csharp
public void SetTrackMuted(ulong player, VideoTrackKey track, bool muted)
```

Mutes one of the player's video's sound tracks by its key, `Addresses.Cutscenes.Intro.Tracks.Music`, or lets it be heard; kept as [`WorldVideos.SetTrackMuted`](abyss.core.worldvideos.md#settrackmuted) is.

**Parameters**

- `player`
- `track`
- `muted`

**Exceptions**

- `AbyssException`: The entity has no Video Player, or its Video is another than the key's.

### SetTrackVolume

```csharp
public void SetTrackVolume(ulong player, int track, float volume)
```

Sets how loud one of the player's video's sound tracks is, from 0, silent, to 1, as the file has it; kept for the player as [`WorldVideos.SetTrackMuted`](abyss.core.worldvideos.md#settrackmuted) is.

**Parameters**

- `player`
- `track`
- `volume`

**Exceptions**

- `AbyssException`: The entity has no Video Player, or its video has no such track.

### SetTrackVolume

```csharp
public void SetTrackVolume(ulong player, VideoTrackKey track, float volume)
```

Sets how loud one of the player's video's sound tracks is by its key, `Addresses.Cutscenes.Intro.Tracks.Music`, from 0, silent, to 1, as the file has it.

**Parameters**

- `player`
- `track`
- `volume`

**Exceptions**

- `AbyssException`: The entity has no Video Player, or its Video is another than the key's.

### AddSound

```csharp
public VideoSound AddSound(ulong player, AudioClipId clip, double at = 0, PlayOptions? options = null)
```

Plays a clip along with the player's video, as a 2D sound, starting `at` seconds into the video: started as the video reaches it, and held, sought and stopped with it. What it is, to take it away by.

**Parameters**

- `player`
- `clip`
- `at`
- `options`

**Exceptions**

- `AbyssException`: The entity has no Video Player, the clip id names no clip, or the world has no sound.

### AddSoundOn

```csharp
public VideoSound AddSoundOn(ulong player, ulong entity, AudioClipId clip, double at = 0, PlayOptions? options = null)
```

Plays a clip along with the player's video as [`WorldVideos.AddSound`](abyss.core.worldvideos.md#addsound) does, heard from an entity in the world.

**Parameters**

- `player`
- `entity`
- `clip`
- `at`
- `options`

**Exceptions**

- `AbyssException`: The entity has no Video Player, the clip id names no clip, the entity heard from does not exist, or the world has no sound.

### RemoveSound

```csharp
public bool RemoveSound(VideoSound sound)
```

Takes away a sound played along with a video, stopping it; whether it was there.

**Parameters**

- `sound`
