using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// A panel's mistake does not take the editor down: what it began is ended, it is reported, and the
/// panels after it are drawn.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// A panel that throws halfway through drawing - a window begun, an id pushed - has what it began
    /// ended, so what is drawn after it is drawn as ever, and is reported in Logs once however many
    /// frames it throws; the editor goes on.
    /// </summary>
    [Fact]
    public void APanelThatThrowsIsReportedOnceAndTheEditorGoesOn()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Immediately(world));
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        LogReader reader = LogReader.FromNow();
        for (int frame = 0; frame < 3; frame++)
        {
            gui.BeginFrame(1f / 60f, Width, Height, default);
            Recovery.State before = Recovery.Store();
            panels.Guarded("Broken", () =>
            {
                Abyss.DearImGui.ImGui.Begin("Broken");
                Abyss.DearImGui.ImGui.PushID("row");
                throw new InvalidOperationException("drawn halfway");
            });
            Assert.Equal(before, Recovery.Store());
            panels.Draw(false);
            gui.EndFrame();
        }

        List<LogEntry> said = [];
        reader.Read(said);
        LogEntry failed = Assert.Single(said, entry => entry.Message.Contains("The Broken panel failed", StringComparison.Ordinal));
        Assert.Equal(LogSeverity.Error, failed.Severity);
        Assert.Contains("drawn halfway", failed.Message, StringComparison.Ordinal);
    }
}
