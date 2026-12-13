using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Abyss.Core;
using Abyss.Physics2D;

// The package's C#, as a plugin of every game that has it, built before the game's own.
[assembly: AbyssPlugin<Physics2DPlugin>]

namespace Abyss.Physics2D;

/// <summary>
/// Physics 2D as a plugin: a Box2D world for the running game, stepped on the engine's fixed clock and
/// kept in sync with the entities. Each Rigidbody 2D becomes a body with the colliders on and under
/// its entity that belong to no nearer body, each collider with no Rigidbody 2D at or above it becomes
/// static ground where its GlobalTransform puts it, and bodies that ask are interpolated between steps.
/// Code talks to bodies through <see cref="Physics2D"/>, a world service.
/// </summary>
/// <remarks>
/// <para>
/// It is created each time the game plays (Play in the editor, a built game starting) and its Box2D
/// world released when it stops. Every system here writes <see cref="Turn"/>, so they run one at a
/// time in the order added: the hierarchy and bodies, the colliders and layers, then the step, which
/// runs alone, with the game's fixed systems after it.
/// </para>
/// <para>
/// A collider under a body is placed by the Transforms in between, from its own up to the body's
/// scale, as Bevy would compute its GlobalTransform but without the body's own position and rotation:
/// those change as the body moves, and a shape computed from them would differ in the last digits
/// every step and be rebuilt every step.
/// </para>
/// </remarks>
public sealed class Physics2DPlugin : IPlugin
{
    private readonly PhysicsWorld2D _physics = new();

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;

        var asked = new Physics2D(world, _physics, () => schedule.Frame);
        if (world.Services.TryGet(out Physics2D? old))
        {
            world.Services.Remove<Physics2D>();
        }

        world.Services.Add(asked);

        ResourceType<Turn> turn = world.RegisterResource<Turn>();
        world.InsertResource(turn);
        ResourceType<Physics2DSettings> settings = world.Resource<Physics2DSettings>();
        ComponentType<Transform> transform = world.Transform();
        ComponentType<Rigidbody2D> rigidbody = world.Component<Rigidbody2D>();
        Schedule fixedRate = schedule.Fixed;

        Gathering(fixedRate, world, _physics, turn, static () => false);

