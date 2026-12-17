# WorldVideoPreviews

Struct in `Abyss.Core`, from `Abyss.Core`.

The editor's own videos: a video file anywhere, no asset of the game's, played into a paint texture the editor's panels draw, as the Package Manager plays a store page's video.

```csharp
public readonly struct WorldVideoPreviews
```

## Remarks

Each is decoded by the platform's decoders and drawn as a Video Player's video is, but on the real clock, so it plays whether the game plays, is held or is edited; its sound is heard as a 2D sound. Each is known by the paint texture it is shown in, which shows its last picture once it is closed. A game's executable has none: every call there fails with `AbyssStatus.NotInBuiltGame`.

## Constructors

### WorldVideoPreviews

```csharp
public WorldVideoPreviews(World world)
```

The editor's own videos: a video file anywhere, no asset of the game's, played into a paint texture the editor's panels draw, as the Package Manager plays a store page's video.

**Parameters**

- `world`: The world that plays them.

Each is decoded by the platform's decoders and drawn as a Video Player's video is, but on the real clock, so it plays whether the game plays, is held or is edited; its sound is heard as a 2D sound. Each is known by the paint texture it is shown in, which shows its last picture once it is closed. A game's executable has none: every call there fails with `AbyssStatus.NotInBuiltGame`.

## Methods

### Open

```csharp
public VideoPreviewStatus Open(uint texture, string file)
```

Plays the video in `file` in the paint texture `texture` from its start, as soon as its first picture comes, in place of what played there; says what the file holds.

**Parameters**

- `texture`: The paint texture it is shown in, which batches name.
- `file`: The file's whole path: an MP4, H.264 with AAC sound.

**Exceptions**

- `AbyssException`: The file cannot be read or holds no picture, or in a game's executable (`AbyssStatus.NotInBuiltGame`).

### Play

```csharp
public void Play(uint texture)
```

Plays on the video in `texture` from where it is held; one at its end from its start.

**Parameters**

- `texture`

**Exceptions**

- `AbyssException`: No video plays there.

### Pause

```csharp
public void Pause(uint texture)
```

Holds the video in `texture` where it is, its picture shown.

**Parameters**

- `texture`

**Exceptions**

- `AbyssException`: No video plays there.

### Seek

```csharp
public void Seek(uint texture, double seconds)
```

Moves the video in `texture` to `seconds` from its start, playing or held as it was.

**Parameters**

- `texture`
- `seconds`

**Exceptions**

- `AbyssException`: No video plays there.

### Close

```csharp
public void Close(uint texture)
```

Stops the video in `texture`, its decoder and its sound let go of; its last picture stays shown there. One not there is nothing.

**Parameters**

- `texture`

### StatusOf

```csharp
public VideoPreviewStatus StatusOf(uint texture)
```

Where the video in `texture` is.

**Parameters**

- `texture`

**Exceptions**

- `AbyssException`: It could not be played on, saying why.
