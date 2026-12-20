---
name: abyss-components-and-systems
description: "Write and fix C# game code for an AbyssEngine game (an engine on Bevy's ECS). Covers [AbyssComponent] structs and their field types, [AbyssSystem] methods and hand-written schedule.Add systems (ref/in read and write access, queries, chunks, filters, resources, commands and StructuralAccess, Fixed and Parallel), plugins ([assembly: AbyssPlugin<T>], IPlugin, ExecuteAlways, EditorOnly) and when they run, flows and hooks, the scripts folder and the AbyssEngine.Sdk project file, building and reloading in the editor, Transform and GlobalTransform, tweens (world.Tween, flow.Tween and the generated Fields keys), splines (world.Splines), FixedList and [AbyssList] lists, FixedText and SharedText, player preferences, analytics events, layers and LayerMask, GameRandom and Noise, and reading Rust components from the game's rust/ crate. Use when a project's .csproj names AbyssEngine.Sdk, when a build reports ABYSS0xx diagnostics, or when asked to add a component, system, plugin or gameplay behavior to an AbyssEngine game."
license: MIT OR Apache-2.0
---

# AbyssEngine game code: components, systems, plugins

A game's state is entities carrying components (plain structs). Behavior is systems that a plugin adds to a schedule. Nothing calls into a component: keep components data only and put every behavior in a system.

## The project

- `<Name>.csproj` is one line, `<Project Sdk="AbyssEngine.Sdk/<version>" />`. Do not add references to the engine or its generators: the SDK brings them, with .NET 10, nullable, unsafe code and implicit usings. `Abyss.Core` is not an implicit using; write `using Abyss.Core;`.
- C# goes in `scripts/`. Leave `scripts/Program.cs` as the template wrote it: its `Main` must stay `[STAThread]` (`ABYSS028`).
- Every type must be in the project's root namespace (by default the project's name) or one inside it. A type in the global or another namespace is an error (`ABYSS027`).
- Check your work with `dotnet build` in the game's folder: the ABYSS diagnostics appear there. It works once an editor has run on the computer.
- The editor rebuilds and reloads the scripts when its window regains focus after a save, or on **File ▸ Refresh** (Ctrl+R). The scene stays as it was and components keep their values by field name. To rename a field without losing saved values, add `[FormerlySerializedAs("OldName")]`.
- Every Play loads the C# afresh: statics are back at their initializers and plugin fields start empty. Never carry state between Plays in statics.
- With the editor open on the game, its MCP server `abyss` (named in `.mcp.json`) shows what the code did: `editor_state` says whether the scripts are being built, and whether they built, with their errors; `logs` gives what the game and the editor logged; `hierarchy` and `inspect` give the scene's entities and their values, the playing world's during Play; `screenshot` gives the Game view. Its tools that change the scene, such as `add_component` and `set_field`, are in the abyss-editing-scenes skill.
- Try a change in the editor as a player would, through the same server: `reload_scripts` builds the scripts after you save C# and gives the compiler's errors (the editor builds by itself only when its window gets the focus); `play` starts the game; `send_input` plays steps into it over its frames, such as `[{"key": "Space"}, {"key": "D", "for": 0.5}, {"button": "South"}, {"axis": "LeftStickX", "value": 1, "for": 0.3}, {"move": [40, 0]}, {"wait": 0.5}]`, with key names as `settings/input.json` writes them, and its `watch` samples values as it plays (`{"entity": id, "component": "Transform", "field": "translation.y"}` measures a jump); `click_ui` clicks an element of the UI shown, by its id from `hierarchy` with `ui` set; `find_entities` finds what carries given components, the game's spawned entities too; `pause` and `step` hold it and move it on by frames; `stop` puts the scene back. Each answers with what the log said meanwhile. So for "the jump feels floaty": play, measure the jump with `send_input` and `watch`, stop, change the code, `reload_scripts`, and measure again.

## Components

`scripts/Wobble.cs` in a game called `MyGame`. The Project panel's **+ ▸ C# Script** (engine 0.10.1 and later) writes a component of this shape together with `WobbleSystem` (its system `UpdateWobble`) and `WobblePlugin`, and renaming the file renames all of them; Edit ▸ Preferences can make it write the component alone or an empty class instead:

```csharp
using System.Runtime.InteropServices;
using Abyss.Core;

namespace MyGame;

[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Wobble
{
    [Range(0f, 2f)]
    [Tooltip("How far up and down it goes, in meters.")]
    public float Height = 0.5f;          // the initializer is the default for Add Component, spawns and scenes

    [Range(0f, 10f)]
    public float Speed = 2f;

    [HideInInspector]
    public float Phase;                  // saved, shown only in the Inspector's Debug view
}
```

- `public partial struct` (`ABYSS011`), unmanaged (`ABYSS012`): no `string`, class, array or `List<T>`.
- Field types: numbers, `bool`, `Vector2/3/4`, enums (`[Flags]` too), nested structs of these, `FixedList8<T>` to `FixedList128<T>`, `FixedText32` to `FixedText256`, `SharedText`, `PrefabRef`, `AssetRef<T>`, `EntityRef`, `FileRef`, `LayerMask`, `NetPlayer`. Others (`char`, `decimal`) are stored but hidden, with warning `ABYSS013`.
- Text of any length is `SharedText`: make one with `context.Text("...")` or `world.Text(...)`, read it with `TextOf`. Only components and list items may hold one (`ABYSS041`); keep a `string` anywhere else.
- A list that grows is its own component: `[AbyssList] public partial struct Waypoint { ... }`, taken by a system as `DynamicList<Waypoint>` / `ReadOnlyDynamicList<Waypoint>` and passed `world.List<Waypoint>()`. Prefer a `FixedList` field when there is a maximum.
- Inspector attributes: `[Range]`, `[Tooltip]`, `[HideInInspector]`, `[ColorUsage]` (a `Vector3`/`Vector4` only), `[FormerlySerializedAs]`, `[SerializeAllFields]` on the struct.
- A marker component with no fields is a tag: filter on it with `With()`. A component whose fields are all of types the engine cannot describe warns `ABYSS014`.
- Reach a component with `world.Component<T>()`. The game registers every `[AbyssComponent]` before plugins build. Never call `world.RegisterComponent<T>()` for one: it declares a second component that nothing carries.

