# Particle Emitter

A Particle Emitter sends out particles for effects such as fire, smoke, sparks and debris. Each particle lives for a while, moves, and is drawn as a camera-facing picture, a ribbon or a mesh.

## Make an emitter

- **Entity ▸ Effects ▸ Particle Emitter** makes a 3D emitter that sends white particles up out of a cone. The Hierarchy's **+** menu has the same item.
- **Entity ▸ Effects ▸ Particle Emitter 2D** makes one that draws among sprites, sized for a 2D camera.
- **Add Component** adds one to any entity.

A new emitter loops five-second cycles. It emits 10 particles a second at 5 units a second, each 1 unit across and living 5 seconds, with at most 1,000 alive.

The Scene view shows an emitter as a sparkle icon. When it's selected, it draws its shape. Drag the shape's dots to resize it. A selected emitter also plays in the Scene view (see [Preview in the Scene view](#preview-in-the-scene-view)).

## Particle Emitter

The Inspector splits the emitter into sections that fold: **Main**, **Emission**, **Shape**, the modules, **Sub Emitters** and **Renderer**. Tick the box on a module's heading to turn it on. A module that's off costs nothing.

A number with **▾** at the right of its row can be a constant, a random value between two, or a curve. See [Numbers that change: curves and gradients](#numbers-that-change-curves-and-gradients).

### Main

| Property | Description |
| --- | --- |
| **Duration** | Length of one cycle, in seconds. |
| **Looping** | Repeats the cycle until the emitter stops. |
| **Prewarm** | Looping only. Starts as if a full cycle has run, so a fire burns from the first frame. |
| **Start Delay** | Seconds before the first particle. |
| **Start Lifetime** | Seconds a particle lives. |
| **Start Speed** | Starting speed, in units per second. |
| **Start Size** | Size, in units. |
| **3D Start Size** | Sets the size per axis as **Start Size X**, **Y** and **Z**, for a texture that isn't square. Only meshes use Z. |
| **Start Rotation** | Rotation on the particle's face, in degrees. |
| **3D Start Rotation** | Mesh particles only. Adds rotation about X and Y. |
| **Start Color** | Starting color and opacity. |
| **Gravity Modifier** | Gravity scale. 1 is 9.81 units per second squared, along world −Y. |
| **Simulation Space** | **Local** moves particles with the emitter, like a torch flame. **World** leaves them where they were emitted, like smoke behind a car. |
| **Simulation Speed** | Time scale. 1 is game speed. |
| **Max Particles** | Most particles alive at once. At the limit, new particles wait until one dies. |
| **Play On Awake** | Plays when the game starts or when the emitter spawns. |

Start values are read along the emitter's cycle as each particle is emitted, so a curve on them changes what later particles start with.

### Emission

| Property | Description |
| --- | --- |
| **Rate over Time** | Particles per second. |
| **Rate over Distance** | Particles per unit the emitter moves, for a trail behind a moving object. |
| **Bursts** | Particles emitted at once, at set times in each cycle. |

Each burst has a **Time** (seconds into the cycle), a **Count**, a number of **Cycles** and an **Interval** between repeats. Set **Cycles** to 0, shown as ∞, to repeat for the whole cycle. Click **+** to add a burst of 30 at the start, and **×** to remove one.

### Shape

**Shape** sets where particles start and which way they go, in the emitter's local space. Up is the entity's +Y.

| Shape | Defaults | Emits |
| --- | --- | --- |
| **Cone** | **Angle** 25, **Radius** 1, **Thickness** 1 | Outward and up from a disc. **Angle** is how far it opens from straight up, in degrees. |
| **Sphere** | **Radius** 1, **Thickness** 1 | Outward from a ball. |
| **Hemisphere** | **Radius** 1, **Thickness** 1 | Outward from the top half of a ball. |
| **Box** | **Width** 1, **Height** 1, **Depth** 1 | Up, from inside a box. |
| **Circle** | **Radius** 1, **Thickness** 1, **Arc** 360 | Outward from the center of a disc in the XY plane. **Arc** is in degrees from +X toward +Y. |
| **Edge** | **Length** 2 | Up, from a line along X. |

**Thickness** is how much of the shape emits, from 1 (all of it) to 0 (only its surface). **Randomize Direction** turns particles toward random directions, from 0 (none) to 1 (fully random).

On a flat emitter (**Flat** in **Renderer**), shapes lie in the XY plane. A cone becomes a fan, a sphere a circle and a box a rectangle.

### Lifetime modules

| Module | Description |
| --- | --- |
| **Velocity over Lifetime** | Adds speed along **X**, **Y** and **Z**, in units per second. **Space** picks the emitter's axes (**Local**) or the world's (**World**). |
| **Force over Lifetime** | Accelerates along **X**, **Y** and **Z**, in units per second squared. Also has **Space**. |
| **Color over Lifetime** | **Color** multiplies **Start Color**. The default fades from white to transparent. |
| **Size over Lifetime** | **Size** multiplies the start size. The default shrinks from 1 to 0. **Separate Axes** sets X, Y and Z separately. |
| **Rotation over Lifetime** | **Angular Velocity** spins particles, in degrees per second. The default is 45. For mesh particles, **Separate Axes** sets X, Y and Z separately. |

### Noise

Noise moves particles along a smooth, drifting field, like smoke or fire. Particles close together move alike.

| Property | Description |
| --- | --- |
| **Strength** | Most it moves a particle per second, in units. |
| **Frequency** | How many times the field changes direction per unit. |
| **Scroll Speed** | How fast the field drifts. |

### Texture Sheet Animation

Cuts the texture into a grid of tiles, and shows one tile at a time on each particle. Use it for animated flames, smoke and explosions, or for different pictures per particle.

| Property | Description |
| --- | --- |
| **Tiles X**, **Tiles Y** | Tiles across and down. The default is 2 by 2. |
| **Animation** | **Whole Sheet** plays every tile, row by row from the top left. **Single Row** plays the row set in **Row** (0 is the top). **Random Row** plays a random row per particle. |
| **Time Mode** | **Lifetime** plays the tiles over the particle's life. **FPS** loops them at a frame rate. |
| **Frame over Time** | Lifetime mode. Progress through the tiles, from 0 (first tile) to 1 (end of the last). |
| **Frames per Second** | FPS mode. Tiles per second. |
| **Start Frame** | Tile a particle starts on. |
| **Cycles** | Lifetime mode. Times a particle plays through the tiles. |

### Renderer

| Property | Description |
| --- | --- |
| **Render Mode** | **Billboard** faces the camera. **Stretched** stretches along the direction of travel, for sparks and rain. **Horizontal Billboard** lies flat facing up, for ripples. **Vertical Billboard** stays upright and turns toward the camera. **Mesh** draws a mesh. |
| **Mesh** | Mesh mode. Drop a model on the slot to use its first mesh, or use the button to pick a built-in mesh or one from a model. |
| **Speed Scale**, **Length Scale** | Stretched mode. Length is height times **Length Scale**, plus speed times **Speed Scale**. |
| **Material** | 3D only. A `.mat` file to draw with, in place of **Texture** and **Blending**. |
| **Texture** | The particle image. The default is **Soft Dot**. Drop an image on the slot, or pick a built-in shape or project image with the button. |
| **Blending** | **Alpha** blends by opacity (smoke, dust). **Additive** adds light, so overlaps glow (fire, sparks). **Opaque** draws solid, cut out where the texture is under half opaque (debris, leaves). |
| **Trail Texture**, **Trail Material** | What trails draw with. See [Trails of particles](#trails-of-particles). |
| **Flat** | Draws among sprites for a 2D camera. |
| **Sorting Layer**, **Order in Layer** | Flat only. Draw order among sprites (see [Sprites](../2d/sprites.md)). Higher orders draw on top. |

A standard-surface material draws particles as it draws a mesh. A material with your own shader gets the same inputs as a mesh's fragment shader, and its output blends as premultiplied alpha unless its **Transparency** says otherwise. Flat emitters have no **Material**. See [Meshes and materials](../graphics/meshes-and-materials.md) and [Shaders](../graphics/shaders.md).

Mesh particles use all three axes for size and rotation, the mesh's normals for lighting, and its UVs for the texture or sheet tile.

## Numbers that change: curves and gradients

Click **▾** at the right of a number's row to pick its kind:

| Kind | Description |
| --- | --- |
| **Constant** | The same value for every particle. |
| **Random Between Two Constants** | A random value per particle between the two values. |
| **Curve** | A value along a curve. |
| **Random Between Two Curves** | A random place between two curves per particle, kept as the particle follows them. |

Colors have the matching kinds **Color**, **Random Between Two Colors**, **Gradient** and **Random Between Two Gradients**. They mix in linear color space.

A curve runs over the particle's life for a lifetime module, and over the emitter's cycle for a start value. Changing the kind keeps the value where it can.

### The curve editor

Click the small curve in the row to open the editor.

- Set the grid's **Bottom** and **Top** to rescale the curve. A 0-to-1 curve with **Bottom** 4.2 and **Top** 10.2 runs from 4.2 to 10.2. **Fit** fits the grid to the curve.
- Double-click the grid to add a key. Drag a key to move it, and hold Ctrl to snap it to the grid. Drag a selected key's handles to shape the curve.
- The line under the grid sets the selected key's time, value and tangent mode. **Auto** is smooth without overshooting. **Free Smooth**, **Flat** and **Broken** follow the handles, and **Broken** splits them. **Linear** goes straight to the next key. **Constant** holds until the next key.
- Right-click a key for its modes and **Delete Key**, or elsewhere for **Add Key**. Delete removes the selected key.
- **Flat**, **Rise**, **Fall**, **Ease** and **Hump** replace the curve with that shape.

For **Random Between Two Curves**, click **Least** or **Most** to pick which curve you edit.

### The gradient editor

A gradient opens the same way, with a mark under each key.

- Click a mark to edit its color. Drag it to move the key.
- Click the gradient to add a key.
- Right-click a mark, or press Delete, to remove a key.
- The line under the gradient sets the selected key's color and time.

## Collisions

Turn on the **Collision** module to make particles bounce off surfaces. **Mode** sets what they hit:

- **Planes** hits every [Particle Plane](#particle-plane) in the scene.
- **World** hits the scene's colliders, through a physics package.

A particle stops at the first surface it reaches on its path each frame.

| Property | Description |
| --- | --- |
| **Dampen** | Share of speed lost on a hit, from 0 to 1. |
| **Bounce** | Share of speed into the surface that bounces back. 0 stops the particle. The default is 1. |
| **Lifetime Loss** | Share of lifetime lost on a hit, from 0 to 1. |
| **Min Kill Speed** | A particle slower than this after a hit dies, in units per second. |
| **Max Kill Speed** | A particle faster than this after a hit dies. |
| **Radius Scale** | Collision radius as a share of particle size. 1 is half its size. |

### Meeting the world's colliders

**World** mode adds two properties.

| Property | Description |
| --- | --- |
| **Collides With** | Layers whose colliders particles hit. |
| **Collide With** | The physics package. **Auto** uses Physics 2D for a flat emitter and Physics 3D otherwise. A package that isn't installed is marked as missing. |

Particles hit colliders in the Scene view while you edit, too. See [Bodies and colliders](../physics-2d/bodies.md) and [Physics 3D bodies](../physics-3d/bodies.md).

## Particle Plane

A Particle Plane is a surface for **Planes** mode that needs no physics package. Choose **Entity ▸ Effects ▸ Particle Plane** to make one.

| Property | Description |
| --- | --- |
| **Size** | Size along the entity's X and Z, in units, times its scale. The default is 10 by 10. |
| **Infinite** | Makes the plane endless. |

The plane is the entity's XZ plane, facing +Y, and particles hit it from either side. Every emitter in Planes mode hits every enabled plane. For flat particles, rotate the plane into the XY plane so it acts as a line.

## Moved by force fields

Turn on the **External Forces** module to let [Particle Force Fields](force-field.md) move the particles. **Multiplier** scales the fields' strength. **Influenced By** sets which layers' fields act on the emitter.

## Sub-emitters

A sub-emitter plays when another emitter's particles are born, hit something or die, for effects like a firework's trail or a splash where rain lands. It's a Particle Emitter on a child entity with the **Sub Emitter** module on. It belongs to the nearest emitter above it and plays only when that emitter triggers it.

### The Sub Emitter module

| Property | Description |
| --- | --- |
| **Trigger** | **Birth** runs a cycle that follows each new particle. **Collision** plays one cycle where a particle hits. **Death** plays one cycle where a particle dies. |
| **Emit Probability** | Chance a trigger fires. 1 is every time. |
| **Inherit** | Takes **Color**, **Size**, **Rotation** and **Lifetime** from the parent particle. Rotation adds to the sub-emitter's own, and the others multiply it. |
| **Inherit Velocity** | Share of the parent particle's velocity added to new particles. |

Collision and Death cycles play once whatever **Looping** says, so give these sub-emitters a burst at the start. While the module is on, **Play On Awake** and **Prewarm** are hidden.

### The Sub Emitters list

The **Sub Emitters** section lists an emitter's sub-emitters. Click one to select it. Click **Add Sub Emitter** and pick a trigger to make one under the emitter. It starts as a trail for **Birth**, a splash for **Collision** and a burst for **Death**.

Selecting a sub-emitter plays the whole effect in the Scene view. In code, `world.Particles.SubEmitters(entity)` returns an emitter's sub-emitters.

## Trails of particles

Turn on the **Trails** module to draw ribbons with the particles. In **Particle** mode each particle leaves a trail. In **Ribbon** mode one ribbon runs through the particles, from newest to oldest.

| Property | Description |
| --- | --- |
| **Ratio** | Particle mode. Share of particles with a trail, from 0 to 1. |
| **Lifetime** | Particle mode. How long a trail point lasts, as a share of the particle's lifetime. The default is 0.25. |
| **Minimum Vertex Distance** | Particle mode. Distance between trail points, in units. Smaller is smoother and costs more. |
| **Die with Particles** | Particle mode. Removes the trail when its particle dies. Off, the trail fades out. |
| **Ribbon Count** | Ribbon mode. Number of ribbons. |
| **Texture Mode** | **Stretch** spans the texture once. **Tile** repeats it every **Tile Length** units. |
| **Size Affects** | **Width** scales trail width by particle size. **Lifetime** makes points last longer on bigger particles. |
| **Inherit Particle Color** | Multiplies the trail color by the particle color. |
| **Color over Lifetime** | Trail color over the particle's life. |
| **Width over Trail** | Width from head to tail. The default narrows from 1 to 0. |
| **Color over Trail** | Color from head to tail. The default fades from white to transparent. |

Trails draw with **Trail Texture** in **Renderer**, **Soft Streak** by default, and in 3D with an optional **Trail Material**. **Same as Particles** uses the emitter's own. A flat emitter's trails draw just under its particles.

## Preview in the Scene view

While you edit, the selected emitters and their children play in the Scene view, whatever **Play On Awake** says. The overlay in the bottom-right corner controls them.

| Control | Description |
| --- | --- |
| **Play** / **Pause** | Pauses or resumes. A finished effect plays again. |
| **Restart** | Clears the particles and plays from the start. |
| **Stop** | Clears the particles and waits for **Play**. |
| **Playback Time** | Time played so far. |
| **Particles** | Particles alive. |

The preview isn't saved.

## Emitters from code

Your C# plays, stops and emits through `world.Particles`:

```csharp
// fire is an entity with a Particle Emitter.
static void Drive(World world, ulong fire)
{
    world.Particles.Play(fire);                // starts a cycle, unless one is running
    world.Particles.Stop(fire);                // stops emitting; live particles finish
    world.Particles.Stop(fire, clear: true);   // also removes them
    world.Particles.Emit(fire, 20);            // 20 now, up to Max Particles

    ParticleState state = world.Particles.StateOf(fire);   // as of the last frame
    if (!state.Playing && state.Count == 0)
    {
        // it has finished
    }
}
```

Calls take effect on the next frame, in order, and are safe from any system.

This plugin emits sparks from every entity with a `Sparks` component when the player presses Jump (see [Actions](../input/actions.md)):

```csharp
using Abyss.Core;
using MyGame;

[assembly: AbyssPlugin<SparksPlugin>]

namespace MyGame;

[AbyssComponent]
public partial struct Sparks
{
    public int Count = 20;
}

public sealed class SparksPlugin : IPlugin
{
    public void Build(Schedule schedule)
    {
        World world = schedule.World;
        ComponentType<Sparks> sparks = world.Component<Sparks>();

        schedule.Add("Sparks", [sparks.Read()], context =>
        {
            if (!context.Input.Pressed(Actions.Player.Jump))
            {
                return;
            }

            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<Sparks> each = chunk.GetReadOnlySpan<Sparks>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    world.Particles.Emit(entities[row], each[row].Count);
                }
            }
        });
    }
}
```

### Read the particles

`world.Particles.Read(entity)` returns the particles as of the last frame, in world space. Each `Particle` has `Position`, `Velocity` (units per second), `Age` and `Lifetime` (seconds), `Size` (X, Y and Z) and `Color` (linear). `Read(entity, span)` fills a span without allocating. It returns the particle count, which can be more than the span holds.

### From Rust

Rust systems use `GameParticles` from `abyss_ffi`, with `play`, `stop`, `emit` and `state`:

```rust
use abyss_ffi::GameParticles;
use bevy_ecs::prelude::*;

#[derive(Component)]
struct Lit;

fn ignite(particles: GameParticles, lit: Query<Entity, Added<Lit>>) {
    for entity in &lit {
        particles.play(entity);
    }
}
```

### Colliders from another physics package

A package can let particles hit its colliders with `world.Particles.RegisterColliders(id, name, flat, cast, context)`. The engine calls the registered native function once a frame for each emitter in World mode, and it writes what each particle hit. `WorldParticles.CollidersVersion` is the version of this contract, and `world.Particles.Colliders` lists the registered packages. See [WorldParticles](../../api/abyss.core.worldparticles.md#registercolliders) for the signature.

## Notes

- Emitters run on the CPU, which suits effects of up to tens of thousands of particles.
- All particles are removed when play stops.

## In the Scripting API

- [WorldParticles](../../api/abyss.core.worldparticles.md)
- [Particle](../../api/abyss.core.particle.md) and [ParticleState](../../api/abyss.core.particlestate.md)
- [ParticleSubEmitter](../../api/abyss.core.particlesubemitter.md) and [SubEmitterTrigger](../../api/abyss.core.subemittertrigger.md)
- [ParticleColliderProvider](../../api/abyss.core.particlecolliderprovider.md), [ParticleCast](../../api/abyss.core.particlecast.md) and [ParticleHit](../../api/abyss.core.particlehit.md)

## See also

- [Particle Force Field](force-field.md)
- [Trail](trail.md)
- [Rust in a game](../concepts/rust.md)
