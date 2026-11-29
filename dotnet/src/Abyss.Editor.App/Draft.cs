using System.Diagnostics.CodeAnalysis;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>
/// What is being typed into one box at a time, by the key of what the box edits, kept until the box
/// is left: shown in place of the value meanwhile, so what the world says each frame does not move
/// under the person typing, and handed on once, as the box is left after an edit.
/// </summary>
/// <typeparam name="TKey">What tells one box's edit from another's: a field, a layer, an id.</typeparam>
/// <typeparam name="TValue">What is typed: a text, or a number.</typeparam>
internal sealed class Draft<TKey, TValue>
{
    private (TKey Key, TValue Value)? _typed;

    /// <summary>Whether something is being typed into the box editing <paramref name="key"/>.</summary>
    public bool Holds(TKey key) => _typed is { } typed && Same(typed.Key, key);

    /// <summary>What the box editing <paramref name="key"/> shows: what is typed into it, or <paramref name="value"/>.</summary>
    public TValue Shown(TKey key, TValue value) => _typed is { } typed && Same(typed.Key, key) ? typed.Value : value;

    /// <summary>Keeps what the box editing <paramref name="key"/> holds now.</summary>
    public void Type(TKey key, TValue value) => _typed = (key, value);

    /// <summary>
    /// Whether the box just drawn, editing <paramref name="key"/>, was left after an edit, and what was
    /// typed into it. What is typed is let go of as the box is left, either way.
    /// </summary>
    public bool Finished(TKey key, [MaybeNullWhen(false)] out TValue value)
    {
        value = default;
        if (_typed is not { } typed || !Same(typed.Key, key))
        {
            return false;
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            value = typed.Value;
            _typed = null;
            return true;
        }

        if (!ImGui.IsItemActive())
        {
            _typed = null;
        }

        return false;
    }

    private static bool Same(TKey one, TKey other) => EqualityComparer<TKey>.Default.Equals(one, other);
}
