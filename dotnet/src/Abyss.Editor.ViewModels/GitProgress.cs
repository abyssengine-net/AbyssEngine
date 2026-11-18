using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Abyss.Editor.ViewModels;

/// <summary>How far a push, a pull or a fetch is: what it is doing, as a line to show, and how much of it is done.</summary>
/// <param name="Text">What it is doing: <c>Uploading large files: 45 MB of 120 MB, 2 of 5 files, 3.2 MB/s</c>.</param>
/// <param name="Fraction">How much of it is done, from 0 to 1.</param>
public sealed record GitProgress(string Text, float Fraction);

/// <summary>
/// What Git and git-lfs say of a run's progress, read into one <see cref="GitProgress"/>: Git's own lines, such as
/// <c>Writing objects: 45% (9/20)</c>, which it writes to its error output with <c>--progress</c>, each ended by a
/// carriage return; and git-lfs's, which with no terminal it writes only to the file <c>GIT_LFS_PROGRESS</c> names,
/// <c>upload 1/2 32768/40000000 textures/rock.png</c>: the file's number, how many files, its bytes so far and its
/// size, each file's lines between the others' as they move side by side. Whichever said something last is shown.
/// </summary>
/// <remarks>Any thread, one at a time.</remarks>
public sealed partial class GitProgressReader
{
    /// <summary>How far back the speed is measured.</summary>
    private static readonly TimeSpan SpeedSpan = TimeSpan.FromSeconds(3);

    private readonly Dictionary<string, (long Done, long Size)> _files = new(StringComparer.Ordinal);
    private readonly Queue<(TimeSpan At, long Done)> _samples = new();
    private int _count;

    /// <summary>What the run is doing now; null until it said.</summary>
    public GitProgress? Current { get; private set; }

    /// <summary>Takes a stretch of Git's error output, between two line ends; whether it told of progress.</summary>
    public bool TakeGit(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        Match said = GitLine().Match(line.Trim());
        if (!said.Success)
        {
            return false;
        }

        float percent = int.Parse(said.Groups["percent"].Value, CultureInfo.InvariantCulture) / 100f;
        string text = said.Groups["line"].Value.Replace(", done.", string.Empty, StringComparison.Ordinal);
        Current = new GitProgress(string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries)), percent);
        return true;
    }

    /// <summary>Takes a line git-lfs wrote of its progress, at <paramref name="at"/> since the run began; whether it was one.</summary>
    public bool TakeLfs(string line, TimeSpan at)
    {
        ArgumentNullException.ThrowIfNull(line);
        Match said = LfsLine().Match(line.Trim());
        if (!said.Success)
        {
            return false;
        }

        _count = Math.Max(_count, int.Parse(said.Groups["count"].Value, CultureInfo.InvariantCulture));
        _files[said.Groups["name"].Value] = (
            long.Parse(said.Groups["done"].Value, CultureInfo.InvariantCulture),
            long.Parse(said.Groups["size"].Value, CultureInfo.InvariantCulture));

        long done = _files.Values.Sum(file => file.Done);
        long size = _files.Values.Sum(file => file.Size);
        int finished = _files.Values.Count(file => file.Done >= file.Size);
        _samples.Enqueue((at, done));
        while (_samples.Count > 2 && at - _samples.Peek().At > SpeedSpan)
        {
            _samples.Dequeue();
        }

        var text = new StringBuilder(said.Groups["direction"].Value switch
        {
            "upload" => "Uploading large files: ",
            "download" => "Downloading large files: ",
            _ => "Checking out large files: ",
        });
        text.Append(CultureInfo.InvariantCulture, $"{GitLfs.Size(done)} of {GitLfs.Size(size)}, {finished} of {_count} files");
        (TimeSpan from, long was) = _samples.Peek();
        if (at - from >= TimeSpan.FromSeconds(0.5) && done > was)
        {
            text.Append(CultureInfo.InvariantCulture, $", {GitLfs.Size((long)((done - was) / (at - from).TotalSeconds))}/s");
        }

        Current = new GitProgress(text.ToString(), size > 0 ? Math.Clamp(done / (float)size, 0f, 1f) : 0f);
        return true;
    }

    /// <summary><c>Writing objects:  45% (9/20), 1.2 MiB | 600 KiB/s</c>, a remote's own after <c>remote: </c>.</summary>
    [GeneratedRegex(@"^(?:remote: )?(?<line>[A-Za-z][A-Za-z ]*:\s+(?<percent>\d{1,3})% \(\d+/\d+\).*)$")]
    private static partial Regex GitLine();

    /// <summary><c>upload 1/2 32768/40000000 textures/rock.png</c>.</summary>
    [GeneratedRegex(@"^(?<direction>upload|download|checkout) (?<file>\d+)/(?<count>\d+) (?<done>\d+)/(?<size>\d+) (?<name>.+)$")]
    private static partial Regex LfsLine();
}

/// <summary>The lines a file has gained since it was last read, as git-lfs appends its progress to one: only whole lines, the rest kept for the next read.</summary>
/// <param name="path">The file, which need not be there yet.</param>
public sealed class GrowingFile(string path)
{
    private long _read;
    private string _partial = string.Empty;

    /// <summary>The file.</summary>
    public string Path { get; } = path;

    /// <summary>The whole lines written since the last read; none where the file is not there.</summary>
    public IReadOnlyList<string> ReadNew()
    {
        if (!File.Exists(Path))
        {
            return [];
        }

        try
        {
            using var stream = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length <= _read)
            {
                return [];
            }

            stream.Seek(_read, SeekOrigin.Begin);
            byte[] bytes = new byte[stream.Length - _read];
            stream.ReadExactly(bytes);
            _read += bytes.Length;
            string text = _partial + Encoding.UTF8.GetString(bytes);
            int end = text.LastIndexOf('\n');
            _partial = end < 0 ? text : text[(end + 1)..];
            return end < 0 ? [] : text[..end].Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0).ToList();
        }
        catch (IOException)
        {
            // git-lfs holds it this moment: what it wrote is read the next time.
            return [];
        }
    }
}
