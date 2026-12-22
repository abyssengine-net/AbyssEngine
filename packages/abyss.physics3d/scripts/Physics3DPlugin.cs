using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Physics3D;

// The package's C#, as a plugin of every game that has it, built before the game's own.
[assembly: AbyssPlugin<Physics3DPlugin>]

namespace Abyss.Physics3D;

/// <summary>
/// Physics 3D as a plugin: a Jolt world for the running game, stepped on the engine's fixed clock and
/// kept in sync with the entities. Each Rigidbody 3D becomes a body with the colliders on and under
/// its entity that belong to no nearer body, each collider with no Rigidbody 3D at or above it becomes
/// static ground where its GlobalTransform puts it, and bodies that ask are interpolated between steps.
/// Code talks to bodies through <see cref="Physics3D"/>, a world service.
/// </summary>
/// <remarks>
/// <para>
/// It is created each time the game plays (Play in the editor, a built game starting) and its Jolt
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
public sealed class Physics3DPlugin : IPlugin
{
    private readonly PhysicsWorld3D _physics = new();

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;

        var asked = new Physics3D(world, _physics, () => schedule.Frame);
        if (world.Services.TryGet(out Physics3D? old))
        {
            world.Services.Remove<Physics3D>();
        }

        world.Services.Add(asked);

        ResourceType<Turn> turn = world.RegisterResource<Turn>();
        world.InsertResource(turn);
        ResourceType<Physics3DSettings> settings = world.Resource<Physics3DSettings>();
        ComponentType<Transform> transform = world.Transform();
        ComponentType<Rigidbody3D> rigidbody = world.Component<Rigidbody3D>();
        Schedule fixedRate = schedule.Fixed;

        Gathering(fixedRate, world, _physics, turn, static () => false);

