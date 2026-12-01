using Abyss.Editor.ViewModels;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// What a copy of a script holds (<see cref="ComponentRenames.Copied"/>): its component under the
/// copy's name, a component of its own, or what the script held and why.
/// </summary>
public sealed class ScriptCopyTests
{
    /// <summary>A component's file, with a type beside it that has a member reading the same.</summary>
    private const string Wobble = """
        using System.Runtime.InteropServices;
        using Abyss.Core;

        namespace Game;

        /// <summary>Bobs; see <see cref="Wobble"/>.</summary>
        [AbyssComponent]
        [StructLayout(LayoutKind.Sequential)]
        public partial struct Wobble
        {
            [FormerlySerializedAs("Tall")]
            public float Height;

            public Wobble(float height) => Height = height;

            public static Wobble Default => new Wobble(1f);

            public static string Called => nameof(Wobble);
        }

        /// <summary>Something else, with a member that only reads the same.</summary>
        public sealed class Toy
        {
            public int Wobble() => 1;

            public int Played => Wobble() + "Wobble".Length;
        }

        """;

    /// <summary>
    /// The copy's component is the struct under the copy's name, wherever the file means it - where
    /// it is declared, its constructor, where it is used, a <c>nameof</c> and a <c>cref</c> - and
    /// nowhere a name only reads the same: another type's member, a string, a field's former name.
    /// The other type, which the copy declares again, is said to be in the way.
    /// </summary>
    [Fact]
    public void TheCopysComponentIsCalledAsTheCopyIs()
    {
        ScriptCopy copy = ComponentRenames.Copied(Wobble, "Wobble", "Wobble1");

        Assert.Equal("Wobble1.cs declares Toy as Wobble.cs does, beside its component, so the game will not build until one of them is renamed", copy.Why);
        Assert.Equal(
            """
            using System.Runtime.InteropServices;
            using Abyss.Core;

            namespace Game;

            /// <summary>Bobs; see <see cref="Wobble1"/>.</summary>
            [AbyssComponent]
            [StructLayout(LayoutKind.Sequential)]
            public partial struct Wobble1
            {
                [FormerlySerializedAs("Tall")]
                public float Height;

                public Wobble1(float height) => Height = height;

                public static Wobble1 Default => new Wobble1(1f);

                public static string Called => nameof(Wobble1);
            }

            /// <summary>Something else, with a member that only reads the same.</summary>
            public sealed class Toy
            {
                public int Wobble() => 1;

                public int Played => Wobble() + "Wobble".Length;
            }

            """,
            copy.Text);
    }

    /// <summary>
    /// A script declaring its component alone builds beside its copy, where two copies of one struct
    /// would be a type declared twice; and one declaring another type beside it does not, as its
    /// copy says.
    /// </summary>
    [Fact]
    public void AScriptAndItsCopyBuildTogether()
    {
        string alone = Wobble[..Wobble.IndexOf("/// <summary>Something else", StringComparison.Ordinal)];
        ScriptCopy copy = ComponentRenames.Copied(alone, "Wobble", "Wobble1");

        Assert.Null(copy.Why);
        Assert.Empty(Errors(alone, copy.Text));
        Assert.NotEmpty(Errors(alone, alone));
        List<string> twice = [.. Errors(Wobble, ComponentRenames.Copied(Wobble, "Wobble", "Wobble1").Text)
            .Where(error => error.Id == "CS0101")
            .Select(error => error.GetMessage(System.Globalization.CultureInfo.InvariantCulture))];
        Assert.NotEmpty(twice);
        Assert.All(twice, message => Assert.EndsWith("'Toy'", message, StringComparison.Ordinal));
    }

    /// <summary>
    /// The copy is a component of its own: the name the original's <c>[AbyssComponent]</c> gave it
    /// and the names its <c>[FormerlySerializedAs]</c> say it had are the original's, and are taken off
    /// the copy - a list of them on a line of its own with the line, one among others with its comma -
    /// and every other character is as the script had it.
    /// </summary>
    [Fact]
    public void TheOriginalsNamesAreTakenOffTheCopy()
    {
        const string text = """
            namespace Game
            {
                /// <summary>Bobs.</summary>
                [FormerlySerializedAs("Bob")]
                [AbyssComponent(Name = "Lift"), FormerlySerializedAs("Hop"), FormerlySerializedAsAttribute("Skip")]
                [Abyss.Core.FormerlySerializedAs("Jump"), System.Serializable]
                partial struct Wobble { }
            }
            """;

        ScriptCopy copy = ComponentRenames.Copied(text, "Wobble", "Wobble1");

        Assert.Null(copy.Why);
        Assert.Equal(
            """
            namespace Game
            {
                /// <summary>Bobs.</summary>
                [AbyssComponent]
                [System.Serializable]
                partial struct Wobble1 { }
            }
            """,
            copy.Text);

        Assert.Equal(
            "[AbyssComponent(Other = 1)] partial struct Spin1 { }",
            ComponentRenames.Copied("[AbyssComponent(Name = \"Turn\", Other = 1)] partial struct Spin { }", "Spin", "Spin1").Text);

        // A name inside what is taken out goes with it, rather than being renamed as well.
        Assert.Equal(
            "[AbyssComponent] partial struct Spin1 { }",
            ComponentRenames.Copied("[AbyssComponent(Name = nameof(Spin))] partial struct Spin { }", "Spin", "Spin1").Text);
    }

