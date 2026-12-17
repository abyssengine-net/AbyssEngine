using System.Text.Json;
using System.Text.RegularExpressions;

namespace Abyss.Core.Tests;

/// <summary>
/// The manual's source, <c>docs/</c> beside the code, as the website builds it: every page its tree
/// names is there and titled as the tree titles it, every page there is in the tree, every link between
/// pages finds its page and its heading, every image is there, every code block names its language,
/// and other engines are named only in the tutorials.
/// </summary>
public sealed partial class ManualTests
{
    /// <summary>The languages a code block may name, the ones the website colors or shows as they are.</summary>
    private static readonly HashSet<string> Languages = new(StringComparer.Ordinal) { "csharp", "rust", "json", "toml", "shell", "text", "xml", "wgsl", "css", "javascript", "html", "java", "swift" };

    /// <summary>The engines a tutorial may compare Abyss with, and nothing else may name.</summary>
    [GeneratedRegex(@"\b(Unity|Godot|Unreal)\b")]
    private static partial Regex OtherEngine();

    [GeneratedRegex(@"(?<!!)\[[^\]]*\]\(([^)\s]+)(?:\s+""[^""]*"")?\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"!\[[^\]]*\]\(([^)\s]+)(?:\s+""[^""]*"")?\)")]
    private static partial Regex Image();

    [GeneratedRegex(@"^(#{2,3})\s+(.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex Heading();

    private static string Root
    {
        get
        {
            for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            {
                if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
                {
                    return Path.Combine(folder.FullName, "docs");
                }
            }

            throw new InvalidOperationException($"no repository above {AppContext.BaseDirectory}");
        }
    }

    private sealed record Page(string Section, string Path, string Title);

    /// <summary>Every page of the tree, each section's index first, by its file's path under its section.</summary>
    private static List<Page> Tree()
    {
        using JsonDocument tree = JsonDocument.Parse(File.ReadAllText(System.IO.Path.Combine(Root, "manual.json")));
        List<Page> pages = [];
        foreach (JsonElement section in tree.RootElement.GetProperty("sections").EnumerateArray())
        {
            string slug = section.GetProperty("slug").GetString()!;
            pages.Add(new Page(slug, "index", string.Empty));
            foreach (JsonElement group in section.GetProperty("groups").EnumerateArray())
            {
                foreach (JsonElement page in group.GetProperty("pages").EnumerateArray())
                {
                    pages.Add(new Page(slug, page.GetProperty("path").GetString()!, page.GetProperty("title").GetString()!));
                }
            }
        }

        return pages;
    }

    /// <summary>Every page of the Scripting API reference, as its <c>index.json</c> lists them: made from the code by ApiReferenceTests.</summary>
    private static List<Page> Reference()
    {
        string index = System.IO.Path.Combine(Root, "api", "index.json");
        if (!File.Exists(index))
        {
            return [];
        }

        using JsonDocument listed = JsonDocument.Parse(File.ReadAllText(index));
        return [.. listed.RootElement.GetProperty("namespaces").EnumerateArray()
            .SelectMany(ns => ns.GetProperty("types").EnumerateArray())
            .Select(type => new Page("api", type.GetProperty("page").GetString()!, string.Empty))];
    }

    /// <summary>The manual's pages and the reference's.</summary>
    private static List<Page> AllPages() => [.. Tree(), .. Reference()];

    /// <summary>A page's anchors, as the website makes them: each heading's, a second of one numbered.</summary>
    private static HashSet<string> AnchorsOf(string text)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        HashSet<string> anchors = [];
        foreach (Match heading in Heading().Matches(Prose(text)))
        {
            string slug = Slug(heading.Groups[2].Value);
            int count = seen.GetValueOrDefault(slug);
            seen[slug] = count + 1;
            anchors.Add(count == 0 ? slug : $"{slug}-{count}");
        }

        return anchors;
    }

    private static string FileOf(Page page) => System.IO.Path.Combine(Root, page.Section, page.Path.Replace('/', System.IO.Path.DirectorySeparatorChar) + ".md");

    /// <summary>A heading's anchor, as the website makes it: lowercase letters, digits and hyphens, a hyphen for each run of spaces.</summary>
    internal static string Slug(string heading)
    {
        string plain = Regex.Replace(heading, @"`([^`]*)`|\*\*([^*]*)\*\*|\[([^\]]*)\]\([^)]*\)", match => match.Groups[1].Value + match.Groups[2].Value + match.Groups[3].Value);
        var slug = new System.Text.StringBuilder();
        foreach (char each in plain.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(each) || each == '-')
            {
                slug.Append(each);
            }
            else if (char.IsWhiteSpace(each) && slug.Length > 0 && slug[^1] != '-')
            {
                slug.Append('-');
            }
        }

        return slug.ToString().Trim('-');
    }

