using System.ComponentModel;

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
/// Makes a list of a settings class into keys the game's code names: a class called
/// <paramref name="name"/> of the game's, with a key for each item, named as its <see cref="KeyNameAttribute"/>
/// member says, so a typo fails the build. Written again as the list changes in Project Settings.
/// </summary>
/// <remarks>
/// The items are a class of the project's with one text member marked <see cref="KeyNameAttribute"/>;
/// <paramref name="key"/> has a constructor that takes that name, and is what each key is. The code
/// that reads the settings finds an item by its key's name.
/// </remarks>
/// <code>
/// [Keys("Products", typeof(Product))]
/// public List&lt;ProductEntry&gt; Products { get; set; } = [];
/// </code>
/// <param name="name">The class of keys the game gets: <c>Products</c>, so <c>Products.Gems100</c>.</param>
/// <param name="key">What each key is: a type with a constructor that takes its name.</param>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class KeysAttribute(string name, Type key) : Attribute
{
    /// <summary>The class of keys the game gets.</summary>
    public string Name { get; } = name;

    /// <summary>What each key is.</summary>
    public Type Key { get; } = key;
}

/// <summary>
/// The text member of a list's items that names each item's key: <see cref="KeysAttribute"/>. It is
/// required, unique among the items, and a name C# can have; Project Settings says where it is not.
/// </summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class KeyNameAttribute : Attribute
{
}

/// <summary>
/// What a package's build says of a list of its settings that makes keys, for a game's build to write
/// them from the game's file: written by the source generator. Not for a game's own code.
/// </summary>
/// <param name="file">The settings' file under <c>settings</c>, without <c>.json</c>.</param>
/// <param name="list">The list's member.</param>
/// <param name="keyName">The member of its items that names each key.</param>
/// <param name="name">The class of keys the game gets.</param>
/// <param name="key">What each key is.</param>
[EditorBrowsable(EditorBrowsableState.Never)]
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class SettingsKeysAttribute(string file, string list, string keyName, string name, Type key) : Attribute
{
    /// <summary>The settings' file under <c>settings</c>, without <c>.json</c>.</summary>
    public string File { get; } = file;

    /// <summary>The list's member.</summary>
    public string List { get; } = list;

    /// <summary>The member of its items that names each key.</summary>
    public string KeyName { get; } = keyName;

    /// <summary>The class of keys the game gets.</summary>
    public string Name { get; } = name;

    /// <summary>What each key is.</summary>
    public Type Key { get; } = key;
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
