using System.Runtime.CompilerServices;

namespace Abyss.Core;

/// <summary>
/// What <see cref="Log.Info(ref LogTextHandler)"/> and its neighbors are given in place of a string:
/// an interpolated string's pieces, written into a buffer it borrows as the compiler hands them over,
/// so a message makes no garbage.
/// </summary>
/// <remarks>
/// Written by the compiler, never by hand: <c>Log.Info($"Score: {score}")</c>. A value that formats
/// itself into a span - every number, a <see cref="DateTime"/>, a <see cref="Guid"/> - is written
/// straight into the buffer, in its format and the current culture, as a string's interpolation
/// writes it; anything else is written as its <c>ToString</c> says.
/// </remarks>
[InterpolatedStringHandler]
public ref struct LogTextHandler
{
    private PooledText _text;

    /// <summary>Borrows a buffer as big as the pieces are likely to need; called by the compiler.</summary>
    /// <param name="literalLength">How long the text written between the holes is.</param>
    /// <param name="formattedCount">How many holes there are.</param>
    public LogTextHandler(int literalLength, int formattedCount) => _text = new PooledText(literalLength, formattedCount);

    /// <summary>What has been written.</summary>
    internal readonly ReadOnlySpan<char> Written => _text.Written;

    /// <summary>Writes text between the holes.</summary>
    public void AppendLiteral(string value) => _text.AppendLiteral(value);

    /// <summary>Writes text.</summary>
    public void AppendFormatted(scoped ReadOnlySpan<char> value) => _text.AppendFormatted(value);

    /// <summary>Writes text, padded to <paramref name="alignment"/> characters: on the left where it is positive.</summary>
    public void AppendFormatted(scoped ReadOnlySpan<char> value, int alignment = 0, string? format = null) => _text.AppendFormatted(value, alignment, format);

    /// <summary>Writes text.</summary>
    public void AppendFormatted(string? value) => _text.AppendFormatted(value.AsSpan());

    /// <summary>Writes text, padded to <paramref name="alignment"/> characters: on the left where it is positive.</summary>
    public void AppendFormatted(string? value, int alignment = 0, string? format = null) => _text.AppendFormatted(value.AsSpan(), alignment, format);

    /// <summary>Writes a value.</summary>
    public void AppendFormatted<T>(T value) => _text.AppendFormatted(value, null);

    /// <summary>
    /// Writes a value in <paramref name="format"/>: <c>{seconds:F1}</c>. A number is read where it lies, never boxed,
    /// even unoptimized; anything else that formats into a span is asked as the runtime's handler asks.
    /// </summary>
    public void AppendFormatted<T>(T value, string? format) => _text.AppendFormatted(value, format);

    /// <summary>Writes a value padded to <paramref name="alignment"/> characters: on the left where it is positive.</summary>
    public void AppendFormatted<T>(T value, int alignment) => _text.AppendFormatted(value, alignment, null);

    /// <summary>Writes a value in <paramref name="format"/>, padded to <paramref name="alignment"/> characters: on the left where it is positive.</summary>
    public void AppendFormatted<T>(T value, int alignment, string? format) => _text.AppendFormatted(value, alignment, format);

    /// <summary>Gives the buffer back: once the message is in the log.</summary>
    internal void Free() => _text.Free();
}
