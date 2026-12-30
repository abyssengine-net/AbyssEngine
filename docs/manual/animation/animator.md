# The Animator

An Animator plays clips on an entity and everything under it. An animator controller picks what it plays from your game's data, and your code can play clips too. For the clips themselves, see [Animation clips](clips.md).

## Animator

The **Animator** component plays clips on the entities under it, which it finds by name. A model's prefab has one at its root when the model has clips or a skin.

| Property | Description |
| --- | --- |
| **Speed** | How fast it plays. 1 is normal, 0 paused. |
| **Controller** | The animator controller that picks what it plays during Play. With none, your code plays the clips. |
| **Unscaled Time** | Plays on real time, so it keeps going while the game is paused. Use it for a pause menu. |
| **Apply Root Motion** | Moves the entity by its clips' root motion. See [Root motion](clips.md#root-motion). |

## Animator controllers

An animator controller is a `.controller` file that says what an Animator plays and when.

1. In the **Project** panel, choose **+ ▸ Animation ▸ Animator Controller**.
2. Drop the new file on an Animator's **Controller** slot.
3. Double-click the file to open it in the Animator panel.

A controller is an ordered list of **states**, each with a clip and a **condition** over your components' fields. During Play, the first state whose condition holds plays, faded in from what played before. A state with no condition always holds, so put it last as the fallback.

## The Animator panel

