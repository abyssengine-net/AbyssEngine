using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>The eye in the Inspector's header, which sets whether an entity is drawn.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// The eye sits after the active checkbox, before the name: a click hides the entity, Inherited
    /// as it was made, and draws the eye struck through; another shows it again; the arrow beside it
    /// opens the three, and Visible picked from them is set.
    /// </summary>
    [Fact]
    public void TheEyeInTheHeaderHidesAndShowsTheEntity()
    {
        using var folder = new Folders();
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        ulong made = 0;
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => made = SceneFile.Apply(into, document, scene).Entities[0],
        };
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, null));
        ulong knight = made;
        editor.Select(knight);
        editor.Refresh();
        editor.Show();
        var panels = new Panels(editor);
        Settle(gui, panels);

        (Vector2 eyeMin, Vector2 eyeMax) = Assert.NotNull(panels.PlaceOfInspectorItem("eye"));
        Assert.Contains(Places(Icons.Eye), place => place.TopLeft.X >= eyeMin.X && place.BottomRight.X <= eyeMax.X);
        Assert.Equal(EntityVisibility.Inherited, world.VisibilityOf(knight));

        Click(gui, panels, Center((eyeMin, eyeMax)));
        Assert.Equal(EntityVisibility.Hidden, world.VisibilityOf(knight));
        editor.Refresh();
        editor.Show();
        Settle(gui, panels);
        Assert.Contains(Places(Icons.EyeSlash), place => place.TopLeft.X >= eyeMin.X && place.BottomRight.X <= eyeMax.X);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("eye"))));
        Assert.Equal(EntityVisibility.Inherited, world.VisibilityOf(knight));
        editor.Refresh();
        editor.Show();
        Settle(gui, panels);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("eye-arrow"))));
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("eye:Visible"))));
        Assert.Equal(EntityVisibility.Visible, world.VisibilityOf(knight));
        editor.Refresh();
        editor.Show();
        Settle(gui, panels);
        Assert.Contains(ImGui.GetColorU32(ImGuiCol.CheckMark), Drawings(Icons.Eye));

        // A right-click opens the three as well.
        RightClick(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("eye"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("eye:Hidden"))));
        Assert.Equal(EntityVisibility.Hidden, world.VisibilityOf(knight));

        // A sprite under it, set Inherited: its eye dimmed, and what hides it said.
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sprites[1], null));
        ulong body = made;
        CommandBuffer commands = world.CreateCommandBuffer();
        commands.SetParent(body, knight);
        world.Apply(commands);
        editor.Select(body);
        editor.Refresh();
        editor.Show();
        Settle(gui, panels);
        Assert.Contains(ImGui.GetColorU32(ImGuiCol.TextDisabled), Drawings(Icons.Eye));
        (Vector2 lineMin, _) = Assert.NotNull(panels.PlaceOfInspectorItem("hidden-above"));
        Assert.True(lineMin.Y >= Assert.NotNull(panels.PlaceOfInspectorItem("eye")).Max.Y, "said under the header");
    }
}
