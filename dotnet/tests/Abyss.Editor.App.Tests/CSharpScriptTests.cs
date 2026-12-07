using Abyss.Editor.ViewModels;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Abyss.Editor.App.Tests;

/// <summary>What a script made in the Project panel holds, of each kind, and the namespace it is written in.</summary>
public sealed class CSharpScriptTests
{
    /// <summary>
    /// Of every kind, a script is C# with nothing wrong with it, in the game's namespace, ending with
    /// a line's end; and what it declares is named as the file is, so renaming the file renames it.
    /// </summary>
    [Theory]
    [InlineData(NewScriptKind.ComponentSystemAndPlugin)]
    [InlineData(NewScriptKind.Component)]
    [InlineData(NewScriptKind.EmptyClass)]
    public void AScriptIsNamedAsItsFile(NewScriptKind kind)
    {
        string text = CSharpScript.Text("Abyss.Orbit", "Health", kind);

        Assert.Contains("namespace Abyss.Orbit;", text, StringComparison.Ordinal);
        Assert.DoesNotContain(CSharpSyntaxTree.ParseText(text).GetDiagnostics(), found => found.Severity >= DiagnosticSeverity.Warning);
        Assert.EndsWith("}" + Environment.NewLine, text, StringComparison.Ordinal);

        ComponentRenamePlan plan = ComponentRenames.Plan("scripts/Health.cs", "scripts/Armor.cs", text, (_, _) => null)!;
        Assert.Null(plan.Why);
        Assert.Equal(kind != NewScriptKind.EmptyClass, plan.Component);
        Assert.Equal(new DeclaredComponent("Armor", "Abyss.Orbit.Armor"), plan.Now);
    }

    /// <summary>
    /// By default a script holds a component that moves up, the system moving it, which says where it
    /// is, and the plugin adding the system, all named after the file; a component alone holds a number.
    /// </summary>
    [Fact]
    public void ANewScriptHoldsAComponentASystemAndAPlugin()
    {
        string text = CSharpScript.Text("Made", "Mover", NewScriptKind.ComponentSystemAndPlugin);

        Assert.Equal([new DeclaredComponent("Mover", "Made.Mover")], ComponentRenames.Declared(text));
        int line = Array.FindIndex(text.Split('\n'), each => each.Contains("struct Mover", StringComparison.Ordinal)) + 1;
        Assert.Equal([new ScriptComponent("Mover", "Made.Mover", line)], ComponentRenames.Scripted(text));
        foreach (string said in (string[])[
            "[assembly: AbyssPlugin<Made.MoverPlugin>]",
            "public float Speed = 1f;",
            "public static partial class MoverSystem",
            "private static void UpdateMover(ref Transform transform, in Mover mover, in SystemContext context)",
            "transform.TranslationY += mover.Speed * context.DeltaTime;",
            "Log.Info($\"Y = {transform.TranslationY}\");",
            "public sealed class MoverPlugin : IPlugin",
            "MoverSystem.AddUpdateMover(schedule, world.Transform(), world.Component<Mover>());"])
        {
            Assert.Contains(said, text, StringComparison.Ordinal);
        }

        Assert.Contains("public float Value;", CSharpScript.Text("Made", "Mover", NewScriptKind.Component), StringComparison.Ordinal);
        Assert.Contains("public class Mover", CSharpScript.Text("Made", "Mover", NewScriptKind.EmptyClass), StringComparison.Ordinal);
    }

    /// <summary>The system calls its component as the component is called, its first letter small; a keyword, or what is no name, is <c>component</c>.</summary>
    [Theory]
    [InlineData("Mover", "mover")]
    [InlineData("HP", "hP")]
    [InlineData("Event", "component")]
    [InlineData("Var", "component")]
    [InlineData("_Hidden", "_Hidden")]
    public void TheSystemCallsItsComponentAsItIsCalled(string name, string expected) =>
        Assert.Equal(expected, CSharpScript.ParameterOf(name));

    /// <summary>
    /// The namespace a game is in before its build says: its project's name, its spaces made
    /// underscores as the SDK makes them, and whatever else a namespace cannot hold too.
    /// </summary>
    [Theory]
    [InlineData("Abyss.Orbit", "Abyss.Orbit")]
    [InlineData("My Game", "My_Game")]
    [InlineData("3d-game", "_3d_game")]
    [InlineData("Game.class", "Game._class")]
    [InlineData("a..b", "a._.b")]
    public void TheNamespaceIsTheProjectsName(string project, string expected)
    {
        string made = CSharpScript.Namespace(project);

        Assert.Equal(expected, made);
        Assert.Empty(CSharpSyntaxTree.ParseText($"namespace {made};").GetDiagnostics());
    }
}
