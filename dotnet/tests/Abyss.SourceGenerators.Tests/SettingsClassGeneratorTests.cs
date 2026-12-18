using System.Collections.Immutable;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using Abyss.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// A class marked <c>[ProjectSettings]</c>: given its reading, writing, description and registration,
/// and each class it holds its reading, writing and description; what cannot be kept refused where it
/// is written, and a settings struct holding what has no fixed size told to be a class.
/// </summary>
public sealed class SettingsClassGeneratorTests
{
    private const string Shop = """
        using System.Collections.Generic;
        using System.Numerics;
        using Abyss.Core;

        namespace Space.Game;

        public enum Kind { Consumable, NonConsumable, Subscription }

        [ProjectSettings("Shop Rules")]
        public sealed partial class ShopSettings
        {
            public List<ProductEntry> Products { get; set; } = [];

            [Tooltip("Builds use the test store too.")]
            public bool UseTestStore { get; set; }

            [Range(1, 10)]
            public int Retries = 3;

            public Vector2 Offset = new(1f, 2f);

            public string? Note { get; set; }

            public double Computed => 2.0;
        }

        public sealed partial class ProductEntry
        {
            public string Name { get; set; } = "";
            [FormerlySerializedAs("Identifier")] public string Id { get; set; } = "";
            public Kind Kind { get; set; } = Kind.NonConsumable;
            [HideInInspector] public List<string> Tags = new() { "new" };
        }
        """;

