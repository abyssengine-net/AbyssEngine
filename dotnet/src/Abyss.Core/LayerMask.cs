namespace Abyss.Core;

/// <summary>
/// Some of a project's 32 layers, a bit each: what a camera draws, and what physics and rays will
/// meet. Made from the layers' numbers, as the game's code names them -
/// <c>LayerMask.Of(Layers.Player, Layers.Enemy)</c>.
/// </summary>
/// <param name="Bits">A bit for each layer it has: bit 0 Default, bit 31 the last.</param>
public readonly record struct LayerMask(uint Bits)
{
    /// <summary>Every layer.</summary>
    public static LayerMask Everything { get; } = new(uint.MaxValue);

    /// <summary>No layer at all.</summary>
    public static LayerMask Nothing { get; } = new(0u);

    /// <summary>The mask of the layers numbered <paramref name="layers"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A number is not one of the 32.</exception>
    public static LayerMask Of(params int[] layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        uint bits = 0;
        foreach (int layer in layers)
        {
            bits |= Bit(layer);
        }

        return new LayerMask(bits);
    }

    /// <summary>Whether it has the layer numbered <paramref name="layer"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The number is not one of the 32.</exception>
    public bool Contains(int layer) => (Bits & Bit(layer)) != 0;

    /// <summary>This and the layer numbered <paramref name="layer"/>.</summary>
    public LayerMask With(int layer) => new(Bits | Bit(layer));

    /// <summary>This but the layer numbered <paramref name="layer"/>.</summary>
    public LayerMask Without(int layer) => new(Bits & ~Bit(layer));

    /// <summary>The layers either has.</summary>
    public static LayerMask operator |(LayerMask left, LayerMask right) => new(left.Bits | right.Bits);

    /// <summary>The layers both have.</summary>
    public static LayerMask operator &(LayerMask left, LayerMask right) => new(left.Bits & right.Bits);

    /// <summary>The layers it has not.</summary>
    public static LayerMask operator ~(LayerMask mask) => new(~mask.Bits);

    private static uint Bit(int layer)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(layer);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(layer, LayerSettings.Count);
        return 1u << layer;
    }
}
