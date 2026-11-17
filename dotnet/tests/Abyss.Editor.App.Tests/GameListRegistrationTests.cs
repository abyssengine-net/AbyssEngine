using System.Reflection;
using Abyss.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Abyss.Editor.App.Tests;

/// <summary>A game's lists registered as the editor loads its code, beside its components, and documented by what their attribute says.</summary>
public sealed class GameListRegistrationTests
{
    /// <summary>
    /// A struct marked <c>[AbyssList]</c> is registered by the <c>Register</c> its generator writes,
    /// as a list, under the name its attribute gives it; and its page is the one its attribute names.
    /// </summary>
    [Fact]
    public void AGamesListIsRegisteredAndDocumentedAsItsComponentsAre()
    {
        using World world = World.Create();
        List<string> notes = [];
        Assembly game = Compiled("""
            namespace Acme
            {
                [Abyss.Core.AbyssList(Name = "Acme.Path", Page = "manual/scripting/lists")]
                public partial struct Stop
                {
                    public float Wait;

                    public static Abyss.Core.ListType<Stop> Register(Abyss.Core.World world, string? name = null) =>
                        world.RegisterList<Stop>([new("Wait", 0, Abyss.Core.FieldKind.F32, 1)], [], name ?? "Acme.Path", new Stop { Wait = 1f });
                }

                [Abyss.Core.AbyssComponent]
                public partial struct Walker
                {
                    public int At;

                    public static Abyss.Core.ComponentType<Walker> Register(Abyss.Core.World world, string? name = null) =>
                        world.RegisterComponent<Walker>([new("At", 0, Abyss.Core.FieldKind.I32, 1)], [], name ?? "Acme.Walker", new Walker { At = 0 });
                }
            }
            """);

        IReadOnlyList<(string Name, ComponentId Id)> registered = GameAssembly.Register(game, world, notes);

        Assert.Empty(notes);
        Assert.Equal(["Acme.Path", "Acme.Walker"], registered.Select(found => found.Name).Order(StringComparer.Ordinal));
        Assert.True(world.IsList(registered.Single(found => found.Name == "Acme.Path").Id));
        Assert.Equal(("Acme.Stop", "manual/scripting/lists"), GameAssembly.Documented(game, [])["Acme.Path"]);
    }

    private static Assembly Compiled(string source)
    {
        _ = typeof(World).Assembly;
        MetadataReference[] references = [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
        CSharpCompilation compilation = CSharpCompilation.Create(
            $"Game{Guid.NewGuid():N}",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        using var image = new MemoryStream();
        Microsoft.CodeAnalysis.Emit.EmitResult emitted = compilation.Emit(image);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return Assembly.Load(image.ToArray());
    }
}
