using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

using Abyss.Core;
using Abyss.Editor.Gui;

namespace Abyss.WindowDemo;

/// <summary>
/// A window with something drawn in it, opened and driven from C#.
/// </summary>
/// <remarks>
/// <para>
/// The smallest thing that exercises the whole arrangement end to end: the world is a Bevy app, a
/// window claims the frame loop, and the game's frame runs as a callback from inside it - building
/// a mesh, spawning entities, running a managed schedule that writes their transforms - all
/// through the same world Bevy is holding at the time, and all of it visible on screen.
/// </para>
/// <para>
/// It is a sample rather than a test because a window cannot be one. The platform builds its event
/// loop on the process's main thread, and a test harness does not run there.
/// </para>
/// <code>
/// dotnet run --project dotnet/samples/Abyss.WindowDemo
/// dotnet run --project dotnet/samples/Abyss.WindowDemo -- --frames 0   // until you close it
/// dotnet run --project dotnet/samples/Abyss.WindowDemo -- --cubes 4000
/// dotnet run --project dotnet/samples/Abyss.WindowDemo -- --nogui     // without the interface
/// dotnet run --project dotnet/samples/Abyss.WindowDemo -- --still     // the cubes standing still
/// </code>
/// </remarks>
internal static class Program
{
    /// <summary>
    /// The game's entry point, which on Windows must be <see cref="STAThreadAttribute"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>This attribute is not optional and the failure without it is obscure.</b> .NET puts the
    /// main thread in a multi-threaded COM apartment by default; winit's Windows backend calls
    /// <c>OleInitialize</c>, which requires a single-threaded one, and gets
    /// <c>RPC_E_CHANGED_MODE</c>. The result is a panic from inside the native library with a
    /// message about drag and drop, several layers from the cause.
    /// </para>
    /// <para>
    /// It is the same requirement WinForms and WPF have, for the same reason, so it is ordinary
    /// for a Windows desktop application - but a console-shaped game has no reason to expect it,
    /// which is why it is spelled out here and in the engine's own documentation.
    /// </para>
    /// </remarks>
    [STAThread]
    private static void Main(string[] args)
    {
        int frameLimit = Argument(args, "--frames", 600);
        int cubeCount = Argument(args, "--cubes", 1000);
        bool vsync = !args.Contains("--novsync");

        // So the painting path can be looked at: raw triangles with a texture and a clip rectangle,
        // which is what an external UI library produces.
        bool painted = args.Contains("--paint");

        // The editor's interface, Dear ImGui, drawn inside the engine's own frame. One window, so
        // the viewport is a rectangle rather than a second one. Left out, what it costs is the
        // difference between two runs, which is the only honest way to price a thing drawn every
        // frame.
        bool imgui = !args.Contains("--nogui");

        Console.WriteLine(frameLimit > 0
            ? $"Opening a window with {cubeCount:N0} cubes. Closing after {frameLimit} frames."
            : $"Opening a window with {cubeCount:N0} cubes. Close it to exit.");

        using var world = World.Create(new WorldSetup
        {
            Window = new WindowSetup("AbyssEngine — window demo", 1280, 720) { VSync = vsync },
            Rendering = new RenderSetup(),
        });

        var transform = world.Transform();
        var global = world.GlobalTransform();
        var spin = world.RegisterComponent<Spin>();
        var node = world.CreateArchetype(transform.Id, global.Id, spin.Id);

        // A system that writes the engine's transform - which is Bevy's, which is the one the
        // renderer draws with. Before the transforms were unified this wrote something nothing
        // could see.
        var schedule = new Schedule(world);
        // Both a slice of the cubes a core: each cube's turn is its own alone.
        schedule.Add("Spin", [transform.Write(), spin.Read()], static context =>
            context.ForEachChunkParallel(static (Chunk chunk, in SystemContext slice) =>
            {
                Span<Transform> transforms = chunk.GetSpan<Transform>(0);
                ReadOnlySpan<Spin> spins = chunk.GetReadOnlySpan<Spin>(1);

                for (int i = 0; i < transforms.Length; i++)
                {
                    float angle = spins[i].Phase + (slice.DeltaTime * spins[i].Speed);

                    // `System.Numerics.Quaternion` is x, y, z, w in memory, which is glam's order
                    // too, so this lands in the lane the engine checked at startup.
                    Quaternion rotation = Quaternion.CreateFromAxisAngle(
                        Vector3.Normalize(new Vector3(0.3f, 1f, 0.2f)),
                        angle);

                    transforms[i].Rotation =
                        Vector128.Create(rotation.X, rotation.Y, rotation.Z, rotation.W);
                }
            }));

        // A structural spin write needs the phase advanced somewhere, and a second system reading
        // its own component is the simplest place that is not this one's business.
        schedule.Add("Advance", [spin.Write()], static context =>
            context.ForEachChunkParallel(static (Chunk chunk, in SystemContext slice) =>
            {
                foreach (ref Spin s in chunk.GetSpan<Spin>(0))
                {
                    s.Phase += slice.DeltaTime * s.Speed;
                }
            }));

        if (painted)
        {
            world.EnablePainting();
            world.SetPaintTexture(Painted.Checker, Painted.CheckerSize, Painted.CheckerSize, Painted.Checkerboard());
        }

        GuiRuntime? gui = null;
        if (imgui)
        {
            world.EnablePainting();
            gui = GuiRuntime.Create(world, new GuiOptions { FontPath = Interface.FontPath, FontSize = 16f });
        }

        // Geometry the game generated, handed over in one call. Nothing about a cube is built into
        // the engine: what crosses is positions, normals and indices, and what comes back is an id.
        MeshId cube = Cube.Create(world, 0.35f);
        MaterialId[] palette =
        [
            world.CreateMaterial(MaterialSpec.Colored(0.85f, 0.25f, 0.25f)),
            world.CreateMaterial(MaterialSpec.Colored(0.25f, 0.65f, 0.85f)),
            world.CreateMaterial(MaterialSpec.Colored(0.90f, 0.75f, 0.25f)),
        ];

        float spacing = 0.9f;
        int side = (int)Math.Ceiling(Math.Sqrt(cubeCount));
        SpawnCubes(world, node, cube, palette, cubeCount, side, spacing);

        // The camera is an entity the engine spawned, with an ordinary transform, so framing the
        // scene is an ordinary transform write - no camera API, no second way of saying where
        // something is. Backed off far enough that the whole grid fits.
        float extent = side * spacing * 0.5f;
        float distance = (extent / MathF.Tan(0.4f)) + 2f;
        ulong camera = world.RenderEntities()?.Camera ?? 0;
        PlaceCamera(world, camera, distance);

        // Standing still, nothing a frame draws has changed, so what moving costs is the difference.
        bool spinning = !args.Contains("--still");
        float speed = 1f;
        float framed = distance;
        uint drawn = 0;

        var readout = new SceneReadout
        {
            Cubes = cubeCount,
            Distance = distance,
            Framed = framed,
            FarthestUseful = framed * 4f,
            Spinning = spinning,
            Speed = speed,
        };

        Console.WriteLine(
            "W/S or the scroll wheel to move the camera. Escape to quit.");

        int frames = 0;
        string renderer = string.Empty;
        double busiest = 0;
        var stopwatch = new Stopwatch();
        var seen = new InputSeen();

        int exit = world.RunFrameLoop(delta =>
        {
            stopwatch.Restart();

            // One crossing for every question this frame will ask about the keyboard and mouse.
            InputState input = world.ReadWindowInput();

            // With one window, the interface has to arbitrate. `WantsKeyboard` is true while a
            // text field has focus, and a game that ignores it walks forward while somebody types
            // the letter W into a name.
            //
            // The answer describes the frame that was just built, which is last frame's - and
            // that is how every Dear ImGui backend does it, because the interface for this frame
            // has not been laid out yet at the point input is read.
            bool cameraKeys = gui is null || !gui.WantsKeyboard;
            bool cameraMouse = gui is null || !gui.WantsMouse;

            if (cameraKeys && input.IsDown(Key.W))
            {
                distance = MathF.Max(distance - (delta * 20f), 1f);
            }
            if (cameraKeys && input.IsDown(Key.S))
            {
                distance += delta * 20f;
            }

            // Lines on a wheel, pixels on a trackpad - treating them alike scrolls either
            // imperceptibly or absurdly fast depending on the hardware.
            if (cameraMouse && input.ScrollY != 0f)
            {
                float step = input.ScrollUnit == ScrollUnit.Lines ? 1f : 0.05f;
                distance = MathF.Max(distance - (input.ScrollY * step), 1f);
            }

            // Counting what the renderer submitted walks every mesh entity, so the interface reads a
            // value refreshed a few times a second rather than asking every frame. A readout that costs more than
            // what it reports on is a bad readout.
            if (frames % 30 == 0)
            {
                drawn = world.VisibleCount();
            }

            if (painted)
            {
                Painted.Draw(world, frames);
            }

            if (gui is not null)
            {
                readout.Drawn = drawn;
                readout.DeltaSeconds = delta;
                readout.Distance = distance;
                readout.CursorX = input.CursorX;
                readout.CursorY = input.CursorY;
                readout.CursorInWindow = input.CursorInWindow;
                readout.Buttons = input.MouseHeld;

                // The window's own size rather than the one it was asked for, so the interface is
                // still in the right place after somebody drags a corner.
                (float width, float height, _) = world.WindowSize() ?? (1280f, 720f, 1f);

                // Two reads, because they answer different questions: the snapshot says
                // what is held and the stream says what was typed.
                gui.BeginFrame(delta, width, height, input, world.ReadWindowText());
                Interface.Draw(gui, ref readout);
                gui.EndFrame();

                // Straight back out of the struct the controls wrote into. There is no binding
                // layer because there is nothing to bind: the value on screen and the value the
                // camera uses are the same variable.
                distance = readout.Distance;
                spinning = readout.Spinning;
                speed = readout.Speed;
            }

            PlaceCamera(world, camera, distance);

            // Everything a host-driven loop did, now inside Bevy's.
            // Not spinning, not run: a system that turns its cubes by nothing still writes every one
            // of them, and Bevy takes each written transform for one that moved.
            if (spinning)
            {
                schedule.Run(delta * speed);
            }

            world.Tick();

            busiest = Math.Max(busiest, stopwatch.Elapsed.TotalMilliseconds);
            frames++;

            // Said once, as soon as the device exists - it is built asynchronously, so it is not
            // there on the first frame. This is the line that distinguishes a renderer from a
            // window that happens not to have been painted over yet.
            if (renderer.Length == 0)
            {
                renderer = world.RendererDescription();
                if (renderer.Length > 0)
                {
                    Console.WriteLine($"Rendering on {renderer} (device ready at frame {frames}).");
                }
            }

            // What actually arrived, so a run by hand says so rather than leaving the reader to
            // infer it from the camera having moved. There is no automatic version of this: a
            // test harness cannot press a key.
            seen.Window |= input.HasWindow;
            seen.Cursor |= input.CursorInWindow;
            seen.Keys |= input.WasPressed(Key.W) || input.WasPressed(Key.S)
                || input.WasPressed(Key.Escape) || input.WasPressed(Key.Space);
            seen.Mouse |= input.MousePressed != MouseButtons.None;
            seen.Motion |= input.MotionX != 0f || input.MotionY != 0f;
            seen.Scroll |= input.ScrollY != 0f;

            if (frames % 120 == 0)
            {
                // The renderer's own count of what it decided to draw, which is the only piece of
                // evidence here that is not a proxy. A frame time that rises with the cube count
                // could be the managed schedule; this could not.
                Console.WriteLine(
                    $"frame {frames}: {delta * 1000:F2} ms, game work peaked at {busiest:F3} ms, " +
                    $"{drawn:N0} entities drawn");
                busiest = 0;
            }

            return input.WasPressed(Key.Escape) || (frameLimit > 0 && frames >= frameLimit);
        });

        Console.WriteLine($"Loop ended after {frames} frames with exit code {exit}.");
        Console.WriteLine(
            $"Input seen: window={seen.Window}, cursor={seen.Cursor}, keys={seen.Keys}, " +
            $"buttons={seen.Mouse}, motion={seen.Motion}, scroll={seen.Scroll}.");

        // The world went with the runner. Showing that is part of the demonstration rather than an
        // afterthought: it is the one surprising thing about giving the loop away.
        try
        {
            world.RunBevyFrame();
            Console.WriteLine("UNEXPECTED: the world outlived its loop.");
        }
        catch (Abyss.Native.AbyssException error)
        {
            Console.WriteLine($"As expected, the world is gone: status {error.Status}.");
        }
    }

