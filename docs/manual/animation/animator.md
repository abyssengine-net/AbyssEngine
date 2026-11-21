# The Animator

An Animator plays clips on an entity and everything under it. An animator controller picks what it plays from your game's data, and your code can play clips too. For the clips themselves, see [Animation clips](clips.md).

## Animator

The **Animator** component plays clips on the entities under it, which it finds by name. A model's prefab has one at its root when the model has clips or a skin. The editor also adds one when you make a sprite from frames or click **Create** in the Animation window. You can add one with **Add Component**.

| Property | Description |
| --- | --- |
| **Speed** | How fast it plays. 1 is normal, 2 twice as fast, 0 paused. |
| **Controller** | The animator controller that picks what it plays during Play. Drop a `.controller` file on it. With none, your code plays the clips. |
| **Unscaled Time** | Plays on real time, so it keeps going while the game is paused and ignores the time scale. Use it for a pause menu. |
| **Apply Root Motion** | Moves the entity by its clips' root motion. Off by default. See [Root motion](clips.md#root-motion). |

Under the properties, the Inspector shows each clip playing, its progress and its weight.

Unless **Unscaled Time** is ticked, clips stop while the game is paused, move one frame at each Step, and follow the time scale.

## Animator controllers

An animator controller is a `.controller` file that says what an Animator plays and when. To make one, choose **Animator Controller** in the **Project** panel **+** menu, or **New Animator Controller** in a folder's right-click menu. This makes `NewController.controller` with one layer named **Base**. Drop it on an Animator's **Controller** slot.

A controller is an ordered list of **states**. Each state has a clip and a **condition**. During Play, the first state whose condition holds plays, faded in from what played before. The list order is the priority. A state with no condition always holds, so put it last as the fallback.

```text
Fall     !Movement.Grounded && Movement.Speed < -2    hero › Fall
Move     Fox.Pace > 0.1                               Walk at 1, Run at 2, along Fox.Pace
Survey   (always)                                     fox › Survey
```

Conditions read your components' fields directly. A system writes `Fox.Pace`, and the controller reads it.

To open a controller in the Animator panel, double-click it, or pick it and click **Open in Animator** in the Inspector.

## The Animator panel

Choose **Window ▸ Animator** (Ctrl+9). The panel shows the controller of the Animator picked in the **Hierarchy**, or a controller picked in the Project panel.

The controller's layers are tabs along the top, with **+** to add a layer (see [Layers](#layers)). Under them, the layer's states are listed one per row:

| Column | Description |
| --- | --- |
| **State** | A grip to drag the row, a dot lit while the condition holds, and the name. |
| **Plays** | The clip, such as `fox › Walk`, or the blend space's clips. |
| **When** | The condition, or *always*, and when the state may be left. |
| **Weight** | How much of the state is drawn, during Play. |

- Click a row to edit the state in the **Inspector**.
- Drag a row to change its place in the list.
- Right-click a row for **Duplicate**, **Move Up**, **Move Down** and **Delete**.
- Click **+ State** to add a state called **New State** at the end.

A state below one that always holds can't play, so its name is grayed. A condition with a mistake is shown in red, and its state doesn't play.

During Play, the panel lights the playing state and each condition that holds, with a bar for each state's weight. *waits* means a state can't be left yet. A clip your code plays shows as a **From code** row.

Edits are saved to the controller file straight away, even during Play, and Ctrl+Z undoes them.

## States

Click a state's row to edit it in the **Inspector**. Its **⋮** button has the same menu as the row.