Choose **Window ▸ Animator** (Ctrl+9). The panel shows the controller of the Animator selected in the **Hierarchy**, or a controller selected in the Project panel. Its [layers](#layers) are tabs, and each layer's states are rows in priority order.

- Click a row to edit the state in the **Inspector**.
- Drag a row to change its priority.
- Click **+ State** to add a state at the end.

A state below one that always holds can't play, so its name is grayed.

## States

| Property | Description |
| --- | --- |
| **Name** | The name fades and your code use. It must be unique in its layer. |
| **When** | The condition. Leave it empty for always. |
| **Plays** | **A clip**, **Blend Space 1D** or **Blend Space 2D**. |
| **Clip** | The clip it plays. |
| **Leaves** | When it may be left. See [When a state is left](#when-a-state-is-left). |
| **Speed** | How fast it plays, times the Animator's **Speed**. |

### Conditions

A condition is an expression such as `!Movement.Grounded && Movement.Speed < -2`, with the operators of C#. A `bool` field is true or false, and every other field is a number, so `Movement.Grounded > 1` is a mistake.

A field is a component name and a field name, or more names for a field inside a struct, such as `Transform.translation.y`. When two C# components share a name, use the full name, such as `MyGame.Movement`. Name a Rust component by its type name. A field is read from the Animator's entity, or else its nearest parent with the component.

### When a state is left

| Leaves | Description |
| --- | --- |
| **As its condition fails** | When its condition stops holding, or one above it holds. The default. |
| **When its clip ends** | At the end of its clip or loop. Use it for a landing. |
| **After at least** | After it has played a number of seconds, so a value near a threshold doesn't flicker between two states. |

## Fades between states

Click a layer's tab to edit its fades in the **Inspector**. With [sync markers](clips.md#sync-markers), the new clip starts in step with the old one.

| Property | Description |
| --- | --- |
| **Fade** | How long a change of state fades, in seconds, and its curve. The default is 0.25 seconds, linear. |
| **Fades** | Fades for particular changes, each from a state or **Any state** to another. |

A change uses the first fade in **Fades** that names both states, then the first that names only the new state, then the layer's **Fade**.

## Blend spaces

A blend space mixes clips by your game's numbers and keeps them in step, so a walk turning into a run keeps its feet together. Set a state's **Plays** to **Blend Space 1D** for one number, such as Walk at 1 and Run at 2 along `Fox.Pace`, or **Blend Space 2D** for two.

| Property | Description |
| --- | --- |
| **Along**, or **Along X** and **Along Y** | The field the points are placed along, written `Component.Field`. |
| **Point 1**, **Point 2**… | Each point's clip and position. A blend space holds up to 64. |

Before Play, drag in the drawing under the points to preview the mix there.

## Layers

Each layer is laid over the ones under it by its **Weight**, so a character can look around while it walks. Click **+** beside the tabs to add a layer. The first layer is at the bottom and ignores **Weight**, **Blending** and the mask.

| Property | Description |
| --- | --- |
| **Name** | The name your code uses. |
| **Weight** | How much of the layer is laid over the layers under it, from 0 to 1. |
| **Blending** | **Override** replaces the layers under it on the masked bones. **Additive** adds each clip's movement from its first frame, for a breath or a flinch. |
| **Bones from** | For an Override layer, the model whose bones the mask uses. Tick bones in the tree to mask them. |

Without a mask, the layer moves every bone. When no state of an upper layer holds, the layer fades out.

## Playing clips from code

Your code can play a clip on any Animator. A system that plays clips adds `StructuralAccess.AndAnimate` to its structural access.

```csharp
// walk is a loaded ClipId (see Clips in code).
context.Commands.Play(hero, walk, fade: 0.3f, loop: true);   // in a system
world.Play(hero, walk, fade: 0.3f, loop: true);              // between frames
```

| Parameter | Description |
| --- | --- |
| `fade` | How long the clip takes to fade in, in seconds. 0 cuts to it. |
| `loop` | `true` to loop, `false` to play once. The default, `null`, uses the clip's **Loop**. |
| `layer`, `priority` | On an Animator with a controller, the layer to play on and the priority. See [Actions](#actions). |

Playing a clip that's already playing carries it on, so a system can ask for the clip it wants every frame. `Stop` stops every clip an Animator plays, or with a controller, what your code played. `world.AnimatorOf(entity)` returns what it plays now.

### Actions

On an Animator with a controller, a clip your code plays is an **action**. It plays over the states of a layer, the first unless you name another, until it ends or you stop it. A new action replaces the current one, unless the current one has a higher priority.

```csharp
AnimationAction swing = world.Play(hero, attack, fade: 0.1f, layer: "Upper", priority: 5);
ActionState now = world.StateOf(swing);   // Playing, Played, Stopped, Replaced, Refused
```

`context.Commands.Play` returns the action too. Its state is `Unknown` until the system's commands apply, after the system runs.

In a flow, `await flow.Play(...)` returns `true` once the clip played to the end, or `false` if it was stopped, replaced or refused. `flow.Ended(action)` waits for an action played with `world.Play` or `context.Commands.Play`.

### Layer weights from code

`SetLayerWeight` fades a layer to a weight, which lasts until the game stops. `world.LayersOf(entity)` returns each layer as it runs.

```csharp
context.Commands.SetLayerWeight(fox, "Look", 0f, fade: 0.4f);
```

## Animation events in code

An event is a struct marked `[AnimationEvent]`, placed on a clip with **Event** (see [Events](clips.md#events)). Declare it like a component, as a `partial` struct.

```csharp
[AnimationEvent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Footstep
{
    [Range(0, 1)] public int Foot;            // 0 the left, 1 the right
}
```

A system reads the events fired on the last frame, on every Animator, in order. Each is a `Fired<T>` with the Animator's entity, the clip, the event's time, the clip's weight, and the struct.

```csharp
foreach (Fired<Footstep> step in context.Events<Footstep>())
{
    if (step.Event.Foot == 0) { /* step.Animator put its left foot down */ }
}
```

A flow waits for the next event on one Animator with `await flow.AnimationEvent<Footstep>(fox)`. `[AnimationEvent(Name = "Step")]` sets the name clips know the event by.

## In the Scripting API

- [World](../../api/abyss.core.world.md): clips played between frames.
- [CommandBuffer](../../api/abyss.core.commandbuffer.md) and [StructuralAccess](../../api/abyss.core.structuralaccess.md): clips played from a system.
- [AnimationAction](../../api/abyss.core.animationaction.md) and [ActionState](../../api/abyss.core.actionstate.md): an action and its state.
- [AnimatorState](../../api/abyss.core.animatorstate.md) and [PlayingClip](../../api/abyss.core.playingclip.md): what an Animator plays.
- [LayerRun](../../api/abyss.core.layerrun.md) and [StateRun](../../api/abyss.core.staterun.md): layers and states as they run.
- [GameCode](../../api/abyss.core.gamecode.md): actions and events awaited in a flow.
- [AnimationEventAttribute](../../api/abyss.core.animationeventattribute.md) and [Fired\<T\>](../../api/abyss.core.fired-1.md): an event declared, and one a clip fired.

## See also

- [Animation clips](clips.md)
- [Tweens](tweens.md)
- [Models](../graphics/models.md)
- [Systems](../scripting/systems.md)
