using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>A component a plugin's item changes, or puts on what it makes; see <see cref="PluginMenusViewModelTests"/>.</summary>
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
public struct Lifted
{
    public float Height;
}

/// <summary>
/// What plugins put in the editor's menus: the game's own first, then each package's under its
/// name, a plugin told to its package by its namespace; what a command did to the world one step
/// of the undo, and one that did nothing none; a component's item one step of the undo; an entity a
/// plugin makes filled as it is made, and again as a redo makes it again.
/// </summary>
public sealed class PluginMenusViewModelTests
{
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }

    private static EditorMenuItem Item(EditorMenuPlace place, string path, Type? plugin, ComponentId component = default) =>
        new(place, path, plugin, component, (_, _) => { });

    /// <summary>
    /// The game's own items come first, outside any package; then each package's, by its name, a
    /// plugin under a package's namespace its, the longest namespace that holds it chosen; a
    /// component's items are those of its menu alone.
    /// </summary>
    [Fact]
    public void TheGamesItemsComeFirstThenEachPackagesByName()
    {
        var menus = new PluginMenusViewModel();
        ComponentId surface = new(7);
        menus.Use(
            [
                Item(EditorMenuPlace.Tools, "Text/Bake", typeof(System.Text.StringBuilder)),
                Item(EditorMenuPlace.Tools, "Check", typeof(PluginMenusViewModelTests)),
                Item(EditorMenuPlace.Tools, "Collect", typeof(List<int>)),
                Item(EditorMenuPlace.Tools, "Loose", null),
                Item(EditorMenuPlace.Entity, "Roads/Straight Road", typeof(System.Text.StringBuilder)),
                Item(EditorMenuPlace.Component, "Bake", typeof(List<int>), surface),
                Item(EditorMenuPlace.Component, "Other", typeof(List<int>), new ComponentId(8)),
            ],
            [("System", "Runtime"), ("System.Text", "Words"), ("Acme.Roads", "Roads")]);

        Assert.Equal("Words", menus.PackageOf(typeof(System.Text.StringBuilder)));
        Assert.Equal("Runtime", menus.PackageOf(typeof(List<int>)));
        Assert.Null(menus.PackageOf(typeof(PluginMenusViewModelTests)));
        Assert.Null(menus.PackageOf(null));

        IReadOnlyList<PluginMenuGroup> tools = menus.Of(EditorMenuPlace.Tools);
        Assert.Equal([null, "Runtime", "Words"], tools.Select(group => group.Package));
        Assert.Equal(["Check", "Loose"], tools[0].Items.Select(item => item.Path));
        Assert.Equal(["Text/Bake"], tools[2].Items.Select(item => item.Path));

        PluginMenuGroup made = Assert.Single(menus.Of(EditorMenuPlace.Entity));
        Assert.Equal("Words", made.Package);
        Assert.Equal("Bake", Assert.Single(Assert.Single(menus.OfComponent(surface)).Items).Name);
        Assert.Empty(menus.OfComponent(new ComponentId(9)));
    }

    /// <summary>A command that changes nothing in the world runs, and is no step of the undo: the scene is as it was saved.</summary>
    [Fact]
    public void ACommandThatChangesNothingIsNoStep()
    {
        using World world = World.Create();
        using var schedule = new Schedule(world);
        int ran = 0;
        schedule.ToolsMenu("Say Hello", _ => ran++);
        var editor = new EditorViewModel(new Immediately(world));

        editor.RunTool(world.MenuItems[0]);
        editor.Show();
        Assert.Equal(1, ran);
        Assert.False(editor.History.Unsaved);
        Assert.False(editor.History.CanUndo);
    }

    /// <summary>
    /// Whatever a command did to the world is one step of the undo, named as the command is: undone,
    /// the world is as the command found it, what it made gone; done again, as it left it.
    /// </summary>
    [Fact]
    public void WhatACommandDidIsAStepOfTheUndo()
    {
        using World world = World.Create();
        ComponentType<Lifted> lifted = world.RegisterComponent<Lifted>(nameof(Lifted));
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(lifted.Id), 1).Entities[0];
        world.Apply(commands);
        using var schedule = new Schedule(world);
        schedule.ToolsMenu("Bake All", into =>
        {
            into.WriteComponent(entity, lifted.Id, 0, BitConverter.GetBytes(5f));
            CommandBuffer more = into.CreateCommandBuffer();
            more.Spawn(into.CreateArchetype(lifted.Id), 1);
            into.Apply(more);
        });
        var editor = new EditorViewModel(new Immediately(world));
        int before = world.EntityCount;

        editor.RunTool(world.MenuItems[0]);
        editor.Show();
        Assert.Equal("Undo Bake All", editor.History.UndoName);
        Assert.True(editor.History.Unsaved);
        Assert.Equal((5f, before + 1), (Height(world, lifted, entity), world.EntityCount));

        editor.History.Undo.Execute(null);
        Assert.Equal((0f, before), (Height(world, lifted, entity), world.EntityCount));
        Assert.False(editor.History.Unsaved);

        editor.History.Redo.Execute(null);
        Assert.Equal((5f, before + 1), (Height(world, lifted, entity), world.EntityCount));
        editor.History.Undo.Execute(null);
        Assert.Equal((0f, before), (Height(world, lifted, entity), world.EntityCount));
    }

    /// <summary>
    /// What a command does to the Scene panel's camera, the editor's, is no step; nor is anything a
    /// command does while the game plays, which Stop puts back.
    /// </summary>
    [Fact]
    public void TheCameraAndPlayingAreNoStep()
    {
        using World world = World.Create();
        ComponentType<Lifted> lifted = world.RegisterComponent<Lifted>(nameof(Lifted));
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong camera = commands.Spawn(world.CreateArchetype(lifted.Id), 1).Entities[0];
        world.Apply(commands);
        using var schedule = new Schedule(world);
        float height = 0f;
        schedule.ToolsMenu("Lift", into => into.WriteComponent(camera, lifted.Id, 0, BitConverter.GetBytes(height += 1f)));
        var editor = new EditorViewModel(new Immediately(world)) { CameraEntity = camera };

        editor.RunTool(world.MenuItems[0]);
        editor.Show();
        Assert.Equal(1f, Height(world, lifted, camera));
        Assert.False(editor.History.CanUndo);

        editor.CameraEntity = 0;
        editor.Play.Report(PlayState.Playing);
        editor.RunTool(world.MenuItems[0]);
        editor.Show();
        Assert.Equal(2f, Height(world, lifted, camera));
        Assert.False(editor.History.CanUndo);
    }

    private static float Height(World world, ComponentType<Lifted> lifted, ulong entity)
    {
        Span<byte> bytes = stackalloc byte[4];
        world.ReadComponent(entity, lifted.Id, bytes);
        return BitConverter.ToSingle(bytes);
    }

    /// <summary>
    /// A component's item is one step of the undo, named as the item is, once the engine has done it:
    /// undone, the component is as it was, and done again, as the item left it.
    /// </summary>
    [Fact]
    public void AComponentsItemIsAStepOfTheUndo()
    {
        using World world = World.Create();
        ComponentType<Lifted> lifted = world.RegisterComponent<Lifted>(nameof(Lifted));
        using var schedule = new Schedule(world);
        schedule.ComponentMenu("Lift", (World _, ulong _, ref Lifted held) => held.Height += 2f);
        var editor = new EditorViewModel(new Immediately(world));
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(lifted.Id), 1).Entities[0];
        world.Apply(commands);

        editor.DoToComponent([entity], world.MenuItems[0]);
        editor.Show();
        Assert.Equal("Undo Lift", editor.History.UndoName);
        Assert.Equal(2f, Height());

        editor.History.Undo.Execute(null);
        Assert.Equal(0f, Height());
        editor.History.Redo.Execute(null);
        Assert.Equal(2f, Height());

        float Height()
        {
            Span<byte> bytes = stackalloc byte[4];
            world.ReadComponent(entity, lifted.Id, bytes);
            return BitConverter.ToSingle(bytes);
        }
    }

    /// <summary>An entity a plugin's item makes is filled as it is made, taken out by an undo with what it was given, and made and filled again by a redo.</summary>
    [Fact]
    public void AnEntityAPluginMakesIsFilledAsItIsMade()
    {
        using World world = World.Create();
        ComponentType<Lifted> lifted = world.RegisterComponent<Lifted>(nameof(Lifted));
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world)) { Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0] };
        editor.Refresh();
        editor.Show();
        List<ulong> filled = [];

        Assert.True(editor.Hierarchy.Create(NewEntity.Filled("Straight Road", (into, entity) =>
        {
            filled.Add(entity);
            into.AddComponent(entity, lifted.Id);
        }), null));
        ulong made = Assert.Single(filled);
        Assert.Contains(lifted.Id, world.ComponentsOf(made));
        Assert.Equal("Straight Road", world.EntityName(made));

        editor.History.Undo.Execute(null);
        Assert.ThrowsAny<Exception>(() => world.ComponentsOf(made));
        editor.History.Redo.Execute(null);
        Assert.Equal(2, filled.Count);
        Assert.Contains(lifted.Id, world.ComponentsOf(filled[1]));
    }
}
