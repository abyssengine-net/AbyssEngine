using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// Checks what the component generator writes, and what it refuses to write.
/// </summary>
/// <remarks>
/// The property worth guarding is what the generated code <i>does not</i> contain: a number. Every
/// offset it emits is an expression that measures one at runtime, because the engine has no way to
/// check where a field really is - it can only check that a field fits - so a constant in this
/// output would be believed forever, including after somebody inserted a field above it.
/// </remarks>
public sealed class ComponentGeneratorTests
{
    private const string Velocity = """
        using System.Runtime.InteropServices;
        using Abyss.Core;

        namespace Game;

        [AbyssComponent]
        [StructLayout(LayoutKind.Sequential)]
        public partial struct Velocity
        {
            public float Speed;
            public bool Enabled;
        }
        """;

    /// <summary>An ordinary described component generates cleanly.</summary>
    [Fact]
    public void ADescribedComponentProducesNoDiagnostics()
    {
        (ImmutableArray<Diagnostic> diagnostics, string source) = Run(Velocity);

        Assert.Empty(diagnostics);
        Assert.Contains("partial struct Velocity", source);
    }

    /// <summary>
    /// An animation event's struct is described as a component's is, and registered as an event: by
    /// its type's name, or the one its attribute gives; and what is written compiles.
    /// </summary>
    [Fact]
    public void AnAnimationEventIsDescribedAndRegisteredAsOne()
    {
        const string Footstep = """
            using Abyss.Core;
            [AnimationEvent]
            public partial struct Footstep
            {
                public int Foot;
                [Range(0f, 1f)] public float Volume;
            }

            [AnimationEvent(Name = "Thud")]
            public partial struct Landing { public float Height; }
            """;
        (ImmutableArray<Diagnostic> diagnostics, string source) = Run(Footstep);

        Assert.Empty(diagnostics);
        Assert.Equal(3, Count(source, "Unsafe.ByteOffset"));
        Assert.Contains("/// <summary>Registers this animation event, field table, hints and all.</summary>", source, StringComparison.Ordinal);
        Assert.Contains("world.RegisterAnimationEvent<Footstep>(AbyssFields, AbyssHints, name ?? \"Footstep\");", source, StringComparison.Ordinal);
        Assert.Contains("world.RegisterAnimationEvent<Landing>(AbyssFields, AbyssHints, name ?? \"Thud\");", source, StringComparison.Ordinal);
        Assert.DoesNotContain("RegisterComponent", source, StringComparison.Ordinal);
        Assert.Empty(Errors(Footstep));
    }

    /// <summary>
    /// In a game or a package, an event is registered by its full name, as a component is, which
    /// keeps it from a package's of the same name; one its attribute names keeps that name.
    /// </summary>
    [Theory]
    [InlineData("build_property.AbyssGame")]
    [InlineData("build_property.AbyssPackage")]
    public void AGameOrAPackagesEventIsRegisteredByItsFullName(string kind)
    {
        const string Events = """
            using Abyss.Core;
            namespace Acme.Fox;
            public static partial class Steps
            {
                [AnimationEvent]
                public partial struct Footstep { public int Foot; }
            }

            [AnimationEvent(Name = "Thud")]
            public partial struct Landing { public float Height; }
            """;
        (ImmutableArray<Diagnostic> diagnostics, string source) = Run(Events, new Dictionary<string, string> { [kind] = "true" });

        Assert.Empty(diagnostics);
        Assert.Contains("world.RegisterAnimationEvent<Footstep>(AbyssFields, AbyssHints, name ?? \"Acme.Fox.Steps.Footstep\");", source, StringComparison.Ordinal);
        Assert.Contains("world.RegisterAnimationEvent<Landing>(AbyssFields, AbyssHints, name ?? \"Thud\");", source, StringComparison.Ordinal);
    }

    /// <summary>Every offset is measured, and none of them is a literal.</summary>
    /// <remarks>
    /// This is the whole point of the generator, so it is asserted directly rather than inferred
    /// from behavior: the emitted table calls <c>Unsafe.ByteOffset</c> per field, and nothing in
    /// it is an offset anybody decided.
    /// </remarks>
    [Fact]
    public void OffsetsAreMeasuredRatherThanWritten()
    {
        (_, string source) = Run(Velocity);

        Assert.Equal(2, Count(source, "Unsafe.ByteOffset"));
        Assert.Contains("ref probe.Speed", source);
        Assert.Contains("ref probe.Enabled", source);
    }

