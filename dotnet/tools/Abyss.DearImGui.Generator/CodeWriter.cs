using System.Text;

namespace Abyss.DearImGui.Generator;

/// <summary>Text written a line at a time with the indentation of the blocks it is in, lines ending in <c>\n</c>.</summary>
internal sealed class CodeWriter
{
    private readonly StringBuilder _text = new();
    private int _depth;

    /// <summary>Writes <paramref name="line"/> at the current indentation, or an empty line.</summary>
    public void Line(string line = "")
    {
        if (line.Length > 0)
        {
            _text.Append(' ', _depth * 4).Append(line);
        }

        _text.Append('\n');
    }

    /// <summary>Writes <paramref name="line"/> with no indentation, as a preprocessor line is.</summary>
    public void Raw(string line) => _text.Append(line).Append('\n');

    /// <summary>Writes <paramref name="header"/> and opens a block under it.</summary>
    public void Open(string header)
    {
        Line(header);
        Line("{");
        _depth++;
    }

    /// <summary>Closes the innermost block.</summary>
    public void Close()
    {
        _depth--;
        Line("}");
    }

    /// <inheritdoc/>
    public override string ToString() => _text.ToString();
}
