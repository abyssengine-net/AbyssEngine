using System.Reflection;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The engine's skills for AI coding agents, in the open Agent Skills format, written into a game where
/// the agents it is made with look for them: <c>.agents/skills</c>, which Codex, Cursor and others read,
/// and <c>.claude/skills</c>, Claude Code's. Brought up to date as the editor opens the game, so a game's
/// skills always describe the engine it is made with.
/// </summary>
/// <remarks>
/// <para>
/// The skills are the repository's <c>skills</c> folder, carried in this assembly. Each is a folder
/// whose name starts with <see cref="Prefix"/>, which is the engine's: a file of one is written again
/// where it says something else, a file the engine's skill no longer has is taken out, and so is a
/// skill the engine no longer has. A game's own skills, of other names, are never touched.
/// </para>
/// <para>
/// A file's lines end in <c>\n</c>, and one that differs only in how its lines end, as a checkout on
/// Windows may, is left as it is.
/// </para>
/// </remarks>
public static class AgentSkills
{
    /// <summary>What the name of each of the engine's skills starts with, and of no game's own.</summary>
    public const string Prefix = "abyss-";

    /// <summary>Where a game's agents look for skills, from its folder.</summary>
    public static IReadOnlyList<string> Folders { get; } = [".agents/skills", ".claude/skills"];

    /// <summary>What each skill's file is named by in this assembly, before its path in the skills' folder.</summary>
    private const string Resources = "Abyss.Editor.ViewModels.Skills/";

    private const string Source = "editor";

    private static readonly Lazy<IReadOnlyDictionary<string, string>> Carried = new(Read);

    /// <summary>
    /// Each file of the engine's skills, by its path in a skills folder with <c>/</c> between its parts
    /// (<c>abyss-ui-and-input/SKILL.md</c>), and its text, its lines ending in <c>\n</c>.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Files => Carried.Value;

    /// <summary>The engine's skills' names, in order.</summary>
    public static IReadOnlyList<string> Names =>
        [.. Files.Keys.Select(path => path[..path.IndexOf('/', StringComparison.Ordinal)]).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>Brings the engine's skills in each of <see cref="Folders"/> of <paramref name="home"/> up to date, as the class's notes say; what cannot be written is said in the log.</summary>
    /// <param name="home">The game's folder.</param>
    public static void Write(string home)
    {
        ArgumentException.ThrowIfNullOrEmpty(home);
        foreach (string folder in Folders)
        {
            try
            {
                Bring(Path.Combine(home, folder));
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                Log.Write(LogSeverity.Warning, Source, $"The engine's skills in {folder} could not be written: {refused.Message}");
            }
        }
    }

    /// <summary>Writes each of the engine's files into <paramref name="root"/> where it says something else, and takes out what the engine's skills no longer have.</summary>
    private static void Bring(string root)
    {
        foreach ((string path, string text) in Files)
        {
            string file = Path.Combine(root, path);
            if (File.Exists(file) && File.ReadAllText(file).ReplaceLineEndings("\n") == text)
            {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }

        IReadOnlyList<string> names = Names;
        foreach (string skill in Directory.EnumerateDirectories(root, Prefix + "*"))
        {
            string name = Path.GetFileName(skill);
            if (!names.Contains(name, StringComparer.Ordinal))
            {
                Directory.Delete(skill, recursive: true);
                continue;
            }

            foreach (string file in Directory.EnumerateFiles(skill, "*", SearchOption.AllDirectories))
            {
                if (!Files.ContainsKey(name + "/" + Path.GetRelativePath(skill, file).Replace('\\', '/')))
                {
                    File.Delete(file);
                }
            }

            // Deepest first, so a folder emptied of its folders goes too.
            foreach (string folder in Directory.EnumerateDirectories(skill, "*", SearchOption.AllDirectories).OrderByDescending(folder => folder.Length))
            {
                if (!Directory.EnumerateFileSystemEntries(folder).Any())
                {
                    Directory.Delete(folder);
                }
            }
        }
    }

    /// <summary>The skills this assembly carries, as <see cref="Files"/> holds them.</summary>
    private static Dictionary<string, string> Read()
    {
        Assembly assembly = typeof(AgentSkills).Assembly;
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string resource in assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith(Resources, StringComparison.Ordinal))
            {
                continue;
            }

            using Stream stream = assembly.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream);
            files[resource[Resources.Length..].Replace('\\', '/')] = reader.ReadToEnd().ReplaceLineEndings("\n");
        }

        return files;
    }
}