## Systems from a method's signature

`scripts/Wobbling.cs`, beside the `Wobble` above:

```csharp
using System.Runtime.CompilerServices;
using Abyss.Core;
using MyGame;                                   // the assembly attribute sits outside the namespace

[assembly: AbyssPlugin<MyGamePlugin>]

namespace MyGame;

public static partial class Wobbling
{
    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Bob(ref Transform transform, ref Wobble wobble, in SystemContext context)
    {
        wobble.Phase = (wobble.Phase + (wobble.Speed * context.DeltaTime)) % MathF.Tau;
        transform.TranslationY = wobble.Height * MathF.Sin(wobble.Phase);
    }
}

public sealed class MyGamePlugin : IPlugin
{
    public void Build(Schedule schedule)
    {
        World world = schedule.World;
        Wobbling.AddBob(schedule, world.Transform(), world.Component<Wobble>());
    }
}
```

- The generator writes `Add<Method>(schedule, <a type per component, then per resource, in parameter order>, filters, markChanged, structural)` and returns a `SystemId`. Pass `world.Transform()`, `world.GlobalTransform()`, `world.Component<T>()`, `world.List<T>()`, `world.Children()`, `world.Name()`, `world.Resource<T>()`.
- `ref T` writes, `in T` reads, one entity at a time. `Span<T>` / `ReadOnlySpan<T>` take a whole chunk and you write the loop. Never mix the two forms (`ABYSS005`). Other parameters: `Res<T>`, `ResMut<T>`, `ChildrenView`, `NameView`, `in SystemContext`.
- The method is `static` (`ABYSS001`), returns `void` (`ABYSS009`), is not generic (`ABYSS007`), and its type and every enclosing type are `partial` (`ABYSS002`). Name each component only once in a signature (`ABYSS003`). Take at least a component, a resource or the context (`ABYSS008`).
- Keep `[MethodImpl(MethodImplOptions.AggressiveInlining)]` on every per-entity system. Without it, the system runs 3-5x slower (`ABYSS010`).
- `[AbyssSystem(Fixed = true)]` runs at the fixed step (physics and anything pushing it). `Name = "..."` sets the name the Logs panel and Profiler show.
- `[AbyssSystem(Input = true)]` (or `schedule.Input.Add`) runs at the start of each fixed step, before the fixed systems, and is the only place `context.Network.SetInput(...)` may be called; it needs no component or resource.

## Systems by hand: entity ids, commands, filters

The generated form gives no entity ids. To despawn, spawn or otherwise use ids, write the system with `schedule.Add(name, terms, [filters,] [resources,] body, markChanged, structural)`. Columns are numbered in the order of the terms:

```csharp
ComponentType<Health> health = world.Component<Health>();

schedule.Add("Remove the dead", [health.Read()], static context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        ReadOnlySpan<Health> lives = chunk.GetReadOnlySpan<Health>(0);
        ReadOnlySpan<ulong> entities = chunk.Entities;
        for (int row = 0; row < chunk.Count; row++)
        {
            if (lives[row].Current <= 0)
            {
                context.Commands.Despawn(entities[row]);
            }
        }
    }
}, structural: StructuralAccess.None.AndDespawn);
```

- An entity is a `ulong`. `term.Write()` columns come from `chunk.GetSpan<T>(i)` and `term.Read()` columns from `chunk.GetReadOnlySpan<T>(i)`. Asking for a writable span of a read column throws. Declared access is trusted, so declare exactly what the body touches.
- Change what exists only through `context.Commands`, and declare it in `structural:`: `StructuralAccess.Using(archetype)` (spawn, add or remove those components), `.AndDespawn`, `.AndInstantiate`, `.AndReparent`, `.AndSetName`, `.AndAnimate`. Anything undeclared throws at the call. Make archetypes once in `Build`: `world.CreateArchetype(world.Transform(), world.GlobalTransform(), world.Component<Spark>())`.
- Commands apply after every system has run, so new entities show up next frame. Spawned components start zeroed or at their initializers. A zeroed `Transform` has zero scale: fill spawn batches with `Transform.Identity`.
- Never call `world.AddComponent`, `world.SetLayer`, `world.SetActive` and the like inside a system. They move rows and make the chunks stale. Call them from a flow or a hook.
- Filters narrow without a column: `schedule.Add("Move", [t.Write()], [player.With(), enemy.Without()], body)`, or `filters: [...]` on a generated `Add`. C# has no changed/added filter: mark new things with a component and remove it once handled.
- Never pass `markChanged: false` to a system that writes `Transform`. It stops moving after the first frame.
- Systems run in the order they are added. Use `schedule.RunBefore(first, second)` when it matters. Fixed systems are ordered among themselves through `schedule.Fixed`.
- `Parallel = true` (or `context.ForEachChunkParallel`) splits a loop across cores. It cannot write resources (`ABYSS016`), must touch a component (`ABYSS017`), and cannot use `Commands`, `Gizmos`, `Input`, `Text`, `Assets`, `Services` and the like (`ABYSS018`). It only pays off over thousands of entities.
- Resources: an unmanaged struct (no `SharedText`, `ABYSS041`). Call `world.RegisterResource<T>()` and `world.InsertResource(type)` in `Build`, read it with `Res<T>` and write it with `ResMut<T>` (`.Value`), or by hand with `score.Write()` in the resource terms and `context.ResourceMut<T>(0)`. A system with only resources, or with only the context (`schedule.Add(name, [], body)` by hand), runs once a frame: one that reads messages or only spawns.
- A system cannot `await`. Use a flow (`schedule.AddFlow("Name", static async flow => { await flow.Seconds(2f); ... })`) or the `IPlugin` hooks `BeforeFirstScene`, `Started` and `Stopping`. Code there runs between frames and may change the world directly.
- A flow's waits (`NextFrame`, `Seconds`, `Until`, `Loaded`, `Tween` and the rest) return `ValueTask`, which the engine reuses: await each exactly once, never twice or after reading it (CA2012). To wait for two at once, start both and then await each; `Task.WhenAll` needs `.AsTask()`.
- Never block on a task with `.Result`, `.Wait()`, `GetAwaiter().GetResult()`, `Task.WaitAll` or `Task.WaitAny` (`ABYSS044`). Code after an `await` resumes on the engine thread, so a task that awaits anything never finishes while that thread waits for it, and the game freezes. `await` the task instead. A lambda passed to `Task.Run` runs on another thread and may block.
- Load assets by the generated keys (`Addresses.*`), never by a string (`ABYSS026`).

