using System.Numerics;

namespace Abyss.Physics2D;

/// <summary>
/// A one-way platform as the shim is told it: its up in the world, the cosine of half its arc — below
/// -1 for one met from every way — and whether it is one-way now.
/// </summary>
internal readonly record struct OneWaySpec(float UpX, float UpY, float Least, bool Used)
{
    /// <summary>What a Platform Effector 2D says, its entity turned <paramref name="turned"/> radians in the world.</summary>
    public static OneWaySpec Of(in PlatformEffector2D effector, float turned)
    {
        float angle = turned + (effector.RotationalOffset * (MathF.PI / 180f));
        float arc = Math.Clamp(effector.SurfaceArc, 0f, 360f);
        float least = arc >= 360f ? -2f : MathF.Cos(arc * (MathF.PI / 360f));

        return new OneWaySpec(-MathF.Sin(angle), MathF.Cos(angle), least, effector.UseOneWay);
    }
}

/// <remarks>
/// <para>
/// <b>One-way platforms</b>: each entity with a Platform Effector 2D a slot the shim keeps its way in,
/// its colliders' shapes given the slot and one more as their Box2D material, which each contact is
/// asked of before it is solved, as the character's mover asks of each plane, sweep and ray: met only
/// from inside its arc of its up, by what is not deep inside it (<c>abyss_presolve</c>). A slot let go
/// of is given to the next effector, its shapes made again with none first.
/// </para>
/// <para>
/// <b>Pairs that do not meet</b>, told to the shim as code asks, from the next step; a trigger's going
/// into one of a pair is left out here.
/// </para>
/// </remarks>
internal sealed partial class PhysicsWorld2D
{
    private readonly Dictionary<ulong, int> _slots = [];
    private readonly Stack<int> _freeSlots = new();
    private readonly Dictionary<int, OneWaySpec> _told = [];
    private readonly Lock _ignoring = new();
    private readonly HashSet<(ulong, ulong)> _ignored = [];
    private readonly List<(ulong A, ulong B, bool Ignore)> _asked = [];

    /// <summary>Each Platform Effector 2D found this step, by its entity, as the shim is to be told it.</summary>
    internal Dictionary<ulong, OneWaySpec> Effectors { get; } = [];

    /// <summary>The slot and one more of the one-way platform <paramref name="entity"/>'s colliders are part of this step, given one where it has none; 0 for none.</summary>
    internal int OneWayOf(ulong entity)
    {
        if (!Effectors.ContainsKey(entity))
        {
            return 0;
        }

        if (!_slots.TryGetValue(entity, out int slot))
        {
            slot = _freeSlots.Count > 0 ? _freeSlots.Pop() : _slots.Count;
            _slots[entity] = slot;
        }

        return slot + 1;
    }

    /// <summary>Has two entities — bodies or colliders — not meet, or meet again, from the next step. Any thread.</summary>
    internal void Ignore(ulong a, ulong b, bool ignore)
    {
        if (a == 0 || b == 0 || a == b)
        {
            return;
        }

        lock (_ignoring)
        {
            bool changed = ignore ? _ignored.Add(Pair(a, b)) : _ignored.Remove(Pair(a, b));
            if (changed)
            {
                _asked.Add((a, b, ignore));
            }
        }
    }

    /// <summary>Whether two entities — bodies or colliders — are asked not to meet. Any thread.</summary>
    internal bool IsIgnored(ulong a, ulong b)
    {
        lock (_ignoring)
        {
            return _ignored.Contains(Pair(a, b));
        }
    }

    /// <summary>Whether two owners of shapes are a pair that does not meet: either's body or collider with either of the other's.</summary>
    private bool Ignores(in Owner a, in Owner b)
    {
        lock (_ignoring)
        {
            return _ignored.Count > 0
                && (_ignored.Contains(Pair(a.Body.Entity, b.Body.Entity)) || _ignored.Contains(Pair(a.Body.Entity, b.Collider))
                    || _ignored.Contains(Pair(a.Collider, b.Body.Entity)) || _ignored.Contains(Pair(a.Collider, b.Collider)));
        }
    }

    /// <summary>
    /// Tells the shim what changed of the one-way platforms and of the pairs that do not meet since the
    /// last step — what was asked before the world was made among them — and lets go of the slots of
    /// effectors gone, whose shapes are made again with none first.
    /// </summary>
    private void Tell()
    {
        lock (_ignoring)
        {
            foreach ((ulong a, ulong b, bool ignore) in _asked)
            {
                Box2D.Ignore(_world, a, b, ignore);
            }

            _asked.Clear();
        }

        foreach ((ulong entity, OneWaySpec spec) in Effectors)
        {
            int slot = OneWayOf(entity) - 1;
            if (!_told.TryGetValue(slot, out OneWaySpec was) || was != spec)
            {
                Box2D.SetOneWay(_world, slot, spec.UpX, spec.UpY, spec.Least, spec.Used);
                _told[slot] = spec;
            }
        }

        foreach (ulong gone in _slots.Keys.Where(entity => !Effectors.ContainsKey(entity)).ToList())
        {
            int slot = _slots[gone];
            _told.Remove(slot);
            _slots.Remove(gone);
            _freeSlots.Push(slot);
        }
    }

    /// <summary>Forgets the slots told, as the Box2D world they were told to goes; the pairs asked of stay, for the next.</summary>
    private void ForgetOneWays()
    {
        _slots.Clear();
        _freeSlots.Clear();
        _told.Clear();
        Effectors.Clear();
    }
}
