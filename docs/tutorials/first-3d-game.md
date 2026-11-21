# A first 3D game

In this tutorial you make a small 3D game with a ball you roll, a camera that follows it, and spinning gems to collect. It takes about half an hour.

You need the Hub with an editor installed (see [Install the Hub](../manual/getting-started/install.md)), and a code editor for C#.

## 1. Make the project

1. In the Hub, click **Projects**, then **New Project**.
2. Pick the **3D Game** template.
3. Enter **GemHunt** as the **Project name**.
4. Click **Create Project**.

The editor opens the `Main` scene, which has a **Main Camera** and a **Directional Light**. Your C# goes in the namespace `GemHunt`, after the project name.

## 2. Build the level

1. Choose **Entity ▸ 3D Object ▸ Plane**.
2. In the **Inspector**, set **Scale** to 3 on **X** and **Z**, for a floor 30 meters across.
3. Choose **Entity ▸ 3D Object ▸ Sphere**.
4. Press F2 in the **Hierarchy** and name the sphere **Player**.
5. Set its **Position Y** to 0.5, so it rests on the floor.
6. Press Ctrl+S to save the scene.

## 3. Write the code

The code adds three components, **Player**, **Gem** and **Follow Player**, and the systems that move them each frame.

1. In the **Project** panel, open the `scripts` folder.
2. Click **+** and choose **Component Script**.
3. Name the script `GemHunt`.
4. Double-click `GemHunt.cs` to open it in your code editor.
5. Replace its contents with this code:

