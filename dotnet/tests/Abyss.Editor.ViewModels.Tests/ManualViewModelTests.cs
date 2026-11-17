using System.Text.RegularExpressions;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The manual as the editor opens it: at its own version, from the tree and the Scripting API's index it is built
/// with; a section of the Inspector's page, its own, a game's or a package's as it names one, or the Scripting API's;
/// and every page and anchor the editor names one its manual has.
/// </summary>
public sealed partial class ManualViewModelTests
{
    private static string Repo
    {
        get
        {
            for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            {
                if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
                {
                    return folder.FullName;
                }
            }

            throw new InvalidOperationException($"no repository above {AppContext.BaseDirectory}");
        }
    }

    private static InspectorSection Section(string title, string? ns = null) => new(title, [], null) { Namespace = ns };

    [Fact]
    public void APageIsAtTheEditorsOwnVersion()
    {
        Assert.Equal(new Uri($"https://abyssengine.net/docs/{EngineVersion.Current}/manual"), ManualViewModel.AddressOf(ManualViewModel.Home));

        var manual = new ManualViewModel();
        List<Uri> browsed = [];
        manual.Browse += browsed.Add;
        manual.OpenManual();
        manual.OpenScriptingApi();
        Assert.Equal(
            [new Uri($"https://abyssengine.net/docs/{EngineVersion.Current}/manual"), new Uri($"https://abyssengine.net/docs/{EngineVersion.Current}/api")],
            browsed);
    }

    [Fact]
    public void ItKnowsItsVersionsPages_TheTreesAndTheScriptingApis()
    {
        Assert.Contains("manual", ManualViewModel.Pages);
        Assert.Contains("manual/getting-started/editor", ManualViewModel.Pages);
        Assert.Contains("api", ManualViewModel.Pages);
        Assert.Contains("api/abyss.core.world", ManualViewModel.Pages);
        Assert.True(ManualViewModel.Has("manual/getting-started/editor#hierarchy"));
        Assert.False(ManualViewModel.Has("manual/getting-started/nothing"));

        Assert.Equal("api/abyss.core.world", ManualViewModel.ApiPageOf("Abyss.Core.World"));
        Assert.Equal("api/abyss.navigation.navmeshagent3d", ManualViewModel.ApiPageOf("Abyss.Navigation.NavMeshAgent3D"));
        Assert.Null(ManualViewModel.ApiPageOf("Abyss.Orbit.Wobble"));
    }

    /// <summary>
    /// The engine's own components open their pages, or the manual's on components; a C# component the page it
    /// names, a whole address or one of the manual's, else its Scripting API's, and a game's that names none no page.
    /// </summary>
    [Fact]
    public void ASectionOpensItsComponentsPage()
    {
        var manual = new ManualViewModel
        {
            Declared = name => name switch
            {
                "Abyss.Orbit.Wobble" => ("Abyss.Orbit.Wobble", null),
                "Abyss.Orbit.Spin" => ("Abyss.Orbit.Spin", "https://example.com/docs/spin"),
                "Abyss.Orbit.Ecs" => ("Abyss.Orbit.Ecs", "manual/concepts/ecs"),
                "Abyss.Orbit.Later" => ("Abyss.Orbit.Later", "manual/not/written"),
                "Abyss.Navigation.NavMeshAgent3D" => ("Abyss.Navigation.NavMeshAgent3D", null),
                "Agent" => ("Abyss.Navigation.NavMeshAgent3D", "ftp://example.com/agent"),
                _ => null,
            },
        };

        Assert.Equal(ManualViewModel.AddressOf("manual/scripting/transforms#transform").AbsoluteUri, manual.PageOf(Section("Transform"))?.AbsoluteUri);
        Assert.Equal(ManualViewModel.AddressOf("manual/graphics/cameras#camera").AbsoluteUri, manual.PageOf(Section("Camera"))?.AbsoluteUri);
        Assert.Equal(ManualViewModel.AddressOf(ManualViewModel.Components).AbsoluteUri, manual.PageOf(Section("Visibility"))?.AbsoluteUri);
        Assert.Null(manual.PageOf(Section("Abyss.Orbit.Wobble", "Abyss.Orbit")));
        Assert.Equal(new Uri("https://example.com/docs/spin"), manual.PageOf(Section("Abyss.Orbit.Spin", "Abyss.Orbit")));
        Assert.Equal(ManualViewModel.AddressOf("manual/concepts/ecs"), manual.PageOf(Section("Abyss.Orbit.Ecs", "Abyss.Orbit")));

        // A page its version's manual does not have is none; nor is an address the browser is not given.
        Assert.Null(manual.PageOf(Section("Abyss.Orbit.Later", "Abyss.Orbit")));
        Assert.Equal(ManualViewModel.AddressOf("api/abyss.navigation.navmeshagent3d"), manual.PageOf(Section("Abyss.Navigation.NavMeshAgent3D", "Abyss.Navigation")));
        Assert.Equal(ManualViewModel.AddressOf("api/abyss.navigation.navmeshagent3d"), manual.PageOf(Section("Agent")));
    }

