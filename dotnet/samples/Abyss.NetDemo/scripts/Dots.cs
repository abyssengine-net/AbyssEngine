using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.NetDemo;

[assembly: AbyssPlugin<Dots>]

namespace Abyss.NetDemo;

/// <summary>Where this player's dot is: what each player tells the server, twenty times a second.</summary>
[NetMessage(Channel = NetChannel.Unreliable)]
public partial struct MyDot
{
    /// <summary>Across and down the field, in meters.</summary>
    public Vector2 Position;
}

/// <summary>Where a player's dot is: what the server tells every player as it hears it.</summary>
[NetMessage(Channel = NetChannel.Unreliable)]
public partial struct DotMoved
{
    /// <summary>Whose.</summary>
    public NetPlayer Player;

    /// <summary>Where.</summary>
    public Vector2 Position;
}

/// <summary>A player's dot gone, as they left: told surely, as it is told once.</summary>
[NetMessage]
public partial struct DotGone
{
    /// <summary>Whose.</summary>
    public NetPlayer Player;
}

/// <summary>What the field's dots are: a prefab for every other player's, and one for this player's own.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Field
{
    /// <summary>Another player's dot.</summary>
    public PrefabRef Dot;

    /// <summary>This player's own dot.</summary>
    public PrefabRef MyDot;
}

/// <summary>
/// Players on one field, each a dot: a player moves its own and tells the server, the server tells everyone, and
/// every player shows every dot. H hosts, J joins this machine, Esc stops; or <c>--host</c>, <c>--serve</c> and
/// <c>--join address</c> on the command line.
/// </summary>
public sealed class Dots : IPlugin
{
    /// <summary>How fast a dot moves, in meters a second.</summary>
    private const float Speed = 4f;

    /// <summary>How far from the middle a dot may go, in meters.</summary>
    private const float Edge = 6f;

    /// <summary>How long between two of this player's positions sent, in seconds.</summary>
    private const float SendEvery = 1f / 20f;

    /// <summary>Every player's dot as the server last told it, this player's own as it moves it.</summary>
    private readonly Dictionary<NetPlayer, Vector2> _positions = [];

    /// <summary>Each player's dot's entity.</summary>
    private readonly Dictionary<NetPlayer, ulong> _entities = [];

    /// <summary>Where each dot's entity is to be: what the placing system reads.</summary>
    private readonly Dictionary<ulong, Vector2> _placed = [];

