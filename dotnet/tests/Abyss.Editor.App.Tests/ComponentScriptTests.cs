using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Abyss.Editor.App.Tests;

/// <summary>What a script made in the Project panel holds, and the namespace it is written in.</summary>
public sealed class ComponentScriptTests
{
    /// <summary>
    /// A script declares one component, called as the file is, in the game's namespace, in C# with
    /// nothing wrong with it; so renaming its file renames the component.
    /// </summary>
    [Fact]
    public void AScriptDeclaresOneComponentNamedAsItsFile()
    {
        string text = ComponentScript.Text("Abyss.Orbit", "Health");

        Assert.Equal([new DeclaredComponent("Health", "Abyss.Orbit.Health")], ComponentRenames.Declared(text));
        Assert.Contains("namespace Abyss.Orbit;", text, StringComparison.Ordinal);
        Assert.Contains("public float Value;", text, StringComparison.Ordinal);
        Assert.DoesNotContain(CSharpSyntaxTree.ParseText(text).GetDiagnostics(), found => found.Severity >= DiagnosticSeverity.Warning);
        Assert.EndsWith("}" + Environment.NewLine, text, StringComparison.Ordinal);

        ComponentRenamePlan plan = ComponentRenames.Plan("scripts/Health.cs", "scripts/Armor.cs", text, (_, _) => null)!;
        Assert.Null(plan.Why);
        Assert.Equal(new DeclaredComponent("Armor", "Abyss.Orbit.Armor"), plan.Now);
    }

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
        string made = ComponentScript.Namespace(project);

        Assert.Equal(expected, made);
        Assert.Empty(CSharpSyntaxTree.ParseText($"namespace {made};").GetDiagnostics());
    }
}
