using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>Some of a menu's items from plugins: the game's own, with no package, or one package's, by its name.</summary>
/// <param name="Package">The package's name, as its manifest says it; null for the game's own.</param>
/// <param name="Items">Its items, in the order they were put there.</param>
public sealed record PluginMenuGroup(string? Package, IReadOnlyList<EditorMenuItem> Items);

/// <summary>
/// The items the game's plugins and its packages' put in the editor's menus — Tools, the Entity menu
/// and the Hierarchy's Create, a component's menu in the Inspector — each under its package's name,
/// as no package adds a menu of its own or puts anything among the editor's.
/// </summary>
/// <remarks>
/// <para>
/// <b>Whose an item is</b> is told by the plugin that put it there: a package's C# is in the
/// namespace its manifest names (<see cref="PackageManifest.Namespace"/>), and a plugin in it, or
/// under it, is the package's; anything else is the game's own, listed first, outside any.
/// </para>
/// <para>Interface thread.</para>
/// </remarks>
public sealed class PluginMenusViewModel
{
    private IReadOnlyList<EditorMenuItem> _items = [];
    private IReadOnlyList<(string Namespace, string Name)> _packages = [];

    /// <summary>Every item, in the order they were put there.</summary>
    public IReadOnlyList<EditorMenuItem> Items => _items;

    /// <summary>Takes the world's items, and the game's packages' namespaces and names to say whose each is.</summary>
    /// <param name="items">The world's items (<see cref="World.MenuItems"/>).</param>
    /// <param name="packages">Each package's namespace and name.</param>
    public void Use(IReadOnlyList<EditorMenuItem> items, IEnumerable<(string Namespace, string Name)> packages)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(packages);
        _items = [.. items];
        _packages = [.. packages.OrderByDescending(package => package.Namespace.Length)];
    }

    /// <summary>The name of the package a plugin is of, or null for the game's own.</summary>
    public string? PackageOf(Type? plugin)
    {
        string? space = plugin?.Namespace;
        if (space is null)
        {
            return null;
        }

        foreach ((string named, string name) in _packages)
        {
            if (space == named || space.StartsWith(named + ".", StringComparison.Ordinal))
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>The items of a menu, the game's own first, then each package's, by its name.</summary>
    public IReadOnlyList<PluginMenuGroup> Of(EditorMenuPlace place) => Grouped(_items.Where(item => item.Place == place));

    /// <summary>The items of a component's menu in the Inspector, grouped as <see cref="Of"/> groups them.</summary>
    public IReadOnlyList<PluginMenuGroup> OfComponent(ComponentId component) =>
        Grouped(_items.Where(item => item.Place == EditorMenuPlace.Component && item.Component == component));

    private List<PluginMenuGroup> Grouped(IEnumerable<EditorMenuItem> items) =>
        [.. items
            .GroupBy(item => PackageOf(item.Plugin))
            .OrderBy(group => group.Key is not null)
            .ThenBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(group => new PluginMenuGroup(group.Key, [.. group]))];
}
