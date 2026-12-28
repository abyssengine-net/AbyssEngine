# The Profiler

The Profiler shows where each frame's time goes, so you can find what makes your game slow. Open it with **Window ▸ Profiler**.

## Record frames

While **Record** is on, the Profiler records every frame, both in Play and while you edit. It keeps the last 300 frames. The Clear button deletes them, and Follow selects each new frame as it arrives. Built games don't record anything.

## The kinds of time

| Kind | Description |
| --- | --- |
| **Scripts** | Your C#, with each system by its name, the sections you timed in it, the commands they recorded, and your other code. |
| **Physics** | The physics packages' 2D or 3D step. |
| **Engine** | Bevy's schedules, such as Update and PostUpdate, each with Bevy's systems that ran in it, without your C#. **Extract** copies what the render thread draws. |
| **Editor** | The editor's own work. |
| **Waiting** | Time between frames, waiting for the display, the render thread and system events. |

## The graph

The graph has a bar per frame, stacked by kind. Dashed lines mark 60 and 30 frames per second. The orange line is the render thread. A mark over a bar means C# collected garbage in that frame. Click a bar to select its frame.

## The selected frame

The left side shows each kind's time for the selected frame, in milliseconds, and the memory C# allocated. Untick a kind to hide it from the graph.

The table under the graph breaks the frame down by kind, largest first. Click a row's arrow to open it. Bevy's systems show by their function's name, with the crate they come from dimmed after it. The **Render thread** row opens to its parts, each with the systems that ran in it.

| Column | Description |
| --- | --- |
| **Total** | Its time in the frame. |
| **Self** | Its time that none of the rows under it account for. |
| **Calls** | How many times a system or section ran, including fixed steps. |
| **C# allocated** | Memory a system or section allocated. Yellow when above zero. |

## GPU time

Turn on the GPU button next to Record to record the GPU's time as well. A second graph shows under the first, stacked by kind of GPU work, with dashed lines at 120 and 60 frames per second. A second table shows beside the frame's table.

The GPU table has a row per camera, named by what it draws to, such as **Game view**, **Scene view** or **Render texture**, with the camera's name dimmed after it. A camera opens to its kinds of work, and each kind opens to the passes that did it. **Shared** is work done once for every camera, such as getting meshes ready to draw.

| Kind | Description |
| --- | --- |
| **Shadows** | The lights' shadow maps. |
| **Prepass** | Depth and normals drawn before the colors, and meshes culled and placed. |
| **Opaque** | Opaque meshes and sprites, with their lighting, ambient occlusion, reflections and 2D lights. |
| **Sky and clouds** | The sky, the atmosphere, clouds, fog lighting and sun shafts. |
| **Transparent** | Transparent meshes and sprites. |
| **Post-processing** | Tonemapping, bloom, anti-aliasing and other effects, and scaling the picture to the screen. |
| **UI** | The interface. |
| **Other** | Everything else, and a camera's time that none of its passes account for. |

The **Triangles** column shows how many triangles each pass drew, where the graphics driver can count them. GPU times arrive a few frames after their frame, so Follow selects a slightly older frame while the GPU is recorded.

GPU times need Vulkan or DirectX 12. On Metal, the Profiler says there are no GPU times and has no GPU button. While the GPU is recorded, each camera draws on one thread, so the render thread can take a little longer.

## Time a part of your code

To see which part of a system takes the time, wrap it in a section:

```csharp
using (Profiler.Section("Pathfinding"))
{
    brain.Path = FindPath(position.Value, brain.Goal);
}
```

The section shows in yellow under the system that ran it, with its time, calls and allocations. A section opened inside another shows under that one, and one opened outside any system shows under **Scripts**. While the Profiler isn't recording, a section costs almost nothing.

## Find what is slow

- A slow system is near the top of **Scripts**. Find it by the name you gave it. See [Writing a system](../concepts/csharp.md#writing-a-system).
- To find the slow part of a system, time its parts with sections.
- A spike with a garbage mark is a collection. Look for systems with **C# allocated** in yellow, and make them allocate less.
- A frame that spends most of its time in **Waiting** is waiting for the display or the render thread.

## In the Scripting API

- [Schedule](../../api/abyss.core.schedule.md#add): adding systems by the names the Profiler shows.
- [Profiler](../../api/abyss.core.profiler.md#section): timing a part of your code.

## See also

- [Performance](../scripting/performance.md)
- [Writing a system](../concepts/csharp.md#writing-a-system)
