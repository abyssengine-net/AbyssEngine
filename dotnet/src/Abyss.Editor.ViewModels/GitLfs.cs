using System.Globalization;

namespace Abyss.Editor.ViewModels;

/// <summary>A kind of file a game keeps in Git LFS, as Project Settings ▸ Version Control ticks it.</summary>
public enum LfsKind
{
    /// <summary>Textures and pictures.</summary>
    Images,

    /// <summary>Models and the scenes of 3D tools.</summary>
    Models,

    /// <summary>Sounds and music.</summary>
    Audio,

    /// <summary>Video.</summary>
    Video,

    /// <summary>Fonts.</summary>
    Fonts,
}

/// <summary>Where a game's Git LFS files are kept.</summary>
public enum LfsStorage
{
    /// <summary>Nowhere: Git keeps every file itself.</summary>
    Off,

    /// <summary>The Git host's own, which git-lfs finds beside the remote: no server named in <c>.lfsconfig</c>.</summary>
    GitHost,

    /// <summary>The storage of the game's online project on the website.</summary>
    AbyssEngine,

    /// <summary>A server the game names in <c>.lfsconfig</c>.</summary>
    Custom,
}

/// <summary>
/// The files that say a game's Git LFS: the editor's lines in the game's <c>.gitattributes</c>, between two markers
/// so a person's own lines there stay as they are, and the server in the repository's <c>.lfsconfig</c>, which
/// git-lfs reads at the repository's root only. Both are committed, so a clone keeps its large files where the game
/// says.
/// </summary>
public static class GitLfs
{
    /// <summary>The file in the game's folder that says which files Git LFS keeps.</summary>
    public const string AttributesName = ".gitattributes";

    /// <summary>The file at the repository's root that names the server git-lfs keeps them on.</summary>
    public const string ConfigName = ".lfsconfig";

    /// <summary>The line before the editor's own in <c>.gitattributes</c>.</summary>
    public const string Begin = "# Git LFS, as Project Settings > Version Control > Large Files keeps it";

    /// <summary>The line after them.</summary>
    public const string End = "# End of Git LFS";

    /// <summary>Where git-lfs comes from, for a computer without it.</summary>
    public static readonly Uri Download = new("https://git-lfs.com");

    /// <summary>Every kind, in the order the page shows them.</summary>
    public static readonly IReadOnlyList<LfsKind> Kinds = [LfsKind.Images, LfsKind.Models, LfsKind.Audio, LfsKind.Video, LfsKind.Fonts];

