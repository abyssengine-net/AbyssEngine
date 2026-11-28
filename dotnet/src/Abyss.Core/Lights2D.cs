using System.Numerics;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// 2D lights, as a game asks them: how lit a point is by its Global Light 2Ds and the Point Light
/// 2Ds that reach it, through the shadows they are drawn with - what hides a character in darkness
/// and shows it in light.
/// </summary>
/// <remarks>
/// A light hidden, or with no intensity, lights nothing; one on any layer counts, whichever cameras
/// draw it. What is worked out is the world as it is when asked, the lights and what casts shadows
/// where they are then.
/// </remarks>
/// <param name="world">The world they are in.</param>
public readonly unsafe struct WorldLights2D(World world)
{
    /// <summary>
    /// How lit <paramref name="point"/> is, linear red, green and blue: what multiplies what is drawn
    /// there, 1 as drawn, 0 dark, more than 1 brighter.
    /// </summary>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.InvalidLight"/> for a point that is not one.</exception>
    public Vector3 LightAt(Vector2 point)
    {
        Vector3 light;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_lights2d_light_at(world.Handle, point.X, point.Y, (float*)&light),
            nameof(AbyssFfi.abyss_lights2d_light_at));
        return light;
    }

    /// <summary>
    /// How bright <paramref name="point"/> is: its light as an eye weighs red, green and blue, 1 as
    /// drawn and 0 dark. A character hidden below a game's own threshold, say a quarter.
    /// </summary>
    /// <exception cref="AbyssException">As <see cref="LightAt"/> says.</exception>
    public float BrightnessAt(Vector2 point)
    {
        Vector3 light = LightAt(point);
        return (0.2126f * light.X) + (0.7152f * light.Y) + (0.0722f * light.Z);
    }
}

public sealed partial class World
{
    /// <summary>2D lights, as a game asks them how lit a point is; see <see cref="WorldLights2D"/>.</summary>
    public WorldLights2D Lights2D => new(this);
}