    /// <summary>Spawns a grid of cubes and gives each one the mesh and a color.</summary>
    /// <remarks>
    /// Two commands rather than one, and that is the shape the asset boundary forces. A spawn
    /// carries component values as bytes; a mesh cannot be one, so the engine resolves the id and
    /// builds the component itself. See <see cref="MeshId"/>.
    /// </remarks>
    private static void SpawnCubes(
        World world,
        Archetype node,
        MeshId mesh,
        MaterialId[] palette,
        int count,
        int side,
        float spacing)
    {
        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(node, count);

        Span<Transform> transforms = batch.GetSpan<Transform>(0);
        Span<Spin> spins = batch.GetSpan<Spin>(2);

        var random = new Random(7);

        for (int i = 0; i < count; i++)
        {
            // Spawned components are zeroed, and a zeroed transform has zero scale and a zero
            // quaternion - an entity that is at the origin with no size. The identity is the value
            // that means "here, unrotated, full size".
            transforms[i] = Transform.Identity;
            transforms[i].TranslationX = ((i % side) - (side / 2f)) * spacing;
            transforms[i].TranslationY = ((i / side) - (side / 2f)) * spacing;
            transforms[i].TranslationZ = (float)((random.NextDouble() - 0.5) * 2.0);

            spins[i].Speed = 0.4f + (float)(random.NextDouble() * 1.6);
            spins[i].Phase = (float)(random.NextDouble() * Math.Tau);
        }

        ulong[] entities = batch.Entities.ToArray();
        world.Apply(commands);

        // One mesh, three materials, a thousand entities. The ids are numbers, so slicing the
        // batch by color costs nothing.
        int per = (entities.Length + palette.Length - 1) / palette.Length;
        for (int color = 0; color < palette.Length; color++)
        {
            int start = color * per;
            int length = Math.Min(per, entities.Length - start);
            if (length <= 0)
            {
                break;
            }

            commands.SetMesh(entities.AsSpan(start, length), mesh, palette[color]);
        }

        world.Apply(commands);
    }

