# Camera shots

A camera shot is a place a 3D camera can be, such as the player's eyes, a corner of a room or a view the mouse turns. A camera with a **Camera Director** shows one shot at a time during Play and moves between shots on its own.

## Make a first-person camera

1. Choose **Entity ▸ Camera ▸ First Person Shot**. This makes a shot with **First Person** and **Look Control**, and its **Look Action** is the game's **Player/Look**. It also adds a Camera Director to each 3D camera in the scene that has none.
2. Drag the player from the Hierarchy to the shot's First Person **Target**.
3. Lock the cursor when Play starts, with `world.Cursor.Lock()` (see [The cursor](../input/devices.md#the-cursor)). The mouse turns the view only while the cursor is locked, so a menu's pointer doesn't. A stick always turns it.

Move the player the way it looks with the shot's angles (see [From code](#from-code)).

## Camera Director

A **Camera Director** on a camera shows the live shot during Play. The live shot is the active Camera Shot with the highest **Priority**, and of those, the one made active last. Make a shot active, or make the live shot inactive, and the camera moves to the new live shot. With no shot to show, the camera stays where it is.

The camera takes the shot's field of view. Out of Play, the camera stays where you placed it.

## Camera Shot

| Property | Description |
| --- | --- |
| **Priority** | Which shot the camera shows. The default is 10. |
| **Blend In** | How long the camera takes to move here from the shot it showed, in seconds. 0 cuts. The default is 0.5. |
| **Blend Curve** | **Ease In Out** starts and ends slowly. **Linear** goes at one speed. |
| **Field Of View** | How much the camera sees from top to bottom, in degrees. The default is 60. |

The first shot in Play is a cut. While the camera blends, the shot it comes from keeps moving. A blend cut short by another starts from where the camera was.

A shot with nothing else on it stays where you place it, turned as you turn it. A shot with First Person, Look Control or Look At Target moves itself, so its Transform says where the view is.

## First Person

**First Person** puts the shot at an entity's eyes.

| Property | Description |
| --- | --- |
| **Target** | The entity whose eyes the view is at. |
| **Eye Offset** | Where the eyes are from the target, in units, turned as the target is turned. The default is 1.6 units up. |

Without a Look Control, the view faces the way the target faces.

## Look Control

A **Look Control** turns the shot by its **Yaw** and **Pitch**, which the player changes with the **Look Action**.

| Property | Description |
| --- | --- |
| **Look Action** | The input action that turns the view, a vector such as **Player/Look**. Choose it from the game's actions. |
| **Mouse Sensitivity** | How far the mouse turns the view, in degrees for each count it moves. The default is 0.1. |
| **Stick Sensitivity** | How fast a stick held all the way turns the view, in degrees a second. The default is 180. |
| **Invert Y** | Pushing up looks down. |
| **Pitch Min**, **Pitch Max** | The lowest and highest the view looks, in degrees. The defaults are −80 and 80, and nothing goes past 89 either way. |
| **Smoothing** | How long the view takes to turn as far as the input says, in seconds. 0 turns at once. |
| **Reads Input** | Whether the Look Action turns the view. Off, only code turns it. |
| **Yaw** | Which way the view faces, in degrees: 0 looks along −Z, and more turns left. |
| **Pitch** | How far up the view looks, in degrees: 0 is level. |

Only the live shot reads its Look Action. A shot that goes live takes the way the view looked, so the view doesn't jump when shots change.

Mouse Sensitivity turns the mouse's motion after its binding's **Scale** (see [Actions, maps and bindings](../input/actions.md#actions-maps-and-bindings)). Any other input, such as a stick, turns by Stick Sensitivity.

## Look At Target

**Look At Target** turns the shot toward an entity. On a shot with nothing else, it makes a fixed camera that turns to keep the player in view.

| Property | Description |
| --- | --- |
| **Target** | The entity the view turns toward. |
| **Offset** | Where the view looks from the target, in units, such as up at the head instead of the feet. |

On a shot with a Look Control too, Look At Target turns the view, and the Look Control's angles follow it. When the target is gone, the view stays where it was looking.

## Shake

`world.Cameras.Shake(camera, strength, seconds)` shakes a 3D camera by turning it up to `strength` degrees and moving it a little, fading out over `seconds`. On a camera with a Camera Director, the shake is on top of the shot.

```csharp
world.Cameras.Shake(camera, strength: 2f, seconds: 0.4f);
```

## From code

`world.Cameras.LiveShot(camera)` gives the shot a camera shows, or 0 when it shows none or outside Play. `world.Cameras.Look(shot)` gives its Look Control's angles as a `LookAngles`, and `world.Cameras.SetLook(shot, look)` turns it at once.

```csharp
// In your plugin's Build. _camera: the entity with the Camera Director. Player: your component.
World world = schedule.World;
schedule.Add("Walk", [world.Transform().Write(), world.Component<Player>().Read()], context =>
{
    ulong shot = world.Cameras.LiveShot(_camera);
    if (shot == 0) return;
    LookAngles look = world.Cameras.Look(shot);
    Vector2 move = context.Input.Vector(Actions.Player.Move);
    Vector3 step = (look.Forward * move.Y + look.Right * move.X) * 5f * context.DeltaTime;
    foreach (Chunk chunk in context.Chunks)
    {
        Span<Transform> transforms = chunk.GetSpan<Transform>(0);
        for (int i = 0; i < transforms.Length; i++)
        {
            transforms[i].Translation += step;
            transforms[i].Rotation = look.Facing;   // the body turns with the view
        }
    }
});
```

To kick the view up for a gun's recoil:

```csharp
LookAngles now = world.Cameras.Look(shot);
world.Cameras.SetLook(shot, now with { Pitch = now.Pitch + 2f });
```

`Forward` and `Right` lie along the ground, a unit long. `SetLook` keeps the pitch inside the shot's limits and drops what its Smoothing still had to turn. `Look` and `SetLook` throw for an entity with no Look Control.

To change shots, make them active or inactive with `world.SetActive`, or set their fields from C# with `World.LayoutOf` and its field views (see [How C# sees a Rust component](../concepts/rust.md#how-c-sees-a-rust-component)). In Rust the components are `abyss_ffi::CameraDirector`, `CameraShot`, `FirstPerson`, `LookControl` and `LookAtTarget`, and `abyss_ffi::live_shot`, `look_of` and `set_look` work as the C# calls do.

## In the Scripting API

- [WorldCameras](../../api/abyss.core.worldcameras.md): `LiveShot`, `Look`, `SetLook` and `Shake`, through [World.Cameras](../../api/abyss.core.world.md#cameras).
- [LookAngles](../../api/abyss.core.lookangles.md): which way a view looks.

## See also

- [Cameras](cameras.md)
- [Input actions](../input/actions.md)
- [Keyboard, mouse and gamepads](../input/devices.md)
- [2D cameras](../2d/cameras-2d.md)
