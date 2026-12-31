using Abyss.Core;

namespace Abyss.Analytics.GameAnalytics;

/// <summary>
/// The service's own files among the player's data: the events that wait to be sent, a line each, and
/// how many purchases the player made and levels they tried.
/// </summary>
/// <remarks>
/// <para>
/// Written by the service's own thread with .NET's files, not the world's preferences, which only the
/// engine thread may call: so a batch GameAnalytics took is crossed off as soon as it answers, while a
/// phone's game in the background runs no frame - else it would be sent again as the game next starts,
/// and counted twice, as GameAnalytics drops no event it was sent before. In a browser the player's
/// folder is the page's disk, which .NET's files reach there too.
/// </para>
/// <para>
/// A file is written beside itself and moved over the old one once complete, as the engine writes
/// the player's data, so a game stopped while it writes leaves the file as it was.
/// </para>
/// </remarks>
internal sealed class GameAnalyticsFiles
{
    /// <summary>The file of the events that wait to be sent.</summary>
    internal const string QueueName = $"{Preferences.PackagesFolder}/abyss.analytics.gameanalytics/events.jsonl";

    /// <summary>The file of how many purchases the player made and levels they tried.</summary>
    internal const string StateName = $"{Preferences.PackagesFolder}/abyss.analytics.gameanalytics/state.json";

    private readonly Func<string, string?> _read;
    private readonly Action<string, string?> _write;

    /// <param name="read">Reads a file by its name, null where there is none.</param>
    /// <param name="write">Writes a file by its name whole, or deletes it for null.</param>
    internal GameAnalyticsFiles(Func<string, string?> read, Action<string, string?> write)
    {
        _read = read;
        _write = write;
    }

    /// <summary>The files in the player's <paramref name="folder"/>; kept nowhere for none, where the game keeps no player's data.</summary>
    internal static GameAnalyticsFiles In(string? folder) => folder is null
        ? new GameAnalyticsFiles(_ => null, (_, _) => { })
        : new GameAnalyticsFiles(name => Read(folder, name), (name, text) => Write(folder, name, text));

    /// <summary>The file <paramref name="name"/>, null where there is none.</summary>
    /// <exception cref="IOException">It can't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The platform refuses it.</exception>
    internal string? Read(string name) => _read(name);

    /// <summary>Writes the file <paramref name="name"/> whole, or deletes it for null.</summary>
    /// <exception cref="IOException">It can't be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The platform refuses it.</exception>
    internal void Write(string name, string? text) => _write(name, text);

    private static string PathOf(string folder, string name) =>
        Path.Combine(folder, name.Replace('/', Path.DirectorySeparatorChar));

    private static string? Read(string folder, string name)
    {
        string path = PathOf(folder, name);
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception missing) when (missing is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    private static void Write(string folder, string name, string? text)
    {
        string path = PathOf(folder, name);
        if (text is null)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string writing = path + ".writing";
        using (var file = new FileStream(writing, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(text);
            file.Write(bytes);
            file.Flush(flushToDisk: true);
        }

        File.Move(writing, path, overwrite: true);
    }
}