    /// <summary>A page's text with its code blocks blanked, so what they hold is not taken for links or headings.</summary>
    private static string Prose(string text) => Regex.Replace(text, @"^```.*?^```", match => new string('\n', match.Value.Count(each => each == '\n')), RegexOptions.Multiline | RegexOptions.Singleline);

    /// <summary>A page's prose with its inline code blanked too, so a link or picture written as an example is not taken for one.</summary>
    /// <remarks>Headings keep their inline code: the website's anchors are made from it.</remarks>
    private static string Shown(string text) => Regex.Replace(Prose(text), "`[^`\n]+`", match => new string(' ', match.Length));

    [Fact]
    public void EveryPageOfTheTreeIsThereTitledAsTheTreeTitlesIt()
    {
        List<Page> pages = Tree();
        Assert.NotEmpty(pages);
        Assert.Equal(pages.Count, pages.Select(page => (page.Section, page.Path)).Distinct().Count());
        foreach (Page page in pages)
        {
            string file = FileOf(page);
            Assert.True(File.Exists(file), $"{page.Section}/{page.Path}.md is in manual.json but not in the folder");
            string first = File.ReadLines(file).First();
            Assert.StartsWith("# ", first);
            if (page.Title.Length > 0)
            {
                Assert.Equal($"# {page.Title}", first);
            }
        }
    }

    [Fact]
    public void EveryPageThereIsInTheTree()
    {
        HashSet<string> listed = [.. AllPages().Select(page => System.IO.Path.GetFullPath(FileOf(page)))];
        foreach (string file in Directory.EnumerateFiles(Root, "*.md", SearchOption.AllDirectories))
        {
            if (System.IO.Path.GetRelativePath(Root, file) == "README.md")
            {
                continue;
            }

            Assert.True(listed.Contains(System.IO.Path.GetFullPath(file)), $"{System.IO.Path.GetRelativePath(Root, file)} is not in manual.json");
        }
    }

