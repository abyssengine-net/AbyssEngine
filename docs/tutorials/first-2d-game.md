# A first 2D game

In this tutorial you make a small 2D game where stars fall from the top of the screen and you catch them with a paddle. The game makes the stars from a prefab while it plays. It takes about half an hour.

You need the Hub with an editor installed (see [Install the Hub](../manual/getting-started/install.md)), and a code editor for C#.

## 1. Make the project

1. In the Hub, click **Projects**, then **New Project**.
2. Pick the **2D Game** template.
3. Enter **StarCatcher** as the **Project name**.
4. Click **Create Project**.

The editor opens the `Main` scene in the 2D view, with a 2D **Main Camera**. The camera shows 10 units from the bottom of the screen to the top, from -5 to 5. Your C# goes in the namespace `StarCatcher`, after the project name.

## 2. Write the code

The code adds three components, **Paddle**, **Star** and **Star Spawner**, and the systems that move the paddle, spawn and drop the stars, and catch them.

1. In the **Project** panel, open the `scripts` folder.
2. Click **+** and choose **Component Script**.
3. Name the script `StarCatcher`.
4. Double-click `StarCatcher.cs` to open it in your code editor.
5. Replace its contents with this code:

```csharp
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Core;

[assembly: AbyssPlugin<StarCatcher.StarCatcherPlugin>]

namespace StarCatcher;

/// <summary>The paddle the player moves.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Paddle
{
    /// <summary>How fast it moves, in units a second.</summary>
    public float Speed = 9f;

    /// <summary>How far it goes from the middle, either way.</summary>
    public float Reach = 7f;
}

/// <summary>A falling star.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Star
{
    /// <summary>How fast it falls, in units a second.</summary>
    public float Speed = 3f;
}

/// <summary>Makes a star now and then, somewhere along the top.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct StarSpawner
{
    /// <summary>The prefab each star is a copy of.</summary>
    public PrefabRef Star;

    /// <summary>Seconds between stars.</summary>
    public float Every = 0.8f;

    /// <summary>How wide the band is that stars start in.</summary>
    public float Width = 14f;

    /// <summary>Seconds since the last star.</summary>
    [HideInInspector]
    public float Since;
}

/// <summary>Where the paddle is this frame.</summary>
public struct PaddleSpot
{
    public Vector2 Position;
}

/// <summary>The star prefab, loaded once.</summary>
public struct LoadedStar
{
    public PrefabId Prefab;
    public bool Loaded;
}

/// <summary>Stars caught and missed.</summary>
public struct Score
{
    public int Caught;
    public int Missed;
}

public static partial class StarCatcherSystems
{
    /// <summary>Moves the paddle from the Move action: A and D, the arrows, or a stick.</summary>
    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void MovePaddle(ref Transform transform, in Paddle paddle, ResMut<PaddleSpot> spot, in SystemContext context)
    {
        Vector2 move = context.Input.Vector(Actions.Player.Move);
        float x = transform.TranslationX + (move.X * paddle.Speed * context.DeltaTime);
        transform.TranslationX = Math.Clamp(x, -paddle.Reach, paddle.Reach);
        spot.Value.Position = new Vector2(transform.TranslationX, transform.TranslationY);
    }

    /// <summary>Makes a star every so often, from the spawner's prefab.</summary>
    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Spawn(ref StarSpawner spawner, ResMut<LoadedStar> star, in SystemContext context)
    {
        if (!star.Value.Loaded)
        {
            star.Value.Prefab = context.Assets.LoadPrefab(spawner.Star);
            star.Value.Loaded = true;
        }

        spawner.Since += context.DeltaTime;
        if (spawner.Since < spawner.Every)
        {
            return;
        }

        spawner.Since = 0f;
        float x = (Random.Shared.NextSingle() - 0.5f) * spawner.Width;
        context.Commands.Instantiate(star.Value.Prefab, new Vector3(x, 6f, 0f), Quaternion.Identity);
    }

    /// <summary>Moves every star down.</summary>
    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Fall(ref Transform transform, in Star star, in SystemContext context)
    {
        transform.TranslationY -= star.Speed * context.DeltaTime;
    }
}

/// <summary>Adds the game's systems, each time the game starts playing.</summary>
public sealed class StarCatcherPlugin : IPlugin
{
    public void Build(Schedule schedule)
    {
        World world = schedule.World;
        ComponentType<Transform> transform = world.Transform();
        ComponentType<Star> star = world.Component<Star>();

        ResourceType<PaddleSpot> spot = world.RegisterResource<PaddleSpot>();
        world.InsertResource(spot);
        ResourceType<LoadedStar> loaded = world.RegisterResource<LoadedStar>();
        world.InsertResource(loaded);
        ResourceType<Score> score = world.RegisterResource<Score>();
        world.InsertResource(score);

        StarCatcherSystems.AddMovePaddle(schedule, transform, world.Component<Paddle>(), spot);
        StarCatcherSystems.AddSpawn(schedule, world.Component<StarSpawner>(), loaded, structural: StructuralAccess.None.AndInstantiate);
        StarCatcherSystems.AddFall(schedule, transform, star);

        // Catching removes entities, so this system is written by hand: it needs their ids.
        schedule.Add("Catch stars", [transform.Read(), star.Read()], default, [spot.Read(), score.Write()], context =>
        {
            Vector2 paddle = context.Resource<PaddleSpot>(0).Value.Position;
            ref Score held = ref context.ResourceMut<Score>(1).Value;
            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<Transform> places = chunk.GetReadOnlySpan<Transform>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int i = 0; i < chunk.Count; i++)
                {
                    float x = places[i].TranslationX;
                    float y = places[i].TranslationY;
                    if (MathF.Abs(x - paddle.X) < 1.5f && MathF.Abs(y - paddle.Y) < 0.5f)
                    {
                        context.Commands.Despawn(entities[i]);
                        held.Caught++;
                        Log.Info($"Caught {held.Caught}, missed {held.Missed}");
                    }
                    else if (y < -6f)
                    {
                        context.Commands.Despawn(entities[i]);
                        held.Missed++;
                        Log.Info($"Caught {held.Caught}, missed {held.Missed}");
                    }
                }
            }
        }, structural: StructuralAccess.None.AndDespawn);
    }
}
```