| Property | Description |
| --- | --- |
| **Name** | The name fades and your code use. It must be unique in its layer. |
| **When** | The condition. The state plays while it holds and no state above it does. Leave it empty for always. |
| **Plays** | **A clip**, **Blend Space 1D** or **Blend Space 2D**. |
| **Clip** | The clip it plays. Drop one on it, or pick one from the list. |
| **Leaves** | When it may be left for another state. See [When a state is left](#when-a-state-is-left). |
| **Speed** | How fast it plays, times the Animator's **Speed**. |

Under the properties, the Inspector says which fade leads into the state.

### Conditions

A condition is a short expression over your game's fields:

```text
!Movement.Grounded && Movement.VerticalSpeed < -2
```

- A field is a component name and a field name, such as `Movement.Speed`. A field inside a struct adds more names, such as `Transform.translation.y`.
- You can write numbers, such as `0.1` and `-2`, and `true` and `false`.
- `<`, `<=`, `>` and `>=` compare numbers. `==` and `!=` compare numbers or true and false values.
- `!` negates true and false, and `-` negates a number.
- `&&` and `||` join conditions, and parentheses group them.

The operators bind as in C#. A `bool` field is true or false, and every other field is a number. You can't mix them, so `Movement.Grounded > 1` is a mistake.

Name a C# component by its name, `Movement`, or its full name, `MyGame.Movement`, when two components share a name. Name a Rust component by its type name. Each field is read from the Animator's entity first, then from its nearest parent with the component. A condition whose field no entity has doesn't hold.

As you type, the Inspector checks the condition and suggests components and fields. Up and Down move through the suggestions, and Tab or Enter picks one. During Play, it shows whether the condition holds.

### When a state is left

| Leaves | Description |
| --- | --- |
| **As its condition fails** | When its condition stops holding, or one above it holds. The default. |
| **When its clip ends** | When its clip ends, or at the end of a loop. Use it for a landing. |
| **After at least** | After it has played a number of seconds. This stops a value near a threshold from flickering between two states. |

## Fades between states

A change of state fades the new clip in and the layer's other clips out. With [sync markers](clips.md#sync-markers), the new clip starts in step with the old one.

Click a layer's tab to edit its fades in the **Inspector**:

| Property | Description |
| --- | --- |
| **Fade** | How long a change of state fades, in seconds, and its curve: **Linear** or **Smooth**. The default is 0.25 seconds, linear. |
| **Fades** | Fades for particular changes, each from a state or **Any state** to another. **+ Fade** adds one. |

A change uses the first fade in **Fades** that names both states, then the first that names only the new state, then the layer's **Fade**.

## Blend spaces

A blend space mixes several clips by one or two of your game's numbers. Set a state's **Plays** to:

- **Blend Space 1D** to place clips along one number, such as Walk at 1 and Run at 2 along `Fox.Pace`. Between two points, the nearer clip is drawn more.
- **Blend Space 2D** to place clips on two numbers, such as a direction at each side for strafing. A value outside the points uses the nearest edge.

The clips play at once, kept in step, so a walk turning into a run keeps its feet together.

| Property | Description |
| --- | --- |
| **Along**, or **Along X** and **Along Y** | The field the points are placed along, written `Component.Field`. |
| **Point 1**, **Point 2**… | Each point's clip and position. The **X** button removes the point. |
| **+ Point** | Adds a point. A blend space holds up to 64. |

The Inspector draws the blend space under the points. Drag a point to move it. Before Play, drag anywhere else to preview the mix there.

## Layers

A controller can have several layers, with the first at the bottom. Each layer above is laid over the ones under it by its **Weight**. Use layers to have a character look around while it walks, or flinch while it runs.

Click **+** beside the tabs to add a layer called **New Layer**. Right-click a tab for **Move Left**, **Move Right** and **Delete**. The first layer can't be moved or deleted, and it ignores **Weight**, **Blending** and the mask.

| Property | Description |
| --- | --- |
| **Name** | The name your code uses. |
| **Weight** | How much of the layer is laid over the layers under it, from 0 to 1. |
| **Blending** | **Override** replaces the layers under it on the bones its mask ticks. **Additive** adds each clip's movement from its first frame, for a breath or a flinch. |
| **Fade** and **Fades** | See [Fades between states](#fades-between-states). |
| **Bones from** | For an Override layer, the model whose bones the mask uses. |

To mask an Override layer, pick a model in **Bones from** and tick bones in the tree. Ticking a bone ticks the bones under it. Without a mask, the layer moves every bone.

When no state of an upper layer holds, the layer fades out and the layers under it show through.

## Playing clips from code

Your code can play a clip on any Animator. In a system, use the command buffer and add `StructuralAccess.AndAnimate` to its structural access. Code that runs between frames, such as a flow, calls the world.

This system plays a walk while a character moves and an idle while it stands, on an Animator with no controller. `Walker` is a component of the game, and `HeroClips` keeps the loaded clips:

```csharp
[StructLayout(LayoutKind.Sequential)]
public struct HeroClips
{
    public ulong Idle;
    public ulong Walk;
}

// In a plugin's Build:
World world = schedule.World;
ResourceType<HeroClips> clips = world.RegisterResource<HeroClips>();
world.InsertResource(clips);

schedule.Add("Gaits", [world.Component<Walker>().Read()], default, [clips.Write()], context =>
{
    ref HeroClips loaded = ref context.ResourceMut<HeroClips>(0).Value;
    if (loaded.Walk == 0)
    {
        loaded.Idle = context.Assets.LoadClip(Addresses.Characters.Hero.Idle).Value;
        loaded.Walk = context.Assets.LoadClip(Addresses.Characters.Hero.Walk).Value;
    }

    foreach (Chunk chunk in context.Chunks)
    {
        ReadOnlySpan<Walker> walkers = chunk.GetReadOnlySpan<Walker>(0);
        ReadOnlySpan<ulong> entities = chunk.Entities;
        for (int at = 0; at < walkers.Length; at++)
        {
            ClipId wanted = new(walkers[at].Speed > 0.1f ? loaded.Walk : loaded.Idle);
            context.Commands.Play(entities[at], wanted, fade: 0.3f, loop: true);
        }
    }
}, structural: StructuralAccess.None.AndAnimate);
```

`Play` takes the Animator's entity, the clip, and these optional parameters:

| Parameter | Description |
| --- | --- |
| `fade` | How long the clip takes to fade in, in seconds. 0 cuts to it. |
| `loop` | `true` to loop, `false` to play once. The default, `null`, uses the clip's **Loop**. |
| `layer`, `priority` | On an Animator with a controller, the layer to play on and the priority. See [Actions](#actions). |

Playing a clip that's already playing carries it on, so a system can ask for the clip it wants every frame. A clip that played once and finished starts again.

`Stop` stops every clip an Animator plays. With a controller, it stops only what your code played, and the states take over:

```csharp
context.Commands.Stop(fox);                        // in a system
AnimatorState state = flow.World.AnimatorOf(fox);  // between frames: what it plays now
if (state.Finished) { /* the clip it played last is done */ }
```

`AnimatorOf` returns each clip the Animator plays, with its progress, length and weight, the last clip played first.

### Actions

On an Animator with a controller, a clip your code plays is an **action**. It plays over the states of a layer, the first unless you name another. It holds the layer until it ends or you stop it, and then the states take over again.

One action plays on a layer at a time. A new action replaces it, unless the current one has a higher priority, in which case the new one is refused. That way a flinch only interrupts an attack when it should.

```csharp
// Between frames, as in a flow:
AnimationAction swing = world.Play(hero, attack, fade: 0.1f, layer: "Upper", priority: 5);
ActionState now = world.StateOf(swing);                     // Playing, Played, Stopped, Replaced, Refused

// In a system:
context.Commands.Play(hero, flinch, layer: "Upper", priority: 1);   // refused while the attack plays
context.Commands.Stop(hero, "Upper");                               // what code played on Upper; null for every layer
```

In a flow, `Play` waits for the action to end. It returns `true` if the clip played to the end, or `false` if it was stopped, replaced or refused. A looping clip ends only when it's stopped or replaced.

```csharp
schedule.AddFlow("Attack", async flow =>
{
    if (await flow.Play(hero, attack, layer: "Upper", priority: 5))
    {
        // the swing played through
    }
});
```

`flow.Ended(action)` waits the same way for an action played with `world.Play`.

### Layer weights from code

Your code can set a layer's weight, fading to it over a time. It lasts until the game stops.

```csharp
context.Commands.SetLayerWeight(fox, "Look", 0f, fade: 0.4f);   // in a system
world.SetLayerWeight(fox, "Look", 1f, fade: 0.4f);              // between frames
```

`world.LayersOf(entity)` returns each layer as it runs, with its state, weight and action, and each state's weight and condition.

```csharp
IReadOnlyList<LayerRun> layers = world.LayersOf(fox);
float laid = layers[1].Weight;                             // how much of the second layer is laid over
IReadOnlyList<float> mix = layers[0].States[0].Shares;     // a blend space's clips, each one's share
```

## Animation events in code

An event is a struct marked `[AnimationEvent]`, placed on a clip with **Event** (see [Events](clips.md#events)). Declare it like a component, as a `partial` struct. `[Range]`, `[Tooltip]` and `[HideInInspector]` work on its fields.

```csharp
[AnimationEvent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Footstep
{
    [Range(0, 1)] public int Foot;            // 0 the left, 1 the right
    [Range(0f, 1f)] public float Volume;
}
```

A system reads the events fired on the last frame, on every Animator, in order. Each is a `Fired<T>` with the Animator's entity, the clip, the event's time, the clip's weight, and the struct.

```csharp
foreach (Fired<Footstep> step in context.Events<Footstep>())
{
    if (step.Event.Foot == 0) { /* step.Animator put its left foot down */ }
}
```

A flow can wait for the next event on one Animator:

```csharp
Fired<Footstep> next = await flow.AnimationEvent<Footstep>(fox);
```

`[AnimationEvent(Name = "Step")]` sets the name clips know the event by. The default is the type name.

## The controller file

A controller is a JSON file. Anything it leaves out has the editor's defaults: a fade of 0.25 seconds, linear, a speed of 1, leaving as the condition fails, and a layer weight of 1 that overrides every bone.

```json
{
  "abyssController": 3,
  "layers": [
    {
      "name": "Base",
      "fade": 0.4,
      "fades": [ { "to": "Move", "seconds": 0.4 } ],
      "states": [
        {
          "name": "Move",
          "when": "Fox.Pace > 0.1",
          "blend": {
            "along": "Fox.Pace",
            "points": [
              { "clip": "models/fox/fox.glb#Walk", "model": "fba788ef5f244de79da49a4380a06761", "at": 1 },
              { "clip": "models/fox/fox.glb#Run", "model": "fba788ef5f244de79da49a4380a06761", "at": 2 }
            ]
          }
        },
        { "name": "Survey", "clip": "models/fox/fox.glb#Survey", "model": "fba788ef5f244de79da49a4380a06761" }
      ]
    },
    {
      "name": "Look",
      "mask": { "from": "models/fox/fox.glb", "model": "fba788ef5f244de79da49a4380a06761", "bones": ["b_Neck_04", "b_Head_05"] },
      "states": [ { "name": "Survey", "when": "Fox.Looks", "clip": "models/fox/fox.glb#Survey", "model": "fba788ef5f244de79da49a4380a06761" } ]
    }
  ]
}
```

A clip is named by its model's path and the clip name. `model` is the model's identity, so a moved model is still found.

## Notes

- An action played on a layer the controller doesn't have plays on the first layer, and the log says so once.
- A clip played on an instance whose prefab hasn't loaded yet plays once it loads.
- An Animator under another Animator moves the entities under it.
- On the Animator's first frame, each layer cuts to its state with no fade.

## In the Scripting API

- [World](../../api/abyss.core.world.md): `Play`, `Stop`, `SetLayerWeight`, `AnimatorOf` and `LayersOf`, between frames.
- [CommandBuffer](../../api/abyss.core.commandbuffer.md) and [StructuralAccess](../../api/abyss.core.structuralaccess.md): clips played from a system, which declares `AndAnimate`.
- [AnimationAction](../../api/abyss.core.animationaction.md) and [ActionState](../../api/abyss.core.actionstate.md): a clip played from code, and its state.
- [AnimatorState](../../api/abyss.core.animatorstate.md) and [PlayingClip](../../api/abyss.core.playingclip.md): what an Animator plays.
- [LayerRun](../../api/abyss.core.layerrun.md) and [StateRun](../../api/abyss.core.staterun.md): a controller's layers and states as they run.
- [GameCode](../../api/abyss.core.gamecode.md): `Play`, `Ended` and `AnimationEvent<T>`, awaited in a flow.
- [AnimationEventAttribute](../../api/abyss.core.animationeventattribute.md) and [Fired\<T\>](../../api/abyss.core.fired-1.md): an event declared, and one a clip fired.

## See also

- [Animation clips](clips.md)
- [Models](../graphics/models.md)
- [Systems](../scripting/systems.md)
