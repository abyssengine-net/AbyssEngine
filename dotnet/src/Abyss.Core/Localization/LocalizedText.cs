using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Abyss.Core;

/// <summary>
/// One of a game's strings with its arguments: what the build writes a method of for each entry whose
/// text has arguments, taking each by name, <c>Strings.Hud.Coins(coins)</c>, so a wrong, missing or
/// extra argument is a build error where code gives it. Shown with
/// <see cref="Localization.Text(in LocalizedText)"/> and <see cref="UiElement.Localize(in LocalizedText)"/>.
/// </summary>
/// <remarks>
/// Its arguments are held in it, not in an array, so making one every frame makes nothing to collect.
/// </remarks>
/// <example>
/// <code>
/// Coins.Localize(Strings.Hud.Coins(coins));
/// Label.Text = world.Localization.Text(Strings.Hud.Gold(gold, nextReward - DateTime.Now));
/// </code>
/// </example>
public readonly struct LocalizedText
{
    /// <summary>
    /// The most arguments one holds. An entry with more is a key, filled in with
    /// <see cref="Localization.Format(StringKey, ReadOnlySpan{LocalizedArgument})"/> and its arguments' names.
    /// </summary>
    public const int MostArguments = StringCodeNames.MostArguments;

    /// <summary>Its arguments, the first <see cref="_count"/> of them.</summary>
    private readonly Held _arguments;

    /// <summary>How many arguments it has.</summary>
    private readonly int _count;

    /// <summary>A string and its arguments.</summary>
    /// <exception cref="ArgumentException">It is given more than <see cref="MostArguments"/>.</exception>
    public LocalizedText(StringKey key, params ReadOnlySpan<LocalizedArgument> arguments)
    {
        if (arguments.Length > MostArguments)
        {
            throw new ArgumentException($"A string is filled in with {MostArguments} arguments at most, not {arguments.Length}.", nameof(arguments));
        }

        Key = key;
        _count = arguments.Length;
        arguments.CopyTo(_arguments);
    }

    /// <summary>The string.</summary>
    public StringKey Key { get; }

    /// <summary>What it is filled in with.</summary>
    [UnscopedRef]
    public ReadOnlySpan<LocalizedArgument> Arguments => ((ReadOnlySpan<LocalizedArgument>)_arguments)[.._count];

    /// <summary>The string's name.</summary>
    public override string ToString() => Key.Name ?? string.Empty;

    /// <summary>Its room for arguments, inline.</summary>
    [InlineArray(MostArguments)]
    private struct Held
    {
        private LocalizedArgument _first;
    }
}