    /// <summary>Puts the camera on the +z axis, looking back at the origin.</summary>
    /// <remarks>
    /// The camera is moved through the same <see cref="Transform"/> everything else uses - there
    /// is no camera API, because there does not need to be one - and written alone, a field at a
    /// time. A query that may write every transform would mark every one of them changed as it is
    /// let go of, and Bevy would then place every cube and send it to the GPU again, every frame.
    /// </remarks>
    private static void PlaceCamera(World world, ulong entity, float distance)
    {
        // Already looking down -z from +z, which is where the grid is: the rotation's four numbers,
        // then the translation's three, Transform's own order.
        ReadOnlySpan<float> values = [0f, 0f, 0f, 1f, 0f, 0f, distance];
        ComponentId transform = world.Transform().Id;
        for (int at = 0; at < values.Length; at++)
        {
            world.WriteComponent(entity, transform, at * sizeof(float), MemoryMarshal.AsBytes(values.Slice(at, 1)));
        }
    }

    private static int Argument(string[] args, string name, int fallback)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == name && int.TryParse(args[i + 1], out int parsed))
            {
                return parsed;
            }
        }

        return fallback;
    }
}

/// <summary>How fast an entity turns, and where in its turn it is.</summary>
/// <remarks>Declared by the game, stored by the engine - an ordinary component.</remarks>
[StructLayout(LayoutKind.Sequential)]
internal struct Spin
{
    public float Speed;
    public float Phase;
}

