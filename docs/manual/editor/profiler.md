# The Profiler

The Profiler shows where each frame's time goes, so you can find what makes your game slow. Open it with **Window ▸ Profiler**.

## Record frames

While **Record** is on, the Profiler records every frame, both in Play and while you edit. It keeps the last 300 frames. The Clear button deletes them, and Follow selects each new frame as it arrives. To record a built game instead, see [Profile a built game](#profile-a-built-game).

## The kinds of time

| Kind | Description |
| --- | --- |
| **Scripts** | Your C#, with each system and flow by its name, the sections you timed in them, the commands the systems recorded, your other code the engine ran, such as your UI classes, and the engine's own C# steps. |
| **Physics** | The physics packages' 2D or 3D step. |
| **Engine** | Bevy's schedules, such as Update and PostUpdate, each with Bevy's systems that ran in it, without your C#. **Extract** copies what the render thread draws. |
| **Editor** | The editor's own work. |
| **Waiting** | Time between frames, waiting for the display, the render thread and system events. |

## The graph

The graph has a bar per frame, stacked by kind. Dashed lines mark 60 and 30 frames per second. The orange line is the render thread. A mark over a bar means C# collected garbage in that frame. Click a bar to select its frame.

## The selected frame

The left side shows each kind's time for the selected frame, in milliseconds, and the memory C# allocated. Untick a kind to hide it from the graph.

The table under the graph breaks the frame down by kind, largest first. Click a row's arrow to open it. Bevy's systems show by their function's name, with the crate they come from dimmed after it. Your flows show by their name, with **flow** dimmed after it: the time their code ran in the frame, and how many times it went on after an await. The engine's own C# steps show with **engine** dimmed after them, such as **UI**, which shows your UI documents, hears their events and reads their bindings, **Async code**, which checks what your code waits for, and **Scenes**, which loads the scenes your game asked for.

Your other code that the engine runs shows by its class's name under the step that ran it, with how it ran dimmed after it:

| Dimmed | Your code |
| --- | --- |
| **shown**, **hidden** | A UI class's `Shown` or `Hidden`. |
| **heard** | A UI class handling an event, such as a click. |
| **bound** | The bindings of a UI class's document, read. |
| **async** | What follows an await outside a flow, such as in a UI class's async handler. It shows at the top, as a flow does. |
| **started** | A plugin's `Started`. |
| **before first scene** | What a plugin's `BeforeFirstScene` runs after an await. |
| **export** | A method of yours that the page, Java or Swift called, by its class and name. |
| **event** | Your handlers of an engine event, such as `world.Application.InBackgroundChanged`. |

What the engine does for your code shows under it with **engine** dimmed after it, such as **Templates made** for the templates a UI class added. The function an `Until` checks counts as the code that waits on it. **The rest** is the time none of these account for, which is next to nothing. The **Render thread** row opens to its parts, each with the systems that ran in it.

| Column | Description |
| --- | --- |
| **Total** | Its time in the frame. |
| **Self** | Its time that none of the rows under it account for. |
| **Calls** | How many times a system, flow or section ran, including fixed steps. |
| **C# allocated** | Memory a system, flow or section allocated. Yellow when above zero. |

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

The section shows in yellow under the system or flow that ran it, with its time, calls and allocations. A section opened inside another shows under that one, and one opened outside any system or flow shows under **Scripts**. While the Profiler isn't recording, a section costs almost nothing.

A section on a thread of your own, such as in a `Task.Run`, shows under **Background threads**, after **Render thread**. Its time isn't part of the frame. It's what those threads did during the frame, added up, so it can be longer than the frame. A section still running when the frame ends counts up to the end, and the rest counts in the frames after. Its call counts in the frame it ends. A section in a `Parallel = true` system's slices shows under the system, with its time added up over the threads that ran the slices.

Sections time what each frame does. To time work that takes several frames, such as loading a level, use a `Stopwatch` and log the result.

## Profile a built game

A built game can run faster or slower than in the editor, and a phone much slower than your computer. To see its own frames:

1. In **File ▸ Build Settings…**, pick the game's profile and tick **Profiler**.
2. Click **Build And Run**.

The Profiler shows the game once it connects. The list at the left of the toolbar says what is profiled, such as **SM A165F · Orbit**, with the platform dimmed in its menu. Pick **Editor** to record the editor again, or pick another game that is connected. When the game closes, the Profiler goes back to the editor.

A built game's frames have no **Editor** kind. The time the game takes to send its frames to the editor shows as **Profiler** under **Engine**. The GPU button records the game's GPU, where its graphics API has GPU times.

| Platform | How the game reaches the editor |
| --- | --- |
| Windows, macOS and Linux | On this computer. |
| Web | From the browser on this computer. |
| Android | Over the USB cable, through adb, so the phone needs no network. |
| iOS Simulator | On this Mac. |
| iPhone and iPad | Over the network, at this Mac's address there. iOS asks whether the game may reach the local network the first time: allow it, then click **Build And Run** again. Your firewall may ask whether the editor may accept connections: allow it on private networks. |

Only a game that Build And Run started connects. Leave **Profiler** off for the builds you ship: without it, nothing of the Profiler is in the build, and a section costs nothing.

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
