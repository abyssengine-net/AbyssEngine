using System;
using System.Collections.Immutable;
using Abyss.Core;
using Microsoft.CodeAnalysis;

namespace Abyss.SourceGenerators;

/// <summary>
/// Writes a key for each of a game's addressable assets - <c>Addresses.Scenes.Moons</c>,
/// <c>Addresses.Fox.Walk</c> - and a name for each label they carry, <c>Labels.Animals</c>, as the
/// game is built and as its code is typed, so a mistyped, moved or renamed asset is a build error
/// where it is used rather than a load that fails as the game plays.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read from the assets' sidecars alone</b>, which hold each file's identity, its address, its
/// labels and, for a model, the names of its clips, which its import writes there: a clone of the
/// project builds the same keys with no editor running and no cache.
/// </para>
/// <para>
/// <b>An address is the one a game loads by.</b> A file's own, or, inside a folder ticked
/// Addressable, the folder's and its path inside it, with the folder's labels - the outermost such
/// folder, as the editor has it. Where two files have one address, the first by path, which is the
/// one a load finds. A file nothing loads by a key - a stylesheet, a controller - has none.
/// </para>
/// <para>
/// <b>Not for a game</b>, whose build and editor write its keys to a file it compiles
/// (<c>AbyssAddressesWritten</c>): a code editor reads a file as it changes, where it may run this
/// only as the project is saved or built - Visual Studio's Balanced mode, its default. A package's
/// keys are written here.
/// </para>
/// <para>How each is named is <see cref="AddressCodeNames"/>'s, shared with the editor; what is written, <see cref="AddressesSource"/>'s.</para>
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
            .Where(static file => file.Path.EndsWith(AddressSidecars.Extension, StringComparison.OrdinalIgnoreCase) || file.Path.EndsWith(AddressCodeNames.Localized, StringComparison.OrdinalIgnoreCase))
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
