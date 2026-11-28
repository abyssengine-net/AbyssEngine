using System.Diagnostics.CodeAnalysis;

namespace Abyss.Core;

/// <summary>
/// The objects a game keeps that are no data of the ECS's - a web client, a save system, a store's
/// SDK - one of each type, found by the type: <see cref="World.Services"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Beside the ECS, not in it.</b> A component or a resource is plain data the engine keeps in its
/// own memory; an <see cref="System.Net.Http.HttpClient"/> is an object .NET keeps, with a lifetime
/// and threads of its own. A plugin adds what it makes as it is built, and any code finds it after -
/// another plugin's, a flow, a system through <see cref="SystemContext.Services"/>.
/// </para>
/// <para>
/// <b>A system may run beside others</b>, so what systems use from here has to be safe to use from
/// several threads at once, as an <c>HttpClient</c> is. Adding and finding are.
/// </para>
/// <para>
/// <b>What a game adds goes when it stops</b> in the editor: Stop takes away what was added since
/// Play, disposing what is disposable, as it puts the world back.
/// </para>
/// </remarks>
public sealed class Services
{
    private readonly Lock _gate = new();
    private readonly Dictionary<Type, object> _held = [];
    private readonly List<(Type Type, long Added)> _order = [];
    private long _added;

    /// <summary>How many there are.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _held.Count;
            }
        }
    }

    /// <summary>Adds a service, found from now on by <typeparamref name="T"/>.</summary>
    /// <exception cref="InvalidOperationException">There is one of that type already.</exception>
    public void Add<T>(T service)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(service);
        lock (_gate)
        {
            if (!_held.TryAdd(typeof(T), service))
            {
                throw new InvalidOperationException($"there is a {typeof(T).Name} among the services already: take it away first");
            }

            _order.Add((typeof(T), ++_added));
        }
    }

    /// <summary>The service of a type.</summary>
    /// <exception cref="InvalidOperationException">There is none of that type.</exception>
    public T Get<T>()
        where T : class =>
        TryGet(out T? service) ? service : throw new InvalidOperationException($"there is no {typeof(T).Name} among the services: a plugin adds one as it is built");

    /// <summary>The service of a type, if there is one.</summary>
    public bool TryGet<T>([NotNullWhen(true)] out T? service)
        where T : class
    {
        lock (_gate)
        {
            service = _held.TryGetValue(typeof(T), out object? held) ? (T)held : null;
            return service is not null;
        }
    }

    /// <summary>Takes away the service of a type, if there is one; disposing it is the caller's.</summary>
    /// <returns>Whether there was one.</returns>
    public bool Remove<T>()
        where T : class
    {
        lock (_gate)
        {
            _order.RemoveAll(static held => held.Type == typeof(T));
            return _held.Remove(typeof(T));
        }
    }

    /// <summary>Where the list is now, to go back to: what Play keeps for Stop, and what runs a game calls.</summary>
    public long Mark()
    {
        lock (_gate)
        {
            return _added;
        }
    }

    /// <summary>Takes away what was added since <paramref name="mark"/>, the last first, disposing what is disposable: what Stop does.</summary>
    public void RollBack(long mark)
    {
        List<object> gone = [];
        lock (_gate)
        {
            for (int at = _order.Count - 1; at >= 0 && _order[at].Added > mark; at--)
            {
                if (_held.Remove(_order[at].Type, out object? service))
                {
                    gone.Add(service);
                }

                _order.RemoveAt(at);
            }
        }

        Dispose(gone, "as the game stopped");
    }

    /// <summary>
    /// Takes away every service of a type of <paramref name="assembly"/>'s, or that is one, the last
    /// first, disposing what is disposable: what letting go of a game's scripts does, as one found by
    /// a type of theirs is found by no type of the scripts loaded in their place, and would keep them
    /// loaded.
    /// </summary>
    internal void ForgetTypesFrom(System.Reflection.Assembly assembly)
    {
        List<object> gone = [];
        lock (_gate)
        {
            for (int at = _order.Count - 1; at >= 0; at--)
            {
                Type type = _order[at].Type;
                if (_held.TryGetValue(type, out object? service) && (type.Assembly == assembly || service.GetType().Assembly == assembly))
                {
                    _held.Remove(type);
                    _order.RemoveAt(at);
                    gone.Add(service);
                }
            }
        }

        Dispose(gone, "as the game's scripts were let go of");
    }

    private static void Dispose(List<object> gone, string when)
    {
        foreach (object service in gone)
        {
            try
            {
                (service as IDisposable)?.Dispose();
            }
            catch (Exception failed)
            {
                Log.Write(LogSeverity.Warning, Schedule.LogSource, $"{service.GetType().Name} could not be disposed {when}: {failed.Message}");
            }
        }
    }
}
