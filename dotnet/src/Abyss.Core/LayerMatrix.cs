using System.Runtime.CompilerServices;

namespace Abyss.Core;

/// <summary>
/// Which of a project's 32 layers meet which: a tick for each pair, the same both ways — Default and
/// Player meet, or neither meets the other. What Physics 2D's settings say collides, shown in Project
/// Settings as a triangle of ticks by the layers' names.
/// </summary>
/// <remarks>
/// Held as a row a layer, each the <see cref="LayerMask"/> of the layers it meets, so what one layer
/// meets is one mask to test a contact's other layer against. <c>default</c> is
/// <see cref="None"/>; settings start from <see cref="All"/>.
/// </remarks>
public struct LayerMatrix : IEquatable<LayerMatrix>
{
    private Rows _rows;

    /// <summary>Every layer meeting every other, and itself.</summary>
    public static LayerMatrix All
    {
        get
        {
            var all = default(LayerMatrix);
            for (int layer = 0; layer < LayerSettings.Count; layer++)
            {
                all._rows[layer] = uint.MaxValue;
            }

            return all;
        }
    }

    /// <summary>No layer meeting any.</summary>
    public static LayerMatrix None => default;

    /// <summary>Whether layers <paramref name="layer"/> and <paramref name="other"/> meet.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A number is not one of the 32.</exception>
    public readonly bool Meet(int layer, int other) => (_rows[Checked(layer)] & (1u << Checked(other))) != 0;

    /// <summary>The layers <paramref name="layer"/> meets.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The number is not one of the 32.</exception>
    public readonly LayerMask MetBy(int layer) => new(_rows[Checked(layer)]);

    /// <summary>Has layers <paramref name="layer"/> and <paramref name="other"/> meet, or not, both ways.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A number is not one of the 32.</exception>
    public void Set(int layer, int other, bool meet)
    {
        uint to = 1u << Checked(other);
        uint from = 1u << Checked(layer);
        _rows[layer] = meet ? _rows[layer] | to : _rows[layer] & ~to;
        _rows[other] = meet ? _rows[other] | from : _rows[other] & ~from;
    }

    /// <inheritdoc/>
    public readonly bool Equals(LayerMatrix other)
    {
        for (int layer = 0; layer < LayerSettings.Count; layer++)
        {
            if (_rows[layer] != other._rows[layer])
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public override readonly bool Equals(object? obj) => obj is LayerMatrix other && Equals(other);

    /// <inheritdoc/>
    public override readonly int GetHashCode()
    {
        var hash = default(HashCode);
        for (int layer = 0; layer < LayerSettings.Count; layer++)
        {
            hash.Add(_rows[layer]);
        }

        return hash.ToHashCode();
    }

    /// <summary>Whether two say the same of every pair.</summary>
    public static bool operator ==(LayerMatrix left, LayerMatrix right) => left.Equals(right);

    /// <summary>Whether two say otherwise of a pair.</summary>
    public static bool operator !=(LayerMatrix left, LayerMatrix right) => !left.Equals(right);

    private static int Checked(int layer)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(layer);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(layer, LayerSettings.Count);
        return layer;
    }

    /// <summary>A row a layer, inline.</summary>
    [InlineArray(32)]
    private struct Rows
    {
        private uint _first;
    }
}
