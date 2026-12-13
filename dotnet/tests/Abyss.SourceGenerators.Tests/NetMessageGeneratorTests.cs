using System.Reflection;
using Abyss.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// <c>[NetMessage]</c> and <c>[NetInput]</c>: a struct of a game's made a network message - its number and its channel -
/// or a player's input by the generator, compiled and run here; and what cannot be one refused, and what the other side
/// would misread warned of.
/// </summary>
public sealed class NetMessageGeneratorTests
{
    /// <summary>
    /// A message's number is made of its full name, the same in every build of the game and another for another
    /// message; its channel is the one it says, surely and in order where it says none.
    /// </summary>
    [Fact]
    public void AMessageHasANumberAndAChannel()
    {
        (Assembly game, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build("""
            using Abyss.Core;
            namespace Game;

            [NetMessage]
            public partial struct ChatLine { public FixedText64 Text; }

            [NetMessage(Channel = NetChannel.Unreliable)]
            public partial struct Moved { public System.Numerics.Vector3 Position; }

            public partial class Outer
            {
                [NetMessage(Channel = NetChannel.Reliable)]
                public partial struct Picked { public int Item; }
            }
            """);

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);
        Assert.Equal((Fnv1a("Game.ChatLine"), NetChannel.ReliableOrdered), Read(game, "Game.ChatLine"));
        Assert.Equal((Fnv1a("Game.Moved"), NetChannel.Unreliable), Read(game, "Game.Moved"));
        Assert.Equal((Fnv1a("Game.Outer.Picked"), NetChannel.Reliable), Read(game, "Game.Outer+Picked"));
        Assert.NotEqual(Read(game, "Game.ChatLine").Id, Read(game, "Game.Moved").Id);
        Assert.Contains("partial struct ChatLine : global::Abyss.Core.INetMessage", generated, StringComparison.Ordinal);
    }

    /// <summary>A struct that is not partial, or is generic, is refused: the build cannot make it a message.</summary>
    [Fact]
    public void AStructTheBuildCannotOpenIsRefused()
    {
        (_, _, IReadOnlyList<Diagnostic> diagnostics) = Build(
            """
            using Abyss.Core;
            [NetMessage] public struct Closed { public int Value; }
            [NetMessage] public partial struct Kind<T> where T : unmanaged { public T Value; }
            """,
            emit: false);

        Assert.Equal(2, diagnostics.Count(diagnostic => diagnostic.Id == "ABYSS073"));
    }

