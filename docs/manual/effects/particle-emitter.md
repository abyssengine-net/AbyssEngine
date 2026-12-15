# Particle Emitter

A Particle Emitter sends out particles for effects such as fire, smoke, sparks and debris. Each particle lives for a while, moves, and is drawn as a camera-facing picture, a ribbon or a mesh.

## Make an emitter

Choose **Entity ▸ Effects ▸ Particle Emitter** for a 3D emitter, or **Particle Emitter 2D** for one that draws among sprites. Drag the dots on a selected emitter's shape in the Scene view to resize it.

Selected emitters play in the Scene view while you edit. The overlay in the corner pauses, restarts or stops them.

## Particle Emitter

Tick the box on a module's heading in the Inspector to turn it on. A module that's off costs nothing. A number with **▾** can also be random or a curve (see [Numbers that change: curves and gradients](#numbers-that-change-curves-and-gradients)).

### Main

| Property | Description |
| --- | --- |
| **Duration**, **Looping** | Length of one cycle in seconds, and whether it repeats. |
| **Prewarm**, **Start Delay** | Starts a looping emitter as if a cycle has run, or after a delay in seconds. |
| **Start Lifetime**, **Start Speed** | Seconds a particle lives, and its speed in units per second. |
| **Start Size**, **3D Start Size** | Size in units, or per axis. |
| **Start Rotation**, **3D Start Rotation** | Rotation in degrees, or per axis for meshes. |
| **Start Color** | Starting color and opacity. |
| **Gravity Modifier** | Gravity scale. 1 is 9.81 units per second squared. |
| **Simulation Space** | **Local** moves particles with the emitter. **World** leaves them where they were emitted. |
| **Simulation Speed** | Time scale. |
| **Max Particles** | Most particles alive at once. |
| **Play On Awake** | Plays when the game starts or the emitter spawns. |

### Emission

| Property | Description |
| --- | --- |
| **Rate over Time** | Particles per second. |
| **Rate over Distance** | Particles per unit the emitter moves. |
| **Bursts** | **Count** particles at once, at a **Time** in the cycle, repeated **Cycles** times every **Interval**. |

### Shape

| Property | Description |
| --- | --- |
| **Shape** | **Cone**, **Sphere**, **Hemisphere** and **Circle** emit outward. **Box** and **Edge** emit up the entity's +Y. |
| **Angle**, **Radius**, **Arc** and sizes | The shape's dimensions. A cone's **Angle** is how far it opens from straight up. |
| **Thickness** | How much of the shape emits, from 1 (all of it) to 0 (its surface). |
| **Randomize Direction** | How far particles turn toward random directions, from 0 to 1. |

On a flat emitter, shapes lie in the XY plane.

### Lifetime modules

| Module | Description |
| --- | --- |
| **Velocity over Lifetime** | Adds speed along each local or world axis. |
| **Force over Lifetime** | Accelerates along each axis, in units per second squared. |
| **Color over Lifetime** | Multiplies **Start Color**, fading to transparent by default. |
| **Size over Lifetime** | Multiplies the start size, shrinking to 0 by default. |
| **Rotation over Lifetime** | Spins particles, in degrees per second. |

### Noise

Moves particles along a smooth, drifting field, like smoke.

| Property | Description |
| --- | --- |
| **Strength** | Most it moves a particle per second, in units. |
| **Frequency** | How often the field changes direction per unit. |
| **Scroll Speed** | How fast the field drifts. |

### Texture Sheet Animation

Shows one tile of a grid at a time on each particle, for animated flames.

| Property | Description |
| --- | --- |
| **Tiles X**, **Tiles Y** | Tiles across and down. |
| **Animation** | **Whole Sheet**, a **Single Row**, or a **Random Row** per particle. |
| **Time Mode** | **Lifetime** plays the tiles **Cycles** times over the particle's life. **FPS** loops them at **Frames per Second**. |
| **Frame over Time**, **Start Frame** | Lifetime mode's progress through the tiles, and the tile a particle starts on. |

### Renderer

| Property | Description |
| --- | --- |
| **Render Mode** | **Billboard** faces the camera. **Stretched** stretches along the direction of travel by **Speed Scale** and **Length Scale**, for sparks. **Horizontal Billboard** lies flat, and **Vertical Billboard** stays upright. **Mesh** draws the **Mesh**. |
| **Material** | 3D only. A `.mat` file to draw with, in place of **Texture** and **Blending**. |
| **Texture** | The particle image. |
| **Blending** | **Alpha** for smoke, **Additive** for glowing fire, or **Opaque** for debris. |
| **Trail Texture**, **Trail Material** | What [trails](#trails-of-particles) draw with. |
| **Flat** | Draws among sprites for a 2D camera, ordered by **Sorting Layer** and **Order in Layer**. |

## Numbers that change: curves and gradients

Click **▾** at the right of a number's row to pick **Constant**, **Curve**, or a random value per particle between two constants or two curves. Colors have the same kinds, with gradients. A curve runs over the particle's life in a lifetime module, and over the emitter's cycle for a start value.

Click the small curve or gradient in the row to edit it, and double-click to add a key. **Bottom** and **Top** rescale a curve's grid.

## Collisions

Turn on the **Collision** module to make particles bounce off surfaces.

| Property | Description |
| --- | --- |
| **Mode** | **Planes** hits every [Particle Plane](#particle-plane). **World** hits the scene's colliders, through a physics package. |
| **Dampen**, **Bounce**, **Lifetime Loss** | Shares of speed lost, speed bounced back and lifetime lost on a hit. |
| **Min Kill Speed**, **Max Kill Speed** | A particle slower or faster than these after a hit dies. |
| **Radius Scale** | Collision radius as a share of particle size. |
| **Collides With**, **Collide With** | World mode. The layers particles hit, and the physics package. **Auto** uses Physics 2D for a flat emitter and Physics 3D otherwise. |

## Particle Plane

A Particle Plane is a surface for **Planes** mode that needs no physics package. Choose **Entity ▸ Effects ▸ Particle Plane** to make one. Particles hit the entity's XZ plane from either side.

| Property | Description |
| --- | --- |
| **Size** | Size along the entity's X and Z, in units. |
| **Infinite** | Makes the plane endless. |

For flat particles, rotate the plane into the XY plane so it acts as a line.

## Moved by force fields

The **External Forces** module lets [Particle Force Fields](force-field.md) on the layers in **Influenced By** move the particles, scaled by **Multiplier**.

## Sub-emitters

A sub-emitter is a child Particle Emitter with the **Sub Emitter** module on. It plays when its parent's particles are born, hit something or die, such as a splash where rain lands.

1. Select the parent emitter.
2. In the **Sub Emitters** section, click **Add Sub Emitter**.
3. Pick a trigger.

| Property | Description |
| --- | --- |
| **Trigger** | **Birth** follows each new particle. **Collision** and **Death** play one cycle where a particle hits or dies. |
| **Emit Probability** | Chance a trigger fires. |
| **Inherit** | Takes **Color**, **Size**, **Rotation** and **Lifetime** from the parent particle. |
| **Inherit Velocity** | Share of the parent particle's velocity added to new particles. |

Give a Collision or Death sub-emitter a burst at the start.

## Trails of particles

Turn on the **Trails** module to draw ribbons with the particles. In **Particle** mode each particle leaves a trail. In **Ribbon** mode, **Ribbon Count** ribbons run through the particles.

| Property | Description |
| --- | --- |
| **Ratio**, **Lifetime** | Share of particles with a trail, and how long a point lasts as a share of the particle's lifetime. |
| **Minimum Vertex Distance** | Distance between trail points, in units. |
| **Die with Particles** | Removes the trail when its particle dies. Off, it fades out. |
| **Texture Mode** | **Stretch** spans the texture once. **Tile** repeats it every **Tile Length** units. |
| **Size Affects** | Whether particle size scales trail **Width** or **Lifetime**. |
| **Inherit Particle Color** | Multiplies the trail color by the particle color. |
| **Color over Lifetime**, **Width over Trail**, **Color over Trail** | Trail color over the particle's life, and width and color from head to tail. |

## Emitters from code

Your C# plays, stops and emits through `world.Particles`, from any system. Calls take effect on the next frame.

```csharp
world.Particles.Play(fire);                // starts a cycle, unless one is running
world.Particles.Stop(fire);                // stops emitting; clear: true removes the particles too
world.Particles.Emit(fire, 20);            // 20 now, up to Max Particles
ParticleState state = world.Particles.StateOf(fire);   // as of the last frame
```

`world.Particles.Read(entity)` returns the particles as of the last frame, in world space. Rust systems use `GameParticles` from `abyss_ffi`.

## In the Scripting API

- [WorldParticles](../../api/abyss.core.worldparticles.md)
- [Particle](../../api/abyss.core.particle.md) and [ParticleState](../../api/abyss.core.particlestate.md)
- [ParticleSubEmitter](../../api/abyss.core.particlesubemitter.md) and [SubEmitterTrigger](../../api/abyss.core.subemittertrigger.md)
- [WorldColliders](../../api/abyss.core.worldcolliders.md), [ColliderProvider](../../api/abyss.core.colliderprovider.md), [ColliderCast](../../api/abyss.core.collidercast.md) and [ColliderHit](../../api/abyss.core.colliderhit.md): the physics packages' colliders, which World mode casts against

## See also

- [Particle Force Field](force-field.md)
- [Trail](trail.md)
- [Rust in a game](../concepts/rust.md)
