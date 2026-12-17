using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

public sealed class ReadmeDocumentTests
{
    /// <summary>Headings, paragraphs and their styles are read as runs, a soft break a space and a hard one a line.</summary>
    [Fact]
    public void TextIsReadInRunsOfItsStyles()
    {
        ReadmeDocument readme = ReadmeDocument.Read("""
            # Acme Trees

            Grows **tall** trees, *quickly*, with `Grow()`
            and ~~no~~ care.\
            New line.

            Setext
            ------
            """);

        Assert.Equal(
            [
                new ReadmeText(1, [new ReadmeRun("Acme Trees", ReadmeStyle.None, null)]),
                new ReadmeText(0,
                [
                    new ReadmeRun("Grows ", ReadmeStyle.None, null),
                    new ReadmeRun("tall", ReadmeStyle.Strong, null),
                    new ReadmeRun(" trees, ", ReadmeStyle.None, null),
                    new ReadmeRun("quickly", ReadmeStyle.Emphasis, null),
                    new ReadmeRun(", with ", ReadmeStyle.None, null),
                    new ReadmeRun("Grow()", ReadmeStyle.Code, null),
                    new ReadmeRun(" and ", ReadmeStyle.None, null),
                    new ReadmeRun("no", ReadmeStyle.Struck, null),
                    new ReadmeRun(" care.", ReadmeStyle.None, null),
                    new ReadmeRun("\n", ReadmeStyle.None, null),
                    new ReadmeRun("New line.", ReadmeStyle.None, null),
                ]),
                new ReadmeText(2, [new ReadmeRun("Setext", ReadmeStyle.None, null)]),
            ],
            readme.Blocks,
            new BlockComparer());
    }

    /// <summary>
    /// As on the store's page, HTML is left out and only a web or mail address is a link: a path into the package, or
    /// any other scheme, is its text alone.
    /// </summary>
    [Fact]
    public void OnlyWebAndMailAddressesLinkAndHtmlIsLeftOut()
    {
        ReadmeDocument readme = ReadmeDocument.Read("""
            <div align="center">Banner</div>

            See [the guide](https://acme.example/guide), [docs](docs/guide.md), [run](javascript:alert(1)),
            <mail@acme.example>, www.acme.example and <b>bold</b> &amp; more.
            """);

        ReadmeText text = Assert.IsType<ReadmeText>(Assert.Single(readme.Blocks));
        Assert.Equal(
            [
                new ReadmeRun("See ", ReadmeStyle.None, null),
                new ReadmeRun("the guide", ReadmeStyle.None, new Uri("https://acme.example/guide")),
                new ReadmeRun(", docs, run, ", ReadmeStyle.None, null),
                new ReadmeRun("mail@acme.example", ReadmeStyle.None, new Uri("mailto:mail@acme.example")),
                new ReadmeRun(", ", ReadmeStyle.None, null),
                new ReadmeRun("www.acme.example", ReadmeStyle.None, new Uri("http://www.acme.example")),
                new ReadmeRun(" and bold & more.", ReadmeStyle.None, null),
            ],
            text.Runs);
    }

    /// <summary>
    /// A picture stands on a line of its own, the paragraph around it split there, named by its path in the package as
    /// the store reads the address; one in a link goes where the link does, and one in a table's cell is its words.
    /// </summary>
    [Fact]
    public void PicturesStandAloneByTheirPathsInThePackage()
    {
        ReadmeDocument readme = ReadmeDocument.Read("""
            Before ![The grid](./docs/my%20grid.png?raw=1) after.

            [![Badge](docs/badge.png)](https://acme.example)

            | Shot |
            | --- |
            | ![Cell](docs/cell.png) |
            """);

        Assert.Equal(5, readme.Blocks.Count);
        Assert.Equal([new ReadmeRun("Before", ReadmeStyle.None, null)], Assert.IsType<ReadmeText>(readme.Blocks[0]).Runs);
        Assert.Equal(new ReadmePicture("docs/my grid.png", "The grid", null), readme.Blocks[1]);
        Assert.Equal([new ReadmeRun("after.", ReadmeStyle.None, null)], Assert.IsType<ReadmeText>(readme.Blocks[2]).Runs);
        Assert.Equal(new ReadmePicture("docs/badge.png", "Badge", new Uri("https://acme.example")), readme.Blocks[3]);
        ReadmeTable table = Assert.IsType<ReadmeTable>(readme.Blocks[4]);
        Assert.Equal([new ReadmeRun("[Cell]", ReadmeStyle.None, null)], table.Rows[1][0]);
        Assert.Equal(["docs/my grid.png", "docs/badge.png"], readme.Pictures);
    }