```csharp
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Core;

[assembly: AbyssPlugin<GemHunt.GemHuntPlugin>]

namespace GemHunt;

/// <summary>The ball the player rolls.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Player
{
    /// <summary>How fast it rolls, in meters a second.</summary>
    public float Speed = 5f;
}

/// <summary>A gem to collect.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Gem
{
    /// <summary>How fast it spins, in degrees a second.</summary>
    public float Spin = 90f;
}

/// <summary>Keeps a camera where it can see the ball.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct FollowPlayer
{
    /// <summary>Where the camera sits, from the ball.</summary>
    public Vector3 Offset = new(0f, 6f, 8f);
}

/// <summary>Where the ball is this frame, for the systems that follow it.</summary>
public struct PlayerSpot
{
    public Vector3 Position;
}

/// <summary>How many gems the ball has collected.</summary>
public struct Score
{
    public int Gems;
}

public static partial class GemHuntSystems
{
    /// <summary>Rolls the ball from the Move action: W, A, S, D, the arrows or a stick.</summary>
    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void MovePlayer(ref Transform transform, in Player player, ResMut<PlayerSpot> spot, in SystemContext context)
    {
        Vector2 move = context.Input.Vector(Actions.Player.Move);
        transform.TranslationX += move.X * player.Speed * context.DeltaTime;
        transform.TranslationZ -= move.Y * player.Speed * context.DeltaTime;   // up is away from the camera: -Z
        spot.Value.Position = new Vector3(transform.TranslationX, transform.TranslationY, transform.TranslationZ);
    }

    /// <summary>Puts the camera at its offset from the ball.</summary>
    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Follow(ref Transform transform, in FollowPlayer follow, Res<PlayerSpot> spot)
    {
        Vector3 at = spot.Value.Position + follow.Offset;
        (transform.TranslationX, transform.TranslationY, transform.TranslationZ) = (at.X, at.Y, at.Z);
    }

    /// <summary>Turns each gem about the vertical axis.</summary>
    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Spin(ref Transform transform, in Gem gem, in SystemContext context)
    {
        float angle = gem.Spin * (MathF.PI / 180f) * context.DeltaTime;
        var rotation = new Quaternion(transform.RotationX, transform.RotationY, transform.RotationZ, transform.RotationW);
        rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle) * rotation);
        (transform.RotationX, transform.RotationY, transform.RotationZ, transform.RotationW) = (rotation.X, rotation.Y, rotation.Z, rotation.W);
    }
}

/// <summary>Adds the game's systems, each time the game starts playing.</summary>
public sealed class GemHuntPlugin : IPlugin
{
    public void Build(Schedule schedule)
    {
        World world = schedule.World;
        ComponentType<Transform> transform = world.Transform();
        ComponentType<Gem> gem = world.Component<Gem>();

        ResourceType<PlayerSpot> spot = world.RegisterResource<PlayerSpot>();
        world.InsertResource(spot);
        ResourceType<Score> score = world.RegisterResource<Score>();
        world.InsertResource(score);

        // They run in the order they are added: the ball moves first, then what follows it.
        GemHuntSystems.AddMovePlayer(schedule, transform, world.Component<Player>(), spot);
        GemHuntSystems.AddFollow(schedule, transform, world.Component<FollowPlayer>(), spot);
        GemHuntSystems.AddSpin(schedule, transform, gem);

        // Collecting removes entities, so this system is written by hand: it needs their ids.
        schedule.Add("Collect gems", [transform.Read(), gem.Read()], default, [spot.Read(), score.Write()], context =>
        {
            Vector3 player = context.Resource<PlayerSpot>(0).Value.Position;
            ref Score held = ref context.ResourceMut<Score>(1).Value;
            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<Transform> places = chunk.GetReadOnlySpan<Transform>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int i = 0; i < chunk.Count; i++)
                {
                    var at = new Vector3(places[i].TranslationX, places[i].TranslationY, places[i].TranslationZ);
                    if (Vector3.Distance(at, player) < 1f)
                    {
                        context.Commands.Despawn(entities[i]);
                        held.Gems++;
                        Log.Info($"Gems collected: {held.Gems}");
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

- `[AbyssComponent]` structs are components. The Inspector shows their fields, starting at their initializers.
- `PlayerSpot` and `Score` are resources, which the world holds once for systems to share.
- Each `[AbyssSystem]` method runs once a frame for every entity with the components in its parameters.
- `Actions.Player.Move` is an input action every new project has.
- "Collect gems" is written by hand because despawning needs the entity's id.

See [Entities, components and systems](../manual/concepts/ecs.md) for the ideas behind this.

## 4. Add the components

1. Select **Player** in the **Hierarchy**.
2. In the **Inspector**, click **Add Component**, type `Player` and pick it.
3. Select **Main Camera**.
4. Add the **Follow Player** component.
5. Set the camera's **Rotation X** to -35, so it looks down at the ball.
6. Press Ctrl+S.

## 5. Make the gems

1. Choose **Entity ▸ 3D Object ▸ Cube**.
2. Press F2 in the **Hierarchy** and name it **Gem**.
3. Set its **Position** to 3, 0.5, 0.
4. Set its **Scale** to 0.4 on all three axes.
5. Add the **Gem** component.
6. Drag **Gem** from the **Hierarchy** into the `assets` folder in the **Project** panel.

   The gem becomes a prefab, `Gem.prefab`. The gem in the scene is now an instance of it, shown in teal.

7. Press Ctrl+D to duplicate the gem.
8. Press W and drag the arrows in the Scene panel to move the copy.
9. Repeat until about a dozen gems are spread across the floor.
10. Press Ctrl+S.

To change every gem at once, double-click `Gem.prefab` and edit it.

## 6. Play

1. Press Ctrl+P.
2. Roll the ball with W, A, S and D, the arrow keys or a gamepad's stick.

   The camera follows the ball and the gems spin. Each gem you roll into disappears, and **Logs** counts it.

3. Press Ctrl+P to stop.

The scene goes back to how it was before Play, gems included.

## 7. Build the game

1. Choose **File ▸ Build Settings**. The `Main` scene is already in the build.
2. Click **Build**.

The editor writes the game to `builds/`.

## See also

- [UI documents and controls](../manual/ui/documents.md) and [UI from code](../manual/ui/binding.md), to show the score.
- [Bodies and colliders](../manual/physics-3d/bodies.md), to roll the ball with physics.
- [Meshes and materials](../manual/graphics/meshes-and-materials.md), to color the gems.
- [Input actions](../manual/input/actions.md), to add a jump.
- [Instance prefabs from code](../manual/concepts/scenes-and-prefabs.md#instance-prefabs-from-code), to spawn gems during play.
- [Build and run your game](../manual/getting-started/build.md)
