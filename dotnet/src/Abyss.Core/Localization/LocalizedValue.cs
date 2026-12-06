using System.Globalization;
using System.Text;

namespace Abyss.Core;

/// <summary>
/// What a string's argument gives - a number, a date, a length of time or a text - made from it as it
/// is: what each parameter of a string the build writes takes, <c>Strings.Hud.Coins(coins)</c>, and what
/// an argument holds with its name (<see cref="LocalizedArgument"/>).
/// </summary>
/// <remarks>
/// A number, a date or a length of time is held as it is and written straight into what the engine
/// reads as a string is filled in, so filling one in every frame makes no text of it;
/// <see cref="ToString"/> makes that text only when asked.
/// </remarks>
public readonly struct LocalizedValue
{
    /// <summary>The most bytes a value held as other than text is written in: a decimal's 30 or so, a date's 19.</summary>
    internal const int MostBytes = 64;

    /// <summary>How a date is written for the engine: the player's time, to the second.</summary>
    private const string DateFormat = "yyyy-MM-dd'T'HH:mm:ss";

    /// <summary>The value given as text; null for one held as a number, a date or a length of time.</summary>
    private readonly string? _text;

    /// <summary>A whole number.</summary>
    private readonly long _whole;

    /// <summary>A number with a fraction, a float's as it was, or a length of time's seconds.</summary>
    private readonly double _real;

    /// <summary>A decimal number.</summary>
    private readonly decimal _exact;

    /// <summary>A date and time of day, in the player's time.</summary>
    private readonly DateTime _date;

    /// <summary>Which of them it holds.</summary>
    private readonly Held _held;

    /// <summary>A value as text and the kind of value it is.</summary>
    /// <param name="value">A number as C# writes one with no culture's, <c>1234.5</c>; a date as <c>2026-12-31T15:45:30</c>; a length of time as its seconds; or a text.</param>
    /// <param name="kind">What kind of value it is.</param>
    public LocalizedValue(string value, ArgumentKind kind)
    {
        ArgumentNullException.ThrowIfNull(value);
        _text = value;
        Kind = kind;
    }

    private LocalizedValue(ArgumentKind kind, Held held, long whole = 0, double real = 0, decimal exact = 0, DateTime date = default)
    {
        Kind = kind;
        _held = held;
        _whole = whole;
        _real = real;
        _exact = exact;
        _date = date;
    }

    /// <summary>What a value holds, where it is not text.</summary>
    private enum Held : byte
    {
        Text,
        Whole,
        Single,
        Double,
        Decimal,
        Date,
        Seconds,
    }

    /// <summary>What kind of value it is.</summary>
    public ArgumentKind Kind { get; }

    /// <summary>The most bytes <see cref="Write"/> writes.</summary>
    internal int Bytes => _text is { } text ? Encoding.UTF8.GetByteCount(text) : MostBytes;

    /// <summary>A whole number, written as the language writes numbers.</summary>
    public static implicit operator LocalizedValue(int value) => new(ArgumentKind.Number, Held.Whole, whole: value);

    /// <summary>A whole number, written as the language writes numbers.</summary>
    public static implicit operator LocalizedValue(long value) => new(ArgumentKind.Number, Held.Whole, whole: value);

    /// <summary>A number with a fraction, as short as writes it exactly, written as the language writes numbers.</summary>
    public static implicit operator LocalizedValue(float value) => new(ArgumentKind.Number, Held.Single, real: value);

    /// <summary>A number with a fraction, as short as writes it exactly, written as the language writes numbers.</summary>
    public static implicit operator LocalizedValue(double value) => new(ArgumentKind.Number, Held.Double, real: value);

    /// <summary>A decimal number, its places as it has them, written as the language writes numbers.</summary>
    public static implicit operator LocalizedValue(decimal value) => new(ArgumentKind.Number, Held.Decimal, exact: value);

    /// <summary>A date and time of day, in the player's time: one in UTC is turned into theirs.</summary>
    public static implicit operator LocalizedValue(DateTime value) =>
        new(ArgumentKind.Date, Held.Date, date: value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value);

    /// <summary>A moment, in the player's time.</summary>
    public static implicit operator LocalizedValue(DateTimeOffset value) => new(ArgumentKind.Date, Held.Date, date: value.LocalDateTime);

    /// <summary>A length of time.</summary>
    public static implicit operator LocalizedValue(TimeSpan value) => new(ArgumentKind.Duration, Held.Seconds, real: value.TotalSeconds);

    /// <summary>A text, written as it is.</summary>
    /// <exception cref="ArgumentNullException">It is null.</exception>
    public static implicit operator LocalizedValue(string value) => new(value, ArgumentKind.Text);

    /// <summary>What it gives, as text: a number as C# writes it with no culture's, which also picks a plural form.</summary>
    public override string ToString()
    {
        if (_text is { } text)
        {
            return text;
        }

        Span<byte> written = stackalloc byte[MostBytes];
        return Encoding.UTF8.GetString(written[..Write(written)]);
    }

    /// <summary>
    /// Writes what it gives into <paramref name="into"/> as UTF-8, at least <see cref="Bytes"/> long, as
    /// <see cref="ToString"/> says it: how many bytes.
    /// </summary>
    internal int Write(Span<byte> into)
    {
        CultureInfo invariant = CultureInfo.InvariantCulture;
        int written = 0;
        bool fits = _held switch
        {
            Held.Text => (written = Encoding.UTF8.GetBytes(_text ?? string.Empty, into)) >= 0,
            Held.Whole => _whole.TryFormat(into, out written, default, invariant),
            Held.Single => ((float)_real).TryFormat(into, out written, default, invariant),
            Held.Double or Held.Seconds => _real.TryFormat(into, out written, default, invariant),
            Held.Decimal => _exact.TryFormat(into, out written, default, invariant),
            _ => _date.TryFormat(into, out written, DateFormat, invariant),
        };
        return fits ? written : throw new InvalidOperationException("An argument's value is longer than any number is written.");
    }
}
