using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Abyss.Core;
using Abyss.CubeGrid;

[assembly: AbyssPlugin<Spinning>]

namespace Abyss.CubeGrid;

/// <summary>How fast a cube turns, in radians a second.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Spin
{
    /// <summary>How fast it turns, in radians a second.</summary>
    [Range(0f, 10f)]
    [Tooltip("How fast the cube turns, in radians a second.")]
    public float Speed;
}

/// <summary>Turns what carries a <see cref="Spin"/> while the game plays.</summary>
public sealed class Spinning : IPlugin
{
    /// <summary>What every cube turns about, in its parent's space.</summary>
    public static Vector3 Axis { get; } = Vector3.Normalize(new Vector3(0.3f, 1f, 0.2f));

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        World world = schedule.World;
        schedule.Add("Spin", [world.Transform().Write(), world.Component<Spin>().Read()], static context =>
        {
            foreach (var chunk in context.Chunks)
            {
                Span<Transform> transforms = chunk.GetSpan<Transform>(0);
                ReadOnlySpan<Spin> spins = chunk.GetReadOnlySpan<Spin>(1);
                for (int i = 0; i < transforms.Length; i++)
                {
                    // From where it is, so a rotation typed while the game is edited is where it turns
                    // on from; normalized, as a quaternion multiplied every frame drifts off unit length.
                    Quaternion step = Quaternion.CreateFromAxisAngle(Axis, context.DeltaTime * spins[i].Speed);
                    Vector128<float> now = transforms[i].Rotation;
                    Quaternion turned = Quaternion.Normalize(
                        step * new Quaternion(now.GetElement(0), now.GetElement(1), now.GetElement(2), now.GetElement(3)));
                    transforms[i].Rotation = Vector128.Create(turned.X, turned.Y, turned.Z, turned.W);
                }
            }
        });
    }
}
