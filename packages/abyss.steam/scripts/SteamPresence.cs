using System.Globalization;
using System.Text;

namespace Abyss.Steam;

/// <summary>
/// A value rich presence shows: <c>%level%</c> in a token's text in Steamworks gives way to the value named
/// <c>level</c>. Made from a name and a text or a whole number: <c>("level", 3)</c>, <c>("difficulty", "Hard")</c>.
/// </summary>
/// <remarks>
/// A friend reads it as it is, in whatever language: a number is written as C# writes one with no culture's,
/// and a word to translate is the name of a token itself, which the text nests as <c>{#Difficulty_%difficulty%}</c>.
/// A whole number is held as it is, so showing one every frame makes no text of it.
/// </remarks>
public readonly struct SteamPresenceValue : IEquatable<SteamPresenceValue>
{
    private readonly string? _text;
    private readonly long _number;

    /// <summary>A value of a name and the text it shows.</summary>
    /// <param name="name">Its name, as the token's text writes it between percent signs.</param>
    /// <param name="text">What it shows.</param>
    public SteamPresenceValue(string name, string text)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(text);
        Name = name;
        _text = text;
    }

    /// <summary>A value of a name and the whole number it shows.</summary>
    /// <param name="name">Its name, as the token's text writes it between percent signs.</param>
    /// <param name="number">What it shows.</param>
    public SteamPresenceValue(string name, long number)
    {
        ArgumentNullException.ThrowIfNull(name);
        Name = name;
        _number = number;
    }

    /// <summary>Its name: its key in Steam, written <c>%name%</c> in a token's text.</summary>
    public string Name { get; }

    /// <summary>What it shows, as text: a number as C# writes it with no culture's, <c>1234</c>.</summary>
    public string Text => _text ?? _number.ToString(CultureInfo.InvariantCulture);

    /// <summary>A text, shown as it is.</summary>
    public static implicit operator SteamPresenceValue((string Name, string Text) value) => new(value.Name, value.Text);

    /// <summary>A whole number.</summary>
    public static implicit operator SteamPresenceValue((string Name, int Number) value) => new(value.Name, value.Number);

    /// <summary>A whole number.</summary>
    public static implicit operator SteamPresenceValue((string Name, long Number) value) => new(value.Name, value.Number);

    /// <summary>Whether two values are alike.</summary>
    public static bool operator ==(SteamPresenceValue left, SteamPresenceValue right) => left.Equals(right);

    /// <summary>Whether two values differ.</summary>
    public static bool operator !=(SteamPresenceValue left, SteamPresenceValue right) => !left.Equals(right);

    /// <summary>Whether <paramref name="other"/> has the same name and shows the same.</summary>
    public bool Equals(SteamPresenceValue other) =>
        string.Equals(Name, other.Name, StringComparison.Ordinal)
        && (_text is null || other._text is null
            ? _text is null && other._text is null && _number == other._number
            : string.Equals(_text, other._text, StringComparison.Ordinal));

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is SteamPresenceValue other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Name, _text, _number);

    /// <summary>Its name and what it shows: <c>level=3</c>.</summary>
    public override string ToString() => $"{Name}={Text}";
}

/// <summary>What Steam takes of rich presence (<c>isteamfriends.h</c>).</summary>
internal static class SteamPresenceLimits
{
    /// <summary>The key a rich presence's token is shown by, in each friend's language.</summary>
    public const string Display = "steam_display";

    /// <summary>The most keys a player's rich presence has: <c>k_cchMaxRichPresenceKeys</c>.</summary>
    public const int Keys = 30;

    /// <summary>The longest key, its ending zero counted: <c>k_cchMaxRichPresenceKeyLength</c>.</summary>
    public const int KeyMax = 64;

    /// <summary>The longest value, its ending zero counted: <c>k_cchMaxRichPresenceValueLength</c>.</summary>
    public const int ValueMax = 256;

    /// <summary>Whether Steam takes <paramref name="text"/> where its longest, ending zero counted, is <paramref name="max"/>.</summary>
    public static bool Fits(string text, int max) => Encoding.UTF8.GetByteCount(text) < max;
}