    /// <summary>
    /// The settings and the class they hold are each described: every kept member by its name, kind,
    /// list, enum names, held class and hints, and what a new one is; a member worked out from the
    /// rest is passed over. Their Register names the title and the file the title makes. The whole
    /// compiles, with nothing said.
    /// </summary>
    [Fact]
    public void SettingsAndTheClassesTheyHoldAreDescribed()
    {
        (Assembly game, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build(Shop);
        Assert.Empty(diagnostics);
        Assert.Contains("world.RegisterSettings<global::Space.Game.ShopSettings>(name ?? \"Space.Game.ShopSettings\", \"Shop Rules\", \"shop-rules\", AbyssShape);", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("ProductEntry>(name", generated, StringComparison.Ordinal);

        SettingsShape shape = ShapeOf(game, "Space.Game.ShopSettings");
        Assert.Equal("Space.Game.ShopSettings", shape.Name);
        Assert.Equal(["Products", "UseTestStore", "Retries", "Offset", "Note"], shape.Members.Select(member => member.Name));
        SettingsMember products = shape.Members[0];
        Assert.Equal((SettingsValueKind.Object, true, false), (products.Kind, products.IsList, products.Nullable));
        Assert.Same(ShapeOf(game, "Space.Game.ProductEntry"), products.Object);
        Assert.Equal("Builds use the test store too.", shape.Members[1].Tooltip);
        Assert.Equal((SettingsValueKind.Int, 1d, 10d), (shape.Members[2].Kind, shape.Members[2].Minimum, shape.Members[2].Maximum));
        Assert.Equal(SettingsValueKind.Vector2, shape.Members[3].Kind);
        Assert.Equal((SettingsValueKind.Text, true), (shape.Members[4].Kind, shape.Members[4].Nullable));
        Assert.Equal("""{"Products":[],"UseTestStore":false,"Retries":3,"Offset":[1,2],"Note":null}""", shape.Start);

        SettingsShape entry = products.Object!;
        Assert.Equal(["Name", "Id", "Kind", "Tags"], entry.Members.Select(member => member.Name));
        Assert.Equal(["Identifier"], entry.Members[1].FormerNames);
        Assert.Equal(SettingsValueKind.Enum, entry.Members[2].Kind);
        Assert.Equal(["Consumable", "NonConsumable", "Subscription"], entry.Members[2].Choices);
        Assert.Equal((SettingsValueKind.Text, true, true), (entry.Members[3].Kind, entry.Members[3].IsList, entry.Members[3].Hidden));
        Assert.Equal("""{"Name":"","Id":"","Kind":"NonConsumable","Tags":["new"]}""", entry.Start);
    }

    /// <summary>What is written is read back as it was, a list of held classes and their enums and lists among it; an old name is read as the new.</summary>
    [Fact]
    public void WhatIsWrittenIsReadBackAsItWas()
    {
        (Assembly game, _, _) = Build(Shop);
        const string file = """{"Products":[{"Name":"Gems100","Identifier":"gems_100","Kind":"Consumable","Tags":["a","b"]}],"UseTestStore":true,"Retries":7,"Offset":[3,4],"Note":"hi"}""";
        var settings = (IPreferencesData)Activator.CreateInstance(game.GetType("Space.Game.ShopSettings", throwOnError: true)!)!;
        using (JsonDocument document = JsonDocument.Parse(file))
        {
            settings.ReadPreferences(document.RootElement);
        }

        Assert.Equal(file.Replace("Identifier", "Id", StringComparison.Ordinal), PreferencesFields.Written(settings));
        dynamic read = settings;
        Assert.Equal(new Vector2(3, 4), (Vector2)read.Offset);
    }

    /// <summary>A class two settings hold is written once, so both compile.</summary>
    [Fact]
    public void AClassTwoSettingsHoldIsWrittenOnce()
    {
        const string source = """
            using System.Collections.Generic;
            using Abyss.Core;
            [ProjectSettings("One")] public sealed partial class One { public List<Item> Items { get; set; } = []; }
            [ProjectSettings("Two")] public sealed partial class Two { public Item? Item { get; set; } }
            public sealed partial class Item { public int Count; }
            """;

        (_, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build(source);
        Assert.Empty(diagnostics);
        Assert.Equal(3, generated.Split("ISettingsData.VisitSettings(string path").Length - 1);
        Assert.Equal(2, generated.Split(" Register(global::Abyss.Core.World world").Length - 1);
    }

    /// <summary>
    /// Settings under a class's page, one that holds nothing but the pages under it, are registered
    /// under its file; a Parent that is no settings is refused.
    /// </summary>
    [Fact]
    public void SettingsUnderAClassesPageAreRegisteredUnderItsFile()
    {
        const string source = """
            using Abyss.Core;
            namespace Space.Game;
            [ProjectSettings("Stores")] public sealed partial class Stores { }
            [ProjectSettings("Google Play", Parent = typeof(Stores))] public sealed partial class GooglePlay { public string Key { get; set; } = ""; }
            """;

        (_, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build(source);
        Assert.Empty(diagnostics);
        Assert.Contains("world.RegisterSettings<global::Space.Game.Stores>(name ?? \"Space.Game.Stores\", \"Stores\", \"stores\", AbyssShape);", generated, StringComparison.Ordinal);
        Assert.Contains("world.RegisterSettings<global::Space.Game.GooglePlay>(name ?? \"Space.Game.GooglePlay\", \"Google Play\", \"stores-google-play\", AbyssShape, parent: \"stores\");", generated, StringComparison.Ordinal);

        (_, _, IReadOnlyList<Diagnostic> refused) = Build("""
            using Abyss.Core;
            public sealed class Helper { }
            [ProjectSettings("Google Play", Parent = typeof(Helper))] public sealed partial class GooglePlay { public string Key { get; set; } = ""; }
            """);
        Assert.Equal("ABYSS054", Assert.Single(refused).Id);
    }

    private const string Rewarded = """
        using System.Collections.Generic;
        using Abyss.Core;

        namespace Space.Game;

        [ProjectSettings("Rewarded")]
        public sealed partial class RewardedSettings
        {
            [Keys("Rewards", typeof(RewardKey))]
            public List<RewardEntry> Rewards { get; set; } = [];
            public List<Grant> Gives { get; set; } = [];
            public List<RewardKey> Featured { get; set; } = [];
        }

        public sealed partial class RewardEntry { [KeyName] public string Name { get; set; } = ""; }

        public sealed partial class Grant
        {
            public RewardKey Reward { get; set; }
            public int Amount { get; set; } = 1;
        }

        public readonly record struct RewardKey(string Name);
        """;

    /// <summary>
    /// A member that is a key a list makes, alone or in a list, is described as one of that list's
    /// keys and kept by its name, a new one's blank; what is written is read back as the same keys.
    /// </summary>
    [Fact]
    public void AKeyIsDescribedAndKeptByItsName()
    {
        (Assembly game, _, IReadOnlyList<Diagnostic> diagnostics) = Build(Rewarded);
        Assert.Empty(diagnostics);
        SettingsShape grant = ShapeOf(game, "Space.Game.Grant");
        Assert.Equal((SettingsValueKind.Key, "Rewards", false), (grant.Members[0].Kind, grant.Members[0].KeyOf, grant.Members[0].IsList));
        Assert.Equal("""{"Reward":"","Amount":1}""", grant.Start);
        SettingsMember featured = ShapeOf(game, "Space.Game.RewardedSettings").Members[2];
        Assert.Equal((SettingsValueKind.Key, "Rewards", true), (featured.Kind, featured.KeyOf, featured.IsList));

        const string file = """{"Rewards":[{"Name":"Gems"}],"Gives":[{"Reward":"Gems","Amount":100}],"Featured":["Gems"]}""";
        var settings = (IPreferencesData)Activator.CreateInstance(game.GetType("Space.Game.RewardedSettings", throwOnError: true)!)!;
        using (JsonDocument document = JsonDocument.Parse(file))
        {
            settings.ReadPreferences(document.RootElement);
        }

        Assert.Equal(file, PreferencesFields.Written(settings));
        dynamic read = settings;
        Assert.Equal("Gems", (string)read.Gives[0].Reward.Name);
    }

    /// <summary>
    /// A key its type lets be left out, a key struct's <c>T?</c>, is described as one that may be null and kept
    /// as null where it is none, a new one's none; read back as none from a null or a blank name, and as the key from its name.
    /// </summary>
    [Fact]
    public void AKeyItsTypeLetsBeLeftOutIsKeptAsNull()
    {
        (Assembly game, _, IReadOnlyList<Diagnostic> diagnostics) = Build(Rewarded.Replace(
            "public int Amount { get; set; } = 1;",
            "public int Amount { get; set; } = 1;\n    public RewardKey? Bonus { get; set; }",
            StringComparison.Ordinal));
        Assert.Empty(diagnostics);
        SettingsShape grant = ShapeOf(game, "Space.Game.Grant");
        SettingsMember bonus = grant.Members[2];
        Assert.Equal((SettingsValueKind.Key, "Rewards", false, true), (bonus.Kind, bonus.KeyOf, bonus.IsList, bonus.Nullable));
        Assert.Equal("""{"Reward":"","Amount":1,"Bonus":null}""", grant.Start);

        var settings = (IPreferencesData)Activator.CreateInstance(game.GetType("Space.Game.RewardedSettings", throwOnError: true)!)!;
        using (JsonDocument document = JsonDocument.Parse("""
            {"Rewards":[{"Name":"Gems"}],"Gives":[{"Reward":"Gems","Amount":1,"Bonus":"Gems"},{"Reward":"Gems","Amount":2,"Bonus":""},{"Reward":"Gems","Amount":3,"Bonus":null}],"Featured":[]}
            """))
        {
            settings.ReadPreferences(document.RootElement);
        }

        dynamic read = settings;
        Assert.Equal("Gems", (string)read.Gives[0].Bonus.Name);
        Assert.Null(read.Gives[1].Bonus);
        Assert.Null(read.Gives[2].Bonus);
        Assert.Equal(
            """{"Rewards":[{"Name":"Gems"}],"Gives":[{"Reward":"Gems","Amount":1,"Bonus":"Gems"},{"Reward":"Gems","Amount":2,"Bonus":null},{"Reward":"Gems","Amount":3,"Bonus":null}],"Featured":[]}""",
            PreferencesFields.Written(settings));
    }

    /// <summary>A key a package's list makes, said of its assembly, is kept as one of that package's keys.</summary>
    [Fact]
    public void AKeyAPackagesListMakesIsKept()
    {
        CSharpCompilation package = CSharpCompilation.Create(
            assemblyName: "Acme.Shop",
            syntaxTrees: [CSharpSyntaxTree.ParseText("""
                [assembly: Abyss.Core.SettingsKeys("purchases", "Products", "Name", "Products", typeof(Acme.Shop.ProductKey))]
                namespace Acme.Shop;
                public readonly record struct ProductKey(string Name);
                """, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var image = new MemoryStream();
        Assert.True(package.Emit(image).Success);

        CSharpCompilation game = Compilation("""
            using Abyss.Core;
            [ProjectSettings("Featured")]
            public sealed partial class Featured { public Acme.Shop.ProductKey Product { get; set; } }
            """).AddReferences(MetadataReference.CreateFromImage(image.ToArray()));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new SettingsGenerator()).RunGeneratorsAndUpdateCompilation(game, out _, out _);
        GeneratorRunResult run = driver.GetRunResult().Results.Single();
        Assert.Empty(run.Diagnostics);
        Assert.Contains("SettingsValueKind.Key, false, false) { KeyOf = \"Products\" }", string.Join("\n", run.GeneratedSources.Select(found => found.SourceText.ToString())), StringComparison.Ordinal);
    }

    /// <summary>A key no list makes, and a key whose name is kept by no property its constructor names, are not kept, and said so.</summary>
    [Theory]
    [InlineData("""public readonly record struct LoneKey(string Name); [ProjectSettings("S")] public sealed partial class S { public LoneKey Key { get; set; } }""", "keys a [Keys] list makes")]
    [InlineData("""public readonly struct OddKey { public OddKey(string name) { } } public sealed partial class Odd { [KeyName] public string Name { get; set; } = ""; } [ProjectSettings("S")] public sealed partial class S { [Keys("Odds", typeof(OddKey))] public System.Collections.Generic.List<Odd> Odds { get; set; } = []; public OddKey Key { get; set; } }""", "needs a public string property")]
    public void AKeyThatCannotBeKeptIsSaidSo(string declared, string why)
    {
        (_, _, IReadOnlyList<Diagnostic> diagnostics) = Build("using Abyss.Core;\n" + declared, emit: false);
        Diagnostic said = Assert.Single(diagnostics, diagnostic => diagnostic.Id == "ABYSS047");
        Assert.Contains(why, said.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    private const string Checked = """
        using System.Collections.Generic;
        using Abyss.Core;

        namespace Space.Game;

        [ProjectSettings("Checked")]
        public sealed partial class Checked
        {
            [Required] public string Title { get; set; } = "";
            [Range(0, 5)] public double Volume { get; set; } = 1;
            [Unique] public List<string> Tags { get; set; } = [];
            public List<Entry> Entries { get; set; } = [];
            public Entry? Held { get; set; }
        }

        public sealed partial class Entry
        {
            [Required, Unique, Pattern("^[a-z_]+$")] public string Id { get; set; } = "";
        }

        public sealed class CheckedRules : SettingsRules<Checked>
        {
            public override void Check(Checked settings, SettingsProblems problems)
            {
                if (settings.Entries.Count > 2)
                {
                    problems.Add(settings.Entries[2], nameof(Entry.Id), "Two entries at most.");
                }
            }
        }
        """;

    /// <summary>
    /// What the attributes ask is in each member's description; what checks the settings is registered
    /// with them; and each class they hold is found by its path, a list's items by their numbers.
    /// </summary>
    [Fact]
    public void WhatChecksSettingsIsDescribedAndRegistered()
    {
        (Assembly game, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build(Checked);
        Assert.Empty(diagnostics);
        Assert.Contains("world.RegisterSettingsRules<global::Space.Game.Checked>(new global::Space.Game.CheckedRules());", generated, StringComparison.Ordinal);

        SettingsShape shape = ShapeOf(game, "Space.Game.Checked");
        Assert.True(shape.Members[0].Required);
        Assert.Equal((0d, 5d), (shape.Members[1].Minimum, shape.Members[1].Maximum));
        Assert.True(shape.Members[2].Unique);
        SettingsMember id = shape.Members[3].Object!.Members[0];
        Assert.Equal((true, true, "^[a-z_]+$"), (id.Required, id.Unique, id.Pattern));

        var settings = (ISettingsData)Activator.CreateInstance(game.GetType("Space.Game.Checked", throwOnError: true)!)!;
        using (JsonDocument document = JsonDocument.Parse("""{"Entries":[{"Id":"a"},{"Id":"b"}],"Held":{"Id":"c"}}"""))
        {
            settings.ReadPreferences(document.RootElement);
        }

        List<string> paths = [];
        settings.VisitSettings(string.Empty, (_, path) => paths.Add(path));
        Assert.Equal(["", "Entries/0", "Entries/1", "Held"], paths);
    }

    /// <summary>What cannot be settings, or held by them, or kept in their file, is refused where it is written, and nothing else goes wrong.</summary>
    [Theory]
    [InlineData("""[ProjectSettings("S")] public sealed class S { public int A; }""", "ABYSS046")]
    [InlineData("""[ProjectSettings("S")] public abstract partial class S { public int A; }""", "ABYSS046")]
    [InlineData("""[ProjectSettings("S")] public sealed partial class S { public S(int a) { } public int A; }""", "ABYSS046")]
    [InlineData("""[ProjectSettings("S")] public sealed partial class S { public Item? Held; } public sealed class Item { public int A; }""", "ABYSS048")]
    [InlineData("""[ProjectSettings("S")] public sealed partial class S { public Node? Root; } public sealed partial class Node { public Node? Next; }""", "ABYSS048")]
    [InlineData("""[ProjectSettings("S")] public sealed partial class S { public Kept? Held; } [Preferences] public sealed partial class Kept { public int A; }""", "ABYSS048")]
    [InlineData("""[ProjectSettings("S")] public sealed partial class S { public System.Collections.Generic.Dictionary<string, int> Map = new(); }""", "ABYSS047")]
    [InlineData("""[ProjectSettings("S")] public sealed partial class S { public int A { get; init; } }""", "ABYSS047")]
    [InlineData("""[ProjectSettings("Time")] public sealed partial class S { public int A; }""", "ABYSS030")]
    [InlineData("""[ProjectSettings("S")] public sealed partial class S { [Required] public int A; }""", "ABYSS050")]
    [InlineData("""[ProjectSettings("S")] public sealed partial class S { [Pattern("^a$")] public int A; }""", "ABYSS050")]
    [InlineData("""[ProjectSettings("S")] public sealed partial class S { [Pattern("(")] public string A = ""; }""", "ABYSS050")]
    [InlineData("""[ProjectSettings("S")] public sealed partial class S { [Range(0, 1)] public string A = ""; }""", "ABYSS050")]
    [InlineData("""[ProjectSettings("S")] public sealed partial class S { [Unique] public string A = ""; }""", "ABYSS050")]
    [InlineData("""[ProjectSettings("S")] public sealed partial class S { [Unique] public System.Collections.Generic.List<I> A = new(); } public sealed partial class I { public int B; }""", "ABYSS050")]
    [InlineData("""[ProjectSettings("S")] public sealed partial class S { public int A; } public abstract class R : SettingsRules<S> { }""", "ABYSS049")]
    [InlineData("""[ProjectSettings("S")] public sealed partial class S { public int A; } public sealed class R(int x) : SettingsRules<S> { public override void Check(S s, SettingsProblems p) { } }""", "ABYSS049")]
    [InlineData("""public sealed class P : ISettingsData { public void WritePreferences(System.Text.Json.Utf8JsonWriter w) { } public void ReadPreferences(System.Text.Json.JsonElement e) { } public void VisitSettings(string p, System.Action<object, string> v) { } } public sealed class R : SettingsRules<P> { public override void Check(P s, SettingsProblems p) { } }""", "ABYSS049")]
    public void WhatCannotBeKeptIsRefused(string declared, string id)
    {
        (_, _, IReadOnlyList<Diagnostic> diagnostics) = Build("using Abyss.Core;\n" + declared, emit: false);
        Diagnostic said = Assert.Single(diagnostics);
        Assert.Equal(id, said.Id);
        Assert.Equal(id == "ABYSS047" ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error, said.Severity);
        Assert.DoesNotContain(CompilerErrors("using Abyss.Core;\n" + declared), error => error.Id.StartsWith("CS", StringComparison.Ordinal) && error.Id != "CS8618");
    }

    /// <summary>A settings struct that holds a list is told which member holds it, and to be a class.</summary>
    [Fact]
    public void ASettingsStructHoldingAListIsToldToBeAClass()
    {
        const string source = """
            using System.Collections.Generic;
            using Abyss.Core;
            [ProjectSettings("Shop")]
            public partial struct ShopSettings { public float Volume; public List<string> Products { get; set; } }
            """;

        CSharpGeneratorDriver
            .Create(new ComponentGenerator())
            .RunGeneratorsAndUpdateCompilation(Compilation(source), out _, out ImmutableArray<Diagnostic> diagnostics);
        Diagnostic said = Assert.Single(diagnostics);
        Assert.Equal(("ABYSS045", DiagnosticSeverity.Error), (said.Id, said.Severity));
        string message = said.GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains("'Products' is System.Collections.Generic.List<string>", message, StringComparison.Ordinal);
        Assert.Contains("Make ShopSettings a class", message, StringComparison.Ordinal);
    }

    private static SettingsShape ShapeOf(Assembly game, string type) =>
        (SettingsShape)game.GetType(type, throwOnError: true)!.GetProperty("AbyssShape")!.GetValue(null)!;

    /// <summary>Runs the generator over the source and, where asked, compiles and loads the result.</summary>
    private static (Assembly Game, string Generated, IReadOnlyList<Diagnostic> Diagnostics) Build(string source, bool emit = true)
    {
        CSharpCompilation compilation = Compilation(source);
        GeneratorDriver driver = CSharpGeneratorDriver
            .Create(new SettingsGenerator())
            .RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out _);
        GeneratorRunResult run = driver.GetRunResult().Results.Single();
        string generated = string.Join("\n", run.GeneratedSources.Select(found => found.SourceText.ToString()));
        List<Diagnostic> diagnostics = [.. run.Diagnostics];
        if (!emit)
        {
            return (null!, generated, diagnostics);
        }

        using var image = new MemoryStream();
        Microsoft.CodeAnalysis.Emit.EmitResult emitted = output.Emit(image);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics) + "\n" + generated);
        return (Assembly.Load(image.ToArray()), generated, diagnostics);
    }

    /// <summary>What the compiler says about the source with the generator's output added to it.</summary>
    private static List<Diagnostic> CompilerErrors(string source)
    {
        CSharpGeneratorDriver
            .Create(new SettingsGenerator())
            .RunGeneratorsAndUpdateCompilation(Compilation(source), out Compilation output, out _);
        return [.. output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)];
    }

    private static CSharpCompilation Compilation(string source) => CSharpCompilation.Create(
        assemblyName: "SettingsClassGeneratorTests" + Guid.NewGuid().ToString("N"),
        syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
        references: MetadataReferences,
        options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Enable));

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(ProjectSettingsAttribute).Assembly;
        _ = typeof(JsonElement).Assembly;
        _ = typeof(Vector3).Assembly;
        _ = typeof(Microsoft.CSharp.RuntimeBinder.Binder).Assembly;

        return [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
    }
}