    private World _world = null!;
    private PrefabId _dot;
    private PrefabId _myDot;
    private bool _loaded;
    private Vector2 _mine;
    private float _sinceSent;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        _world = schedule.World;
        schedule.Add("Play over the network", [_world.Component<Field>().Read()], Play, structural: StructuralAccess.Everything);
        schedule.Add("Place the dots", [_world.Transform().Write()], Place);
    }

    /// <summary>Starts the network as the command line says.</summary>
    public void Started(World world)
    {
        List<string> arguments = [.. world.Application.Arguments];
        int join = arguments.IndexOf("--join");
        if (arguments.Contains("--host"))
        {
            world.Network.Host();
        }
        else if (arguments.Contains("--serve"))
        {
            world.Network.Serve();
        }
        else if (join >= 0)
        {
            world.Network.Join(join + 1 < arguments.Count ? arguments[join + 1] : "127.0.0.1");
        }
    }

    private void Play(SystemContext context)
    {
        Load(context);
        GameNetwork network = context.Network;
        InputState input = _world.ReadInput();

        // Started and stopped from the keyboard.
        if (!network.IsActive && input.WasPressed(Key.H))
        {
            network.Host();
        }
        else if (!network.IsActive && input.WasPressed(Key.J))
        {
            network.Join("127.0.0.1");
        }
        else if (network.IsActive && input.WasPressed(Key.Escape))
        {
            network.Stop();
            Clear(context);
        }

        // The server: passes each player's dot on to everyone, and says whose went.
        if (network.IsServer)
        {
            foreach (Received<MyDot> dot in network.Server.Received<MyDot>())
            {
                network.Server.SendToAll(new DotMoved { Player = dot.From, Position = dot.Message.Position }, except: dot.From);
            }

            foreach (NetLeft left in network.Server.Left)
            {
                network.Server.SendToAll(new DotGone { Player = left.Player });
            }
        }

        // A player: keeps every dot as the server tells it, and moves its own.
        if (network.IsClient)
        {
            if (network.Client.JustDisconnected)
            {
                Log.Write(LogSeverity.Warning, "demo", $"the connection ended: {network.Client.DisconnectReason}");
                Clear(context);
            }

            foreach (DotMoved moved in network.Client.Received<DotMoved>())
            {
                _positions[moved.Player] = moved.Position;
            }

            foreach (DotGone gone in network.Client.Received<DotGone>())
            {
                Forget(context, gone.Player);
            }

            if (network.Client.IsConnected)
            {
                Move(input, context.DeltaTime);
                _positions[network.Client.Player] = _mine;
                _sinceSent += context.DeltaTime;
                if (_sinceSent >= SendEvery)
                {
                    _sinceSent = 0f;
                    network.Client.Send(new MyDot { Position = _mine });
                }
            }
        }

        Show(context, network.Client.Player);
    }

    /// <summary>The field's prefabs, loaded as the first frame finds the field.</summary>
    private void Load(SystemContext context)
    {
        if (_loaded)
        {
            return;
        }

        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<Field> fields = chunk.GetReadOnlySpan<Field>(0);
            if (fields.Length > 0)
            {
                _dot = context.Assets.LoadPrefab(fields[0].Dot);
                _myDot = context.Assets.LoadPrefab(fields[0].MyDot);
                _loaded = true;
                return;
            }
        }
    }

    private void Move(InputState input, float seconds)
    {
        var way = new Vector2(
            Held(input, Key.D, Key.ArrowRight) - Held(input, Key.A, Key.ArrowLeft),
            Held(input, Key.S, Key.ArrowDown) - Held(input, Key.W, Key.ArrowUp));
        if (way != Vector2.Zero)
        {
            _mine = Vector2.Clamp(_mine + (Vector2.Normalize(way) * Speed * seconds), new Vector2(-Edge), new Vector2(Edge));
        }
    }

    private static float Held(InputState input, Key key, Key arrow) => input.IsDown(key) || input.IsDown(arrow) ? 1f : 0f;

    /// <summary>A dot for every player who has none yet, and each dot where its player is.</summary>
    private void Show(SystemContext context, NetPlayer self)
    {
        if (!_loaded)
        {
            return;
        }

        foreach ((NetPlayer player, Vector2 position) in _positions)
        {
            if (!_entities.TryGetValue(player, out ulong entity))
            {
                entity = context.Commands.Instantiate(player == self ? _myDot : _dot, Where(position), Quaternion.Identity);
                _entities[player] = entity;
            }

            _placed[entity] = position;
        }
    }

    /// <summary>Puts each dot where its player is.</summary>
    private void Place(SystemContext context)
    {
        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            Span<Transform> transforms = chunk.GetSpan<Transform>(0);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (_placed.TryGetValue(entities[i], out Vector2 position))
                {
                    transforms[i].Translation = Where(position);
                }
            }
        }
    }

    private static Vector3 Where(Vector2 position) => new(position.X, 0.3f, position.Y);

    private void Forget(SystemContext context, NetPlayer player)
    {
        _positions.Remove(player);
        if (_entities.Remove(player, out ulong entity))
        {
            _placed.Remove(entity);
            context.Commands.Despawn(entity);
        }
    }

    private void Clear(SystemContext context)
    {
        foreach (NetPlayer player in _entities.Keys.ToList())
        {
            Forget(context, player);
        }

        _positions.Clear();
    }
}