    /// <summary>A message holding a reference - a string - is refused: a message crosses as its bytes.</summary>
    [Fact]
    public void AMessageHoldingAReferenceIsRefused()
    {
        (_, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build(
            """
            using Abyss.Core;
            [NetMessage] public partial struct Said { public string Text; }
            """,
            emit: false);

        Diagnostic refused = Assert.Single(diagnostics, diagnostic => diagnostic.Id == "ABYSS074");
        Assert.Contains("'Said' holds a reference", refused.GetMessage(), StringComparison.Ordinal);
        Assert.Empty(generated);
    }

    /// <summary>
    /// A field holding a number that means something only in this running copy of the game - an entity, a mesh made as
    /// it runs, a plain number marked so, one inside a struct of the game's - is warned of, and the message still made.
    /// </summary>
    [Fact]
    public void ALocalNumberInAMessageIsWarnedOf()
    {
        (Assembly game, _, IReadOnlyList<Diagnostic> diagnostics) = Build("""
            using Abyss.Core;
            public struct Aim { public EntityRef At; public float Strength; }

            [NetMessage]
            public partial struct Attack
            {
                public EntityRef Target;
                public MeshId Shape;
                [ProcessLocal] public ulong Cached;
                public Aim Aim;
                public NetPlayer By;
                public int Damage;
            }
            """);

        string[] warned = [.. diagnostics.Where(diagnostic => diagnostic.Id == "ABYSS075").Select(diagnostic => diagnostic.GetMessage())];
        Assert.Equal(4, warned.Length);
        Assert.Contains(warned, message => message.StartsWith("'Target' in Attack holds a Abyss.Core.EntityRef", StringComparison.Ordinal));
        Assert.Contains(warned, message => message.StartsWith("'Shape' in Attack", StringComparison.Ordinal));
        Assert.Contains(warned, message => message.StartsWith("'Cached' in Attack", StringComparison.Ordinal));
        Assert.Contains(warned, message => message.StartsWith("'Aim.At' in Attack", StringComparison.Ordinal));
        Assert.Equal(Fnv1a("Attack"), Read(game, "Attack").Id);
    }

    /// <summary>
    /// A component a server copies to its players crosses as its bytes too, so a local number in it is warned of as one
    /// in a message is; what every copy knows is not, nor an entity, which replication names as its copy.
    /// </summary>
    [Fact]
    public void ALocalNumberInAReplicatedComponentIsWarnedOf()
    {
        (_, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build("""
            using Abyss.Core;

            [Replicated]
            public partial struct Turret
            {
                public EntityRef Target;
                public MeshId Barrel;
                public NetPlayer Owner;
                public float Heat;
            }
            """, emit: false);

        Diagnostic warned = Assert.Single(diagnostics, diagnostic => diagnostic.Id == "ABYSS076");
        Assert.StartsWith("'Barrel' in Turret holds a Abyss.Core.MeshId", warned.GetMessage(), StringComparison.Ordinal);
        Assert.Equal(DiagnosticSeverity.Warning, warned.Severity);
        Assert.DoesNotContain("ABYSS075", diagnostics.Select(diagnostic => diagnostic.Id));
        Assert.Empty(generated);
    }

    /// <summary>
    /// A struct marked <c>[NetInput]</c> is made an <c>INetInput</c>, which <c>SetInput</c> takes, inside its own types
    /// too; a local number in it is warned of as one in a replicated component is, an entity not.
    /// </summary>
    [Fact]
    public void AnInputIsMadeOneAndALocalNumberInItWarnedOf()
    {
        (Assembly game, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build("""
            using Abyss.Core;
            namespace Game;

            [NetInput]
            public partial struct Steer { public System.Numerics.Vector2 Move; public bool Jump; public EntityRef Aimed; }

            public partial class Outer
            {
                [NetInput]
                public partial struct Aim { public float Yaw; public MeshId Picked; }
            }
            """);

        Assert.True(typeof(INetInput).IsAssignableFrom(game.GetType("Game.Steer", throwOnError: true)));
        Assert.True(typeof(INetInput).IsAssignableFrom(game.GetType("Game.Outer+Aim", throwOnError: true)));
        Assert.Contains("partial struct Steer : global::Abyss.Core.INetInput", generated, StringComparison.Ordinal);
        Diagnostic warned = Assert.Single(diagnostics, diagnostic => diagnostic.Id == "ABYSS077");
        Assert.StartsWith("'Picked' in Aim holds a Abyss.Core.MeshId", warned.GetMessage(), StringComparison.Ordinal);
        Assert.Equal(DiagnosticSeverity.Warning, warned.Severity);
    }

    /// <summary>An input that is not partial, or is generic, is refused: the build cannot make it one.</summary>
    [Fact]
    public void AnInputTheBuildCannotOpenIsRefused()
    {
        (_, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build(
            """
            using Abyss.Core;
            [NetInput] public struct Closed { public int Value; }
            [NetInput] public partial struct Kind<T> where T : unmanaged { public T Value; }
            """,
            emit: false);

        Assert.Equal(2, diagnostics.Count(diagnostic => diagnostic.Id == "ABYSS078"));
        Assert.Empty(generated);
    }

    private static (ulong Id, NetChannel Channel) Read(Assembly game, string type)
    {
        Type message = game.GetType(type, throwOnError: true)!;
        MethodInfo read = typeof(NetMessageGeneratorTests).GetMethod(nameof(ReadOf), BindingFlags.NonPublic | BindingFlags.Static)!;
        return ((ulong, NetChannel))read.MakeGenericMethod(message).Invoke(null, null)!;
    }

    private static (ulong Id, NetChannel Channel) ReadOf<T>()
        where T : unmanaged, INetMessage => (T.NetMessageId, T.NetMessageChannel);

    /// <summary>FNV-1a, 64 bits, of a full name's UTF-16: what the generator makes a message's number of.</summary>
    private static ulong Fnv1a(string text)
    {
        ulong hash = 14695981039346656037UL;
        foreach (char c in text)
        {
            hash = (hash ^ (byte)c) * 1099511628211UL;
            hash = (hash ^ (byte)(c >> 8)) * 1099511628211UL;
        }

        return hash;
    }

    /// <summary>Runs the generator over the source and, where asked, compiles and loads the result.</summary>
    private static (Assembly Game, string Generated, IReadOnlyList<Diagnostic> Diagnostics) Build(string source, bool emit = true)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "NetMessageGeneratorTests" + Guid.NewGuid().ToString("N"),
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));

        GeneratorDriver driver = CSharpGeneratorDriver
            .Create(new NetMessageGenerator())
            .RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out _);
        GeneratorRunResult run = driver.GetRunResult().Results.Single();
        string generated = string.Join("\n", run.GeneratedSources.Select(found => found.SourceText.ToString()));
        List<Diagnostic> diagnostics = [.. run.Diagnostics];
        if (!emit)
        {
            return (null!, generated, diagnostics);
        }

        diagnostics.AddRange(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        using var image = new MemoryStream();
        Microsoft.CodeAnalysis.Emit.EmitResult emitted = output.Emit(image);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics) + "\n" + generated);
        return (Assembly.Load(image.ToArray()), generated, diagnostics);
    }

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(NetMessageAttribute).Assembly;
        _ = typeof(System.Numerics.Vector3).Assembly;

        return [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
    }
}
