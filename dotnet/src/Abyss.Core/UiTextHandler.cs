using System.Buffers;
using System.Runtime.CompilerServices;

namespace Abyss.Core;

/// <summary>
/// What <see cref="UiElement.SetText(ref UiTextHandler)"/> is given in place of a string: an
/// interpolated string's pieces, written into a buffer it borrows as the compiler hands them over.
/// </summary>
/// <remarks>
/// Written by the compiler, never by hand: <c>element.SetText($"Score: {score}")</c>. A value that
/// formats itself into a span - every number, a <see cref="DateTime"/>, a <see cref="Guid"/> - is
/// written straight into the buffer, in its format and the current culture, as a string's
/// interpolation writes it; anything else is written as its <c>ToString</c> says.
/// </remarks>
[InterpolatedStringHandler]
public ref struct UiTextHandler
{
    private char[] _buffer;
    private int _written;

    /// <summary>Borrows a buffer as big as the pieces are likely to need; called by the compiler.</summary>
    /// <param name="literalLength">How long the text written between the holes is.</param>
    /// <param name="formattedCount">How many holes there are.</param>
    public UiTextHandler(int literalLength, int formattedCount)
    {
        _buffer = ArrayPool<char>.Shared.Rent(Math.Max(literalLength + (formattedCount * 16), 32));
        _written = 0;
    }

    /// <summary>What has been written.</summary>
    internal readonly ReadOnlySpan<char> Written => _buffer.AsSpan(0, _written);

    /// <summary>Writes text between the holes.</summary>
    public void AppendLiteral(string value) => AppendFormatted(value.AsSpan());

    /// <summary>Writes text.</summary>
    public void AppendFormatted(scoped ReadOnlySpan<char> value)
    {
        Room(value.Length);
        value.CopyTo(_buffer.AsSpan(_written));
        _written += value.Length;
    }

    /// <summary>Writes text, padded to <paramref name="alignment"/> characters: on the left where it is positive.</summary>
    public void AppendFormatted(scoped ReadOnlySpan<char> value, int alignment = 0, string? format = null)
    {
        _ = format;
        int start = _written;
        AppendFormatted(value);
        Align(start, alignment);
    }

    /// <summary>Writes text.</summary>
    public void AppendFormatted(string? value) => AppendFormatted(value.AsSpan());

    /// <summary>Writes text, padded to <paramref name="alignment"/> characters: on the left where it is positive.</summary>
    public void AppendFormatted(string? value, int alignment = 0, string? format = null) => AppendFormatted(value.AsSpan(), alignment, format);

    /// <summary>Writes a value.</summary>
    public void AppendFormatted<T>(T value) => AppendFormatted(value, null);

    /// <summary>
    /// Writes a value in <paramref name="format"/>: <c>{seconds:F1}</c>. A number is read where it lies, never boxed,
    /// even unoptimized; anything else that formats into a span is asked as the runtime's handler asks.
    /// </summary>
    public void AppendFormatted<T>(T value, string? format)
    {
        if (typeof(T) == typeof(int))
        {
            Write(Unsafe.As<T, int>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(float))
        {
            Write(Unsafe.As<T, float>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(double))
        {
            Write(Unsafe.As<T, double>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(long))
        {
            Write(Unsafe.As<T, long>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(uint))
        {
            Write(Unsafe.As<T, uint>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(ulong))
        {
            Write(Unsafe.As<T, ulong>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(short))
        {
            Write(Unsafe.As<T, short>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(ushort))
        {
            Write(Unsafe.As<T, ushort>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(byte))
        {
            Write(Unsafe.As<T, byte>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(sbyte))
        {
            Write(Unsafe.As<T, sbyte>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(decimal))
        {
            Write(Unsafe.As<T, decimal>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(char))
        {
            Write(Unsafe.As<T, char>(ref value), format);
            return;
        }

        // As the runtime's own handler does: for a value type, the test and the call through the
        // interface are a constrained call once optimized for it, and nothing is boxed.
        if (value is ISpanFormattable)
        {
            int written;
            while (!((ISpanFormattable)value).TryFormat(_buffer.AsSpan(_written), out written, format, null))
            {
                Room(_buffer.Length - _written + 1);
            }

            _written += written;
            return;
        }

        string? text = value is IFormattable formattable ? formattable.ToString(format, null) : value?.ToString();
        AppendFormatted(text.AsSpan());
    }

    /// <summary>Writes a value padded to <paramref name="alignment"/> characters: on the left where it is positive.</summary>
    public void AppendFormatted<T>(T value, int alignment) => AppendFormatted(value, alignment, null);

    /// <summary>Writes a value in <paramref name="format"/>, padded to <paramref name="alignment"/> characters: on the left where it is positive.</summary>
    public void AppendFormatted<T>(T value, int alignment, string? format)
    {
        int start = _written;
        AppendFormatted(value, format);
        Align(start, alignment);
    }

    /// <summary>Writes a value that formats itself into a span, called on it as the value it is: nothing is boxed.</summary>
    private void Write<TValue>(TValue value, string? format)
        where TValue : ISpanFormattable
    {
        int written;
        while (!value.TryFormat(_buffer.AsSpan(_written), out written, format, null))
        {
            Room(_buffer.Length - _written + 1);
        }

        _written += written;
    }

    /// <summary>Gives the buffer back: once the text is given to the element.</summary>
    internal void Free()
    {
        char[] buffer = _buffer;
        this = default;
        if (buffer is not null)
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    /// <summary>Pads what was written from <paramref name="start"/> to as many characters as <paramref name="alignment"/> says, as <c>string.Format</c> does.</summary>
    private void Align(int start, int alignment)
    {
        int width = Math.Abs(alignment);
        int length = _written - start;
        if (length >= width)
        {
            return;
        }

        int padding = width - length;
        Room(padding);
        Span<char> buffer = _buffer.AsSpan();
        if (alignment > 0)
        {
            buffer.Slice(start, length).CopyTo(buffer[(start + padding)..]);
            buffer.Slice(start, padding).Fill(' ');
        }
        else
        {
            buffer.Slice(_written, padding).Fill(' ');
        }

        _written += padding;
    }

    /// <summary>Makes room for <paramref name="more"/> characters, borrowing a bigger buffer where there is not.</summary>
    private void Room(int more)
    {
        if (_written + more <= _buffer.Length)
        {
            return;
        }

        char[] bigger = ArrayPool<char>.Shared.Rent(Math.Max(_buffer.Length * 2, _written + more));
        _buffer.AsSpan(0, _written).CopyTo(bigger);
        ArrayPool<char>.Shared.Return(_buffer);
        _buffer = bigger;
    }
}