## Plugins and when they run

- A plugin is a class implementing `IPlugin` with a parameterless constructor, named once per assembly with `[assembly: AbyssPlugin<T>]`. Unnamed plugins never run: the engine does not search for them.
- `Build` runs each time the game starts playing: in the built game, and at every Play in the editor.
- Unmarked: runs only while playing. `[ExecuteAlways]`: also runs while the scene is edited, and changes it makes there are saved with the scene. Check `world.GameMode == GameMode.Playing` for anything that should happen only in play. `[EditorOnly]`: the editor builds and runs it and a built game never does. Use it for `context.Gizmos` drawn over the Scene panel and `context.Selection`.
- An importer of a kind of file: `[Imports(".fnt", Version = 1)] public sealed class X : FileImporter<XSettings>` with `Import(ImportContext context, in XSettings settings)`, its settings an `[ImportSettings] public partial struct` the file's Inspector shows. The editor imports each such file as it changes, and a build packs what it made. `context.ReadText()`, `context.Beside("page.png")` (read beside it, and imported again when it changes), `context.AddFont("Font", imageFont)` makes a font from letter pictures (`ImageFont`), named in a sheet by the file's own path. `context.AddImage("Sheet", image)` makes an image (`new ImportedImage(width, height, rgba)` or `ImportedImage.Read(context.Beside("hero.png"))`), its settings on it (`Filter`, `Color`, `PixelsPerUnit`...), `image.Slice("Run0", x, y, w, h)` cutting sprites. `context.AddData("Sword", new Weapon { Damage = 12 })` makes a data asset of a `[DataAsset]` struct, such as one per row of a table: `AssetRef<Weapon>` slots offer it and `context.Assets.Data(...)` reads it. `context.AddSound("Jump", new ImportedSound(44100, 1, samples))` (or `ImportedSound.Read(path)`, with `Compression` and `LoadType` on it) makes a sound a sound's slot offers. `context.AddMesh("Rock", new ImportedMeshData(positions, indices) { Colors = ... })` makes a static mesh (normals worked out if omitted) and `context.AddMaterial("Stone", material)` a material (`new ImportedMaterial()` for the standard one, `.Set(Shaders.Standard.Color, color)`, `.SetTexture(StandardTexture.Color, path)`; or `new ImportedMaterial(Shaders.Voxel)` for a game shader): entities' Mesh and Material slots offer them. `context.AddClip("Walk", clip)` makes an animation clip of an `AnimationClipDocument` (frames, curves and events, as a `.anim` holds; `context.Frame(time, "Sheet", "Run0")` shows the import's own slice), which a controller's state plays. `context.AddPrefab("Level", prefab)` makes a prefab of an `ImportedPrefab("Level")` built like game code: `Spawn(name, parent)`, `Set(entity, component)` (your components, or a `Transform`), `SetMesh`/`SetMaterial`/`SetSprite` (`"#Label"` for the import's own), `Instance(Addresses.Props.Door)`. The editor builds it where your components are; scenes and `LoadPrefab` use it as any prefab. Each output is `file#label`; the first is also the file's own path. No skinned meshes; never for an extension the engine reads itself.
- Packages' plugins build before the game's. Within an assembly `[ExecuteAlways]` plugins come first and the rest have no promised order. If one plugin needs another first, build it with `schedule.AddPlugin(new Other())` and do not also name `Other` in an assembly attribute, or it is built twice.

## Transforms

- `Transform` is Bevy's: `Translation` and `Scale` are `Vector3`, `Rotation` a `Quaternion` (engine 0.10 and later), and `TranslationX`, `RotationX`, `ScaleX` and the rest set one part. `transform.Translation += direction * speed * context.DeltaTime;` works. Its default value is not the identity; `Transform.Identity` is.
- `GlobalTransform` (world position) is read-only and holds the end of last frame. To see this frame's writes, add `schedule.AddHosted(EngineSystems.ResolveTransforms)` between the systems, which recomputes the whole hierarchy.
- Parents change only through `context.Commands.SetParent(child, parent)` / `ClearParent` with `.AndReparent`. Between frames, use `world.ReadTransform(e)` / `world.WriteTransform(e, t)`.

## Tweens

- To move a value to a target over time, use a tween rather than a lerp in a system: `world.Tween(door, Fields.Transform.Translation, to: open, seconds: 0.4f, ease: Ease.OutCubic)` between frames, `await flow.Tween(...)` in a flow (true once it got there, false if stopped or replaced), or `context.Commands.Tween(...)` in a system declared with `StructuralAccess.None.AndAnimate`.
- `Fields` is generated and typed: the engine's (`Transform`, `Sprite.Color`, the lights, the UI's colors, `UiTransform`, `UiOpacity`, `BackdropFilter`, `Node` lengths as `UiLength.Px(...)` or `UiLength.Percent(...)`) and the game's own components' number, `Vector2/3/4` and `Quaternion` fields (`Fields.Wobble.Offset`), and the same fields of the components of the packages the game uses, always under the component's full name (`Fields.Abyss.Physics2D.Rigidbody2D.LinearVelocity`). `to` must have the field's type. There is no string form.
- Options: `delay`, `loops` (`Loops.Forever`), `pingPong`, `unscaled` (keeps going while paused), `from`. The value stays where the tween leaves it.
- A tween also moves a material's value: `world.Tween(material, Shaders.Glow.Speed, to: 6f, seconds: 0.5f)`, or the Standard material's by `Shaders.Standard` (`Color`, `Emissive`, `Metallic`, `Roughness`, `Reflectance`, `AlphaCutoff`, `Tiling`, `Offset`). It changes the material itself, for everything drawn with it: to tween one entity alone, give it `context.Assets.CopyMaterial(...)` first. Stop in the editor puts every material back. An Animator's clip can key a material's value too (the Animation window's Add Property, Material; curves `Material.speed`, `Material.color.r`): it gives the entity a copy of its own as it first plays, so read `MaterialOf(entity)` again after that and tween the copy, not a material id kept from before.
- A tween replaces the one already moving its value, and the same tween asked again carries on, so a system can ask for it every frame with no "already started" check. A tween wins over a clip on the same value. `world.StateOf(id)`, `StopTween(id)`, `CompleteTween(id)` and `StopTweens(entity)` check and end them.

## Splines

- A **Spline** (Entity > Spline) is a smooth path through knots, drawn and edited in the Scene view. `world.Splines.At(spline, distance)` gives a `SplinePoint` (`Position`, `Direction`, in world space), `Length(spline)` its length and `Nearest(spline, point)` the distance along it nearest a point; distances are world units, clamped on an open spline and wrapped on a closed one; a spline is measured again only when it or its entity changes, so reading it every frame is cheap. `SetKnots(spline, [new(a), new(b)])` sets Auto knots in the entity's space; `Knots(spline)` reads them.
- To move something along a spline, give it a **Spline Follower** rather than writing a system: Spline (the spline's entity), Speed (units a second, below 0 backward), Distance (written back as it moves), End (`Stop`, `Loop`, `PingPong`), Face Along (`Forward` -Z for 3D, `Right` X or `Up` Y for 2D sprites). It moves only while the game plays, before transforms propagate. Ease it with `world.Tween(platform, Fields.SplineFollower.Distance, to: 8f, seconds: 2f)`; never put it on the spline's own entity.
- To draw a spline in the game (a rope, a rail, a track), add a **Line** to the spline's entity and tick **Along Spline**; **Smoothness** is points per span between two knots (1 to 64). Its own points, Loop and World Space are then unused: reshape it with `world.Splines.SetKnots`, not `world.Lines`.

## Preferences, layers, random

- Per-player settings: `[Preferences("graphics")] public sealed partial class GraphicsSettings { ... }` with a parameterless constructor (`ABYSS019`) and members of kept types (`ABYSS020` otherwise). Use `world.Preferences.Load<T>()`, `Save(value)`, the shared `Use<T>()` and `SaveUsed()`. They touch the disk, so call them from hooks, flows or UI handlers, never every frame. Project-wide values are `[ProjectSettings]` structs instead.
- A player's private settings (an account's sign-in, a session token): `[Preferences("auth", Protected = true)]`, used exactly as any other class. The engine encrypts the file and the platform keeps its key (DPAPI, Keychain, Android keystore); `world.Preferences.IsProtected` is false on Linux, in a browser, in the editor, and for a Mac game signed ad hoc rather than by a team, where the key is in the player's folder. Never write a key in code for these, and never put the game's own server keys in a client.
- To stop players reading or editing a file the game writes (a save, a replay), encrypt it: `EncryptionKey.FromSecret("...")` once, then `File.WriteAllBytes(path, Encryption.Encrypt(bytes, key))`, and `Encryption.TryDecrypt(File.ReadAllBytes(path), key, out byte[]? data)` (false for an edited file or another key) or `Decrypt`/`DecryptText` (throws `InvalidDataException`). It works in a browser too; never use `System.Security.Cryptography`, which throws there. Never encrypt `[Preferences]` files by hand.
- Layers are named in `settings/layers.json`, and the build writes `Layers.Player`-style constants. Use `LayerMask.Of(Layers.Player)`, and `world.SetLayer(e, layer)` / `world.LayerOf(e)` outside systems. There are no tags: use a marker component and `With()`.
- `GameRandom` is a seeded class (`new GameRandom(seed)`, `Range`, `Chance`, `Pick`). It cannot be a component field. Inside parallel slices use `GameRandom.Shared` or the stateless `GameRandom.Hash(seed, x, y, z)`. `Noise` is a value type for smooth noise.

## Multiplayer

- `world.Network.Host()` serves and plays, `Serve()` serves only, `Join("192.168.1.20")` joins; `Stop()` ends it, and the game stops it as it ends. For players beyond the host's own network (a host at home behind a router), `Host(relay: true)` hosts through the engine's relay too: show `context.Network.Server.JoinCode` (six letters and digits, null until the relay gives it; `Server.Relay` says why not) and have players call `JoinByCode(code)`; a code of no game ends as `NetLeaveReason.NoSuchGame`; up to 16 players a game through the relay. The relay carries only games linked to an online project (Edit > Project Settings > Services; a build carries the link it was built with): `Server.Relay` `UnknownProject` means none is linked, `OverAllowance` that the project used its monthly traffic. Lobbies: once hosting through the relay, set `world.Network.Lobbies.Name` (non-empty = listed lobby; `Listed = false` = found by code only) and up to 16 string properties `world.Network.Lobbies["mode"] = "race"`, safe to set every frame; players `await world.Network.Lobbies.ListAsync(filters)` (`NetLobby`: Code, Name, Players, MaxPlayers, Properties, HasRoom; room first, fullest first), `FindAsync(code)` or `QuickJoinAsync(filters)` (joins the fullest with room); these throw `HttpRequestException` offline. Steam or other lobbies can carry the relay code instead. A built game started with `--host`, `--serve`, `--join address` or `--code code` (and `--port`, `--relay`) does so itself before its code runs, as a web build does for its page's `?join=`, `?code=` and `?relay=`: do not parse those. To test in the editor, Project Settings > Multiplayer > Players in Play (up to 4) opens a window per other player at Play, connected automatically unless turned off (Through Relay there hosts through the engine's relay and the windows join by its code, falling back to this computer if the relay refuses); Simulated Ping / Packet Loss there (or `world.Network.Simulate(seconds, share)`, `--ping ms --loss %`) make the network worse on purpose to test. Servers take UDP players and WebSocket players (same port number, TCP), so browser, desktop and mobile play together; a browser game always hosts and serves through the relay (whatever `relay:` says, no port: show `JoinCode`) and joins every address over a WebSocket (`wss://` on https pages, which needs a TLS proxy in front of the server); a desktop player may join `ws://host:port`. Everything is encrypted. A server opened with no key takes anyone of the same version; `Serve(key: netKey)` takes only players joining with `Join(address, NetToken.FromBytes(bytes))`, a token the game's backend made with `NetToken.Create(key, TimeSpan.FromMinutes(1), account, data)` for each join (one seat each, refused as `NetLeaveReason.TokenRefused`); the server reads `Server.AccountOf(player)` and `TokenDataOf(player)`. The key never goes in the game players have. On iOS, joining a game on the local network asks the player first (hosting does not); iOS stops the game while it asks and a join waits for the answer; one the system goes on refusing for 30 s of play ends `NetLeaveReason.Unreachable`: tell the player to allow Settings > Privacy & Security > Local Network and offer to retry.
- A message is a `partial` struct marked `[NetMessage]` (channel `ReliableOrdered` by default, or `Reliable`; `UnreliableSequenced` for state sent again and again, such as positions, as it drops one that arrives after a newer; `Unreliable` for one-offs) holding values only: no `string`, use `FixedText64`. Never put an `EntityRef`, `MeshId` or other `[ProcessLocal]` number in one (warning `ABYSS075`); send a `NetPlayer` or the game's own ids.
- In a system that is not a parallel one: `context.Network.Server.Received<T>()` gives `Received<T>` with `From`; `Server.Send(player, msg)`, `SendToAll(msg, except)`, `Joined`, `Left`, `Players`, `Stats(player)`. `context.Network.Client.Received<T>()`, `Client.Send(msg)`, `IsConnected`, `Player`, `JustDisconnected`, `Stats` (`RoundTripTime` in seconds, `PacketLoss`). Frame systems read each message in the frame it arrived; fixed systems read it once, in the first step after; so never read it in both. A host has both sides, so write server and player code side by side, each behind `IsServer` / `IsClient`.
- Replication: put **Networked** on a prefab's top entity and mark components to copy `[Replicated]`; instances the server builds while it plays are built on every player and kept as the server has them (top entity's Transform, `Networked`, `[Replicated]` components), despawned with it. `Server.SetOwner(entity, player)` right after `Commands.Instantiate`; a host's own player joins as hosting starts, which can be before the game is ready to build for it, so build for each of `Server.Players` that has nothing yet rather than only for `Joined`; players find theirs by `Networked.Owner == Client.Player` (`world.Networked().Read()`). The server decides: players send their controls as inputs (below) and one-off asks as messages, the server changes the entity; a player's own write lasts until the server's next. Or set **Movement** to **Owner** on the prefab's Networked (`Networked.Movement`, `NetMovement.Owner`): the owner moves its own copy in its own systems at once, its Transform goes to the server and on to everyone (trusted: co-op, not competitive; for competitive play use **Predicted**, below). A Networked entity placed in a scene is matched by scene and place on each player that loaded it (nothing built), and despawned with the server's, a late joiner too; players load and unload the scenes the server does (change levels on the server only); a copy's Transform is shown 0.1 s behind the server, smoothed between updates (an `EntityRef` in a replicated component names the player's copy of a networked entity, none for others; `ABYSS076` warns of other local numbers such as a `MeshId`). Only the top entity of an instance is copied unless a child has its own **Networked** too (a turret, a door leaf): then its Transform (local) and `[Replicated]` components are copied, with its own owner; leave Networked off animated bones and decoration. Replication copies state, not each change (a value changed twice between updates arrives once, the newer): tell players of events - a hit, a pickup - with a message, never by a replicated counter or flag they must see every change of.
- Inputs: a player's controls for a fixed step are a `partial` component marked `[AbyssComponent, NetInput]` (values only, at most 256 bytes; a direction and buttons, not a position; `ABYSS077` warns of local numbers, `ABYSS078` refuses a non-partial one). Set it once a step in an input system, `context.Network.SetInput(new Steer { Move = context.Input.Vector(Actions.Player.Move), Jump = context.Input.Pressed(Actions.Player.Jump) })`, and read it in fixed systems as a component (`in Steer steer`): the engine writes it into each entity this player owns and each not networked, zero on others' and in a step nothing set it. A player's game also sends each step's input to the server, which writes it into that player's entities at its own step of the same number (the player's steps run ahead by its latency plus two steps, its fixed clock nudged up to 5%; a late or lost step repeats the player's last), so write the moving fixed system once: the server runs it for everyone. Without prediction, return early in it on a player's machine (`context.Network.IsClient && !context.Network.IsServer`), whose copies follow the server, and a player sees the result a round trip later. An `EntityRef` in an input names the server's entity there. The server writes a player's input into an entity it just gave them before their game has it, so those steps' inputs were made for the one before (a respawned fighter would take the dead one's look): put the entity an input is for in it as an `EntityRef` once the player's game has it, and leave an entity alone in a step whose input names another. A dedicated server (`Serve`) sets nothing.
- Predicted movement (the player's own character answering at once, the server still in charge): set **Movement** to **Predicted** on the prefab's Networked (`NetMovement.Predicted`) and mark the moving fixed system `[AbyssSystem(Fixed = true, Predicted = true)]` (by hand: `schedule.Fixed.Predict(id)`; `ABYSS079` refuses a non-fixed or input one), with no early return: on a player's machine it sees only that player's predicted copies and moves them by its input at once; on the server, every entity. The player checks the server's state of each step against what it kept; where they differ (over 1 mm, 0.1 degrees, or any other value) it writes the server's values and runs the predicted systems again over the steps since; only the drawing eases over 0.1 s (a jump over 2 m snaps), the Transform is right at once. It moves only by its input, Transform and `[Replicated]` components: keep velocity and the like in a `[Replicated(PredictionOnly = true)]` component (sent to the predicting player alone, written on correction, never compared, so it never causes one). A system stepping entities itself (not predicted) checks `context.Network.MovesHere(networked)`: a copy moved elsewhere stays where its Transform is. A Physics 2D Character Controller 2D or Physics 3D Character Controller 3D is predicted: set its `Rigidbody2D`/`Rigidbody3D` `LinearVelocity` from the input in the predicted system and physics walks it again in reruns (pushing nothing, a 3D one by the root motion each step took; `Physics2D`/`Physics3D` forces, impulses and moves asked in a rerun are dropped); on a player every other networked body follows its Transform as a Kinematic body, and a body that is no character is never predicted. In a rerun `context.Network.IsReplaying` is true: play sounds, effects and messages only when it is false; spawn a networked instance with `context.Network.Spawn` instead (below). `Client.Stats.CorrectionsPerSecond` counts the corrections: more than a few a second means the predicted systems move a copy otherwise than the server does (reading something not replicated, or not only its input).
- Spawned ahead (a ball, rocket or mine a player's press spawns, in that player's game at once): in a hand-added predicted fixed system (`schedule.Fixed.Add(..., structural: StructuralAccess.None.AndInstantiate)`, `Using(archetype)` too to add components, then `schedule.Fixed.Predict(id)`), call `context.Network.Spawn(prefab, position, rotation, networked.Owner)` for the player whose input it answers: the same call on every side, with no `IsReplaying` check. The server builds it, that player's from the start; that player's game builds one at once and predicts it (prefab top **Networked**; **Movement** **Predicted** for one the predicted systems fly), which becomes the server's copy as it comes (the same entity, put right where they differ) or goes if the server never spawned it; a rerun places it again rather than building another. Other players' games build nothing (it returns 0) and get the server's copy; a game of one builds it as `Instantiate` does. Add components to the returned entity in the same system. Load the prefab first. It throws outside a predicted system.
- Lag compensation (a shot hits what was under the player's crosshair on their screen, which shows the server 0.1 s behind): in a fixed system on the server, ask `context.Services.Get<Physics3D>().AsSeenBy(networked.Owner)` (or `Physics2D`) with the usual queries (`Raycast`, `SphereCast`, `OverlapSphere`...): each networked entity is found where that player saw it, its whole body with it; nothing in the world moves. It needs a `[NetInput]` (the moment a player saw crosses with the inputs); the player's own predicted or owner-moved entities, every entity for a host's own player and everything on a client are found where they are. `world.Network.LongestRewind` (seconds, 0.6 default, 0 to 2; 0 keeps no history) caps how far back; `Server.SeenBy(player)` gives the raw `NetSeen` list (Entity, Position, Rotation). Not inside a parallel slice. Tell players of the hit with a message.

## Videos

- A **Video Player** plays an `.mp4` (H.264 pictures, AAC sound) into a render texture (`.rtex`, the video's size; Mipmaps on for a surface seen from afar) that a material, a sprite or a UI image shows; its sound plays on its Output bus from where it is, paused with the game. Plays everywhere, through the platform's own decoders: Windows (Media Foundation), macOS and iOS (AVFoundation), Android (MediaCodec), Linux (GStreamer with its libav plugins) and the web (WebCodecs; keep a web game's videos small, as its packs download before it starts).
- `world.Videos` takes the player's entity: `Play`, `Pause`, `Resume`, `Stop`, `Seek(seconds)`, `StateOf` (`Waiting` until its first picture, `Ended` at its end), `TimeOf`, `LengthOf`, `TrackCountOf`, `TrackOf`. Sound tracks are numbered in the file's order; the file's non-default ones start muted: `SetTrackMuted(player, track, bool)`, `SetTrackVolume`, kept for the player before or while it plays. Sound kept in its own file plays in step with a video: an Audio Source with **Video** set to the player (and **Video Start**), or `world.Videos.AddSound(player, clip, at)`.
- An **Addressable** video has a key, `Addresses.Cutscenes.Intro`: `world.Videos.Play(player, key)` makes it the player's Video and plays it (forgetting track settings made for another). Its sound tracks have keys under `Tracks`, named by the file's track names (a shared name gets the language or the track number, `Mono3`; none is `Track0`): `SetTrackMuted(player, Addresses.Cutscenes.Intro.Tracks.Music, true)`. A track key on a player showing another video throws. A build stores each video in its pack uncompressed and plays it from there, add-on groups included.

## Analytics

- With the Analytics package (`abyss.analytics`, and a service's package such as `abyss.analytics.gameanalytics`), an event is a `partial` record struct marked `[AnalyticsEvent]` holding text, numbers, bools or enums, at most 25 fields (`ABYSS080` to `ABYSS083` refuse others), sent by its type's name in snake_case: `world.Services.Get<Analytics>().Send(new BossDefeated("Wyrm", 74.5f))`. `Send` never waits or throws, from any thread. For levels, a currency and real-money purchases send the package's `LevelStarted`, `LevelCompleted`, `LevelFailed`, `CurrencyEarned`, `CurrencySpent` and `Purchased`, which services chart; sessions are sent by themselves.
- Nothing leaves the device until the game sets `analytics.Consent` (`AnalyticsConsent.Granted` or `Denied`) from the player's own answer, asked only while it is `Unknown`, unless Project Settings > Analytics turns off Wait for Consent. In Play in the editor events show in the Console and go nowhere unless Send in Editor is on. GameAnalytics needs each platform's game key and secret key in Project Settings > Analytics > GameAnalytics.

## Achievements

- With the Achievements package (`abyss.achievements`, and a service's package such as `abyss.steam`, `abyss.googleplaygames` or `abyss.gamecenter`), Project Settings > Achievements lists each achievement's Name (a key, `Achievements.FirstWin`), ID (what the services know it by, such as its API Name in Steamworks; a service's own Project Settings page can give it another) and Steps (0 for one unlocked at once). `PlayerAchievements achievements = world.Services.Get<PlayerAchievements>()`: `Unlock(Achievements.FirstWin)`, `IsUnlocked`, `SetProgress(Achievements.Collector, coins)` (the game's whole count, never what it adds; the last step unlocks it), `Service` (the service's name, null where none runs). The same code for every service, with no `#if`; safe every frame: an unchanged call sends nothing.
- Play in the editor keeps them in Test Achievements (Window > Achievements > Test Achievements: Lock, Reset All; kept in `cache/test-achievements.json`), never the player's real account; a build uses the first service that runs there.
- With the Google Play Games package (`abyss.googleplaygames`; Android builds only), Project Settings > Google Play Games holds the Project ID (under the game's name on Play Console's Play Games Services Configuration page; an Android build stops without it) and an Achievements list giving an achievement the ID Play Console made (`CgkI...`) where it isn't its ID. Play Games signs the player in itself, and what the game unlocks or counts before their achievements are loaded is sent once they are. An achievement incremental in Play Console counts the steps `SetProgress` gives (give it the same Steps there); a standard one keeps no count.
- With the Game Center package (`abyss.gamecenter`; iOS builds only), Project Settings > Game Center's Achievements list gives an achievement the achievement ID App Store Connect has where it isn't its ID; a build for iOS is signed with the Game Center capability. GameKit signs the player in itself, showing its sign-in over the game, and what the game unlocks or counts before their achievements are loaded is sent once they are. Game Center keeps a whole percent, not steps: `SetProgress` reports the steps as a percent of Steps, rounded down.

## Leaderboards

- With the Leaderboards package (`abyss.leaderboards`, and a service's package such as `abyss.steam`), Project Settings > Leaderboards lists each leaderboard's Name (a key, `Leaderboards.BestTime`), ID (what the services know it by, such as its name in Steamworks; a service's own Project Settings page can give it another), Order (Higher Is Better or Lower Is Better) and Format (Number, Seconds or Milliseconds; a score counts in that unit). `PlayerLeaderboards leaderboards = world.Services.Get<PlayerLeaderboards>()`: `Submit(Leaderboards.BestTime, milliseconds)` (a `long`; safe every frame: a score no better than the best submitted sends nothing, and the service keeps the player's best), `await Load(board, LeaderboardScope.Top | AroundPlayer | Friends, count)` (1 to 100) answering a `LeaderboardResult`: `Entries` best first (`Rank`, `Name`, `Score`, `IsPlayer`), `Player` (their own, even when not among them), `Total`, `Failure` (null on success; `Load` never throws for a service's failure, so check it), and `Service`. The same code for every service, with no `#if`.
- Play in the editor keeps them in Test Leaderboards (Window > Leaderboards > Test Leaderboards: Reset, Reset All; kept in `cache/test-leaderboards.json`), never the player's real account, with 20 made-up rivals per leaderboard (Rival 1 to Rival 20, spread around the player's first score; every fourth from Rival 3 a friend), so a leaderboard screen has rows in Play; a build uses the first service that runs there, and where none does `Load` fails with `NoService`.

## Steam

- With the Steam package (`abyss.steam`; Windows, Linux and macOS builds only), Project Settings > Steam holds the App ID (480, Valve's Spacewar, to try it) and lists the stats (Int, Float or Average Rate) and DLC by each one's Steamworks API Name or App ID; each list item's Name is a key: `SteamStats.Kills`, `SteamDlc.Soundtrack`. Steam keeps the game's achievements through the Achievements package, and its leaderboards through the Leaderboards package (each the Steamworks leaderboard named by its ID, made with its Order and Format where Steamworks has none; Steam keeps 32-bit scores, takes 10 uploads in 10 minutes and the package paces them itself); its Achievements list gives an achievement an API Name of its own where Steamworks' differs from the ID, and the Progress Stat (an Int or Float stat, the achievement's Progress Stat in Steamworks) that `SetProgress` sets.
- `Steam steam = world.Services.Get<Steam>()`: `ShowProgress(Achievements.Collector, current, max)` (a popup only), `Stat`, `SetStat`, `AddToStat`, `AddToRate(key, count, over)`, `Has(dlc)`, `Store()`, `Player`, `Language`, `OverlayShown`, events `OverlayChanged` (pause there) and `DlcInstalled`. Safe every frame: an unchanged value sends nothing, and the package sends stats itself (at most once a minute and as the game stops); do not add your own throttling. Without Steam (`Connected` false) every call does nothing, so do not guard calls with it.
- Play in the editor connects with the running Steam client. A build opened outside Steam is closed and opened again by Steam; a `steam_appid.txt` with the App ID beside a build stops that while testing (never ship it). Code using Steam in a game also built for other stores or platforms goes inside `#if STEAM`, a symbol of the Steam Build Profiles only, with the package limited to them in the Package Manager (`ABYSS069` otherwise).

## Rust components (only when needed)

A game may have one Bevy crate in `rust/` (Project panel **+ ▸ Rust Crate**; needs `cargo`), whose plugins are named with `abyss_ffi::plugin!(MyPlugin)`. C# reads its components by name with `world.LayoutOf("Orbit")` and `chunk.GetFieldView<float>(column, layout["radius"])`. Rust cannot see C# components, so declare shared data in Rust. Rust loads only when the editor starts, and Rust statics survive between Plays. Read the Rust page before writing any.

## Manual

- [Entities, components and systems](https://abyssengine.net/docs/manual/concepts/ecs): the model, resources, how a frame runs, commands.
- [Videos](https://abyssengine.net/docs/manual/graphics/videos): a Video Player, its sound tracks, sound kept apart from a video.
- [C# in a game](https://abyssengine.net/docs/manual/concepts/csharp): project layout, field types and attributes, the parameter table, plugins, resources, settings, data assets, reloading.
- [Systems and schedules](https://abyssengine.net/docs/manual/scripting/systems): queries, chunks, filters, ordering, fixed and parallel systems, structural access, spawning, events.
- [A game's start, flows and services](https://abyssengine.net/docs/manual/scripting/lifecycle): start and stop order, plugin hooks, flows and waits, async rules, services.
- [Transforms and parents](https://abyssengine.net/docs/manual/scripting/transforms): Transform and GlobalTransform members, ResolveTransforms, parents, children, names.
- [Tweens](https://abyssengine.net/docs/manual/animation/tweens): parameters, the `Fields` keys, eases, stopping and awaiting.
- [Splines](https://abyssengine.net/docs/manual/animation/splines): knots and their modes, editing in the Scene view, `world.Splines`.
- [Lists](https://abyssengine.net/docs/manual/scripting/lists): `[AbyssList]`, `DynamicList<T>` members, lists in spawns and scenes.
- [Texts](https://abyssengine.net/docs/manual/scripting/texts): `SharedText` vs fixed texts, lifetime, parallel limits.
- [Player preferences](https://abyssengine.net/docs/manual/scripting/preferences): the folder per platform, kept types, shared copies, raw files.
- [Servers, players and messages](https://abyssengine.net/docs/manual/multiplayer/messages): hosting, joining, messages and channels, the two sides.
- [Replication](https://abyssengine.net/docs/manual/multiplayer/replication): networked prefabs, owners, what is copied.
- [Analytics](https://abyssengine.net/docs/manual/analytics/analytics): events, the standard events, consent, sessions.
- [Achievements](https://abyssengine.net/docs/manual/achievements/achievements): the list, unlocking and steps, Test Achievements, making a service.
- [Leaderboards](https://abyssengine.net/docs/manual/leaderboards/leaderboards): the list, submitting, loading and its result, Test Leaderboards and its rivals, making a service.
- [Steam](https://abyssengine.net/docs/manual/steam/steam): setup, achievements and leaderboards on Steam, stats, DLC, the overlay, builds, Steam Cloud.
- [Layers](https://abyssengine.net/docs/manual/scripting/layers): naming layers, `Layers` constants, `LayerMask`, physics matrices.
- [Noise and random numbers](https://abyssengine.net/docs/manual/scripting/random): `Noise` settings, `GameRandom` members, hashes.
- [Performance](https://abyssengine.net/docs/manual/scripting/performance): measured costs of system forms, parallel slices, archetypes, spawning.
- [Components from Rust and Bevy](https://abyssengine.net/docs/manual/scripting/rust-components): layouts, `FieldView<T>`, enums, adding Bevy components.
- [Rust in a game](https://abyssengine.net/docs/manual/concepts/rust): the crate, plugins, Rust components, limits.
- [Your first project](https://abyssengine.net/docs/manual/getting-started/first-project): the project folder and editing code with the editor open.
- [AI agents](https://abyssengine.net/docs/manual/editor/ai-agents): the editor's tools for agents, and connecting to them.
- Scripting API: [World](https://abyssengine.net/docs/api/abyss.core.world), [Schedule](https://abyssengine.net/docs/api/abyss.core.schedule), [SystemContext](https://abyssengine.net/docs/api/abyss.core.systemcontext), [Chunk](https://abyssengine.net/docs/api/abyss.core.chunk), [CommandBuffer](https://abyssengine.net/docs/api/abyss.core.commandbuffer), [StructuralAccess](https://abyssengine.net/docs/api/abyss.core.structuralaccess), [IPlugin](https://abyssengine.net/docs/api/abyss.core.iplugin), [AbyssSystemAttribute](https://abyssengine.net/docs/api/abyss.core.abysssystemattribute), [AbyssComponentAttribute](https://abyssengine.net/docs/api/abyss.core.abysscomponentattribute), [Transform](https://abyssengine.net/docs/api/abyss.core.transform).
