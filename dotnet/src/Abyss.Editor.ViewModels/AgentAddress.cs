using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Where an AI agent reaches the editor that has a game open: a port on this computer, and a key in
/// the address that names the game, so a call meant for one game never reaches another game's
/// editor. Kept in the game's <c>.mcp.json</c>, which agents read, and in <c>.vscode/mcp.json</c>.
/// </summary>
/// <remarks>
/// <para>
/// Picked once, when the editor first opens the game, and kept from then on: the files are the game's,
/// shared by its team through git, so every teammate's editor answers at the same address on their own
/// computer. Only when the port is taken there does that editor pick another and write it.
/// </para>
/// <para>
/// The key is no password: any program on the computer can read the file, as it can change the game's
/// files. It keeps an agent from changing the wrong game, such as when two games' editors are open.
/// </para>
/// </remarks>
/// <param name="Port">The port on 127.0.0.1 the editor listens on.</param>
/// <param name="Key">The game's key in the address: lowercase letters and digits.</param>
public sealed partial record AgentAddress(int Port, string Key)
{
    /// <summary>The name agents know the editor by, in their files and their tools' names (<c>mcp__abyss__logs</c>).</summary>
    public const string ServerName = "abyss";

    /// <summary>The file Claude Code reads a project's servers from, in the game's folder.</summary>
    public const string AgentsFile = ".mcp.json";

    /// <summary>The file VS Code reads a workspace's servers from, in the game's folder.</summary>
    public const string CodeFile = CodeEditorSettings.Folder + "/mcp.json";

    /// <summary>The lowest port picked.</summary>
    public const int LowestPort = 47100;

    /// <summary>The highest port picked.</summary>
    public const int HighestPort = 47999;

    /// <summary>The path the editor answers at: <c>/mcp/</c> and the key.</summary>
    public string Path => "/mcp/" + Key;

    /// <summary>The whole address, as the files hold it.</summary>
    public string Url => string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{Port}{Path}");

    /// <summary>A new address: a port picked at random from <see cref="LowestPort"/> to <see cref="HighestPort"/>, and a new key.</summary>
    public static AgentAddress New() => new(NewPort(), RandomNumberGenerator.GetHexString(12, lowercase: true));

    /// <summary>A port picked at random from <see cref="LowestPort"/> to <see cref="HighestPort"/>.</summary>
    public static int NewPort() => RandomNumberGenerator.GetInt32(LowestPort, HighestPort + 1);

    /// <summary>
    /// The address the game's <see cref="AgentsFile"/> names for the editor, or null where it names none,
    /// or one the editor would not have written.
    /// </summary>
    /// <param name="home">The game's folder.</param>
    public static AgentAddress? Of(string home)
    {
        ArgumentException.ThrowIfNullOrEmpty(home);

        try
        {
            string path = System.IO.Path.Combine(home, AgentsFile);
            if (!File.Exists(path)
                || JsonNode.Parse(File.ReadAllText(path), documentOptions: new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) is not JsonObject root)
            {
                return null;
            }

            return root["mcpServers"]?[ServerName]?["url"] is JsonValue url && url.TryGetValue(out string? text) ? Parse(text) : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The address <paramref name="url"/> says, or null where it is not one the editor writes.</summary>
    /// <param name="url">An address, such as <c>http://127.0.0.1:47213/mcp/k7f2c9a1b3d4</c>.</param>
    public static AgentAddress? Parse(string? url)
    {
        if (url is null || Written().Match(url) is not { Success: true } match
            || !int.TryParse(match.Groups["port"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int port)
            || port is < 1 or > 65535)
        {
            return null;
        }

        return new AgentAddress(port, match.Groups["key"].Value);
    }

    /// <summary>
    /// Writes the address into the game's files agents read, <see cref="AgentsFile"/> and
    /// <see cref="CodeFile"/>, as the server named <see cref="ServerName"/>: only that entry, every other
    /// server and setting kept. A file that already says it is not written; one that cannot be read, or
    /// has comments, is left as it is, and the log says what to add.
    /// </summary>
    /// <param name="home">The game's folder.</param>
    public void WriteInto(string home)
    {
        ArgumentException.ThrowIfNullOrEmpty(home);

        JsonFiles.Merge(System.IO.Path.Combine(home, AgentsFile), AgentsFile, root => Enter(root, "mcpServers"));
        JsonFiles.Merge(System.IO.Path.Combine(home, CodeFile), CodeFile, root => Enter(root, "servers"));
    }

    /// <summary>Puts the address in <paramref name="root"/>'s list of servers named <paramref name="list"/>; what it changed.</summary>
    internal List<string> Enter(JsonObject root, string list)
    {
        if (root[list] is not JsonObject servers)
        {
            servers = [];
            root[list] = servers;
        }

        if (servers[ServerName] is not JsonObject server)
        {
            server = [];
            servers[ServerName] = server;
        }

        bool http = server["type"] is JsonValue type && type.TryGetValue(out string? kind) && kind == "http";
        bool here = server["url"] is JsonValue url && url.TryGetValue(out string? text) && text == Url;
        if (http && here)
        {
            return [];
        }

        server["type"] = "http";
        server["url"] = Url;
        return [$"{list}.{ServerName} with url {Url}"];
    }

    [GeneratedRegex(@"^http://127\.0\.0\.1:(?<port>[0-9]{1,5})/mcp/(?<key>[a-z0-9]{6,64})$", RegexOptions.CultureInvariant)]
    private static partial Regex Written();
}