    [Fact]
    public void EveryLinkFindsItsPageAndItsHeading()
    {
        foreach (Page page in AllPages())
        {
            string file = FileOf(page);
            string prose = Shown(File.ReadAllText(file));
            foreach (Match link in Link().Matches(prose))
            {
                string target = link.Groups[1].Value;
                if (target.StartsWith("https://", StringComparison.Ordinal) || target.StartsWith("http://", StringComparison.Ordinal) || target.StartsWith("mailto:", StringComparison.Ordinal))
                {
                    continue;
                }

                int hash = target.IndexOf('#', StringComparison.Ordinal);
                string where = hash < 0 ? target : target[..hash];
                string? anchor = hash < 0 ? null : target[(hash + 1)..];
                string linked = where.Length == 0 ? file : System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(file)!, where));
                Assert.True(where.Length == 0 || where.EndsWith(".md", StringComparison.Ordinal), $"{page.Section}/{page.Path}.md links to {target}, which is no page: link a page by its .md file");
                Assert.True(File.Exists(linked), $"{page.Section}/{page.Path}.md links to {target}, which is not there");
                if (anchor is not null)
                {
                    HashSet<string> anchors = AnchorsOf(File.ReadAllText(linked));
                    Assert.True(anchors.Contains(anchor), $"{page.Section}/{page.Path}.md links to {target}, but that page has no heading #{anchor}");
                }
            }
        }
    }

    [Fact]
    public void EveryImageIsThere()
    {
        foreach (Page page in AllPages())
        {
            string file = FileOf(page);
            foreach (Match image in Image().Matches(Shown(File.ReadAllText(file))))
            {
                string source = image.Groups[1].Value;
                Assert.False(source.StartsWith("http", StringComparison.Ordinal), $"{page.Section}/{page.Path}.md shows {source} from elsewhere: put it beside the page");
                Assert.True(File.Exists(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(file)!, source)), $"{page.Section}/{page.Path}.md shows {source}, which is not there");
            }
        }
    }

    [Fact]
    public void EveryCodeBlockNamesItsLanguage()
    {
        foreach (Page page in AllPages())
        {
            bool inside = false;
            int line = 0;
            foreach (string text in File.ReadLines(FileOf(page)))
            {
                line++;
                if (!text.StartsWith("```", StringComparison.Ordinal))
                {
                    continue;
                }

                if (!inside)
                {
                    string language = text[3..].Trim();
                    Assert.True(Languages.Contains(language), $"{page.Section}/{page.Path}.md:{line} opens a code block of '{language}': name one of {string.Join(", ", Languages.Order())}");
                }

                inside = !inside;
            }

            Assert.False(inside, $"{page.Section}/{page.Path}.md leaves a code block open");
        }
    }

    [Fact]
    public void OtherEnginesAreNamedOnlyInTheTutorials()
    {
        foreach (Page page in AllPages().Where(page => page.Section != "tutorials"))
        {
            Match named = OtherEngine().Match(File.ReadAllText(FileOf(page)));
            Assert.False(named.Success, $"{page.Section}/{page.Path}.md names {named.Value}: the manual describes Abyss in its own terms, and only the tutorials compare it");
        }
    }

    [GeneratedRegex(@"\[AbyssComponent\([^\]]*Page\s*=\s*""([^""]+)""")]
    private static partial Regex PageNamed();

    /// <summary>
    /// Every page an official package's component names, which the <b>?</b> on its header in the Inspector opens,
    /// is the manual's, anchor and all: a page moved or a heading reworded fails here rather than in the editor.
    /// </summary>
    [Fact]
    public void EveryPageThePackagesComponentsNameIsThere()
    {
        string packages = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Root)!, "packages");
        List<(string File, string Page)> named = [.. Directory.EnumerateFiles(packages, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{System.IO.Path.DirectorySeparatorChar}obj{System.IO.Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{System.IO.Path.DirectorySeparatorChar}bin{System.IO.Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(file => PageNamed().Matches(File.ReadAllText(file)).Select(match => (file, match.Groups[1].Value)))];
        Assert.NotEmpty(named);

        List<Page> pages = AllPages();
        foreach ((string file, string page) in named)
        {
            string[] parts = page.Split('#');
            string[] place = parts[0].Split('/', 2);
            Page? found = place.Length == 2 ? pages.Find(p => p.Section == place[0] && p.Path == place[1]) : null;
            Assert.True(found is not null, $"{System.IO.Path.GetFileName(file)} names {page}, which is no page of the manual");
            if (parts.Length == 2)
            {
                Assert.True(AnchorsOf(File.ReadAllText(FileOf(found!))).Contains(parts[1]), $"{System.IO.Path.GetFileName(file)} names {page}, whose page has no such heading");
            }
        }
    }

    [Theory]
    [InlineData("Install the Hub", "install-the-hub")]
    [InlineData("C# in a game", "c-in-a-game")]
    [InlineData("The `Transform`, and **what** moves it", "the-transform-and-what-moves-it")]
    [InlineData("Scenes  and  prefabs", "scenes-and-prefabs")]
    [InlineData("Ctrl+K: search", "ctrlk-search")]
    public void AHeadingsAnchorIsAsTheWebsiteMakesIt(string heading, string slug) => Assert.Equal(slug, Slug(heading));
}
