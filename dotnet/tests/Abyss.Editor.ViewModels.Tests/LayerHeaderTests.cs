using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The layer in the Inspector's header: shown and set there as one change, alone or with everything
/// under it every level down, which undone gives each back the layer it was on; several picked set
/// together; and no section or Add Component line of its own.
/// </summary>
public sealed class LayerHeaderTests : IDisposable
{
    private readonly List<World> _worlds = [];

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }
    }

    /// <summary>An editor on a world, which makes what the hierarchy makes and says what it made last.</summary>
    private (EditorViewModel Editor, World World, Func<ulong> Made) Editor()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(AppContext.BaseDirectory, "assets")) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        ulong made = 0;
        editor.Maker = (into, document) => made = SceneFile.Apply(into, document).Entities[0];
        Shown(editor);
        return (editor, world, () => made);
    }

    private static void Shown(EditorViewModel editor)
    {
        editor.Refresh();
        editor.Show();
    }

    private static void Pick(EditorViewModel editor, ulong entity)
    {
        editor.Select(entity);
        Shown(editor);
    }

    private static ulong Under(EditorViewModel editor, Func<ulong> made, ulong parent)
    {
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, editor.Hierarchy.Entities.Single(row => row.Id == parent)));
        ulong child = made();
        Shown(editor);
        return child;
    }

    /// <summary>
    /// An entity is on Default; put on a layer alone, what is under it stays where it is; put on one
    /// with its children, each under it every level down goes too, and undone each is back on the layer
    /// it was on, the one already elsewhere included; done again, all go once more. No Layer section,
    /// and Add Component does not offer it.
    /// </summary>
    [Fact]
    public void ALayerIsSetAloneOrWithEverythingUnderIt()
    {
        (EditorViewModel editor, World world, Func<ulong> made) = Editor();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, null));
        ulong knight = made();
        Shown(editor);
        ulong arm = Under(editor, made, knight);
        ulong hand = Under(editor, made, arm);
        world.SetLayer(arm, 3);

        Pick(editor, knight);
        EntityHeaderViewModel header = editor.Inspector.EntityHeader;
        Assert.Equal(0, header.Layer);
        Assert.True(header.HasChildren);
        Assert.False(header.LayerMixed);

        int before = editor.History.Count;
        header.SetLayer(0, children: false);
        Assert.Equal(before, editor.History.Count);

        header.SetLayer(8, children: false);
        Assert.Equal(before + 1, editor.History.Count);
        Assert.Equal("Undo change layer", editor.History.UndoName);
        Assert.Equal([8, 3, 0], new[] { knight, arm, hand }.Select(world.LayerOf));
        editor.History.Undo.Execute();
        Assert.Equal([0, 3, 0], new[] { knight, arm, hand }.Select(world.LayerOf));
        Assert.DoesNotContain(world.ComponentByName("EntityLayer")!.Value, world.ComponentsOf(knight));

        Shown(editor);
        header.SetLayer(8, children: true);
        Assert.Equal("Undo change layer of it and its children", editor.History.UndoName);
        Assert.Equal([8, 8, 8], new[] { knight, arm, hand }.Select(world.LayerOf));
        Shown(editor);
        Assert.Equal(8, header.Layer);
        editor.History.Undo.Execute();
        Assert.Equal([0, 3, 0], new[] { knight, arm, hand }.Select(world.LayerOf));
        editor.History.Redo.Execute();
        Assert.Equal([8, 8, 8], new[] { knight, arm, hand }.Select(world.LayerOf));

        // Already on it, with its children asked to go too: each under it put on it, which is a change.
        editor.History.Undo.Execute();
        world.SetLayer(knight, 8);
        Shown(editor);
        header.SetLayer(8, children: true);
        Assert.Equal([8, 8, 8], new[] { knight, arm, hand }.Select(world.LayerOf));
        editor.History.Undo.Execute();
        Assert.Equal([8, 3, 0], new[] { knight, arm, hand }.Select(world.LayerOf));

        Pick(editor, hand);
        Assert.False(editor.Inspector.EntityHeader.HasChildren);
        Assert.DoesNotContain(editor.Inspector.Sections, section => section.Title is "Entity Layer" or "EntityLayer");
        editor.Inspector.AddComponent.Open();
        Shown(editor);
        Assert.DoesNotContain(editor.Inspector.AddComponent.Results, entry => entry.Component == "EntityLayer");
    }

    /// <summary>Two picked on different layers: shown as differing, and one pick puts both on it as one change.</summary>
    [Fact]
    public void SeveralPickedArePutOnALayerTogether()
    {
        (EditorViewModel editor, World world, Func<ulong> made) = Editor();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, null));
        ulong first = made();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, null));
        ulong second = made();
        Shown(editor);
        world.SetLayer(second, 4);
        Shown(editor);
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == first));
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == second), toggle: true);
        Shown(editor);
        Shown(editor);

        EntityHeaderViewModel header = editor.Inspector.EntityHeader;
        Assert.True(header.LayerMixed);

        int before = editor.History.Count;
        header.SetLayer(9, children: false);
        Assert.Equal(before + 1, editor.History.Count);
        Assert.Equal((9, 9), (world.LayerOf(first), world.LayerOf(second)));
        editor.History.Undo.Execute();
        Assert.Equal((0, 4), (world.LayerOf(first), world.LayerOf(second)));
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
