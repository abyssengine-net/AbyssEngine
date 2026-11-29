using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The eye in the Inspector's header: Bevy's <c>Visibility</c> shown and set there, given to an
/// entity that has none on the first change and taken off again as that is undone; hidden by what is
/// above; several picked set together; and no Visibility section or Add Component line of its own.
/// </summary>
public sealed class VisibilityEyeTests : IDisposable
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

    /// <summary>
    /// An empty entity has its Visibility, Inherited, as every entity with a transform has; a click
    /// hides it as one change, which undone makes it Inherited again; a click shows it again, and
    /// Visible is set on purpose.
    /// No Visibility section, and Add Component does not offer it.
    /// </summary>
    [Fact]
    public void TheEyeHidesAnEntityAndGivesItVisibilityAsItDoes()
    {
        (EditorViewModel editor, World world, Func<ulong> made) = Editor();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, null));
        ulong entity = made();
        Pick(editor, entity);
        EntityHeaderViewModel header = editor.Inspector.EntityHeader;
        Assert.Equal(EntityVisibility.Inherited, world.VisibilityOf(entity));
        Assert.Equal(EntityVisibility.Inherited, header.Visibility);

        int before = editor.History.Count;
        header.Visibility = EntityVisibility.Inherited;
        Assert.Equal(before, editor.History.Count);
        Assert.Equal(EntityVisibility.Inherited, world.VisibilityOf(entity));

        header.ToggleVisibility();
        Assert.Equal(before + 1, editor.History.Count);
        Assert.Equal("Undo hide", editor.History.UndoName);
        Assert.Equal(EntityVisibility.Hidden, world.VisibilityOf(entity));
        Shown(editor);
        Assert.Equal(EntityVisibility.Hidden, header.Visibility);
        Assert.DoesNotContain(editor.Inspector.Sections, section => section.Title == "Visibility");
        editor.Inspector.AddComponent.Open();
        Shown(editor);
        Assert.DoesNotContain(editor.Inspector.AddComponent.Results, entry => entry.Component == "Visibility");

        editor.History.Undo.Execute();
        Assert.Equal(EntityVisibility.Inherited, world.VisibilityOf(entity));
        editor.History.Redo.Execute();
        Assert.Equal(EntityVisibility.Hidden, world.VisibilityOf(entity));

        Shown(editor);
        header.ToggleVisibility();
        Assert.Equal(EntityVisibility.Inherited, world.VisibilityOf(entity));
        Shown(editor);
        header.Visibility = EntityVisibility.Visible;
        Assert.Equal(EntityVisibility.Visible, world.VisibilityOf(entity));
        Shown(editor);
        header.ToggleVisibility();
        Assert.Equal(EntityVisibility.Hidden, world.VisibilityOf(entity));
        Assert.Equal("Undo hide", editor.History.UndoName);
        editor.History.Undo.Execute();
        Assert.Equal(EntityVisibility.Visible, world.VisibilityOf(entity));

        // Hidden, and another entity picked before a capture says so: the other shown as it is.
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, null));
        ulong other = made();
        Shown(editor);
        Pick(editor, entity);
        header.ToggleVisibility();
        editor.Select(other);
        Shown(editor);
        Assert.Equal(EntityVisibility.Hidden, world.VisibilityOf(entity));
        Assert.Equal(EntityVisibility.Inherited, header.Visibility);
    }

    /// <summary>
    /// A sprite set Inherited under a hidden entity is hidden by it, which the header says by name; set
    /// Visible, or the entity above shown again, it is not.
    /// </summary>
    [Fact]
    public void TheHeaderSaysWhatAboveHidesIt()
    {
        (EditorViewModel editor, World world, Func<ulong> made) = Editor();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, null));
        ulong knight = made();
        Shown(editor);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sprites[1], editor.Hierarchy.Entities.Single(row => row.Id == knight)));
        ulong body = made();
        Assert.True(world.SetVisibility(knight, EntityVisibility.Hidden));

        Pick(editor, body);
        EntityHeaderViewModel header = editor.Inspector.EntityHeader;
        Assert.Equal(EntityVisibility.Inherited, header.Visibility);
        Assert.Equal("Entity", header.HiddenAbove);

        header.Visibility = EntityVisibility.Visible;
        Assert.Null(header.HiddenAbove);
        Shown(editor);
        Assert.Null(header.HiddenAbove);
        header.Visibility = EntityVisibility.Inherited;
        Shown(editor);
        Assert.Equal("Entity", header.HiddenAbove);
        world.SetVisibility(knight, EntityVisibility.Inherited);
        Shown(editor);
        Assert.Null(header.HiddenAbove);
    }

    /// <summary>Two picked, the one in front hidden: shown as differing, and a click hides both as one change.</summary>
    [Fact]
    public void SeveralPickedAreHiddenTogether()
    {
        (EditorViewModel editor, World world, Func<ulong> made) = Editor();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sprites[1], null));
        ulong first = made();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sprites[2], null));
        ulong second = made();
        Shown(editor);
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == first));
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == second), toggle: true);
        Shown(editor);

        // The one in front hidden, the other not.
        ulong front = editor.Inspector.Entity;
        ulong other = front == first ? second : first;
        world.SetVisibility(front, EntityVisibility.Hidden);
        Shown(editor);
        Shown(editor);
        EntityHeaderViewModel header = editor.Inspector.EntityHeader;
        Assert.Equal(EntityVisibility.Hidden, header.Visibility);
        Assert.True(header.VisibilityMixed);
        Assert.Null(header.HiddenAbove);

        int before = editor.History.Count;
        header.ToggleVisibility();
        Assert.Equal(before + 1, editor.History.Count);
        Assert.Equal((EntityVisibility.Hidden, EntityVisibility.Hidden), (world.VisibilityOf(front), world.VisibilityOf(other)));
        editor.History.Undo.Execute();
        Assert.Equal((EntityVisibility.Hidden, EntityVisibility.Inherited), (world.VisibilityOf(front), world.VisibilityOf(other)));
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
