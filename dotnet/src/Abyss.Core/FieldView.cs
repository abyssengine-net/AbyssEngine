namespace Abyss.Core;

/// <summary>
/// One field of every row in a chunk, reached at the offset the engine reported, to read and write.
/// </summary>
/// <remarks>
/// <para>
/// A <c>ref struct</c>, as <see cref="Chunk"/> is: its pointer is valid only until the next resolve or
/// structural change. <see cref="Chunk.GetFieldView{T}"/> gives one only for a column asked for with
/// <c>Write()</c>; a column read is viewed through <see cref="ReadOnlyFieldView{T}"/>.
/// </para>
/// <para>
/// <b>Strided:</b> a column holds whole components back to back, so one field's values are
/// <c>Stride</c> bytes apart and cannot be a <c>Span&lt;T&gt;</c>. For components C# declares,
/// <see cref="Chunk.GetSpan{T}"/> is the right call.
/// </para>
/// <para>
/// An array field (<c>[f32; 3]</c>) is addressed as <c>view[row, element]</c>; a scalar as
/// <c>view[row]</c>.
/// </para>
/// </remarks>
/// <typeparam name="T">The field's element type.</typeparam>
public readonly unsafe ref struct FieldView<T>
    where T : unmanaged
{
    private readonly byte* _base;
    private readonly int _rows;
    private readonly int _stride;
    private readonly int _elements;

    internal FieldView(byte* origin, int rows, int stride, int elements)
    {
        _base = origin;
        _rows = rows;
        _stride = stride;
        _elements = elements;
    }

    /// <summary>Number of rows, matching the chunk's entity count.</summary>
    public int Length => _rows;

    /// <summary>Values per row: 1 for a scalar field, N for an array field.</summary>
    public int Elements => _elements;

    /// <summary>Bytes between one row's value and the next. One whole component.</summary>
    public int Stride => _stride;

    /// <summary>The field's value in one row, for a scalar field.</summary>
    public ref T this[int row] => ref *FieldRows.Scalar<T>(_base, row, _rows, _stride, _elements);

    /// <summary>One element of the field's value in one row.</summary>
    public ref T this[int row, int element] => ref *FieldRows.Element<T>(_base, row, element, _rows, _stride, _elements);

    /// <summary>
    /// Copies one row's values into <paramref name="destination"/>.
    /// </summary>
    /// <remarks>
    /// For array fields, where the values within a row <i>are</i> contiguous even though rows are
    /// not - so a whole vector comes out in one copy rather than element by element.
    /// </remarks>
    public void CopyRowTo(int row, Span<T> destination)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, _elements);
        new ReadOnlySpan<T>(FieldRows.Row<T>(_base, row, _rows, _stride), _elements).CopyTo(destination);
    }

    /// <summary>Copies <paramref name="source"/> into one row's values.</summary>
    public void CopyRowFrom(int row, ReadOnlySpan<T> source)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(source.Length, _elements);
        source[.._elements].CopyTo(new Span<T>(FieldRows.Row<T>(_base, row, _rows, _stride), _elements));
    }
}

/// <summary>
/// One field of every row in a chunk, reached at the offset the engine reported, to read.
/// </summary>
/// <remarks>
/// What <see cref="Chunk.GetReadOnlyFieldView{T}"/> gives for any column, read or written: as
/// <see cref="FieldView{T}"/>, but its values are <c>ref readonly</c>, so the compiler refuses a
/// write through it.
/// </remarks>
/// <typeparam name="T">The field's element type.</typeparam>
public readonly unsafe ref struct ReadOnlyFieldView<T>
    where T : unmanaged
{
    private readonly byte* _base;
    private readonly int _rows;
    private readonly int _stride;
    private readonly int _elements;

    internal ReadOnlyFieldView(byte* origin, int rows, int stride, int elements)
    {
        _base = origin;
        _rows = rows;
        _stride = stride;
        _elements = elements;
    }

    /// <summary>Number of rows, matching the chunk's entity count.</summary>
    public int Length => _rows;

    /// <summary>Values per row: 1 for a scalar field, N for an array field.</summary>
    public int Elements => _elements;

    /// <summary>Bytes between one row's value and the next. One whole component.</summary>
    public int Stride => _stride;

    /// <summary>The field's value in one row, for a scalar field.</summary>
    public ref readonly T this[int row] => ref *FieldRows.Scalar<T>(_base, row, _rows, _stride, _elements);

    /// <summary>One element of the field's value in one row.</summary>
    public ref readonly T this[int row, int element] => ref *FieldRows.Element<T>(_base, row, element, _rows, _stride, _elements);

    /// <summary>Copies one row's values into <paramref name="destination"/>, a whole array field in one copy.</summary>
    public void CopyRowTo(int row, Span<T> destination)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, _elements);
        new ReadOnlySpan<T>(FieldRows.Row<T>(_base, row, _rows, _stride), _elements).CopyTo(destination);
    }
}

/// <summary>Where a field's values are in a column, checked against its rows: what both field views index by.</summary>
internal static unsafe class FieldRows
{
    /// <summary>A scalar field's value in one row.</summary>
    /// <exception cref="InvalidOperationException">The field holds more than one value per row.</exception>
    public static T* Scalar<T>(byte* origin, int row, int rows, int stride, int elements)
        where T : unmanaged
    {
        if (elements != 1)
        {
            throw new InvalidOperationException(
                $"This field holds {elements} values per row; index it as [row, element].");
        }

        return Element<T>(origin, row, 0, rows, stride, elements);
    }

    /// <summary>One element of the field's value in one row.</summary>
    public static T* Element<T>(byte* origin, int row, int element, int rows, int stride, int elements)
        where T : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(element);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)element, (uint)elements);
        return Row<T>(origin, row, rows, stride) + element;
    }

    /// <summary>The address of a row's first element.</summary>
    public static T* Row<T>(byte* origin, int row, int rows, int stride)
        where T : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)row, (uint)rows);
        return (T*)(origin + ((nint)row * stride));
    }
}
