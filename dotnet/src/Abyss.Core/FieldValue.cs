using System.Globalization;

namespace Abyss.Core;

/// <summary>
/// One value of a component's field: a number, or a whole number held exactly in 64 bits.
/// </summary>
/// <remarks>
/// <para>
/// <b>A double holds every number a field holds but not every whole one:</b> past 2^53 it skips
/// integers, so a 64-bit counter, hash or tick count would silently come back as a neighbor. A whole
/// number is kept as its 64 bits, signed or not, a fraction as its double, each written as itself.
/// </para>
/// <para>
/// <see cref="Number"/> is the value as a double, for what only shows or compares; a double converts
/// to a value implicitly.
/// </para>
/// </remarks>
public readonly struct FieldValue : IEquatable<FieldValue>
{
    private readonly double _number;
    private readonly ulong _bits;
    private readonly Form _form;

    private FieldValue(double number, ulong bits, Form form)
    {
        _number = number;
        _bits = bits;
        _form = form;
    }

    private enum Form : byte
    {
        Number,
        Signed,
        Unsigned,
    }

    /// <summary>Whether this is a whole number held exactly, rather than a double.</summary>
    public bool IsWhole => _form != Form.Number;

    /// <summary>
    /// The value as a double: itself for a fraction, and for a whole number the nearest double,
    /// which past 2^53 is not always the number.
    /// </summary>
    public double Number => _form switch
    {
        Form.Signed => (long)_bits,
        Form.Unsigned => _bits,
        _ => _number,
    };

    /// <summary>A fractional value, or a whole one carried as a double.</summary>
    public static FieldValue Of(double number) => new(number, 0, Form.Number);

    /// <summary>A whole number, exactly.</summary>
    public static FieldValue Whole(long whole) => new(0, unchecked((ulong)whole), Form.Signed);

    /// <summary>A whole number with no sign, exactly.</summary>
    public static FieldValue Whole(ulong whole) => new(0, whole, Form.Unsigned);

    /// <summary>A double is a value, so code writing fractions needs no conversion.</summary>
    public static implicit operator FieldValue(double number) => Of(number);

    /// <summary>The value as a double, which past 2^53 is not every whole number; see <see cref="Number"/>.</summary>
    public static explicit operator double(FieldValue value) => value.Number;

    /// <summary>Two values are the same number: exactly, where both are whole, and as doubles where either is not.</summary>
    public static bool operator ==(FieldValue left, FieldValue right) => left.Equals(right);

    /// <summary>Two values are different numbers.</summary>
    public static bool operator !=(FieldValue left, FieldValue right) => !left.Equals(right);

    /// <summary>
    /// The value as a whole number within <paramref name="least"/> and <paramref name="most"/>:
    /// exactly, where it is whole, and rounded toward zero from the double where it is not, as a
    /// field of an integer kind has always stored a fraction. Clamped, not wrapped.
    /// </summary>
    public long ToInt64(long least = long.MinValue, long most = long.MaxValue) => _form switch
    {
        Form.Signed => Math.Clamp((long)_bits, least, most),
        Form.Unsigned => most < 0 || _bits > (ulong)most ? most : Math.Max((long)_bits, least),
        _ => (long)Math.Clamp(Math.Truncate(_number), least, most),
    };

    /// <summary>
    /// The value as a whole number with no sign, at most <paramref name="most"/>: exactly, where it
    /// is whole and not negative, and from the double where it is a fraction. Clamped, not wrapped.
    /// </summary>
    public ulong ToUInt64(ulong most = ulong.MaxValue) => _form switch
    {
        Form.Signed => (long)_bits < 0 ? 0 : Math.Min(_bits, most),
        Form.Unsigned => Math.Min(_bits, most),
        _ => double.IsNaN(_number) ? 0 : (ulong)Math.Clamp(Math.Truncate(_number), 0, most),
    };

    /// <inheritdoc/>
    public bool Equals(FieldValue other)
    {
        if (!IsWhole || !other.IsWhole)
        {
            return Number.Equals(other.Number);
        }

        // Both whole: the same number, minding the sign — -1 is not the largest unsigned one.
        bool negative = _form == Form.Signed && (long)_bits < 0;
        bool otherNegative = other._form == Form.Signed && (long)other._bits < 0;
        return negative == otherNegative && _bits == other._bits;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is FieldValue other && Equals(other);

    /// <inheritdoc/>
    /// <remarks>As a double, so a whole number and the double it equals hash alike.</remarks>
    public override int GetHashCode() => Number.GetHashCode();

    /// <summary>The number as a file writes it: a whole one as its digits, a fraction as the shortest text that reads back as itself.</summary>
    public override string ToString() => _form switch
    {
        Form.Signed => ((long)_bits).ToString(CultureInfo.InvariantCulture),
        Form.Unsigned => _bits.ToString(CultureInfo.InvariantCulture),
        _ => _number.ToString("R", CultureInfo.InvariantCulture),
    };
}
