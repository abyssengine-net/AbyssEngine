using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>
/// A list of up to 8 <typeparamref name="T"/> a component holds in itself, as plain data: its room fixed,
/// its items as many as it holds. The Inspector shows it as a list with its size; a scene writes its items.
/// </summary>
/// <remarks>
/// Its room is counted in items: a <c>FixedList8&lt;Vector2&gt;</c> holds 8 points. Used as a list is
/// (<c>Points = [new(0, 0), new(1, 0)]</c>, <c>Add</c>, an index, <c>foreach</c>). Past its count it reads as
/// zero, and an item taken out leaves zero behind, so a scene never keeps what it no longer holds.
/// </remarks>
/// <typeparam name="T">What it holds: plain data.</typeparam>
[StructLayout(LayoutKind.Sequential)]
[CollectionBuilder(typeof(FixedList8), nameof(FixedList8.Create))]
public struct FixedList8<T>
    where T : unmanaged
{
    /// <summary>How many it has room for.</summary>
    public const int Capacity = 8;

    private int _count;
    private Items _items;

    /// <summary>How many it holds.</summary>
    public readonly int Count => _count;

    /// <summary>Whether it holds none.</summary>
    public readonly bool IsEmpty => _count == 0;

    /// <summary>Whether it has no room for another.</summary>
    public readonly bool IsFull => _count == Capacity;

    /// <summary>The item at <paramref name="index"/>, which is one it holds.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It holds no item there.</exception>
    [UnscopedRef]
    public ref T this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _count);
            return ref _items[index];
        }
    }

    /// <summary>Where its count is: for the field table the generator measures, not for code.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [UnscopedRef]
    public ref int CountSlot => ref _count;

    /// <summary>The item at <paramref name="index"/> of its room, held or not: for the field table the generator measures, not for code.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [UnscopedRef]
    public ref T Slot(int index) => ref _items[index];

    /// <summary>The items it holds.</summary>
    [UnscopedRef]
    public Span<T> AsSpan() => ((Span<T>)_items)[.._count];

    /// <summary>The items it holds, to read.</summary>
    [UnscopedRef]
    public readonly ReadOnlySpan<T> AsReadOnlySpan() => ((ReadOnlySpan<T>)_items)[.._count];

    /// <summary>Goes through the items it holds, each by reference.</summary>
    [UnscopedRef]
    public Span<T>.Enumerator GetEnumerator() => AsSpan().GetEnumerator();

    /// <summary>Puts <paramref name="item"/> after the last it holds.</summary>
    /// <exception cref="InvalidOperationException">It is full.</exception>
    public void Add(in T item)
    {
        if (!TryAdd(item))
        {
            throw new InvalidOperationException($"The list is full: it has room for {Capacity}.");
        }
    }

    /// <summary>Puts <paramref name="item"/> after the last it holds, where there is room.</summary>
    /// <returns>Whether there was room.</returns>
    public bool TryAdd(in T item) => FixedLists.TryAdd<T>(_items, ref _count, item);

    /// <summary>Puts <paramref name="item"/> at <paramref name="index"/>, those after it moving up one.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is past the items it holds.</exception>
    /// <exception cref="InvalidOperationException">It is full.</exception>
    public void Insert(int index, in T item) => FixedLists.Insert<T>(_items, ref _count, index, item);

    /// <summary>Takes out the item at <paramref name="index"/>, those after it moving down one, and zero left where the last was.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It holds no item there.</exception>
    public void RemoveAt(int index) => FixedLists.RemoveAt<T>(_items, ref _count, index);

    /// <summary>Takes out every item, zero left where they were.</summary>
    public void Clear() => FixedLists.Clear<T>(_items, ref _count);

    [InlineArray(Capacity)]
    private struct Items
    {
        private T _first;
    }
}

/// <summary>Makes a <see cref="FixedList8{T}"/> from a collection expression.</summary>
public static class FixedList8
{
    /// <summary>A list holding <paramref name="items"/>.</summary>
    /// <exception cref="ArgumentException">There are more than it has room for.</exception>
    public static FixedList8<T> Create<T>(ReadOnlySpan<T> items)
        where T : unmanaged
    {
        if (items.Length > FixedList8<T>.Capacity)
        {
            throw new ArgumentException($"{items.Length} items are more than a FixedList8 has room for.", nameof(items));
        }

        var list = default(FixedList8<T>);
        foreach (T item in items)
        {
            list.Add(item);
        }

        return list;
    }
}

