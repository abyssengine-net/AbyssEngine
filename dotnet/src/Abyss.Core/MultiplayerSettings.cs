using System.Text.Json;

namespace Abyss.Core;

/// <summary>
/// How the editor plays a networked game: <c>settings/multiplayer.json</c> beside its assets, edited on Project
/// Settings' Multiplayer page, with how many players Play plays with and whether they connect by themselves.
/// </summary>
/// <remarks>
/// With more than one player, Play opens a window of the game for each player besides the editor's, each a copy of it
/// running on its own, and Stop closes them. Connected automatically, the editor's Play hosts and every other window
/// joins it, before the game's code runs, on this computer or through the engine's relay; otherwise the game's own
/// code hosts and joins, as from a menu. A simulated ping and packet loss make Play's network worse on purpose, every
/// player's. It is the editor's alone: a built game never reads it.
/// </remarks>
public sealed class MultiplayerSettings
{
    /// <summary>The file, under the game's settings folder.</summary>
    public const string FileName = "multiplayer.json";

    /// <summary>What it is called in a game's folder: <c>settings/multiplayer.json</c>.</summary>
    public const string PathName = BuildSettings.FolderName + "/" + FileName;

    /// <summary>The version of the file this build writes and reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The most players the editor plays with at once: its own and three windows beside it.</summary>
    public const int MostPlayers = 4;

    /// <summary>How many players Play plays with: the editor's own and a window for each other; 1 for the editor's alone.</summary>
    public int PlayersInPlay { get; set; } = 1;

    /// <summary>Whether, with more than one player, the editor's Play hosts by itself and every other window joins it.</summary>
    public bool ConnectAutomatically { get; set; } = true;

    /// <summary>
    /// Whether Play, connecting by itself, hosts through the engine's relay and every other window joins by its code, as
    /// players on the internet would: the game linked to an online project, as the relay asks. Otherwise they join on this
    /// computer.
    /// </summary>
    public bool ThroughRelay { get; set; }

    /// <summary>The longest simulated ping, in milliseconds.</summary>
    public const int LongestPing = 2000;

    /// <summary>The most packets a simulated network loses, in percent.</summary>
    public const int MostLoss = 50;

    /// <summary>Milliseconds a worse network made on purpose adds to each round trip in Play, 0 to <see cref="LongestPing"/>; 0 for none.</summary>
    public int SimulatedPing { get; set; }

    /// <summary>The percent of packets a worse network made on purpose loses in Play, 0 to <see cref="MostLoss"/>; 0 for none.</summary>
    public int SimulatedLoss { get; set; }

    /// <summary>Where a game keeps it: <c>settings/multiplayer.json</c> in its folder.</summary>
    public static string FileIn(string game) => Path.Combine(game, BuildSettings.FolderName, FileName);

    /// <summary>A game's settings; the defaults for one with no <c>multiplayer.json</c>.</summary>
    /// <exception cref="FormatException">The file is not settings this build reads, saying why.</exception>
    /// <exception cref="IOException">The file is there and cannot be read.</exception>
    public static MultiplayerSettings Read(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        return File.Exists(file) ? Parse(File.ReadAllText(file)) : new MultiplayerSettings();
    }

    /// <summary>Settings from their text, a number of players held to 1 to <see cref="MostPlayers"/>.</summary>
    /// <exception cref="FormatException">It is not settings this build reads, saying why.</exception>
    public static MultiplayerSettings Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            _ = JsonFiles.VersionOf(root, "abyssMultiplayer", "multiplayer settings", CurrentVersion);

            var settings = new MultiplayerSettings();
            if (root.TryGetProperty("playersInPlay", out JsonElement players))
            {
                settings.PlayersInPlay = Math.Clamp(players.GetInt32(), 1, MostPlayers);
            }

            if (root.TryGetProperty("connectAutomatically", out JsonElement connect))
            {
                settings.ConnectAutomatically = connect.GetBoolean();
            }

            if (root.TryGetProperty("throughRelay", out JsonElement relay))
            {
                settings.ThroughRelay = relay.GetBoolean();
            }

            if (root.TryGetProperty("simulatedPing", out JsonElement ping))
            {
                settings.SimulatedPing = Math.Clamp(ping.GetInt32(), 0, LongestPing);
            }

            if (root.TryGetProperty("simulatedLoss", out JsonElement loss))
            {
                settings.SimulatedLoss = Math.Clamp(loss.GetInt32(), 0, MostLoss);
            }

            return settings;
        }
        catch (Exception refused) when (refused is JsonException or InvalidOperationException or FormatException)
        {
            throw new FormatException($"it is not multiplayer settings: {refused.Message}", refused);
        }
    }

    /// <summary>The settings as their file holds them.</summary>
    public string ToJson()
    {
        return JsonFiles.FileText(writer =>
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssMultiplayer", CurrentVersion);
            writer.WriteNumber("playersInPlay", PlayersInPlay);
            writer.WriteBoolean("connectAutomatically", ConnectAutomatically);
            writer.WriteBoolean("throughRelay", ThroughRelay);
            writer.WriteNumber("simulatedPing", SimulatedPing);
            writer.WriteNumber("simulatedLoss", SimulatedLoss);
            writer.WriteEndObject();
        }, JsonFiles.Escaped);
    }

    /// <summary>Writes the settings into a game's folder.</summary>
    public void Write(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, ToJson());
    }

    /// <summary>A copy, to change without changing this.</summary>
    public MultiplayerSettings Copy() => (MultiplayerSettings)MemberwiseClone();
}