    [Fact]
    public void WhatTheQuestionMarkSays_NamesThePage()
    {
        Assert.Equal("Components, in the manual: Camera has no page of its own yet", Tip("Camera", ManualViewModel.AddressOf(ManualViewModel.Components)));
        Assert.Equal("Transform in the Scripting API", Tip("Transform", ManualViewModel.AddressOf("api/abyss.core.transform")));
        Assert.Equal("Ecs in the manual", Tip("Ecs", ManualViewModel.AddressOf("manual/concepts/ecs")));
        Assert.Equal("Spin's page, at example.com", Tip("Spin", new Uri("https://example.com/docs/spin")));

        static string Tip(string header, Uri page) => ManualViewModel.TipOf(new InspectorSection(header, [], null), page);
    }

    [Fact]
    public void APanelOpensItsPartOfThePageOnTheEditorsWindows()
    {
        Assert.Equal(ManualViewModel.AddressOf("manual/editor/hierarchy").AbsoluteUri, ManualViewModel.PageOfPanel("Hierarchy").AbsoluteUri);
        Assert.Equal(ManualViewModel.AddressOf("manual/getting-started/editor#logs").AbsoluteUri, ManualViewModel.PageOfPanel("Logs").AbsoluteUri);
        Assert.Equal(ManualViewModel.AddressOf("manual/getting-started/build#build-with-build-settings").AbsoluteUri, ManualViewModel.PageOfPanel("Build Settings").AbsoluteUri);
        Assert.Equal(ManualViewModel.AddressOf(ManualViewModel.Home).AbsoluteUri, ManualViewModel.PageOfPanel("A Package's Window").AbsoluteUri);
    }

    /// <summary>Every page the editor names for a component or a panel is its manual's, and so is its anchor.</summary>
    [Fact]
    public void EveryPageTheEditorNamesIsThere_AnchorAndAll()
    {
        IEnumerable<string> named = [
            ManualViewModel.Home, ManualViewModel.ScriptingApi, ManualViewModel.Components,
            .. ManualViewModel.BuiltIn.Values, .. ManualViewModel.Panels.Values];
        foreach (string page in named.Distinct())
        {
            Assert.True(ManualViewModel.Has(page), $"{page} is no page of the manual");
            if (page.Split('#') is [string path, string anchor])
            {
                Assert.Contains(anchor, AnchorsOf(path));
            }
        }
    }

    /// <summary>
    /// The anchors of a page's headings, as the website makes them (as ManualTests checks the pages' links): lowercase
    /// letters, digits and hyphens, a hyphen for each run of spaces.
    /// </summary>
    private static List<string> AnchorsOf(string page)
    {
        string[] parts = page.Split('/', 2);
        string file = parts[0] == ManualViewModel.ScriptingApi
            ? Path.Combine(Repo, "docs", "api", parts[1] + ".md")
            : Path.Combine(Repo, "docs", parts[0], parts[1].Replace('/', Path.DirectorySeparatorChar) + ".md");
        return [.. Heading().Matches(File.ReadAllText(file)).Select(heading => Regex.Replace(Regex.Replace(heading.Groups[1].Value.ToLowerInvariant(), @"[^\p{L}\p{N}\s-]", string.Empty).Trim(), @"\s+", "-"))];
    }

    [GeneratedRegex(@"^#{2,6} (.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex Heading();
}
