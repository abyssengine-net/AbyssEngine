using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>Which of the editor's menus a plugin's item goes in; see <see cref="Schedule.ToolsMenu"/>.</summary>
public enum EditorMenuPlace
{
    /// <summary>Tools: a command the editor runs.</summary>
    Tools,

    /// <summary>The Entity menu and the Hierarchy's Create: what the editor makes an entity of.</summary>
    Entity,

    /// <summary>A component's menu in the Inspector: what is done to that component.</summary>
    Component,
}

/// <summary>
/// An item a plugin put in one of the editor's menus: where, by the path it gave — folders and its
/// name, between slashes — the plugin that put it there, and what it does. The editor puts it under
/// the plugin's package's name, and the game's own items first; see <see cref="Schedule.ToolsMenu"/>.
/// </summary>
/// <param name="Place">The menu it is in.</param>
/// <param name="Path">Its folders and its name, between slashes: <c>Roads/Straight Road</c>.</param>
/// <param name="Plugin">The plugin that put it there, or null for none.</param>
/// <param name="Component">The component it is on the menu of, for <see cref="EditorMenuPlace.Component"/>; none otherwise.</param>
/// <param name="Run">What it does: given the world, and the entity it is made on or done to; none for a command.</param>
public sealed record EditorMenuItem(EditorMenuPlace Place, string Path, Type? Plugin, ComponentId Component, Action<World, ulong> Run)
{
    /// <summary>What it reads: the last part of its path.</summary>
    public string Name => Path[(Path.LastIndexOf('/') + 1)..];

    /// <summary>The folders it is in, outermost first: the parts of its path before its name.</summary>
    public IReadOnlyList<string> Folders => Path.Split('/')[..^1];

    /// <summary>How many bytes its component is, for <see cref="EditorMenuPlace.Component"/>: what is read of it before and after.</summary>
    internal int ComponentSize { get; init; }
}

/// <summary>What a component's item in the Inspector does to it: changed through <paramref name="component"/>, written back after.</summary>
/// <typeparam name="T">The component.</typeparam>
/// <param name="world">The editor's world.</param>
/// <param name="entity">The entity it is on.</param>
/// <param name="component">The component, as it is on the entity, written back once this returns.</param>
public delegate void ComponentMenuAction<T>(World world, ulong entity, ref T component)
    where T : unmanaged;

/// <remarks>Items a plugin puts in the editor's menus; see <see cref="ToolsMenu"/>.</remarks>
public sealed partial class Schedule
{
    private readonly List<EditorMenuItem> _menuItems = [];

    /// <summary>
    /// Puts a command in the editor's Tools menu, under the plugin's package's name — the game's own
    /// first, outside any — at <paramref name="path"/>, its folders and its name between slashes;
    /// picked, the editor runs it. For an <see cref="EditorOnlyAttribute"/> plugin's
    /// <see cref="IPlugin.Build"/>; let go of with this schedule.
    /// </summary>
    /// <remarks>
    /// Whatever it changes in the world is one step of the undo, named as the item is, which the
    /// editor finds by keeping the world as it runs; one that changes nothing is no step. One that
    /// throws is said in the logs.
    /// </remarks>
    /// <returns>This schedule, for chaining.</returns>
    public Schedule ToolsMenu(string path, Action<World> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return AddMenuItem(EditorMenuPlace.Tools, path, default, (world, _) => run(world));
    }

    /// <summary>
    /// Puts a kind of entity in the editor's Entity menu and the Hierarchy's Create menu, under the
    /// plugin's package's name, at <paramref name="path"/>: picked, the editor makes an entity named
    /// as the item is, where the menu makes one, and has <paramref name="fill"/> give it what it is
    /// made of — its components, what is under it — in the same step of the undo; made again by a
    /// redo, it is filled again. For an <see cref="EditorOnlyAttribute"/> plugin's
    /// <see cref="IPlugin.Build"/>; let go of with this schedule.
    /// </summary>
    /// <returns>This schedule, for chaining.</returns>
    public Schedule EntityMenu(string path, Action<World, ulong> fill)
    {
        ArgumentNullException.ThrowIfNull(fill);
        return AddMenuItem(EditorMenuPlace.Entity, path, default, fill);
    }

    /// <summary>
    /// Puts an item on the menu of every <typeparamref name="T"/> the Inspector shows, at
    /// <paramref name="path"/>: picked, <paramref name="act"/> changes that component, which is
    /// written back as one step of the undo. For an <see cref="EditorOnlyAttribute"/> plugin's
    /// <see cref="IPlugin.Build"/>; let go of with this schedule.
    /// </summary>
    /// <remarks>Only what it changes of the component is undone. One that throws is said in the logs, and the component left as it was.</remarks>
    /// <returns>This schedule, for chaining.</returns>
    public Schedule ComponentMenu<T>(string path, ComponentMenuAction<T> act)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(act);
        ComponentType<T> type = World.Component<T>();

