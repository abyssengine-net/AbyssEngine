using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Abyss.ApiReference.Tests;

/// <summary>
/// A doc comment's XML as the manual's Markdown: paragraphs, code, lists and tables, and every
/// <c>cref</c> a link to the page and the anchor the reference gives what it names, or its name as code
/// where the reference has no page for it.
/// </summary>
internal sealed partial class DocXml(Func<string, string?> link, Func<string, string> nameOf)
{
    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>What Markdown reads as markup in running text, escaped so it is read as itself.</summary>
    [GeneratedRegex(@"([\\`*_\[\]<>|#])")]
    private static partial Regex Markup();

    /// <summary>The Markdown of an element's content: blocks apart by a blank line, running text on one line each.</summary>
    public string Blocks(XElement? element)
    {
        if (element is null)
        {
            return string.Empty;
        }

        var blocks = new List<string>();
        var line = new StringBuilder();
        void Flush()
        {
            string text = line.ToString().Trim();
            if (text.Length > 0)
            {
                blocks.Add(text);
            }

            line.Clear();
        }

        foreach (XNode node in element.Nodes())
        {
            switch (node)
            {
                // An example inside remarks, as one may be written, is blocks of its own as a para is.
                case XElement { Name.LocalName: "para" or "example" } para:
                    Flush();
                    string inner = Blocks(para);
                    if (inner.Length > 0)
                    {
                        blocks.Add(inner);
                    }

                    break;
                case XElement { Name.LocalName: "code" } code:
                    Flush();
                    blocks.Add(CodeBlock(code.Value));
                    break;
                case XElement { Name.LocalName: "list" } list:
                    Flush();
                    blocks.Add(List(list));
                    break;
                case XElement { Name.LocalName: "br" }:
                    Flush();
                    break;
                default:
                    line.Append(Inline(node));
                    break;
            }
        }

        Flush();
        return string.Join("\n\n", blocks);
    }

    /// <summary>The Markdown of a run of text and the inline elements in it, its spaces collapsed.</summary>
    public string Inline(XNode node) => node switch
    {
        XText text => Markup().Replace(Spaces().Replace(text.Value, " "), @"\$1"),
        XElement element => element.Name.LocalName switch
        {
            "c" => Code(element.Value),
            "b" or "strong" => $"**{InlineOf(element).Trim()}**",
            "i" or "em" => $"*{InlineOf(element).Trim()}*",
            "paramref" or "typeparamref" => Code((string?)element.Attribute("name") ?? string.Empty),
            "see" or "seealso" => See(element),
            "para" => " " + InlineOf(element) + " ",
            _ => InlineOf(element),
        },
        _ => string.Empty,
    };

    private string InlineOf(XElement element) => string.Concat(element.Nodes().Select(Inline));

    private string See(XElement see)
    {
        if ((string?)see.Attribute("langword") is { } word)
        {
            return Code(word);
        }

        if ((string?)see.Attribute("href") is { } href)
        {
            string label = see.Value.Trim();
            return $"[{(label.Length > 0 ? Markup().Replace(label, @"\$1") : href)}]({href})";
        }

        if ((string?)see.Attribute("cref") is not { } cref)
        {
            return InlineOf(see);
        }

        string shown = see.Value.Trim();
        string text = shown.Length > 0 ? Markup().Replace(Spaces().Replace(shown, " "), @"\$1") : Code(nameOf(cref));
        return link(cref) is { } target ? $"[{text}]({target})" : text;
    }

    private string List(XElement list)
    {
        string type = (string?)list.Attribute("type") ?? "bullet";
        List<XElement> items = [.. list.Elements("item")];
        if (type == "table")
        {
            var table = new StringBuilder();
            XElement? header = list.Element("listheader");
            string headTerm = header is null ? "Name" : Cell(header.Element("term"));
            string headText = header is null ? "Description" : Cell(header.Element("description"));
            table.Append($"| {headTerm} | {headText} |\n| --- | --- |");
            foreach (XElement item in items)
            {
                table.Append($"\n| {Cell(item.Element("term"))} | {Cell(item.Element("description"))} |");
            }

            return table.ToString();
        }

        var lines = new List<string>();
        int number = 1;
        foreach (XElement item in items)
        {
            string term = item.Element("term") is { } t ? InlineOf(t).Trim() : string.Empty;
            string description = item.Element("description") is { } d ? InlineOf(d).Trim() : InlineOf(item).Trim();
            string text = term.Length > 0 ? $"**{term}**: {description}" : description;
            lines.Add(type == "number" ? $"{number++}. {text}" : $"- {text}");
        }

        return string.Join("\n", lines);
    }

    private string Cell(XElement? cell) => cell is null ? string.Empty : InlineOf(cell).Trim();

    /// <summary>Inline code, fenced by more backticks than it holds.</summary>
    public static string Code(string text)
    {
        string trimmed = Spaces().Replace(text, " ").Trim();
        int longest = 0;
        foreach (Match run in Regex.Matches(trimmed, "`+"))
        {
            longest = Math.Max(longest, run.Length);
        }

        string fence = new('`', longest + 1);
        return trimmed.StartsWith('`') || trimmed.EndsWith('`') ? $"{fence} {trimmed} {fence}" : $"{fence}{trimmed}{fence}";
    }

    /// <summary>A C# block, its lines kept and the indentation they share taken off.</summary>
    public static string CodeBlock(string code)
    {
        List<string> lines = [.. code.Replace("\r\n", "\n").Split('\n')];
        while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[0]))
        {
            lines.RemoveAt(0);
        }

        while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[^1]))
        {
            lines.RemoveAt(lines.Count - 1);
        }

        int indent = lines.Where(line => line.Trim().Length > 0).Select(line => line.Length - line.TrimStart().Length).DefaultIfEmpty(0).Min();
        return "```csharp\n" + string.Join("\n", lines.Select(line => line.Length >= indent ? line[indent..].TrimEnd() : line.Trim())) + "\n```";
    }
}
