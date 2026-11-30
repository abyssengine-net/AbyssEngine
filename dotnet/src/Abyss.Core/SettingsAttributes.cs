namespace Abyss.Core;

/// <summary>
/// A member of settings that are a class that must be given: text that is not blank, a class held,
/// a list with an item in it. Project Settings says where one is not, and Play and Build wait for it.
/// </summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class RequiredAttribute : Attribute
{
}

/// <summary>
/// A member no two items of a list may share: on a member of a class a list holds, its value among
/// the list's items; on a list of values, its items. Project Settings says where two do, and Play
/// and Build wait for it.
/// </summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class UniqueAttribute : Attribute
{
}

/// <summary>
/// Text of settings that are a class that must match a regular expression, written whole: <c>^[a-z0-9_.]+$</c>.
/// Blank text is not checked; <see cref="RequiredAttribute"/> asks for some. Project Settings says
/// where it does not match, and Play and Build wait for it.
/// </summary>
/// <param name="pattern">The regular expression, as .NET writes one.</param>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class PatternAttribute(string pattern) : Attribute
{
    /// <summary>The regular expression the text must match.</summary>
    public string Pattern { get; } = pattern;
}
