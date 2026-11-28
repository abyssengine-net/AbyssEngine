using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>Whatever a row of editable numbers belongs to.</summary>
/// <remarks>
/// <para>
/// <b>One method, and it exists because there are now two things with fields in them.</b> A
/// component's rows are written back into a table by offset; a material's are written back as a
/// whole new description. Everything between the number in a box and that choice - the grouping
/// into rows, the labeling, the two holds that stop the world yanking a value out from under
/// somebody typing it - is identical, and was already written once.
/// </para>
/// <para>
/// So the fields do not know what they belong to. They report an offset, a kind and a value, and
/// whoever owns them decides what that means. That is the same seam the inspector already has one
/// level up, where nothing names a component.
/// </para>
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
/// <para>
/// <b><see cref="Previous"/> is here for undo and nothing else.</b> It is what the box held the
/// instant before, which is either what the world last reported or the last thing the same person
/// typed - and both are right, because going back one step should go back one step rather than
/// all the way to whatever the world happened to say.
/// </para>
/// <para>
/// <b><see cref="What"/> is here so a menu can say what it is about to take back.</b> It is built
/// on the way up - the box knows its label, the row knows its name, the component knows its own -
/// which is the only place each of those is known, and it costs a string per commit rather than
/// per capture.
/// </para>
/// </remarks>
/// <param name="Offset">Byte offset of the value, from the start of whatever holds it.</param>
/// <param name="Kind">What kind of value sits there.</param>
/// <param name="Value">The number they wrote, a whole one exactly.</param>
/// <param name="Previous">The number it replaced.</param>
/// <param name="What">What to call it, as far up as it has been named so far.</param>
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
