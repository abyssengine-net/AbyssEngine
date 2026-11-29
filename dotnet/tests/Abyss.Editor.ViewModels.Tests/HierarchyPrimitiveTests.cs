using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;
using Abyss.Native;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The six 3D objects made in the hierarchy, as its 3D Object menu makes them: a Cube, a Sphere, a
/// Capsule, a Cylinder, a Plane and a Quad, each drawn with the engine's mesh of its name and a
/// white surface of its own.
/// </summary>
public sealed class HierarchyPrimitiveTests
{
    /// <summary>
    /// Each is written as a file would say it: its name, a transform and nothing turned, drawn with
    /// the mesh of its name, which the file names and gives no path for, and a surface the file
    /// writes out, Bevy's white; a light or an empty one is drawn with nothing.
    /// </summary>
    [Fact]
    public void EachIsWrittenDrawnWithTheEnginesMeshOfItsName()
    {
        Assert.Equal(
            ["Cube", "Sphere", "Capsule", "Cylinder", "Plane", "Quad"],
            NewEntity.Objects.Select(what => what.Name));

        foreach (NewEntity what in NewEntity.Objects)
        {
            SceneDocument document = what.Document(what.Name, atTop: true);
            SceneEntity entity = Assert.Single(document.Entities);

            Assert.Equal(what.Name, entity.Mesh);
            Assert.Empty(Assert.Single(entity.Components).Fields);

            SceneAsset mesh = Assert.Single(document.Assets, asset => asset.Kind == SceneAssetKind.Mesh);
            Assert.Equal((what.Name, (string?)null), (mesh.Name, mesh.Path));

            SceneAsset surface = Assert.Single(document.Assets, asset => asset.Kind == SceneAssetKind.Material);
            Assert.Equal(entity.Material, surface.Name);
            Assert.Equal(new SceneMaterial(), surface.Material);
            Assert.Equal((1f, 1f, 1f), (surface.Material!.Red, surface.Material.Green, surface.Material.Blue));
        }

        foreach (NewEntity what in NewEntity.Lights.Append(NewEntity.Empty))
        {
            Assert.Empty(what.Document(what.Name, atTop: true).Assets);
            Assert.Null(what.Written(what.Name, atTop: true).Mesh);
        }
    }

    /// <summary>
    /// Against a world: a cube is made in the scene, named, picked and drawn with the engine's Cube
    /// and a white surface; a second is <i>Cube (1)</i>, drawn with the same mesh and a surface of
    /// its own; a plane goes under the first, drawn with the engine's Plane; undone, each goes, and
    /// done again, each is drawn again with the mesh it had.
    /// </summary>
    [Fact]
    public void AnObjectIsDrawnWithTheEnginesMeshAndASurfaceOfItsOwn()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        (EditorViewModel editor, SceneId scene) = Editor(world);
        HierarchyViewModel tree = editor.Hierarchy;

        Assert.True(tree.Edits.Create(NewEntity.Cube, null));
        ulong cube = Picked(editor);
        tree.Edits.EndRename(false);
        Assert.Equal("Cube", world.EntityName(cube));
        Assert.Contains(cube, SceneFile.EntitiesIn(world, scene));
        (MeshId mesh, MaterialId surface) = Drawn(world, cube);
        Assert.Equal("Cube", world.NameOfMesh(mesh));
        MaterialSpec white = world.SpecOf(surface);
        Assert.Equal((1f, 1f, 1f, 1f), (white.Red, white.Green, white.Blue, white.Alpha));
        Assert.Equal("Undo create Cube", editor.History.UndoName);

        Assert.True(tree.Edits.Create(NewEntity.Cube, null));
        ulong second = Picked(editor);
        tree.Edits.EndRename(false);
        Assert.Equal("Cube (1)", world.EntityName(second));
        (MeshId sameMesh, MaterialId ownSurface) = Drawn(world, second);
        Assert.Equal(mesh, sameMesh);
        Assert.NotEqual(surface, ownSurface);

        Assert.True(tree.Edits.Create(NewEntity.Plane, tree.Entities.Single(row => row.Id == cube)));
        ulong plane = Picked(editor);
        tree.Edits.EndRename(false);
        Assert.Equal(cube, world.ParentOf(plane));
        Assert.Equal("Plane", world.NameOfMesh(Drawn(world, plane).Mesh));

        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        Assert.False(Exists(world, plane));
        Assert.False(Exists(world, second));

        editor.History.Redo.Execute();
        ulong again = Picked(editor);
        tree.Edits.EndRename(false);
        Assert.NotEqual(second, again);
        Assert.Equal(mesh, Drawn(world, again).Mesh);
    }

    /// <summary>What an entity is drawn with, which it has to be.</summary>
    private static (MeshId Mesh, MaterialId Material) Drawn(World world, ulong entity) =>
        Assert.IsType<(MeshId, MaterialId)>(world.MeshOf(entity));

    /// <summary>An editor on a world, making what it makes in a scene of that world.</summary>
    private static (EditorViewModel Editor, SceneId Scene) Editor(World world)
    {
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        editor.Refresh();
        editor.Show();
        return (editor, scene);
    }

    /// <summary>What is picked once the capture after a creation has shown.</summary>
    private static ulong Picked(EditorViewModel editor)
    {
        editor.Refresh();
        editor.Show();
        return editor.Hierarchy.SelectedId;
    }

    private static bool Exists(World world, ulong entity)
    {
        try
        {
            world.ComponentsOf(entity);
            return true;
        }
        catch (AbyssException gone) when (gone.Status == AbyssStatus.EntityNotFound)
        {
            return false;
        }
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
