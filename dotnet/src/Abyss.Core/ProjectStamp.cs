using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Abyss.Core;

/// <summary>The engine's version: one number for its C# and its Rust.</summary>
public static class EngineVersion
{
    /// <summary>This engine's version, <c>0.1.0</c>: what a project it opens is stamped with.</summary>
    public static string Current { get; } = Read();

    /// <summary>
    /// Compares two versions part by part — major, minor, patch, as whole numbers — so <c>0.10.0</c>
    /// is after <c>0.9.0</c>; a part missing or not a number counts as nothing.
    /// </summary>
    /// <returns>Less than zero when <paramref name="a"/> is the older, zero when the same, more when the newer.</returns>
    public static int Compare(string a, string b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);

        int[] left = Parts(a);
        int[] right = Parts(b);
        for (int at = 0; at < 3; at++)
        {
            int compared = left[at].CompareTo(right[at]);
            if (compared != 0)
            {
                return compared;
            }
        }

        return 0;
    }

    /// <summary>A version's first four parts as numbers — major, minor, patch and the build Windows keeps — nothing for what is missing or not a number.</summary>
    internal static int[] Parts(string version)
    {
        int[] parts = new int[4];
        string[] given = version.Split('-', '+')[0].Split('.');
        for (int at = 0; at < Math.Min(given.Length, parts.Length); at++)
        {
            parts[at] = int.TryParse(given[at], NumberStyles.None, CultureInfo.InvariantCulture, out int part) ? part : 0;
        }

        return parts;
    }

    private static string Read()
    {
        string? said = typeof(EngineVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return said is { Length: > 0 } ? said.Split('+')[0] : "0.0.0";
    }
}

/// <summary>How a project's stamp compares with the editor opening it.</summary>
public enum ProjectAge
{
    /// <summary>Made with this engine.</summary>
    Same,

    /// <summary>Never stamped: a project from before stamps, or a new one.</summary>
    Unstamped,

    /// <summary>Made with an older engine, whose files this one reads and writes in its own form as they are saved.</summary>
    Older,

    /// <summary>Made with a newer engine, which may have written what this one does not know.</summary>
    Newer,
}

/// <summary>
/// The engine a project was last opened with, the game's identity, what keeps its history and the online
/// project it is linked to: <c>settings/project.json</c>, which the editor reads as it opens the project, asks
/// about when it is another engine than its own, and then writes its own into, giving a game with no identity one.
/// </summary>
/// <remarks>What a newer engine wrote in the file that this one does not know is kept as it is written again.</remarks>
/// <param name="Engine">The engine's version, <c>0.1.0</c>.</param>
public sealed record ProjectStamp(string Engine)
{
    /// <summary><c>"versionControl": "git"</c>: the game's history in Git, as the computer's own <c>git</c> keeps it; what a game naming none uses.</summary>
    public const string Git = "git";

    /// <summary><c>"versionControl": "none"</c>: the editor runs no version control for the game.</summary>
    public const string NoVersionControl = "none";

    /// <summary>What the file says that this build reads and writes itself; anything else in it is kept as it is.</summary>
    private static readonly string[] Known = ["abyssProject", "engine", "game", "versionControl", "onlineProject"];

    /// <summary>
    /// The game's identity, the same for every build of it: what each pack a build makes is stamped
    /// with, so a game attaches no other game's (<see cref="PackStamp"/>). None for a game that has
    /// never been opened by an editor giving one.
    /// </summary>
    public AssetGuid Game { get; init; }

    /// <summary>
    /// What keeps the game's history, <c>"versionControl"</c>: <see cref="Git"/>, <see cref="NoVersionControl"/>,
    /// or what a newer editor names; null where the file names none, which is Git, the game's folder
    /// looked at for a repository.
    /// </summary>
    public string? VersionControl { get; init; }

    /// <summary>
    /// The online project the game is linked to, <c>"onlineProject"</c>: its place on the website, which the
    /// services it uses belong to, the same for everyone working on it; null for none.
    /// </summary>
    public Guid? OnlineProject { get; init; }

