using System.Text;

namespace Abyss.SourceGenerators;

/// <summary>A minimal indentation-tracking writer, so generated code is readable when inspected.</summary>
/// <remarks>
/// Generated code gets stepped through in a debugger and read in bug reports like any other code.
/// Emitting it unindented saves nothing and costs every future reader.
/// </remarks>
internal sealed class IndentedWriter
{
    private readonly StringBuilder _builder = new();
    private int _depth;

    internal void Line(string text)
    {
        _builder.Append(' ', _depth * 4).AppendLine(text);
    }

    internal void Blank() => _builder.AppendLine();

    internal void Open()
    {
        Line("{");
        _depth++;
    }

    internal void Close()
    {
        _depth--;
        Line("}");
    }

    /// <summary>Opens a collection expression, whose closing bracket is a statement.</summary>
    internal void OpenCollection()
    {
        Line("[");
        _depth++;
    }

    internal void CloseCollection()
    {
        _depth--;
        Line("];");
    }

    /// <summary>Indents a continuation line without opening a block.</summary>
    internal void Indent() => _depth++;

    internal void Outdent() => _depth--;

    public override string ToString() => _builder.ToString();
}