    /// <summary>The extensions a kind's files have, without their dot, in lower case.</summary>
    public static IReadOnlyList<string> ExtensionsOf(LfsKind kind) => kind switch
    {
        LfsKind.Images => ["png", "jpg", "jpeg", "tga", "bmp", "gif", "psd", "tif", "tiff", "exr", "hdr", "webp", "ktx2", "dds"],
        LfsKind.Models => ["fbx", "obj", "glb", "blend"],
        LfsKind.Audio => ["wav", "mp3", "ogg", "flac", "aif", "aiff"],
        LfsKind.Video => ["mp4", "mov", "webm", "mkv"],
        LfsKind.Fonts => ["ttf", "otf"],
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>The line that has Git LFS keep the files with <paramref name="extension"/>.</summary>
    public static string LineOf(string extension) => $"*.{extension} filter=lfs diff=lfs merge=lfs -text";

    /// <summary>Whether <paramref name="attributes"/> has the editor's lines: Git LFS is on for the game.</summary>
    public static bool IsOn(string? attributes) => BlockOf(Lines(attributes)) is not null;

    /// <summary>The kinds the editor's lines in <paramref name="attributes"/> keep in Git LFS: each kind all of whose extensions they name.</summary>
    public static IReadOnlySet<LfsKind> KindsIn(string? attributes)
    {
        List<string> lines = Lines(attributes);
        if (BlockOf(lines) is not var (begin, end))
        {
            return new HashSet<LfsKind>();
        }

        HashSet<string> named = new(StringComparer.Ordinal);
        for (int index = begin + 1; index < end; index++)
        {
            string line = lines[index].Trim();
            int space = line.IndexOf(' ', StringComparison.Ordinal);
            if (line.StartsWith("*.", StringComparison.Ordinal) && space > 2 && line.Contains("filter=lfs", StringComparison.Ordinal))
            {
                named.Add(line[2..space]);
            }
        }

        return Kinds.Where(kind => ExtensionsOf(kind).All(named.Contains)).ToHashSet();
    }

    /// <summary>
    /// <paramref name="attributes"/> with the editor's lines for <paramref name="kinds"/> where its lines were, or at
    /// the end; without them where <paramref name="kinds"/> is null. A person's own lines stay as they are, and so
    /// do the file's line endings.
    /// </summary>
    public static string With(string? attributes, IReadOnlyCollection<LfsKind>? kinds)
    {
        string newline = attributes?.Contains("\r\n", StringComparison.Ordinal) == true ? "\r\n" : "\n";
        List<string> lines = Lines(attributes);
        int at = lines.Count;
        if (BlockOf(lines) is var (begin, end))
        {
            lines.RemoveRange(begin, end - begin + 1);
            at = begin;
        }

        if (kinds is not null)
        {
            List<string> block = [Begin, .. Kinds.Where(kinds.Contains).SelectMany(ExtensionsOf).Select(LineOf), End];
            if (at == lines.Count && at > 0 && lines[at - 1].Trim().Length > 0)
            {
                block.Insert(0, string.Empty);
            }

            lines.InsertRange(at, block);
        }

        while (lines.Count > 0 && lines[^1].Trim().Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines.Count == 0 ? string.Empty : string.Join(newline, lines) + newline;
    }

    /// <summary>Whether <paramref name="path"/> is a file of one of <paramref name="kinds"/>, by its extension, whatever its case.</summary>
    public static bool IsOf(string path, IEnumerable<LfsKind> kinds)
    {
        ArgumentNullException.ThrowIfNull(path);
        string extension = Path.GetExtension(path).TrimStart('.');
        return extension.Length > 0 && kinds.Any(kind => ExtensionsOf(kind).Contains(extension, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Where the game's lines and its <c>.lfsconfig</c>'s server say its large files are kept: nowhere without the
    /// lines, the Git host's own without a server, the website's for one of <paramref name="site"/>'s projects.
    /// </summary>
    public static LfsStorage StorageOf(bool on, string? url, Uri site)
    {
        ArgumentNullException.ThrowIfNull(site);
        if (!on)
        {
            return LfsStorage.Off;
        }

        if (string.IsNullOrWhiteSpace(url))
        {
            return LfsStorage.GitHost;
        }

        string projects = new Uri(site, "/api/v1/projects/").AbsoluteUri;
        return url.StartsWith(projects, StringComparison.OrdinalIgnoreCase) && url.TrimEnd('/').EndsWith("/lfs", StringComparison.OrdinalIgnoreCase)
            ? LfsStorage.AbyssEngine
            : LfsStorage.Custom;
    }

    /// <summary><paramref name="bytes"/> as people read a size: <c>1.2 GB</c>, <c>340 MB</c>.</summary>
    public static string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => string.Create(CultureInfo.InvariantCulture, $"{bytes / (double)(1L << 30):0.#} GB"),
        >= 1L << 20 => string.Create(CultureInfo.InvariantCulture, $"{bytes / (double)(1L << 20):0.#} MB"),
        >= 1L << 10 => string.Create(CultureInfo.InvariantCulture, $"{bytes / (double)(1L << 10):0.#} KB"),
        _ => $"{bytes} bytes",
    };

    /// <summary>What <c>.lfsconfig</c> says once its server is <paramref name="url"/>, or none where it is null: the rest of it as it was.</summary>
    public static string WithServer(string? config, string? url)
    {
        string newline = config?.Contains("\r\n", StringComparison.Ordinal) == true ? "\r\n" : "\n";
        List<string> lines = Lines(config);
        int section = -1;
        int key = -1;
        for (int index = 0; index < lines.Count; index++)
        {
            string line = lines[index].Trim();
            if (line.StartsWith('['))
            {
                if (section >= 0 && key < 0)
                {
                    break;
                }

                section = line.Equals("[lfs]", StringComparison.OrdinalIgnoreCase) ? index : -1;
            }
            else if (section >= 0 && KeyOf(line) == "url")
            {
                key = index;
                break;
            }
        }

        if (url is null)
        {
            if (key >= 0)
            {
                lines.RemoveAt(key);
            }

            int next = section + 1;
            while (section >= 0 && next < lines.Count && lines[next].Trim().Length == 0)
            {
                next++;
            }

            if (section >= 0 && (next == lines.Count || lines[next].TrimStart().StartsWith('[')))
            {
                lines.RemoveRange(section, next - section);
            }
        }
        else if (key >= 0)
        {
            lines[key] = $"\turl = {url}";
        }
        else if (section >= 0)
        {
            lines.Insert(section + 1, $"\turl = {url}");
        }
        else
        {
            lines.AddRange(["[lfs]", $"\turl = {url}"]);
        }

        while (lines.Count > 0 && lines[^1].Trim().Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines.Count == 0 ? string.Empty : string.Join(newline, lines) + newline;
    }

    /// <summary>The server <c>.lfsconfig</c> names, <c>url</c> in its <c>[lfs]</c> section; null for none.</summary>
    public static string? ServerIn(string? config)
    {
        bool inside = false;
        foreach (string raw in Lines(config))
        {
            string line = raw.Trim();
            if (line.StartsWith('['))
            {
                inside = line.Equals("[lfs]", StringComparison.OrdinalIgnoreCase);
            }
            else if (inside && KeyOf(line) == "url")
            {
                string value = line[(line.IndexOf('=', StringComparison.Ordinal) + 1)..].Trim();
                return value.Length > 1 && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;
            }
        }

        return null;
    }

    private static string? KeyOf(string line)
    {
        int equals = line.IndexOf('=', StringComparison.Ordinal);
        return equals > 0 ? line[..equals].Trim().ToLowerInvariant() : null;
    }

    private static List<string> Lines(string? text) =>
        string.IsNullOrEmpty(text) ? [] : [.. text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')];

    /// <summary>Where the editor's lines are: the indexes of their markers; to the end where the last marker is missing.</summary>
    private static (int Begin, int End)? BlockOf(List<string> lines)
    {
        int begin = lines.FindIndex(line => line.Trim() == Begin);
        if (begin < 0)
        {
            return null;
        }

        int end = lines.FindIndex(begin + 1, line => line.Trim() == End);
        return (begin, end < 0 ? lines.Count - 1 : end);
    }
}
