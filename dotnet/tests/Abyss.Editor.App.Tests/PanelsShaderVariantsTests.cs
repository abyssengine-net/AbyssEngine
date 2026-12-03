using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>Project Settings' Shader Variants page: the game's list of its shaders' variants, copied from, taken from and cleared.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// The page lists a shader's variants a row each; a row's Copy opens its copy under it, a chip
    /// clicked drops a switch, one typed into + Switch is given with Enter, and Add puts it in the
    /// game's list; a row's remove takes one out; and Clear All asks, then empties the list.
    /// </summary>
    [Fact]
    public void TheShaderVariantsPageCopiesRemovesAndClears()
    {
        const string Plain = """
            struct Params {
                @color color: vec4<f32>,
            }

            @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

            @fragment
            fn fragment() -> @location(0) vec4<f32> {
                return params.color;
            }
            """;
        const string Warm = "MATERIAL_BIND_GROUP=3u VERTEX_UVS WARM";
        const string Uvs = "MATERIAL_BIND_GROUP=3u VERTEX_UVS";

        using var folder = new Folders();
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(folder.Home, "shaders")).FullName, "plain.wgsl"), Plain);
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.ShadersFolder = "shaders";
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts", "shaders"]);
        editor.Variants.Drew([new DrawnVariant("plain.wgsl", Warm), new DrawnVariant("plain.wgsl", Uvs)]);
        editor.Show();
        editor.Variants.Finish();
        editor.Show();
        var panels = new Panels(editor);
        Settle(gui, panels);

        OnEdit(gui, panels, "Edit/Project Settings...");
        Click(gui, panels, Middle(panels.SettingsPlaces[$"category:{ProjectSettingsViewModel.ShaderVariantsCategory}"]));
        Assert.Contains("variants:section:plain.wgsl", panels.SettingsPlaces.Keys);
        Assert.Contains("variants:row:plain.wgsl#2", panels.SettingsPlaces.Keys);

        // The first copied, WARM dropped from it, which makes it the second, and STRIPED typed.
        (string _, System.Numerics.Vector2 min, System.Numerics.Vector2 max) = panels.IconButtons["variants-copy:plain.wgsl#1"];
        Click(gui, panels, Middle((min, max)));
        Assert.Equal("The same as #1", editor.VariantsPage.WhyNotAdd);
        Click(gui, panels, Middle(panels.SettingsPlaces["variants:chip:WARM"]));
        Assert.Equal("The same as #2", editor.VariantsPage.WhyNotAdd);

        Click(gui, panels, Middle(panels.SettingsPlaces["variants:switch"]));
        Type(gui, panels, "STRIPED");
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);
        Assert.Null(editor.VariantsPage.WhyNotAdd);
        Click(gui, panels, Middle(panels.SettingsPlaces["variants:add"]));
        Assert.Null(editor.VariantsPage.DraftShader);
        Assert.Contains("MATERIAL_BIND_GROUP=3u STRIPED VERTEX_UVS", ShaderVariantList.Read(folder.Home).Of("plain.wgsl"));
        Assert.Contains("variants:row:plain.wgsl#3", panels.SettingsPlaces.Keys);

        // The first taken out.
        (_, min, max) = panels.IconButtons["variants-remove:plain.wgsl#1"];
        Click(gui, panels, Middle((min, max)));
        Assert.DoesNotContain(Warm, ShaderVariantList.Read(folder.Home).Of("plain.wgsl"));

        // Clear All, asked first.
        Click(gui, panels, Middle(panels.SettingsPlaces["variants:clear-all"]));
        Assert.True(editor.VariantsPage.AskingClearAll);
        Assert.False(ShaderVariantList.Read(folder.Home).IsEmpty);
        Click(gui, panels, Middle(panels.SettingsPlaces["variants:clear-all-sure"]));
        Assert.True(ShaderVariantList.Read(folder.Home).IsEmpty);
        Assert.DoesNotContain("variants:section:plain.wgsl", panels.SettingsPlaces.Keys);
    }
}
