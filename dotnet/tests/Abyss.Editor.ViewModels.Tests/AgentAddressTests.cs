using System.Text.Json.Nodes;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Where AI agents reach the editor: a port on 127.0.0.1 and a key naming the game, read from the game's
/// <c>.mcp.json</c> and written into it and into <c>.vscode/mcp.json</c>, beside what else they hold.
/// </summary>
public sealed class AgentAddressTests : IDisposable
{
    private readonly string _home = Path.Combine(Path.GetTempPath(), $"abyss-agent-address-{Guid.NewGuid():N}");

    public AgentAddressTests() => Directory.CreateDirectory(_home);

    private string Agents => Path.Combine(_home, ".mcp.json");

    private string Code => Path.Combine(_home, ".vscode", "mcp.json");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_home, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>A new address is a port of the editor's range on 127.0.0.1 and a key of twelve lowercase hex digits, never the same twice.</summary>
    [Fact]
    public void ANewAddressIsAPortInTheRangeAndAFreshKey()
    {
        AgentAddress address = AgentAddress.New();

        Assert.InRange(address.Port, AgentAddress.LowestPort, AgentAddress.HighestPort);
        Assert.Matches("^[0-9a-f]{12}$", address.Key);
        Assert.Equal($"http://127.0.0.1:{address.Port}/mcp/{address.Key}", address.Url);
        Assert.Equal($"/mcp/{address.Key}", address.Path);
        Assert.NotEqual(address.Key, AgentAddress.New().Key);
    }

    /// <summary>Only an address the editor writes is read back: 127.0.0.1, a port, <c>/mcp/</c> and a key of lowercase letters and digits.</summary>
    [Theory]
    [InlineData("http://127.0.0.1:47213/mcp/k7f2c9a1b3d4", 47213, "k7f2c9a1b3d4")]
    [InlineData("http://127.0.0.1:1/mcp/abcdef", 1, "abcdef")]
    [InlineData("http://localhost:47213/mcp/k7f2c9a1b3d4", 0, null)]
    [InlineData("https://127.0.0.1:47213/mcp/k7f2c9a1b3d4", 0, null)]
    [InlineData("http://127.0.0.1:47213/mcp/K7F2", 0, null)]
    [InlineData("http://127.0.0.1:70000/mcp/k7f2c9a1b3d4", 0, null)]
    [InlineData("http://127.0.0.1:47213/other/k7f2c9a1b3d4", 0, null)]
    [InlineData("http://192.168.1.4:47213/mcp/k7f2c9a1b3d4", 0, null)]
    [InlineData(null, 0, null)]
    public void OnlyAnAddressTheEditorWritesIsRead(string? url, int port, string? key)
    {
        AgentAddress? read = AgentAddress.Parse(url);

        Assert.Equal(key is null ? null : new AgentAddress(port, key), read);
    }

    /// <summary>
    /// A game with neither file gets both, naming the editor as an HTTP server called <c>abyss</c>; and the
    /// address is read back from <c>.mcp.json</c>, as the editor reads it the next time it opens the game.
    /// </summary>
    [Fact]
    public void AGameWithNoFilesGetsBothAndTheAddressIsReadBack()
    {
        Assert.Null(AgentAddress.Of(_home));
        var address = new AgentAddress(47213, "k7f2c9a1b3d4");

        address.WriteInto(_home);

        Assert.Equal(
            "{\n    \"mcpServers\": {\n        \"abyss\": {\n            \"type\": \"http\",\n            \"url\": \"http://127.0.0.1:47213/mcp/k7f2c9a1b3d4\"\n        }\n    }\n}\n",
            File.ReadAllText(Agents));
        JsonNode code = JsonNode.Parse(File.ReadAllText(Code))!;
        Assert.Equal("http", (string?)code["servers"]?["abyss"]?["type"]);
        Assert.Equal(address.Url, (string?)code["servers"]?["abyss"]?["url"]);
        Assert.Equal(address, AgentAddress.Of(_home));
    }

    /// <summary>
    /// Written into files that hold other servers and settings, the editor's entry alone is changed: the rest
    /// is kept, and a field of its own entry the editor does not write is kept too. A file that says it already
    /// is not written again.
    /// </summary>
    [Fact]
    public void OnlyTheEditorsEntryIsChangedAndAFileThatSaysItIsLeftAlone()
    {
        File.WriteAllText(Agents, """
            {
              "mcpServers": {
                "github": { "type": "http", "url": "https://api.example.com/mcp" },
                "abyss": { "type": "http", "url": "http://127.0.0.1:47100/mcp/oldoldold", "headers": { "X-Team": "art" } }
              },
              "other": true
            }
            """);

        var address = new AgentAddress(47213, "k7f2c9a1b3d4");
        address.WriteInto(_home);

        JsonNode agents = JsonNode.Parse(File.ReadAllText(Agents))!;
        Assert.Equal("https://api.example.com/mcp", (string?)agents["mcpServers"]?["github"]?["url"]);
        Assert.Equal(address.Url, (string?)agents["mcpServers"]?["abyss"]?["url"]);
        Assert.Equal("art", (string?)agents["mcpServers"]?["abyss"]?["headers"]?["X-Team"]);
        Assert.True((bool?)agents["other"]);

        // Said already: left as it is, its time with it.
        DateTime written = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(Agents, written);
        File.SetLastWriteTimeUtc(Code, written);
        address.WriteInto(_home);
        Assert.Equal(written, File.GetLastWriteTimeUtc(Agents));
        Assert.Equal(written, File.GetLastWriteTimeUtc(Code));
    }

    /// <summary>
    /// A file with comments, which writing it again would lose, is left as it is, as is one that is not JSON;
    /// and an address in it the editor would not have written is no address.
    /// </summary>
    [Fact]
    public void AFileWithCommentsOrNoJsonIsLeftAlone()
    {
        const string Commented = """
            {
              // The team's servers.
              "mcpServers": { "abyss": { "type": "http", "url": "http://example.com/mcp/abcdefabcdef" } }
            }
            """;
        File.WriteAllText(Agents, Commented);
        Directory.CreateDirectory(Path.GetDirectoryName(Code)!);
        File.WriteAllText(Code, "not JSON");

        Assert.Null(AgentAddress.Of(_home));
        new AgentAddress(47213, "k7f2c9a1b3d4").WriteInto(_home);

        Assert.Equal(Commented, File.ReadAllText(Agents));
        Assert.Equal("not JSON", File.ReadAllText(Code));
    }
}
