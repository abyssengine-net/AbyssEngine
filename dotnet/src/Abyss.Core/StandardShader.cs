using System.Numerics;

namespace Abyss.Core;

/// <summary>
/// The engine's own shader keys: <see cref="Standard"/>, the values of Bevy's own surface. A game's or a package's
/// build writes its own <c>Shaders</c> beside this one - a key for each of its shaders, and <c>Standard</c> with them -
/// so game code reaches both through one name: <c>Shaders.Glow.Speed</c>, <c>Shaders.Standard.Color</c>.
/// </summary>
public static class Shaders
{
    /// <summary>
    /// The values of Bevy's own surface, the standard material: set, read and tweened by these keys as a game's shader's
    /// are - <c>world.Tween(coin, Shaders.Standard.Color, to: clear, seconds: 0.3f)</c>. What they hold is the material
    /// as it is drawn; its <see cref="MaterialSpec"/>, which a file saves, stays what was asked for.
    /// </summary>
    public static class Standard
    {
        /// <summary>Its color, linear, alpha last.</summary>
        public static ShaderParameter<Vector4> Color { get; } = ShaderParameter<Vector4>.Of("color");

        /// <summary>The light it gives, linear: red, green, blue, and a fourth number Bevy keeps.</summary>
        public static ShaderParameter<Vector4> Emissive { get; } = ShaderParameter<Vector4>.Of("emissive");

        /// <summary>How metal it is, from 0 to 1.</summary>
        public static ShaderParameter<float> Metallic { get; } = ShaderParameter<float>.Of("metallic");

        /// <summary>How rough it is, from 0 to 1.</summary>
        public static ShaderParameter<float> Roughness { get; } = ShaderParameter<float>.Of("roughness");

        /// <summary>How much light it reflects head on, from 0 to 1.</summary>
        public static ShaderParameter<float> Reflectance { get; } = ShaderParameter<float>.Of("reflectance");

        /// <summary>Where a cut-out material cuts, from 0 to 1: a material whose Transparency is Mask; nothing for any other.</summary>
        public static ShaderParameter<float> AlphaCutoff { get; } = ShaderParameter<float>.Of("alpha_cutoff");

        /// <summary>How many times its textures repeat across it, each way.</summary>
        public static ShaderParameter<Vector2> Tiling { get; } = ShaderParameter<Vector2>.Of("tiling");

        /// <summary>How far its textures are moved across it, each way.</summary>
        public static ShaderParameter<Vector2> Offset { get; } = ShaderParameter<Vector2>.Of("offset");
    }
}