    /// <summary>Each field is emitted with the engine's kind for its CLR type.</summary>
    [Fact]
    public void FieldKindsFollowTheClrTypes()
    {
        (_, string source) = Run(Velocity);

        Assert.Contains("FieldKind.F32", source);
        Assert.Contains("FieldKind.Bool", source);
    }

    /// <summary>A nested struct is flattened with dotted names, as reflection does on the other side.</summary>
    /// <remarks>
    /// One rule rather than two. Bevy's <c>Transform</c> describes <c>translation.x</c> because
    /// reflection flattens it, so a C# component holding a vector has to arrive the same way or an
    /// inspector would need a case for each.
    /// </remarks>
    [Fact]
    public void ANestedStructIsFlattenedWithDottedNames()
    {
        (ImmutableArray<Diagnostic> diagnostics, string source) = Run("""
            using Abyss.Core;

            namespace Game;

            public struct Axes { public float X; public float Y; }

            [AbyssComponent]
            public partial struct Motion
            {
                public Axes Linear;
                public float Damping;
            }
            """);

        Assert.Empty(diagnostics);
        Assert.Contains("\"Linear.X\"", source);
        Assert.Contains("\"Linear.Y\"", source);
        Assert.Contains("ref probe.Linear.X", source);
        Assert.Contains("\"Damping\"", source);
    }

    /// <summary>
    /// Every number type C# has up to 64 bits is described as its own kind, with a flag, in the
    /// order they are declared and with nothing reported.
    /// </summary>
    [Fact]
    public void EveryNumberTypeIsDescribed()
    {
        (ImmutableArray<Diagnostic> diagnostics, string source) = Run("""
            using Abyss.Core;

            namespace Game;

            [AbyssComponent]
            public partial struct Every
            {
                public byte Value0;
                public sbyte Value1;
                public bool Value2;
                public short Value3;
                public ushort Value4;
                public int Value5;
                public uint Value6;
                public long Value7;
                public ulong Value8;
                public float Value9;
                public double Value10;
            }
            """);

        Assert.Empty(diagnostics);
        string[] kinds = ["U8", "I8", "Bool", "I16", "U16", "I32", "U32", "I64", "U64", "F32", "F64"];
        int at = 0;
        for (int field = 0; field < kinds.Length; field++)
        {
            int name = source.IndexOf($"new(\"Value{field}\", ", at, StringComparison.Ordinal);
            Assert.True(name >= 0, $"Value{field} is described after the one before it");
            int kind = source.IndexOf("global::Abyss.Core.FieldKind.", name, StringComparison.Ordinal);
            Assert.StartsWith($"global::Abyss.Core.FieldKind.{kinds[field]}, 1)", source[kind..]);
            at = kind;
        }
    }

    /// <summary>A player of a networked game, which a replicated component holds to say whose something is, is one whole number.</summary>
    [Fact]
    public void APlayerIsOneWholeNumber()
    {
        const string source = """
            using Abyss.Core;

            namespace Game;

            [AbyssComponent]
            public partial struct Score
            {
                public NetPlayer Player;
                public int Kills;
            }
            """;

        (ImmutableArray<Diagnostic> diagnostics, string generated) = Run(source);

        Assert.Empty(diagnostics);
        Assert.Empty(Errors(source));
        Assert.Contains("new(\"Player\", ", generated, StringComparison.Ordinal);
        Assert.Contains("global::Abyss.Core.FieldKind.U64, 1)", generated, StringComparison.Ordinal);
    }

    /// <summary>A field the engine has no kind for is reported and left out.</summary>
    /// <remarks>
    /// A warning rather than an error, deliberately: a component with one <c>char</c> in it is
    /// still worth inspecting for everything else, and refusing to compile would trade a whole
    /// panel for one row. Saying nothing would be the wrong answer, because the field would then
    /// be missing from the inspector with no explanation anywhere.
    /// </remarks>
    [Fact]
    public void AFieldTheEngineCannotDescribeIsWarnedAboutAndSkipped()
    {
        (ImmutableArray<Diagnostic> diagnostics, string source) = Run("""
            using Abyss.Core;

            namespace Game;

            [AbyssComponent]
            public partial struct Counter
            {
                public int Hits;
                public char Letter;
            }
            """);

        Assert.Contains(diagnostics, d => d.Id == "ABYSS013");
        Assert.Contains("\"Hits\"", source);
        Assert.DoesNotContain("\"Letter\"", source);
    }

