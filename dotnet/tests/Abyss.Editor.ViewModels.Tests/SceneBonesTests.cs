using System.Numerics;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The skins' bones the Scene panel draws: each an octahedron from a joint to the joint under it,
/// turned as its joint is, and the joint a click on a bone or a dot picks.
/// </summary>
public sealed class SceneBonesTests
{
    private static readonly Vector2 Size = new(800f, 600f);

    /// <summary>A camera five in front of the origin, looking at it along -Z.</summary>
    private static FlyCamera Camera()
    {
        var camera = new FlyCamera();
        camera.Place(new Vector3(0f, 0f, 5f), Quaternion.Identity);
        return camera;
    }

    private static SceneBone Joint(ulong entity, ulong parent, Vector3 at, Quaternion? turned = null) =>
        new() { Entity = entity, Parent = parent, Position = at, Rotation = turned ?? Quaternion.Identity };

    private static Vector2 Seen(FlyCamera camera, Vector3 point) => SceneLens.ToScreen(camera, point, Size)!.Value;

    private static Vector3[] Corners(Vector3 from, Vector3 to, Quaternion turned)
    {
        var corners = new Vector3[SceneBones.Corners];
        Assert.True(SceneBones.Octahedron(from, to, turned, corners));
        return corners;
    }

    private static void Near(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 1e-5f, $"{actual}, not {expected}");

    /// <summary>
    /// A bone two long up Y is widest a fifth of the way up, a tenth of its length out from its
    /// middle, the square's first corner the way its joint's X points, then on round it, and pointed
    /// at both joints.
    /// </summary>
    [Fact]
    public void ABoneIsWidestAFifthOfTheWayAlong()
    {
        Vector3[] corners = Corners(Vector3.Zero, new Vector3(0f, 2f, 0f), Quaternion.Identity);

        Near(Vector3.Zero, corners[0]);
        Near(new Vector3(0.2f, 0.4f, 0f), corners[1]);
        Near(new Vector3(0f, 0.4f, -0.2f), corners[2]);
        Near(new Vector3(-0.2f, 0.4f, 0f), corners[3]);
        Near(new Vector3(0f, 0.4f, 0.2f), corners[4]);
        Near(new Vector3(0f, 2f, 0f), corners[5]);
    }