    /// <summary>Lists keep their numbering and task boxes, and quotes, code, rules and tables their parts.</summary>
    [Fact]
    public void ListsQuotesCodeRulesAndTablesKeepTheirParts()
    {
        ReadmeDocument readme = ReadmeDocument.Read("""
            3. Third
            4. Fourth

            - [x] Done
            - [ ] To do
              - Inside

            > Quoted

            ```csharp
            var tree = new Tree();
                tree.Grow();
            ```

            ***

            | Name | Size |
            | :--- | ---: |
            | Oak | 12 m |
            | Pine |
            """);

        ReadmeList numbered = Assert.IsType<ReadmeList>(readme.Blocks[0]);
        Assert.Equal(3, numbered.Start);
        Assert.Equal(2, numbered.Items.Count);

        ReadmeList tasks = Assert.IsType<ReadmeList>(readme.Blocks[1]);
        Assert.Null(tasks.Start);
        Assert.Equal([true, false], tasks.Items.Select(item => item.Checked));
        Assert.Equal([new ReadmeRun("Done", ReadmeStyle.None, null)], Assert.IsType<ReadmeText>(tasks.Items[0].Blocks[0]).Runs);
        Assert.IsType<ReadmeList>(tasks.Items[1].Blocks[1]);

        ReadmeQuote quote = Assert.IsType<ReadmeQuote>(readme.Blocks[2]);
        Assert.Equal([new ReadmeRun("Quoted", ReadmeStyle.None, null)], Assert.IsType<ReadmeText>(Assert.Single(quote.Blocks)).Runs);
        Assert.Equal("var tree = new Tree();\n    tree.Grow();", Assert.IsType<ReadmeCode>(readme.Blocks[3]).Text);
        Assert.IsType<ReadmeRule>(readme.Blocks[4]);

        ReadmeTable table = Assert.IsType<ReadmeTable>(readme.Blocks[5]);
        Assert.True(table.Headed);
        Assert.Equal([ReadmeAlign.Left, ReadmeAlign.Right], table.Columns);
        Assert.Equal(3, table.Rows.Count);
        Assert.Equal([new ReadmeRun("12 m", ReadmeStyle.None, null)], table.Rows[1][1]);
        Assert.Empty(table.Rows[2][1]);
    }

    /// <summary>A picture's address is read as the store reads it, and one that is not an address names nothing.</summary>
    [Theory]
    [InlineData("docs/grid.png", "docs/grid.png")]
    [InlineData("./docs/grid.png", "docs/grid.png")]
    [InlineData("/docs/grid.png#top", "docs/grid.png")]
    [InlineData("docs/a%20b.png?x=1", "docs/a b.png")]
    public void PicturePathsAreReadAsTheStoreReadsThem(string address, string path) =>
        Assert.Equal(path, ReadmeDocument.PathOf(address));

    /// <summary>Compares blocks by what they hold, as records compare their lists by reference.</summary>
    private sealed class BlockComparer : IEqualityComparer<ReadmeBlock>
    {
        public bool Equals(ReadmeBlock? x, ReadmeBlock? y) =>
            (x, y) switch
            {
                (ReadmeText a, ReadmeText b) => a.Heading == b.Heading && a.Runs.SequenceEqual(b.Runs),
                _ => object.Equals(x, y),
            };

        public int GetHashCode(ReadmeBlock block) => block.GetType().GetHashCode();
    }
}
