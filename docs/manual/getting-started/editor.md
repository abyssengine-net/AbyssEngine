# The editor's windows

A tour of the editor's panels, menus and shortcuts, and where its settings are.

## The default layout

| Where | Panels |
| --- | --- |
| Left | **Hierarchy** |
| Middle | **Scene** and **Game**, as tabs |
| Right, full height | **Inspector** |
| Bottom, under the Hierarchy and Scene | **Project**, **Logs**, **Audio** and **Animator**, as tabs |

Other panels open from the **Window** menu, or when you open something they edit.

Drag a panel's tab to dock it somewhere else, or out of the editor into its own window. To close a panel, click the button on its tab. The **Window** menu opens it again, and **Window ▸ Reset Layout** restores the default layout. The editor reopens as you left it, with its panels and settings windows.

The status line along the bottom shows what the editor is busy with, such as importing files or building.

## The menus

| Menu | Contents |
| --- | --- |
| **File** | New Scene, Open Scene, Save Scene, Save Scene As, Build Settings, Refresh (rebuilds your scripts) and Quit |
| **Edit** | Undo, Redo, Cut, Copy, Paste, Rename, Duplicate, Delete, Select All, Play, Pause, Step, Preferences and Project Settings |
| **Entity** | Create Empty, Create Empty Child, and the 3D Object, 2D Object, Light, Audio, Effects, UI and Camera menus |
| **Tools** | Commands added by your code and packages |
| **Window** | Every panel, Addressables, Package Manager, windows added by packages, and Reset Layout |
| **Help** | Manual (F1), Scripting API, and About with the editor's versions |

