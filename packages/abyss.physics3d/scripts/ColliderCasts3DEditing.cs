using Abyss.Core;
using Abyss.Physics3D;

[assembly: AbyssPlugin<ColliderCasts3DEditing>]

namespace Abyss.Physics3D;

/// <summary>
/// While the game is edited, a Jolt world of the editor's own kept in step with the entities -
/// bodies and ground made, moved and taken away as they are, never stepped and nothing written back -
/// so particles meet the scene's 3D colliders in the Scene panel, and a Third Person shot the editor
/// looks through keeps out of its walls, as they will as the game plays.
/// While it plays, the game's world is the one they meet; see <see cref="ColliderCasts3D"/>.
/// </summary>
[EditorOnly]
public sealed class ColliderCasts3DEditing : IPlugin
{
    private readonly PhysicsWorld3D _physics = new();

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;

        ResourceType<Physics3DPlugin.Turn> turn = world.RegisterResource<Physics3DPlugin.Turn>();
        world.InsertResource(turn);
        ResourceType<Physics3DSettings> settings = world.Resource<Physics3DSettings>();
        bool Idle() => world.GameMode != GameMode.Editing;

        Physics3DPlugin.Gathering(schedule, world, _physics, turn, Idle);
        schedule.Add("Physics 3D while editing", [world.Transform().Read(), world.Component<Rigidbody3D>().Read()], default, [settings.Read(), turn.Write()], context =>
        {
            if (Idle())
            {
                _physics.Forget();
                return;
            }

            _physics.Sync(world, context.Resource<Physics3DSettings>(0).Value, context.Chunks);
            _physics.Offer(ColliderCasts3D.Of(world));
        });
    }

    /// <inheritdoc/>
    /// <remarks>As the editor builds its plugins again, for a rebuilt game, or closes it: the world let go of, and the provider with it, which the plugins built next register again.</remarks>
    public void Stopping(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        _physics.Dispose();
        ColliderCasts3D.Drop(world);
    }
}