/// <summary>A cube, built in C# and handed to the engine as vertex data.</summary>
/// <remarks>
/// Nothing about a cube is built into the engine, deliberately. What crosses the boundary is
/// positions, normals and indices - plain numbers, in one call - and what comes back is an id. A
/// mesh loaded from a file would arrive exactly the same way.
/// </remarks>
internal static class Cube
{
    public static MeshId Create(World world, float half)
    {
        // Six faces of four vertices each, rather than eight shared corners: a cube has a
        // different normal on each face, and a shared corner can only carry one.
        (Vector3 Normal, Vector3 Right, Vector3 Up)[] faces =
        [
            (new(0, 0, 1), new(1, 0, 0), new(0, 1, 0)),
            (new(0, 0, -1), new(-1, 0, 0), new(0, 1, 0)),
            (new(1, 0, 0), new(0, 0, -1), new(0, 1, 0)),
            (new(-1, 0, 0), new(0, 0, 1), new(0, 1, 0)),
            (new(0, 1, 0), new(1, 0, 0), new(0, 0, -1)),
            (new(0, -1, 0), new(1, 0, 0), new(0, 0, 1)),
        ];

        var positions = new float[faces.Length * 4 * 3];
        var normals = new float[faces.Length * 4 * 3];
        var indices = new uint[faces.Length * 6];

        for (int face = 0; face < faces.Length; face++)
        {
            (Vector3 normal, Vector3 right, Vector3 up) = faces[face];

            for (int corner = 0; corner < 4; corner++)
            {
                float x = (corner is 0 or 3) ? -1f : 1f;
                float y = (corner is 0 or 1) ? -1f : 1f;
                Vector3 position = ((normal + (right * x) + (up * y)) * half);

                int at = ((face * 4) + corner) * 3;
                positions[at] = position.X;
                positions[at + 1] = position.Y;
                positions[at + 2] = position.Z;
                normals[at] = normal.X;
                normals[at + 1] = normal.Y;
                normals[at + 2] = normal.Z;
            }

            uint first = (uint)(face * 4);
            int index = face * 6;
            indices[index] = first;
            indices[index + 1] = first + 1;
            indices[index + 2] = first + 2;
            indices[index + 3] = first;
            indices[index + 4] = first + 2;
            indices[index + 5] = first + 3;
        }

        return world.CreateMesh(new MeshData
        {
            Positions = positions,
            Normals = normals,
            Indices = indices,
        });
    }
}

/// <summary>What input the run actually received.</summary>
/// <remarks>
/// A test harness cannot press a key, so the only honest report is one a person reads after
/// running the sample themselves. <c>window</c> is the exception: it is true whenever the snapshot
/// found a real window to read, which is automatic evidence that the capture path runs.
/// </remarks>
internal sealed class InputSeen
{
    public bool Window;
    public bool Cursor;
    public bool Keys;
    public bool Mouse;
    public bool Motion;
    public bool Scroll;
}
