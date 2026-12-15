# The Game view

The Game view shows your game through the cameras in its scene, even when the game isn't playing. Open it with **Window ▸ Game** (Ctrl+2), or press Play.

## The toolbar

| Control | Description |
| --- | --- |
| Size list | **Automatic**, or a screen size. See [The size the game is drawn at](#the-size-the-game-is-drawn-at). |
| Rotate | Switches the size between portrait and landscape. |
| Language | The language the game plays in. **Pseudo** tests text before it's translated. Shown when the game is localized. See [Strings](../localization/strings.md). |
| **Add-ons** | **To Download** plays as a new player who has no add-ons. Shown when the game has add-on groups. See [Trying add-ons on your computer](../concepts/assets.md#trying-add-ons-on-your-computer). |
| **Maximize on Play** | Fills the editor with the game while it plays. |
| Record | Records a video. |
| Camera | Takes a screenshot. |
| **Mute Audio** | Silences the game. |

If the toolbar shows **No 2D camera: sprites are not drawn**, choose **Camera ▸ Camera 2D** in the Hierarchy. See [2D cameras](../2d/cameras-2d.md).

## The size the game is drawn at

**Automatic** draws the game at the size of the panel. Choose a desktop, tablet or phone size from the list to draw the game at that many pixels, with black bars around it. The game's UI is laid out for that size.

To add your own size:

1. Choose **Custom...**.
2. Type a width and height.
3. Click **Add**.

## The keyboard and the mouse

The game gets the keyboard and mouse while the Game panel has focus. Click in the game to give it focus, or click another panel to take it back. The editor's Play (Ctrl+P) and Pause (Ctrl+Shift+P) shortcuts still work.

If your game locks or hides the cursor, press Escape to release it, and click in the game to lock it again. See [Devices](../input/devices.md).

## Screenshots

Press F12, or click the camera, to take a screenshot of the Game view. On a Mac, press fn+F12. The arrow beside the camera holds these settings:

| Property | Description |
| --- | --- |
| **Resolution** | **Automatic** uses the Game view's size, or choose a size from the size list. |
| **Supersample** | Draws the game larger and scales it down for smoother edges. |
| **Save** | **Save to File**, **Save and Copy**, or **Copy Only**. |
| **Format** | **PNG**, or **JPEG** for smaller files. |

Screenshots are saved outside the project, in `AbyssEngine/<game>` in your Pictures folder. To change the folder, set **Folder** under **Screenshots** in **Edit ▸ Preferences...**.

## Videos

Press Shift+F12, or click Record, to record the game. On a Mac, press Shift+fn+F12. If the game isn't playing, it starts. To stop, press Record or Shift+F12 again, or stop the game.

The arrow beside Record holds its settings:

| Property | Description |
| --- | --- |
| **Resolution** | **Automatic** uses the Game view's size when recording starts, or choose a size from the size list. |
| **Frame Rate** | **24**, **30** or **60** frames per second. |
| **Quality** | **Low**, **Medium** or **High**. |
| **Timing** | **Steady** gives a smooth video, but the game may run slower. **As It Plays** records in real time, dropping or repeating frames. |
| **The game's sound** | Records the game's sound, without the editor's. |
| **The mouse cursor** | Draws the mouse cursor into the video, as your system shows it, wherever it is over the game. It isn't drawn while the game hides or locks the cursor. |

Videos are MP4 files, saved outside the project in `AbyssEngine/<game>` in your Videos folder, or Movies on macOS. To change the folder, set **Folder** under **Videos** in **Edit ▸ Preferences...**.

On Linux, the editor records with GStreamer and its base and good plugins. Videos are MP4 files if GStreamer also has an H.264 and an AAC encoder, such as those in its bad and libav plugins, and WebM files otherwise. On an N edition of Windows, install the Media Feature Pack to record video.

## In the Scripting API

- [GameCursor](../../api/abyss.core.gamecursor.md): the cursor your game locks or hides.

## See also

- [The Scene view](scene-view.md)
- [Devices](../input/devices.md)
- [Build and run your game](../getting-started/build.md)
