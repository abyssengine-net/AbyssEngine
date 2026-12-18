using System.Collections;
using System.Globalization;

namespace Abyss.Analytics;

/// <summary>
/// Makes a partial struct or class an event the game sends with <see cref="Analytics.Send{T}"/>. It is
/// named after its type, <c>LevelComplete</c> sent as <c>level_complete</c>, unless the attribute
/// names it, and carries each of its public fields and properties, named the same way.
/// </summary>
/// <remarks>
/// A field holds text, a whole number, a number, a bool or an enum, which is sent by its member's
/// name; a nullable one that is null is left out. Anything else fails the build, and so does a name a
/// service would refuse or more than 25 fields (<c>ABYSS080</c> to <c>ABYSS083</c>).
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class AnalyticsEventAttribute : Attribute
{
    /// <summary>An event named after its type.</summary>
    public AnalyticsEventAttribute()
    {
    }

    /// <summary>An event named <paramref name="name"/>, so renaming the type doesn't rename it in a dashboard.</summary>
    /// <param name="name">What it is sent as: lowercase letters, digits and <c>_</c>, a letter first, at most 40 long.</param>
    public AnalyticsEventAttribute(string name) => Name = name;

    /// <summary>What it is sent as; null for its type's name.</summary>
    public string? Name { get; }
}

/// <summary>
/// An event the game sends: what the build makes a type marked <see cref="AnalyticsEventAttribute"/>.
/// Not written by hand.
/// </summary>
public interface IAnalyticsEvent
{
    /// <summary>What it is sent as: <c>level_complete</c>.</summary>
    string EventName { get; }

    /// <summary>Adds each of its fields to <paramref name="fields"/>, in the order they are written.</summary>
    /// <param name="fields">What it is sent with.</param>
    void WriteFields(AnalyticsFields fields);
}

/// <summary>
/// One field of an event, as the services are sent it: its name, and its value, which is a
/// <see cref="string"/>, a <see cref="long"/>, a <see cref="double"/> or a <see cref="bool"/>.
/// </summary>
/// <param name="Name">Its name: <c>level</c>.</param>
/// <param name="Value">Its value: text, a whole number, a number or a bool.</param>
public readonly record struct AnalyticsField(string Name, object Value)
{
    /// <summary>The field as the editor's Console shows it: <c>level=3</c>, text in quotes.</summary>
    public override string ToString() => Value switch
    {
        string text => $"{Name}=\"{text}\"",
        double number => Name + "=" + number.ToString("R", CultureInfo.InvariantCulture),
        bool flag => Name + "=" + (flag ? "true" : "false"),
        _ => Name + "=" + Convert.ToString(Value, CultureInfo.InvariantCulture),
    };
}

/// <summary>The fields an event is sent with, in the order it wrote them; a value that is null, or a number that is no number, left out.</summary>
public sealed class AnalyticsFields : IReadOnlyList<AnalyticsField>
{
    private readonly List<AnalyticsField> _fields = [];

    /// <inheritdoc/>
    public int Count => _fields.Count;

    /// <inheritdoc/>
    public AnalyticsField this[int index] => _fields[index];

    /// <summary>Adds a field of text.</summary>
    /// <param name="name">The field's name.</param>
    /// <param name="value">Its value; null for none.</param>
    public void Add(string name, string? value)
    {
        if (value is not null)
        {
            _fields.Add(new AnalyticsField(name, value));
        }
    }

    /// <summary>Adds a field of a whole number.</summary>
    /// <param name="name">The field's name.</param>
    /// <param name="value">Its value; null for none.</param>
    public void Add(string name, long? value)
    {
        if (value is { } number)
        {
            _fields.Add(new AnalyticsField(name, number));
        }
    }

    /// <summary>Adds a field of a number; one that is infinite or not a number is left out, as no service can be sent it.</summary>
    /// <param name="name">The field's name.</param>
    /// <param name="value">Its value; null for none.</param>
    public void Add(string name, double? value)
    {
        if (value is { } number && double.IsFinite(number))
        {
            _fields.Add(new AnalyticsField(name, number));
        }
    }

    /// <summary>Adds a field of a bool.</summary>
    /// <param name="name">The field's name.</param>
    /// <param name="value">Its value; null for none.</param>
    public void Add(string name, bool? value)
    {
        if (value is { } flag)
        {
            _fields.Add(new AnalyticsField(name, flag));
        }
    }

    /// <inheritdoc/>
    public IEnumerator<AnalyticsField> GetEnumerator() => _fields.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
