using System.Reflection;
using Abyss.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// A game's UI document classes registered as the editor loads its code, as a built game's
/// <c>Register</c> registers them, so a document shown as the game plays in the editor is heard by
/// its class.
/// </summary>
public sealed class GameUiRegistrationTests
{
    private const string Menu = "3084d1ecb0014ab4ab11b19318e7eda1";

    /// <summary>
    /// The <c>RegisterUi</c> the generator writes beside <c>AbyssGame</c> is called as the game's
    /// code is registered, making its document's class known to the world; a game with no
    /// documents, whose <c>RegisterUi</c> has nothing in it and is left out, registers none and
    /// says nothing; and one that throws is said.
    /// </summary>
    [Fact]
    public void AGamesDocumentClassesAreRegisteredAsItsCodeIs()
    {
        using World world = World.Create();
        List<string> notes = [];

        GameAssembly.Register(Compiled($$"""
            internal sealed partial class MainMenu : Abyss.Core.UiView { }

            internal static partial class AbyssGame
            {
                static partial void RegisterUi(Abyss.Core.World world);

                static partial void RegisterUi(Abyss.Core.World world) =>
                    world.Ui.Register(Abyss.Core.AssetGuid.Parse("{{Menu}}"), static () => new MainMenu());
            }
            """), world, notes);
        Assert.True(world.Ui.HasClassFor(AssetGuid.Parse(Menu)));
        Assert.Empty(notes);

        using World bare = World.Create();
        GameAssembly.Register(Compiled("""
            internal static partial class AbyssGame
            {
                static partial void RegisterUi(Abyss.Core.World world);
            }
            """), bare, notes);
        Assert.False(bare.Ui.HasClassFor(AssetGuid.Parse(Menu)));
        Assert.Empty(notes);

        GameAssembly.Register(Compiled("""
            internal static partial class AbyssGame
            {
                static partial void RegisterUi(Abyss.Core.World world);

                static partial void RegisterUi(Abyss.Core.World world) => throw new System.InvalidOperationException("no");
            }
            """), bare, notes);
        Assert.Contains(notes, note => note.Contains("UI documents' classes could not be registered: no", StringComparison.Ordinal));
    }

    /// <summary>
    /// A package's document classes are registered through the <c>RegisterUi</c> beside its
    /// <c>AbyssPackage</c>, which its assembly names, and not through an <c>AbyssGame</c> it has
    /// none of.
    /// </summary>
    [Fact]
    public void APackagesDocumentClassesAreRegisteredThroughItsRegistrar()
    {
        using World world = World.Create();
        List<string> notes = [];

        GameAssembly.Register(Compiled($$"""
            [assembly: Abyss.Core.AbyssPackage("acme.demo", typeof(Acme.Demo.AbyssPackage))]

            namespace Acme.Demo
            {
                internal sealed partial class MainMenu : Abyss.Core.UiView { }

                public static partial class AbyssPackage
                {
                    static partial void RegisterUi(Abyss.Core.World world);

                    static partial void RegisterUi(Abyss.Core.World world) =>
                        world.Ui.Register(Abyss.Core.AssetGuid.Parse("{{Menu}}"), static () => new MainMenu());
                }
            }
            """), world, notes);

        Assert.True(world.Ui.HasClassFor(AssetGuid.Parse(Menu)));
        Assert.Empty(notes);
    }

    /// <summary>
    /// The script the Inspector makes for a document's class is the class's other half, in the game's
    /// namespace, each handler listed to implement: it compiles beside the half the build writes, as
    /// it is and with a handler written in.
    /// </summary>
    [Fact]
    public void ADocumentsScriptIsTheOtherHalfOfItsClass()
    {
        const string Generated = """
            namespace Made_Game;

            partial class MainMenu : Abyss.Core.UiView
            {
                partial void OnPlayClicked();

                partial void OnShown();

                partial void OnHidden();
            }
            """;
        string script = UiDocumentScript.Text("Made_Game", "MainMenu", "ui/main menu.ui", ["OnPlayClicked()", "OnShown()", "OnHidden()"]);

        Assert.Contains("namespace Made_Game;", script, StringComparison.Ordinal);
        Assert.Contains("/// <summary>The code of the UI document ui/main menu.ui.</summary>", script, StringComparison.Ordinal);
        Assert.Contains("partial class MainMenu" + Environment.NewLine, script, StringComparison.Ordinal);
        Assert.Contains("    // partial void OnPlayClicked() { }", script, StringComparison.Ordinal);
        Assert.Contains("    // partial void OnHidden() { }", script, StringComparison.Ordinal);
        _ = Compiled(Generated, script);
        _ = Compiled(Generated, script.Replace("    // partial void OnPlayClicked() { }", "    partial void OnPlayClicked() { }", StringComparison.Ordinal));
    }

    /// <summary>The sources, each a file, compiled into an assembly of their own, loaded as the editor loads a game's.</summary>
    private static Assembly Compiled(params string[] sources)
    {
        _ = typeof(UiView).Assembly;
        MetadataReference[] references = [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
        CSharpCompilation compilation = CSharpCompilation.Create(
            $"Game{Guid.NewGuid():N}",
            [.. sources.Select(source => CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest)))],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        using var image = new MemoryStream();
        Microsoft.CodeAnalysis.Emit.EmitResult emitted = compilation.Emit(image);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return Assembly.Load(image.ToArray());
    }
}
