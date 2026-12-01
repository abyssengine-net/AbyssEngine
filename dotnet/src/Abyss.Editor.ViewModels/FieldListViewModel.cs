using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A fixed list a component holds (a <see cref="FixedList8{T}"/> or larger) as the Inspector shows
/// it: its size, set like a number, and its items, a row each; the unused capacity is not shown.
/// </summary>
/// <remarks>
/// Growing it makes each new item a copy of the last, or zero for the first; shrinking it zeroes the
/// items dropped, as <see cref="FixedList8{T}.RemoveAt"/> does, so a scene never keeps an item the
/// list does not hold. Each resize is one change, the size and every item touched, on every selected
/// entity. Its rows are the component's own as the field table names them: the count is the row
/// named after the list (<c>Points</c>, holding <c>Count</c>), and the items are <c>Points[0]</c>,
/// <c>Points[1]</c> and so on.
/// </remarks>
public sealed class FieldListViewModel
{
    private readonly ComponentViewModel _component;
    private bool _expanded = true;

    internal FieldListViewModel(ComponentViewModel component, string name, int capacity, string? tooltip)
    {
        _component = component;
        Name = name;
        Capacity = capacity;
        Tooltip = tooltip;
    }

    /// <summary>The list's field's name: <c>Points</c>.</summary>
    public string Name { get; }

    /// <summary>How many items it has room for.</summary>
    public int Capacity { get; }

    /// <summary>What its field's <c>[Tooltip]</c> says.</summary>
    public string? Tooltip { get; }

    /// <summary>
    /// Whether it is the items of a list component rather than a fixed list in one: what a scene
    /// names its count and its items by then is <c>Count</c> and <c>[0]</c> onwards; see
    /// <see cref="PathOf"/>.
    /// </summary>
    public bool OfList { get; init; }

    /// <summary>
    /// What a scene names <paramref name="row"/> of it by, and its prefab's changes: the row's own
    /// name in a fixed list, and in a list component's items its name without the list's,
    /// <c>[0].Wait</c>, <c>Count</c> for its count.
    /// </summary>
    public string PathOf(string row) => !OfList ? row
        : row == FieldHint.CountOf(Name) ? Abyss.Core.Scenes.SceneFile.ListCount
        : row.StartsWith(Name, StringComparison.Ordinal) ? row[Name.Length..]
        : row;

    /// <summary>Whether the panel shows its items.</summary>
    public bool Expanded
    {
        get => _expanded;
        set => _expanded = value;
    }

    /// <summary>How many items it holds; null while the entities picked hold different numbers of them.</summary>
    public int? Count => CountValue is { Mixed: false } count ? (int)count.Exact.ToInt64(0, Capacity) : null;

    /// <summary>Whether nothing of it is set here: the component is worked out, or kept for nothing that declares it.</summary>
    public bool ReadOnly => _component.RowNamed(Name)?.ReadOnly ?? true;

    /// <summary>
    /// What the item at <paramref name="index"/> is called on its row: its name where the list's
    /// items have names, a node's blend shapes, and otherwise <c>Element</c> and its place.
    /// </summary>
    public string LabelOf(int index) =>
        OfList && _component.ItemNames is { } names && index >= 0 && index < names.Count && names[index].Length > 0
            ? names[index]
            : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Element {index}");

    /// <summary>Whether its items have names to search them by: a node's blend shapes.</summary>
    public bool Named => OfList && _component.ItemNames.Count > 0;

    /// <summary>The row of the item at <paramref name="index"/> of its room, or null where the component has none.</summary>
    public FieldViewModel? Item(int index) => _component.RowNamed(FieldHint.ItemOf(Name, index));

    /// <summary>Whether a row is one of its items.</summary>
    public bool Holds(FieldViewModel row) =>
        row.Name.Length > Name.Length && row.Name.StartsWith(Name, StringComparison.Ordinal) && row.Name[Name.Length] == '[';

    private FieldValueViewModel? CountValue => _component.RowNamed(Name)?.Values.FirstOrDefault(value => value.Label == "Count");

    /// <summary>
    /// Makes it hold <paramref name="size"/> items, as many as it has room for at most: a new one
    /// each a copy of the last, the first zero; one no longer held zeroed. One change named for it.
    /// </summary>
    /// <returns>Whether its size changed.</returns>
    public bool Resize(int size)
    {
        if (Count is not { } count || ReadOnly || CountValue is not { } held)
        {
            return false;
        }

        size = Math.Clamp(size, 0, Capacity);
        if (size == count)
        {
            return false;
        }

        using IDisposable together = _component.Together($"{_component.Name}.{Name}");
        for (int at = count; at < size; at++)
        {
            if (count > 0)
            {
                Copy(count - 1, at);
            }
        }

        for (int at = size; at < count; at++)
        {
            Zero(at);
        }

        held.Exact = FieldValue.Whole((long)size);
        return true;
    }