The Play controls are in the middle of the menu bar. **Sign In** is at its right end. See [Sign in](install.md#sign-in).

## The manual from the editor

**Help ▸ Manual** and **Help ▸ Scripting API** open this manual at your editor's version.

In the **Inspector**, the **?** at the right of a component's header opens the component's page. F1 opens the page of whatever is under the pointer, such as a component, a panel or a window. A built-in component without its own page opens [Components](../concepts/ecs.md#components).

Your own component shows a **?** once it names a page. See [Declaring a component](../concepts/csharp.md#declaring-a-component). An official package's component without its own page opens its Scripting API page.

## Play, Pause and Step

| Button | Shortcut | Description |
| --- | --- | --- |
| **Play** | Ctrl+P | Plays the game in the **Game** panel. Press it again to stop and put the scene back. |
| **Pause** | Ctrl+Shift+P | Holds the game on one frame. |
| **Step** | Ctrl+Alt+P | Moves a paused game on by one frame. While editing, it starts the game paused on its first frame. |

While the game plays, the editor is tinted dark orange. Changes you make during Play are undone when you stop.

## The panels

### Scene

Your view of the scene through the editor's camera. Click an entity to select it. The toolbar holds the Move, Rotate, Scale and Rect tools, snapping and the draw options. See [The Scene view](../editor/scene-view.md).

### Game

The game, seen through its cameras. The toolbar sets the size it's drawn at, and holds **Maximize on Play**, Record (Shift+F12), screenshots (F12) and **Mute Audio**. See [The Game view](../editor/game-view.md).

### Hierarchy

The entities of each open scene, as a tree. Drag a row onto another to make it a child. Right-click, or click **+**, to create an entity. See [The Hierarchy](../editor/hierarchy.md).

### Inspector

The selected entity's components, with **Add Component** at the bottom. For a file selected in the **Project** panel, it shows the file's import settings. See [The Inspector](../editor/inspector.md).

### Project

Your project's files, with folders on the left and the open folder's contents on the right. Drag files in from your file manager to copy them into the project. See [The Project panel](../editor/project-panel.md).

### Logs

Messages from the editor, the engine and your code. **Clear** is on the left. The **Info**, **Warning** and **Error** filters on the right each show a count. Click a line to see all of it.

### Other panels

| Panel | Description |
| --- | --- |
| **Audio** | The game's audio buses as a mixer. See [Buses and effects](../audio/mixer.md). |
| **Animator** | The selected entity's animator controller. See [The Animator](../animation/animator.md). |
| **Animation** | Animation clips on a timeline. See [Animation clips](../animation/clips.md). |
| **Sprite Editor** | Cuts an image into sprites. See [Sprites](../2d/sprites.md). |
| **Tile Palette** | The tiles of the selected Tilemap, to paint with. See [Tilemaps](../2d/tilemaps.md). |
| **Style Sheets** | The rules of a UI document's style sheets. See [Style sheets](../ui/style-sheets.md). |
| **Profiler** | Where each frame's time goes. See [The Profiler](../editor/profiler.md). |
| **Version Control** | Your changes, commits and branches in Git. See [Version Control](../editor/version-control.md). |

Packages can add windows under their name in the **Window** menu, such as **Window ▸ Navigation ▸ Navigation**.

## Shortcuts that open panels

| Panel | Shortcut |
| --- | --- |
| Scene | Ctrl+1 |
| Game | Ctrl+2 |
| Inspector | Ctrl+3 |
| Hierarchy | Ctrl+4 |
| Project | Ctrl+5 |
| Animation | Ctrl+6 |
| Sprite Editor | Ctrl+7 |
| Audio | Ctrl+8 |
| Animator | Ctrl+9 |
| Logs | Ctrl+Shift+C |

Style Sheets, Tile Palette, Profiler and Version Control have no shortcut. Open them from the **Window** menu.

## Moving around the Scene view

| Input | Action |
| --- | --- |
| Hold the right mouse button | Fly. Move the mouse to turn, W, A, S and D to move, E to go up and Q down. Hold Shift to go five times faster, and turn the wheel to change speed. |
| Alt + drag with the left button | Orbit around the pivot. |
| Drag with the middle button | Pan. |
| Alt + drag with the right button | Zoom. |
| Mouse wheel | Zoom toward the pivot, or toward the pointer with Alt. |
| Arrow keys | Move the camera while the Scene panel has focus. |
| F | Frame the selection. |
| 2 | Turn the 2D view on or off. |
| Keypad 5 | Switch between perspective and orthographic. |

The tools have keys too: W for Move, E for Rotate, R for Scale and T for Rect. Hold Ctrl while dragging a handle to snap it. See [Move around](../editor/scene-view.md#move-around).

## Settings windows

| Window | Open with | Contents |
| --- | --- | --- |
| **Project Settings** | **Edit ▸ Project Settings…** | Your game's settings, saved in `settings/` and shared with everyone on the project. Pages include Player, Input, Layers, Time, UI, Localization, Add-ons, Shader Variants, Version Control and Services (the [online project](../editor/online-projects.md)). Your code and packages can add pages. |
| **Preferences** | **Edit ▸ Preferences…** | Your own settings, such as the package registry folder, where screenshots and videos go, and scene [backups](../concepts/scenes-and-prefabs.md#backups). |
| **Build Settings** | **File ▸ Build Settings…** (Ctrl+Shift+B) | The scenes in the build, the platform, and **Build**. See [Build and run your game](build.md). |
| **Package Manager** | **Window ▸ Package Manager** | Install, update and remove packages. See [Using packages](../packages/using.md). |
| **Addressables** | **Window ▸ Addressables** | The assets your code loads by name, their groups, and **Build Packs**. See [Assets, identities and addresses](../concepts/assets.md). |

## On a Mac

The menus are in the macOS menu bar. The **Abyss Engine** menu holds About, **Preferences…** (⌘,) and Quit. File, Edit, Entity, Tools, Window and Help follow it.

Cmd takes the place of Ctrl in every shortcut. Redo is ⌘⇧Z, Delete is ⌘⌫, and Enter renames. F1 and F12 are fn+F1 and fn+F12, unless macOS is set to use the F keys as standard function keys.

## See also

- [Your first project](first-project.md)
- [The Scene view](../editor/scene-view.md)
- [The Inspector](../editor/inspector.md)
- [Build and run your game](build.md)
