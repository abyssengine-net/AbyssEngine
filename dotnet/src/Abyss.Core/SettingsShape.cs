namespace Abyss.Core;

/// <summary>What one value of settings that are a class is: what <see cref="SettingsMember"/> holds, or a list of.</summary>
public enum SettingsValueKind
{
    /// <summary>A <see cref="bool"/>.</summary>
    Bool,

    /// <summary>An <see cref="sbyte"/>.</summary>
    SByte,

    /// <summary>A <see cref="byte"/>.</summary>
    Byte,

    /// <summary>A <see cref="short"/>.</summary>
    Short,

    /// <summary>A <see cref="ushort"/>.</summary>
    UShort,

    /// <summary>An <see cref="int"/>.</summary>
    Int,

    /// <summary>A <see cref="uint"/>.</summary>
    UInt,

    /// <summary>A <see cref="long"/>.</summary>
    Long,

    /// <summary>A <see cref="ulong"/>.</summary>
    ULong,

    /// <summary>A <see cref="float"/>.</summary>
    Float,

    /// <summary>A <see cref="double"/>.</summary>
    Double,

    /// <summary>A <see cref="string"/>.</summary>
    Text,

    /// <summary>A <see cref="System.Numerics.Vector2"/>, kept as two numbers.</summary>
    Vector2,

    /// <summary>A <see cref="System.Numerics.Vector3"/>, kept as three numbers.</summary>
    Vector3,

    /// <summary>A <see cref="System.Numerics.Vector4"/>, kept as four numbers.</summary>
    Vector4,

    /// <summary>A <see cref="System.Numerics.Quaternion"/>, kept as four numbers.</summary>
    Quaternion,

    /// <summary>An enum, kept by the name of its value: <see cref="SettingsMember.Choices"/>.</summary>
    Enum,

    /// <summary>A class of members of its own: <see cref="SettingsMember.Object"/>.</summary>
    Object,

    /// <summary>A key a list of settings makes, kept by its name: one of <see cref="SettingsMember.KeyOf"/>.</summary>
    Key,
}

/// <summary>
/// One member of settings that are a class, described for an editor and a pack to read and write it
/// without the class: its name, what it holds, and what its attributes say of showing it.
/// </summary>
/// <param name="Name">The member's name, which its file keeps it by.</param>
/// <param name="Kind">What one value of it is.</param>
/// <param name="IsList">Whether it holds a list of those, kept as a JSON array.</param>
/// <param name="Nullable">Whether it may hold null: its text, its object or its list.</param>
public sealed record SettingsMember(string Name, SettingsValueKind Kind, bool IsList, bool Nullable)
{
    /// <summary>An enum's names, in the order it declares them; empty for any other kind.</summary>
    public IReadOnlyList<string> Choices { get; init; } = [];

    /// <summary>Whether its enum is <c>[Flags]</c>: a value is any of <see cref="Choices"/> together, kept as their names between commas.</summary>
    public bool Flags { get; init; }

    /// <summary>
    /// The names its enum's members had (<see cref="FormerlySerializedAsAttribute"/> on each), each to the name it
    /// has now, which a file written before the rename holds; empty for none.
    /// </summary>
    public IReadOnlyDictionary<string, string> FormerChoices { get; init; } = new Dictionary<string, string>();

    /// <summary>The members of the class it holds, for <see cref="SettingsValueKind.Object"/>; null for any other kind.</summary>
    public SettingsShape? Object { get; init; }

    /// <summary>What <see cref="TooltipAttribute"/> says of it, or null.</summary>
    public string? Tooltip { get; init; }

    /// <summary>The least a number of it may be, from <see cref="RangeAttribute"/>; null for no bound.</summary>
    public double? Minimum { get; init; }

    /// <summary>The most a number of it may be, from <see cref="RangeAttribute"/>; null for no bound.</summary>
    public double? Maximum { get; init; }

    /// <summary>Whether <see cref="HideInInspectorAttribute"/> keeps it off the page: kept in its file all the same.</summary>
    public bool Hidden { get; init; }

    /// <summary>The names it was kept by before, from <see cref="FormerlySerializedAsAttribute"/>, tried after its own.</summary>
    public IReadOnlyList<string> FormerNames { get; init; } = [];

    /// <summary>Whether <see cref="RequiredAttribute"/> asks for it: text not blank, a class held, a list not empty.</summary>
    public bool Required { get; init; }

    /// <summary>Whether <see cref="UniqueAttribute"/> keeps two items of a list from sharing it.</summary>
    public bool Unique { get; init; }

    /// <summary>The regular expression <see cref="PatternAttribute"/> holds its text to, or null.</summary>
    public string? Pattern { get; init; }

    /// <summary>For a list that makes keys, the class of keys the game gets, from <see cref="KeysAttribute"/>; null for any other.</summary>
    public string? Keys { get; init; }

    /// <summary>Whether <see cref="KeyNameAttribute"/> makes it what names each item's key: required, unique, and a name C# can have.</summary>
    public bool KeyName { get; init; }

    /// <summary>
    /// For <see cref="SettingsValueKind.Key"/>, the class of keys it is one of, which the list marked
    /// <see cref="KeysAttribute"/> with that name makes - <c>Rewards</c> - and so must name an item of
    /// that list; null for any other kind.
    /// </summary>
    public string? KeyOf { get; init; }
}

/// <summary>What is wrong with settings that are a class, and where: a member's path, or empty for the settings as a whole.</summary>
/// <param name="Path">The member it is of, by names and items' numbers joined by slashes, <c>Products/2/Id</c>; empty for none.</param>
/// <param name="Message">What is wrong, said to the person who fixes it.</param>
public sealed record SettingsProblem(string Path, string Message);

/// <summary>
/// A class's members, as settings that are a class keep them: what the source generator describes
/// of a class marked <see cref="ProjectSettingsAttribute"/>, and of each class it holds.
/// </summary>
/// <param name="Name">The class's full name.</param>
/// <param name="Members">Its members, in the order it declares them.</param>
public sealed record SettingsShape(string Name, IReadOnlyList<SettingsMember> Members)
{
    /// <summary>
    /// A new one's members as its file keeps them, its initializers written out: what a member a file
    /// does not name is, and an item added to a list.
    /// </summary>
    public string Start { get; init; } = "{}";
}
