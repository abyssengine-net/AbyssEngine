using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.NetDemo;

[assembly: AbyssPlugin<Dots>]

namespace Abyss.NetDemo;

/// <summary>Which way a player steers its dot: what each player tells the server every frame, only the newest read.</summary>
[NetMessage(Channel = NetChannel.UnreliableSequenced)]
public partial struct Steer
{
    /// <summary>Across and down the field, each -1 to 1.</summary>
    public Vector2 Way;
}

/// <summary>What the field's dots are.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Field
{
    /// <summary>A player's dot: networked, so the server builds one for each player and every player sees them all.</summary>
    public PrefabRef Dot;

    /// <summary>The mark each player puts over its own dot, there alone.</summary>
    public PrefabRef MyDot;
}

/// <summary>
/// Players on one field, each a dot. The server builds a dot for each player who joins, gives it to them, and moves it
/// the way they steer; replication shows every dot to every player. H hosts, J joins this machine, Esc stops; or
/// <c>--host</c>, <c>--serve</c> and <c>--join address</c> on the command line.
/// </summary>
public sealed class Dots : IPlugin
{
    /// <summary>How fast a dot moves, in meters a second.</summary>
    private const float Speed = 4f;

    /// <summary>How far from the middle a dot may go, in meters.</summary>
    private const float Edge = 6f;

    /// <summary>The server's: each player's dot.</summary>
    private readonly Dictionary<NetPlayer, ulong> _dots = [];

    /// <summary>The server's: the way each player last said they steer.</summary>
    private readonly Dictionary<NetPlayer, Vector2> _steering = [];

    private World _world = null!;
    private PrefabId _dot;
    private PrefabId _myDot;
    private bool _loaded;

    /// <summary>This player's own dot, marked.</summary>
    private ulong _marked;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        _world = schedule.World;
        schedule.Add("Load the field", [_world.Component<Field>().Read()], Load);
        schedule.Add("Play over the network", [_world.Networked().Read()], Play, structural: StructuralAccess.Everything);
        schedule.Add("Move the dots", [_world.Networked().Read(), _world.Transform().Write()], Move);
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
        }

        // The server: a dot for each player who joins, gone as they leave, and the way each steers.
        if (network.IsServer && _loaded)
        {
            foreach (NetPlayer joined in network.Server.Joined)
            {
                ulong dot = context.Commands.Instantiate(_dot, new Vector3(0f, 0.3f, 0f), Quaternion.Identity);
                network.Server.SetOwner(dot, joined);
                _dots[joined] = dot;
            }

            foreach (NetLeft left in network.Server.Left)
            {
                Forget(context, left.Player);
            }

            foreach (Received<Steer> steer in network.Server.Received<Steer>())
            {
                _steering[steer.From] = steer.Message.Way;
            }
        }
        else if (!network.IsServer && _dots.Count > 0)
        {
            foreach (NetPlayer player in _dots.Keys.ToList())
            {
                Forget(context, player);
            }
        }

        // A player: says which way it steers, and marks its own dot once it has it.
        if (network.IsClient && network.Client.IsConnected)
        {
            network.Client.Send(new Steer { Way = Way(input) });
            if (_loaded)
            {
                Mark(context, network.Client.Player);
            }
        }
        else
        {
            _marked = 0;
        }
    }

    /// <summary>The server moves each dot the way its player steers.</summary>
    private void Move(SystemContext context)
    {
        if (!context.Network.IsServer)
        {
            return;
        }

        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<Networked> marks = chunk.GetReadOnlySpan<Networked>(0);
            Span<Transform> transforms = chunk.GetSpan<Transform>(1);
            for (int i = 0; i < marks.Length; i++)
            {
                if (_steering.TryGetValue(marks[i].Owner, out Vector2 way) && way != Vector2.Zero)
                {
                    Vector3 at = transforms[i].Translation + (new Vector3(way.X, 0f, way.Y) * Speed * context.DeltaTime);
                    transforms[i].Translation = Vector3.Clamp(at, new Vector3(-Edge, 0.3f, -Edge), new Vector3(Edge, 0.3f, Edge));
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
        _steering.Remove(player);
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
