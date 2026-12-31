using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// A game's <c>Fields</c>: its components' fields a tween moves, each typed by what it holds and named as a clip's
/// curves name it, beside the engine's, passed on; game code reaching both compiles, and a field of the wrong type
/// does not.
/// </summary>
public sealed class FieldsGeneratorTests
{
    private const string Game = """
        using System.Numerics;
        using Abyss.Core;

        namespace Space.Game;

        [AbyssComponent]
        public partial struct Wobble
        {
            public float Speed;
            public int Turns;
            public Vector3 Offset;
            public Vector2 Drift;
            public Quaternion Aim;
            public bool Shaking;
            public Color Tint;
            public Side Facing;
            public EntityRef Target;
            public ulong Seed;
            public FixedList32<Vector2> Path;
        }

        public enum Side
        {
            Left,
            Right,
        }

        [AbyssComponent]
        public partial struct Transform
        {
            public float Spin;
        }
        """;

    /// <summary>
    /// A number is a <c>float</c> by its full name, vectors and a color are their parts, a turn
    /// whole; a flag, an enum, an entity, a 64-bit number and a list are none; the engine's components come too, but
    /// one the game calls as one of its own.
    /// </summary>
    [Fact]
    public void AGamesFieldsAreTypedAndNamedAsCurvesNameThem()
    {
        (Compilation output, string generated) = Run(Game, isGame: true);

        Assert.Contains("namespace Space.Game;", generated, StringComparison.Ordinal);
        Assert.Contains("internal static global::Abyss.Core.Field<float> Speed { get; } = global::Abyss.Core.Field<float>.Of(\"Space.Game.Wobble.Speed\");", generated, StringComparison.Ordinal);
        Assert.Contains("Field<float> Turns", generated, StringComparison.Ordinal);
        Assert.Contains("Field<global::System.Numerics.Vector3>.Of(\"Space.Game.Wobble.Offset.X\\nSpace.Game.Wobble.Offset.Y\\nSpace.Game.Wobble.Offset.Z\");", generated, StringComparison.Ordinal);
        Assert.Contains("Field<global::System.Numerics.Vector2> Drift", generated, StringComparison.Ordinal);
        Assert.Contains("Field<global::System.Numerics.Quaternion>.Of(\"Space.Game.Wobble.Aim\");", generated, StringComparison.Ordinal);
        Assert.Contains("Field<global::Abyss.Core.Color>.Of(\"Space.Game.Wobble.Tint.R\\nSpace.Game.Wobble.Tint.G\\nSpace.Game.Wobble.Tint.B\\nSpace.Game.Wobble.Tint.A\");", generated, StringComparison.Ordinal);
        Assert.All(["Shaking", "Facing", "Target", "Seed", "Path"], left => Assert.DoesNotContain(left, generated, StringComparison.Ordinal));

        Assert.Contains("internal static global::Abyss.Core.Field<global::Abyss.Core.Color> Color => global::Abyss.Core.Fields.Sprite.Color;", generated, StringComparison.Ordinal);
        Assert.Contains("Field<float>.Of(\"Space.Game.Transform.Spin\")", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("global::Abyss.Core.Fields.Transform.Translation", generated, StringComparison.Ordinal);
        Assert.Empty(output.GetDiagnostics().Where(found => found.Severity == DiagnosticSeverity.Error));
    }

    /// <summary>Game code reaches the engine's fields and the game's through one <c>Fields</c>, each value typed by its field.</summary>
    [Fact]
    public void GameCodeReachesEitherThroughOneFields()
    {
        // Cut before the game's own Transform by its attribute, whatever line ends the checkout gave the source.
        int transform = Game.IndexOf("public partial struct Transform", StringComparison.Ordinal);
        string code = Game[..Game.LastIndexOf("[AbyssComponent]", transform, StringComparison.Ordinal)] + """

            internal static class Moves
            {
                internal static void Go(World world, ulong ship)
                {
                    world.Tween(ship, Fields.Wobble.Offset, to: new Vector3(1, 2, 3), seconds: 1f);
                    world.Tween(ship, Fields.Sprite.Color, to: Color.White, seconds: 1f);
                    world.Tween(ship, Fields.Wobble.Tint, to: Color.Hex("#FF8000"), seconds: 1f);
                    world.Tween(ship, Fields.Node.Width, to: UiLength.Percent(50), seconds: 1f);
                }
            }
            """;
        (Compilation output, _) = Run(code, isGame: true);
        Assert.Empty(output.GetDiagnostics().Where(found => found.Severity == DiagnosticSeverity.Error));

        (Compilation wrong, _) = Run(code.Replace("to: new Vector3(1, 2, 3)", "to: 1f", StringComparison.Ordinal), isGame: true);
        Assert.Contains(wrong.GetDiagnostics(), found => found.Severity == DiagnosticSeverity.Error);
    }

    /// <summary>The engine's own libraries and tests get no <c>Fields</c> of their own.</summary>
    [Fact]
    public void OnlyAGameOrAPackageHasOne()
    {
        (_, string generated) = Run(Game, isGame: false);
        Assert.Equal(string.Empty, generated);
    }

    /// <summary>
    /// A package says its components' fields in its assembly, and a game using it gets them in its <c>Fields</c> under
    /// their full names, as the package's curves name them: beside the engine's and the game's own of the same names,
    /// which keep theirs, and one internal to the package left out.
    /// </summary>
    [Fact]
    public void AGameGetsThePackagesItUsesFields()
    {
        const string package = """
            using System.Numerics;
            using Abyss.Core;

            namespace Space.Pack;

            [AbyssComponent]
            public partial struct Body
            {
                public Vector2 Velocity;
                public float Drag;
                public bool Asleep;
                public Color Tint;
            }

            [AbyssComponent]
            public partial struct Sprite
            {
                public float Glow;
            }

            [AbyssComponent]
            public partial struct Wobble
            {
                public float Lean;
            }

            [AbyssComponent]
            internal partial struct Hidden
            {
                public float Secret;
            }
            """;
        (Compilation packed, string said) = Run(package, isGame: false, isPackage: true, name: "Space.Pack");
        Assert.Empty(packed.GetDiagnostics().Where(found => found.Severity == DiagnosticSeverity.Error));
        Assert.Contains("[assembly: global::Abyss.Core.PackageFieldAttribute(typeof(global::Space.Pack.Body), \"Velocity\", typeof(global::System.Numerics.Vector2), \"Space.Pack.Body.Velocity.X\\nSpace.Pack.Body.Velocity.Y\")]", said, StringComparison.Ordinal);
        Assert.Contains("typeof(global::Abyss.Core.Color), \"Space.Pack.Body.Tint.R\\nSpace.Pack.Body.Tint.G\\nSpace.Pack.Body.Tint.B\\nSpace.Pack.Body.Tint.A\")]", said, StringComparison.Ordinal);
        Assert.Contains("internal static partial class Body", said, StringComparison.Ordinal);

        string code = Game + """

            internal static class Moves
            {
                internal static void Go(World world, ulong ship)
                {
                    world.Tween(ship, Fields.Space.Pack.Body.Velocity, to: Vector2.One, seconds: 1f);
                    world.Tween(ship, Fields.Space.Pack.Body.Drag, to: 2f, seconds: 1f);
                    world.Tween(ship, Fields.Space.Pack.Sprite.Glow, to: 2f, seconds: 1f);
                    world.Tween(ship, Fields.Space.Pack.Wobble.Lean, to: 2f, seconds: 1f);
                    world.Tween(ship, Fields.Sprite.Color, to: Color.White, seconds: 1f);
                    world.Tween(ship, Fields.Space.Pack.Body.Tint, to: Color.Black, seconds: 1f);
                    world.Tween(ship, Fields.Wobble.Speed, to: 2f, seconds: 1f);
                }
            }
            """;
        (Compilation output, string generated) = Run(code, isGame: true, uses: [packed.ToMetadataReference()]);

        Assert.Empty(output.GetDiagnostics().Where(found => found.Severity == DiagnosticSeverity.Error));
        Assert.Contains("/// <summary>The fields of <see cref=\"global::Space.Pack.Body\"/> a tween moves.</summary>", generated, StringComparison.Ordinal);
        Assert.Contains("internal static global::Abyss.Core.Field<global::System.Numerics.Vector2> Velocity { get; } = global::Abyss.Core.Field<global::System.Numerics.Vector2>.Of(\"Space.Pack.Body.Velocity.X\\nSpace.Pack.Body.Velocity.Y\");", generated, StringComparison.Ordinal);
        Assert.Contains("Field<float>.Of(\"Space.Pack.Body.Drag\")", generated, StringComparison.Ordinal);
        Assert.Contains("Field<float>.Of(\"Space.Pack.Sprite.Glow\")", generated, StringComparison.Ordinal);
        Assert.Contains("global::Abyss.Core.Fields.Sprite.Color", generated, StringComparison.Ordinal);
        Assert.Contains("Field<float>.Of(\"Space.Game.Wobble.Speed\")", generated, StringComparison.Ordinal);
        Assert.Contains("Field<float>.Of(\"Space.Pack.Wobble.Lean\")", generated, StringComparison.Ordinal);
        Assert.All(["Asleep", "Secret"], left => Assert.DoesNotContain(left, generated, StringComparison.Ordinal));
        Assert.DoesNotContain("PackageFieldAttribute", generated, StringComparison.Ordinal);
    }

    /// <summary>
    /// Two packages' components called the same are each under its own full name, so neither takes the other's, and a
    /// game's component called as a package's namespace begins is one class with it: code reaching all of them compiles.
    /// </summary>
    [Fact]
    public void PackagesComponentsCalledTheSameAreEachUnderItsFullName()
    {
        (Compilation acme, _) = Run("""
            using Abyss.Core;

            namespace Acme.Physics;

            [AbyssComponent]
            public partial struct Rigidbody
            {
                public float Mass;
            }
            """, isGame: false, isPackage: true, name: "Acme.Physics");
        (Compilation other, _) = Run("""
            using Abyss.Core;

            namespace Other.Physics;

            [AbyssComponent]
            public partial struct Rigidbody
            {
                public float Drag;
            }
            """, isGame: false, isPackage: true, name: "Other.Physics");

        string code = Game + """

            [AbyssComponent]
            public partial struct Acme
            {
                public float Shine;
            }

            internal static class Moves
            {
                internal static void Go(World world, ulong ship)
                {
                    world.Tween(ship, Fields.Acme.Physics.Rigidbody.Mass, to: 2f, seconds: 1f);
                    world.Tween(ship, Fields.Other.Physics.Rigidbody.Drag, to: 2f, seconds: 1f);
                    world.Tween(ship, Fields.Acme.Shine, to: 1f, seconds: 1f);
                }
            }
            """;
        (Compilation output, string generated) = Run(code, isGame: true, uses: [acme.ToMetadataReference(), other.ToMetadataReference()]);

        Assert.Empty(output.GetDiagnostics().Where(found => found.Severity == DiagnosticSeverity.Error));
        Assert.Contains("Field<float>.Of(\"Acme.Physics.Rigidbody.Mass\")", generated, StringComparison.Ordinal);
        Assert.Contains("Field<float>.Of(\"Other.Physics.Rigidbody.Drag\")", generated, StringComparison.Ordinal);
        Assert.Equal(2, generated.Split("internal static partial class Rigidbody").Length - 1);
    }

    private static (Compilation Output, string Generated) Run(string source, bool isGame, bool isPackage = false, string name = "FieldsGeneratorTests", MetadataReference[]? uses = null)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: name,
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: [.. MetadataReferences, .. uses ?? []],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, allowUnsafe: true));

        var global = new Dictionary<string, string> { ["build_property.RootNamespace"] = isPackage ? "Space.Pack" : "Space.Game" };
        if (isGame)
        {
            global["build_property.AbyssGame"] = "true";
        }

        if (isPackage)
        {
            global["build_property.AbyssPackage"] = "true";
        }

        GeneratorDriver driver = CSharpGeneratorDriver
            .Create([new FieldsGenerator().AsSourceGenerator(), new ComponentGenerator().AsSourceGenerator()], optionsProvider: new Options(global))
            .RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out _);
        GeneratorRunResult run = driver.GetRunResult().Results[0];
        return (output, string.Join("\n", run.GeneratedSources.Select(found => found.SourceText.ToString())));
    }

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(Abyss.Core.Fields).Assembly;

        return [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
    }

    private sealed class Options(Dictionary<string, string> global) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Values(global);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new Values([]);

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => new Values([]);
    }

    private sealed class Values(Dictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value) => values.TryGetValue(key, out value);
    }
}
