using System.Reflection;
using System.Runtime.InteropServices;
using Abyss.Physics2D;

namespace Abyss.Physics2D.Tests;

/// <summary>
/// The Box2D calls the package makes without .NET's GC transition are the reads listed here, no more
/// and no fewer: each was read in Box2D's source as one that takes no lock, wakes nothing and calls
/// nothing back. One given the attribute and not listed was not read so, and one listed that lost it
/// pays the transition again.
/// </summary>
public sealed class TransitionTests
{
    private static readonly string[] Read =
    [
        "b2Body_GetAngularVelocity",
        "b2Body_GetLinearVelocity",
        "b2Body_GetMass",
        "b2Body_GetMassData",
        "b2Body_GetTransform",
        "b2Body_GetWorldCenterOfMass",
        "b2Body_GetWorldPointVelocity",
        "b2DistanceJoint_GetCurrentLength",
        "b2Joint_GetConstraintForce",
        "b2Joint_GetConstraintTorque",
        "b2PrismaticJoint_GetTranslation",
        "b2RevoluteJoint_GetAngle",
        "b2World_GetBodyEvents",
    ];

    [Fact]
    public void OnlyBox2DsReadsSkipTheTransition()
    {
        string[] suppressed =
        [
            .. typeof(Box2D)
                .GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(method => method.GetCustomAttribute<SuppressGCTransitionAttribute>() is not null)
                .Select(method => method.GetCustomAttribute<LibraryImportAttribute>()?.EntryPoint ?? method.Name)
                .Order(StringComparer.Ordinal),
        ];

        Assert.Equal(Read, suppressed);
    }
}
