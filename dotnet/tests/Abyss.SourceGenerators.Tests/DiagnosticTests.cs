using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// Checks that the generator refuses signatures it cannot honor, and says why.
/// </summary>
/// <remarks>
/// These matter more than the usual generator test. A mis-declared access is not caught by
/// anything downstream - the conflict analysis trusts the declaration, so a system that claims to
/// read a component and then writes it is invisible to every later check. Whatever the compiler
/// can see, the compiler has to refuse.
/// </remarks>
public sealed class DiagnosticTests
{
    [Fact]
    public void AValidSystemProducesNoDiagnostics()
    {
        ImmutableArray<Diagnostic> diagnostics = Run("""
            using System.Runtime.CompilerServices;
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                private static void Move(ref Position position, in Velocity velocity) { }
            }

            public struct Position { public float X; }
            public struct Velocity { public float X; }
            """);

        Assert.Empty(diagnostics);
    }

    /// <summary>
    /// The per-entity call does not inline at the JIT's default budget, and the resulting cliff -
    /// measured at 5x over 500,000 entities - is invisible without a profiler. A warning is the
    /// only place that cost becomes discoverable.
    /// </summary>
    [Fact]
    public void APerEntitySystemWithoutAggressiveInliningIsWarnedAbout()
    {
        AssertReports("ABYSS010", """
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                private static void Move(ref Position position) { }
            }

            public struct Position { public float X; }
            """);
    }

    /// <summary>
    /// The advice is about a per-entity call, so the per-chunk form - where the call happens once
    /// per chunk and costs nothing - must not be nagged.
    /// </summary>
    [Fact]
    public void ThePerChunkFormIsNotWarnedAboutInlining()
    {
        ImmutableArray<Diagnostic> diagnostics = Run("""
            using System;
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                private static void Move(Span<Position> positions) { }
            }

            public struct Position { public float X; }
            """);

        Assert.DoesNotContain(diagnostics, d => d.Id == "ABYSS010");
    }

    /// <summary>
    /// The inlining advice is advisory, so unlike the errors it must not suppress the generated
    /// code - the system works, it is only slower than it needs to be.
    /// </summary>
    [Fact]
    public void TheInliningWarningStillGeneratesCode()
    {
        (ImmutableArray<Diagnostic> diagnostics, int generatedFiles) = RunFull("""
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                private static void Move(ref Position position) { }
            }

            public struct Position { public float X; }
            """);

        Assert.Contains(diagnostics, d => d.Id == "ABYSS010");
        Assert.Equal(1, generatedFiles);
    }

    [Fact]
    public void NonStaticMethodsAreRejected()
    {
        AssertReports("ABYSS001", """
            using Abyss.Core;

            public partial class Systems
            {
                [AbyssSystem]
                private void Move(ref Position position) { }
            }

            public struct Position { public float X; }
            """);
    }

    [Fact]
    public void NonPartialContainingTypesAreRejected()
    {
        AssertReports("ABYSS002", """
            using Abyss.Core;

            public static class Systems
            {
                [AbyssSystem]
                private static void Move(ref Position position) { }
            }

            public struct Position { public float X; }
            """);
    }

    /// <summary>
    /// Every enclosing type has to be reopened by the generated file, not only the innermost one.
    /// </summary>
    [Fact]
    public void NonPartialOuterTypesAreAlsoRejected()
    {
        AssertReports("ABYSS002", """
            using Abyss.Core;

            public static class Outer
            {
                public static partial class Inner
                {
                    [AbyssSystem]
                    private static void Move(ref Position position) { }
                }
            }

            public struct Position { public float X; }
            """);
    }

