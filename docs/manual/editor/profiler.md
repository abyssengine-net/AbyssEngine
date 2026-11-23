# The Profiler

The Profiler shows where each frame's time goes, so you can find what makes your game slow. Open it with **Window ▸ Profiler**.

## Record frames

While **Record** is on, the Profiler records every frame, both in Play and while you edit. It keeps the last 300 frames. The Clear button deletes them, and Follow selects each new frame as it arrives. Built games don't record anything.

## The kinds of time

| Kind | Description |
| --- | --- |
| **Scripts** | Your C#, with each system by its name, the commands they recorded, and your other code. |
| **Physics** | The physics packages' 2D or 3D step. |
| **Engine** | Bevy's schedules, such as Update and PostUpdate, without your C#. |
| **Editor** | The editor's own work. |
| **Waiting** | Time between frames, waiting for the display, the render thread and system events. |

## The graph

The graph has a bar per frame, stacked by kind. Dashed lines mark 60 and 30 frames per second. The orange line is the render thread. A mark over a bar means C# collected garbage in that frame. Click a bar to select its frame.

## The selected frame

The left side shows each kind's time for the selected frame, in milliseconds, and the memory C# allocated. Untick a kind to hide it from the graph.

The table under the graph breaks the frame down by kind, largest first. Click a row's arrow to open it.

| Column | Description |
| --- | --- |
| **Total** | Its time in the frame. |
| **Self** | Time in a kind that none of its rows account for. |
| **Calls** | How many times a system ran, including fixed steps. |
| **C# allocated** | Memory a system allocated. Yellow when above zero. |

## Find what is slow

- A slow system is near the top of **Scripts**. Find it by the name you gave it. See [Writing a system](../concepts/csharp.md#writing-a-system).
- A spike with a garbage mark is a collection. Look for systems with **C# allocated** in yellow, and make them allocate less.
- A frame that spends most of its time in **Waiting** is waiting for the display or the render thread.

## In the Scripting API

- [Schedule](../../api/abyss.core.schedule.md#add): adding systems by the names the Profiler shows.

## See also

- [Performance](../scripting/performance.md)
- [Writing a system](../concepts/csharp.md#writing-a-system)
