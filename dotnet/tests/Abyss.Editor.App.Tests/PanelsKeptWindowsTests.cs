using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>The windows of their own, and the main window's place, kept from one start to the next.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// The windows of their own open as the editor closes - Project Settings at its page, Build
    /// Settings, Addressables - are open again at the next start, Project Settings at that page,
    /// and those that were not are not; where the main window was is kept with them, read back
    /// from the file before any window is opened.
    /// </summary>
    [Fact]
    public void WindowsOfTheirOwnAndWhereTheMainWindowWasAreKeptWithTheLayout()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");
        var place = new EditorWindowPlace(2326, 389, 1152, 540, 1.25f, true);

        try
        {
            EditorViewModel editor = Editor();
            var panels = new Panels(editor) { MainWindow = place };
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, panels))
            {
                Settle(gui, panels);
                panels.OpenProjectSettings(ProjectSettingsViewModel.InputCategory);
                panels.OpenBuildSettings();
                panels.OpenAddressables();
                Settle(gui, panels);
                Assert.True(panels.SettingsShown && panels.BuildShown && panels.AddressablesShown);
                panels.Layout.Changed();
            }

            string[] lines = File.ReadAllLines(file);
            Assert.Superset(
                new HashSet<string> { "ProjectSettingsOpen=Input", "BuildSettingsOpen", "AddressablesOpen", "MainWindow=2326,389,1152,540,1.25,maximized" },
                lines.ToHashSet());
            Assert.DoesNotContain("PreferencesOpen", lines);
            Assert.DoesNotContain("PackageManagerOpen", lines);
            Assert.Equal(place, EditorWindowPlace.Read(file));

            EditorViewModel after = Editor();
            var again = new Panels(after);
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, again))
            {
                Settle(gui, again);
                Assert.True(again.SettingsShown && again.BuildShown && again.AddressablesShown);
                Assert.Equal(ProjectSettingsViewModel.InputCategory, after.ProjectSettings.Category);
            }
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