        // Each character's Character Controller 3D, as code left it: how it moves this step. A
        // character takes the root motion of an animator on it or under it, which moves it through
        // its character as its velocity does, so it collides and climbs slopes.
        ComponentType<CharacterController3D> character = world.Component<CharacterController3D>();
        world.ClaimRootMotion(character.Id);
        fixedRate.Add("Physics 3D characters", [character.Read()], default, [turn.Write()], context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<CharacterController3D> controllers = chunk.GetReadOnlySpan<CharacterController3D>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    _physics.Characters[entities[row]] = controllers[row];
                    _physics.Rooted(entities[row], world.TakeRootMotion(entities[row]));
                }
            }
        });

        // Each networked body this copy of the game does not move, where its Transform puts it: one
        // another copy moves, and, on a player, one it predicts that is no character, as a step run
        // again moves characters alone.
        ComponentType<Networked> networked = world.Networked();
        fixedRate.Add("Physics 3D networked", [networked.Read(), rigidbody.Read()], default, [turn.Write()], context =>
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
        ComponentType<FixedJoint3D> weld = world.Component<FixedJoint3D>();
        ComponentType<BallJoint3D> ball = world.Component<BallJoint3D>();
        ComponentType<HingeJoint3D> hinge = world.Component<HingeJoint3D>();
        ComponentType<SliderJoint3D> slider = world.Component<SliderJoint3D>();
        ComponentType<DistanceJoint3D> distance = world.Component<DistanceJoint3D>();
        ComponentType<SpringJoint3D> spring = world.Component<SpringJoint3D>();
        ComponentType<RagdollJoint3D> ragdoll = world.Component<RagdollJoint3D>();
        Join(fixedRate, weld, turn, static (in FixedJoint3D j) =>
            new JointSpec3D(Joint3DKind.Fixed, j.ConnectedBody.Entity, j.EnableCollision, j.AutoConfigureConnectedAnchor, j.Anchor, j.ConnectedAnchor, j.BreakForce, j.BreakTorque));
        Join(fixedRate, ball, turn, static (in BallJoint3D j) =>
            new JointSpec3D(Joint3DKind.Ball, j.ConnectedBody.Entity, j.EnableCollision, j.AutoConfigureConnectedAnchor, j.Anchor, j.ConnectedAnchor, j.BreakForce, j.BreakTorque));
        Join(fixedRate, hinge, turn, static (in HingeJoint3D j) =>
            new JointSpec3D(Joint3DKind.Hinge, j.ConnectedBody.Entity, j.EnableCollision, j.AutoConfigureConnectedAnchor, j.Anchor, j.ConnectedAnchor, j.BreakForce, j.BreakTorque)
            {
                Axis = j.Axis,
                Motor = j.Motor,
                Speed = j.MotorSpeed,
                Target = j.TargetAngle,
                MaxMotor = j.MaxMotorTorque,
                MotorFrequency = j.MotorFrequency,
                MotorDamping = j.MotorDampingRatio,
                Limits = j.UseLimits,
                Lower = j.LowerAngle,
                Upper = j.UpperAngle,
            });
        Join(fixedRate, slider, turn, static (in SliderJoint3D j) =>
            new JointSpec3D(Joint3DKind.Slider, j.ConnectedBody.Entity, j.EnableCollision, j.AutoConfigureConnectedAnchor, j.Anchor, j.ConnectedAnchor, j.BreakForce, j.BreakTorque)
            {
                Axis = j.Axis,
                Motor = j.Motor,
                Speed = j.MotorSpeed,
                Target = j.TargetPosition,
                MaxMotor = j.MaxMotorForce,
                MotorFrequency = j.MotorFrequency,
                MotorDamping = j.MotorDampingRatio,
                Limits = j.UseLimits,
                Lower = j.LowerTranslation,
                Upper = j.UpperTranslation,
            });
        Join(fixedRate, distance, turn, static (in DistanceJoint3D j) =>
            new JointSpec3D(Joint3DKind.Distance, j.ConnectedBody.Entity, j.EnableCollision, j.AutoConfigureConnectedAnchor, j.Anchor, j.ConnectedAnchor, j.BreakForce, j.BreakTorque)
            {
                AutoDistance = j.AutoConfigureDistance,
                Distance = j.Distance,
                MaxOnly = j.MaxDistanceOnly,
            });
        Join(fixedRate, spring, turn, static (in SpringJoint3D j) =>
            new JointSpec3D(Joint3DKind.Spring, j.ConnectedBody.Entity, j.EnableCollision, j.AutoConfigureConnectedAnchor, j.Anchor, j.ConnectedAnchor, j.BreakForce, j.BreakTorque)
            {
                AutoDistance = j.AutoConfigureDistance,
                Distance = j.Distance,
                Frequency = j.Frequency,
                Damping = j.DampingRatio,
            });
        Join(fixedRate, ragdoll, turn, static (in RagdollJoint3D j) =>
            new JointSpec3D(Joint3DKind.Ragdoll, j.ConnectedBody.Entity, j.EnableCollision, j.AutoConfigureConnectedAnchor, j.Anchor, j.ConnectedAnchor, j.BreakForce, j.BreakTorque)
            {
                Axis = j.Axis,
                Normal = j.SwingAxis,
                Lower = j.LowerTwist,
                Upper = j.UpperTwist,
                Swing = j.SwingAngle,
                SwingAcross = j.SwingAngleAcross,
            });

        // The step: bodies made and moved as the entities say, what code asked done, Jolt stepped, and
        // where each body went written back. Alone, so the game's fixed systems, added after it, see
        // where it left them.
        SystemId stepping = fixedRate.Add("Physics 3D step", [transform.Write(), rigidbody.Write()], default, [settings.Read(), turn.Write()], context =>
            _physics.Step(world, context.Resource<Physics3DSettings>(0).Value, context.Chunks, context.DeltaTime, asked));
        fixedRate.RunAlone(stepping);

        // What the step left of each character - what it stands on, what it touches - for the game's
        // fixed systems, after it, to read.
        fixedRate.Add("Physics 3D characters stood", [character.Write()], default, [turn.Write()], context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                Span<CharacterController3D> controllers = chunk.GetSpan<CharacterController3D>(0);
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
        SystemId replayed = fixedRate.Add("Physics 3D characters replayed", [transform.Write(), rigidbody.Write(), character.Write()], default, [settings.Read(), turn.Write()], context =>
        {
            if (!context.Network.IsReplaying)
            {
                return;
            }

            Physics3DSettings stepping = context.Resource<Physics3DSettings>(0).Value;
            long number = world.Time.FixedSteps;
            foreach (Chunk chunk in context.Chunks)
            {
                Span<Transform> transforms = chunk.GetSpan<Transform>(0);
                Span<Rigidbody3D> rigidbodies = chunk.GetSpan<Rigidbody3D>(1);
                Span<CharacterController3D> controllers = chunk.GetSpan<CharacterController3D>(2);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    _physics.Replayed(entities[row], ref transforms[row], ref rigidbodies[row], ref controllers[row], stepping, context.DeltaTime, number);
                }
            }
        });
        fixedRate.Predict(replayed);

        // What each joint made in the step was made with, where its component says to work it out, and
        // each that broke taken off its entity.
        Configure(fixedRate, world, weld, Joint3DKind.Fixed, turn, static (ref FixedJoint3D j, Vector3 anchor, float _) =>
        {
            if (j.AutoConfigureConnectedAnchor)
            {
                j.ConnectedAnchor = anchor;
            }
        });
        Configure(fixedRate, world, ball, Joint3DKind.Ball, turn, static (ref BallJoint3D j, Vector3 anchor, float _) =>
        {
            if (j.AutoConfigureConnectedAnchor)
            {
                j.ConnectedAnchor = anchor;
            }
        });
        Configure(fixedRate, world, hinge, Joint3DKind.Hinge, turn, static (ref HingeJoint3D j, Vector3 anchor, float _) =>
        {
            if (j.AutoConfigureConnectedAnchor)
            {
                j.ConnectedAnchor = anchor;
            }
        });
        Configure(fixedRate, world, slider, Joint3DKind.Slider, turn, static (ref SliderJoint3D j, Vector3 anchor, float _) =>
        {
            if (j.AutoConfigureConnectedAnchor)
            {
                j.ConnectedAnchor = anchor;
            }
        });
        Configure(fixedRate, world, distance, Joint3DKind.Distance, turn, static (ref DistanceJoint3D j, Vector3 anchor, float apart) =>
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
        Configure(fixedRate, world, spring, Joint3DKind.Spring, turn, static (ref SpringJoint3D j, Vector3 anchor, float apart) =>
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
        Configure(fixedRate, world, ragdoll, Joint3DKind.Ragdoll, turn, static (ref RagdollJoint3D j, Vector3 anchor, float _) =>
        {
            if (j.AutoConfigureConnectedAnchor)
            {
                j.ConnectedAnchor = anchor;
            }
        });

        // Each frame, a body that asks to be drawn between the last two steps.
        schedule.Add("Physics 3D interpolation", [transform.Write(), rigidbody.Read()], default, [turn.Write()], context =>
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
    public void Started(World world) => Log.Info($"Physics 3D: Jolt {Jolt.GetVersion()}");

    /// <inheritdoc/>
    public void Stopping(World world) => _physics.Dispose();

    /// <summary>
    /// The systems telling <paramref name="physics"/> what the entities are, added to
    /// <paramref name="target"/>: the hierarchy, each body's scale and which are Dynamic, what each
    /// collider is and where, and each entity's layer - what <see cref="PhysicsWorld3D.Step"/> and
    /// <see cref="PhysicsWorld3D.Sync"/> make bodies and ground of. Each does nothing while
    /// <paramref name="idle"/> says.
    /// </summary>
    internal static void Gathering(Schedule target, World world, PhysicsWorld3D physics, ResourceType<Turn> turn, Func<bool> idle)
    {
        ComponentType<Transform> transform = world.Transform();
        ComponentType<GlobalTransform> global = world.GlobalTransform();
        ComponentType<Rigidbody3D> rigidbody = world.Component<Rigidbody3D>();

        // Each entity's parent, and where its Transform puts it in the parent's units: the way from a
        // collider up to its body.
        ComponentLayout childOf = world.LayoutOf("ChildOf");
        target.Add("Physics 3D hierarchy", [childOf.Read(), transform.Read()], default, [turn.Write()], context =>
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
                    physics.Parents[entities[row]] = (parents[row], Frame3D.Of(transforms[row]));
                }
            }
        });

        // Each entity with children, and where its Transform puts it: the top of a hierarchy, which a
        // body's parent's place in the world is put together from.
        target.Add("Physics 3D parents", [world.Children().Read(), transform.Read()], default, [turn.Write()], context =>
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
                    physics.Holders[entities[row]] = Frame3D.Of(transforms[row]);
                }
            }
        });

        // Each body, and its scale, which its shapes are made in, and which are Dynamic, whose mesh
        // colliders are their hulls.
        target.Add("Physics 3D bodies", [transform.Read(), rigidbody.Read()], default, [turn.Write()], context =>
        {
            if (idle())
            {
                return;
            }

            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<Transform> transforms = chunk.GetReadOnlySpan<Transform>(0);
                ReadOnlySpan<Rigidbody3D> rigidbodies = chunk.GetReadOnlySpan<Rigidbody3D>(1);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    physics.Bodies[entities[row]] = physics.ScaleOf(entities[row], transforms[row]);
                    if (rigidbodies[row].Type == BodyType3D.Dynamic)
                    {
                        physics.Dynamic.Add(entities[row]);
                    }
                }
            }
        });

        // What each collider is, and the body it is on - its own, or the nearest above it - or where
        // it is as ground of its own.
        Gather<BoxCollider3D>(target, physics, idle, global, world.Component<BoxCollider3D>(), turn, static (in BoxCollider3D box, Vector3 scale) =>
            new ShapeSpec3D(ShapeKind3D.Box, Vector3.Abs(box.Size * scale) / 2f, box.Offset * scale, Quaternion.Identity, box.IsTrigger, box.Material.Id) { Density = box.Density });
        Gather<SphereCollider3D>(target, physics, idle, global, world.Component<SphereCollider3D>(), turn, static (in SphereCollider3D sphere, Vector3 scale) =>
            new ShapeSpec3D(ShapeKind3D.Sphere, new Vector3(MathF.Abs(sphere.Radius) * Largest(scale), 0f, 0f), sphere.Offset * scale, Quaternion.Identity, sphere.IsTrigger, sphere.Material.Id) { Density = sphere.Density });
        Gather<CapsuleCollider3D>(target, physics, idle, global, world.Component<CapsuleCollider3D>(), turn, static (in CapsuleCollider3D capsule, Vector3 scale) =>
            Capsule(capsule, scale) with { Density = capsule.Density });
        Gather<CylinderCollider3D>(target, physics, idle, global, world.Component<CylinderCollider3D>(), turn, static (in CylinderCollider3D cylinder, Vector3 scale) =>
            Cylinder(cylinder, scale) with { Density = cylinder.Density });
        GatherMeshes(target, physics, idle, global, world.Component<MeshCollider3D>(), turn);
        GatherTerrains(target, world, physics, idle, global, world.Component<TerrainCollider3D>(), turn);

        // The layer of each entity not on Default.
        ComponentLayout layer = world.LayoutOf("EntityLayer")!;
        target.Add("Physics 3D layers", [layer.Read()], default, [turn.Write()], context =>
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
    private static void Gather<T>(Schedule target, PhysicsWorld3D physics, Func<bool> idle, ComponentType<GlobalTransform> global, ComponentType<T> collider, ResourceType<Turn> turn, Shaper<T> shape)
        where T : unmanaged
    {
        target.Add($"Physics 3D {typeof(T).Name}", [global.Read(), collider.Read()], default, [turn.Write()], context =>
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
                    if (physics.BodyOf(entity, out ulong body, out Frame3D frame))
                    {
                        (Vector3 scale, Quaternion rotation, Vector3 offset) = frame.Parts();
                        physics.ShapesOf(body).Add(shape(colliders[row], scale).Placed(rotation, offset) with { Collider = entity });
                    }
                    else
                    {
                        (Vector3 scale, Quaternion rotation, Vector3 offset) = Frame3D.Of(globals[row]).Parts();
                        physics.Placed[entity] = new Pose3D(offset, rotation);
                        physics.GroundScales[entity] = scale;
                        physics.ShapesOf(entity).Add(shape(colliders[row], scale) with { Collider = entity });
                    }
                }
            }
        });
    }

    /// <summary>
    /// A system finding each mesh collider, of its entity's own mesh: its triangles, or its hull where
    /// it says Convex, is a trigger or is on a Dynamic body; scaled and flipped as the entity is, in the
    /// units of the body it is on and where it is on it, or, on none, where its GlobalTransform puts it
    /// as ground. One whose entity carries no mesh, or one not loaded yet, meets nothing.
    /// </summary>
    private static void GatherMeshes(Schedule target, PhysicsWorld3D physics, Func<bool> idle, ComponentType<GlobalTransform> global, ComponentType<MeshCollider3D> collider, ResourceType<Turn> turn) =>
        target.Add("Physics 3D MeshCollider3D", [global.Read(), collider.Read()], default, [turn.Write()], context =>
        {
            if (idle())
            {
                return;
            }

            AssetAccess assets = context.Assets;
            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<GlobalTransform> globals = chunk.GetReadOnlySpan<GlobalTransform>(0);
                ReadOnlySpan<MeshCollider3D> colliders = chunk.GetReadOnlySpan<MeshCollider3D>(1);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    ulong entity = entities[row];
                    if (assets.MeshCarried(entity) is not { Value: not 0 } carried)
                    {
                        continue;
                    }

                    (nint mesh, uint revision) = physics.MeshOf(carried, assets);
                    if (mesh == 0)
                    {
                        continue;
                    }

                    MeshCollider3D meshCollider = colliders[row];
                    bool onBody = physics.BodyOf(entity, out ulong body, out Frame3D frame);
                    bool hull = meshCollider.Convex || meshCollider.IsTrigger || (onBody && physics.Dynamic.Contains(body));
                    (Vector3 scale, Quaternion rotation, Vector3 offset) = (onBody ? frame : Frame3D.Of(globals[row])).SignedParts();
                    var spec = new ShapeSpec3D(hull ? ShapeKind3D.Hull : ShapeKind3D.Mesh, scale, Vector3.Zero, Quaternion.Identity, meshCollider.IsTrigger, meshCollider.Material.Id)
                    {
                        Density = meshCollider.Density,
                        Mesh = mesh,
                        MeshMade = (carried.Value, revision),
                        Collider = entity,
                    };

                    if (onBody)
                    {
                        physics.ShapesOf(body).Add(spec.Placed(rotation, offset));
                    }
                    else
                    {
                        physics.Placed[entity] = new Pose3D(offset, rotation);
                        physics.GroundScales[entity] = scale;
                        physics.ShapesOf(entity).Add(spec);
                    }
                }
            }
        });

    /// <summary>
    /// A system finding each terrain collider, of its entity's own Terrain's ground: scaled, turned and
    /// flipped as the entity is, in the units of the body it is on and where it is on it, or, on none,
    /// where its GlobalTransform puts it as ground. One on a Dynamic body, or whose entity has no
    /// Terrain, meets nothing.
    /// </summary>
    private static void GatherTerrains(Schedule target, World world, PhysicsWorld3D physics, Func<bool> idle, ComponentType<GlobalTransform> global, ComponentType<TerrainCollider3D> collider, ResourceType<Turn> turn) =>
        target.Add("Physics 3D TerrainCollider3D", [global.Read(), collider.Read()], default, [turn.Write()], context =>
        {
            if (idle())
            {
                return;
            }

            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<GlobalTransform> globals = chunk.GetReadOnlySpan<GlobalTransform>(0);
                ReadOnlySpan<TerrainCollider3D> colliders = chunk.GetReadOnlySpan<TerrainCollider3D>(1);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    ulong entity = entities[row];
                    bool onBody = physics.BodyOf(entity, out ulong body, out Frame3D frame);
                    if (onBody && physics.Dynamic.Contains(body))
                    {
                        continue;
                    }

                    (nint ground, ulong version) = physics.GroundOf(world, entity);
                    if (ground == 0)
                    {
                        continue;
                    }

                    (Vector3 scale, Quaternion rotation, Vector3 offset) = (onBody ? frame : Frame3D.Of(globals[row])).SignedParts();
                    var spec = new ShapeSpec3D(ShapeKind3D.Terrain, scale, Vector3.Zero, Quaternion.Identity, false, colliders[row].Material.Id)
                    {
                        Mesh = ground,
                        MeshMade = (entity, version),
                        Collider = entity,
                    };

                    if (onBody)
                    {
                        physics.ShapesOf(body).Add(spec.Placed(rotation, offset));
                    }
                    else
                    {
                        physics.Placed[entity] = new Pose3D(offset, rotation);
                        physics.GroundScales[entity] = scale;
                        physics.ShapesOf(entity).Add(spec);
                    }
                }
            }
        });

    /// <summary>A system finding each joint of <typeparamref name="T"/>, as its component says it this step.</summary>
    private void Join<T>(Schedule fixedRate, ComponentType<T> joint, ResourceType<Turn> turn, Specifier<T> spec)
        where T : unmanaged
    {
        fixedRate.Add($"Physics 3D {typeof(T).Name}", [joint.Read()], default, [turn.Write()], context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<T> joints = chunk.GetReadOnlySpan<T>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    JointSpec3D found = spec(joints[row]);
                    _physics.Joints[(entities[row], found.Kind)] = found;
                }
            }
        });
    }

    /// <summary>
    /// A system giving each joint of <typeparamref name="T"/> made in the step what it was made with -
    /// its connected anchor, its distance - and taking off its entity each that broke.
    /// </summary>
    private void Configure<T>(Schedule fixedRate, World world, ComponentType<T> joint, Joint3DKind kind, ResourceType<Turn> turn, Configurer<T> configure)
        where T : unmanaged
    {
        Archetype only = world.CreateArchetype([joint.Id]);
        fixedRate.Add($"Physics 3D {typeof(T).Name} configured", [joint.Write()], default, [turn.Write()], context =>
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
                    (ulong, Joint3DKind) key = (entities[row], kind);
                    if (_physics.Configured.Remove(key, out (Vector3 ConnectedAnchor, float Distance) made))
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

    /// <summary>The largest of a scale's lengths, which a ball's radius is scaled by.</summary>
    private static float Largest(Vector3 scale) => MathF.Max(MathF.Abs(scale.X), MathF.Max(MathF.Abs(scale.Y), MathF.Abs(scale.Z)));

    /// <summary>
    /// A capsule's radius and half the length of its middle, scaled, turned from Jolt's own along Y to
    /// lie along its direction: a ball where it is no longer than it is wide.
    /// </summary>
    private static ShapeSpec3D Capsule(in CapsuleCollider3D capsule, Vector3 scale)
    {
        (float along, float across, Quaternion turn) = Lying((int)capsule.Direction, scale);
        float radius = MathF.Abs(capsule.Radius) * across;
        float reach = MathF.Max((MathF.Abs(capsule.Height) * along / 2f) - radius, 0f);
        Vector3 offset = capsule.Offset * scale;
        return reach <= 0.0001f
            ? new ShapeSpec3D(ShapeKind3D.Sphere, new Vector3(radius, 0f, 0f), offset, Quaternion.Identity, capsule.IsTrigger, capsule.Material.Id)
            : new ShapeSpec3D(ShapeKind3D.Capsule, new Vector3(radius, reach, 0f), offset, turn, capsule.IsTrigger, capsule.Material.Id);
    }

    /// <summary>A cylinder's radius and half its height, scaled, turned from Jolt's own along Y to lie along its direction.</summary>
    private static ShapeSpec3D Cylinder(in CylinderCollider3D cylinder, Vector3 scale)
    {
        (float along, float across, Quaternion turn) = Lying((int)cylinder.Direction, scale);
        var size = new Vector3(MathF.Abs(cylinder.Radius) * across, MathF.Abs(cylinder.Height) * along / 2f, 0f);
        return new ShapeSpec3D(ShapeKind3D.Cylinder, size, cylinder.Offset * scale, turn, cylinder.IsTrigger, cylinder.Material.Id);
    }

    /// <summary>
    /// What a shape lying along the entity's own <paramref name="axis"/> (0 X, 1 Y, 2 Z) is scaled by -
    /// its length by the scale along it, its radius by the larger of the two across it - and turned by,
    /// from Jolt's own capsules and cylinders along Y.
    /// </summary>
    internal static (float Along, float Across, Quaternion Turn) Lying(int axis, Vector3 scale)
    {
        Vector3 size = Vector3.Abs(scale);
        return axis switch
        {
            0 => (size.X, MathF.Max(size.Y, size.Z), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f)),
            2 => (size.Z, MathF.Max(size.X, size.Y), Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f)),
            _ => (size.Y, MathF.Max(size.X, size.Z), Quaternion.Identity),
        };
    }

    /// <summary>What a collider of <typeparamref name="T"/> is as a shape, scaled.</summary>
    private delegate ShapeSpec3D Shaper<T>(in T collider, Vector3 scale)
        where T : unmanaged;

    /// <summary>What a joint of <typeparamref name="T"/> says.</summary>
    private delegate JointSpec3D Specifier<T>(in T joint)
        where T : unmanaged;

    /// <summary>Gives a joint of <typeparamref name="T"/> the connected anchor and the distance it was made with, where it says to work them out.</summary>
    private delegate void Configurer<T>(ref T joint, Vector3 connectedAnchor, float distance)
        where T : unmanaged;

    /// <summary>What every Physics 3D system writes, so they run one at a time, in the order they were added.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Turn
    {
        private byte _held;
    }
}