        void Act(World world, ulong entity)
        {
            int size = ComponentType<T>.Size;
            Span<byte> bytes = size <= 1024 ? stackalloc byte[size] : new byte[size];
            world.ReadComponent(entity, type.Id, bytes);
            T held = MemoryMarshal.Read<T>(bytes);
            act(world, entity, ref held);
            MemoryMarshal.Write(bytes, in held);
            world.WriteComponent(entity, type.Id, 0, bytes);
        }

        return AddMenuItem(EditorMenuPlace.Component, path, type.Id, Act, ComponentType<T>.Size);
    }

    private Schedule AddMenuItem(EditorMenuPlace place, string path, ComponentId component, Action<World, ulong> run, int componentSize = 0)
    {
        Schedule root = _fixedOf ?? this;
        var item = new EditorMenuItem(place, MenuPath(path, "menu item"), root._building, component, run)
        {
            ComponentSize = componentSize,
        };
        root._menuItems.Add(item);
        World.AddMenuItem(item);
        return this;
    }

    /// <summary>A path in a menu, each part trimmed: folders and a name between slashes, each something.</summary>
    /// <param name="path">The path given.</param>
    /// <param name="what">What it is a path of, for what is said where it is none: <c>menu item</c>.</param>
    /// <exception cref="ArgumentException">A part of it is nothing.</exception>
    private static string MenuPath(string path, string what)
    {
        ArgumentNullException.ThrowIfNull(path);
        string[] parts = path.Split('/');
        if (parts.Any(part => part.Trim().Length == 0))
        {
            throw new ArgumentException($"'{path}' is no {what}: its folders and its name, between slashes, each something", nameof(path));
        }

        return string.Join('/', parts.Select(part => part.Trim()));
    }

    /// <summary>Takes this schedule's items out of the editor's menus, as it goes.</summary>
    private void ForgetMenuItems()
    {
        foreach (EditorMenuItem item in _menuItems)
        {
            World.RemoveMenuItem(item);
        }

        _menuItems.Clear();
    }
}

/// <remarks>The items plugins put in the editor's menus; see <see cref="Schedule.ToolsMenu"/>.</remarks>
public sealed partial class World
{
    private readonly List<EditorMenuItem> _menuItems = [];

    /// <summary>The items plugins put in the editor's menus, in the order they were put there.</summary>
    public IReadOnlyList<EditorMenuItem> MenuItems => _menuItems;

    /// <summary>Moves on whenever an item is put in or taken out: what the editor reads them again at.</summary>
    public int MenuItemsVersion { get; private set; }

    internal void AddMenuItem(EditorMenuItem item)
    {
        _menuItems.Add(item);
        MenuItemsVersion++;
    }

    internal void RemoveMenuItem(EditorMenuItem item)
    {
        if (_menuItems.Remove(item))
        {
            MenuItemsVersion++;
        }
    }

    /// <summary>Runs a plugin's Tools command; one that throws is said in the logs. Engine thread.</summary>
    /// <returns>Whether it ran through.</returns>
    public bool RunTool(EditorMenuItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return RunCommand(item.Name, world => item.Run(world, 0));
    }

    /// <summary>
    /// Runs a plugin's command called <paramref name="name"/> — a Tools item's, or a window's
    /// (<see cref="EditorUi.Command"/>); one that throws is said in the logs. Engine thread.
    /// </summary>
    /// <returns>Whether it ran through.</returns>
    public bool RunCommand(string name, Action<World> run)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(run);
        ThrowIfDisposed();
        try
        {
            run(this);
            return true;
        }
        catch (Exception failed) when (failed is not OutOfMemoryException)
        {
            Log.Write(LogSeverity.Warning, "editor", $"{name} failed: {failed.Message}");
            return false;
        }
    }

    /// <summary>
    /// Has a plugin's item change the component it is on the menu of, on <paramref name="entity"/>:
    /// the component's bytes before and after, for the step of the undo; null where it is no
    /// component's item, or it threw, which is said in the logs and leaves the component as it was.
    /// Engine thread.
    /// </summary>
    /// <exception cref="AbyssException">The entity is gone, or does not carry the component.</exception>
    public (byte[] Before, byte[] After)? RunComponentItem(EditorMenuItem item, ulong entity)
    {
        ArgumentNullException.ThrowIfNull(item);
        ThrowIfDisposed();
        if (item.Place != EditorMenuPlace.Component || item.ComponentSize <= 0)
        {
            return null;
        }

        var before = new byte[item.ComponentSize];
        ReadComponent(entity, item.Component, before);
        try
        {
            item.Run(this, entity);
        }
        catch (Exception failed) when (failed is not OutOfMemoryException and not AbyssException)
        {
            Log.Write(LogSeverity.Warning, "editor", $"{item.Name} could not be done to {NameOf(item.Component)}: {failed.Message}");
            WriteComponent(entity, item.Component, 0, before);
            return null;
        }

        var after = new byte[item.ComponentSize];
        ReadComponent(entity, item.Component, after);
        return (before, after);
    }
}
