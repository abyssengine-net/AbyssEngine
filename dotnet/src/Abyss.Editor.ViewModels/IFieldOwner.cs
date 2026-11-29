using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>Whatever a row of editable numbers belongs to.</summary>
/// <remarks>
/// A component's rows are written back into a table by offset, and a material's as a whole new
/// description, but everything between the box and that choice (grouping into rows, labels, the two
/// holds) is the same. So fields report an offset, a kind and a value, and their owner decides what
/// that means, as the Inspector one level up names no component.
/// </remarks>
internal interface IFieldOwner
{
    /// <summary>A person changed one number.</summary>
    /// <param name="edit">What they wrote, what it was, and what to call it.</param>
    void Edited(ValueEdit edit);

    /// <summary>
    /// Does <paramref name="act"/> to <paramref name="row"/> and to the same row wherever else it is
    /// edited with it - on each other entity picked - as one change.
    /// </summary>
    /// <remarks>
    /// A material's rows are the material's alone: it is one asset, however many are drawn with it.
    /// </remarks>
    void Across(FieldViewModel row, Action<FieldViewModel> act);

    /// <summary>
    /// Whether nothing in it is set here: Bevy works it out, or it is kept for a component nothing
    /// declares any more.
    /// </summary>
    bool ReadOnly { get; }

    /// <summary>
    /// Gathers what is done to a row on every entity picked, until it is disposed of, into one change
    /// named for the row: several of its numbers pasted at once, undone at once.
    /// </summary>
    /// <param name="what">The row, as far up as it has been named: its field's name.</param>
    IDisposable Together(string what);
}

/// <summary>One number a person changed, on its way up to whatever owns the row.</summary>
/// <remarks>
/// <see cref="Previous"/> is for undo: what the box held just before, either the world's last value
/// or the same person's last entry, so undo goes back one step. <see cref="What"/> lets a menu name
/// what it will undo; it is built on the way up, since the box knows its label, the row its name and
/// the component its own, at the cost of a string per commit.
/// </remarks>
/// <param name="Offset">The value's byte offset from the start of whatever holds it.</param>
/// <param name="Kind">The kind of value there.</param>
/// <param name="Value">The number written; a whole number exactly.</param>
/// <param name="Previous">The number it replaced.</param>
/// <param name="What">Its name, as far up as it has been named so far.</param>
internal readonly record struct ValueEdit(
    int Offset,
    FieldKind Kind,
    FieldValue Value,
    FieldValue Previous,
    string What)
{
    /// <summary>For a shared text, the string written; null for any other value.</summary>
    public string? Text { get; init; }

    /// <summary>For a shared text, the string it replaced.</summary>
    public string? PreviousText { get; init; }
}
