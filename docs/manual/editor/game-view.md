# The Game view

The Game view shows your game as a player sees it, through the cameras in its scene. This page covers the size it is drawn at, Maximize on Play, Mute Audio, how the game gets the keyboard and mouse, and taking screenshots and videos of it. Open it with **Window ▸ Game** (Ctrl+2).

The Game view draws the game's cameras whether the game plays or not, so you see the scene as the game will start. Play opens the Game panel if it was closed and brings it to the front.

## The row along the top

| Control | What it does |
| --- | --- |
| The size, at the left end | **Automatic**, or a screen size to draw the game at; see [The size the game is drawn at](#the-size-the-game-is-drawn-at) |
| Rotate | Turns a size between portrait and landscape |
| The language, where the game is localized | The language the game plays in, **Pseudo** to try it before it is translated, or **Pseudo RTL** to try it right to left; see [Strings](../localization/strings.md) and [Numbers, dates and right-to-left](../localization/formats.md) |
| **Add-ons**, where the game has add-on groups | **Attached**, or **To Download** to play as a new player who has none yet; see [Trying add-ons on your computer](../concepts/assets.md#trying-add-ons-on-your-computer) |
| **Maximize on Play** | The game fills the editor while it plays |
| Record, and the arrow beside it | Records a video; the arrow sets how |
| The camera, and the arrow beside it | Takes a screenshot; the arrow sets how |
| **Mute Audio**, at the right end | Silences the game's sounds |

When no camera of the game draws, the panel says **No cameras rendering**. When some cameras draw but none of them is a 2D camera, so a sprite is not drawn, the row shows **No 2D camera: sprites are not drawn**; add one from the Hierarchy's **Camera ▸ Camera 2D** (see [2D cameras](../2d/cameras-2d.md)).

## The size the game is drawn at

**Automatic** draws the game at the panel's own size. Pick a size from the list to draw it at that many pixels, its interface laid out as a window of that size would show it, and the picture fitted into the panel with black bars round it. The list is grouped by the screens players have:

| Group | Sizes |
| --- | --- |
| Desktop | 1280 × 720 HD, 1920 × 1080 Full HD, 2560 × 1440 QHD, 3840 × 2160 4K, 1920 × 1200, 2560 × 1600, 3440 × 1440 Ultrawide |
| Tablets | 2064 × 2752 iPad Pro 13″, 1640 × 2360 iPad 10.9″, 1600 × 2560 Galaxy Tab S9 |
| Mobiles | 1080 × 1920, 1080 × 2400 Pixel 7, 1179 × 2556 iPhone 15, 750 × 1334 iPhone SE |

Each size shows its aspect ratio beside it. The tablets' and phones' sizes are portrait; **Rotate**, beside the list, turns a size to landscape and back.

**Custom...** takes a size you type, from 16 to 8192 pixels each way, and **Add** keeps it under **Custom** for next time, up to eight of them. The **×** beside one forgets it. The same list, custom sizes included, picks the size of screenshots and videos.

The game's mouse is measured in the game's own pixels, wherever its picture sits in the panel. The editor keeps the size you picked when it closes.

## Maximize on Play

With **Maximize on Play** on, the game fills the editor while it plays: under the menu bar, with Play, Pause and Step still there, and above the status line. Stop puts every panel back as it was, the Game panel's tab in front. Clicked while the game plays, it maximizes or restores at once. The Scene view's camera draws nothing while the game is maximized.

A Game panel torn off into a window of its own stays in that window. The editor keeps the setting when it closes.

## Mute Audio

**Mute Audio** silences the game's sounds, which go on playing; unmuted, they are heard again where they have got to. It silences the Inspector's preview of a sound clip too. It does not silence a video's sound: a video records all of the game's sound whatever Mute Audio says. The editor keeps the setting when it closes.

## The keyboard and the mouse

The playing game gets the keyboard and the mouse while the Game panel has the keyboard: click in the game to give it to it, or click another panel to take it back. Play gives it to the Game panel. A gamepad reaches the game whenever it plays.

While the game has the keyboard, the editor leaves the Scene view's tool keys and F1 to it. Ctrl+P, Ctrl+Shift+P and Ctrl+Alt+P still play, pause and step, and F12 and Shift+F12 still take screenshots and videos.

When your game locks or hides the cursor, as a game turned by the mouse does, the Game panel holds it while it has the keyboard. Escape lets it go, and a click in the game takes it again. See [Devices](../input/devices.md).

## Screenshots

Press F12, or click the camera, to take a screenshot of the game as the Game view draws it, whether the game plays or not. F12 works wherever the editor's keyboard is, except while you type. On a Mac's keyboard, whose F12 turns the volume up, press fn+F12, unless macOS is set to use the F keys as standard function keys. The game sees F12 too while it has the keyboard.

The arrow beside the camera sets how:

| Setting | What it does |
| --- | --- |
| **Resolution** | **Automatic**, the size the Game view draws the game at; or a size from the Game view's list, turned or not, or one of your own |
| **Supersample** | **1×**, **2×** or **4×**: the game is drawn that many times as wide and as high and scaled down, so edges and small detail come out smoother than the camera's own anti-aliasing makes them |
| **Save** | **Save to File**, **Save and Copy**, or **Copy Only**, to paste into a chat without a file |
| **Format** | **PNG**, or **JPEG**, smaller; grayed for Copy Only |

Under them, **Take Screenshot** takes one, and the folder button beside it shows the last screenshot in your file manager.

At another size, the game is laid out for that size first, its interface included, as a window of that size would show it, and the panel keeps its last picture for those few frames. The camera's own anti-aliasing is kept.

A screenshot is named after the game and when it was taken, `DressUpMe 2026-11-07 14-32-05.png`, and saved outside the project, so none ends up in its repository:

| System | Folder |
| --- | --- |
| Windows | `Pictures\AbyssEngine\<game>` |
| macOS | `~/Pictures/AbyssEngine/<game>` |
| Linux | Your Pictures folder, then `AbyssEngine/<game>` |

To keep them elsewhere, set **Folder** under **Screenshots** in **Edit ▸ Preferences...**; **Use Default** goes back. The status line says where each one went, or why none was taken, such as when no camera draws.

## Videos

Press Shift+F12, or click Record, to record a video of the game as it plays. On a Mac's keyboard, press Shift+fn+F12. If the game is not playing, it is played first. Record stays red while the video starts, records and is written, with how long it is so far beside it. Press it again, or Shift+F12, or Stop, to end it.

The arrow beside Record sets how:

| Setting | What it does |
| --- | --- |
| **Resolution** | **Automatic**, the size the Game view draws the game at as the video starts; or a size from the Game view's list, turned or not, or one of your own |
| **Frame Rate** | **24**, **30** or **60** pictures a second; 60 to begin with |
| **Quality** | **Low**, **Medium** or **High**: Medium is 12 million bits a second at 1920 × 1080 and 60, Low half of that and High twice |
| **Timing** | **Steady**: the game's clock moves a picture's time each frame, so the video is smooth however long a frame takes, and the game plays no faster than the video, slower where the machine is behind; its sound is heard a twentieth of a second late. **As It Plays**: the game as you play it, a frame quicker than the video's rate left out and a slower one shown again |
| **The game's sound** | Records all the sound the game makes, none of the editor's own |

Under them, **Record** starts or stops a video, and the folder button beside it shows the last video in your file manager.

While a video records, the Game view is held at the video's size, fitted into the panel. A paused game is not recorded, nor its sound.

A video is an MP4 file, with H.264 pictures and AAC sound, which every player and site takes. It is named after the game and when it started, and saved outside the project:

| System | Folder | Encoded by |
| --- | --- | --- |
| Windows | `Videos\AbyssEngine\<game>` | Media Foundation, on the graphics card where it can |
| macOS | `~/Movies/AbyssEngine/<game>` | AVFoundation |

Linux records no video yet: Record plays the game and says so. To keep videos elsewhere, set **Folder** under **Videos** in **Edit ▸ Preferences...**. On an N edition of Windows, which comes without Media Foundation, install the Media Feature Pack to record videos; without it, the editor runs and says why no video is made.

## In the Scripting API

- [GameCursor](../../api/abyss.core.gamecursor.md): the cursor locked or hidden by your game, which the Game panel holds.