6. Save the file and switch back to the editor.

The editor builds your scripts. Errors appear in the **Logs** panel.

### How the code works

- `[AbyssComponent]` structs are components. The Inspector shows their fields, starting at their initializers. `[HideInInspector]` hides a field.
- `PrefabRef` is an Inspector slot that takes a prefab. The spawner loads it once and keeps it in the `LoadedStar` resource.
- Each `[AbyssSystem]` method runs once a frame for every entity with the components in its parameters.
- `context.Commands.Instantiate` copies a prefab and `context.Commands.Despawn` removes an entity. The engine applies these commands after the frame's systems run, so each system declares them with `AndInstantiate` or `AndDespawn`.
- `Actions.Player.Move` is an input action every new project has. The paddle uses its X.

See [Entities, components and systems](../manual/concepts/ecs.md) for the ideas behind this.

## 3. Make the paddle

1. Choose **Entity ▸ 2D Object ▸ Square**.
2. Press F2 in the **Hierarchy** and name it **Paddle**.
3. In the **Inspector**, set its **Position Y** to -4.
4. Set its **Scale X** to 3 and **Scale Y** to 0.4.
5. Click **Add Component**, type `Paddle` and pick it.

## 4. Make the star prefab

1. Choose **Entity ▸ 2D Object ▸ Circle**.
2. Press F2 in the **Hierarchy** and name it **Star**.
3. Set its **Scale** to 0.5 on **X** and **Y**.
4. In its **Sprite** section, set **Color** to yellow.
5. Add the **Star** component.
6. Drag **Star** from the **Hierarchy** into the `assets` folder in the **Project** panel.

   The star becomes a prefab, `Star.prefab`.

7. Select the **Star** entity in the scene and press Delete. The game makes its own stars from the prefab.

## 5. Make the spawner

1. Choose **Entity ▸ Create Empty** (Ctrl+Shift+N).
2. Name it **Star Spawner**.
3. Add the **Star Spawner** component.
4. Drag `Star.prefab` from the **Project** panel onto its **Star** slot.
5. Press Ctrl+S to save the scene.

## 6. Play

1. Press Ctrl+P.
2. Move the paddle with A and D, the arrow keys or a gamepad's stick, and catch the falling stars.

   **Logs** counts the stars you catch and miss.

3. Press Ctrl+P to stop.

The scene goes back to how it was before Play, and the stars the game made are gone.

To change every star at once, double-click `Star.prefab` and edit its **Speed** or **Color**. Stars made after that use the new values.

## 7. Build the game

1. Choose **File ▸ Build Settings**. The `Main` scene is already in the build.
2. Click **Build**.

The editor writes the game to `builds/`. To make a game that plays in a browser, pick the web platform in **Build Settings**.

## See also

- [Sprites](../manual/2d/sprites.md), to use your own images.
- [UI documents and controls](../manual/ui/documents.md) and [UI from code](../manual/ui/binding.md), to show the score.
- [Tilemaps](../manual/2d/tilemaps.md) and [Characters](../manual/physics-2d/characters.md), to make a level to run and jump through.
- [2D lights](../manual/2d/lights-2d.md), to light the scene.
- [Assets, identities and addresses](../manual/concepts/assets.md), to load the star by an address instead of a slot.
- [Build and run your game](../manual/getting-started/build.md)
