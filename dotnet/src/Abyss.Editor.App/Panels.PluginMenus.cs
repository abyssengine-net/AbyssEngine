using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// What the game's plugins and its packages' put in the editor's menus: Tools, the kinds of entity
/// the Entity menu and the Hierarchy make, and a component's items in the Inspector — the game's own
/// first, then each package's under its name, as no package adds a menu of its own.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>
    /// Tools, after the Entity menu: the commands the game's plugins and its packages' put there,
    /// the game's own first, then each package's under its name; one grayed line where there are none.
    /// </summary>
    private void DrawToolsMenu()
    {
        bool open = Buttons.BeginMenu("Tools");
        _menuItems["Tools"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (!open)
        {
            return;
        }

        IReadOnlyList<PluginMenuGroup> groups = _editor.PluginMenus.Of(EditorMenuPlace.Tools);
        if (groups.Count == 0)
        {
            Buttons.MenuItem("No tools", enabled: false);
            _menuItems["Tools/No tools"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }

        PluginItems(groups, "Tools", item => _editor.RunTool(item), enabled: true);
        ImGui.EndMenu();
    }

    /// <summary>
    /// The kinds of entity plugins make, after the editor's own in the Entity menu and the Hierarchy's
    /// Create: a line between, then the game's own and each package's under its name.
    /// </summary>
    private void PluginMadeItems(Action<NewEntity> make, bool enabled)
    {
        IReadOnlyList<PluginMenuGroup> groups = _editor.PluginMenus.Of(EditorMenuPlace.Entity);
        if (groups.Count == 0)
        {
            return;
        }

        ImGui.Separator();
        PluginItems(groups, "Made", item => make(NewEntity.Filled(item.Name, item.Run)), enabled);
    }

    /// <summary>A component's items from plugins, after the Inspector's own on its section's menu: a line between, then each group.</summary>
    private void PluginComponentItems(InspectorViewModel inspector, InspectorSection section)
    {
        IReadOnlyList<PluginMenuGroup> groups = _editor.PluginMenus.OfComponent(section.Lead.Id);
        if (groups.Count == 0)
        {
            return;
        }

        ImGui.Separator();
        IReadOnlyList<ulong> entities = inspector.EntitiesWith(section);
        PluginItems(groups, "Component", item => _editor.DoToComponent(entities, item), entities.Count > 0);
    }

    /// <summary>
    /// A menu's items from plugins: the game's own, then a submenu for each package by its name, each
    /// item in its folders, in the order they were put there. Each is placed under
    /// <c><paramref name="menu"/>/</c> and its package's name and path, for the tests.
    /// </summary>
    private void PluginItems(IReadOnlyList<PluginMenuGroup> groups, string menu, Action<EditorMenuItem> picked, bool enabled) =>
        PluginItems([.. groups.Select(group => (group.Package, group.Items))], item => item.Path, menu, picked, enabled);

    /// <summary>
    /// What plugins put in a menu, as <see cref="PluginItems(IReadOnlyList{PluginMenuGroup}, string, Action{EditorMenuItem}, bool)"/>
    /// draws it: items or windows, each by its path, its folders and its name between slashes.
    /// </summary>
    private void PluginItems<T>(IReadOnlyList<(string? Package, IReadOnlyList<T> Items)> groups, Func<T, string> pathOf, string menu, Action<T> picked, bool enabled)
    {
        foreach ((string? package, IReadOnlyList<T> items) in groups)
        {
            if (package is null)
            {
                FolderItems(items, pathOf, 0, $"{menu}/", picked, enabled);
                continue;
            }

            bool open = Buttons.BeginMenu(package, enabled);
            _menuItems[$"{menu}/{package}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            if (open)
            {
                FolderItems(items, pathOf, 0, $"{menu}/{package}/", picked, enabled);
                ImGui.EndMenu();
            }
        }
    }

    /// <summary>The items of a folder <paramref name="depth"/> folders in: each item at it, and each folder deeper, where its first item is.</summary>
    private void FolderItems<T>(IReadOnlyList<T> items, Func<T, string> pathOf, int depth, string placed, Action<T> picked, bool enabled)
    {
        HashSet<string> drawn = new(StringComparer.Ordinal);
        foreach (T item in items)
        {
            string path = pathOf(item);
            string[] folders = MenuFolders(path);
            if (folders.Length == depth)
            {
                string name = MenuName(path);
                if (Buttons.MenuItem(name, enabled: enabled))
                {
                    picked(item);
                }

                _menuItems[placed + name] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                continue;
            }

            string folder = folders[depth];
            if (!drawn.Add(folder))
            {
                continue;
            }

            bool open = Buttons.BeginMenu(folder, enabled);
            _menuItems[placed + folder] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            if (open)
            {
                FolderItems([.. items.Where(other => MenuFolders(pathOf(other)) is { } parts && parts.Length > depth && parts[depth] == folder)], pathOf, depth + 1, $"{placed}{folder}/", picked, enabled);
                ImGui.EndMenu();
            }
        }
    }

    /// <summary>The same items for a Mac's menu bar: the game's own, then each package's as a submenu, each item in its folders.</summary>
    private static List<NativeItem> NativePluginItems(IReadOnlyList<PluginMenuGroup> groups, Action<EditorMenuItem> picked) =>
        NativePluginItems([.. groups.Select(group => (group.Package, group.Items))], item => item.Path, picked);

    /// <summary>What plugins put in a menu, for a Mac's menu bar: items or windows, each by its path.</summary>
    private static List<NativeItem> NativePluginItems<T>(IReadOnlyList<(string? Package, IReadOnlyList<T> Items)> groups, Func<T, string> pathOf, Action<T> picked)
    {
        List<NativeItem> made = [];
        foreach ((string? package, IReadOnlyList<T> items) in groups)
        {
            if (package is null)
            {
                made.AddRange(NativeFolder(items, pathOf, 0, picked));
            }
            else
            {
                made.Add(new() { Title = package, Items = NativeFolder(items, pathOf, 0, picked) });
            }
        }

        return made;
    }

    private static List<NativeItem> NativeFolder<T>(IReadOnlyList<T> items, Func<T, string> pathOf, int depth, Action<T> picked)
    {
        List<NativeItem> made = [];
        HashSet<string> drawn = new(StringComparer.Ordinal);
        foreach (T item in items)
        {
            string path = pathOf(item);
            string[] folders = MenuFolders(path);
            if (folders.Length == depth)
            {
                T chosen = item;
                made.Add(new() { Title = MenuName(path), Act = () => picked(chosen) });
                continue;
            }

            string folder = folders[depth];
            if (drawn.Add(folder))
            {
                made.Add(new()
                {
                    Title = folder,
                    Items = NativeFolder([.. items.Where(other => MenuFolders(pathOf(other)) is { } parts && parts.Length > depth && parts[depth] == folder)], pathOf, depth + 1, picked),
                });
            }
        }

        return made;
    }

    /// <summary>The folders a menu path is in, outermost first: its parts before its name.</summary>
    private static string[] MenuFolders(string path) => path.Split('/')[..^1];

    /// <summary>What a menu path reads: its last part.</summary>
    private static string MenuName(string path) => path[(path.LastIndexOf('/') + 1)..];
}