    /// <summary>
    /// A number the engine gives out while the game runs - a mesh made as it plays, a sound playing - is left out of the
    /// table, as anything it cannot describe is: kept in the component's bytes, never saved with a scene or copied to
    /// another copy of the game as a field. A handle of a game's own that is a plain number is described, and hinted as
    /// local, as a plain number marked so is.
    /// </summary>
    [Fact]
    public void ARunTimeNumberIsLeftOutAndAHandleIsHintedLocal()
    {
        (ImmutableArray<Diagnostic> diagnostics, string source) = Run("""
            using Abyss.Core;

            namespace Game;

            [ProcessLocal]
            public struct Handle { public ulong Value; }

            [AbyssComponent]
            public partial struct Machine
            {
                public int Hits;
                public MeshId Shape;
                public Sound Playing;
                public Handle Native;
                public EntityRef Target;
                [ProcessLocal] public ulong Ground;
            }
            """);

        Assert.Equal(2, diagnostics.Count(d => d.Id == "ABYSS013"));
        Assert.DoesNotContain("\"Shape", source, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Playing", source, StringComparison.Ordinal);
        Assert.Contains("new(\"Native\") { ProcessLocal = true },", source, StringComparison.Ordinal);
        Assert.Contains("new(\"Target\") { Entity = true, ProcessLocal = true },", source, StringComparison.Ordinal);
        Assert.Contains("new(\"Ground\") { ProcessLocal = true },", source, StringComparison.Ordinal);
        Assert.DoesNotContain("new(\"Hits\")", source, StringComparison.Ordinal);
    }

    /// <summary>A struct that is not partial cannot have a table added to it.</summary>
    [Fact]
    public void ANonPartialStructIsRefused()
    {
        (ImmutableArray<Diagnostic> diagnostics, _) = Run("""
            using Abyss.Core;

            namespace Game;

            [AbyssComponent]
            public struct Velocity { public float Speed; }
            """);

        Assert.Contains(diagnostics, d => d.Id == "ABYSS011");
    }

    /// <summary>A struct that is not plain data cannot be a component at all.</summary>
    [Fact]
    public void AManagedStructIsRefused()
    {
        (ImmutableArray<Diagnostic> diagnostics, _) = Run("""
            using Abyss.Core;

            namespace Game;

            [AbyssComponent]
            public partial struct Label { public string Text; }
            """);

        Assert.Contains(diagnostics, d => d.Id == "ABYSS012");
    }

    /// <summary>
    /// A component whose fields are none the engine can describe says so; a marker, with no fields at
    /// all, is a tag and says nothing.
    /// </summary>
    /// <remarks>
    /// A game registers its components through the attribute, so a marker has no other way to be one,
    /// and the manual recommends markers as tags.
    /// </remarks>
    [Fact]
    public void AComponentWithNothingToDescribeIsWarnedAbout()
    {
        (ImmutableArray<Diagnostic> diagnostics, _) = Run("""
            using Abyss.Core;

            namespace Game;

            [AbyssComponent]
            public partial struct Ledger { public decimal Balance; }
            """);

        Assert.Contains(diagnostics, d => d.Id == "ABYSS014" && d.GetMessage().Contains("'Ledger' has fields, but none the engine can describe", StringComparison.Ordinal));

        (ImmutableArray<Diagnostic> marked, string source) = Run("""
            using Abyss.Core;

            namespace Game;

            [AbyssComponent]
            public partial struct Enemy { public const int Kind = 3; public static int Count; }
            """);

        Assert.DoesNotContain(marked, d => d.Id == "ABYSS014");
        Assert.Contains("Enemy\"", source, StringComparison.Ordinal);
    }

    /// <summary>The engine's name for the component can be set, and the type's is the default.</summary>
    [Fact]
    public void TheComponentNameCanBeChosen()
    {
        (_, string source) = Run("""
            using Abyss.Core;

            namespace Game;

            [AbyssComponent(Name = "Velocity")]
            public partial struct VelocityComponent { public float Speed; }
            """);

        Assert.Contains("name ?? \"Velocity\"", source);
    }

    /// <summary>A component nested inside another type reopens every enclosing declaration.</summary>
    [Fact]
    public void ANestedComponentReopensItsContainingTypes()
    {
        (ImmutableArray<Diagnostic> diagnostics, string source) = Run("""
            using Abyss.Core;

            namespace Game;

            public static partial class Components
            {
                [AbyssComponent]
                public partial struct Velocity { public float Speed; }
            }
            """);

        Assert.Empty(diagnostics);
        Assert.Contains("partial class Components", source);
        Assert.Contains("partial struct Velocity", source);
    }

    /// <summary>
    /// <c>[Range]</c>, <c>[Tooltip]</c> and <c>[HideInInspector]</c> become the hint table the
    /// registration hands over, under each field's name.
    /// </summary>
    [Fact]
    public void AttributesBecomeTheHintTable()
    {
        (ImmutableArray<Diagnostic> diagnostics, string source) = Run("""
            using Abyss.Core;

            namespace Game;

            [AbyssComponent]
            public partial struct Velocity
            {
                [Range(0, 10)]
                [Tooltip("How fast.")]
                public float Speed;

                [HideInInspector]
                public bool Enabled;

                public int Untouched;
            }
            """);

        Assert.Empty(diagnostics);
        Assert.Contains("new(\"Speed\") { Range = new global::Abyss.Core.FieldRange(0d, 10d), Tooltip = \"How fast.\" },", source);
        Assert.Contains("new(\"Enabled\") { Hidden = true },", source);
        Assert.DoesNotContain("new(\"Untouched\")", source);
        Assert.Contains("RegisterComponent<Velocity>(AbyssFields, AbyssHints,", source);
    }

    /// <summary>
    /// A struct's own hint is kept under its name, before the hints of the fields inside it, as the
    /// source reads.
    /// </summary>
    [Fact]
    public void AStructsHintComesBeforeTheHintsInsideIt()
    {
        (ImmutableArray<Diagnostic> diagnostics, string source) = Run("""
            using Abyss.Core;

            namespace Game;

            public struct Axes
            {
                [Tooltip("Across.")]
                public float X;

                public float Y;
            }

            [AbyssComponent]
            public partial struct Motion
            {
                [Tooltip("Where it goes.")]
                [HideInInspector]
                public Axes Linear;
            }
            """);

        Assert.Empty(diagnostics);
        int outer = source.IndexOf("new(\"Linear\") { Tooltip = \"Where it goes.\", Hidden = true },", StringComparison.Ordinal);
        int inner = source.IndexOf("new(\"Linear.X\") { Tooltip = \"Across.\" },", StringComparison.Ordinal);
        Assert.True(outer >= 0 && inner > outer, source);
    }

    /// <summary>
    /// <c>[FormerlySerializedAs]</c> becomes the old names in the hint table, a field inside a struct
    /// named under the struct's name as it is now, and one said twice kept twice; an old name that
    /// is empty, a path or the field's own says nothing.
    /// </summary>
    [Fact]
    public void AnOldNameIsKeptUnderTheStructsNameNow()
    {
        (ImmutableArray<Diagnostic> diagnostics, string source) = Run("""
            using Abyss.Core;

            namespace Game;

            public struct Axes
            {
                [FormerlySerializedAs("Y")]
                public float X;
            }

            [AbyssComponent]
            public partial struct Motion
            {
                [FormerlySerializedAs("Velocity")]
                public Axes Linear;

                [FormerlySerializedAs("Hp")]
                [FormerlySerializedAs("Hitpoints")]
                public int Health;

                [FormerlySerializedAs("")]
                [FormerlySerializedAs("A.B")]
                [FormerlySerializedAs("Same")]
                public int Same;
            }
            """);

        Assert.Empty(diagnostics);
        Assert.Contains("new(\"Linear\") { FormerNames = new string[] { \"Velocity\" } },", source);
        Assert.Contains("new(\"Linear.X\") { FormerNames = new string[] { \"Linear.Y\" } },", source);
        Assert.Contains("new(\"Health\") { FormerNames = new string[] { \"Hp\", \"Hitpoints\" } },", source);
        Assert.DoesNotContain("new(\"Same\")", source);
    }

    /// <summary>
    /// A range that cannot bound its field is reported and left out - on a switch, on a struct,
    /// the wrong way round, and on a whole number with no whole number inside it - rather than
    /// refusing the script.
    /// </summary>
    [Fact]
    public void ARangeThatCannotBoundItsFieldIsReported()
    {
        (ImmutableArray<Diagnostic> diagnostics, string source) = Run("""
            using Abyss.Core;

            namespace Game;

            public struct Axes { public float X; public float Y; }

            [AbyssComponent]
            public partial struct Wrong
            {
                [Range(0, 1)] public bool Switch;
                [Range(0, 1)] public Axes Pair;
                [Range(5, 1)] public float Backwards;
                [Range(0.2, 0.8)] public int Between;
            }
            """);

        Assert.Equal(4, diagnostics.Count(d => d.Id == "ABYSS015"));
        Assert.DoesNotContain("FieldRange", source);
        Assert.Contains("AbyssHintTable = [];", source);
    }

    /// <summary>
    /// A <c>Color</c>'s hint says it is a color, its alpha shown unless its <c>[ColorUsage]</c> says
    /// not; a <c>[ColorUsage]</c> on a field that is no Color is reported and left out.
    /// </summary>
    [Fact]
    public void AColorIsHintedAColor()
    {
        (ImmutableArray<Diagnostic> diagnostics, string source) = Run("""
            using System.Numerics;
            using Abyss.Core;

            namespace Game;

            [AbyssComponent]
            public partial struct Tinted
            {
                public Color Tint;
                [ColorUsage(false)] public Color Opaque;
                [ColorUsage(true, true)] public Color Glow;
                [ColorUsage] public Vector4 Wrong;
            }
            """);

        Assert.Equal("ABYSS040", Assert.Single(diagnostics).Id);
        Assert.Contains("new(\"Tint\") { Color = new global::Abyss.Core.FieldColor(true, false) },", source);
        Assert.Contains("new(\"Opaque\") { Color = new global::Abyss.Core.FieldColor(false, false) },", source);
        Assert.Contains("new(\"Glow\") { Color = new global::Abyss.Core.FieldColor(true, true) },", source);
        Assert.Contains("\"Tint.R\"", source);
        Assert.Contains("\"Tint.A\"", source);
        Assert.DoesNotContain("new(\"Wrong\")", source);
    }

    /// <summary>
    /// A <c>Quaternion</c>'s hint says it is a turn, its four numbers flattened as any struct's are,
    /// with its tooltip beside; a Vector4 of the same four numbers says nothing.
    /// </summary>
    [Fact]
    public void AQuaternionIsHintedATurn()
    {
        (ImmutableArray<Diagnostic> diagnostics, string source) = Run("""
            using System.Numerics;
            using Abyss.Core;

            namespace Game;

            [AbyssComponent]
            public partial struct Aimed
            {
                public Quaternion Aim;
                [Tooltip("Where the head looks.")] public Quaternion Look;
                public Vector4 Box;
            }
            """);

        Assert.Empty(diagnostics);
        Assert.Contains("new(\"Aim\") { Turn = true },", source);
        Assert.Contains("new(\"Look\") { Tooltip = \"Where the head looks.\", Turn = true },", source);
        Assert.Contains("\"Aim.W\"", source);
        Assert.DoesNotContain("new(\"Box\")", source);
    }

    /// <summary>
    /// A <c>SharedText</c> is a text field, in a component and in a list's item; a range on one is
    /// reported and left out, as on any field that is no number.
    /// </summary>
    [Fact]
    public void ASharedTextIsATextField()
    {
        (ImmutableArray<Diagnostic> diagnostics, string source) = Run("""
            using Abyss.Core;

            namespace Game;

            [AbyssComponent]
            public partial struct Sign
            {
                public float Size;
                [Range(0, 1)] public SharedText Caption;
            }

            [AbyssList]
            public partial struct Line
            {
                public SharedText Said;
            }
            """);

        Assert.Equal("ABYSS015", Assert.Single(diagnostics).Id);
        Assert.Contains("ref probe.Caption", source);
        Assert.Equal(2, Count(source, "global::Abyss.Core.FieldKind.Text"));
        Assert.DoesNotContain("FieldRange", source);
    }

    /// <summary>
    /// A <c>SharedText</c> in an animation event, a project's settings, a kind of data asset or a
    /// window's state, none of which holds a text the engine keeps, is an error, and left out.
    /// </summary>
    [Theory]
    [InlineData("[AnimationEvent]")]
    [InlineData("[ProjectSettings(\"Dialogue\")]")]
    [InlineData("[DataAsset(\"Dialogue\")]")]
    [InlineData("[WindowState]")]
    public void ASharedTextHeldByNoComponentIsAnError(string attribute)
    {
        (ImmutableArray<Diagnostic> diagnostics, string source) = Run($$"""
            using Abyss.Core;

            namespace Game;

            {{attribute}}
            public partial struct Dialogue
            {
                public int Speaker;
                public SharedText Said;
            }
            """);

        Diagnostic said = Assert.Single(diagnostics);
        Assert.Equal(("ABYSS041", DiagnosticSeverity.Error), (said.Id, said.Severity));
        Assert.Equal("'Said' in Dialogue is a SharedText, which only a component or a list holds; hold its text in a FixedText64", said.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Contains("Speaker", source);
        Assert.DoesNotContain("FieldKind.Text", source);
    }

    /// <summary>
    /// What the generator writes compiles, a tooltip with a quote and a line break in it included.
    /// </summary>
    /// <remarks>
    /// The other tests read the output as text; this one hands it to the compiler, which is the
    /// only reader that matters.
    /// </remarks>
    [Fact]
    public void TheHintTableCompiles()
    {
        Assert.Empty(Errors("""
            using Abyss.Core;

            namespace Game;

            public struct Axes { public float X; public float Y; }

            [AbyssComponent]
            public partial struct Tuned
            {
                [Range(-0.5, 1e20)]
                [Tooltip("Say \"when\".\nThen stop.")]
                public double Level;

                [Range(1, 3)] public byte Small;

                [HideInInspector] public Axes Aim;

                [FormerlySerializedAs("Was \"it\"")] public float Renamed;
            }
            """));
    }

    /// <summary>
    /// An enum is its underlying number with its members named, a [Flags] one said so, whatever
    /// whole number it is stored as; a member renamed says the names it had.
    /// </summary>
    [Fact]
    public void AnEnumIsItsNumberWithItsMembersNamed()
    {
        (ImmutableArray<Diagnostic> diagnostics, string source) = Run("""
            using System;
            using Abyss.Core;

            namespace Game;

            public enum BodyKind { Static, [FormerlySerializedAs("Moving"), FormerlySerializedAs("Driven")] Kinematic, Dynamic = 4 }

            [Flags]
            public enum Contact : byte { None = 0, Ground = 1, Wall = 2 }

            public enum Small : short { One, Below = -2 }

            public enum Step : sbyte { Back = -1, Forward = 1 }

            public enum Wide : ushort { Low, High = 60000 }

            [AbyssComponent]
            public partial struct Body
            {
                public BodyKind Kind;
                public Contact Touching;
                public Small Tiny;
                public Step Way;
                public Wide Span;
            }
            """);

        Assert.Empty(diagnostics);
        Assert.Contains("new(\"Kind\", ", source);
        Assert.Contains("global::Abyss.Core.FieldKind.I32", source);
        Assert.Contains("global::Abyss.Core.FieldKind.U8", source);
        Assert.Contains("global::Abyss.Core.FieldKind.I16", source);
        Assert.Contains("global::Abyss.Core.FieldKind.I8", source);
        Assert.Contains("global::Abyss.Core.FieldKind.U16", source);
        Assert.Contains("new global::Abyss.Core.FieldChoice(\"Dynamic\", 4L)", source);
        Assert.Contains("new global::Abyss.Core.FieldChoice(\"Kinematic\", 1L) { FormerNames = new string[] { \"Moving\", \"Driven\" } }", source);
        Assert.Equal(1, Count(source, "FormerNames"));
        Assert.Contains("new global::Abyss.Core.FieldChoice(\"Below\", -2L)", source);
        Assert.Contains("new global::Abyss.Core.FieldChoice(\"Back\", -1L)", source);
        Assert.Contains("new global::Abyss.Core.FieldChoice(\"High\", 60000L)", source);
        Assert.Equal(1, Count(source, "Flags = true"));
    }

    /// <summary>
    /// A fixed list is its count and every item of its room, a struct's flattened, under a hint
    /// with its capacity before its items'; one of items the engine cannot describe is reported and
    /// left out whole, and a struct item with a field it cannot describe is reported once, not per item.
    /// </summary>
    [Fact]
    public void AFixedListIsItsCountAndEveryItemOfItsRoom()
    {
        (ImmutableArray<Diagnostic> diagnostics, string source) = Run("""
            using Abyss.Core;

            namespace Game;

            public enum Part { Hull, Wing }

            public struct Axes { public float X; public float Y; }

            public struct Mixed { public float Weight; public char Letter; }

            [AbyssComponent]
            public partial struct Outline
            {
                [Tooltip("Its corners.")] public FixedList8<Axes> Points;
                public FixedList16<Part> Parts;
                public FixedList8<char> Bad;
                public FixedList8<Mixed> Loads;
            }
            """);

        Assert.Equal(2, diagnostics.Count(d => d.Id == "ABYSS013"));
        Assert.Contains("\"Points.Count\"", source);
        Assert.Contains("ref probe.Points.CountSlot", source);
        Assert.Contains("\"Points[7].Y\"", source);
        Assert.Contains("ref probe.Points.Slot(7).Y", source);
        Assert.DoesNotContain("\"Points[8]", source);
        Assert.Contains("List = 8", source);
        Assert.Contains("List = 16", source);
        Assert.True(source.IndexOf("\"Parts\")", StringComparison.Ordinal) < source.IndexOf("\"Parts[0]\")", StringComparison.Ordinal), "the list's hint comes before its items'");
        Assert.Equal(16, Count(source, "new global::Abyss.Core.FieldChoice(\"Wing\", 1L)"));
        Assert.DoesNotContain("\"Bad", source);
        Assert.Contains("\"Loads[7].Weight\"", source);
    }

    /// <summary>
    /// A struct whose fields are given values where they are declared gets the constructor C# runs
    /// them in, which registering it hands the engine as what a new one starts as; a struct with one
    /// of its own, or with nothing initialized, gets none.
    /// </summary>
    [Fact]
    public void FieldInitialisersGetAConstructorAndBecomeTheStart()
    {
        (_, string initialized) = Run("""
            using Abyss.Core;

            namespace Game;

            [AbyssComponent]
            public partial struct Tuned
            {
                public float GravityScale = 1f;
                public FixedList8<int> Steps = [1, 2];
            }
            """);
        (_, string own) = Run("""
            using Abyss.Core;

            namespace Game;

            [AbyssComponent]
            public partial struct Owned
            {
                public float GravityScale = 1f;

                public Owned() { }
            }
            """);

        Assert.Contains("public Tuned()", initialized);
        Assert.Contains("AbyssHints, name ?? \"Tuned\", new Tuned());", initialized);
        Assert.DoesNotContain("public Owned()", own);
        Assert.DoesNotContain("public Velocity()", Run(Velocity).Source);
        Assert.Empty(Errors("""
            using Abyss.Core;

            namespace Game;

            public enum Part { Hull, Wing }

            [AbyssComponent]
            public partial struct Tuned
            {
                public Part Kind = Part.Wing;
                public FixedList8<int> Steps = [1, 2];
                [Tooltip("Each one.")] public FixedList32<Part> Parts;
            }
            """));
    }

    private static int Count(string haystack, string needle)
    {
        int found = 0;
        for (int at = haystack.IndexOf(needle, StringComparison.Ordinal); at >= 0;
             at = haystack.IndexOf(needle, at + needle.Length, StringComparison.Ordinal))
        {
            found++;
        }

        return found;
    }

    private static (ImmutableArray<Diagnostic> Diagnostics, string Source) Run(string source) => Run(source, []);

    /// <summary>What the generator writes and says for <paramref name="source"/>, built with the properties <paramref name="global"/> gives.</summary>
    private static (ImmutableArray<Diagnostic> Diagnostics, string Source) Run(string source, Dictionary<string, string> global)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "ComponentGeneratorTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));

        GeneratorDriver driver = CSharpGeneratorDriver
            .Create([new ComponentGenerator().AsSourceGenerator()], optionsProvider: new Options(global))
            .RunGeneratorsAndUpdateCompilation(compilation, out _, out ImmutableArray<Diagnostic> diagnostics);

        GeneratorDriverRunResult result = driver.GetRunResult();
        string generated = string.Join(
            "\n",
            result.GeneratedTrees.Select(tree => tree.GetText().ToString()));

        return (diagnostics, generated);
    }

    /// <summary>What the compiler says about the source with the generator's output added to it.</summary>
    private static List<Diagnostic> Errors(string source)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "ComponentGeneratorTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));

        CSharpGeneratorDriver
            .Create(new ComponentGenerator())
            .RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out _);

        return [.. output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)];
    }

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(Abyss.Core.AbyssComponentAttribute).Assembly;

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
