using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Help ▸ About: what it says the editor runs on, which Copy Version Info copies, the copyright the
/// assemblies carry, the things it is built on with their licenses and pages, and its opening.
/// </summary>
public sealed class AboutViewModelTests
{
    /// <summary>
    /// Opened, it asks the engine again and shows its first tab, whichever was shown before; closed,
    /// it is not open.
    /// </summary>
    [Fact]
    public void ItOpensOnItsFirstTabAskingTheEngine()
    {
        int asked = 0;
        var about = new AboutViewModel { AskEngine = () => new EngineAbout("0.19.1", $"Card {++asked}", "Vulkan") };
        Assert.False(about.IsOpen);

        about.Open();
        Assert.True(about.IsOpen);
        Assert.Equal((AboutTab.Version, "Card 1"), (about.Tab, about.Engine?.Adapter));

        about.Tab = AboutTab.License;
        about.Close();
        Assert.False(about.IsOpen);

        about.Open();
        Assert.Equal((AboutTab.Version, "Card 2"), (about.Tab, about.Engine?.Adapter));

        // With nothing to ask, what it was told stays.
        var told = new AboutViewModel { Engine = new EngineAbout("0.19.1", "Card", null) };
        told.Open();
        Assert.Equal("Card", told.Engine?.Adapter);
    }

    /// <summary>
    /// Its facts: the editor's version, Bevy, .NET, the system, and the graphics adapter with its
    /// API, or alone, or none; Copy Version Info's text a line each under
    /// the engine's name.
    /// </summary>
    [Fact]
    public void ItSaysWhatTheEditorRunsOn()
    {
        var about = new AboutViewModel { Engine = new EngineAbout("0.19.1", "NVIDIA GeForce RTX 5080", "Vulkan") };
        Dictionary<string, string> facts = about.Facts.ToDictionary(fact => fact.Name, fact => fact.Value);

        Assert.Equal(["Editor", "Bevy", ".NET", "System", "Graphics"], about.Facts.Select(fact => fact.Name));
        Assert.Equal(EngineVersion.Current, facts["Editor"]);
        Assert.Equal("0.19.1", facts["Bevy"]);
        Assert.StartsWith(".NET", facts[".NET"], StringComparison.Ordinal);
        Assert.Contains(System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString(), facts["System"], StringComparison.Ordinal);
        Assert.Equal("NVIDIA GeForce RTX 5080, Vulkan", facts["Graphics"]);

        string[] lines = about.VersionInfo.Split('\n');
        Assert.Equal($"AbyssEngine {EngineVersion.Current}", lines[0]);
        Assert.Equal("Graphics: NVIDIA GeForce RTX 5080, Vulkan", lines[^1]);
        Assert.Equal(6, lines.Length);

        var plain = new AboutViewModel();
        Dictionary<string, string> none = plain.Facts.ToDictionary(fact => fact.Name, fact => fact.Value);
        Assert.Equal(("unknown", "none"), (none["Bevy"], none["Graphics"]));
        plain.Engine = new EngineAbout("0.19.1", "Card", null);
        Assert.Equal("Card", plain.Facts.Single(fact => fact.Name == "Graphics").Value);
    }

    /// <summary>
    /// The copyright is the one the assemblies carry, the company's legal name; and the things the
    /// editor is built on each have a license and a page on the web, Roboto under its font license.
    /// </summary>
    [Fact]
    public void ItsCopyrightAndThirdPartyAreTheProjects()
    {
        Assert.Equal("© Null Software LLC, 2026", AboutViewModel.Copyright);
        Assert.Equal("abyssengine.net", AboutViewModel.Website.Host);

        Assert.All(AboutViewModel.Components, component =>
        {
            Assert.False(string.IsNullOrWhiteSpace(component.License), component.Name);
            Assert.Equal(Uri.UriSchemeHttps, component.Page.Scheme);
        });
        Assert.Equal(AboutViewModel.Components.Count, AboutViewModel.Components.Select(component => component.Name).Distinct().Count());
        Assert.Equal("SIL Open Font License 1.1", AboutViewModel.Components.Single(component => component.Name == "Roboto").License);
        Assert.Equal("Bevy", AboutViewModel.Components[0].Name);
    }

    /// <summary>A page visited is asked of the browser.</summary>
    [Fact]
    public void APageVisitedIsAskedOfTheBrowser()
    {
        var about = new AboutViewModel();
        List<Uri> asked = [];
        about.Browse += asked.Add;

        about.Visit(AboutViewModel.Website);
        about.Visit(AboutViewModel.Components[0].Page);
        Assert.Equal([AboutViewModel.Website, new Uri("https://bevyengine.org")], asked);
    }

    /// <summary>The editor's own notices are opened where it has them, and nothing is where it has none.</summary>
    [Fact]
    public void TheEditorsNoticesAreOpenedWhereItHasThem()
    {
        List<string> opened = [];
        var shipped = new AboutViewModel { Notices = "/editor/THIRD-PARTY-NOTICES.txt" };
        shipped.OpenFile += opened.Add;
        shipped.OpenNotices();
        Assert.Equal(["/editor/THIRD-PARTY-NOTICES.txt"], opened);

        var built = new AboutViewModel { Notices = null };
        built.OpenFile += opened.Add;
        built.OpenNotices();
        Assert.Single(opened);
    }
}