/// <summary>
/// A list of up to 16 <typeparamref name="T"/> a component holds in itself, as plain data: its room fixed,
/// its items as many as it holds. The Inspector shows it as a list with its size; a scene writes its items.
/// </summary>
/// <remarks>
/// Its room is counted in items: a <c>FixedList16&lt;Vector2&gt;</c> holds 16 points. Used as a list is
/// (<c>Points = [new(0, 0), new(1, 0)]</c>, <c>Add</c>, an index, <c>foreach</c>). Past its count it reads as
/// zero, and an item taken out leaves zero behind, so a scene never keeps what it no longer holds.
/// </remarks>
/// <typeparam name="T">What it holds: plain data.</typeparam>
[StructLayout(LayoutKind.Sequential)]
[CollectionBuilder(typeof(FixedList16), nameof(FixedList16.Create))]
public struct FixedList16<T>
    where T : unmanaged
{
    /// <summary>How many it has room for.</summary>
    public const int Capacity = 16;

    private int _count;
    private Items _items;

    /// <summary>How many it holds.</summary>
    public readonly int Count => _count;

    /// <summary>Whether it holds none.</summary>
    public readonly bool IsEmpty => _count == 0;

    /// <summary>Whether it has no room for another.</summary>
    public readonly bool IsFull => _count == Capacity;

    /// <summary>The item at <paramref name="index"/>, which is one it holds.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It holds no item there.</exception>
    [UnscopedRef]
    public ref T this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _count);
            return ref _items[index];
        }
    }

    /// <summary>Where its count is: for the field table the generator measures, not for code.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [UnscopedRef]
    public ref int CountSlot => ref _count;

    /// <summary>The item at <paramref name="index"/> of its room, held or not: for the field table the generator measures, not for code.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [UnscopedRef]
    public ref T Slot(int index) => ref _items[index];

    /// <summary>The items it holds.</summary>
    [UnscopedRef]
    public Span<T> AsSpan() => ((Span<T>)_items)[.._count];

    /// <summary>The items it holds, to read.</summary>
    [UnscopedRef]
    public readonly ReadOnlySpan<T> AsReadOnlySpan() => ((ReadOnlySpan<T>)_items)[.._count];

    /// <summary>Goes through the items it holds, each by reference.</summary>
    [UnscopedRef]
    public Span<T>.Enumerator GetEnumerator() => AsSpan().GetEnumerator();

    /// <summary>Puts <paramref name="item"/> after the last it holds.</summary>
    /// <exception cref="InvalidOperationException">It is full.</exception>
    public void Add(in T item)
    {
        if (!TryAdd(item))
        {
            throw new InvalidOperationException($"The list is full: it has room for {Capacity}.");
        }
    }

    /// <summary>Puts <paramref name="item"/> after the last it holds, where there is room.</summary>
    /// <returns>Whether there was room.</returns>
    public bool TryAdd(in T item) => FixedLists.TryAdd<T>(_items, ref _count, item);

    /// <summary>Puts <paramref name="item"/> at <paramref name="index"/>, those after it moving up one.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is past the items it holds.</exception>
    /// <exception cref="InvalidOperationException">It is full.</exception>
    public void Insert(int index, in T item) => FixedLists.Insert<T>(_items, ref _count, index, item);

    /// <summary>Takes out the item at <paramref name="index"/>, those after it moving down one, and zero left where the last was.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It holds no item there.</exception>
    public void RemoveAt(int index) => FixedLists.RemoveAt<T>(_items, ref _count, index);

    /// <summary>Takes out every item, zero left where they were.</summary>
    public void Clear() => FixedLists.Clear<T>(_items, ref _count);

    [InlineArray(Capacity)]
    private struct Items
    {
        private T _first;
    }
}

/// <summary>Makes a <see cref="FixedList16{T}"/> from a collection expression.</summary>
public static class FixedList16
{
    /// <summary>A list holding <paramref name="items"/>.</summary>
    /// <exception cref="ArgumentException">There are more than it has room for.</exception>
    public static FixedList16<T> Create<T>(ReadOnlySpan<T> items)
        where T : unmanaged
    {
        if (items.Length > FixedList16<T>.Capacity)
        {
            throw new ArgumentException($"{items.Length} items are more than a FixedList16 has room for.", nameof(items));
        }

        var list = default(FixedList16<T>);
        foreach (T item in items)
        {
            list.Add(item);
        }

        return list;
    }
}

