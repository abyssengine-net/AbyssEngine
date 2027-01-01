# Tweens

A tween moves one of an entity's values to where you say, over the time you say: a door sliding open, a coin fading out, a panel growing in. You start one from code in a line, with no clip to make.

## Starting a tween

```csharp
world.Tween(door, Fields.Transform.Translation, to: new Vector3(0, 0, 2), seconds: 0.4f, ease: Ease.OutCubic);
world.Tween(coin, Fields.Sprite.Color, to: new Color(1f, 1f, 1f, 0f), seconds: 0.3f);
world.Tween(panel, Fields.Node.Width, to: UiLength.Percent(50), seconds: 0.2f);
```

The value starts from where it is and stays where the tween leaves it.

| Parameter | Description |
| --- | --- |
| `to` | Where the value goes. |
| `seconds` | How long it takes. 0 goes there at once. |
| `ease` | How it speeds up and slows down. The default is `Ease.OutQuad`. See [Eases](#eases). |
| `delay` | How long it waits before it starts, in seconds. |
| `loops` | How many times it plays. `Loops.Forever` plays until you stop it. |
| `pingPong` | `true` to go back every other time. |
| `unscaled` | `true` to move on real time, so it keeps going while the game is paused. |
| `from` | Where it starts. The default, `null`, is where the value is once the delay is over. |

## Fields

`Fields` lists the values a tween can move, each typed by what it holds. `Fields.Transform.Rotation` takes a `Quaternion` and `Fields.Sprite.Color` a `Color`, so a value of the wrong type doesn't compile.

| Component | Fields |
| --- | --- |
| **Transform** | `Translation`, `Rotation`, `Scale` |
| **Sprite** | `Color` |
| **Point Light**, **Spot Light** | `Color`, `Intensity`, `Range` |
| **Directional Light** | `Color`, `Illuminance` |
| **UI Transform** | `Translation`, `Scale`, `Rotation` (in degrees) |
| **UI Opacity** | `Opacity` |
| **Backdrop Filter** | `Blur`, `Saturation`, `Brightness`, `Liquid` |
| **Background Color**, **Border Color**, **Text Color**, **Image Node** | `Color` |
| **Node** | `Left`, `Top`, `Width`, `Height`, each a `UiLength` |

A rotation turns the shorter way round. A color is in sRGB from 0 to 1, alpha last.

Your game's build adds your own components to `Fields`: `Fields.Wobble.Offset` for a `Vector3` field `Offset` of a component `Wobble`. A tween moves a component's number fields, its `Vector2`, `Vector3`, `Vector4`, `Quaternion` and `Color` fields, and a struct's X, Y, Z and W numbers as a vector. A whole number moves through the numbers between and rounds.

The components of the packages your game uses are there too, always under their full names: `Fields.Abyss.Physics2D.Rigidbody2D.LinearVelocity` with Physics 2D, `Fields.Abyss.Navigation.NavMeshAgent3D.Speed` with Navigation. So adding a package never changes a name your code uses, and two packages' components of the same name are both there. Your own component takes the name before the engine's, whose are always there in full as `Abyss.Core.Fields`.

## Materials

A tween also moves a material's values. Give it the material and the value's key: one of your shader's, such as `Shaders.Glow.Speed` (see [Shaders](../graphics/shaders.md#from-code)), or one of the Standard material's under `Shaders.Standard`.

```csharp
world.Tween(coinMaterial, Shaders.Standard.Color, to: new Color(1f, 0.8f, 0f, 0f), seconds: 0.3f);
await flow.Tween(glow, Shaders.Glow.Speed, to: 6f, seconds: 0.5f);
context.Commands.Tween(lamp, Shaders.Standard.Emissive, to: bright, seconds: 0.2f);
```

| Standard key | Type |
| --- | --- |
| `Color`, `Emissive` | `Color` |
| `Metallic`, `Roughness`, `Reflectance` | `float`, from 0 to 1 |
| `AlphaCutoff` | `float`: where a material whose **Alpha Mode** is **Mask** cuts |
| `Tiling`, `Offset` | `Vector2` |

The tween changes the material itself, so everything drawn with it changes. To tween one entity alone, give it a copy of its own first:

```csharp
MaterialId own = context.Assets.CopyMaterial(context.Assets.MaterialOf(coin)!.Value);
context.Commands.SetMaterial(coin, own);   // the system declares AndSetMaterial and AndAnimate
context.Commands.Tween(own, Shaders.Standard.Color, to: clear, seconds: 0.3f);
context.Assets.Release(own);               // the coin keeps it
```

A whole number moves through the numbers between and rounds. A matrix isn't tweened. `world.StopTweens(material)` stops every tween of a material. When you press **Stop** in the editor, every material is put back as it was when you pressed **Play**.

An entity whose clip keys a value of its material gets a copy of its own as the clip first plays, which `MaterialOf` gives from then on (see [Material values](clips.md#material-values)).

## One tween per value

A tween replaces the one already moving its value. Asking for the same tween again carries it on, so a system can ask for the tween it wants every frame. While a tween moves a value, it wins over a clip that animates it.

## UI elements and style sheets

What a tween leaves of a UI element stays over its style sheets, as a style a web page's script sets does. A `:hover` rule or a class that restyles the element doesn't put the sheet's value back, and a `transition` in the sheet doesn't move it. This is true of where a tween ends and of where `StopTween` stops it.

To give the value back to the sheets, call `ClearStyle` on the element. The sheet's transition, if it has one, runs from where the value was:

```csharp
await flow.Tween(Buy.Entity, Fields.BackgroundColor.Color, to: red, seconds: 0.1f, loops: 2, pingPong: true);
Buy.ClearStyle(Fields.BackgroundColor.Color);   // its :hover color shows again
```

## Stopping and waiting

`world.Tween` returns a `TweenId`.

```csharp
TweenId slide = world.Tween(door, Fields.Transform.Translation, to: open, seconds: 0.4f);
TweenState now = world.StateOf(slide);   // Running, Done, Stopped, Replaced, Gone
world.StopTween(slide);                  // stops where it is
world.CompleteTween(slide);              // goes to the end at once
world.StopTweens(door);                  // stops every tween of the entity
```

In a flow, `await flow.Tween(...)` returns `true` once the tween gets there, or `false` if it was stopped or replaced, or its entity was removed. Tweens awaited one after another play in turn. To play two at once, start both, then await each (see [Flows](../scripting/lifecycle.md#flows)).

```csharp
await flow.Tween(door, Fields.Transform.Translation, to: open, seconds: 0.4f);
await flow.Tween(lamp, Fields.PointLight.Intensity, to: 800f, seconds: 0.2f);
```

`flow.Ended(tween)` waits for a tween started with `world.Tween`. A system starts one with `context.Commands.Tween(...)` and adds `StructuralAccess.AndAnimate` to its structural access.

## Eases

An ease sets how a tween speeds up and slows down on its way. `In` eases start slowly, `Out` eases end slowly, and `InOut` eases do both.

| Ease | Description |
| --- | --- |
| `Linear` | The same speed all the way. |
| `InQuad`, `InCubic`, `InQuart`, `InQuint` and their `Out` and `InOut` | Gentle to strong curves, Quad the gentlest. |
| `InSine`, `InExpo`, `InCirc` and their `Out` and `InOut` | Curves of other shapes. |
| `InBack` and its `Out` and `InOut` | Goes a little past the end, then back. |
| `InElastic` and its `Out` and `InOut` | Springs around the end before it settles. |
| `InBounce` and its `Out` and `InOut` | Bounces against the end. |
| `SmoothStep`, `SmootherStep` | Starts and ends gently. |

## In the Scripting API

- [World](../../api/abyss.core.world.md): tweens started, stopped and checked between frames.
- [GameCode](../../api/abyss.core.gamecode.md): tweens awaited in a flow.
- [CommandBuffer](../../api/abyss.core.commandbuffer.md): tweens started from a system.
- [Fields](../../api/abyss.core.fields.md) and [Field\<T\>](../../api/abyss.core.field-1.md): the values a tween moves.
- [ShaderParameter\<T\>](../../api/abyss.core.shaderparameter-1.md) and [Shaders.Standard](../../api/abyss.core.shaders.standard.md): the values of a material a tween moves.
- [Ease](../../api/abyss.core.ease.md), [TweenId](../../api/abyss.core.tweenid.md), [TweenState](../../api/abyss.core.tweenstate.md), [UiLength](../../api/abyss.core.uilength.md) and [Loops](../../api/abyss.core.loops.md).

## See also

- [Animation clips](clips.md)
- [The Animator](animator.md)
- [How a game runs](../scripting/lifecycle.md#flows)
