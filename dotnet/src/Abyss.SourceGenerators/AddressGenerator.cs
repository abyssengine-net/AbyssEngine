using System;
using System.Collections.Immutable;
using Abyss.Core;
using Microsoft.CodeAnalysis;

namespace Abyss.SourceGenerators;

/// <summary>
/// Writes a key for each addressable asset (<c>Addresses.Scenes.Moons</c>, <c>Addresses.Fox.Walk</c>)
/// and a name for each label (<c>Labels.Animals</c>), during builds and while code is typed, so a
/// mistyped, moved or renamed asset is a build error where it is used, not a failed load during play.
/// </summary>
/// <remarks>
/// <para>
/// It reads only the assets' sidecars, which hold each file's identity, address and labels, and for a
/// model the clip names its import wrote, so a fresh clone builds the same keys with no editor and no
/// cache.
/// </para>
/// <para>
/// An address is what a game loads by: a file's own, or inside a folder ticked Addressable, the
/// folder's plus the path inside, with the folder's labels (the outermost such folder, as in the
/// editor). When two files share an address, the first by path wins, as a load finds it. A file
/// nothing loads by key (a stylesheet, a controller) has none.
/// </para>
/// <para>
/// It does not run for a game, whose build and editor write its keys to a file it compiles
/// (<c>AbyssAddressesWritten</c>), since a code editor rereads a file as it changes but may run
/// generators only on save or build (Visual Studio's default Balanced mode). It writes a package's
/// keys.
/// </para>
/// <para>Naming is <see cref="AddressCodeNames"/>'s, shared with the editor; the output is <see cref="AddressesSource"/>'s.</para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class AddressGenerator : IIncrementalGenerator
{
    private const string AssetsProperty = "build_property.AbyssAssets";

    private const string ShadersProperty = "build_property.AbyssShaders";

    private const string WrittenProperty = "build_property.AbyssAddressesWritten";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValueProvider<(ProjectKind Kind, string? Namespace, string? Assets, string? Shaders, string? Package, bool Written)> project = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
        {
            options.GlobalOptions.TryGetValue(AssetsProperty, out string? assets);
            options.GlobalOptions.TryGetValue(ShadersProperty, out string? shaders);
            options.GlobalOptions.TryGetValue(WrittenProperty, out string? written);
            return (
                Projects.KindOf(options.GlobalOptions),
                Projects.NamespaceOf(options.GlobalOptions),
                string.IsNullOrWhiteSpace(assets) ? null : assets!.Trim(),
                string.IsNullOrWhiteSpace(shaders) ? null : shaders!.Trim(),
                Projects.PackageIdOf(options.GlobalOptions),
                string.Equals(written?.Trim(), "true", StringComparison.OrdinalIgnoreCase));
        });

        IncrementalValueProvider<ImmutableArray<(string Path, string? Text)>> sidecars = context.AdditionalTextsProvider
            .Where(static file => file.Path.EndsWith(AddressSidecars.Extension, StringComparison.OrdinalIgnoreCase) || file.Path.EndsWith(AddressCodeNames.Localized, StringComparison.OrdinalIgnoreCase) || AddressSidecars.IsShader(file.Path))
            .Select(static (file, cancel) => (file.Path, file.GetText(cancel)?.ToString()))
            .Collect();

        context.RegisterSourceOutput(project.Combine(sidecars), static (spc, both) =>
        {
            ((ProjectKind kind, string? ns, string? assets, string? shaders, string? package, bool written), ImmutableArray<(string Path, string? Text)> found) = both;
            if (kind == ProjectKind.Other || written)
            {
                return;
            }

            spc.AddSource(AddressesSource.FileName, AddressesSource.Write(found, assets, shaders, ns, kind == ProjectKind.Package, package));
        });
    }
}
