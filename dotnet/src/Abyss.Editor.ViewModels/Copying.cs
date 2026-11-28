using System.Globalization;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A value in the inspector that Copy and Paste reach: a right-click on it, and Control+C and
/// Control+V while it has the keyboard.
/// </summary>
/// <remarks>
/// <para>
/// <b>What each does</b>: Copy puts the value on the platform's clipboard as text, and is
/// grayed while the entities picked differ in it; Paste is grayed unless the clipboard holds a value
/// of its kind, and the field can be set. The text is written and read by <see cref="CopiedText"/>.
/// </para>
/// <para>
/// <b>A row's name and its boxes are each one</b>: a right-click on Position's name copies the
/// three numbers, and one on its X box copies that one, which is also what Control+C copies once
/// the box has been clicked.
/// </para>
/// </remarks>
public interface ICopyable
{
    /// <summary>What Copy puts on the clipboard, or null while the entities picked differ in it, which grays Copy.</summary>
    string? Copied { get; }

    /// <summary>Why Paste cannot take <paramref name="text"/>, the clipboard's, or null when it can.</summary>
    string? WhyNotPasted(string? text);

    /// <summary>Sets it from <paramref name="text"/>, on every entity picked, as one change.</summary>
    /// <returns>Whether it did: not for text <see cref="WhyNotPasted"/> says no to.</returns>
    bool Paste(string text);
}

/// <summary>What grayed Copy and Paste say when the pointer rests on them.</summary>
internal static class Copying
{
    /// <summary>Why Copy is grayed: there is no one value to copy.</summary>
    internal const string Differ = "The entities picked differ in it.";

    /// <summary>Why nothing is pasted into what Bevy works out, or what is kept for a component nothing declares.</summary>
    internal const string Unsettable = "It is shown here and not set.";

    /// <summary>Why nothing is pasted from a clipboard with no text on it.</summary>
    internal const string NoText = "The clipboard holds no text.";
}

/// <summary>
/// A value as text on the clipboard, and read back from it, in one form for each kind of value.
/// </summary>
/// <remarks>
/// <para>
/// <b>The forms</b>: a number as it is; <c>True</c> or <c>False</c>; <c>Vector3(1,2,3)</c>, and
/// <c>Vector2</c> and <c>Vector4</c> alike; <c>Quaternion(x,y,z,w)</c>; a color as
/// <c>#RRGGBB</c>, <c>#RRGGBBAA</c> or <c>Color(r,g,b,a)</c>; and <c>Enum:</c> before a variant's
/// name.
/// </para>
/// <para>
/// <b>Each number as short as reads back the same</b>, a single number and each of a vector's:
/// <c>Vector3(0.1,2,3)</c> rather than <c>Vector3(0.100000001,2,3)</c>, which is the same number
/// to a 32-bit float and reads as one.
/// </para>
/// </remarks>
public static class CopiedText
{
    /// <summary>What is written before a variant's name.</summary>
    public const string EnumPrefix = "Enum:";

    /// <summary>A number as its field holds it: <c>0.1</c>, <c>-3</c>, or <c>True</c> for a switch.</summary>
    public static string Number(FieldValue value, FieldKind kind) => kind switch
    {
        // bool.ToString(): True or False.
        FieldKind.Bool => value.Number != 0 ? bool.TrueString : bool.FalseString,
        FieldKind.F32 => ((float)Unsigned(value.Number)).ToString(CultureInfo.InvariantCulture),
        FieldKind.F64 => Unsigned(value.Number).ToString(CultureInfo.InvariantCulture),

        // A whole number is whole, and every digit of it written, past what a double prints.
        _ => value.IsWhole ? value.ToString() : Whole(Math.Round(value.Number)),
    };

    private static string Whole(double value) =>
        value >= 0 ? ((ulong)value).ToString(CultureInfo.InvariantCulture) : ((long)value).ToString(CultureInfo.InvariantCulture);

    /// <summary>Zero without a sign: an angle read out of a quaternion is often -0, which is 0 to a person.</summary>
    private static double Unsigned(double value) => value == 0 ? 0 : value;

    /// <summary>
    /// Reads a number for a field of <paramref name="kind"/>: <c>True</c> or <c>False</c> for a
    /// switch, whole digits only for a whole number, and any number for the rest.
    /// </summary>
    public static bool TryNumber(string? text, FieldKind kind, out FieldValue value)
    {
        value = 0;
        if (string.IsNullOrEmpty(text) || kind == FieldKind.Entity)
        {
            return false;
        }

        if (kind == FieldKind.Bool)
        {
            if (!bool.TryParse(text, out bool flag))
            {
                return false;
            }

            value = FieldValue.Whole(flag ? 1UL : 0UL);
            return true;
        }

        if (IsWhole(kind))
        {
            if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long whole))
            {
                value = FieldValue.Whole(whole);
                return true;
            }