    /// <summary>A record the systems are inside is reopened as a record, as C# takes no class declaration of one.</summary>
    [Fact]
    public void SystemsInsideARecordAreReopenedAsARecord()
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "GeneratorTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(
                """
                using Abyss.Core;

                public partial record Holder
                {
                    public static partial class Systems
                    {
                        [AbyssSystem]
                        private static void Move(ref Position position) { }
                    }
                }

                public struct Position { public float X; }
                """,
                new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));

        CSharpGeneratorDriver.Create(new SystemGenerator()).RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out _);

        // CS0261: the partial declarations of a type are not all of one kind. This harness runs no
        // component generator, so what the system reads of Position is not there either.
        Assert.DoesNotContain(output.GetDiagnostics(), diagnostic => diagnostic.Id == "CS0261");
    }

    [Fact]
    public void ADuplicatedComponentIsRejected()
    {
        AssertReports("ABYSS003", """
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                private static void Move(ref Position a, in Position b) { }
            }

            public struct Position { public float X; }
            """);
    }

    /// <summary>
    /// The engine never runs a destructor for a component, so one owning managed state would
    /// leak it. The <c>unmanaged</c> rule is enforced at the API by a generic constraint; here it
    /// has to be checked by hand, because the parameter is an ordinary <c>ref</c>.
    /// </summary>
    [Fact]
    public void AManagedComponentIsRejected()
    {
        AssertReports("ABYSS004", """
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                private static void Move(ref Managed value) { }
            }

            public struct Managed { public string Name; }
            """);
    }

    [Fact]
    public void MixingPerEntityAndPerChunkParametersIsRejected()
    {
        AssertReports("ABYSS005", """
            using System;
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                private static void Move(ref Position position, ReadOnlySpan<Velocity> velocities) { }
            }

            public struct Position { public float X; }
            public struct Velocity { public float X; }
            """);
    }

    /// <summary>A parameter of no form a system takes is refused, the message naming every form it does take.</summary>
    [Fact]
    public void AnUnrecognizedParameterIsRejected()
    {
        Diagnostic reported = Assert.Single(Run("""
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                private static void Move(ref Position position, int count) { }
            }

            public struct Position { public float X; }
            """), d => d.Id == "ABYSS006");
        string message = reported.GetMessage();
        foreach (string form in (string[])["'ref T' or 'in T'", "'Span<T>' or 'ReadOnlySpan<T>'", "'DynamicList<T>'", "'ListColumn<T>'", "'ChildrenView'", "'NameColumn'", "'Res<T>' or 'ResMut<T>' for a resource", "'in SystemContext'"])
        {
            Assert.Contains(form, message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void GenericSystemsAreRejected()
    {
        AssertReports("ABYSS007", """
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                private static void Move<T>(ref Position position) { }
            }

            public struct Position { public float X; }
            """);
    }

    /// <summary>
    /// A system touching only resources is legitimate - a clock advancing, say - even though it
    /// has no components and therefore no entities to iterate.
    /// </summary>
    [Fact]
    public void AResourceOnlySystemIsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = Run("""
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                private static void Advance(ResMut<Clock> clock, in SystemContext context) { }
            }

            public struct Clock { public double Elapsed; }
            """);

        Assert.Empty(diagnostics);
    }

    /// <summary>
    /// Resources use wrapper types rather than an attribute, because nothing about `in Gravity`
    /// says whether a component or a resource is meant - and guessing would silently declare the
    /// wrong access.
    /// </summary>
    [Fact]
    public void ResourceWrappersAreNotTreatedAsComponents()
    {
        ImmutableArray<Diagnostic> diagnostics = Run("""
            using System.Runtime.CompilerServices;
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                private static void Apply(ref Velocity velocity, Res<Gravity> gravity) { }
            }

            public struct Velocity { public float Y; }
            public struct Gravity { public float Strength; }
            """);

        // Gravity appears once as a resource and Velocity once as a component, so nothing is a
        // duplicate and nothing is an unrecognized parameter.
        Assert.Empty(diagnostics);
    }

    [Fact]
    public void AManagedResourceIsRejected()
    {
        AssertReports("ABYSS004", """
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                private static void Use(Res<Managed> value) { }
            }

            public struct Managed { public string Name; }
            """);
    }

    /// <summary>
    /// A system taking nothing is refused, saying what it could take; one of resources alone is not,
    /// nor one of the context alone, which reads messages and records commands.
    /// </summary>
    [Fact]
    public void ASystemTakingNothingIsRejected()
    {
        Diagnostic reported = Assert.Single(Run("""
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                private static void Move() { }
            }
            """), d => d.Id == "ABYSS008");
        Assert.Contains("no component, no resource and no context", reported.GetMessage(), StringComparison.Ordinal);

        Assert.DoesNotContain(Run("""
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                private static void Listen(in SystemContext context) { }
            }
            """), d => d.Severity == DiagnosticSeverity.Error);

        Assert.DoesNotContain(Run("""
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                private static void Tick(ResMut<Clock> clock) { }
            }

            public struct Clock { public float Seconds; }
            """), d => d.Id == "ABYSS008");
    }

    [Fact]
    public void ANonVoidSystemIsRejected()
    {
        AssertReports("ABYSS009", """
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                private static int Move(ref Position position) => 0;
            }

            public struct Position { public float X; }
            """);
    }

    [Fact]
    public void TheChunkFormIsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = Run("""
            using System;
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                private static void Move(
                    Span<Position> positions,
                    ReadOnlySpan<Velocity> velocities,
                    in SystemContext context) { }
            }

            public struct Position { public float X; }
            public struct Velocity { public float X; }
            """);

        Assert.Empty(diagnostics);
    }

    /// <summary>
    /// A rejected system must not also emit code: the generated file would reference a signature
    /// the generator already said it could not honor, burying the real diagnostic under a pile
    /// of consequential compile errors.
    /// </summary>
    [Fact]
    public void ARejectedSystemGeneratesNoSource()
    {
        (ImmutableArray<Diagnostic> diagnostics, int generatedFiles) = RunFull("""
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                private static void Move(ref Position position, int count) { }
            }

            public struct Position { public float X; }
            """);

        Assert.NotEmpty(diagnostics);
        Assert.Equal(0, generatedFiles);
    }

    [Fact]
    public void AValidSystemGeneratesOneFile()
    {
        (ImmutableArray<Diagnostic> diagnostics, int generatedFiles) = RunFull("""
            using System.Runtime.CompilerServices;
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                private static void Move(ref Position position) { }
            }

            public struct Position { public float X; }
            """);

        Assert.Empty(diagnostics);
        Assert.Equal(1, generatedFiles);
    }

    /// <summary>
    /// A parallel system reading components and a resource, and its context's time, is a system
    /// like any other.
    /// </summary>
    [Fact]
    public void AParallelSystemIsAccepted()
    {
        (ImmutableArray<Diagnostic> diagnostics, int generatedFiles) = RunFull("""
            using System.Runtime.CompilerServices;
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem(Parallel = true)]
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                private static void Move(ref Position position, Res<Gravity> gravity, in SystemContext context)
                {
                    position.X += gravity.Value.Strength * context.DeltaTime;
                }
            }

            public struct Position { public float X; }
            public struct Gravity { public float Strength; }
            """);

        Assert.Empty(diagnostics);
        Assert.Equal(1, generatedFiles);
    }

    /// <summary>Its slices would write the resource from several threads at once.</summary>
    [Fact]
    public void AParallelSystemWritingAResourceIsRejected()
    {
        AssertReports("ABYSS016", """
            using System.Runtime.CompilerServices;
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem(Parallel = true)]
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                private static void Move(ref Position position, ResMut<Gravity> gravity) { }
            }

            public struct Position { public float X; }
            public struct Gravity { public float Strength; }
            """);
    }

    /// <summary>The same system, not parallel, writes its resource as any system may.</summary>
    [Fact]
    public void ASystemNotParallelMayWriteAResourceAndRecord()
    {
        ImmutableArray<Diagnostic> diagnostics = Run("""
            using System.Runtime.CompilerServices;
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem(Parallel = false)]
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                private static void Move(ref Position position, ResMut<Gravity> gravity, in SystemContext context)
                {
                    _ = context.Commands;
                }
            }

            public struct Position { public float X; }
            public struct Gravity { public float Strength; }
            """);

        Assert.Empty(diagnostics);
    }

    /// <summary>A system of resources alone has no chunks to cut into slices.</summary>
    [Fact]
    public void AParallelSystemWithoutComponentsIsRejected()
    {
        AssertReports("ABYSS017", """
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem(Parallel = true)]
                private static void Tick(Res<Gravity> gravity) { }
            }

            public struct Gravity { public float Strength; }
            """);
    }

    /// <summary>
    /// What a slice's context refuses when it runs is refused where it is written, at the line
    /// that uses it.
    /// </summary>
    [Theory]
    [InlineData("_ = context.Commands;", "Commands")]
    [InlineData("_ = context.Gizmos;", "Gizmos")]
    [InlineData("_ = context.Assets;", "Assets")]
    [InlineData("_ = context.Scenes;", "Scenes")]
    [InlineData("_ = context.Services;", "Services")]
    [InlineData("_ = context.Events<Position>();", "Events")]
    [InlineData("_ = context.ResourceMut<Position>(0);", "ResourceMut")]
    [InlineData("_ = context.Text(\"Hi\");", "Text")]
    [InlineData("_ = context.TextOf(default);", "TextOf")]
    [InlineData("_ = context.Localization;", "Localization")]
    [InlineData("_ = context.Input;", "Input")]
    [InlineData("_ = context.InputOf(1);", "InputOf")]
    [InlineData("context.ForEachChunkParallel(null!);", "ForEachChunkParallel")]
    public void AParallelSystemUsingWhatChangesTheWorldIsRejected(string line, string member)
    {
        string source = $$"""
            using System.Runtime.CompilerServices;
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem(Parallel = true)]
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                private static void Move(ref Position position, in SystemContext context)
                {
                    {{line}}
                }
            }

            public struct Position { public float X; }
            """;

        Diagnostic reported = Assert.Single(Run(source), d => d.Id == "ABYSS018");
        Assert.Contains($"context.{member}", reported.GetMessage(), StringComparison.Ordinal);
        int at = source.IndexOf(line, StringComparison.Ordinal) + line.IndexOf("context", StringComparison.Ordinal);
        Assert.Equal(at, reported.Location.SourceSpan.Start);
    }

    /// <summary>
    /// The context is found by its parameter, whatever it is called, and nothing else with a
    /// member of the same name is mistaken for it.
    /// </summary>
    [Fact]
    public void TheContextIsKnownByItsParameter()
    {
        ImmutableArray<Diagnostic> diagnostics = Run("""
            using System.Runtime.CompilerServices;
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem(Parallel = true)]
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                private static void Move(ref Position position, in SystemContext frame)
                {
                    _ = Kept.Commands;
                    _ = frame.Gizmos;
                }
            }

            public static class Kept { public static int Commands; }
            public struct Position { public float X; }
            """);

        Diagnostic reported = Assert.Single(diagnostics);
        Assert.Equal("ABYSS018", reported.Id);
        Assert.Contains("context.Gizmos", reported.GetMessage(), StringComparison.Ordinal);
    }

    // -----------------------------------------------------------------------------------------
    // Harness
    // -----------------------------------------------------------------------------------------

    private static void AssertReports(string expectedId, string source)
    {
        ImmutableArray<Diagnostic> diagnostics = Run(source);

        Assert.True(
            diagnostics.Any(d => d.Id == expectedId),
            $"expected {expectedId}, got: {(diagnostics.IsEmpty
                ? "no diagnostics"
                : string.Join(", ", diagnostics.Select(d => d.Id)))}");
    }

    /// <summary>A system marked <c>Fixed</c> is added to the schedule's fixed systems, and one not to the schedule itself.</summary>
    [Fact]
    public void AFixedSystemIsAddedToTheSchedulesFixedSystems()
    {
        string generated = Generated("""
            using System.Runtime.CompilerServices;
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem(Fixed = true)]
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                private static void Fall(ref Velocity velocity, in SystemContext context) => velocity.Y -= context.DeltaTime;

                [AbyssSystem]
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                private static void Move(ref Velocity velocity) => velocity.Y += 1f;
            }

            public struct Velocity { public float Y; }
            """);

        Assert.Single(System.Text.RegularExpressions.Regex.Matches(generated, @"return schedule\.Fixed\.Add\("));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(generated, @"return schedule\.Add\("));
        Assert.Contains("among the schedule's fixed systems", generated, StringComparison.Ordinal);
        Assert.True(
            generated.IndexOf("AddFall", StringComparison.Ordinal) < generated.IndexOf("schedule.Fixed.Add(", StringComparison.Ordinal),
            "the fixed one is Fall's");
    }

    /// <summary>
    /// A fixed system marked <c>Predicted</c> is added to the schedule's fixed systems and made a predicted one there; one
    /// not fixed, or an input system, is refused, as only fixed systems run again over the steps a correction asks for.
    /// </summary>
    [Fact]
    public void APredictedSystemIsAFixedOneMadePredicted()
    {
        string generated = Generated("""
            using System.Runtime.CompilerServices;
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem(Fixed = true, Predicted = true)]
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                private static void Run(ref Id id, in SystemContext context) => id.Y += context.DeltaTime;
            }

            public struct Id { public float Y; }
            """);

        Assert.Contains("global::Abyss.Core.SystemId id = schedule.Fixed.Add(", generated, StringComparison.Ordinal);
        Assert.Contains("schedule.Fixed.Predict(id);", generated, StringComparison.Ordinal);
        Assert.Contains("as a predicted one", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("global::Abyss.Core.ComponentType<Id> id,", generated, StringComparison.Ordinal);

        foreach (string flags in (string[])["Predicted = true", "Input = true, Fixed = true, Predicted = true"])
        {
            Diagnostic refused = Assert.Single(Run($$"""
                using System.Runtime.CompilerServices;
                using Abyss.Core;

                public static partial class Systems
                {
                    [AbyssSystem({{flags}})]
                    [MethodImpl(MethodImplOptions.AggressiveInlining)]
                    private static void Run(ref Velocity velocity) => velocity.Y += 1f;
                }

                public struct Velocity { public float Y; }
                """), diagnostic => diagnostic.Id == "ABYSS079");
            Assert.Equal(DiagnosticSeverity.Error, refused.Severity);
        }
    }

    /// <summary>
    /// A system marked <c>Input</c> is added to the schedule's input systems, and may touch no component, as it reads
    /// the devices and sets the step's inputs; one touching a component may too.
    /// </summary>
    [Fact]
    public void AnInputSystemIsAddedToTheSchedulesInputSystems()
    {
        Assert.DoesNotContain(Run("""
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem(Input = true)]
                private static void Steer(in SystemContext context) { }
            }
            """), d => d.Severity == DiagnosticSeverity.Error);

        string generated = Generated("""
            using System.Runtime.CompilerServices;
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem(Input = true)]
                private static void Steer(in SystemContext context) { }

                [AbyssSystem(Input = true, Fixed = true)]
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                private static void Aim(in Velocity velocity, in SystemContext context) { }
            }

            public struct Velocity { public float Y; }
            """);

        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(generated, @"return schedule\.Input\.Add\(").Count);
        Assert.DoesNotContain("schedule.Fixed.Add(", generated, StringComparison.Ordinal);
        Assert.Contains("among the schedule's input systems", generated, StringComparison.Ordinal);
    }

    /// <summary>
    /// A system takes Bevy's children and names through views of their own, a row's and a chunk's,
    /// on several threads too: each is asked for as Bevy describes it, a layout read, and given
    /// from the chunk's own accessor; one taken twice is one component twice.
    /// </summary>
    [Fact]
    public void ASystemTakesChildrenAndNames()
    {
        string source = Generated("""
            using System;
            using System.Runtime.CompilerServices;
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem(Parallel = true)]
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                private static void Lead(ref Squad squad, ChildrenView children, NameView name) { }

                [AbyssSystem]
                private static void LeadChunked(Span<Squad> squads, ChildrenColumn children, NameColumn names) { }
            }

            public struct Squad { public int Members; }
            """);

        Assert.Contains("global::Abyss.Core.ComponentLayout children,", source, StringComparison.Ordinal);
        Assert.Contains("global::Abyss.Core.ComponentLayout name,", source, StringComparison.Ordinal);
        Assert.Contains(".Write(), children.Read(), name.Read()]", source, StringComparison.Ordinal);
        Assert.Contains("var column1 = chunk.GetChildren(1);", source, StringComparison.Ordinal);
        Assert.Contains("var column2 = chunk.GetNames(2);", source, StringComparison.Ordinal);
        Assert.Contains("Lead(ref column0[i], column1[i], column2[i]);", source, StringComparison.Ordinal);
        Assert.Contains("LeadChunked(chunk.GetSpan<global::Squad>(0), chunk.GetChildren(1), chunk.GetNames(2));", source, StringComparison.Ordinal);

        ImmutableArray<Diagnostic> twice = Run("""
            using System.Runtime.CompilerServices;
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem]
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                private static void Twice(ChildrenView first, ChildrenView second) { }
            }
            """);
        Assert.Equal("ABYSS003", Assert.Single(twice).Id);
    }

    /// <summary>
    /// An edit to another file leaves each system's result as it was, so a code editor running the
    /// generator at each keystroke does not write the system's code again.
    /// </summary>
    [Fact]
    public void AnEditElsewhereLeavesTheSystemsResultUnchanged()
    {
        var parse = new CSharpParseOptions(LanguageVersion.Latest);
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "GeneratorTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(
                """
                using Abyss.Core;

                public static partial class Systems
                {
                    [AbyssSystem]
                    private static void Move(ref Position position) { }
                }

                public struct Position { public float X; }
                """,
                parse)],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new SystemGenerator().AsSourceGenerator()],
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
        driver = driver.RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("public static class Elsewhere { }", parse)));

        IncrementalGeneratorRunStep step = Assert.Single(driver.GetRunResult().Results[0].TrackedSteps["Systems"]);
        Assert.All(step.Outputs, output => Assert.Contains(output.Reason, (IncrementalStepRunReason[])[IncrementalStepRunReason.Cached, IncrementalStepRunReason.Unchanged]));
    }

    /// <summary>A system's name is written into its registration as a literal of it, a tab and a line break too.</summary>
    [Fact]
    public void ASystemsNameIsWrittenAsALiteral()
    {
        string generated = Generated("""
            using System.Runtime.CompilerServices;
            using Abyss.Core;

            public static partial class Systems
            {
                [AbyssSystem(Name = "Move\tfast\nnow")]
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                private static void Move(ref Position position) { }
            }

            public struct Position { public float X; }
            """);

        Assert.Contains("\"Move\\tfast\\nnow\"", generated, StringComparison.Ordinal);
    }

    /// <summary>What the generator writes for a source, every file of it.</summary>
    private static string Generated(string source)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "GeneratorTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(new SystemGenerator()).RunGenerators(compilation);
        return string.Join("\n", driver.GetRunResult().GeneratedTrees.Select(tree => tree.GetText().ToString()));
    }

    private static ImmutableArray<Diagnostic> Run(string source) => RunFull(source).Diagnostics;

    private static (ImmutableArray<Diagnostic> Diagnostics, int GeneratedFiles) RunFull(string source)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "GeneratorTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));

        GeneratorDriver driver = CSharpGeneratorDriver
            .Create(new SystemGenerator())
            .RunGeneratorsAndUpdateCompilation(compilation, out _, out ImmutableArray<Diagnostic> diagnostics);

        GeneratorDriverRunResult result = driver.GetRunResult();
        return (diagnostics, result.GeneratedTrees.Length);
    }

    /// <summary>
    /// Everything currently loaded, which includes Abyss.Core and the framework.
    /// </summary>
    /// <remarks>
    /// Cruder than listing the exact references, but it keeps the harness from needing
    /// maintenance every time the generator learns about another type.
    /// </remarks>
    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        // Abyss.Core is not loaded until something touches it, and it has to be present before
        // the assembly list is enumerated - a static constructor would run too late, since field
        // initializers execute first.
        _ = typeof(Abyss.Core.AbyssSystemAttribute).Assembly;

        return [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && !string.IsNullOrWhiteSpace(assembly.Location))
            .Select(assembly => (MetadataReference)MetadataReference.CreateFromFile(assembly.Location))];
    }
}