        // Each character's Character Controller 2D, as code left it: how it moves this step.
        ComponentType<CharacterController2D> character = world.Component<CharacterController2D>();
        fixedRate.Add("Physics 2D characters", [character.Read()], default, [turn.Write()], context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<CharacterController2D> controllers = chunk.GetReadOnlySpan<CharacterController2D>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    _physics.Characters[entities[row]] = controllers[row];
                }
            }
        });

        // Each networked body this copy of the game does not move, where its Transform puts it: one
        // another copy moves, and, on a player, one it predicts that is no character, as a step run
        // again moves characters alone.
        ComponentType<Networked> networked = world.Networked();
        fixedRate.Add("Physics 2D networked", [networked.Read(), rigidbody.Read()], default, [turn.Write()], context =>
        {
            GameNetwork network = context.Network;
            if (!network.IsActive)
            {
                return;
            }

            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<Networked> marks = chunk.GetReadOnlySpan<Networked>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    bool unpredicted = !network.IsServer && marks[row].Movement == NetMovement.Predicted && !_physics.Characters.ContainsKey(entities[row]);
                    if (!network.MovesHere(marks[row]) || unpredicted)
                    {
                        _physics.Followers.Add(entities[row]);
                    }
                }
            }
        });

        // Each joint, as its component says this step, which the step makes, sets or takes away.
        ComponentType<HingeJoint2D> hinge = world.Component<HingeJoint2D>();
        ComponentType<SliderJoint2D> slider = world.Component<SliderJoint2D>();
        ComponentType<WheelJoint2D> wheel = world.Component<WheelJoint2D>();
        ComponentType<DistanceJoint2D> distance = world.Component<DistanceJoint2D>();
        ComponentType<SpringJoint2D> spring = world.Component<SpringJoint2D>();
        ComponentType<FixedJoint2D> weld = world.Component<FixedJoint2D>();
        Join(fixedRate, hinge, turn, static (in HingeJoint2D j) => new JointSpec(
            Joint2DKind.Hinge, j.ConnectedBody.Entity, j.EnableCollision, j.AutoConfigureConnectedAnchor, j.Anchor, j.ConnectedAnchor, 0f, false, 0f, false,
            j.UseMotor, j.MotorSpeed, j.MaxMotorTorque, j.UseLimits, j.LowerAngle, j.UpperAngle, 0f, 0f, j.BreakForce, j.BreakTorque));
        Join(fixedRate, slider, turn, static (in SliderJoint2D j) => new JointSpec(
            Joint2DKind.Slider, j.ConnectedBody.Entity, j.EnableCollision, j.AutoConfigureConnectedAnchor, j.Anchor, j.ConnectedAnchor, j.Angle, false, 0f, false,
            j.UseMotor, j.MotorSpeed, j.MaxMotorForce, j.UseLimits, j.LowerTranslation, j.UpperTranslation, 0f, 0f, j.BreakForce, j.BreakTorque));
        Join(fixedRate, wheel, turn, static (in WheelJoint2D j) => new JointSpec(
            Joint2DKind.Wheel, j.ConnectedBody.Entity, j.EnableCollision, j.AutoConfigureConnectedAnchor, j.Anchor, j.ConnectedAnchor, j.SuspensionAngle, false, 0f, false,
            j.UseMotor, j.MotorSpeed, j.MaxMotorTorque, false, 0f, 0f, j.SuspensionFrequency, j.SuspensionDampingRatio, j.BreakForce, j.BreakTorque));
        Join(fixedRate, distance, turn, static (in DistanceJoint2D j) => new JointSpec(
            Joint2DKind.Distance, j.ConnectedBody.Entity, j.EnableCollision, j.AutoConfigureConnectedAnchor, j.Anchor, j.ConnectedAnchor, 0f, j.AutoConfigureDistance, j.Distance, j.MaxDistanceOnly,
            false, 0f, 0f, false, 0f, 0f, 0f, 0f, j.BreakForce, j.BreakTorque));
        Join(fixedRate, spring, turn, static (in SpringJoint2D j) => new JointSpec(
            Joint2DKind.Spring, j.ConnectedBody.Entity, j.EnableCollision, j.AutoConfigureConnectedAnchor, j.Anchor, j.ConnectedAnchor, 0f, j.AutoConfigureDistance, j.Distance, false,
            false, 0f, 0f, false, 0f, 0f, j.Frequency, j.DampingRatio, j.BreakForce, j.BreakTorque));
        Join(fixedRate, weld, turn, static (in FixedJoint2D j) => new JointSpec(
            Joint2DKind.Fixed, j.ConnectedBody.Entity, j.EnableCollision, j.AutoConfigureConnectedAnchor, j.Anchor, j.ConnectedAnchor, 0f, false, 0f, false,
            false, 0f, 0f, false, 0f, 0f, j.Frequency, j.DampingRatio, j.BreakForce, j.BreakTorque));

        // The step: bodies made and moved as the entities say, what code asked done, Box2D stepped,
        // where each body went written back, and what touched told. Alone, so the game's fixed systems,
        // added after it, see what touched in it, and none asks a query as Box2D steps.
        SystemId stepping = fixedRate.Add("Physics 2D step", [transform.Write(), rigidbody.Write()], default, [settings.Read(), turn.Write()], context =>
            _physics.Step(world, context.Resource<Physics2DSettings>(0).Value, context.Chunks, context.DeltaTime, asked));
        fixedRate.RunAlone(stepping);

        // What the step left of each character - what it stands on, what it touches - for the game's
        // fixed systems, after it, to read.
        fixedRate.Add("Physics 2D characters stood", [character.Write()], default, [turn.Write()], context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                Span<CharacterController2D> controllers = chunk.GetSpan<CharacterController2D>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    _physics.Stood(entities[row], ref controllers[row]);
                }
            }
        });

        // As a player's game runs its steps again, each character it predicts moved again as the step
        // moved it, before the game's own predicted systems, as in the step; the step itself, and the
        // rest of the world, is not run again.
        SystemId replayed = fixedRate.Add("Physics 2D characters replayed", [transform.Write(), rigidbody.Write(), character.Write()], default, [settings.Read(), turn.Write()], context =>
        {
            if (!context.Network.IsReplaying)
            {
                return;
            }

            Physics2DSettings stepping = context.Resource<Physics2DSettings>(0).Value;
            foreach (Chunk chunk in context.Chunks)
            {
                Span<Transform> transforms = chunk.GetSpan<Transform>(0);
                Span<Rigidbody2D> rigidbodies = chunk.GetSpan<Rigidbody2D>(1);
                Span<CharacterController2D> controllers = chunk.GetSpan<CharacterController2D>(2);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    _physics.Replayed(entities[row], ref transforms[row], ref rigidbodies[row], ref controllers[row], stepping, context.DeltaTime);
                }
            }
        });
        fixedRate.Predict(replayed);

        // What each joint made in the step was made with, where its component says to work it out, and
        // each that broke taken off its entity.
        Configure(fixedRate, world, hinge, Joint2DKind.Hinge, turn, static (ref HingeJoint2D j, Vector2 anchor, float _) =>
        {
            if (j.AutoConfigureConnectedAnchor)
            {
                j.ConnectedAnchor = anchor;
            }
        });
        Configure(fixedRate, world, slider, Joint2DKind.Slider, turn, static (ref SliderJoint2D j, Vector2 anchor, float _) =>
        {
            if (j.AutoConfigureConnectedAnchor)
            {
                j.ConnectedAnchor = anchor;
            }
        });
        Configure(fixedRate, world, wheel, Joint2DKind.Wheel, turn, static (ref WheelJoint2D j, Vector2 anchor, float _) =>
        {
            if (j.AutoConfigureConnectedAnchor)
            {
                j.ConnectedAnchor = anchor;
            }
        });
        Configure(fixedRate, world, distance, Joint2DKind.Distance, turn, static (ref DistanceJoint2D j, Vector2 anchor, float apart) =>
        {
            if (j.AutoConfigureConnectedAnchor)
            {
                j.ConnectedAnchor = anchor;
            }

            if (j.AutoConfigureDistance)
            {
                j.Distance = apart;
            }
        });
        Configure(fixedRate, world, spring, Joint2DKind.Spring, turn, static (ref SpringJoint2D j, Vector2 anchor, float apart) =>
        {
            if (j.AutoConfigureConnectedAnchor)
            {
                j.ConnectedAnchor = anchor;
            }

            if (j.AutoConfigureDistance)
            {
                j.Distance = apart;
            }
        });
        Configure(fixedRate, world, weld, Joint2DKind.Fixed, turn, static (ref FixedJoint2D j, Vector2 anchor, float _) =>
        {
            if (j.AutoConfigureConnectedAnchor)
            {
                j.ConnectedAnchor = anchor;
            }
        });

        // Each frame, a body that asks to be drawn between the last two steps.
        schedule.Add("Physics 2D interpolation", [transform.Write(), rigidbody.Read()], default, [turn.Write()], context =>
        {
            float between = world.Time.FixedOverstep;
            foreach (Chunk chunk in context.Chunks)
            {
                Span<Transform> transforms = chunk.GetSpan<Transform>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    _physics.Interpolate(entities[row], ref transforms[row], between);
                }
            }
        });
    }

    /// <inheritdoc/>
    public void Started(World world) => Log.Info($"Physics 2D: Box2D {Box2D.GetVersion()}");

    /// <inheritdoc/>
    public void Stopping(World world) => _physics.Dispose();

    /// <summary>
    /// The systems telling <paramref name="physics"/> what the entities are, added to
    /// <paramref name="target"/>: the hierarchy, each body's scale, each one-way platform, what each
    /// collider is and where, and each entity's layer - what <see cref="PhysicsWorld2D.Step"/> and
    /// <see cref="PhysicsWorld2D.Sync"/> make bodies and ground of. Each does nothing while
    /// <paramref name="idle"/> says.
    /// </summary>
    internal static void Gathering(Schedule target, World world, PhysicsWorld2D physics, ResourceType<Turn> turn, Func<bool> idle)
    {
        ComponentType<Transform> transform = world.Transform();
        ComponentType<GlobalTransform> global = world.GlobalTransform();
        ComponentType<Rigidbody2D> rigidbody = world.Component<Rigidbody2D>();

        // Each entity's parent, and where its Transform puts it in the parent's units: the way from a
        // collider up to its body.
        ComponentLayout childOf = world.LayoutOf("ChildOf");
        target.Add("Physics 2D hierarchy", [childOf.Read(), transform.Read()], default, [turn.Write()], context =>
        {
            if (idle())
            {
                return;
            }

            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<ulong> parents = chunk.GetReadOnlySpan<ulong>(0);
                ReadOnlySpan<Transform> transforms = chunk.GetReadOnlySpan<Transform>(1);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    physics.Parents[entities[row]] = (parents[row], Frame2D.Of(transforms[row]));
                }
            }
        });

        // Each entity with children, and where its Transform puts it: the top of a hierarchy, which a
        // body's parent's place in the world is put together from.
        target.Add("Physics 2D parents", [world.Children().Read(), transform.Read()], default, [turn.Write()], context =>
        {
            if (idle())
            {
                return;
            }

            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<Transform> transforms = chunk.GetReadOnlySpan<Transform>(1);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    physics.Holders[entities[row]] = Frame2D.Of(transforms[row]);
                }
            }
        });

        // Each body, and its scale, which its shapes are made in.
        target.Add("Physics 2D bodies", [transform.Read(), rigidbody.Read()], default, [turn.Write()], context =>
        {
            if (idle())
            {
                return;
            }

            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<Transform> transforms = chunk.GetReadOnlySpan<Transform>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    physics.Bodies[entities[row]] = physics.ScaleOf(entities[row], transforms[row]);
                }
            }
        });

        // Each one-way platform, its up as its entity is turned in the world, before its colliders,
        // whose shapes are given its slot.
        ComponentType<PlatformEffector2D> platform = world.Component<PlatformEffector2D>();
        target.Add("Physics 2D PlatformEffector2D", [global.Read(), platform.Read()], default, [turn.Write()], context =>
        {
            if (idle())
            {
                return;
            }

            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<GlobalTransform> globals = chunk.GetReadOnlySpan<GlobalTransform>(0);
                ReadOnlySpan<PlatformEffector2D> effectors = chunk.GetReadOnlySpan<PlatformEffector2D>(1);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    Frame2D frame = Frame2D.Of(globals[row]);
                    physics.Effectors[entities[row]] = OneWaySpec.Of(effectors[row], MathF.Atan2(frame.Xy, frame.Xx));
                }
            }
        });

        // What each collider is, and the body it is on - its own, or the nearest above it - or where
        // it is as ground of its own.
        Gather<BoxCollider2D>(target, physics, idle, global, world.Component<BoxCollider2D>(), turn, static (in BoxCollider2D box, Vector2 scale) =>
            new ShapeSpec(ShapeKind.Box, MathF.Abs(box.Size.X * scale.X) / 2f, MathF.Abs(box.Size.Y * scale.Y) / 2f, box.Offset.X * scale.X, box.Offset.Y * scale.Y, box.EdgeRadius, box.IsTrigger, box.Material.Id, []) { Density = box.Density });
        Gather<CircleCollider2D>(target, physics, idle, global, world.Component<CircleCollider2D>(), turn, static (in CircleCollider2D circle, Vector2 scale) =>
            new ShapeSpec(ShapeKind.Circle, circle.Offset.X * scale.X, circle.Offset.Y * scale.Y, 0f, 0f, MathF.Abs(circle.Radius) * MathF.Max(MathF.Abs(scale.X), MathF.Abs(scale.Y)), circle.IsTrigger, circle.Material.Id, []) { Density = circle.Density });
        Gather<CapsuleCollider2D>(target, physics, idle, global, world.Component<CapsuleCollider2D>(), turn, static (in CapsuleCollider2D capsule, Vector2 scale) => Capsule(capsule, scale) with { Density = capsule.Density });
        Gather<PolygonCollider2D>(target, physics, idle, global, world.Component<PolygonCollider2D>(), turn, static (in PolygonCollider2D polygon, Vector2 scale) =>
            new ShapeSpec(ShapeKind.Polygon, 0f, 0f, 0f, 0f, polygon.EdgeRadius, polygon.IsTrigger, polygon.Material.Id, Placed(polygon.Points.AsReadOnlySpan(), polygon.Offset, scale)) { Density = polygon.Density });
        Gather<EdgeCollider2D>(target, physics, idle, global, world.Component<EdgeCollider2D>(), turn, static (in EdgeCollider2D edge, Vector2 scale) =>
            new ShapeSpec(ShapeKind.Edge, 0f, 0f, 0f, 0f, 0f, edge.IsTrigger, edge.Material.Id, Placed(edge.Points.AsReadOnlySpan(), edge.Offset, scale)));
        GatherTiles(target, world, physics, idle, global, turn);

        // The layer of each entity not on Default.
        ComponentLayout layer = world.LayoutOf("EntityLayer")!;
        target.Add("Physics 2D layers", [layer.Read()], default, [turn.Write()], context =>
        {
            if (idle())
            {
                return;
            }

            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<byte> layers = chunk.GetReadOnlySpan<byte>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    physics.Layers[entities[row]] = layers[row];
                }
            }
        });
    }

    /// <summary>
    /// A system finding each collider of <typeparamref name="T"/>: its shape, in the units of the body
    /// it is on and where it is on it; or, on none, where its GlobalTransform puts it as ground.
    /// </summary>
    private static void Gather<T>(Schedule target, PhysicsWorld2D physics, Func<bool> idle, ComponentType<GlobalTransform> global, ComponentType<T> collider, ResourceType<Turn> turn, Shaper<T> shape)
        where T : unmanaged
    {
        target.Add($"Physics 2D {typeof(T).Name}", [global.Read(), collider.Read()], default, [turn.Write()], context =>
        {
            if (idle())
            {
                return;
            }

            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<GlobalTransform> globals = chunk.GetReadOnlySpan<GlobalTransform>(0);
                ReadOnlySpan<T> colliders = chunk.GetReadOnlySpan<T>(1);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    ulong entity = entities[row];
                    if (physics.BodyOf(entity, out ulong body, out Frame2D frame))
                    {
                        (Vector2 scale, float angle, Vector2 offset) = frame.Parts();
                        physics.ShapesOf(body).Add(shape(colliders[row], scale).Placed(angle, offset) with { Collider = entity, OneWay = physics.OneWayOf(entity) });
                    }
                    else
                    {
                        (Vector2 scale, float angle, Vector2 offset) = Frame2D.Of(globals[row]).Parts();
                        physics.Placed[entity] = new Pose2D(offset.X, offset.Y, angle);
                        physics.GroundScales[entity] = scale;
                        physics.ShapesOf(entity).Add(shape(colliders[row], scale) with { Collider = entity, OneWay = physics.OneWayOf(entity) });
                    }
                }
            }
        });
    }

    /// <summary>
    /// A system finding each Tilemap Collider 2D: an edge of each line of its Tilemap's outline, its
    /// one-way tiles' on a one-way platform's slot - its entity's Platform Effector 2D's, or one met
    /// from along its up, half round, where it has none - and, as any collider is, on the body it is on
    /// or where it is as ground.
    /// </summary>
    private static void GatherTiles(Schedule target, World world, PhysicsWorld2D physics, Func<bool> idle, ComponentType<GlobalTransform> global, ResourceType<Turn> turn)
    {
        ComponentType<TilemapCollider2D> tiled = world.Component<TilemapCollider2D>();
        target.Add($"Physics 2D {nameof(TilemapCollider2D)}", [global.Read(), tiled.Read()], default, [turn.Write()], context =>
        {
            if (idle())
            {
                return;
            }

            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<GlobalTransform> globals = chunk.GetReadOnlySpan<GlobalTransform>(0);
                ReadOnlySpan<TilemapCollider2D> colliders = chunk.GetReadOnlySpan<TilemapCollider2D>(1);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    ulong entity = entities[row];
                    IReadOnlyList<TileOutline> outlines = physics.TileOutlinesOf(world, entity);
                    if (outlines.Count == 0)
                    {
                        continue;
                    }

                    Frame2D placed = Frame2D.Of(globals[row]);
                    if (!physics.Effectors.ContainsKey(entity) && outlines.Any(outline => outline.OneWay))
                    {
                        physics.Effectors[entity] = OneWaySpec.Of(new PlatformEffector2D(), MathF.Atan2(placed.Xy, placed.Xx));
                    }

                    int slot = physics.OneWayOf(entity);
                    TilemapCollider2D collider = colliders[row];
                    bool onBody = physics.BodyOf(entity, out ulong body, out Frame2D frame);
                    (Vector2 scale, float angle, Vector2 offset) = (onBody ? frame : placed).Parts();
                    if (!onBody)
                    {
                        physics.Placed[entity] = new Pose2D(offset.X, offset.Y, angle);
                        physics.GroundScales[entity] = scale;
                    }

                    List<ShapeSpec> shapes = physics.ShapesOf(onBody ? body : entity);
                    var loops = new List<Vector2[]>();
                    foreach (TileOutline outline in outlines)
                    {
                        Vector2[] points = [.. outline.Points, .. outline.Closed && outline.Points.Count > 0 ? [outline.Points[0]] : Array.Empty<Vector2>()];
                        var spec = new ShapeSpec(ShapeKind.Edge, 0f, 0f, 0f, 0f, 0f, collider.IsTrigger, collider.Material.Id, Placed(points, Vector2.Zero, scale))
                        {
                            Collider = entity,
                            OneWay = outline.OneWay ? slot : 0,
                        };
                        ShapeSpec made = onBody ? spec.Placed(angle, offset) : spec;
                        shapes.Add(made);
                        if (outline.Closed && !outline.OneWay)
                        {
                            loops.Add(made.Points);
                        }
                    }

                    physics.TileLoops[entity] = loops;
                }
            }
        });
    }

    /// <summary>A system finding each joint of <typeparamref name="T"/>, as its component says it this step.</summary>
    private void Join<T>(Schedule fixedRate, ComponentType<T> joint, ResourceType<Turn> turn, Specifier<T> spec)
        where T : unmanaged
    {
        fixedRate.Add($"Physics 2D {typeof(T).Name}", [joint.Read()], default, [turn.Write()], context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<T> joints = chunk.GetReadOnlySpan<T>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    JointSpec found = spec(joints[row]);
                    _physics.Joints[(entities[row], found.Kind)] = found;
                }
            }
        });
    }

    /// <summary>
    /// A system giving each joint of <typeparamref name="T"/> made in the step what it was made with -
    /// its connected anchor, its distance - and taking off its entity each that broke.
    /// </summary>
    private void Configure<T>(Schedule fixedRate, World world, ComponentType<T> joint, Joint2DKind kind, ResourceType<Turn> turn, Configurer<T> configure)
        where T : unmanaged
    {
        Archetype only = world.CreateArchetype([joint.Id]);
        fixedRate.Add($"Physics 2D {typeof(T).Name} configured", [joint.Write()], default, [turn.Write()], context =>
        {
            if (_physics.Configured.Count == 0 && _physics.Unjoined.Count == 0)
            {
                return;
            }

            foreach (Chunk chunk in context.Chunks)
            {
                Span<T> joints = chunk.GetSpan<T>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    (ulong, Joint2DKind) key = (entities[row], kind);
                    if (_physics.Configured.Remove(key, out (Vector2 ConnectedAnchor, float Distance) made))
                    {
                        configure(ref joints[row], made.ConnectedAnchor, made.Distance);
                    }

                    if (_physics.Unjoined.Remove(key))
                    {
                        context.Commands.RemoveComponents(only, entities[row]);
                    }
                }
            }
        }, structural: StructuralAccess.Using(only));
    }

    /// <summary>A capsule's two middles and radius from its size, scaled: a circle where it is no longer than it is wide.</summary>
    private static ShapeSpec Capsule(in CapsuleCollider2D capsule, Vector2 scale)
    {
        float width = MathF.Abs(capsule.Size.X * scale.X);
        float height = MathF.Abs(capsule.Size.Y * scale.Y);
        bool upright = capsule.Direction == CapsuleDirection2D.Vertical;
        float radius = (upright ? width : height) / 2f;
        float reach = MathF.Max(((upright ? height : width) / 2f) - radius, 0f);
        float x = capsule.Offset.X * scale.X;
        float y = capsule.Offset.Y * scale.Y;
        if (reach <= 0.0001f)
        {
            return new ShapeSpec(ShapeKind.Circle, x, y, 0f, 0f, radius, capsule.IsTrigger, capsule.Material.Id, []);
        }

        return upright
            ? new ShapeSpec(ShapeKind.Capsule, x, y - reach, x, y + reach, radius, capsule.IsTrigger, capsule.Material.Id, [])
            : new ShapeSpec(ShapeKind.Capsule, x - reach, y, x + reach, y, radius, capsule.IsTrigger, capsule.Material.Id, []);
    }

    /// <summary>Points moved by an offset and scaled, as the entity's own units put them on its body.</summary>
    private static Vector2[] Placed(ReadOnlySpan<Vector2> points, Vector2 offset, Vector2 scale)
    {
        var placed = new Vector2[points.Length];
        for (int at = 0; at < points.Length; at++)
        {
            placed[at] = (points[at] + offset) * scale;
        }

        return placed;
    }

    /// <summary>What a collider of <typeparamref name="T"/> is as a shape, scaled.</summary>
    private delegate ShapeSpec Shaper<T>(in T collider, Vector2 scale)
        where T : unmanaged;

    /// <summary>What a joint of <typeparamref name="T"/> says.</summary>
    private delegate JointSpec Specifier<T>(in T joint)
        where T : unmanaged;

    /// <summary>Gives a joint of <typeparamref name="T"/> the connected anchor and the distance it was made with, where it says to work them out.</summary>
    private delegate void Configurer<T>(ref T joint, Vector2 connectedAnchor, float distance)
        where T : unmanaged;

    /// <summary>What every Physics 2D system writes, so they run one at a time, in the order they were added.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Turn
    {
        private byte _held;
    }
}
