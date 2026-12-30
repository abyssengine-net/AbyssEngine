# Replication

Replication copies a server's entities to its players. The server builds an instance of a networked prefab, and every player has one too, kept as the server has it until the server despawns it.

## A networked prefab

1. Select the prefab's top entity and add **Networked** in the Inspector (**Add Component**).
2. Mark each component of yours to copy `[Replicated]`.
3. On the server, instantiate the prefab as any other.

```csharp
[AbyssComponent, Replicated]
public partial struct Health
{
    public int Points;
}
```

Each player builds its own instance of the same prefab, where the server placed it. From then on, what the server changes is changed on every player: the instance's Transform, its `Networked`, and each `[Replicated]` component, added, changed or taken away. A player that joins late is sent everything there is first.

## In a scene

An entity placed in a scene, such as a door or a pickup, can be networked too: add **Networked** to it in the scene. Every copy of the game that loads the scene has the entity already, so nothing is built for it. Each player's entity at the same place in the same scene follows the server's, and goes as the server despawns it, as a pickup taken does. A player who joins later, or loads the scene later, finds it gone too.

## The server's levels

Players are in the server's levels. As the server loads a scene, each player loads it too, beside its own scenes, and as the server unloads one, each player unloads it. So a level change is the server's alone to make: load the next level on the server, and every player follows. A scene a player loads of its own, such as its interface, the server never had, so it stays.

## Who it belongs to

`Networked` says which entity is which, the same on every side:

| Field | Description |
| --- | --- |
| `Id` | The server's number for it, the same in every copy of the game. 0 until the server first sends it. |
| `Owner` | The player it belongs to, as the server gave it: `NetPlayer.None` for nobody's. |
| `Movement` | Who moves it: `Server`, the default; `Owner` (see [Owners move their own](#owners-move-their-own)); or `Predicted`, the server with its owner's game ahead of it (see [Predicted movement](#predicted-movement)). Set on the prefab, as **Movement**. |

The server gives an entity to a player with `Server.SetOwner`, at once after instantiating it:

```csharp
foreach (NetPlayer joined in network.Server.Joined)
{
    ulong ship = context.Commands.Instantiate(shipPrefab, Vector3.Zero, Quaternion.Identity);
    network.Server.SetOwner(ship, joined);
}
```

A host's own player joins as hosting starts, which with `--host`, or hosting on the game's first frame, can be before the game is ready to build for it. Such a game builds, once it is ready, for each of `Server.Players` that has nothing yet.

A player finds its own by its owner. Read `Networked` with `world.Networked()`:

```csharp
schedule.Add("Find my ship", [world.Networked().Read()], context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        ReadOnlySpan<Networked> marks = chunk.GetReadOnlySpan<Networked>(0);
        for (int i = 0; i < marks.Length; i++)
        {
            if (marks[i].Owner == context.Network.Client.Player)
            {
                // chunk.Entities[i] is this player's ship.
            }
        }
    }
});
```

## Players ask, the server decides

A player's change to a copied value stands only until the server's next. So a player tells the server what it wants, and the server changes the entity: its controls each step as an [input](#inputs), and anything else, such as buying an item, as a [message](messages.md):

```csharp
[NetMessage]
public partial struct Buy
{
    public int Item;
}

// A player, as it buys.
network.Client.Send(new Buy { Item = item });

// The server, which gives the item to a player who can pay for it.
foreach (NetReceived<Buy> bought in network.Server.Received<Buy>())
{
    Sell(bought.From, bought.Message.Item);
}
```

A host's own player plays the same way: what it sends its own server never crosses the network.

## Inputs

A player's controls for a fixed step, such as which way it steers and whether it jumps, are a component marked `[NetInput]`. Put the component on the entities a player controls, set it once a step from an input system with `SetInput`, and read it in fixed systems as any other component:

```csharp
[AbyssComponent, NetInput]
public partial struct Steer
{
    public Vector2 Move;
    public bool Jump;
}

[AbyssSystem(Input = true)]
private static void ReadSteer(in SystemContext context)
{
    context.Network.SetInput(new Steer
    {
        Move = context.Input.Vector(Actions.Player.Move),
        Jump = context.Input.Pressed(Actions.Player.Jump),
    });
}

[AbyssSystem(Fixed = true)]
[MethodImpl(MethodImplOptions.AggressiveInlining)]
private static void Drive(ref Transform transform, in Steer steer, in SystemContext context)
{
    // A player's copies are where the server puts them.
    if (context.Network.IsClient && !context.Network.IsServer)
    {
        return;
    }

    transform.Translation += new Vector3(steer.Move.X, 0f, -steer.Move.Y) * 5f * context.DeltaTime;
}
```

Input systems run at the start of each fixed step, before its fixed systems, and read the devices as a fixed system does: a press counts in the one step after it. As they end, the engine writes the input into that component on each entity this player owns, and on each entity that is not networked. An entity another player owns reads zero, and so does every entity in a step where nothing set the input. A game of one works the same way, as every entity is its player's.

A player's game also sends each step's input to the server. The server writes it into the entities that player owns at its own step of the same number, so the same fixed system, run on the server, moves each player's entities by that player's controls. A player's steps run ahead of the server's by as long as its input takes to arrive, and two steps more: its fixed clock runs up to 5% faster or slower to stay there. Where a step's input comes late or is lost, the server uses that player's last one again. A player still sees its copy where the server has it, so what it presses shows a round trip later, unless it predicts it (see [Predicted movement](#predicted-movement)).

`SetInput` throws outside an input system. A server with no player of its own, started with `Serve`, has no input to set, so `SetInput` does nothing there.

An input holds what the player did, not what came of it: a direction and a button, not a position. It is at most 256 bytes, and like a message it holds values only: the build warns of a field holding a number that means something only in this copy of the game (`ABYSS077`). An `EntityRef` in an input, such as the target a player aims at, names on the server the server's entity of the copy it named, and nothing where that entity is not networked.

The server writes a player's input into an entity it gave them a moment ago, which their game does not have yet: those steps' inputs were made for the entity before, such as a fighter that went down, and would turn the new one the way the old one looked. Where that matters, name in the input the entity it is meant for, once the player's game has it, and leave an entity alone in a step whose input names another:

```csharp
[AbyssComponent, NetInput]
public partial struct Controls
{
    public EntityRef Fighter;   // set once this player's game has its fighter
    public float Yaw;
}

// In the fixed system: controls meant for another fighter leave this one as it was spawned.
if (controls[i].Fighter.Entity != entities[i])
{
    continue;
}
```

## Predicted movement

A character the server moves is fair to everyone, but its player sees what they press a round trip late. Set **Movement** to **Predicted** on the prefab's **Networked**, and mark the fixed systems that move it `Predicted`. The owner's game then moves its own copy at once, by its own input, and the server moves the real one by the same input a little later:

```csharp
[AbyssSystem(Fixed = true, Predicted = true)]
[MethodImpl(MethodImplOptions.AggressiveInlining)]
private static void Drive(ref Transform transform, in Steer steer, in SystemContext context)
{
    transform.Translation += new Vector3(steer.Move.X, 0f, -steer.Move.Y) * 5f * context.DeltaTime;
}
```

A system added by hand is made one with `schedule.Fixed.Predict(id)`, where `id` is what `schedule.Fixed.Add` returned. Only a fixed system can be predicted: marking another one is a build error (`ABYSS079`).

On a player's machine, a predicted system sees only the copies that player predicts: its own entities whose **Movement** is **Predicted**. Everything else there is where the server has it, as ever. On the server, and in a game of one, it sees every entity it matches, as any fixed system does.

After each step, a player keeps what each copy it predicts is: its Transform and its `[Replicated]` components. The server's state of each step comes back with its updates. The player then compares the server's state with what it kept for the same step. If the server's Transform is more than a millimeter away, or turned more than a tenth of a degree, or any other value differs at all, other than one copied for prediction only (below), the player puts the copy right before its next step. It writes the server's values into the copy, then runs the predicted systems again for each step since, with the inputs it had. The copy ends where the server will have it once the server has those inputs too. While the two agree, as they do while nothing but the player's input moves the copy, nothing is run again. The server sends a predicted entity as its last step left it, so a value its frame systems change after the step reaches the player with the next one.

A correction is not shown as a jump. The copy is drawn where it was and slides to where it is over a tenth of a second, while its Transform, which its steps and every system read, is where it is at once. A copy moved further than 2 meters, such as by a teleport, is drawn there at once.

While the steps since run again, `context.Network.IsReplaying` is true. Only the predicted systems run, and `Time.FixedSteps` and `Time.ElapsedTime` are those of the step being run again. A sound, an effect or a message belongs in a step's first run only:

```csharp
if (steer.Jump && !context.Network.IsReplaying)
{
    // Play the jump sound once.
}
```

A networked instance, such as a thrown ball, needs no such check: spawn it with `context.Network.Spawn` (see [Spawned ahead](#spawned-ahead)), and a step run again does not spawn it twice.

A predicted system moves a copy by its input and by what is copied of it: its Transform and its `[Replicated]` components. Nothing else it reads is put right. Keep everything else that decides where the copy goes, such as its velocity, on the entity in a component marked `[Replicated(PredictionOnly = true)]`:

```csharp
[AbyssComponent, Replicated(PredictionOnly = true)]
public partial struct Velocity
{
    public Vector3 Value;
}
```

Such a component is sent only to the player predicting the entity, and only to put its copy right: it is written into the copy with the server's Transform, and never compared, so a speed a hair off what the server has does not put the copy right at every step. The other players are not sent it, and their copies keep the one their prefab gave them.

A system that moves entities by itself rather than through a predicted system, such as a physics step, asks `context.Network.MovesHere(networked)` whether this copy of the game moves an entity. A copy it does not move is where its Transform puts it.

A [Character Controller 2D](../physics-2d/characters.md#in-a-networked-game) or [Character Controller 3D](../physics-3d/characters.md#in-a-networked-game) is predicted this way: physics walks it again with the rest.

## Spawned ahead

A ball, a rocket or a mine that a player's press spawns shows up a round trip late if only the server builds it. Spawn it with `context.Network.Spawn` from a predicted system instead, for the player whose input it answers:

```csharp
SystemId throwing = schedule.Fixed.Add("Throw", [world.Component<Steer>().Read(), world.Networked().Read(), world.Transform().Read()], context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        ReadOnlySpan<Steer> steering = chunk.GetReadOnlySpan<Steer>(0);
        ReadOnlySpan<Networked> marks = chunk.GetReadOnlySpan<Networked>(1);
        ReadOnlySpan<Transform> placed = chunk.GetReadOnlySpan<Transform>(2);
        for (int i = 0; i < steering.Length; i++)
        {
            if (steering[i].Throw)
            {
                context.Network.Spawn(_ball, placed[i].Translation, Quaternion.Identity, marks[i].Owner);
            }
        }
    }
}, structural: StructuralAccess.None.AndInstantiate);
schedule.Fixed.Predict(throwing);
```

The server builds the instance, owned by that player from the start. The player's game builds one too, at once, and predicts it like its other copies, so set **Movement** to **Predicted** on the prefab for a ball that predicted systems fly. When the server's copy arrives, it is that same entity: nothing is built twice, and where the two differ, the copy is put right. If the server never spawned it, for example because the player's input came too late, the player's instance goes when the server's state of that step arrives.

A step run again in a correction builds nothing new: `Spawn` finds the instance it built in that step and places it where it now says. One the steps run again no longer spawn goes. Other players' games build nothing and get the server's copy as usual. In a game of one, `Spawn` builds the instance as `Instantiate` does.

`Spawn` returns the instance's top entity, so the system can add components to it, as after `Instantiate`; in other players' games it returns 0. The prefab's top has **Networked**. Load the prefab first: an instance whose prefab is still loading is built late. Only a predicted system can call `Spawn`.

## Owners move their own

A player's own character should answer at once, not after a trip to the server and back. Set **Movement** to **Owner** on the prefab's **Networked**: the owner's copy keeps the Transform its own systems give it, which goes to the server and from there to everyone else. Move it as a game of one would:

```csharp
schedule.Add("Move my ship", [world.Networked().Read(), world.Transform().Write()], context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        ReadOnlySpan<Networked> marks = chunk.GetReadOnlySpan<Networked>(0);
        Span<Transform> placed = chunk.GetSpan<Transform>(1);
        for (int i = 0; i < marks.Length; i++)
        {
            if (marks[i].Owner == context.Network.Client.Player)
            {
                placed[i].Translation += step;
            }
        }
    }
});
```

The server shows the entity a tenth of a second behind its owner, gliding between the Transforms that arrive, as a player shows the server's copies, and passes the owner's newest on to everyone else at once.

The server takes a Transform only from the player who owns the entity, and trusts where that player says it is: right among friends, not where a player could cheat to win. There, predict it instead (see [Predicted movement](#predicted-movement)): it answers its owner as fast, and the server stays in charge of where it is.

## Hits where the player saw them

A player sees the server's copies a tenth of a second behind the server, and their inputs take a moment to arrive. By the time a shot reaches the server, the enemy under the player's crosshair has moved on. Checked against the world as it is, the shot would miss what the player hit on their screen, and miss more the slower their connection. So the server checks it against the world as the player saw it. This is called lag compensation.

Each step's input says which moment of the server the player's screen showed, and the server keeps where each networked entity was after each of its steps. Ask [Physics 3D](../physics-3d/queries.md#as-a-player-saw-it) or [Physics 2D](../physics-2d/queries.md#as-a-player-saw-it) through `AsSeenBy(player)`: its queries find each entity where that player saw it, with the colliders under it, and everything else where it is. Nothing in the world moves.

```csharp
[AbyssComponent, NetInput]
public partial struct Trigger
{
    public bool Fire;
    public Vector3 Aim;
}

schedule.Fixed.Add("Shoot", [world.Component<Trigger>().Read(), world.Networked().Read(), world.Transform().Read()], context =>
{
    if (!context.Network.IsServer)
    {
        return;
    }

    Physics3D physics = context.Services.Get<Physics3D>();
    foreach (Chunk chunk in context.Chunks)
    {
        ReadOnlySpan<Trigger> triggers = chunk.GetReadOnlySpan<Trigger>(0);
        ReadOnlySpan<Networked> marks = chunk.GetReadOnlySpan<Networked>(1);
        ReadOnlySpan<Transform> placed = chunk.GetReadOnlySpan<Transform>(2);
        for (int i = 0; i < triggers.Length; i++)
        {
            if (triggers[i].Fire
                && physics.AsSeenBy(marks[i].Owner).Raycast(placed[i].Translation, triggers[i].Aim, 100f) is { } hit)
            {
                // hit.Entity was under the player's crosshair on their screen.
            }
        }
    }
});
```

- Check shots in a fixed system: its step's inputs say which moment each player saw. A game needs a `[NetInput]` component for this, as the moment crosses with the inputs.
- A player's own entities, those it predicts or moves itself, are where they are: its screen shows them there. So are all entities for a host's own player, whose screen shows the server as it is, and for any player on a game that does not serve.
- A body is moved whole, every collider under it with it. A character's bones are not moved one by one.
- The server looks back at most `world.Network.LongestRewind` seconds, 0.6 by default, which covers a round trip of about 450 milliseconds. A player further behind is checked as if they were that far behind, and must lead their aim by the rest. Raise it for players far away, lower it so a target behind a wall is safe sooner: 0 to 2 seconds. At 0, or in a game with no `[NetInput]`, the server keeps nothing of where its entities were.
- `context.Network.Server.SeenBy(player)` gives where the player saw each entity that was elsewhere then, for checks of your own.

The player who was hit was hit where the shooter saw them, which can be a moment after they reached cover on their own screen. That is the price of every player hitting what they aim at.

## What is copied

- The instance's top entity, and each entity under it that has its own `Networked`, such as a tank's turret: its Transform, which is where it is on its parent, and its `[Replicated]` components. The rest of the instance is the prefab's on every side, so a character's bones, animated on each player, cost nothing.
- Instances of networked prefabs the server builds while it plays, and networked entities placed in a scene once the player has loaded the scene.
- A networked part is found on each player by the ids its prefab file gives the entities above it, which the editor writes as it saves. A part the game adds while it plays is not copied. Each part has its own `Owner` and **Movement**, and a part the server despawns stays despawned for players who join later.
- Values, as their bytes. An `EntityRef` names, on a player, the player's copy of the same entity, and nothing where that entity is not networked. Any other field holding a number that means something only in this copy of the game, such as a `MeshId`, reads as something else on a player's: the build warns of it (`ABYSS076`). Hold a `NetPlayer`, an `EntityRef` or a number of the game's own instead.
- Up to 60 times a second, and only what changed since what the player last received.

Replication copies state, not each change: a value that changes twice between two updates reaches players once, as its newer value. A lost update is made good by the next one rather than sent again, so a slow or lossy connection never holds back what comes after it. To tell players about something that happened, such as a hit or a pickup, send a message.

A player that joins is sent everything, a part at a time when there is a lot, so a level with thousands of networked entities reaches it over a moment rather than all at once.

A player shows a copy's Transform a tenth of a second behind the server, gliding between the Transforms that arrive, so it moves smoothly however often they come. Its other values change as they arrive.

A player's copies are despawned as its connection ends or it stops.

## Build errors and warnings

| Code | Cause |
| --- | --- |
| `ABYSS076` | Warning: a `[Replicated]` component holds a number that means something only in this copy of the game. |
| `ABYSS077` | Warning: a `[NetInput]` component holds a number that means something only in this copy of the game. |
| `ABYSS078` | Error: a `[NetInput]` struct is not `partial`. |
| `ABYSS079` | Error: a system marked `Predicted` is not a fixed system, or is an input system. |

## In the Scripting API

- [Networked](../../api/abyss.core.networked.md): the mark of an entity a server copies.
- [ReplicatedAttribute](../../api/abyss.core.replicatedattribute.md): a component a server copies, and `PredictionOnly`.
- [NetInputAttribute](../../api/abyss.core.netinputattribute.md): a component holding a player's controls for a step.
- [GameNetwork](../../api/abyss.core.gamenetwork.md): `SetInput`, from an input system, `IsReplaying` and `Spawn`, in a predicted one, `MovesHere` and `LongestRewind`.
- [AbyssSystemAttribute](../../api/abyss.core.abysssystemattribute.md): `Predicted`, a fixed system run again in a correction.
- [NetServer](../../api/abyss.core.netserver.md): `SetOwner` and `SeenBy`, among the server's side.
- [NetSeen](../../api/abyss.core.netseen.md): where a player saw an entity.

## See also

- [Servers, players and messages](messages.md)
- [Scenes and prefabs](../concepts/scenes-and-prefabs.md)
