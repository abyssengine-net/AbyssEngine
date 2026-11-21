# The Profiler

The Profiler shows where each frame's time goes, so you can find what makes your game slow. Open it with **Window ▸ Profiler**.

## Record frames

While the Profiler is open and **Record** is on, it records every frame, both in Play and while you edit. It keeps the last 300 frames. **Record** is on by default. Closing the panel stops recording, but a Profiler tab behind another tab keeps recording.

| Control | Description |
| --- | --- |
| **Record** | Records each frame. It's red while recording. |
| Clear | Deletes the recorded frames. |
| Arrows | Select the previous or next frame. |
| Follow | Selects each new frame as it arrives. |

The bar also shows the selected frame's number, its time, its frames per second, and the render thread's time.

Built games don't record anything.

## The kinds of time

Each frame's time is split into five kinds:

| Kind | Description |
| --- | --- |
| **Scripts** | Your C#: each system by its name, the commands they recorded, and your other code, including async code. |
| **Physics** | The physics packages' 2D or 3D step. |
| **Engine** | Bevy's schedules, such as Update and PostUpdate, without your C#. Your Rust schedules are named. |
| **Editor** | The editor's own work. |
| **Waiting** | Time between frames, waiting for the display, the render thread and system events. |

The render thread draws one frame while the main thread runs the next, so its time is shown separately.

## The graph

The graph has a bar per frame, newest on the right, stacked by kind. Dashed lines at **16.7 ms** and **33.3 ms** mark 60 and 30 frames per second, and bars are cut off at 40 ms. The orange line is the render thread. A mark over a bar means C# collected garbage in that frame.

Click or drag on the graph to select a frame. This stops Follow. Click Follow or Clear to follow the newest frame again.

## The selected frame

The left side shows each kind's time for the selected frame, in milliseconds. Untick a kind to hide it from the graph. **Render thread** has its own checkbox. Under the kinds, **This frame** shows:

| Line | Description |
| --- | --- |
| **C# allocated** | Memory your systems allocated in the frame. Yellow when above zero. |
| **Collections** | C# garbage collections in the frame, by generation. |
| **Managed heap** | The size of the C# heap. |
| **Process** | The editor's memory. |
| **Entities** | Every entity in the world, including the engine's. |
| **Drawn** | Entities the renderer drew. |

The table under the graph breaks the frame down by kind, largest first. Click a row's arrow to open it. **Scripts** starts open, with a row per system.

| Column | Description |
| --- | --- |
| **Name** | The kind, system or schedule. |
| **Total** | Its time in the frame. |
| **Self** | Time in a kind that none of its rows account for. |
| **Calls** | How many times a system ran, including fixed steps. |
| **C# allocated** | Memory a system allocated. Yellow when above zero. |

The last row, **Render thread**, is split into **Assets and views**, **Window (waits for the display)**, **Queue, sort and prepare**, **Draw, submit and present**, and **Cleanup**. Its total includes the wait for the display, which the graph line leaves out.

## Find what is slow

- A slow system is near the top of **Scripts**. Find it by the name you gave it. See [Writing a system](../concepts/csharp.md#writing-a-system).
- A spike with a garbage mark is a collection. Look for systems with **C# allocated** in yellow, and make them allocate less.
- A frame that spends most of its time in **Waiting** is waiting for the display or the render thread.
- The editor's time is under **Editor**, so **Scripts**, **Physics** and **Engine** show your game's time.

## In the Scripting API

- [Schedule](../../api/abyss.core.schedule.md#add): adding systems by the names the Profiler shows.

## See also

- [Performance](../scripting/performance.md)
- [Writing a system](../concepts/csharp.md#writing-a-system)