/// <summary>
/// A list of up to 32 <typeparamref name="T"/> a component holds in itself, as plain data: its room fixed,
/// its items as many as it holds. The Inspector shows it as a list with its size; a scene writes its items.
/// </summary>
/// <remarks>
/// Its room is counted in items: a <c>FixedList32&lt;Vector2&gt;</c> holds 32 points. Used as a list is
/// (<c>Points = [new(0, 0), new(1, 0)]</c>, <c>Add</c>, an index, <c>foreach</c>). Past its count it reads as
/// zero, and an item taken out leaves zero behind, so a scene never keeps what it no longer holds.
/// </remarks>
/// <typeparam name="T">What it holds: plain data.</typeparam>
[StructLayout(LayoutKind.Sequential)]
[CollectionBuilder(typeof(FixedList32), nameof(FixedList32.Create))]
public struct FixedList32<T>
    where T : unmanaged
{
    /// <summary>How many it has room for.</summary>
    public const int Capacity = 32;

    private int _count;
    private Items _items;

    /// <summary>How many it holds.</summary>
    public readonly int Count => _count;

    /// <summary>Whether it holds none.</summary>
    public readonly bool IsEmpty => _count == 0;

    /// <summary>Whether it has no room for another.</summary>
    public readonly bool IsFull => _count == Capacity;

    /// <summary>The item at <paramref name="index"/>, which is one it holds.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It holds no item there.</exception>
    [UnscopedRef]
    public ref T this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _count);
            return ref _items[index];
        }
    }

    /// <summary>Where its count is: for the field table the generator measures, not for code.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [UnscopedRef]
    public ref int CountSlot => ref _count;

    /// <summary>The item at <paramref name="index"/> of its room, held or not: for the field table the generator measures, not for code.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [UnscopedRef]
    public ref T Slot(int index) => ref _items[index];

    /// <summary>The items it holds.</summary>
    [UnscopedRef]
    public Span<T> AsSpan() => ((Span<T>)_items)[.._count];

    /// <summary>The items it holds, to read.</summary>
    [UnscopedRef]
    public readonly ReadOnlySpan<T> AsReadOnlySpan() => ((ReadOnlySpan<T>)_items)[.._count];

    /// <summary>Goes through the items it holds, each by reference.</summary>
    [UnscopedRef]
    public Span<T>.Enumerator GetEnumerator() => AsSpan().GetEnumerator();

    /// <summary>Puts <paramref name="item"/> after the last it holds.</summary>
    /// <exception cref="InvalidOperationException">It is full.</exception>
    public void Add(in T item)
    {
        if (!TryAdd(item))
        {
            throw new InvalidOperationException($"The list is full: it has room for {Capacity}.");
        }
    }

    /// <summary>Puts <paramref name="item"/> after the last it holds, where there is room.</summary>
    /// <returns>Whether there was room.</returns>
    public bool TryAdd(in T item) => FixedLists.TryAdd<T>(_items, ref _count, item);

    /// <summary>Puts <paramref name="item"/> at <paramref name="index"/>, those after it moving up one.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is past the items it holds.</exception>
    /// <exception cref="InvalidOperationException">It is full.</exception>
    public void Insert(int index, in T item) => FixedLists.Insert<T>(_items, ref _count, index, item);

    /// <summary>Takes out the item at <paramref name="index"/>, those after it moving down one, and zero left where the last was.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It holds no item there.</exception>
    public void RemoveAt(int index) => FixedLists.RemoveAt<T>(_items, ref _count, index);

    /// <summary>Takes out every item, zero left where they were.</summary>
    public void Clear() => FixedLists.Clear<T>(_items, ref _count);

    [InlineArray(Capacity)]
    private struct Items
    {
        private T _first;
    }
}

/// <summary>Makes a <see cref="FixedList32{T}"/> from a collection expression.</summary>
public static class FixedList32
{
    /// <summary>A list holding <paramref name="items"/>.</summary>
    /// <exception cref="ArgumentException">There are more than it has room for.</exception>
    public static FixedList32<T> Create<T>(ReadOnlySpan<T> items)
        where T : unmanaged
    {
        if (items.Length > FixedList32<T>.Capacity)
        {
            throw new ArgumentException($"{items.Length} items are more than a FixedList32 has room for.", nameof(items));
        }

        var list = default(FixedList32<T>);
        foreach (T item in items)
        {
            list.Add(item);
        }

        return list;
    }
}

