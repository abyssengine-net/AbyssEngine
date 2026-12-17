using System.Text;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Abyss.Editor.ViewModels;

/// <summary>How a run of a README's text is set.</summary>
[Flags]
public enum ReadmeStyle
{
    /// <summary>Plain.</summary>
    None = 0,

    /// <summary>Bold.</summary>
    Strong = 1,

    /// <summary>Italic.</summary>
    Emphasis = 2,

    /// <summary>Code, in its own box.</summary>
    Code = 4,

    /// <summary>Struck through.</summary>
    Struck = 8,
}

/// <summary>How a table's column lines its cells up.</summary>
public enum ReadmeAlign
{
    /// <summary>At the left.</summary>
    Left,

    /// <summary>In the middle.</summary>
    Center,

    /// <summary>At the right.</summary>
    Right,
}

/// <summary>A run of a README's text in one style; a line break where it is <c>\n</c>.</summary>
/// <param name="Text">The text.</param>
/// <param name="Style">How it is set.</param>
/// <param name="Link">Where it links to, a web or mail address; null for none.</param>
public readonly record struct ReadmeRun(string Text, ReadmeStyle Style, Uri? Link);

/// <summary>A block of a README: text, code, a picture, a list, a quote, a table or a rule.</summary>
public abstract record ReadmeBlock;

/// <summary>A paragraph, or a heading.</summary>
/// <param name="Heading">The heading's level, 1 to 6; 0 for a paragraph.</param>
/// <param name="Runs">Its text.</param>
public sealed record ReadmeText(int Heading, IReadOnlyList<ReadmeRun> Runs) : ReadmeBlock;

/// <summary>A block of code, its lines as written.</summary>
public sealed record ReadmeCode(string Text) : ReadmeBlock;

/// <summary>A line across.</summary>
public sealed record ReadmeRule : ReadmeBlock;

/// <summary>A picture, on a line of its own.</summary>
/// <param name="Path">Its path in the package, as <see cref="ReadmeDocument.PathOf"/> reads the address it is linked by: <c>docs/grid.png</c>.</param>
/// <param name="Alt">What it shows, in words: said in its place where it cannot be shown.</param>
/// <param name="Link">Where clicking it goes, a web or mail address; null for none.</param>
public sealed record ReadmePicture(string Path, string Alt, Uri? Link) : ReadmeBlock;

/// <summary>A list.</summary>
/// <param name="Start">The first item's number; null for bullets.</param>
/// <param name="Items">Its items.</param>
public sealed record ReadmeList(int? Start, IReadOnlyList<ReadmeItem> Items) : ReadmeBlock;

/// <summary>An item of a list.</summary>
/// <param name="Checked">A task's box, ticked or not; null for an item with none.</param>
/// <param name="Blocks">What it says.</param>
public sealed record ReadmeItem(bool? Checked, IReadOnlyList<ReadmeBlock> Blocks);

/// <summary>A quote.</summary>
public sealed record ReadmeQuote(IReadOnlyList<ReadmeBlock> Blocks) : ReadmeBlock;

/// <summary>A table.</summary>
/// <param name="Columns">How each column lines its cells up.</param>
/// <param name="Rows">Its rows, the heading's first where <paramref name="Headed"/>; each a cell for each column.</param>
/// <param name="Headed">Whether its first row is a heading.</param>
public sealed record ReadmeTable(IReadOnlyList<ReadmeAlign> Columns, IReadOnlyList<IReadOnlyList<IReadOnlyList<ReadmeRun>>> Rows, bool Headed) : ReadmeBlock;

