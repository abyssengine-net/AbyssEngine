using System.Text.Json;
using System.Text.RegularExpressions;

namespace Abyss.Editor.ViewModels;

/// <summary>A NuGet package a game's build restored, as its <c>project.assets.json</c> says it.</summary>
/// <param name="Id">Its id, as its build names it: <c>CommunityToolkit.HighPerformance</c>.</param>
/// <param name="Version">The version restored.</param>
/// <param name="Folder">Where NuGet keeps it, its files as it ships them; null where none of NuGet's folders has it.</param>
/// <param name="Assemblies">The assemblies it gives the game, by name: <c>CommunityToolkit.HighPerformance</c>.</param>
public sealed record NuGetPackage(string Id, string Version, string? Folder, IReadOnlyList<string> Assemblies);

/// <summary>
/// The NuGet packages a game's build put into it - its packages' and its own - read from what the
/// last restore wrote, <c>obj/project.assets.json</c>: what the notices beside a built game list,
/// and what NativeAOT's warning of an assembly is said of.
/// </summary>
/// <remarks>
/// A package counts that gives the game code as it runs - an assembly, or a native library - for the
/// runtime the build was for, which a game's executable is built for; not one that only builds it,
/// an analyzer or a build task, and not NativeAOT's own compiler, whose runtime is the .NET
/// runtime's, which the notices list on their own.
/// </remarks>
public static partial class NuGetAssets
{
    /// <summary>What the restore writes, in a project's <c>obj</c>.</summary>
    public const string FileName = "project.assets.json";

    /// <summary>The NuGet packages <paramref name="json"/>, a <c>project.assets.json</c>, says give a game code, in order of their ids.</summary>
    /// <exception cref="FormatException">It is not what a restore writes.</exception>
    public static IReadOnlyList<NuGetPackage> Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;

            // The runtime's own target where the build was for one, as a built game's is.
            JsonProperty[] targets = [.. root.GetProperty("targets").EnumerateObject()];
            if (targets.Length == 0)
            {
                return [];
            }

            JsonElement target = (targets.FirstOrDefault(found => found.Name.Contains('/', StringComparison.Ordinal)) is { Value.ValueKind: JsonValueKind.Object } specific ? specific : targets[0]).Value;
            string[] folders = root.TryGetProperty("packageFolders", out JsonElement kept) ? [.. kept.EnumerateObject().Select(folder => folder.Name)] : [];

            List<NuGetPackage> packages = [];
            foreach (JsonProperty library in target.EnumerateObject())
            {
                if (!library.Value.TryGetProperty("type", out JsonElement type) || type.GetString() != "package" || library.Name.Split('/') is not [string id, string version])
                {
                    continue;
                }

                if (id.StartsWith("Microsoft.DotNet.ILCompiler", StringComparison.OrdinalIgnoreCase) || id.StartsWith("runtime.", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string[] runtime = Assets(library.Value, "runtime");
                if (runtime.Length == 0 && Assets(library.Value, "native").Length == 0)
                {
                    continue;
                }

                string? path = root.GetProperty("libraries").TryGetProperty(library.Name, out JsonElement listed) && listed.TryGetProperty("path", out JsonElement at) ? at.GetString() : null;
                string? folder = path is null ? null : folders.Select(under => Path.Combine(under, path)).FirstOrDefault(Directory.Exists);
                string[] assemblies = [.. runtime.Where(asset => asset.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).Select(Path.GetFileNameWithoutExtension).OfType<string>()];
                packages.Add(new NuGetPackage(id, version, folder, assemblies));
            }

            return [.. packages.OrderBy(package => package.Id, StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception refused) when (refused is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new FormatException($"it is not what a restore writes: {refused.Message}", refused);
        }
    }

    /// <summary>
    /// What NativeAOT warned of in <paramref name="output"/>, a game's publish, of an assembly it cannot
    /// vouch for - <c>IL2104</c>, trimming it, <c>IL3053</c>, compiling it ahead of time - a note each,
    /// naming the NuGet package of <paramref name="packages"/> it is of.
    /// </summary>
    public static IReadOnlyList<string> Warned(string output, IReadOnlyList<NuGetPackage> packages)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(packages);

        var warned = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
        var dotnet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in output.Split('\n'))
        {
            foreach (Match match in Warning().Matches(line))
            {
                string assembly = match.Groups["assembly"].Value;
                if (!warned.TryGetValue(assembly, out SortedSet<string>? codes))
                {
                    codes = new SortedSet<string>(StringComparer.Ordinal);
                    warned[assembly] = codes;
                }

                codes.Add("IL" + match.Groups["code"].Value);

                // Said of the file it was read from: one of .NET's own, in the runtime's pack.
                if (line.Contains("microsoft.netcore.app.", StringComparison.OrdinalIgnoreCase))
                {
                    dotnet.Add(assembly);
                }
            }
        }

        List<string> notes = [];
        foreach ((string assembly, SortedSet<string> codes) in warned.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
        {
            string what = codes.Count == 2 ? "trimming it or compiling it ahead of time" : codes.Contains("IL2104") ? "trimming it" : "compiling it ahead of time";
            string whose = packages.FirstOrDefault(package => package.Assemblies.Contains(assembly, StringComparer.OrdinalIgnoreCase)) is { } package
                ? $"{package.Id} {package.Version}, a NuGet package the game uses,"
                : dotnet.Contains(assembly)
                    ? $"{assembly}, a part of .NET the game's code reaches,"
                    : $"{assembly}, which the game carries,";
            notes.Add($"{whose} may not work in the built game: NativeAOT cannot vouch for {what} ({string.Join(", ", codes)}), so try what of it the game uses in the built game");
        }

        return notes;
    }

    /// <summary>An asset list's files, less the placeholder NuGet writes for an empty one.</summary>
    private static string[] Assets(JsonElement library, string name) =>
        library.TryGetProperty(name, out JsonElement assets) && assets.ValueKind == JsonValueKind.Object
            ? [.. assets.EnumerateObject().Select(asset => asset.Name).Where(asset => !asset.EndsWith("_._", StringComparison.Ordinal))]
            : [];

    [GeneratedRegex(@"\bIL(?<code>2104|3053)\s*:\s*Assembly '(?<assembly>[^']+)'")]
    private static partial Regex Warning();
}
