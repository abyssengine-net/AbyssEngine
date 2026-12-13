using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.NetDemo;
using Abyss.Physics3D;

[assembly: AbyssPlugin<Dots>]

namespace Abyss.NetDemo;

/// <summary>What the field's dots are.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Field
{
    /// <summary>A player's dot: networked and steered by its owner, so the server builds one for each player and every player sees them all.</summary>
    public PrefabRef Dot;

    /// <summary>The mark each player puts over its own dot, there alone.</summary>
    public PrefabRef MyDot;

    /// <summary>What the dots shoot at: networked, and slid back and forth by the server.</summary>
    public PrefabRef Target;

    /// <summary>What each player shows where a shot hit the target, for a moment.</summary>
    public PrefabRef Spark;

    /// <summary>The camera the pointer aims through.</summary>
    public EntityRef Camera;
}

/// <summary>Which way a player steers its dot, set each step: the server moves every dot by its owner's, and the owner's game its own at once.</summary>
[AbyssComponent]
[NetInput]
public partial struct Steer
{
    /// <summary>Which way, at most one long: X by D and A, Y by S and W.</summary>
    public Vector2 Move;

    /// <summary>Whether Space was pressed since the step before: the dot jumps, standing.</summary>
    public bool Jump;

    /// <summary>Whether the left button was pressed since the step before: the dot shoots along <see cref="Aim"/>.</summary>
    public bool Fire;

    /// <summary>Which way the dot shoots, level, toward what was under the pointer.</summary>
    public Vector3 Aim;
}

/// <summary>What the server slides back and forth along X, for the dots to shoot at.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Target
{
    /// <summary>How far either way of the middle it goes, in meters.</summary>
    public float Reach;

    /// <summary>How fast, in meters a second.</summary>
    public float Speed;
}

/// <summary>Where a dot's shot hit the target, as the shooter saw it: the server tells every player.</summary>
[NetMessage]
public partial struct Hit
{
    /// <summary>Where, in the world.</summary>
    public Vector3 Point;
}

/// <summary>A spark showing a player where a shot hit, gone once its time is up.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Spark
{
    /// <summary>How long it still shows, in seconds.</summary>
    public float Seconds;
}

/// <summary>A part of a dot the server swings around it: a networked part of a networked prefab, so every player sees it swing.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Spin
{
    /// <summary>How fast it swings, in radians a second.</summary>
    public float Speed;
}

/// <summary>
/// Players on one field, each a dot: a Physics 3D character, walled in. The server builds a dot for each player who joins
/// and gives it to them; each player steers its own, which moves at once on its screen and on the server by the same
/// steering a moment later, and replication shows every dot to every player. Space jumps. T, on a player, puts its own
/// dot aside where the server has it not, and the server puts it back: a correction, drawn sliding back. A click shoots
/// from a player's dot toward the pointer at the target the server slides along, and the server checks the shot where
/// the player saw the target, however far behind the server their screen is: a spark shows the hit to everyone. H hosts - in a
/// browser, which cannot listen, through the relay - R hosts through the relay, listed as a lobby, J joins this machine,
/// Q joins the fullest lobby with room, Esc stops; or <c>--host</c>, <c>--serve</c>, <c>--join address</c>,
/// <c>--relay</c> and <c>--code code</c> on the command line, which the engine takes itself. The relay and the lobbies
/// are the game's online project's: link it in Project Settings > Services.
/// </summary>
public sealed class Dots : IPlugin
{
    /// <summary>How fast a dot moves, in meters a second.</summary>
    private const float Speed = 4f;

    /// <summary>How fast a dot leaves the ground as it jumps, in meters a second.</summary>
    private const float JumpSpeed = 4f;

    /// <summary>How far T puts a player's own dot aside, in meters: less than the 2 past which a correction is drawn at once, so it slides back.</summary>
    private const float Aside = 1.5f;

    /// <summary>How far a shot goes, in meters: across the field.</summary>
    private const float Range = 20f;

