using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A shader a material's Shader list offers: what <see cref="MaterialFileViewModel.PickShader"/>
/// takes, its file's name as words, and what it is under - its folders in the game's shaders, or its
/// package's name and its folders there.
/// </summary>
/// <param name="Shader">
/// What the list picks: <see cref="MaterialFileViewModel.StandardName"/>, a path in the game's
/// shaders, <c>effects/glow.wesl</c>, or a package's after its id, <c>acme.demo://glow.wesl</c>.
/// </param>
/// <param name="Name">
/// Its file's name as words, without its extension: <c>New Lit Shader</c>; the file's whole name
/// where another beside it would read the same.
/// </param>
/// <param name="Under">Its folders as words, its package's name first for a package's.</param>
/// <param name="Packaged">Whether it is a package's.</param>
public sealed record ShaderChoice(string Shader, string Name, IReadOnlyList<string> Under, bool Packaged)
{
    /// <summary>Its name after what it is under, as the list's box shows it: <c>Effects / Glow</c>.</summary>
    public string Title => Under.Count == 0 ? Name : $"{Place} / {Name}";

    /// <summary>What it is under, as one line: <c>Acme Demo / Effects</c>; empty for none.</summary>
    public string Place => string.Join(" / ", Under);
}

/// <summary>A folder of a material's Shader list: its name as words, the folders in it, then its shaders, each by name.</summary>
public sealed record ShaderFolder(string Name, IReadOnlyList<ShaderFolder> Folders, IReadOnlyList<ShaderChoice> Shaders);

/// <summary>
/// A material's Shader list as it is drawn: Bevy's own surface first, then the game's shaders in
/// their folders, then each package's under its name.
/// </summary>
/// <param name="Standard">Bevy's own surface.</param>
/// <param name="Game">The game's shaders: its folders, then those in none.</param>
/// <param name="Packages">Each package's shaders, by its name.</param>
public sealed record ShaderTree(ShaderChoice Standard, ShaderFolder Game, IReadOnlyList<ShaderFolder> Packages);

/// <summary>What a material's Shader list offers, named from where each shader is rather than from what its file says.</summary>
/// <remarks>
/// A path is unique, so no two shaders are offered by one name, and the name read is the file's in
/// the Project panel and the key a game's code loads it by, <c>Shaders.Glow</c>.
/// </remarks>
public static class ShaderChoices
{
    /// <summary>
    /// <paramref name="shaders"/> - the game's by their paths in its shaders, a package's after its
    /// id - as the list offers them, in the order it draws them, Bevy's own surface first.
    /// </summary>
    /// <param name="shaders">The shaders, as <see cref="ProjectViewModel.Shaders"/> lists them.</param>
    /// <param name="packageName">A package's name, by its id.</param>
    public static IReadOnlyList<ShaderChoice> Of(IEnumerable<string> shaders, Func<string, string> packageName) =>
        Flat(TreeOf(shaders, packageName));

    /// <summary><paramref name="shaders"/> as the list draws them: Bevy's own surface, the game's folders, then each package's.</summary>
    /// <param name="shaders">The shaders, as <see cref="ProjectViewModel.Shaders"/> lists them.</param>
    /// <param name="packageName">A package's name, by its id.</param>
    public static ShaderTree TreeOf(IEnumerable<string> shaders, Func<string, string> packageName)
    {
        ArgumentNullException.ThrowIfNull(shaders);
        ArgumentNullException.ThrowIfNull(packageName);

        List<ShaderChoice> made = [.. shaders.Select(shader => Choice(shader, packageName))];

        // Two in one folder that read the same, glow.wesl and glow.wgsl, keep their files' names.
        foreach (IGrouping<(string, string), ShaderChoice> same in made.GroupBy(choice => (choice.Place, choice.Name)).Where(group => group.Count() > 1))
        {
            foreach (ShaderChoice choice in same.ToList())
            {
                made[made.IndexOf(choice)] = choice with { Name = PackagePath.Split(choice.Shader).Inside.Split('/')[^1] };
            }
        }

        ShaderChoice standard = new(MaterialFileViewModel.StandardName, MaterialFileViewModel.StandardName, [], false);
        return new ShaderTree(
            standard,
            FolderOf(string.Empty, [.. made.Where(choice => !choice.Packaged)], 0),
            [.. made.Where(choice => choice.Packaged)
                .GroupBy(choice => choice.Under[0], StringComparer.Ordinal)
                .OrderBy(package => package.Key, StringComparer.OrdinalIgnoreCase)
                .Select(package => FolderOf(package.Key, [.. package], 1))]);
    }

