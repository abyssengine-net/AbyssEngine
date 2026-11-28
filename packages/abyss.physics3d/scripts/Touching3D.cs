using System.Numerics;

namespace Abyss.Physics3D;

/// <remarks>
/// <para>
/// <b>What touched in a step</b> is what the shim made of what Jolt said in it, pair of colliders by
/// pair: those that began touching, and those that ended. A pair Jolt says ended as one of its bodies
/// falls asleep is kept, asleep, and ends only once its bodies wake and do not touch again, or one is
/// taken away; so what rests is still touching what it rests on, and in a trigger it sleeps in. Two
/// bodies enter as the first pair of their colliders begins and exit as the last ends, and a body
/// enters a trigger as the first of its colliders goes in and exits as the last comes out: a body made
/// again, whose pairs end and begin in one step, neither exits nor enters.
/// </para>
/// <para>
/// <b>What touches now</b> is every pair the shim keeps, asked once a step however many ask, between
/// steps, as queries are.
/// </para>
/// <para>
/// <b>Pairs that do not meet</b> are each two entities - bodies, or colliders - kept here and told to
/// the shim from the next step, whose collider filter leaves them out; they are forgotten as the
/// world is let go of, when the game stops.
/// </para>
/// </remarks>
internal sealed partial class PhysicsWorld3D
{
    /// <summary>How many pairs of colliders touch between each two bodies, the lower entity first.</summary>
    private readonly Dictionary<(ulong, ulong), int> _touching = [];

    /// <summary>How many colliders of a body are in each trigger, by the trigger's entity.</summary>
    private readonly Dictionary<(ulong Trigger, ulong Other), int> _inside = [];

    /// <summary>What Jolt is asked by queries, one at a time: systems ask from several threads.</summary>
    private readonly Lock _queries = new();

    private readonly Lock _ignoring = new();
    private readonly HashSet<(ulong, ulong)> _ignored = [];
    private readonly List<(ulong A, ulong B, bool Ignore)> _asked = [];
    private Jolt.Touch[] _touches = new Jolt.Touch[64];
    private (long Step, Collision3D[] Collisions, Trigger3D[] Triggers)? _staying;

    /// <summary>How many steps there have been, which what touches now is told of.</summary>
    internal long Steps { get; private set; }

    /// <summary>The pairs of bodies whose colliders touch as the last step left them, each once.</summary>
    internal Collision3D[] CollisionsStaying() => Staying().Collisions;

    /// <summary>The bodies inside a trigger as the last step left them, each once a trigger.</summary>
    internal Trigger3D[] TriggersStaying() => Staying().Triggers;

    /// <summary>
    /// Whether the colliders of two entities touch, or one is in the other's trigger, as the last step
    /// left them; see <see cref="Physics3D.IsTouching"/>.
    /// </summary>
    internal bool IsTouching(ulong a, ulong b) =>
        _touching.ContainsKey(Pair(a, b)) || _inside.ContainsKey((a, b)) || _inside.ContainsKey((b, a));

    /// <summary>
    /// The bodies an entity touches now: for a body, or ground, those whose colliders touch its own,
    /// and the triggers it is inside; for a trigger, the bodies inside it.
    /// </summary>
    internal ulong[] TouchingOf(ulong entity)
    {
        var found = new HashSet<ulong>();
        foreach ((ulong a, ulong b) in _touching.Keys)
        {
            if (a == entity)
            {
                found.Add(b);
            }
            else if (b == entity)
            {
                found.Add(a);
            }
        }

        foreach ((ulong trigger, ulong other) in _inside.Keys)
        {
            if (trigger == entity)
            {
                found.Add(other);
            }
            else if (other == entity)
            {
                found.Add(trigger);
            }
        }

        return [.. found.Order()];
    }

    /// <summary>Has two entities - bodies or colliders - not meet, or meet again, from the next step. Any thread.</summary>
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

    /// <summary>Whether two entities - bodies or colliders - are asked not to meet. Any thread.</summary>
    internal bool IsIgnored(ulong a, ulong b)
    {
        lock (_ignoring)
        {
            return _ignored.Contains(Pair(a, b));
        }
    }

    /// <summary>
    /// Tells the shim the pairs asked to meet or not since the last step, and wakes the bodies of
    /// each, as Jolt asks nothing again of what sleeps.
    /// </summary>
    private void Tell()
    {
        lock (_ignoring)
        {
            foreach ((ulong a, ulong b, bool ignore) in _asked)
            {
                Jolt.Ignore(_world, a, b, ignore ? 1 : 0);
                WakeOf(a);
                WakeOf(b);
            }

            _asked.Clear();
        }
    }

    /// <summary>Wakes the body an entity is, or the one its collider is on, and its triggers' sensor, each asked again what it meets.</summary>
    private void WakeOf(ulong entity)
    {
        Body? found = _bodies.GetValueOrDefault(entity)
            ?? _bodies.Values.FirstOrDefault(body => body.Made?.Exists(spec => spec.Collider == entity) == true || body.SensorMade?.Exists(spec => spec.Collider == entity) == true);
        if (found is null)
        {
            return;
        }

        Jolt.Wake(_world, found.Id);
        if (found.Sensor != Jolt.NoBody)
        {
            Jolt.Wake(_world, found.Sensor);
        }
    }

    /// <summary>Lets go of what touched and what was asked not to meet, as the world goes.</summary>
    private void ForgetContacts()
    {
        _touching.Clear();
        _inside.Clear();
        _staying = null;
        lock (_ignoring)
        {
            _ignored.Clear();
            _asked.Clear();
        }
    }

