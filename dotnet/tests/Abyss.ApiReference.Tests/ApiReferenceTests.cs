using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Abyss.ApiReference.Tests;

/// <summary>
/// The Scripting API reference: made from the engine's and the official packages' sources, and kept
/// in <c>docs/api</c> as the code's doc comments are now - written again, and the run failed so it is
/// committed, whenever they have changed; and how a type, its members and the links between them are
/// written, on a small assembly of its own.
/// </summary>
public sealed class ApiReferenceTests
{
    private static string Repo
    {
        get
        {
            for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            {
                if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
                {
                    return folder.FullName;
                }
            }

            throw new InvalidOperationException($"no repository above {AppContext.BaseDirectory}");
        }
    }

    /// <summary>The platform's assemblies, and the engine's built ones beside this test where asked for.</summary>
    private static List<MetadataReference> References(bool engine)
    {
        string[] platform = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        return
        [
            .. platform
                .Where(path => engine || Path.GetFileName(path) != "Abyss.Core.dll")
                .Select(path => MetadataReference.CreateFromFile(path)),
        ];
    }

    private static IEnumerable<string> Sources(string folder) =>
        Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

    /// <summary>The engine's own assembly, and each official package's scripts as the assembly its manifest names.</summary>
    private static List<Compilation> Engine()
    {
        List<Compilation> compilations = [ApiReference.Compile("Abyss.Core", Sources(Path.Combine(Repo, "dotnet", "src", "Abyss.Core")), References(engine: false))];
        foreach (string package in Directory.EnumerateDirectories(Path.Combine(Repo, "packages")).Order(StringComparer.Ordinal))
        {
            using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(package, "package.json")));
            string assembly = manifest.RootElement.GetProperty("namespace").GetString()!;
            compilations.Add(ApiReference.Compile(assembly, Sources(Path.Combine(package, "scripts")), References(engine: true)));
        }

        return compilations;
    }

    /// <summary>The reference's files, by their paths under <c>docs/api</c>: <c>index.json</c> and a page for each type.</summary>
    internal static Dictionary<string, string> Files(List<ApiPage> pages)
    {
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteStartArray("namespaces");
            foreach (IGrouping<string, ApiPage> ns in pages.GroupBy(page => page.Namespace).OrderBy(group => group.Key, StringComparer.Ordinal))
            {
                json.WriteStartObject();
                json.WriteString("name", ns.Key);
                json.WriteStartArray("types");
                foreach (ApiPage page in ns.OrderBy(page => page.Title, StringComparer.Ordinal))
                {
                    json.WriteStartObject();
                    json.WriteString("page", page.Page);
                    json.WriteString("title", page.Title);
                    json.WriteString("kind", page.Kind);
                    json.WriteString("summary", page.Summary);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        files["index.json"] = Encoding.UTF8.GetString(stream.ToArray()).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
        foreach (ApiPage page in pages)
        {
            files[page.Page + ".md"] = page.Markdown;
        }

        return files;
    }

    /// <summary>
    /// The reference in the repository is the code's: where a doc comment, a type or a member has
    /// changed, every file is written again and the run fails, naming what changed, so it is committed.
    /// </summary>
    [Fact]
    public void TheReferenceIsTheCodes()
    {
        Dictionary<string, string> made = Files(ApiReference.Pages(Engine()));
        string folder = Path.Combine(Repo, "docs", "api");
        Directory.CreateDirectory(folder);

        List<string> changed = [];
        foreach ((string name, string text) in made)
        {
            string file = Path.Combine(folder, name);
            if (!File.Exists(file) || File.ReadAllText(file).Replace("\r\n", "\n", StringComparison.Ordinal) != text)
            {
                File.WriteAllText(file, text);
                changed.Add(name);
            }
        }

        foreach (string file in Directory.EnumerateFiles(folder))
        {
            if (!made.ContainsKey(Path.GetFileName(file)))
            {
                File.Delete(file);
                changed.Add(Path.GetFileName(file) + " (gone)");
            }
        }

        Assert.True(changed.Count == 0, $"The Scripting API reference was not the code's: {changed.Count} files of docs/api written again ({string.Join(", ", changed.Take(8))}{(changed.Count > 8 ? ", …" : string.Empty)}). Commit them.");
    }

    /// <summary>The engine's main types are there, their members on them, and nothing it hides.</summary>
    [Fact]
    public void TheEnginesTypesAreThere()
    {
        Dictionary<string, ApiPage> pages = ApiReference.Pages(Engine()).ToDictionary(page => page.Page);
        Assert.Contains("abyss.core.world", pages.Keys);
        Assert.Contains("abyss.core.schedule", pages.Keys);
        Assert.Contains("abyss.core.res-1", pages.Keys);
        Assert.Contains("abyss.navigation.navmeshagent3d", pages.Keys);
        Assert.Equal("Res<T>", pages["abyss.core.res-1"].Title);
        Assert.Contains("```csharp\npublic sealed class World", pages["abyss.core.world"].Markdown);
        Assert.Contains("\n### Dispose\n", pages["abyss.core.world"].Markdown);
        Assert.DoesNotContain(pages.Values, page => page.Title.StartsWith("__", StringComparison.Ordinal));
    }

    private const string Sample = """
        using System.ComponentModel;

        namespace Abyss.Sample;

        /// <summary>Something that goes. See <see cref="Other.Go(int)"/>, and <see cref="Other"/>'s second <see cref="Other.Go(string)">Go</see>.</summary>
        /// <remarks>
        /// <para>A <c>List&lt;int&gt;</c> is code; a List&lt;int&gt; in words keeps its brackets, and C# its sharp.</para>
        /// <list type="bullet"><item><description>one</description></item><item><description>two</description></item></list>
        /// <example>
        /// <code>
        /// IGoer goer = new Other();
        /// goer.Go(3);
        /// </code>
        /// </example>
        /// </remarks>
        public interface IGoer
        {
            /// <summary>Goes.</summary>
            /// <param name="far">How far.</param>
            /// <returns>Whether it went.</returns>
            bool Go(int far);
        }

        /// <summary>The other.</summary>
        public sealed class Other : IGoer
        {
            /// <inheritdoc/>
            public bool Go(int far) => true;

            /// <summary>Goes by name.</summary>
            /// <exception cref="System.ArgumentException">The name is empty.</exception>
            public void Go(string name) { }

            /// <summary>Hidden.</summary>
            [EditorBrowsable(EditorBrowsableState.Never)]
            public void Hidden() { }

            internal void Inside() { }

            /// <summary>Remarks, a member named as a section.</summary>
            public int Remarks { get; set; }

            /// <summary>A part of it.</summary>
            public enum Part
            {
                /// <summary>The first.</summary>
                First,

                /// <summary>The second.</summary>
                Second = 4,
            }
        }

        /// <summary>A resource of <typeparamref name="T"/>.</summary>
        /// <typeparam name="T">What it holds.</typeparam>
        public readonly struct Res<T> where T : unmanaged
        {
            /// <summary>Its value.</summary>
            public T Value { get; }
        }
        """;

    private static Dictionary<string, ApiPage> SamplePages()
    {
        string file = Path.Combine(Path.GetTempPath(), $"abyss-api-sample-{Guid.NewGuid():N}.cs");
        File.WriteAllText(file, Sample);
        try
        {
            return ApiReference.Pages([ApiReference.Compile("Abyss.Sample", [file], References(engine: false))]).ToDictionary(page => page.Page);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void ATypesPageHoldsItsDeclarationItsDocAndItsMembers()
    {
        Dictionary<string, ApiPage> pages = SamplePages();
        Assert.Equal(["abyss.sample.igoer", "abyss.sample.other", "abyss.sample.other.part", "abyss.sample.res-1"], pages.Keys.Order(StringComparer.Ordinal));

        string goer = pages["abyss.sample.igoer"].Markdown;
        Assert.StartsWith("# IGoer\n\nInterface in `Abyss.Sample`, from `Abyss.Sample`.\n\n", goer);
        Assert.Contains("```csharp\npublic interface IGoer\n```", goer);
        Assert.Contains("## Remarks", goer);
        Assert.Contains(@"A `List<int>` is code; a List\<int\> in words keeps its brackets, and C\# its sharp.", goer);
        Assert.Contains("- one\n- two", goer);
        Assert.Contains("```csharp\nIGoer goer = new Other();\ngoer.Go(3);\n```", goer);
        Assert.Equal("Something that goes.", pages["abyss.sample.igoer"].Summary);
        Assert.Equal("Interface", pages["abyss.sample.igoer"].Kind);
    }

    [Fact]
    public void EveryCrefLinksToItsPageAndItsAnchor()
    {
        string goer = SamplePages()["abyss.sample.igoer"].Markdown;
        Assert.Contains("See [`Other.Go`](abyss.sample.other.md#go)", goer);
        Assert.Contains("and [`Other`](abyss.sample.other.md)'s second [Go](abyss.sample.other.md#go-1).", goer);
    }

    [Fact]
    public void OverloadsAreAnchoredInOrderAndASectionsNameIsNoMembersAnchor()
    {
        string other = SamplePages()["abyss.sample.other"].Markdown;
        Assert.Contains("## Properties\n\n### Remarks\n\n```csharp\npublic int Remarks { get; set; }\n```", other);
        Assert.Contains("## Methods\n\n### Go\n\n```csharp\npublic bool Go(int far)\n```", other);
        Assert.Contains("### Go\n\n```csharp\npublic void Go(string name)\n```", other);
        Assert.DoesNotContain("Hidden", other);
        Assert.DoesNotContain("Inside", other);
    }

    [Fact]
    public void AnInheritedDocIsTheInterfaces()
    {
        string other = SamplePages()["abyss.sample.other"].Markdown;
        Assert.Contains("public bool Go(int far)\n```\n\nGoes.\n\n**Parameters**\n\n- `far`: How far.\n\n**Returns** Whether it went.", other);
        Assert.Contains("**Exceptions**\n\n- `ArgumentException`: The name is empty.", other);
    }

    [Fact]
    public void AnEnumListsItsValuesAndANestedTypeNamesItsContainer()
    {
        string part = SamplePages()["abyss.sample.other.part"].Markdown;
        Assert.StartsWith("# Other.Part\n\nEnum in `Abyss.Sample`, inside [Other](abyss.sample.other.md), from `Abyss.Sample`.", part);
        Assert.Contains("| `First` | 0 | The first. |\n| `Second` | 4 | The second. |", part);
    }

    [Fact]
    public void AGenericIsNamedWithItsParametersAndItsConstraints()
    {
        ApiPage res = SamplePages()["abyss.sample.res-1"];
        Assert.Equal("Res<T>", res.Title);
        Assert.StartsWith(@"# Res\<T\>", res.Markdown);
        Assert.Contains("public readonly struct Res<T> where T : unmanaged", res.Markdown);
        Assert.Contains("## Type parameters\n\n- `T`: What it holds.", res.Markdown);
        Assert.Contains("A resource of `T`.", res.Markdown);
    }

    [Theory]
    [InlineData("Install the Hub", "install-the-hub")]
    [InlineData("C# in a game", "c-in-a-game")]
    [InlineData("Scenes  and  prefabs", "scenes-and-prefabs")]
    [InlineData("Load<T>", "loadt")]
    [InlineData("operator +", "operator")]
    public void AnAnchorIsAsTheWebsiteMakesIt(string heading, string slug) => Assert.Equal(slug, ApiReference.Slug(heading));
}
