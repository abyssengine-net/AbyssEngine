# The editor's windows

A tour of the editor's panels, menus and shortcuts, and where its settings are.

## The default layout

The **Hierarchy** is on the left, with **Scene** and **Game** as tabs beside it. The **Inspector** fills the right side. **Project**, **Logs**, **Audio** and **Animator** are tabs along the bottom.

Drag a panel's tab to dock it somewhere else, or out of the editor into its own window. The **Window** menu opens a closed panel again, and **Window ▸ Reset Layout** restores the default layout.

## The menus

**File ▸ Refresh** (Ctrl+R) rebuilds your scripts. **Tools** holds commands your code and packages add, and packages add windows under their name in the **Window** menu. The Play controls are in the middle of the menu bar, and the [Build Profile](build.md#build-profiles) picked is at its right end. **Sign In** is at the right end of the status bar along the bottom. See [Sign in](install.md#sign-in). Escape closes an open menu, a right-click menu or a list, before anything under it hears the key.

## The manual from the editor

In the **Inspector**, the **?** in a component's header opens its page. F1 opens the page of whatever is under the pointer. Your own component shows a **?** once it names a page (see [Declaring a component](../concepts/csharp.md#declaring-a-component)).

## Play, Pause and Step

| Button | Shortcut | Description |
| --- | --- | --- |
| **Play** | Ctrl+P | Plays the game in the **Game** panel. Press it again to stop. |
| **Pause** | Ctrl+Shift+P | Holds the game on one frame. |
| **Step** | Ctrl+Alt+P | Moves a paused game on by one frame. |

While the game plays, the editor is tinted orange. Changes you make during Play are undone when you stop.

## The panels

Ctrl+1 to Ctrl+9 open Scene, Game, Inspector, Hierarchy, Project, Animation, Sprite Editor, Audio and Animator, in that order. Ctrl+Shift+C opens Logs.

### Scene

Your view of the scene through the editor's camera. Hold the right mouse button and press W, A, S and D to fly, and press F to frame the selection. W, E, R and T pick the Move, Rotate, Scale and Rect tools. See [Move around](../editor/scene-view.md#move-around).

### Game

The game, seen through its cameras. See [The Game view](../editor/game-view.md).

### Hierarchy

The entities of each open scene, as a tree. See [The Hierarchy](../editor/hierarchy.md).

### Inspector

The selected entity's components, or a selected file's import settings. See [The Inspector](../editor/inspector.md).

### Project

Your project's files. Drag files in from your file manager to copy them into the project. See [The Project panel](../editor/project-panel.md).

### Logs

Messages from the editor, the engine and your code. The **Info**, **Warning** and **Error** filters each show a count, and the search box keeps the lines that contain what you type. **Collapse** shows a message that repeats once, with how many times it was said. Click a line to see all of it. Double-click a line that names a file, such as a stack trace or a build error, to open the file at that line; its details list each file it names as a link. Files open at their line in Visual Studio Code.

### Other panels

| Panel | Description |
| --- | --- |
| [**Audio**](../audio/mixer.md) | The game's audio buses as a mixer. |
| [**Animator**](../animation/animator.md) | The selected entity's animator controller. |
| [**Animation**](../animation/clips.md) | Animation clips on a timeline. |
| [**Sprite Editor**](../2d/sprites.md) | Cuts an image into sprites. |
| [**Tile Palette**](../2d/tilemaps.md) | The tiles of the selected Tilemap. |
| [**Style Sheets**](../ui/style-sheets.md) | The rules of a UI document's style sheets. |
| [**Profiler**](../editor/profiler.md) | Where each frame's time goes. |
| [**Version Control**](../editor/version-control.md) | Your changes, commits and branches in Git. |

## Settings windows

| Window | Open with | Contents |
| --- | --- | --- |
| **Project Settings** | **Edit ▸ Project Settings…** | Your game's settings, such as Player, Input and Layers, saved in `settings/`. |
| **Preferences** | **Edit ▸ Preferences…** | Your own settings, such as scene [backups](../concepts/scenes-and-prefabs.md#backups). |
| [**Build Settings**](build.md) | **File ▸ Build Settings…** (Ctrl+Shift+B) | The scenes in the build and the platform. |
| [**Package Manager**](../packages/using.md) | **Window ▸ Package Manager** | Install, update and remove packages. |
| [**Addressables**](../concepts/assets.md) | **Window ▸ Addressables** | The assets your code loads by name. |

## On a Mac

The menus are in the macOS menu bar, after the **Abyss Engine** menu with About, **Preferences…** (⌘,) and Quit.

Cmd takes the place of Ctrl in every shortcut. Redo is ⌘⇧Z, Delete is ⌘⌫, and Enter renames. F1 and F12 are fn+F1 and fn+F12, unless macOS uses the F keys as standard function keys.

## See also

- [Your first project](first-project.md)
- [The Scene view](../editor/scene-view.md)
- [The Inspector](../editor/inspector.md)
- [Build and run your game](build.md)