    /// <summary>The file, under the game's settings folder.</summary>
    public const string FileName = "project.json";

    /// <summary>What it is called in a game's folder: <c>settings/project.json</c>.</summary>
    public const string PathName = BuildSettings.FolderName + "/" + FileName;

    /// <summary>The version of the file this build writes, and the newest it reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The stamp of the engine running now, with no game's identity.</summary>
    public static ProjectStamp Now { get; } = new(EngineVersion.Current);

    /// <summary>Where a game keeps it: <c>settings/project.json</c> in its folder.</summary>
    public static string FileIn(string game) => Path.Combine(game, BuildSettings.FolderName, FileName);

    /// <summary>How a project compares with the engine running now.</summary>
    /// <param name="stamp">The project's stamp; null for none.</param>
    public static ProjectAge AgeOf(ProjectStamp? stamp) =>
        stamp is null ? ProjectAge.Unstamped
        : EngineVersion.Compare(stamp.Engine, EngineVersion.Current) switch
        {
            < 0 => ProjectAge.Older,
            > 0 => ProjectAge.Newer,
            _ => ProjectAge.Same,
        };

    /// <summary>A game's stamp; null where it has none.</summary>
    /// <exception cref="FormatException">The file is not a stamp this build reads.</exception>
    /// <exception cref="IOException">The file is there and cannot be read.</exception>
    public static ProjectStamp? Read(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        if (!File.Exists(file))
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(file));
            JsonElement root = document.RootElement;
            if (!root.TryGetProperty("abyssProject", out JsonElement version) || !version.TryGetInt32(out int number) || number < 1)
            {
                throw new FormatException($"{PathName} does not say which version of a project file it is (\"abyssProject\")");
            }

            string? engine = root.TryGetProperty("engine", out JsonElement named) ? named.GetString() : null;
            AssetGuid identity = root.TryGetProperty("game", out JsonElement id) && id.ValueKind == JsonValueKind.String ? AssetGuid.Parse(id.GetString()) : AssetGuid.None;
            string? control = root.TryGetProperty("versionControl", out JsonElement keeps) && keeps.ValueKind == JsonValueKind.String && keeps.GetString() is { Length: > 0 } kept ? kept : null;
            Guid? online = root.TryGetProperty("onlineProject", out JsonElement linked) && linked.ValueKind == JsonValueKind.String && Guid.TryParse(linked.GetString(), out Guid project) ? project : null;
            return engine is { Length: > 0 }
                ? new ProjectStamp(engine) { Game = identity, VersionControl = control, OnlineProject = online }
                : throw new FormatException($"{PathName} names no engine");
        }
        catch (Exception refused) when (refused is JsonException or InvalidOperationException)
        {
            throw new FormatException($"{PathName} is not a project file: {refused.Message}", refused);
        }
    }

    /// <summary>Writes the stamp into a game's folder, keeping what the file says that this build does not know.</summary>
    public void Write(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        JsonObject before = Before(file);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssProject", CurrentVersion);
            writer.WriteString("engine", Engine);
            if (Game.Known)
            {
                writer.WriteString("game", Game.ToString());
            }

            if (VersionControl is { Length: > 0 } control)
            {
                writer.WriteString("versionControl", control);
            }

            if (OnlineProject is { } project)
            {
                writer.WriteString("onlineProject", project.ToString("D"));
            }

            foreach ((string name, JsonNode? value) in before)
            {
                if (Known.Contains(name, StringComparer.Ordinal))
                {
                    continue;
                }

                writer.WritePropertyName(name);
                if (value is null)
                {
                    writer.WriteNullValue();
                }
                else
                {
                    value.WriteTo(writer);
                }
            }

            writer.WriteEndObject();
        }

        File.WriteAllText(file, Encoding.UTF8.GetString(buffer.ToArray()) + "\n");
    }

    /// <summary>What the file says now, to keep what this build does not know of it; nothing where there is no file, or it is not JSON.</summary>
    private static JsonObject Before(string file)
    {
        if (!File.Exists(file))
        {
            return [];
        }

        try
        {
            return JsonNode.Parse(File.ReadAllText(file)) as JsonObject ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