    /// <summary>How far from a dot's middle a shot starts, in meters: past its own sphere, 0.3 in radius.</summary>
    private const float Muzzle = 0.35f;

    /// <summary>The server's: each player's dot.</summary>
    private readonly Dictionary<NetPlayer, ulong> _dots = [];

    private World _world = null!;
    private PrefabId _dot;
    private PrefabId _myDot;
    private PrefabId _targetPrefab;
    private PrefabId _spark;
    private ulong _camera;
    private bool _loaded;

    /// <summary>The server's: the target.</summary>
    private ulong _target;

    /// <summary>This player's own dot, marked.</summary>
    private ulong _marked;

    /// <summary>Whether a phone hosted as it started.</summary>
    private bool _phoneHosted;

    /// <summary>What came of the last look for a lobby, said while the game plays alone.</summary>
    private string _said = string.Empty;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        _world = schedule.World;
        schedule.Add("Load the field", [_world.Component<Field>().Read()], Load);
        schedule.Add("Play over the network", [_world.Networked().Read()], Play, structural: StructuralAccess.Everything);
        schedule.Input.Add("Steer my dot", [], SteerMyDot);
        SystemId move = schedule.Fixed.Add("Move the dots", [_world.Component<Steer>().Read(), _world.Component<CharacterController3D>().Read(), _world.Component<Rigidbody3D>().Write()], MoveTheDots);
        schedule.Fixed.Predict(move);
        schedule.Fixed.Add("Slide the target", [_world.Component<Target>().Read(), _world.Transform().Read(), _world.Component<Rigidbody3D>().Write()], SlideTheTarget);
        schedule.Fixed.Add("Shoot", [_world.Component<Steer>().Read(), _world.Networked().Read(), _world.Transform().Read()], Shoot);
        schedule.Add("Show the hits", [_world.Component<Spark>().Write()], ShowTheHits, structural: StructuralAccess.Everything);
        schedule.Add("Put my dot aside", [_world.Networked().Read(), _world.Transform().Write()], PutMyDotAside);
        schedule.Add("Swing the pointers", [_world.Component<Spin>().Read(), _world.Transform().Write()], Swing);
        schedule.AddFlow("Join a lobby", JoinALobby);
    }

    /// <summary>Q joins the fullest lobby with room, as a player picks a game from a list; what came of it is said.</summary>
    private async Task JoinALobby(Flow flow)
    {
        while (!flow.Stopping.IsCancellationRequested)
        {
            await flow.NextFrame();
            GameNetwork network = flow.World.Network;
            if (network.IsActive || !flow.World.ReadInput().WasPressed(Key.Q))
            {
                continue;
            }

            _said = "Looking for a lobby...";
            try
            {
                NetLobby? lobby = await network.Lobbies.QuickJoinAsync(cancellationToken: flow.Stopping);
                _said = lobby is null ? "No lobby has room: R hosts one" : $"Joining {lobby.Name}, {lobby.Code}";
            }
            catch (HttpRequestException failed)
            {
                _said = $"The lobbies could not be reached: {failed.Message}";
            }
            catch (InvalidOperationException failed)
            {
                _said = failed.Message;
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>The server swings each dot's pointer around it; replication shows every player where.</summary>
    private static void Swing(SystemContext context)
    {
        if (!context.Network.IsServer)
        {
            return;
        }

        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<Spin> spins = chunk.GetReadOnlySpan<Spin>(0);
            Span<Transform> transforms = chunk.GetSpan<Transform>(1);
            for (int i = 0; i < spins.Length; i++)
            {
                var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, spins[i].Speed * context.DeltaTime);
                transforms[i].Translation = Vector3.Transform(transforms[i].Translation, turn);
                transforms[i].Rotation = turn * transforms[i].Rotation;
            }
        }
    }

    /// <summary>The field's prefabs, loaded as the first frame finds the field.</summary>
    private void Load(SystemContext context)
    {
        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<Field> fields = chunk.GetReadOnlySpan<Field>(0);
            if (!_loaded && fields.Length > 0)
            {
                _dot = context.Assets.LoadPrefab(fields[0].Dot);
                _myDot = context.Assets.LoadPrefab(fields[0].MyDot);
                _targetPrefab = context.Assets.LoadPrefab(fields[0].Target);
                _spark = context.Assets.LoadPrefab(fields[0].Spark);
                _camera = fields[0].Camera.Entity;
                _loaded = true;
            }
        }
    }

    private void Play(SystemContext context)
    {
        GameNetwork network = context.Network;
        InputState input = _world.ReadInput();

        // A phone, with no keys to press and no command line, hosts as it starts: join it from a computer with
        // --join and the phone's address on the network.
        if (!_phoneHosted && (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()))
        {
            _phoneHosted = true;
            if (!network.IsActive)
            {
                network.Host();
            }
        }

        // Started and stopped from the keyboard. A game hosted through the relay is listed as a lobby by this name.
        if (!network.IsActive && (input.WasPressed(Key.H) || input.WasPressed(Key.R)))
        {
            network.Lobbies.Name = "Dots";
            network.Host(relay: input.WasPressed(Key.R));
        }
        else if (!network.IsActive && input.WasPressed(Key.J))
        {
            network.Join("127.0.0.1");
        }
        else if (network.IsActive && input.WasPressed(Key.Escape))
        {
            network.Stop();
        }

        // The server: a dot for each player, theirs to move, gone as they leave. For each player on the server that has
        // none, not only those who joined this frame: a host's own player joins as it starts hosting, which a phone does
        // before the field is loaded.
        if (network.IsServer && _loaded)
        {
            foreach (NetLeft left in network.Server.Left)
            {
                Forget(context, left.Player);
            }

            // The target, once, across the field from where the dots drop.
            if (_target == 0)
            {
                _target = context.Commands.Instantiate(_targetPrefab, new Vector3(0f, 0.4f, -3f), Quaternion.Identity);
            }

            // Each dropped onto the field in a place of its own along X, as two characters made in one place are
            // caught in each other.
            IReadOnlyList<NetPlayer> players = network.Server.Players;
            for (int i = 0; i < players.Count; i++)
            {
                if (!_dots.ContainsKey(players[i]))
                {
                    var at = new Vector3(-3f + (1.5f * (_dots.Count % 5)), 1f, 0f);
                    ulong dot = context.Commands.Instantiate(_dot, at, Quaternion.Identity);
                    network.Server.SetOwner(dot, players[i]);
                    _dots[players[i]] = dot;
                }
            }
        }
        else if (!network.IsServer && (_dots.Count > 0 || _target != 0))
        {
            foreach (NetPlayer player in _dots.Keys.ToList())
            {
                Forget(context, player);
            }

            if (_target != 0)
            {
                context.Commands.Despawn(_target);
                _target = 0;
            }
        }

        // A player: marks its own dot once it has it.
        if (network.IsClient && network.Client.IsConnected)
        {
            if (_loaded)
            {
                Mark(context, network.Client.Player);
            }
        }
        else
        {
            _marked = 0;
        }

        Say(network);
    }

    /// <summary>Says over the field what the network is doing: the code to join by, once the relay gave one.</summary>
    private void Say(GameNetwork network)
    {
        if (StatusView.Current is not { } status)
        {
            return;
        }

        if (network.IsServer && network.Server.JoinCode is { } code)
        {
            status.Line.SetText($"Hosting {network.Server.Players.Count} players, code {code}{(network.Lobbies.IsOpen ? ", listed" : string.Empty)}");
        }
        else if (network.IsServer && network.Server.Relay != NetRelayStatus.None)
        {
            status.Line.SetText($"Hosting, the relay: {network.Server.Relay}");
        }
        else if (network.IsServer)
        {
            status.Line.SetText($"Hosting {network.Server.Players.Count} players on port {network.Port}");
        }
        else if (network.IsClient && network.Client.IsConnected)
        {
            NetStats stats = network.Client.Stats;
            status.Line.SetText($"Joined, {stats.RoundTripTime * 1000f:0} ms, {stats.CorrectionsPerSecond} corrections a second");
        }
        else if (network.IsClient)
        {
            status.Line.SetText("Joining...");
        }
        else
        {
            status.Line.SetText(_said);
        }
    }

    /// <summary>A player steers its own dot each step, by the keys, and shoots by the left button; the engine sends it to the server.</summary>
    private void SteerMyDot(SystemContext context)
    {
        InputState input = _world.ReadInput();
        Vector3 aim = (input.MousePressed & MouseButtons.Left) != 0 ? AimOf(input) : Vector3.Zero;
        context.Network.SetInput(new Steer { Move = Way(input), Jump = input.WasPressed(Key.Space), Fire = aim != Vector3.Zero, Aim = aim });
    }

    /// <summary>Which way this player's dot shoots: level, toward where the pointer's ray crosses the height of its middle.</summary>
    private Vector3 AimOf(InputState input)
    {
        if (_marked == 0 || _camera == 0 || !input.CursorInWindow
            || _world.ScreenRay(_camera, new Vector2(input.CursorX, input.CursorY)) is not { } ray
            || _world.ReadTransform(_marked) is not { } mine
            || MathF.Abs(ray.Direction.Y) < 1e-4f)
        {
            return Vector3.Zero;
        }

        Vector3 at = ray.Origin + (ray.Direction * ((mine.TranslationY - ray.Origin.Y) / ray.Direction.Y));
        var way = new Vector3(at.X - mine.TranslationX, 0f, at.Z - mine.TranslationZ);
        return way.LengthSquared() > 1e-6f ? Vector3.Normalize(way) : Vector3.Zero;
    }

    /// <summary>The server slides each target back and forth along X, turning at its reach; a player's copy is where the server has it.</summary>
    private static void SlideTheTarget(SystemContext context)
    {
        if (context.Network.IsClient && !context.Network.IsServer)
        {
            return;
        }

        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<Target> targets = chunk.GetReadOnlySpan<Target>(0);
            ReadOnlySpan<Transform> placed = chunk.GetReadOnlySpan<Transform>(1);
            Span<Rigidbody3D> bodies = chunk.GetSpan<Rigidbody3D>(2);
            for (int i = 0; i < targets.Length; i++)
            {
                float x = placed[i].TranslationX;
                float going = bodies[i].LinearVelocity.X;
                if (going == 0f || (x >= targets[i].Reach && going > 0f) || (x <= -targets[i].Reach && going < 0f))
                {
                    bodies[i].LinearVelocity.X = x >= targets[i].Reach ? -targets[i].Speed : targets[i].Speed;
                }
            }
        }
    }

    /// <summary>
    /// The server shoots for each dot whose owner fired: a ray from it along their aim, asked of the world as their screen
    /// showed it, so it hits the target where they saw it. Where it hits the target, every player is told where.
    /// </summary>
    private void Shoot(SystemContext context)
    {
        GameNetwork network = context.Network;
        if (!network.IsServer || _target == 0)
        {
            return;
        }

        Abyss.Physics3D.Physics3D physics = context.Services.Get<Abyss.Physics3D.Physics3D>();
        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<Steer> steering = chunk.GetReadOnlySpan<Steer>(0);
            ReadOnlySpan<Networked> marks = chunk.GetReadOnlySpan<Networked>(1);
            ReadOnlySpan<Transform> placed = chunk.GetReadOnlySpan<Transform>(2);
            for (int i = 0; i < steering.Length; i++)
            {
                if (!steering[i].Fire)
                {
                    continue;
                }

                Vector3 from = placed[i].Translation + (steering[i].Aim * Muzzle);
                if (physics.AsSeenBy(marks[i].Owner).Raycast(from, steering[i].Aim, Range) is { } hit && hit.Entity == _target)
                {
                    network.Server.SendToAll(new Hit { Point = hit.Point });
                }
            }
        }
    }

    /// <summary>Each player shows a spark where the server says a shot hit, for as long as the spark's prefab says.</summary>
    private void ShowTheHits(SystemContext context)
    {
        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            Span<Spark> sparks = chunk.GetSpan<Spark>(0);
            for (int i = 0; i < sparks.Length; i++)
            {
                sparks[i].Seconds -= context.DeltaTime;
                if (sparks[i].Seconds <= 0f)
                {
                    context.Commands.Despawn(entities[i]);
                }
            }
        }

        GameNetwork network = context.Network;
        if (!_loaded || !network.IsClient || !network.Client.IsConnected)
        {
            return;
        }

        foreach (Hit hit in network.Client.Received<Hit>())
        {
            context.Commands.Instantiate(_spark, hit.Point, Quaternion.Identity);
        }
    }

    /// <summary>
    /// Walks each dot by its owner's steering, as its velocity, which physics moves it by in the next step: on the
    /// server every dot, and on a player its own at once, ahead of the server, which puts it right where the two differ.
    /// </summary>
    private static void MoveTheDots(SystemContext context)
    {
        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<Steer> steering = chunk.GetReadOnlySpan<Steer>(0);
            ReadOnlySpan<CharacterController3D> characters = chunk.GetReadOnlySpan<CharacterController3D>(1);
            Span<Rigidbody3D> bodies = chunk.GetSpan<Rigidbody3D>(2);
            for (int i = 0; i < steering.Length; i++)
            {
                Vector2 way = steering[i].Move;
                bodies[i].LinearVelocity.X = way.X * Speed;
                bodies[i].LinearVelocity.Z = way.Y * Speed;
                if (steering[i].Jump && characters[i].IsGrounded)
                {
                    bodies[i].LinearVelocity.Y = JumpSpeed;
                }
            }
        }
    }

    /// <summary>
    /// T, on a player of a server elsewhere, puts its own dot aside, as a cheat would: the server has it where it was,
    /// so the player's game puts it back there and walks it again from there.
    /// </summary>
    private void PutMyDotAside(SystemContext context)
    {
        GameNetwork network = context.Network;
        if (network.IsServer || !network.IsClient || !network.Client.IsConnected || !_world.ReadInput().WasPressed(Key.T))
        {
            return;
        }

        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<Networked> marks = chunk.GetReadOnlySpan<Networked>(0);
            Span<Transform> transforms = chunk.GetSpan<Transform>(1);
            for (int i = 0; i < marks.Length; i++)
            {
                if (marks[i].Owner == network.Client.Player)
                {
                    transforms[i].TranslationX += Aside;
                }
            }
        }
    }

    /// <summary>Puts the mark over this player's dot, once.</summary>
    private void Mark(SystemContext context, NetPlayer me)
    {
        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<Networked> marks = chunk.GetReadOnlySpan<Networked>(0);
            for (int i = 0; i < marks.Length; i++)
            {
                if (marks[i].Owner == me && entities[i] != _marked)
                {
                    context.Commands.Instantiate(_myDot, Vector3.Zero, Quaternion.Identity, parent: entities[i]);
                    _marked = entities[i];
                }
            }
        }
    }

    private void Forget(SystemContext context, NetPlayer player)
    {
        if (_dots.Remove(player, out ulong dot))
        {
            context.Commands.Despawn(dot);
        }
    }

    private static Vector2 Way(InputState input)
    {
        var way = new Vector2(
            Held(input, Key.D, Key.ArrowRight) - Held(input, Key.A, Key.ArrowLeft),
            Held(input, Key.S, Key.ArrowDown) - Held(input, Key.W, Key.ArrowUp));
        return way == Vector2.Zero ? way : Vector2.Normalize(way);
    }

    private static float Held(InputState input, Key key, Key arrow) => input.IsDown(key) || input.IsDown(arrow) ? 1f : 0f;
}