/// <summary>
/// A list of up to 64 <typeparamref name="T"/> a component holds in itself, as plain data: its room fixed,
/// its items as many as it holds. The Inspector shows it as a list with its size; a scene writes its items.
/// </summary>
/// <remarks>
/// Its room is counted in items: a <c>FixedList64&lt;Vector2&gt;</c> holds 64 points. Used as a list is
/// (<c>Points = [new(0, 0), new(1, 0)]</c>, <c>Add</c>, an index, <c>foreach</c>). Past its count it reads as
/// zero, and an item taken out leaves zero behind, so a scene never keeps what it no longer holds.
/// </remarks>
/// <typeparam name="T">What it holds: plain data.</typeparam>
[StructLayout(LayoutKind.Sequential)]
[CollectionBuilder(typeof(FixedList64), nameof(FixedList64.Create))]
public struct FixedList64<T>
    where T : unmanaged
{
    /// <summary>How many it has room for.</summary>
    public const int Capacity = 64;

    private int _count;
    private Items _items;

    /// <summary>How many it holds.</summary>
    public readonly int Count => _count;

    /// <summary>Whether it holds none.</summary>
    public readonly bool IsEmpty => _count == 0;

    /// <summary>Whether it has no room for another.</summary>
    public readonly bool IsFull => _count == Capacity;

    /// <summary>The item at <paramref name="index"/>, which is one it holds.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It holds no item there.</exception>
    [UnscopedRef]
    public ref T this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _count);
            return ref _items[index];
        }
    }

    /// <summary>Where its count is: for the field table the generator measures, not for code.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [UnscopedRef]
    public ref int CountSlot => ref _count;

    /// <summary>The item at <paramref name="index"/> of its room, held or not: for the field table the generator measures, not for code.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [UnscopedRef]
    public ref T Slot(int index) => ref _items[index];

    /// <summary>The items it holds.</summary>
    [UnscopedRef]
    public Span<T> AsSpan() => ((Span<T>)_items)[.._count];

    /// <summary>The items it holds, to read.</summary>
    [UnscopedRef]
    public readonly ReadOnlySpan<T> AsReadOnlySpan() => ((ReadOnlySpan<T>)_items)[.._count];

    /// <summary>Goes through the items it holds, each by reference.</summary>
    [UnscopedRef]
    public Span<T>.Enumerator GetEnumerator() => AsSpan().GetEnumerator();

    /// <summary>Puts <paramref name="item"/> after the last it holds.</summary>
    /// <exception cref="InvalidOperationException">It is full.</exception>
    public void Add(in T item)
    {
        if (!TryAdd(item))
        {
            throw new InvalidOperationException($"The list is full: it has room for {Capacity}.");
        }
    }

    /// <summary>Puts <paramref name="item"/> after the last it holds, where there is room.</summary>
    /// <returns>Whether there was room.</returns>
    public bool TryAdd(in T item) => FixedLists.TryAdd<T>(_items, ref _count, item);

    /// <summary>Puts <paramref name="item"/> at <paramref name="index"/>, those after it moving up one.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is past the items it holds.</exception>
    /// <exception cref="InvalidOperationException">It is full.</exception>
    public void Insert(int index, in T item) => FixedLists.Insert<T>(_items, ref _count, index, item);

    /// <summary>Takes out the item at <paramref name="index"/>, those after it moving down one, and zero left where the last was.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It holds no item there.</exception>
    public void RemoveAt(int index) => FixedLists.RemoveAt<T>(_items, ref _count, index);

    /// <summary>Takes out every item, zero left where they were.</summary>
    public void Clear() => FixedLists.Clear<T>(_items, ref _count);

    [InlineArray(Capacity)]
    private struct Items
    {
        private T _first;
    }
}

/// <summary>Makes a <see cref="FixedList64{T}"/> from a collection expression.</summary>
public static class FixedList64
{
    /// <summary>A list holding <paramref name="items"/>.</summary>
    /// <exception cref="ArgumentException">There are more than it has room for.</exception>
    public static FixedList64<T> Create<T>(ReadOnlySpan<T> items)
        where T : unmanaged
    {
        if (items.Length > FixedList64<T>.Capacity)
        {
            throw new ArgumentException($"{items.Length} items are more than a FixedList64 has room for.", nameof(items));
        }

        var list = default(FixedList64<T>);
        foreach (T item in items)
        {
            list.Add(item);
        }

        return list;
    }
}

