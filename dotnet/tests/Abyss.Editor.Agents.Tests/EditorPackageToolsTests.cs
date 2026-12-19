using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Editor.ViewModels;
using Abyss.Tooling;
using ModelContextProtocol;

namespace Abyss.Editor.Agents.Tests;

/// <summary>
/// The tools for the game's packages, called as the server calls them: what the game has and what can be installed
/// listed, a package installed and removed as the Package Manager does, and refused where the window would ask the
/// developer first - one nobody the editor trusts signed, one made for another engine, one whose removal loses it.
/// </summary>
/// <remarks>
/// Against the registry the editor's preferences name, the editor's own packages offered to it as the editor offers
/// them, and a website that cannot be reached, signed out.
/// </remarks>
public sealed class EditorPackageToolsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-agent-packages-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public EditorPackageToolsTests()
    {
        Make("Lantern/Lantern.csproj", "<Project />");
        Make("Lantern/assets/scenes/level.scene", """{ "abyssScene": 1, "assets": [], "entities": [] }""");
        Make("Lantern/packages/acme.made/package.json", """{ "abyssPackage": 1, "id": "acme.made", "displayName": "Acme Made", "version": "1.0.0" }""");
        Make("editor/packages/abyss.lamps/package.json", $$"""{ "abyssPackage": 1, "id": "abyss.lamps", "displayName": "Lamps", "version": "1.0.0", "engine": "^{{EngineVersion.Current}}" }""");
        Make("editor/packages/abyss.lamps/scripts/Lamp.cs", "namespace Abyss.Lamps;");
        Make("editor/packages/abyss.future/package.json", """{ "abyssPackage": 1, "id": "abyss.future", "displayName": "Future", "version": "1.0.0", "engine": "^99.0.0" }""");
        Make("made/acme.tools/package.json", """{ "abyssPackage": 1, "id": "acme.tools", "displayName": "Acme Tools", "version": "0.0.1" }""");

        var registry = new PackageRegistry(Registry);
        Assert.Empty(EnginePackages.Offer(Engine, registry).Refused);
        registry.Export(Path.Combine(_root, "made", "acme.tools"), "1.0.0");
    }

    private string Game => Path.Combine(_root, "Lantern");

    private string Registry => Path.Combine(_root, "registry");

    private string Engine => Path.Combine(_root, "editor", "packages");

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// The game's packages are listed, and what can be installed: the engine's own, and the registry's; signed out,
    /// the answer says what the account owns is not.
    /// </summary>
    [Fact]
    public async Task TheGamesPackagesAndWhatCanBeInstalledAreListed()
    {
        (EditorTools tools, _) = Editor();

        JsonNode listed = Parse(await tools.Packages());

        JsonNode made = Assert.Single(listed["installed"]!.AsArray())!;
        Assert.Equal(("acme.made", "Acme Made", "1.0.0"), ((string?)made["id"], (string?)made["name"], (string?)made["version"]));
        Assert.Equal(
            [("abyss.future", "engine"), ("abyss.lamps", "engine"), ("acme.tools", "registry")],
            listed["installable"]!.AsArray().Select(package => ((string?)package!["id"], (string?)package["from"])).Order());
        Assert.Equal("the editor is signed out of the website, so what the account owns is not listed", (string?)listed["note"]);
    }

    /// <summary>
    /// The engine's own package is installed, as the editor carries it, and removed into the trash, each said with
    /// the scripts building again; once installed it is not installed again, and once removed not removed again.
    /// </summary>
    [Fact]
    public async Task TheEnginesOwnPackageIsInstalledAndRemoved()
    {
        (EditorTools tools, EditorViewModel editor) = Editor();

        JsonNode installed = Parse(await tools.InstallPackage("abyss.lamps"));
        Assert.Equal("Installed abyss.lamps 1.0.0", (string?)installed["done"]);
        Assert.Equal("the game's scripts build again with its packages: editor_state says building until they have, then whether they built", (string?)installed["note"]);
        Assert.True(File.Exists(Path.Combine(Game, "packages", "abyss.lamps", "scripts", "Lamp.cs")));
        Assert.Contains("abyss.lamps", Parse(await tools.Packages())["installed"]!.AsArray().Select(package => (string?)package!["id"]));
        await Refused("the game has abyss.lamps 1.0.0 already", tools.InstallPackage("abyss.lamps", " 1.0.0 "));

        JsonNode removed = Parse(await tools.RemovePackage("abyss.lamps"));
        Assert.Equal($"Removed abyss.lamps 1.0.0, into the {editor.Project.TrashName}", (string?)removed["done"]);
        Assert.False(Directory.Exists(Path.Combine(Game, "packages", "abyss.lamps")));
        await Refused("the game has no package abyss.lamps", tools.RemovePackage("abyss.lamps"));
    }

    /// <summary>
    /// What the Package Manager would show the developer first is refused, saying why: a package nobody the editor
    /// trusts signed, one made for another engine, one neither the registry nor the website has; a removal that
    /// would lose the package, or leave what uses it broken. Nothing changes while the editor asks a question.
    /// </summary>
    [Fact]
    public async Task WhatTheDeveloperWouldBeShownFirstIsRefused()
    {
        (EditorTools tools, EditorViewModel editor) = Editor();

        await Refused(
            "acme.tools 1.0.0 is not signed by anyone the editor trusts: the developer installs it in the Package Manager, which shows that",
            tools.InstallPackage("acme.tools"));
        await Refused(
            $"abyss.future 1.0.0 is made for the engine ^99.0.0, and this editor is {EngineVersion.Current}: the developer installs it in the Package Manager, which shows that",
            tools.InstallPackage("abyss.future"));
        await Refused("neither the registry nor the website has a package acme.none: packages lists what can be installed", tools.InstallPackage("acme.none"));
        await Refused("neither the registry nor the website has abyss.lamps 9.0.0", tools.InstallPackage("abyss.lamps", "9.0.0"));
        await Refused("give the package's id, as packages lists it", tools.InstallPackage(" "));
        Assert.Equal(["acme.made"], GamePackages.In(Game).Select(package => package.Manifest.Id));

        await Refused(
            "acme.made was not removed: The registry has no acme.made 1.0.0, so nothing can install it again: Export it first to keep it",
            tools.RemovePackage("acme.made"));
        await tools.InstallPackage("abyss.lamps");
        Make("Lantern/scripts/Player.cs", "using Abyss.Lamps;");
        await Refused("abyss.lamps was not removed: scripts/Player.cs uses it", tools.RemovePackage("abyss.lamps"));

        editor.Questions.AskSceneChanged("Level", () => { }, () => { });
        McpException waiting = await Assert.ThrowsAsync<McpException>(() => tools.InstallPackage("abyss.lamps"));
        Assert.Equal($"the editor waits for the developer to answer it, and does nothing else until they do: {editor.Asking}", waiting.Message);
        Assert.Equal(["abyss.lamps", "acme.made"], GamePackages.In(Game).Select(package => package.Manifest.Id).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// An editor whose preferences name the registry, signed out of a website that cannot be reached, with the game
    /// Lantern open and the editor's own packages beside it; its tools wait a moment at most for the website.
    /// </summary>
    private (EditorTools Tools, EditorViewModel Editor) Editor()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(Game, "assets")) });
        _worlds.Add(world);
        string preferences = Path.Combine(_root, "editor.json");
        File.WriteAllText(preferences, JsonSerializer.Serialize(new { registry = Registry }));
        var editor = new EditorViewModel(new Immediately(world))
        {
            Preferences = new EditorPreferences(preferences),
            Account = new AccountViewModel(new AbyssSite(new Uri("https://abyss.test"), new Unreachable()), new Kept(), "LANTERN-PC"),
        };
        string assets = Path.Combine(Game, "assets");
        editor.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts"]);
        editor.Project.PutInTrash = path => Directory.Move(path, Path.Combine(_root, $"trash-{Guid.NewGuid():N}"));
        editor.Packages.EnginePackagesFolder = Engine;
        editor.Packages.Refresh();
        return (new EditorTools(editor, new Immediately(world)) { WebsitePatience = TimeSpan.FromSeconds(5) }, editor);
    }

    private void Make(string path, string text)
    {
        string full = Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private static async Task Refused(string why, Task<string> call) =>
        Assert.Equal(why, (await Assert.ThrowsAsync<McpException>(() => call)).Message);

    private static JsonNode Parse(string text) => JsonNode.Parse(text)!;

    /// <summary>A website that answers nothing but that it cannot.</summary>
    private sealed class Unreachable : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { RequestMessage = request });
    }

    /// <summary>Secrets kept in memory, none to begin with.</summary>
    private sealed class Kept : ISecretStore
    {
        private readonly ConcurrentDictionary<string, string> _kept = new();

        public string? Read(string name) => _kept.GetValueOrDefault(name);

        public void Write(string name, string secret) => _kept[name] = secret;

        public void Delete(string name) => _kept.TryRemove(name, out _);
    }
}