    /// <summary>
    /// The square is turned as the joint the bone starts from is turned: a quarter turn about the
    /// bone, a quarter round. A joint whose X lies along its bone turns it by its Y; one turned
    /// partly along keeps only what of its X is across.
    /// </summary>
    [Fact]
    public void ABonesSquareIsTurnedAsItsJointIs()
    {
        var quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        Vector3[] turned = Corners(Vector3.Zero, new Vector3(0f, 2f, 0f), quarter);
        Near(new Vector3(0f, 0.4f, -0.2f), turned[1]);
        Near(new Vector3(-0.2f, 0.4f, 0f), turned[2]);

        Vector3[] along = Corners(Vector3.Zero, new Vector3(1f, 0f, 0f), Quaternion.Identity);
        Near(new Vector3(0.2f, 0.1f, 0f), along[1]);

        var tilted = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 4f);
        Vector3[] leaning = Corners(Vector3.Zero, new Vector3(0f, 2f, 0f), tilted);
        Near(new Vector3(0.2f, 0.4f, 0f), leaning[1]);
    }

    /// <summary>A bone whose ends are in one place has no shape, and nothing is written.</summary>
    [Fact]
    public void ABoneWithBothEndsInOnePlaceHasNoShape()
    {
        var corners = new Vector3[SceneBones.Corners];
        Assert.False(SceneBones.Octahedron(Vector3.One, Vector3.One, Quaternion.Identity, corners));
        Assert.All(corners, corner => Assert.Equal(Vector3.Zero, corner));
    }

    /// <summary>
    /// A bone is each joint with a joint above it among those drawn, that joint first; not one whose
    /// joint above is not among them, nor one whose ends are in one place.
    /// </summary>
    [Fact]
    public void ABoneIsEachJointWithAJointAboveIt()
    {
        SceneBone hips = Joint(1, 0, Vector3.Zero);
        SceneBone spine = Joint(2, 1, Vector3.UnitY);
        SceneBone head = Joint(3, 2, new Vector3(0f, 2f, 0f));
        SceneBone stray = Joint(4, 99, Vector3.UnitX);
        SceneBone same = Joint(5, 3, new Vector3(0f, 2f, 0f));

        IReadOnlyList<(SceneBone From, SceneBone To)> bones = SceneBones.Bones([head, hips, spine, stray, same]);

        Assert.Equal([(2UL, 3UL), (1UL, 2UL)], bones.Select(bone => (bone.From.Entity, bone.To.Entity)));
    }

    /// <summary>A joint's bones and dot are orange while it is picked, lit under the pointer, and pale otherwise.</summary>
    [Fact]
    public void AJointsColorSaysWhetherItIsPickedOrPointedAt()
    {
        Assert.Equal(SceneGizmos.PickedOutline, SceneBones.ColorOf(7, [3, 7], hover: 7));
        Assert.Equal(SceneBones.HoverColor, SceneBones.ColorOf(7, [3], hover: 7));
        Assert.Equal(SceneBones.BoneColor, SceneBones.ColorOf(7, [3], hover: 3));
    }

    /// <summary>
    /// Under the pointer: on a bone's middle, the joint it starts from; inside its shape, far from
    /// its middle, the same; just outside it, nothing; on a joint's dot, that joint, though bones
    /// end and start there; and on a chain's last dot, the joint no bone starts from.
    /// </summary>
    [Fact]
    public void ABonePicksTheJointItStartsFromAndADotItsOwn()
    {
        FlyCamera camera = Camera();
        IReadOnlyList<SceneBone> joints =
        [
            Joint(1, 0, Vector3.Zero),
            Joint(2, 1, new Vector3(0f, 2f, 0f)),
            Joint(3, 2, new Vector3(2f, 2f, 0f)),
        ];
        ulong Under(Vector3 point) => SceneBones.Under(joints, camera, Size, Seen(camera, point));

        Assert.Equal(1UL, Under(new Vector3(0f, 1f, 0f)));
        Assert.Equal(1UL, Under(new Vector3(0.15f, 0.4f, 0f)));
        Assert.Equal(0UL, Under(new Vector3(0.3f, 0.4f, 0f)));
        Assert.Equal(2UL, Under(new Vector3(0f, 2f, 0f)));
        Assert.Equal(2UL, Under(new Vector3(1f, 2f, 0f)));
        Assert.Equal(3UL, Under(new Vector3(2f, 2f, 0f)));
        Assert.Equal(0UL, Under(new Vector3(1f, 0f, 0f)));
        Assert.Equal(0UL, SceneBones.Under([], camera, Size, Seen(camera, Vector3.Zero)));
    }

    /// <summary>
    /// A dot is under the pointer before a bone it is in, and the nearer of two; where the pointer
    /// is inside two bones, the one whose middle is nearer it.
    /// </summary>
    [Fact]
    public void TheNearestDotAndThenTheNearestBoneAreUnderThePointer()
    {
        FlyCamera camera = Camera();
        IReadOnlyList<SceneBone> joints =
        [
            Joint(1, 0, Vector3.Zero),
            Joint(2, 1, new Vector3(0f, 2f, 0f)),
            Joint(5, 0, new Vector3(0.12f, 0f, 0f)),
            Joint(6, 5, new Vector3(0.12f, 2f, 0f)),
            Joint(7, 0, new Vector3(0f, 0.4f, 0f)),
        ];
        ulong Under(Vector3 point) => SceneBones.Under(joints, camera, Size, Seen(camera, point));

        Assert.Equal(5UL, Under(new Vector3(0.1f, 1f, 0f)));
        Assert.Equal(1UL, Under(new Vector3(0.02f, 1f, 0f)));
        Assert.Equal(7UL, Under(new Vector3(0f, 0.41f, 0f)));
        Assert.Equal(5UL, Under(new Vector3(0.1f, 0f, 0f)));
    }

    /// <summary>A bone behind the camera is under nothing, and one part behind it only where its front part is.</summary>
    [Fact]
    public void ABoneBehindTheCameraIsUnderNothing()
    {
        FlyCamera camera = Camera();
        IReadOnlyList<SceneBone> behind = [Joint(1, 0, new Vector3(0f, 0f, 8f)), Joint(2, 1, new Vector3(0f, 0f, 9f))];
        Assert.Equal(0UL, SceneBones.Under(behind, camera, Size, Size / 2f));

        IReadOnlyList<SceneBone> through = [Joint(1, 0, new Vector3(0.5f, 0f, 0f)), Joint(2, 1, new Vector3(0.5f, 0f, 9f))];
        Assert.Equal(1UL, SceneBones.Under(through, camera, Size, Seen(camera, new Vector3(0.5f, 0f, 2f))));
    }
}
