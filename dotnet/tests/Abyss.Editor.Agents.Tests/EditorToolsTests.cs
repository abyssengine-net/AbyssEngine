using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Abyss.Editor.Agents.Tests;

/// <summary>
/// The tools an AI agent calls on the editor, called as the server calls them: what the editor has open,
/// the scene's entities and their components, the log, and the Game view's picture.
/// </summary>
public sealed class EditorToolsTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-agent-tools-{Guid.NewGuid():N}", "Lantern");
    private readonly List<World> _worlds = [];

    public EditorToolsTests() => Directory.CreateDirectory(Assets);

    private string Assets => Path.Combine(_game, "assets");

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(Path.GetDirectoryName(_game)!, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// Every tool is listed by its name and described, saying whether it only reads, whether what it does
    /// cannot be taken back by doing more, and whether it reaches past the editor, to the website.
    /// </summary>
    [Fact]
    public void EveryToolIsListedWithWhatItDoes()
    {
        (EditorTools tools, _, _) = Editor();

        IReadOnlyList<McpServerTool> all = tools.All();
        IEnumerable<string> Named(Func<ToolAnnotations, bool> which) =>
            all.Where(tool => which(tool.ProtocolTool.Annotations!)).Select(tool => tool.ProtocolTool.Name).Order(StringComparer.Ordinal);

        Assert.Equal(
            [
                "add_component", "build", "click_ui", "components", "create_entity", "delete_entities", "editor_state", "find_entities", "hierarchy", "inspect",
                "inspect_asset", "install_package", "logs", "move_entity", "open_scene", "packages", "pause", "play", "reload_scripts", "remove_component",
                "remove_package", "rename_entity", "save_scene", "screenshot", "select", "send_input", "set_asset", "set_field", "step", "stop",
            ],
            all.Select(tool => tool.ProtocolTool.Name).Order(StringComparer.Ordinal));
        Assert.All(all, tool => Assert.False(string.IsNullOrWhiteSpace(tool.ProtocolTool.Description)));
        Assert.Equal(["components", "editor_state", "find_entities", "hierarchy", "inspect", "inspect_asset", "logs", "packages", "screenshot"], Named(said => said.ReadOnlyHint == true));
        Assert.Equal(["delete_entities", "remove_component", "remove_package"], Named(said => said.DestructiveHint == true));
        Assert.Equal(["install_package", "packages"], Named(said => said.OpenWorldHint == true));

        // What reports a build's progress is the server's to give, not the agent's.
        JsonElement build = all.Single(tool => tool.ProtocolTool.Name == "build").ProtocolTool.InputSchema;
        Assert.Equal(["profile"], build.GetProperty("properties").EnumerateObject().Select(property => property.Name));
    }

    /// <summary>
    /// The editor's state: its version, the game, its folder, whether the game plays, nothing selected, whether its
    /// scripts are being built, built or their errors, and how many errors and warnings the log holds, with its last line's number.
    /// </summary>
    [Fact]
    public async Task TheStateSaysTheGameTheScriptsAndTheLog()
    {
        (EditorTools tools, EditorViewModel editor, _) = Editor();
        editor.Logs.Add([Line(1, LogSeverity.Warning, "editor", "a warning"), Line(2, LogSeverity.Error, "game", "an error")]);

        JsonNode state = JsonNode.Parse(await tools.EditorState(CancellationToken.None))!;
        Assert.Equal(EngineVersion.Current, (string?)state["editor"]);
        Assert.Equal("Lantern", (string?)state["game"]);
        Assert.Equal(_game, (string?)state["folder"]);
        Assert.Equal("editing", (string?)state["play"]);
        Assert.Null(state["selected"]);
        Assert.Equal((false, true), ((bool?)state["scripts"]?["building"], (bool?)state["scripts"]?["built"]));
        Assert.Equal((1, 1, 2L), ((int?)state["logs"]?["errors"], (int?)state["logs"]?["warnings"], (long?)state["logs"]?["last"]));

        editor.ScriptsBuilding = true;
        editor.ScriptErrors = ["scripts/Lamp.cs(3,1): error CS1002: ; expected"];
        state = JsonNode.Parse(await tools.EditorState(CancellationToken.None))!;
        Assert.True((bool?)state["scripts"]?["building"]);
        Assert.False((bool?)state["scripts"]?["built"]);
        Assert.Equal("scripts/Lamp.cs(3,1): error CS1002: ; expected", (string?)state["scripts"]?["errors"]?[0]);
    }

    /// <summary>
    /// The hierarchy lists the scene's entities parents first, each with its path of names, the components
    /// the Inspector shows of it, and its scene; under one entity, to a depth, by a name, and in pages. Names
    /// are written as they are, unescaped.
    /// </summary>
    [Fact]
    public async Task TheHierarchyListsEntitiesWithTheirPathsAndComponents()
    {
        (EditorTools tools, _, World world) = Editor();
        Scene(world);

        string written = await tools.Hierarchy();
        JsonNode all = JsonNode.Parse(written)!;
        Assert.Equal(["Player", "Player/Camera", "Player/Camera/Lens", "Лампа"], Paths(all));
        Assert.Contains("\"Лампа\"", written, StringComparison.Ordinal);
        Assert.Equal((4, 0), ((int?)all["total"], (int?)all["more"]));
        JsonNode camera = all["entities"]![1]!;
        Assert.Equal("Level", (string?)camera["scene"]);
        List<string?> components = [.. camera["components"]!.AsArray().Select(name => (string?)name)];
        Assert.Contains("FogVolume", components);
        Assert.Contains("Transform", components);

        // Neither the entity's own parts nor what Bevy works out, as the Inspector shows neither.
        Assert.DoesNotContain("Name", components);
        Assert.DoesNotContain("ChildOf", components);
        Assert.DoesNotContain("GlobalTransform", components);
        Assert.DoesNotContain("InheritedVisibility", components);

        ulong player = (ulong)all["entities"]![0]!["id"]!;
        Assert.Equal(["Player", "Player/Camera"], Paths(JsonNode.Parse(await tools.Hierarchy(under: player, depth: 1))!));
        Assert.Equal(["Player/Camera"], Paths(JsonNode.Parse(await tools.Hierarchy(search: "CAM"))!));

        JsonNode page = JsonNode.Parse(await tools.Hierarchy(skip: 1, take: 2))!;
        Assert.Equal(["Player/Camera", "Player/Camera/Lens"], Paths(page));
        Assert.Equal((4, 1, 1), ((int?)page["total"], (int?)page["skip"], (int?)page["more"]));

        McpException gone = await Assert.ThrowsAsync<McpException>(() => tools.Hierarchy(under: 987654321));
        Assert.StartsWith("there is no entity 987654321", gone.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Inspecting an entity gives its row and the entity as a scene file writes it, every field of every
    /// component with it; one that is not there is said to be gone.
    /// </summary>
    [Fact]
    public async Task InspectingAnEntityGivesItAsASceneFileWritesIt()
    {
        (EditorTools tools, _, World world) = Editor();
        ulong camera = Scene(world)[1];

        JsonNode inspected = JsonNode.Parse(await tools.Inspect(camera))!;
        Assert.Equal("Player/Camera", (string?)inspected["path"]);
        JsonNode entity = inspected["entity"]!;
        Assert.Equal("Camera", (string?)entity["name"]);
        Assert.Equal(0.4, (double)entity["components"]!["FogVolume"]!["density_factor"]!, 5);

        // Every field written, those left as they were made too.
        Assert.True(entity["components"]!["FogVolume"]!.AsObject().Count > 1);

        McpException gone = await Assert.ThrowsAsync<McpException>(() => tools.Inspect(987654321));
        Assert.StartsWith("there is no entity 987654321", gone.Message, StringComparison.Ordinal);
    }

    /// <summary>The components an entity can be given, by where they come from, and found by a part of their name.</summary>
    [Fact]
    public async Task TheComponentsAreListedByWhereTheyComeFrom()
    {
        (EditorTools tools, _, _) = Editor();

        JsonNode all = JsonNode.Parse(await tools.Components())!;
        JsonNode found = JsonNode.Parse(await tools.Components(search: "fogvol"))!;

        Assert.True((int?)all["count"] > 10);
        JsonObject modules = found["components"]!.AsObject();
        Assert.Equal(1, (int?)found["count"]);
        Assert.Equal("FogVolume", (string?)Assert.Single(modules).Value![0]);
    }

    /// <summary>
    /// The log's newest lines when no place to start is given, and the oldest after one that is, with how
    /// many more follow; by least severity, by source and by words; and a long line cut.
    /// </summary>
    [Fact]
    public async Task TheLogIsReadFromTheNewestOrOnFromALine()
    {
        (EditorTools tools, EditorViewModel editor, _) = Editor();
        editor.Logs.Add(
        [
            Line(1, LogSeverity.Info, "editor", "opened Lantern"),
            Line(2, LogSeverity.Warning, "scene", "a missing texture"),
            Line(3, LogSeverity.Error, "game", "Lamp has no light"),
            Line(4, LogSeverity.Info, "game", new string('x', EditorTools.LongestLine + 10)),
        ]);

        JsonNode newest = JsonNode.Parse(await tools.Logs(limit: 2))!;
        Assert.Equal([3L, 4L], Numbers(newest));
        Assert.Equal(4L, (long?)newest["last"]);
        Assert.Equal(EditorTools.LongestLine + 3, ((string?)newest["lines"]![1]!["message"])!.Length);

        JsonNode after = JsonNode.Parse(await tools.Logs(after: 1, limit: 2))!;
        Assert.Equal([2L, 3L], Numbers(after));
        Assert.Equal((1, 3L), ((int?)after["more"], (long?)after["last"]));

        Assert.Equal([2L, 3L], Numbers(JsonNode.Parse(await tools.Logs(severity: "warning"))!));
        Assert.Equal([3L, 4L], Numbers(JsonNode.Parse(await tools.Logs(source: "Game"))!));
        Assert.Equal([3L], Numbers(JsonNode.Parse(await tools.Logs(search: "LIGHT"))!));

        JsonNode error = JsonNode.Parse(await tools.Logs(after: 2, severity: "error"))!["lines"]![0]!;
        Assert.Equal(("error", "game", "Lamp has no light"), ((string?)error["severity"], (string?)error["source"], (string?)error["message"]));

        McpException wrong = await Assert.ThrowsAsync<McpException>(() => tools.Logs(severity: "loud"));
        Assert.Equal("severity is info, warning or error, not loud", wrong.Message);
    }

    /// <summary>
    /// A screenshot is the Game view's picture, taken as the editor's frame loop takes one, with its size and
    /// whether the game plays; the file it was saved as is gone after.
    /// </summary>
    [Fact]
    public async Task AScreenshotIsTheGameViewsPicture()
    {
        (EditorTools tools, EditorViewModel editor, _) = Editor();

        Task<CallToolResult> taking = tools.Screenshot();
        ScreenshotRequest request = editor.Screenshots.NextRequest()!;
        byte[] png = Png(320, 180);
        File.WriteAllBytes(request.Path!, png);
        editor.Screenshots.Started(request, 1);
        editor.Screenshots.Finished(1, kept: true);
        CallToolResult result = await taking;

        Assert.Equal(png, Assert.IsType<ImageContentBlock>(result.Content[0]).DecodedData.ToArray());
        Assert.Equal("image/png", ((ImageContentBlock)result.Content[0]).MimeType);
        Assert.Equal("The Game view, 320x180, while the game is editing.", Assert.IsType<TextContentBlock>(result.Content[1]).Text);
        Assert.False(File.Exists(request.Path));
        Assert.Equal("screenshot", editor.Agents.Tool);
    }

    /// <summary>A screenshot the engine refused says why; with no game open there is none to take.</summary>
    [Fact]
    public async Task AScreenshotRefusedSaysWhy()
    {
        (EditorTools tools, EditorViewModel editor, _) = Editor();
        Task<CallToolResult> taking = tools.Screenshot();
        editor.Screenshots.Refused(editor.Screenshots.NextRequest()!, "there is no Game view to take a picture of");
        Assert.Equal("no picture: there is no Game view to take a picture of", (await Assert.ThrowsAsync<McpException>(() => taking)).Message);

        (EditorTools none, _, _) = Editor(game: false);
        Assert.Equal("the editor has no game open", (await Assert.ThrowsAsync<McpException>(() => none.Screenshot())).Message);
    }

    /// <summary>
    /// A call the editor does not answer in time says so, and so does a picture it does not take, which is then
    /// never taken; either way the status line hears the call ended.
    /// </summary>
    [Fact]
    public async Task ACallTheEditorDoesNotAnswerSaysSo()
    {
        var silent = new EditorViewModel(new Nowhere());
        var tools = new EditorTools(silent, new Nowhere()) { Patience = TimeSpan.FromMilliseconds(50) };
        McpException late = await Assert.ThrowsAsync<McpException>(() => tools.Logs());
        Assert.Equal("the editor did not answer within 0 seconds: a window of the system's, such as a file dialog, may be holding it", late.Message);

        (EditorTools drawn, EditorViewModel editor, _) = Editor(patience: TimeSpan.FromMilliseconds(50));
        McpException undrawn = await Assert.ThrowsAsync<McpException>(() => drawn.Screenshot());
        Assert.Equal("the editor took no picture within 0 seconds: it draws the Game view only while its window is not minimized", undrawn.Message);
        Assert.Null(editor.Screenshots.NextRequest());
        Assert.False(editor.Agents.Busy(Environment.TickCount64 + ((long)AgentActivity.Lingers.TotalMilliseconds * 2)));
    }

    /// <summary>An editor over a world of its own, with the game <c>Lantern</c> open, or none, whose posted work runs at once.</summary>
    private (EditorTools Tools, EditorViewModel Editor, World World) Editor(bool game = true, TimeSpan? patience = null)
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        var engine = new Immediately(world);
        var editor = new EditorViewModel(engine);
        if (game)
        {
            editor.Project.Scan(Assets);
        }

        return (new EditorTools(editor, engine) { Patience = patience ?? TimeSpan.FromSeconds(20) }, editor, world);
    }

    /// <summary>The scene <c>Level</c>: Player, its child Camera, with a fog volume, and its child Lens; and a lamp, named in Russian. Their ids, in that order.</summary>
    private static IReadOnlyList<ulong> Scene(World world)
    {
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Player", "transform": {} },
                { "name": "Camera", "parent": 0, "transform": {}, "components": { "FogVolume": { "density_factor": 0.4 } } },
                { "name": "Lens", "parent": 1, "transform": {} },
                { "name": "Лампа", "transform": {} }
              ]
            }
            """), world.CreateScene("Level", string.Empty), AssetDatabase.Empty, PrefabSource.None);
        world.RunBevyFrame();
        return loaded.Entities;
    }

    private static LogEntry Line(long sequence, LogSeverity severity, string source, string message) =>
        new(sequence, severity, DateTimeOffset.UnixEpoch, source, message);

    private static List<string?> Paths(JsonNode listed) => [.. listed["entities"]!.AsArray().Select(row => (string?)row!["path"])];

    private static List<long> Numbers(JsonNode read) => [.. read["lines"]!.AsArray().Select(line => (long)line!["n"]!)];

    /// <summary>The start of a PNG of the given size: its signature and its header chunk, all the tool reads of it.</summary>
    private static byte[] Png(uint width, uint height)
    {
        byte[] png = [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, 0, 0, 0, 0, 0, 8, 6, 0, 0, 0, 0, 0, 0, 0];
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(16), width);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(20), height);
        return png;
    }

    /// <summary>An engine that never comes to what is posted, as one held by a file dialog.</summary>
    private sealed class Nowhere : IEngineGateway
    {
        public void Post(Action<World> work)
        {
        }
    }
}
