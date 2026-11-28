namespace Abyss.Core;

/// <summary>
/// One field of every row in a chunk, reached at the offset the engine reported.
/// </summary>
/// <remarks>
/// <para>
/// A <c>ref struct</c>, as <see cref="Chunk"/> is: its pointer is valid only until the next resolve or
/// structural change.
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
    private readonly bool _writable;

    internal FieldView(byte* origin, int rows, int stride, int elements, bool writable)
    {
        _base = origin;
        _rows = rows;
        _stride = stride;
        _elements = elements;
        _writable = writable;
    }

    /// <summary>Number of rows, matching the chunk's entity count.</summary>
    public int Length => _rows;

    /// <summary>Values per row: 1 for a scalar field, N for an array field.</summary>
    public int Elements => _elements;

    /// <summary>Bytes between one row's value and the next. One whole component.</summary>
    public int Stride => _stride;

    /// <summary>Whether writes are permitted, following the column's declared access.</summary>
    public bool IsWritable => _writable;

    /// <summary>The field's value in one row, for a scalar field.</summary>
    public ref T this[int row]
    {
        get
        {
            if (_elements != 1)
            {
                throw new InvalidOperationException(
                    $"This field holds {_elements} values per row; index it as [row, element].");
            }

            return ref this[row, 0];
        }
    }

    /// <summary>One element of the field's value in one row.</summary>
    public ref T this[int row, int element]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(row);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)row, (uint)_rows);
            ArgumentOutOfRangeException.ThrowIfNegative(element);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)element, (uint)_elements);

            return ref *(T*)(_base + ((nint)row * _stride) + (element * sizeof(T)));
        }
    }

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
        new ReadOnlySpan<T>(RowPointer(row), _elements).CopyTo(destination);
    }

    /// <summary>Copies <paramref name="source"/> into one row's values.</summary>
    /// <exception cref="InvalidOperationException">The column was declared read-only.</exception>
    public void CopyRowFrom(int row, ReadOnlySpan<T> source)
    {
        RequireWritable();
        ArgumentOutOfRangeException.ThrowIfLessThan(source.Length, _elements);
        source[.._elements].CopyTo(new Span<T>(RowPointer(row), _elements));
    }

    /// <summary>The address of a row's first element.</summary>
    private T* RowPointer(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)row, (uint)_rows);
        return (T*)(_base + ((nint)row * _stride));
    }

    private void RequireWritable()
    {
        if (!_writable)
        {
            throw new InvalidOperationException(
                "This column was declared read-only. Build the term with Write() to modify it.");
        }
    }
}