    /// <summary>
    /// What touched in the step just taken, body by body, and trigger by body: what began counted before
    /// what ended, so a touch that began and ended in the step is both.
    /// </summary>
    private unsafe Contacts3D Touched()
    {
        List<Collision3D>? entered = null;
        List<Collision3D>? exited = null;
        List<Trigger3D>? went = null;
        List<Trigger3D>? came = null;

        int began = Read(0);
        for (int at = 0; at < began; at++)
        {
            Jolt.Touch touch = _touches[at];
            if (touch.Sensor == 0)
            {
                if (Counted(_touching, Pair(touch.BodyA, touch.BodyB), +1) == 1)
                {
                    (entered ??= []).Add(new Collision3D(touch.BodyA, touch.BodyB, touch.ColliderA, touch.ColliderB, touch.Point, touch.Normal)
                    {
                        RelativeVelocity = touch.Relative,
                        Impulse = touch.Impulse,
                    });
                }
            }
            else
            {
                Trigger3D trigger = TriggerOf(touch);
                if (Counted(_inside, (trigger.Trigger, trigger.Other), +1) == 1)
                {
                    (went ??= []).Add(trigger);
                }
            }
        }

        int ended = Read(1);
        for (int at = 0; at < ended; at++)
        {
            Jolt.Touch touch = _touches[at];
            if (touch.Sensor == 0)
            {
                (ulong, ulong) pair = Pair(touch.BodyA, touch.BodyB);
                if (_touching.ContainsKey(pair) && Counted(_touching, pair, -1) == 0)
                {
                    (exited ??= []).Add(new Collision3D(touch.BodyA, touch.BodyB, touch.ColliderA, touch.ColliderB, default, default));
                }
            }
            else
            {
                Trigger3D trigger = TriggerOf(touch);
                if (_inside.ContainsKey((trigger.Trigger, trigger.Other)) && Counted(_inside, (trigger.Trigger, trigger.Other), -1) == 0)
                {
                    (came ??= []).Add(trigger);
                }
            }
        }

        return entered is null && exited is null && went is null && came is null
            ? Contacts3D.None
            : new Contacts3D([.. entered ?? []], [.. exited ?? []], [.. went ?? []], [.. came ?? []]);
    }

    /// <summary>What touches now, worked out the first time it is asked after a step.</summary>
    private unsafe (long Step, Collision3D[] Collisions, Trigger3D[] Triggers) Staying()
    {
        lock (_queries)
        {
            if (_staying is { } known && known.Step == Steps)
            {
                return known;
            }

            var collisions = new List<Collision3D>();
            var triggers = new List<Trigger3D>();
            if (_world != 0)
            {
                var pairs = new HashSet<(ulong, ulong)>();
                var inside = new HashSet<(ulong, ulong)>();
                int count = Read(-1);
                for (int at = 0; at < count; at++)
                {
                    Jolt.Touch touch = _touches[at];
                    if (touch.Sensor == 0)
                    {
                        (ulong, ulong) pair = Pair(touch.BodyA, touch.BodyB);
                        if (pairs.Add(pair))
                        {
                            collisions.Add(new Collision3D(touch.BodyA, touch.BodyB, touch.ColliderA, touch.ColliderB, touch.Point, touch.Normal)
                            {
                                RelativeVelocity = touch.Relative,
                            });
                        }
                    }
                    else
                    {
                        Trigger3D trigger = TriggerOf(touch);
                        if (inside.Add((trigger.Trigger, trigger.Other)))
                        {
                            triggers.Add(trigger);
                        }
                    }
                }
            }

            _staying = (Steps, [.. collisions], [.. triggers]);
            return _staying.Value;
        }
    }

    /// <summary>
    /// What the last step began (<paramref name="kind"/> 0) or ended (1), or what touches now (-1),
    /// copied into the buffer, which is made room for: how many there are.
    /// </summary>
    private unsafe int Read(int kind)
    {
        int count;
        fixed (Jolt.Touch* first = _touches)
        {
            count = kind < 0 ? Jolt.Contacts(_world, first, _touches.Length) : Jolt.Touches(_world, kind, first, _touches.Length);
        }

        if (count > _touches.Length)
        {
            _touches = new Jolt.Touch[count];
            fixed (Jolt.Touch* first = _touches)
            {
                count = kind < 0 ? Jolt.Contacts(_world, first, _touches.Length) : Jolt.Touches(_world, kind, first, _touches.Length);
            }
        }

        return count;
    }

    /// <summary>A trigger's side of a touch: its own collider, and the body and collider of what is in it.</summary>
    private static Trigger3D TriggerOf(in Jolt.Touch touch) =>
        touch.Sensor == 1 ? new Trigger3D(touch.ColliderA, touch.BodyB, touch.ColliderB) : new Trigger3D(touch.ColliderB, touch.BodyA, touch.ColliderA);

    /// <summary>A count moved by <paramref name="by"/>, gone at zero: what it is now.</summary>
    private static int Counted<TKey>(Dictionary<TKey, int> counts, TKey key, int by)
        where TKey : notnull
    {
        int now = counts.GetValueOrDefault(key) + by;
        if (now <= 0)
        {
            counts.Remove(key);
            return 0;
        }

        counts[key] = now;
        return now;
    }

    /// <summary>Two entities, the lower first, as a pair is kept whichever way it is named.</summary>
    private static (ulong, ulong) Pair(ulong a, ulong b) => a < b ? (a, b) : (b, a);
}