    /// <summary>Adds an item after the last, a copy of it; one change.</summary>
    /// <returns>Whether there was room.</returns>
    public bool Add() => Count is { } count && Resize(count + 1);

    /// <summary>Takes out the item at <paramref name="index"/>, those after it moving down one; one change.</summary>
    /// <returns>Whether it held an item there.</returns>
    public bool RemoveAt(int index)
    {
        if (Count is not { } count || index < 0 || index >= count || ReadOnly || CountValue is not { } held)
        {
            return false;
        }

        using IDisposable together = _component.Together($"{_component.Name}.{Name}");
        for (int at = index; at < count - 1; at++)
        {
            Copy(at + 1, at);
        }

        Zero(count - 1);
        held.Exact = FieldValue.Whole((long)(count - 1));
        return true;
    }

    /// <summary>
    /// Moves the item at <paramref name="from"/> to <paramref name="to"/>, those between moving a place
    /// toward where it was, as a dragged handle does; one change.
    /// </summary>
    /// <returns>Whether it moved: not to where it is, nor from or to a place the list does not hold.</returns>
    public bool Move(int from, int to)
    {
        if (Count is not { } count || from < 0 || from >= count || to < 0 || to >= count || from == to || ReadOnly)
        {
            return false;
        }

        using IDisposable together = _component.Together($"{_component.Name}.{Name}");
        string source = FieldHint.ItemOf(Name, from);
        Dictionary<(string Inside, string Label), FieldValue> moved = [];
        foreach (FieldViewModel row in PartsOf(from))
        {
            foreach (FieldValueViewModel value in row.Values)
            {
                moved[(row.Name[source.Length..], value.Label)] = value.Exact;
            }
        }

        int step = from < to ? 1 : -1;
        for (int at = from; at != to; at += step)
        {
            Copy(at + step, at);
        }

        string target = FieldHint.ItemOf(Name, to);
        foreach (FieldViewModel row in PartsOf(to))
        {
            foreach (FieldValueViewModel value in row.Values)
            {
                if (moved.TryGetValue((row.Name[target.Length..], value.Label), out FieldValue held) && held != value.Exact)
                {
                    value.Exact = held;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// The rows of the item at <paramref name="index"/>: its own, <c>Areas[0]</c>, holding the numbers
    /// of an item that is a struct, and each of what is inside it that is a row of its own - a fixed
    /// text, <c>Areas[0].Name</c>, a vector or a struct, <c>Areas[0].Color</c> - in the order the
    /// component has them.
    /// </summary>
    public IReadOnlyList<FieldViewModel> PartsOf(int index)
    {
        string item = FieldHint.ItemOf(Name, index);
        return [.. _component.Fields.Where(row => row.Name == item || (row.Name.Length > item.Length && row.Name.StartsWith(item, StringComparison.Ordinal) && row.Name[item.Length] == '.'))];
    }

    /// <summary>Has the item at <paramref name="to"/> hold what the one at <paramref name="from"/> does, each of its rows.</summary>
    private void Copy(int from, int to)
    {
        string source = FieldHint.ItemOf(Name, from);
        string target = FieldHint.ItemOf(Name, to);
        IReadOnlyList<FieldViewModel> sources = PartsOf(from);
        foreach (FieldViewModel row in PartsOf(to))
        {
            string inside = row.Name[target.Length..];
            if (sources.FirstOrDefault(each => each.Name == source + inside) is not { } copied)
            {
                continue;
            }

            foreach (FieldValueViewModel value in row.Values)
            {
                if (copied.Labeled(value.Label) is { } held && held.Exact != value.Exact)
                {
                    value.Exact = held.Exact;
                }
            }
        }
    }

    /// <summary>Zeroes every row of the item at <paramref name="index"/>.</summary>
    private void Zero(int index)
    {
        foreach (FieldValueViewModel value in PartsOf(index).SelectMany(row => row.Values))
        {
            FieldValue zero = value.Kind is FieldKind.F32 or FieldKind.F64 ? FieldValue.Of(0) : FieldValue.Whole(0UL);
            if (value.Exact != zero)
            {
                value.Exact = zero;
            }
        }
    }
}
