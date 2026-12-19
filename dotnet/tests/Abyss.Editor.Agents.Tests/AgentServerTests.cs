using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Editor.ViewModels;
using Microsoft.Extensions.Primitives;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Abyss.Editor.Agents.Tests;

/// <summary>
/// The editor's server for AI agents, on 127.0.0.1 alone: the protocol answered at the game's address, an
/// agent's client listing and calling the tools; and refused to a page in a browser, to a request addressed to
/// another computer, and at another game's address.
/// </summary>
public sealed class AgentServerTests
{
    /// <summary>A request from this computer is let through, an agent's carrying no Origin; one addressed elsewhere, or from a web page, is refused.</summary>
    [Theory]
    [InlineData("127.0.0.1", null, null)]
    [InlineData("localhost", null, null)]
    [InlineData("[::1]", null, null)]
    [InlineData("127.0.0.1", "http://localhost:5173", null)]
    [InlineData("127.0.0.1", "http://127.0.0.1:47213", null)]
    [InlineData("attacker.example", null, "the editor answers only requests addressed to this computer")]
    [InlineData("127.0.0.1.attacker.example", null, "the editor answers only requests addressed to this computer")]
    [InlineData("127.0.0.1", "https://attacker.example", "the editor answers no web page")]
    [InlineData("127.0.0.1", "null", "the editor answers no web page")]
    [InlineData("127.0.0.1", "file:///C:/page.html", "the editor answers no web page")]
    public void OnlyThisComputerIsAnswered(string host, string? origin, string? refused)
    {
        Assert.Equal(refused, AgentServer.Refusal(host, origin is null ? StringValues.Empty : new StringValues(origin)));
    }

    /// <summary>
    /// An agent's client, as Claude Code's or VS Code's, lists the tools at the game's address, each reading only,
    /// and calls one, which runs on the engine.
    /// </summary>
    [Fact]
    public async Task AnAgentListsAndCallsTheTools()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        var editor = new EditorViewModel(new Immediately(world));
        editor.Logs.Add([new LogEntry(7, LogSeverity.Error, DateTimeOffset.UnixEpoch, "game", "Lamp has no light")]);
        await using AgentServer server = await Start(editor, world);

        await using McpClient client = await McpClient.CreateAsync(new HttpClientTransport(new() { Endpoint = new Uri(server.Address.Url) }));
        IList<McpClientTool> tools = await client.ListToolsAsync();
        CallToolResult logs = await client.CallToolAsync("logs", new Dictionary<string, object?> { ["severity"] = "error" });

        Assert.Equal(["components", "editor_state", "hierarchy", "inspect", "logs", "screenshot"], tools.Select(tool => tool.Name).Order(StringComparer.Ordinal));
        Assert.All(tools, tool => Assert.True(tool.ProtocolTool.Annotations?.ReadOnlyHint));
        Assert.NotEqual(true, logs.IsError);
        JsonNode lines = JsonNode.Parse(Assert.IsType<TextContentBlock>(Assert.Single(logs.Content)).Text)!;
        Assert.Equal("Lamp has no light", (string?)lines["lines"]?[0]?["message"]);
        Assert.Equal("logs", editor.Agents.Tool);
    }

    /// <summary>What a tool refuses reaches the agent as the tool's error, in its own words.</summary>
    [Fact]
    public async Task WhatAToolRefusesReachesTheAgent()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        await using AgentServer server = await Start(new EditorViewModel(new Immediately(world)), world);
        await using McpClient client = await McpClient.CreateAsync(new HttpClientTransport(new() { Endpoint = new Uri(server.Address.Url) }));

        CallToolResult refused = await client.CallToolAsync("inspect", new Dictionary<string, object?> { ["entity"] = 987654321 });

        Assert.True(refused.IsError);
        Assert.Contains("there is no entity 987654321", Assert.IsType<TextContentBlock>(Assert.Single(refused.Content)).Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// A request at another key is meant for another game's editor, and is told which game this one has open; one
    /// addressed to another computer, or sent by a web page, is refused before the protocol sees it.
    /// </summary>
    [Fact]
    public async Task OtherGamesPagesAndComputersAreRefused()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        await using AgentServer server = await Start(new EditorViewModel(new Immediately(world)), world);
        using var http = new HttpClient();
        var root = new Uri($"http://127.0.0.1:{server.Address.Port}");

        HttpResponseMessage other = await http.PostAsync(new Uri(root, "/mcp/anothergame"), Json());
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
        Assert.Equal(
            "this is the editor of Lantern, which answers at another address: the game's .mcp.json names it",
            await other.Content.ReadAsStringAsync());

        using var elsewhere = new HttpRequestMessage(HttpMethod.Post, server.Address.Url) { Content = Json() };
        elsewhere.Headers.Host = "attacker.example";
        Assert.Equal(HttpStatusCode.Forbidden, (await http.SendAsync(elsewhere)).StatusCode);

        using var page = new HttpRequestMessage(HttpMethod.Post, server.Address.Url) { Content = Json() };
        page.Headers.Add("Origin", "https://attacker.example");
        HttpResponseMessage fromPage = await http.SendAsync(page);
        Assert.Equal(HttpStatusCode.Forbidden, fromPage.StatusCode);
        Assert.Equal("the editor answers no web page", await fromPage.Content.ReadAsStringAsync());
    }

    /// <summary>A port another program holds is left to it: the server answers at another it picks.</summary>
    [Fact]
    public async Task ATakenPortIsLeftForAnother()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        await using AgentServer first = await Start(new EditorViewModel(new Immediately(world)), world);
        var engine = new Immediately(world);
        var tools = new EditorTools(new EditorViewModel(engine), engine);

        await using AgentServer second = await AgentServer.StartAsync(first.Address with { Key = "secondgame" }, tools, "Lantern");

        Assert.NotEqual(first.Address.Port, second.Address.Port);
        Assert.InRange(second.Address.Port, AgentAddress.LowestPort, AgentAddress.HighestPort);
        Assert.Equal("secondgame", second.Address.Key);
    }

    /// <summary>A server on a port the system picks, with a key of its own.</summary>
    private static async Task<AgentServer> Start(EditorViewModel editor, World world)
    {
        var tools = new EditorTools(editor, new Immediately(world));
        AgentServer server = await AgentServer.StartAsync(new AgentAddress(0, "lanternkey1"), tools, "Lantern");
        Assert.NotEqual(0, server.Address.Port);
        return server;
    }

    private static StringContent Json() =>
        new("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", Encoding.UTF8, "application/json");

    private sealed class Immediately(World world) : IEngineGateway
    {
        private readonly Lock _one = new();

        // Calls arrive on the server's threads; the engine's world is used by one at a time, as the editor's
        // frame loop uses it.
        public void Post(Action<World> work)
        {
            lock (_one)
            {
                work(world);
            }
        }
    }
}
