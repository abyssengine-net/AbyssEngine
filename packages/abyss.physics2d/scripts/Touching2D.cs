using System.Numerics;

namespace Abyss.Physics2D;

/// <remarks>
/// <para>
/// <b>What touches now</b>, asked of the world as the last step left it, once a step however many ask:
/// each pair of bodies whose colliders touch, read from Box2D's contacts of the one that moves, with
/// the colliders, the point, the normal and how fast they go against each other there; and each body
/// inside a trigger, from the trigger's overlaps. Asked between steps, as queries are, so never while
/// Box2D steps.
/// </para>
/// <para>
/// <b>How hard a collision hit</b> is the two bodies' velocities where they met, as they went into the
/// step that began it: Box2D's manifold is made before its solver, and what is left after is how fast
/// they part.
/// </para>
/// </remarks>
internal sealed partial class PhysicsWorld2D
{
    private (long Step, Collision2D[] Collisions, Trigger2D[] Triggers)? _staying;

    /// <summary>How many steps there have been, which what touches now is told of.</summary>
    internal long Steps { get; private set; }

    /// <summary>The Box2D body of an entity, for a test to ask of; null for none.</summary>
    internal Box2D.BodyId? BodyIdOf(ulong entity) => _bodies.TryGetValue(entity, out Body? body) ? body.Id : null;

    /// <summary>The pairs of bodies whose colliders touch as the last step left them, each once.</summary>
    internal Collision2D[] CollisionsStaying() => Staying().Collisions;

    /// <summary>The bodies inside a trigger as the last step left them, each once a trigger.</summary>
    internal Trigger2D[] TriggersStaying() => Staying().Triggers;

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

        return [.. found];
    }

    /// <summary>What touches now, worked out the first time it is asked after a step.</summary>
    private unsafe (long Step, Collision2D[] Collisions, Trigger2D[] Triggers) Staying()
    {
        lock (_queries)
        {
            if (_staying is { } known && known.Step == Steps)
            {
                return known;
            }

            var collisions = new List<Collision2D>();
            var seen = new HashSet<(ulong, ulong)>();
            var asked = new HashSet<ulong>();
            foreach ((ulong a, ulong b) in _touching.Keys)
            {
                // Each body asked once, of every contact of it: ground with many on it at once.
                if (!asked.Add(a) || !_bodies.TryGetValue(a, out Body? body))
                {
                    continue;
                }

                int count = Touches(body.Id);
                for (int at = 0; at < count; at++)
                {
                    Box2D.Touch touch = _touches[at];
                    if (!Owners(touch, out Owner one, out Owner other))
                    {
                        continue;
                    }

                    (ulong, ulong) pair = Pair(one.Body.Entity, other.Body.Entity);
                    if (_touching.ContainsKey(pair) && seen.Add(pair))
                    {
                        var point = new Vector2(touch.Point.X, touch.Point.Y);
                        collisions.Add(new Collision2D(one.Body.Entity, other.Body.Entity, one.Collider, other.Collider, point, new Vector2(touch.Normal.X, touch.Normal.Y))
                        {
                            RelativeVelocity = At(other.Body, point) - At(one.Body, point),
                        });
                    }
                }
            }

            var triggers = new List<Trigger2D>();
            var inside = new HashSet<(ulong, ulong)>();
            var triggered = new HashSet<ulong>();
            foreach ((ulong trigger, ulong _) in _inside.Keys)
            {
                triggered.Add(trigger);
            }

            foreach ((Box2D.ShapeId shape, Owner owner) in _owners)
            {
                if (!triggered.Contains(owner.Collider))
                {
                    continue;
                }

                int count;
                fixed (Box2D.Touch* buffer = _touches)
                {
                    count = Box2D.SensorInside(shape, buffer, _touches.Length);
                }

                if (count > _touches.Length)
                {
                    _touches = new Box2D.Touch[count];
                    fixed (Box2D.Touch* buffer = _touches)
                    {
                        count = Box2D.SensorInside(shape, buffer, _touches.Length);
                    }
                }

                for (int at = 0; at < count; at++)
                {
                    if (Owners(_touches[at], out Owner trigger, out Owner other) && Moves(trigger.Body, other.Body) && !Ignores(trigger, other)
                        && inside.Add((trigger.Collider, other.Body.Entity)))
                    {
                        triggers.Add(new Trigger2D(trigger.Collider, other.Body.Entity, other.Collider));
                    }
                }
            }

            _staying = (Steps, [.. collisions], [.. triggers]);
            return _staying.Value;
        }
    }

    /// <summary>A body's contacts touching now, copied into the buffer, which is made room for: how many there are.</summary>
    private unsafe int Touches(Box2D.BodyId body)
    {
        int count;
        fixed (Box2D.Touch* buffer = _touches)
        {
            count = Box2D.BodyTouching(body, buffer, _touches.Length);
        }

        if (count > _touches.Length)
        {
            _touches = new Box2D.Touch[count];
            fixed (Box2D.Touch* buffer = _touches)
            {
                count = Box2D.BodyTouching(body, buffer, _touches.Length);
            }
        }

        return count;
    }

    /// <summary>How fast a body's point at <paramref name="point"/> went into the step: nothing for ground, which never moves.</summary>
    private static Vector2 Before(Body body, Vector2 point) => Turning(body, body.LinearBefore, body.AngularBefore, point);

    /// <summary>How fast a body's point at <paramref name="point"/> goes now: nothing for ground.</summary>
    private static Vector2 At(Body body, Vector2 point) => Turning(body, Box2D.GetLinearVelocity(body.Id), Box2D.GetAngularVelocity(body.Id), point);

    /// <summary>A body's velocity at a point of it, as it moves and turns about its center of mass.</summary>
    private static Vector2 Turning(Body body, Box2D.Vec2 linear, float angular, Vector2 point)
    {
        Box2D.Vec2 center = Box2D.GetWorldCenterOfMass(body.Id);
        return new Vector2(linear.X - (angular * (point.Y - center.Y)), linear.Y + (angular * (point.X - center.X)));
    }
}