/// <summary>
/// A package's README, read as the website's store reads it, to be drawn: CommonMark with GitHub's tables,
/// strikethrough, task lists and links, and no HTML.
/// </summary>
/// <remarks>
/// As on the store's page, HTML is left out, a link goes only to a web or mail address, and a picture is one of the
/// package's own, by its path (<c>docs/grid.png</c>): one from anywhere else could be a tracking pixel.
/// </remarks>
public sealed class ReadmeDocument
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseEmphasisExtras(Markdig.Extensions.EmphasisExtras.EmphasisExtraOptions.Strikethrough)
        .UseTaskLists()
        .UseAutoLinks()
        .Build();

    private ReadmeDocument(IReadOnlyList<ReadmeBlock> blocks)
    {
        Blocks = blocks;
    }

    /// <summary>Its blocks, in order.</summary>
    public IReadOnlyList<ReadmeBlock> Blocks { get; }

    /// <summary>The paths of the pictures it shows, each once, in order.</summary>
    public IReadOnlyList<string> Pictures => [.. Each(Blocks).OfType<ReadmePicture>().Select(picture => picture.Path).Distinct(StringComparer.Ordinal)];

    /// <summary>Reads <paramref name="markdown"/>.</summary>
    public static ReadmeDocument Read(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        return new ReadmeDocument(BlocksOf(Markdown.Parse(markdown, Pipeline)));
    }

    /// <summary>
    /// The path in the package a picture's address names, as the store reads it: its query and fragment left out,
    /// unescaped, and without a leading <c>./</c> or <c>/</c>, so <c>./docs/my%20grid.png?raw=1</c> is
    /// <c>docs/my grid.png</c>.
    /// </summary>
    public static string PathOf(string address)
    {
        ArgumentNullException.ThrowIfNull(address);
        string path = address.Split('?', '#')[0];
        try
        {
            path = Uri.UnescapeDataString(path);
        }
        catch (UriFormatException)
        {
            return string.Empty;
        }

        while (path.StartsWith("./", StringComparison.Ordinal) || path.StartsWith('/'))
        {
            path = path.StartsWith('/') ? path[1..] : path[2..];
        }

        return path;
    }

    private static IEnumerable<ReadmeBlock> Each(IEnumerable<ReadmeBlock> blocks)
    {
        foreach (ReadmeBlock block in blocks)
        {
            yield return block;
            IEnumerable<ReadmeBlock> inner = block switch
            {
                ReadmeQuote quote => Each(quote.Blocks),
                ReadmeList list => list.Items.SelectMany(item => Each(item.Blocks)),
                _ => [],
            };
            foreach (ReadmeBlock each in inner)
            {
                yield return each;
            }
        }
    }

    private static List<ReadmeBlock> BlocksOf(ContainerBlock container)
    {
        List<ReadmeBlock> blocks = [];
        foreach (Block block in container)
        {
            switch (block)
            {
                case HeadingBlock heading:
                    blocks.AddRange(TextOf(heading.Level, heading.Inline));
                    break;
                case ParagraphBlock paragraph:
                    blocks.AddRange(TextOf(0, paragraph.Inline));
                    break;
                case CodeBlock code:
                    blocks.Add(new ReadmeCode(code.Lines.ToString().TrimEnd('\n', '\r')));
                    break;
                case ThematicBreakBlock:
                    blocks.Add(new ReadmeRule());
                    break;
                case QuoteBlock quote:
                    blocks.Add(new ReadmeQuote(BlocksOf(quote)));
                    break;
                case ListBlock list:
                    blocks.Add(ListOf(list));
                    break;
                case Table table:
                    blocks.Add(TableOf(table));
                    break;
                case ContainerBlock other:
                    blocks.AddRange(BlocksOf(other));
                    break;
            }
        }

        return blocks;
    }

    private static ReadmeList ListOf(ListBlock list)
    {
        int? start = list.IsOrdered ? int.TryParse(list.OrderedStart, out int first) ? first : 1 : null;
        List<ReadmeItem> items = [];
        foreach (Block block in list)
        {
            if (block is not ListItemBlock item)
            {
                continue;
            }

            // A task's box is the first inline of its first paragraph (Markdig's TaskListInlineParser).
            bool? ticked = item.FirstOrDefault() is ParagraphBlock { Inline.FirstChild: TaskList task } ? task.Checked : null;
            items.Add(new ReadmeItem(ticked, BlocksOf(item)));
        }

        return new ReadmeList(start, items);
    }

    private static ReadmeTable TableOf(Table table)
    {
        List<List<IReadOnlyList<ReadmeRun>>> rows = [];
        bool headed = false;
        int columns = table.ColumnDefinitions.Count;
        foreach (Block block in table)
        {
            if (block is not TableRow row)
            {
                continue;
            }

            headed |= rows.Count == 0 && row.IsHeader;
            List<IReadOnlyList<ReadmeRun>> cells = [];
            foreach (Block cell in row)
            {
                List<ReadmeRun> runs = [];
                if (cell is TableCell each)
                {
                    foreach (Block inside in each)
                    {
                        if (inside is LeafBlock { Inline: { } inline })
                        {
                            AddRuns(runs, inline, ReadmeStyle.None, null, pictures: null);
                        }
                    }
                }

                cells.Add(runs);
            }

            columns = Math.Max(columns, cells.Count);
            rows.Add(cells);
        }

        // A row of fewer cells than the table has columns is filled out, as GitHub draws it.
        foreach (List<IReadOnlyList<ReadmeRun>> row in rows)
        {
            while (row.Count < columns)
            {
                row.Add([]);
            }
        }

        ReadmeAlign[] aligns = [.. Enumerable.Range(0, columns).Select(column => column < table.ColumnDefinitions.Count
            ? table.ColumnDefinitions[column].Alignment switch
            {
                TableColumnAlign.Center => ReadmeAlign.Center,
                TableColumnAlign.Right => ReadmeAlign.Right,
                _ => ReadmeAlign.Left,
            }
            : ReadmeAlign.Left)];
        return new ReadmeTable(aligns, [.. rows], headed);
    }

    // A paragraph's pictures each stand on a line of their own, the text between them in paragraphs of its own: a
    // README's pictures are nearly always alone on their lines, and text cannot run around a picture here.
    private static IEnumerable<ReadmeBlock> TextOf(int heading, ContainerInline? inline)
    {
        if (inline is null)
        {
            yield break;
        }

        List<ReadmeBlock> pictures = [];
        List<ReadmeRun> runs = [];
        AddRuns(runs, inline, ReadmeStyle.None, null, pictures);
        if (pictures.Count == 0)
        {
            if (Trimmed(runs) is { Count: > 0 } text)
            {
                yield return new ReadmeText(heading, text);
            }

            yield break;
        }

        // The runs hold a marker where each picture was: split there.
        List<ReadmeRun> part = [];
        int next = 0;
        foreach (ReadmeRun run in runs)
        {
            if (run.Text == PictureMark && run.Style == ReadmeStyle.None && run.Link is null)
            {
                if (Trimmed(part) is { Count: > 0 } before)
                {
                    yield return new ReadmeText(heading, before);
                }

                part = [];
                yield return pictures[next++];
            }
            else
            {
                part.Add(run);
            }
        }

        if (Trimmed(part) is { Count: > 0 } after)
        {
            yield return new ReadmeText(heading, after);
        }
    }

    // Stands in a paragraph's runs where a picture was, until the paragraph is split there: a character no README's
    // text has, as Markdig reads NUL as U+FFFD (CommonMark 0.31.2, section 2.3, "Insecure characters").
    private const string PictureMark = "\0";

    private static void AddRuns(List<ReadmeRun> runs, ContainerInline container, ReadmeStyle style, Uri? link, List<ReadmeBlock>? pictures)
    {
        for (Inline? inline = container.FirstChild; inline is not null; inline = inline.NextSibling)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    Add(runs, literal.Content.ToString(), style, link);
                    break;
                case HtmlEntityInline entity:
                    Add(runs, entity.Transcoded.ToString(), style, link);
                    break;
                case CodeInline code:
                    Add(runs, code.Content, style | ReadmeStyle.Code, link);
                    break;
                case LineBreakInline lineBreak:
                    Add(runs, lineBreak.IsHard ? "\n" : " ", style, link);
                    break;
                case AutolinkInline autolink:
                    Add(runs, autolink.Url, style, LinkOf(autolink.IsEmail ? "mailto:" + autolink.Url : autolink.Url) ?? link);
                    break;
                case LinkInline { IsImage: true } image:
                    string alt = AltOf(image);
                    if (pictures is null)
                    {
                        // In a table's cell, which has no room for a picture: what it shows, in words.
                        Add(runs, alt.Length > 0 ? $"[{alt}]" : string.Empty, style, link);
                    }
                    else
                    {
                        pictures.Add(new ReadmePicture(PathOf(image.Url ?? string.Empty), alt, link));
                        runs.Add(new ReadmeRun(PictureMark, ReadmeStyle.None, null));
                    }

                    break;
                case LinkInline anchor:
                    AddRuns(runs, anchor, style, LinkOf(anchor.Url) ?? link, pictures);
                    break;
                case EmphasisInline emphasis:
                    ReadmeStyle more = emphasis.DelimiterChar == '~' ? ReadmeStyle.Struck
                        : emphasis.DelimiterCount >= 2 ? ReadmeStyle.Strong
                        : ReadmeStyle.Emphasis;
                    AddRuns(runs, emphasis, style | more, link, pictures);
                    break;
                case TaskList:
                    // Said by the item's box.
                    break;
                case HtmlInline:
                    // Left out, as the store leaves it.
                    break;
                case ContainerInline other:
                    AddRuns(runs, other, style, link, pictures);
                    break;
            }
        }
    }

    // Runs of one style and link are joined, so a line is drawn in as few pieces as it can be.
    private static void Add(List<ReadmeRun> runs, string text, ReadmeStyle style, Uri? link)
    {
        if (text.Length == 0)
        {
            return;
        }

        if (runs.Count > 0 && runs[^1] is { } last && last.Style == style && last.Link == link && last.Text != PictureMark && text != "\n" && last.Text != "\n")
        {
            runs[^1] = last with { Text = last.Text + text };
        }
        else
        {
            runs.Add(new ReadmeRun(text, style, link));
        }
    }

    private static string AltOf(ContainerInline image)
    {
        var alt = new StringBuilder();
        for (Inline? inline = image.FirstChild; inline is not null; inline = inline.NextSibling)
        {
            alt.Append(inline switch
            {
                LiteralInline literal => literal.Content.ToString(),
                CodeInline code => code.Content,
                ContainerInline inner => AltOf(inner),
                _ => string.Empty,
            });
        }

        return alt.ToString();
    }

    // Only a web or mail address is a link, as on the store's page: a path into the package is not one it shows.
    private static Uri? LinkOf(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) && uri.Scheme is "http" or "https" or "mailto" ? uri : null;

    // A paragraph's runs without the spaces at its ends, which a picture split off leaves.
    private static List<ReadmeRun> Trimmed(List<ReadmeRun> runs)
    {
        List<ReadmeRun> trimmed = [.. runs];
        while (trimmed.Count > 0 && trimmed[0].Text.TrimStart() is var start && start.Length == 0)
        {
            trimmed.RemoveAt(0);
        }

        while (trimmed.Count > 0 && trimmed[^1].Text.TrimEnd() is var end && end.Length == 0)
        {
            trimmed.RemoveAt(trimmed.Count - 1);
        }

        if (trimmed.Count > 0)
        {
            trimmed[0] = trimmed[0] with { Text = trimmed[0].Text.TrimStart() };
            trimmed[^1] = trimmed[^1] with { Text = trimmed[^1].Text.TrimEnd() };
        }

        return trimmed;
    }
}