/// <summary>
/// A list of up to 128 <typeparamref name="T"/> a component holds in itself, as plain data: its room fixed,
/// its items as many as it holds. The Inspector shows it as a list with its size; a scene writes its items.
/// </summary>
/// <remarks>
/// Its room is counted in items: a <c>FixedList128&lt;Vector2&gt;</c> holds 128 points. Used as a list is
/// (<c>Points = [new(0, 0), new(1, 0)]</c>, <c>Add</c>, an index, <c>foreach</c>). Past its count it reads as
/// zero, and an item taken out leaves zero behind, so a scene never keeps what it no longer holds.
/// </remarks>
/// <typeparam name="T">What it holds: plain data.</typeparam>
[StructLayout(LayoutKind.Sequential)]
[CollectionBuilder(typeof(FixedList128), nameof(FixedList128.Create))]
public struct FixedList128<T>
    where T : unmanaged
{
    /// <summary>How many it has room for.</summary>
    public const int Capacity = 128;

    private int _count;
    private Items _items;

    /// <summary>How many it holds.</summary>
    public readonly int Count => _count;

    /// <summary>Whether it holds none.</summary>
    public readonly bool IsEmpty => _count == 0;

    /// <summary>Whether it has no room for another.</summary>
    public readonly bool IsFull => _count == Capacity;

    /// <summary>The item at <paramref name="index"/>, which is one it holds.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It holds no item there.</exception>
    [UnscopedRef]
    public ref T this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _count);
            return ref _items[index];
        }
    }

    /// <summary>Where its count is: for the field table the generator measures, not for code.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [UnscopedRef]
    public ref int CountSlot => ref _count;

    /// <summary>The item at <paramref name="index"/> of its room, held or not: for the field table the generator measures, not for code.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [UnscopedRef]
    public ref T Slot(int index) => ref _items[index];

    /// <summary>The items it holds.</summary>
    [UnscopedRef]
    public Span<T> AsSpan() => ((Span<T>)_items)[.._count];

    /// <summary>The items it holds, to read.</summary>
    [UnscopedRef]
    public readonly ReadOnlySpan<T> AsReadOnlySpan() => ((ReadOnlySpan<T>)_items)[.._count];

    /// <summary>Goes through the items it holds, each by reference.</summary>
    [UnscopedRef]
    public Span<T>.Enumerator GetEnumerator() => AsSpan().GetEnumerator();

    /// <summary>Puts <paramref name="item"/> after the last it holds.</summary>
    /// <exception cref="InvalidOperationException">It is full.</exception>
    public void Add(in T item)
    {
        if (!TryAdd(item))
        {
            throw new InvalidOperationException($"The list is full: it has room for {Capacity}.");
        }
    }

    /// <summary>Puts <paramref name="item"/> after the last it holds, where there is room.</summary>
    /// <returns>Whether there was room.</returns>
    public bool TryAdd(in T item) => FixedLists.TryAdd<T>(_items, ref _count, item);

    /// <summary>Puts <paramref name="item"/> at <paramref name="index"/>, those after it moving up one.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is past the items it holds.</exception>
    /// <exception cref="InvalidOperationException">It is full.</exception>
    public void Insert(int index, in T item) => FixedLists.Insert<T>(_items, ref _count, index, item);

    /// <summary>Takes out the item at <paramref name="index"/>, those after it moving down one, and zero left where the last was.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It holds no item there.</exception>
    public void RemoveAt(int index) => FixedLists.RemoveAt<T>(_items, ref _count, index);

    /// <summary>Takes out every item, zero left where they were.</summary>
    public void Clear() => FixedLists.Clear<T>(_items, ref _count);

    [InlineArray(Capacity)]
    private struct Items
    {
        private T _first;
    }
}

/// <summary>Makes a <see cref="FixedList128{T}"/> from a collection expression.</summary>
public static class FixedList128
{
    /// <summary>A list holding <paramref name="items"/>.</summary>
    /// <exception cref="ArgumentException">There are more than it has room for.</exception>
    public static FixedList128<T> Create<T>(ReadOnlySpan<T> items)
        where T : unmanaged
    {
        if (items.Length > FixedList128<T>.Capacity)
        {
            throw new ArgumentException($"{items.Length} items are more than a FixedList128 has room for.", nameof(items));
        }

        var list = default(FixedList128<T>);
        foreach (T item in items)
        {
            list.Add(item);
        }

        return list;
    }
}

/// <summary>What every size of fixed list does, over its room and its count.</summary>
internal static class FixedLists
{
    internal static bool TryAdd<T>(Span<T> room, ref int count, in T item)
    {
        if (count == room.Length)
        {
            return false;
        }

        room[count++] = item;
        return true;
    }

    internal static void Insert<T>(Span<T> room, ref int count, int index, in T item)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, count);
        if (count == room.Length)
        {
            throw new InvalidOperationException($"The list is full: it has room for {room.Length}.");
        }

        room[index..count].CopyTo(room[(index + 1)..]);
        room[index] = item;
        count++;
    }

    internal static void RemoveAt<T>(Span<T> room, ref int count, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, count);
        room[(index + 1)..count].CopyTo(room[index..]);
        room[--count] = default!;
    }

    internal static void Clear<T>(Span<T> room, ref int count)
    {
        room[..count].Clear();
        count = 0;
    }
}
