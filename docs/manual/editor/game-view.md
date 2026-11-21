# The Game view

The Game view shows your game through the cameras in its scene, even when the game isn't playing. Open it with **Window ▸ Game** (Ctrl+2), or press Play.

## The toolbar

| Control | Description |
| --- | --- |
| Size list | **Automatic**, or a screen size. See [The size the game is drawn at](#the-size-the-game-is-drawn-at). |
| Rotate | Switches the size between portrait and landscape. |
| Language | The language the game plays in. **Pseudo** tests text before it's translated, and **Pseudo RTL** tests right-to-left text. Shown when the game is localized. See [Strings](../localization/strings.md) and [Numbers, dates and right-to-left](../localization/formats.md). |
| **Add-ons** | **Attached**, or **To Download** to play as a new player who has none. Shown when the game has add-on groups. See [Trying add-ons on your computer](../concepts/assets.md#trying-add-ons-on-your-computer). |
| **Maximize on Play** | Fills the editor with the game while it plays. |
| Record | Records a video. The arrow beside it holds the settings. See [Videos](#videos). |
| Camera | Takes a screenshot. The arrow beside it holds the settings. See [Screenshots](#screenshots). |
| **Mute Audio** | Silences the game. |

If no camera draws, the panel shows **No cameras rendering**. If no camera is a 2D camera, the toolbar shows **No 2D camera: sprites are not drawn**. To add one, choose **Camera ▸ Camera 2D** in the Hierarchy. See [2D cameras](../2d/cameras-2d.md).

## The size the game is drawn at

**Automatic** draws the game at the size of the panel. Choose a size from the list to draw the game at that many pixels, with black bars around it. The game's UI is laid out for that size.

| Group | Sizes |
| --- | --- |
| Desktop | 1280 × 720 HD, 1920 × 1080 Full HD, 2560 × 1440 QHD, 3840 × 2160 4K, 1920 × 1200, 2560 × 1600, 3440 × 1440 Ultrawide |
| Tablets | 2064 × 2752 iPad Pro 13″, 1640 × 2360 iPad 10.9″, 1600 × 2560 Galaxy Tab S9 |
| Mobiles | 1080 × 1920, 1080 × 2400 Pixel 7, 1179 × 2556 iPhone 15, 750 × 1334 iPhone SE |

Tablet and mobile sizes are portrait. Click **Rotate** for landscape.

To add your own size:

1. Choose **Custom...**.
2. Type a width and height, from 16 to 8192 pixels.
3. Click **Add**.

You can keep up to eight custom sizes. Click **×** beside one to remove it. Screenshots and videos use the same list.

Mouse positions are in the game's own pixels, wherever the picture sits in the panel.

## Maximize on Play

With **Maximize on Play** on, the game fills the editor while it plays, below the menu bar and the Play, Pause and Step buttons. Stop puts every panel back. A Game panel you've torn off into its own window stays there.

## Mute Audio

**Mute Audio** silences the game's sounds, which keep playing. It also silences the Inspector's sound preview. Videos still record the game's sound.

## The keyboard and the mouse

The game gets the keyboard and mouse while the Game panel has focus. Click in the game to give it focus, or click another panel to take it back. Play gives focus to the Game panel. Gamepads reach the game whenever it plays.

While the game has focus, it gets the Scene view's tool keys and F1. These editor shortcuts still work:

| Shortcut | Action |
| --- | --- |
| Ctrl+P | Play |
| Ctrl+Shift+P | Pause |
| Ctrl+Alt+P | Step |
| F12 | Take a screenshot |
| Shift+F12 | Record a video |

If your game locks or hides the cursor, the Game panel holds it while it has focus. Press Escape to release it, and click in the game to lock it again. See [Devices](../input/devices.md).

## Screenshots

Press F12, or click the camera, to take a screenshot of the Game view. It works whether the game plays or not. On a Mac, press fn+F12 unless macOS uses the F keys as standard function keys. The game also sees F12 when it has focus.

The arrow beside the camera holds these settings:

| Property | Description |
| --- | --- |
| **Resolution** | **Automatic** uses the Game view's size. You can also choose a size from the size list, or your own. |
| **Supersample** | **1×**, **2×** or **4×**. Draws the game larger and scales it down for smoother edges. |
| **Save** | **Save to File**, **Save and Copy**, or **Copy Only** to paste without a file. |
| **Format** | **PNG**, or **JPEG** for smaller files. |

**Take Screenshot** takes one. The folder button beside it shows the last screenshot in your file manager.

Screenshots are named after the game and the time, such as `DressUpMe 2026-11-07 14-32-05.png`, and saved outside the project:

| System | Folder |
| --- | --- |
| Windows | `Pictures\AbyssEngine\<game>` |
| macOS | `~/Pictures/AbyssEngine/<game>` |
| Linux | `AbyssEngine/<game>` in your Pictures folder |

To change the folder, set **Folder** under **Screenshots** in **Edit ▸ Preferences...**. **Use Default** resets it. The status line shows where each screenshot went.

## Videos

Press Shift+F12, or click Record, to record the game. On a Mac, press Shift+fn+F12. If the game isn't playing, it starts. To stop, press Record or Shift+F12 again, or stop the game.

The arrow beside Record holds these settings:

| Property | Description |
| --- | --- |
| **Resolution** | **Automatic** uses the Game view's size when recording starts. You can also choose a size from the size list, or your own. |
| **Frame Rate** | **24**, **30** or **60** frames per second. The default is 60. |
| **Quality** | **Low**, **Medium** or **High**. Medium is 12 Mbit/s at 1920 × 1080 and 60 fps. Low is half that, and High is double. |
| **Timing** | **Steady** advances game time one video frame per frame, so the video is smooth but the game may run slower, with sound 1/20 of a second late. **As It Plays** records in real time, dropping or repeating frames. |
| **The game's sound** | Records the game's sound, without the editor's. |

**Record** starts or stops a video. The folder button beside it shows the last video in your file manager.

While recording, the Game view stays at the video's size. A paused game isn't recorded.

Videos are MP4 files with H.264 video and AAC sound, named after the game and the time, and saved outside the project:

| System | Folder |
| --- | --- |
| Windows | `Videos\AbyssEngine\<game>` |
| macOS | `~/Movies/AbyssEngine/<game>` |

To change the folder, set **Folder** under **Videos** in **Edit ▸ Preferences...**.

## Notes

- Linux can't record video yet.
- On an N edition of Windows, install the Media Feature Pack to record video.
- The editor remembers the size, **Maximize on Play** and **Mute Audio** when you close it.

## In the Scripting API

- [GameCursor](../../api/abyss.core.gamecursor.md): the cursor your game locks or hides.

## See also

- [The Scene view](scene-view.md)
- [Devices](../input/devices.md)
- [Build and run your game](../getting-started/build.md)
