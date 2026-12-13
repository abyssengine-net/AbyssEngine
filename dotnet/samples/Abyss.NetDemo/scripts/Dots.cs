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
/// dot aside where the server has it not, and the server puts it back: a correction, drawn sliding back. H hosts - in a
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

    /// <summary>The server's: each player's dot.</summary>
    private readonly Dictionary<NetPlayer, ulong> _dots = [];

    private World _world = null!;
    private PrefabId _dot;
    private PrefabId _myDot;
    private bool _loaded;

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
        else if (!network.IsServer && _dots.Count > 0)
        {
            foreach (NetPlayer player in _dots.Keys.ToList())
            {
                Forget(context, player);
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

    /// <summary>A player steers its own dot each step, by the keys; the engine sends it to the server.</summary>
    private void SteerMyDot(SystemContext context)
    {
        InputState input = _world.ReadInput();
        context.Network.SetInput(new Steer { Move = Way(input), Jump = input.WasPressed(Key.Space) });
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
