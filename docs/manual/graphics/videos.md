# Videos

A Video Player plays an MP4 into a render texture, which a material, a sprite or a UI image shows. Use one for an intro, a cutscene, a TV in a room or a menu's moving background. Its sound plays through the game's audio, on a bus of the mix and from where the player is, and pauses with the game.

A game can also [record itself](#record-the-game) as an MP4, so players can keep and share a clip.

## Play a video

1. Put the `.mp4` in the project's `assets` folder.
2. In the **Project** panel, choose **+ ▸ Texture ▸ Render Texture**, and give it the video's size, such as 1280 by 720.
3. Drop the render texture on a material's texture slot, a sprite's image or a UI image.
4. Select an entity, choose **Add Component ▸ Video Player**, and drop the video on its **Video** slot and the render texture on its **Target Texture**.

Press **Play**. For a cutscene over the whole screen, show the render texture on a UI image that fills the screen.

Select a video in the **Project** panel to see how long it is, its picture's size and its sound tracks.

## Settings

| Setting | Description |
| --- | --- |
| **Video** | The MP4 it plays. |
| **Target Texture** | The render texture it draws the video into. The video is stretched to fill it, so give the texture the video's shape. |
| **Play On Awake** | Plays when the game starts or the entity spawns. On by default. |
| **Looping** | Plays again from the start each time it ends. |
| **Playback Speed** | 1 is the video as it is. Its sound plays faster or slower with it. |
| **Output** | The [bus](../audio/mixer.md) its sound plays on. The default is **Master**. |
| **Mute** | Plays its sound silently. |
| **Volume** | From 0 (silent) to 1 (the video as it is). |
| **Spatial Blend**, **Volume Rolloff**, **Min Distance**, **Max Distance** | As on an [Audio Source](../audio/sources.md): 0 is a 2D sound, 1 a 3D one heard from the player. |

A render texture with **Mipmaps** on keeps a video sharp without flickering on a surface seen from far away or at a slant, such as a screen across a room. Leave it off for a texture shown flat on the screen, such as a cutscene's UI image.

## Sound tracks

An MP4 can have several sound tracks: one for each language, or music, voices and effects apart. They all play at once, in step with each other and the picture. The file says which tracks play by default, and the others start muted. Select the video in the **Project** panel to see its tracks by number.

Mute a track, let one be heard, or set how loud it is, by its number:

```csharp
// The music on track 0, quieter; the voices in English on track 1 and in German on track 2.
world.Videos.SetTrackVolume(player, 0, 0.5f);
world.Videos.SetTrackMuted(player, 1, language != "en");
world.Videos.SetTrackMuted(player, 2, language != "de");
```

What you set is kept for the player, before its video starts or while it plays.

## Sound kept apart from the video

A sound you keep in a file of its own plays along with a video in two ways:

- **An Audio Source** whose **Video** names the Video Player. Its clip starts **Video Start** seconds into the video, and pauses, seeks, loops and stops with it. Its own settings place it: its bus, its volume and where it's heard from. It plays when the video does, whatever its **Play On Awake** says.
- **From code**, with `world.Videos.AddSound`:

```csharp
// A voice clip, loaded as any sound is, heard from 12.5 seconds into the video.
VideoSound added = world.Videos.AddSound(player, voice, at: 12.5);
// ...and later, to take it away:
world.Videos.RemoveSound(added);
```

A sound that falls more than a few hundredths of a second out of step with the video is moved back to where the video is.

## Videos by their keys

Tick **Addressable** on a video in the Inspector, and the build writes a key for it into your code, as for any [addressable asset](../concepts/assets.md#keys-in-code). A build packs an addressable video even when no scene names it, so code can play it:

```csharp
// The player's Video is the intro from now on.
world.Videos.Play(screen, Addresses.Cutscenes.Intro);
```

The video's key has a key for each of its sound tracks under `Tracks`, named after the track. A name that several tracks share is told apart by the track's language, such as `DialogueDeu`, or by its number, such as `Mono3`. A track named nothing is `Track` and its number.

```csharp
world.Videos.SetTrackMuted(screen, Addresses.Cutscenes.Intro.Tracks.Music, true);
world.Videos.SetTrackVolume(screen, Addresses.Cutscenes.Intro.Tracks.DialogueEng, 0.8f);
```

A track's key works only on a player whose Video is that video; on another, the call throws. Playing another video from code forgets what you set of the tracks.

## Videos from code

`world.Videos` takes the entity the Video Player is on.

| Member | Description |
| --- | --- |
| `Play`, `Stop` | Plays the video from its start, or another by its key, or stops it. Its last picture stays in the render texture. |
| `Pause`, `Resume` | Holds it where it is, or plays on. `Resume` plays a video at its end from its start. |
| `Seek` | Moves it to a time, in seconds, playing or held as it was. |
| `StateOf`, `IsPlaying` | `Stopped`, `Waiting` (until its first picture), `Playing`, `Paused` or `Ended`. |
| `TimeOf`, `LengthOf`, `SizeOf` | Where it is and how long it is, in seconds, and its picture's size in pixels. |
| `TrackCountOf`, `TrackOf` | Its sound tracks: each one's name, language, channels and whether it plays by default. |
| `SetTrackMuted`, `SetTrackVolume` | Mutes a track or sets how loud it is, by its number or its key. |
| `AddSound`, `AddSoundOn`, `RemoveSound` | Plays a clip along with the video, as a 2D sound or from an entity, and takes it away. |

```csharp
world.Videos.Play(intro);
// ...each frame after:
if (world.Videos.StateOf(intro) == VideoState.Ended)
{
    world.SceneLoader.Load(Scenes.Menu);
}
```

## Record the game

`world.StartRecording` records what the game's window shows, with its sound, into an MP4. In the editor it records the **Game** view, as its [Record button](../editor/game-view.md#videos) does.

```csharp
string path = Path.Combine(world.Preferences.Folder!, "clips", "last.mp4");
world.StartRecording(path, fps: 30, RecordingQuality.Medium, steady: false, sound: true);
// ...later:
world.StopRecording();
// ...each frame after, until the file is written:
if (world.FinishedRecording() is { } clip)
{
    ShowShareButton(clip.Written ? clip.Path : null);
}
```

| Argument | Description |
| --- | --- |
| `path` | The MP4 to write. Its folder is created. Save clips in `world.Preferences.Folder` (see [Player preferences](../scripting/preferences.md)), where every platform lets a game write. |
| `fps` | Pictures a second, up to 240. |
| `quality` | `Low`, `Medium` or `High`: how many bits a second the pictures take. |
| `steady` | Steps the game's clock one picture at a time, so the video is smooth however long a frame takes, and the game may run slower. Off, the game is recorded as it plays, dropping or repeating pictures. |
| `sound` | Keeps the game's sound, after its buses and before the master volume. |

- The window's size when recording starts is the video's size. A frame drawn after the window changes size, such as a phone turning, repeats the picture before it.
- A built game records its sound only as it plays, so `steady` with `sound` throws there. Record steady videos with sound from the editor.
- `world.Recording()` says whether a recording is running, and how many seconds it has kept. A recording takes a copy of each frame from the GPU, so expect it to cost some frame time, more at large window sizes.
- Games record on Windows (Media Foundation), macOS and iOS (AVFoundation) and Linux (GStreamer). Recording on Android and the web isn't supported yet.

## Formats and platforms

- An MP4 (`.mp4` or `.m4v`) with H.264 pictures and AAC sound plays everywhere videos play. H.265 and other formats play where the platform has a decoder for them.
- Videos are decoded by the platform's own decoders, on its hardware where it can. They play on Windows, decoded by Media Foundation, on macOS and iOS, decoded by AVFoundation, and on Android, decoded by MediaCodec. On an N edition of Windows, install the Media Feature Pack.
- A video is never loaded whole, so it can be as long as you need. A build puts each video in its pack as it is, uncompressed, and the game plays it from there, add-ons included.

## See also

- [Render textures](render-textures.md)
- [Sounds and audio sources](../audio/sources.md)
- [Mixer](../audio/mixer.md)