            if (ulong.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong large))
            {
                value = FieldValue.Whole(large);
                return true;
            }

            return false;
        }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || !double.IsFinite(number))
        {
            return false;
        }

        value = number;
        return true;
    }

    /// <summary>
    /// Two, three or four numbers as a vector of as many: <c>Vector3(1,2,3)</c>, or null for
    /// another count.
    /// </summary>
    public static string? Vector(IReadOnlyList<string> numbers) =>
        numbers.Count is >= 2 and <= 4 ? $"Vector{numbers.Count}({string.Join(',', numbers)})" : null;

    /// <summary>Reads a vector of <paramref name="count"/> numbers: <c>Vector3(1,2,3)</c> for three.</summary>
    public static bool TryVector(string? text, int count, out double[] numbers) =>
        TryTuple(text, $"Vector{count}", count, out numbers);

    /// <summary>A rotation as its quaternion: <c>Quaternion(x,y,z,w)</c>.</summary>
    public static string Quaternion(double x, double y, double z, double w) =>
        $"Quaternion({Number(x, FieldKind.F32)},{Number(y, FieldKind.F32)},{Number(z, FieldKind.F32)},{Number(w, FieldKind.F32)})";

    /// <summary>Reads a quaternion: <c>Quaternion(x,y,z,w)</c>.</summary>
    public static bool TryQuaternion(string? text, out double[] numbers) => TryTuple(text, "Quaternion", 4, out numbers);

    /// <summary>A variant: <c>Enum:</c> and the name it shows.</summary>
    public static string Enum(string shown) => EnumPrefix + shown;

    /// <summary>Reads a variant: the name after <c>Enum:</c>.</summary>
    public static bool TryEnum(string? text, out string name)
    {
        name = string.Empty;
        if (text is null || !text.StartsWith(EnumPrefix, StringComparison.Ordinal) || text.Length == EnumPrefix.Length)
        {
            return false;
        }

        name = text[EnumPrefix.Length..];
        return true;
    }

    /// <summary>
    /// A color: <c>#RRGGBB</c>, with <c>AA</c> after it unless it is opaque, when it is within a
    /// hundredth of a color of eight-bit channels, and <c>Color(r,g,b,a)</c> when it is not. No
    /// channel between 0 and 1 is further than half a step of 255 from one, so it is a color past
    /// either end that is written as numbers: HDR, past 1.
    /// </summary>
    /// <remarks>
    /// The channels as a person sees them, sRGB, as the hexadecimal on the swatch is; past 1 each
    /// goes on up the curve.
    /// </remarks>
    public static string Color(LinearColor color)
    {
        double[] seen = [ColorSpace.ToSrgb(color.R), ColorSpace.ToSrgb(color.G), ColorSpace.ToSrgb(color.B), color.A];
        int[] bytes = [.. seen.Select(Byte)];

        if (seen.Select((channel, at) => channel - (bytes[at] / 255.0)).Sum(apart => apart * apart) < 0.0001)
        {
            string hex = string.Concat(bytes.Take(bytes[3] == 255 ? 3 : 4).Select(each => each.ToString("X2", CultureInfo.InvariantCulture)));
            return "#" + hex;
        }

        return $"Color({string.Join(',', seen.Select(channel => Number(channel, FieldKind.F32)))})";
    }

    /// <summary>
    /// Reads a color: <c>#RGB</c>, <c>#RRGGBB</c>, <c>#RGBA</c> or <c>#RRGGBBAA</c>, opaque unless
    /// it says otherwise, or <c>Color(r,g,b,a)</c>; not a color's name, such as <c>red</c>.
    /// </summary>
    public static bool TryColor(string? text, out LinearColor color)
    {
        color = default;
        text = text?.Trim();

        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        double[] seen;

        if (text[0] == '#')
        {
            string digits = text[1..];
            if (digits.Length is 3 or 4)
            {
                // Each digit said twice: #F80 is #FF8800.
                digits = string.Concat(digits.Select(digit => new string(digit, 2)));
            }

            if (digits.Length is not (6 or 8) || !uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint value))
            {
                return false;
            }

            value = digits.Length == 6 ? (value << 8) | 0xFF : value;
            seen = [(value >> 24) / 255.0, ((value >> 16) & 0xFF) / 255.0, ((value >> 8) & 0xFF) / 255.0, (value & 0xFF) / 255.0];
        }
        else if (!TryTuple(text, "Color", 4, out seen))
        {
            return false;
        }

        color = new LinearColor(ColorSpace.ToLinear(seen[0]), ColorSpace.ToLinear(seen[1]), ColorSpace.ToLinear(seen[2]), seen[3]);
        return true;
    }

    /// <summary>Whether a field of this kind holds whole numbers only.</summary>
    internal static bool IsWhole(FieldKind kind) =>
        kind is FieldKind.I8 or FieldKind.U8 or FieldKind.I16 or FieldKind.U16 or FieldKind.I32 or FieldKind.U32 or FieldKind.I64 or FieldKind.U64;

    /// <summary>
    /// Reads <c>Prefix(a,b,...)</c> of <paramref name="count"/> numbers: the prefix at the start, each
    /// number anything a float reads, and whatever comes after the bracket let be.
    /// </summary>
    private static bool TryTuple(string? text, string prefix, int count, out double[] numbers)
    {
        numbers = [];
        if (text is null || !text.StartsWith(prefix + "(", StringComparison.Ordinal))
        {
            return false;
        }

        int close = text.IndexOf(')', prefix.Length + 1);
        if (close < 0)
        {
            return false;
        }

        string[] parts = text[(prefix.Length + 1)..close].Split(',');
        if (parts.Length != count)
        {
            return false;
        }

        var read = new double[count];
        for (int at = 0; at < count; at++)
        {
            if (!double.TryParse(parts[at], NumberStyles.Float, CultureInfo.InvariantCulture, out read[at]) || !double.IsFinite(read[at]))
            {
                return false;
            }
        }

        numbers = read;
        return true;
    }

    /// <summary>A channel as eight bits have it: held between 0 and 1, then rounded.</summary>
    private static int Byte(double channel) => (int)Math.Round(Math.Clamp(channel, 0, 1) * 255);
}