    /// <summary>
    /// Those of <paramref name="choices"/> <paramref name="search"/> finds, by name or by where they
    /// are: those whose name starts with it first, then those whose name has it, then those under a
    /// folder or at a path that has it, each in the list's order. All of them for no search.
    /// </summary>
    public static IReadOnlyList<ShaderChoice> Matching(IReadOnlyList<ShaderChoice> choices, string search)
    {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(search);

        string wanted = search.Trim();
        if (wanted.Length == 0)
        {
            return choices;
        }

        int Rank(ShaderChoice choice) =>
            choice.Name.StartsWith(wanted, StringComparison.OrdinalIgnoreCase) ? 0
            : choice.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase) ? 1
            : choice.Title.Contains(wanted, StringComparison.OrdinalIgnoreCase) || choice.Shader.Contains(wanted, StringComparison.OrdinalIgnoreCase) ? 2
            : -1;

        return [.. choices
            .Select((choice, at) => (Choice: choice, At: at, Rank: Rank(choice)))
            .Where(found => found.Rank >= 0)
            .OrderBy(found => found.Rank)
            .ThenBy(found => found.At)
            .Select(found => found.Choice)];
    }

    /// <summary>The tree's shaders in the order it draws them: each folder's folders, then its own.</summary>
    private static List<ShaderChoice> Flat(ShaderTree tree)
    {
        List<ShaderChoice> flat = [tree.Standard];
        void Add(ShaderFolder folder)
        {
            foreach (ShaderFolder inside in folder.Folders)
            {
                Add(inside);
            }

            flat.AddRange(folder.Shaders);
        }

        Add(tree.Game);
        foreach (ShaderFolder package in tree.Packages)
        {
            Add(package);
        }

        return flat;
    }

    /// <summary>The folder <paramref name="depth"/> folders in that <paramref name="inside"/> are in: its folders by name, then its shaders by name.</summary>
    private static ShaderFolder FolderOf(string name, List<ShaderChoice> inside, int depth) => new(
        name,
        [.. inside
            .Where(choice => choice.Under.Count > depth)
            .GroupBy(choice => choice.Under[depth], StringComparer.Ordinal)
            .OrderBy(folder => folder.Key, StringComparer.OrdinalIgnoreCase)
            .Select(folder => FolderOf(folder.Key, [.. folder], depth + 1))],
        [.. inside.Where(choice => choice.Under.Count == depth).OrderBy(choice => choice.Name, StringComparer.OrdinalIgnoreCase)]);

    private static ShaderChoice Choice(string shader, Func<string, string> packageName)
    {
        (string? package, string inside) = PackagePath.Split(shader);
        string[] parts = inside.Split('/', StringSplitOptions.RemoveEmptyEntries);
        List<string> under = [.. parts[..^1].Select(Named)];
        if (package is not null)
        {
            under.Insert(0, packageName(package));
        }

        return new ShaderChoice(shader, Named(Path.GetFileNameWithoutExtension(parts[^1])), under, package is not null);
    }

    /// <summary>A file's or a folder's name as words, a dash or a space between words as an underscore is.</summary>
    private static string Named(string name) => Words.Of(name.Replace('-', '_').Replace(' ', '_'));
}