    /// <summary>
    /// A script the copy cannot rename is copied as it was, saying why: one declaring two components,
    /// one whose component is named otherwise than its file, and one declaring a type that is not a
    /// component; and one declaring nothing at all has nothing to say.
    /// </summary>
    [Fact]
    public void WhatIsNotRenamedIsCopiedAsItWasSayingWhy()
    {
        const string two = "[AbyssComponent] partial struct Spin { } [AbyssComponent(Name = \"Lift\")] partial struct Bob { }";
        Assert.Equal(
            new ScriptCopy(two, "Pair1.cs declares 2 components, Spin and Lift, as Pair.cs does: only a script declaring one component has it renamed in its copy, so the game will not build until the copy's are renamed"),
            ComponentRenames.Copied(two, "Pair", "Pair1"));

        Assert.Equal(
            new ScriptCopy(Wobble, "Mover1.cs declares Game.Wobble as Mover.cs does: a component is renamed in its copy only when it is named as its file, so the game will not build until one of them is renamed"),
            ComponentRenames.Copied(Wobble, "Mover", "Mover1"));

        const string helpers = "static class Tools { }";
        Assert.Equal(
            new ScriptCopy(helpers, "Helpers1.cs declares what Helpers.cs does, which is not a component, so the game will not build until one of them is renamed"),
            ComponentRenames.Copied(helpers, "Helpers", "Helpers1"));

        Assert.Equal(new ScriptCopy("// Notes.\n", null), ComponentRenames.Copied("// Notes.\n", "Notes", "Notes1"));
    }

    /// <summary>
    /// What a file says of the whole assembly, as the sample's <c>Wobble.cs</c> names its plugin, its
    /// copy says again, and the copy says so, as it does of a type.
    /// </summary>
    [Fact]
    public void WhatAFileSaysOfTheAssemblyItsCopySaysAgain()
    {
        const string plugin = """
            [assembly: AbyssPlugin<OrbitGame>]

            public sealed class OrbitGame { }

            [AbyssComponent] public partial struct Wobble { }
            """;

        ScriptCopy copy = ComponentRenames.Copied(plugin, "Wobble", "Wobble1");
        Assert.Equal(
            "Wobble1.cs declares OrbitGame and [assembly: AbyssPlugin<OrbitGame>] as Wobble.cs does, beside its component, so the game will not build until one of them is renamed",
            copy.Why);
        Assert.EndsWith("[AbyssComponent] public partial struct Wobble1 { }", copy.Text, StringComparison.Ordinal);

        Assert.Equal(
            "Named1.cs declares what Named.cs does, which is not a component, so the game will not build until one of them is renamed",
            ComponentRenames.Copied("[module: Skip]", "Named", "Named1").Why);
    }

    /// <summary>
    /// A new script's copy, of each kind, is the script made with the copy's name: its component or
    /// class, and what it names after them - its system's class, method and what it calls the
    /// component, the adder's call and the plugin, the assembly's attribute's too - so nothing is in
    /// the way. A type named after its file that is not a component is renamed, but not a partial one.
    /// </summary>
    [Theory]
    [InlineData(NewScriptKind.ComponentSystemAndPlugin)]
    [InlineData(NewScriptKind.Component)]
    [InlineData(NewScriptKind.EmptyClass)]
    public void ANewScriptsCopyIsTheScriptMadeWithItsName(NewScriptKind kind)
    {
        Assert.Equal(
            new ScriptCopy(CSharpScript.Text("Game", "Mover1", kind), null),
            ComponentRenames.Copied(CSharpScript.Text("Game", "Mover", kind), "Mover", "Mover1"));

        Assert.Equal(new ScriptCopy("static class Helpers1 { }", null), ComponentRenames.Copied("static class Helpers { }", "Helpers", "Helpers1"));
        Assert.Equal(
            "Menu1.cs declares what Menu.cs does, which is not a component, so the game will not build until one of them is renamed",
            ComponentRenames.Copied("partial class Menu { }", "Menu", "Menu1").Why);
    }

    /// <summary>What compiling the texts together finds wrong, against the .NET libraries and the engine.</summary>
    private static IEnumerable<Diagnostic> Errors(params string[] texts) =>
        CSharpCompilation.Create(
                "copies",
                texts.Select(text => CSharpSyntaxTree.ParseText(text)),
                ComponentRenames.References(null).Select(path => MetadataReference.CreateFromFile(path)),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
}
