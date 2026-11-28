using System.Numerics;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// A panel whose drawing throws halfway - a window begun, an id pushed, a color pushed, a tree open -
/// is put back as it was before it drew, so the frame ends and the next one is drawn as ever.
/// </summary>
[Collection(GuiCollection.Name)]
public sealed class GuiRecoveryTests
{
    private static string FontPath =>
        Path.Combine(AppContext.BaseDirectory, "assets", "fonts", "Roboto", "Roboto-VariableFont_wdth,wght.ttf");

    /// <summary>What a panel left begun when it threw is ended, and the frames after it are drawn whole.</summary>
    [Fact]
    public void WhatAThrowLeftBegunIsEnded()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        world.EnablePainting();
        using GuiRuntime gui = GuiRuntime.Create(world, new GuiOptions { FontPath = FontPath });

        for (int frame = 0; frame < 3; frame++)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, default);
            Recovery.State before = Recovery.Store();
            try
            {
                ImGui.SetNextWindowPos(Vector2.Zero);
                ImGui.SetNextWindowSize(new Vector2(400f, 300f));
                ImGui.Begin("Throws", ImGuiWindowFlags.NoSavedSettings);
                ImGui.PushID("row");
                ImGui.PushStyleColor(ImGuiCol.Text, 0xFF0000FFu);
                ImGui.SetNextItemOpen(true);
                ImGui.TreeNode("Open");
                Assert.NotEqual(before, Recovery.Store());
                throw new InvalidOperationException("drawn halfway");
            }
            catch (InvalidOperationException)
            {
                Recovery.Recover(before);
            }

            Assert.Equal(before, Recovery.Store());
            ImGui.Begin("After", ImGuiWindowFlags.NoSavedSettings);
            ImGui.Text("drawn");
            ImGui.End();
            gui.EndFrame();
        }
    }
}
