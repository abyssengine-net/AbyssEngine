using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Abyss.Editor.ViewModels;

/// <summary>What a file is to Git since the last commit.</summary>
public enum GitState
{
    /// <summary>Changed.</summary>
    Modified,

    /// <summary>New, and added to Git.</summary>
    Added,

    /// <summary>Taken away.</summary>
    Deleted,

    /// <summary>Moved or renamed, as Git has it staged.</summary>
    Renamed,

    /// <summary>New, and not in Git yet.</summary>
    Untracked,

    /// <summary>Changed on both sides of a merge or a pull, to be settled.</summary>
    Conflicted,
}

/// <summary>A file changed since the last commit.</summary>
/// <param name="Path">Where it is, from the game's folder, with forward slashes: <c>assets/scenes/orbit.scene</c>.</param>
/// <param name="State">What it is to Git.</param>
/// <param name="Was">Where a renamed file was, from the game's folder; null for any other.</param>
public sealed record GitChange(string Path, GitState State, string? Was = null);

/// <summary>What <c>git status</c> says of a game's folder.</summary>
/// <param name="Branch">The branch checked out; empty for none, a commit checked out on its own.</param>
/// <param name="Upstream">The branch it pulls from and pushes to, <c>origin/main</c>; null for none.</param>
/// <param name="Ahead">How many commits it has that its upstream has not: what Push sends.</param>
/// <param name="Behind">How many commits its upstream has that it has not, as last fetched: what Pull brings.</param>
/// <param name="Changes">Every file changed since the last commit, in path order.</param>
public sealed record GitStatus(string Branch, string? Upstream, int Ahead, int Behind, IReadOnlyList<GitChange> Changes);

/// <summary>What one run of <c>git</c> said.</summary>
/// <param name="Exit">Its exit code; -1 where it could not be started.</param>
/// <param name="Output">What it wrote to its output.</param>
/// <param name="Error">What it wrote to its error output.</param>
public sealed record GitRun(int Exit, string Output, string Error)
{
    /// <summary>Whether it did what it was asked.</summary>
    public bool Succeeded => Exit == 0;

    /// <summary>What went wrong, as git said it: its first line that says so.</summary>
    public string Said
    {
        get
        {
            string[] lines = [.. (Error.Length > 0 ? Error : Output).Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0)];
            return lines.FirstOrDefault(line => line.StartsWith("fatal:", StringComparison.Ordinal) || line.StartsWith("error:", StringComparison.Ordinal))
                ?? lines.FirstOrDefault()
                ?? $"git stopped with code {Exit}";
        }
    }
}

/// <summary>
/// Runs the computer's own <c>git</c> in a game's folder: what the Version Control panel does, the
/// way the person's Git does it, with their identity, their remotes and their sign-ins.
/// </summary>
/// <remarks>
/// <para>
/// <b>Never waits on a question</b>: git asks nothing in a terminal (<c>GIT_TERMINAL_PROMPT=0</c>),
/// so a push whose sign-in is not kept fails and says so rather than hanging; a credential helper
/// with a window of its own still shows it.
/// </para>
/// <para>
/// <b>A path is a path</b> (<c>GIT_LITERAL_PATHSPECS=1</c>): a file named with <c>*</c> or <c>[</c>
/// is that file, not a pattern. Many paths go in a file rather than the command line, which has a
/// length it cannot pass.
/// </para>
/// <para>Any thread; one run at a time per caller.</para>
/// </remarks>
/// <param name="folder">The game's folder, which every run starts in.</param>
/// <param name="program">The program to run: <c>git</c>, found on the PATH.</param>
public sealed class GitClient(string folder, string program = "git")
{
    /// <summary>The game's folder.</summary>
    public string Folder { get; } = folder;

    /// <summary>How often a run tells of its progress at most.</summary>
    private static readonly TimeSpan TellEvery = TimeSpan.FromSeconds(0.1);

    /// <summary>Runs git with <paramref name="arguments"/>, <paramref name="input"/> on its input where given.</summary>
    public Task<GitRun> RunAsync(IReadOnlyList<string> arguments, string? input = null, CancellationToken cancellationToken = default) =>
        RunCoreAsync(arguments, input, null, cancellationToken);

    /// <summary>
    /// Runs git with <paramref name="arguments"/> — a push, a pull or a fetch asked for <c>--progress</c> — telling
    /// <paramref name="progress"/> how far it is as Git and git-lfs say it, a few times a second, on a thread of its
    /// own. Git's progress lines are left out of what the run says it wrote, so a failure reads as Git said it.
    /// </summary>
    public Task<GitRun> RunWithProgressAsync(IReadOnlyList<string> arguments, Action<GitProgress> progress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        return RunCoreAsync(arguments, null, progress, cancellationToken);
    }

    private async Task<GitRun> RunCoreAsync(IReadOnlyList<string> arguments, string? input, Action<GitProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var start = new ProcessStartInfo(program)
        {
            WorkingDirectory = Folder,
            UseShellExecute = false,
            RedirectStandardInput = input is not null,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GIT_LITERAL_PATHSPECS"] = "1";
        start.Environment.Remove("ELECTRON_RUN_AS_NODE");
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("core.quotepath=off");
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        // git-lfs, with no terminal to draw on, writes its progress only to the file this names.
        GrowingFile? lfs = progress is null ? null : new GrowingFile(Path.Combine(Path.GetTempPath(), $"abyss-lfs-{Guid.NewGuid():N}.txt"));
        if (lfs is not null)
        {
            start.Environment["GIT_LFS_PROGRESS"] = lfs.Path;
        }

        try
        {
            using var process = new Process { StartInfo = start };
            process.Start();
            if (input is not null)
            {
                await process.StandardInput.WriteAsync(input.AsMemory(), cancellationToken).ConfigureAwait(false);
                process.StandardInput.Close();
            }

            Task<string> output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            Task<string> error = progress is null || lfs is null
                ? process.StandardError.ReadToEndAsync(cancellationToken)
                : ReadProgressAsync(process.StandardError, lfs, progress, cancellationToken);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return new GitRun(process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
        }
        catch (Exception refused) when (refused is Win32Exception or InvalidOperationException or IOException)
        {
            return new GitRun(-1, string.Empty, $"git could not be run: {refused.Message}");
        }
        finally
        {
            if (lfs is not null)
            {
                try
                {
                    File.Delete(lfs.Path);
                }
                catch (IOException)
                {
                    // A file in the temporary folder, which the system clears.
                }
            }
        }
    }

    /// <summary>
    /// Reads Git's error output as it comes, and git-lfs's progress file beside it, telling <paramref name="progress"/>
    /// of both; what Git wrote but its progress lines, each of which ends in a carriage return, or in a line end once
    /// a stage is done.
    /// </summary>
    private static async Task<string> ReadProgressAsync(StreamReader error, GrowingFile lfs, Action<GitProgress> progress, CancellationToken cancellationToken)
    {
        var reader = new GitProgressReader();
        var said = new StringBuilder();
        var line = new StringBuilder();
        var clock = Stopwatch.StartNew();
        TimeSpan told = -TellEvery;
        object gate = new();

        void Tell(bool now)
        {
            if (reader.Current is { } current && (now || clock.Elapsed - told >= TellEvery))
            {
                told = clock.Elapsed;
                progress(current);
            }
        }

        void TakeLfs()
        {
            foreach (string each in lfs.ReadNew())
            {
                lock (gate)
                {
                    if (reader.TakeLfs(each, clock.Elapsed))
                    {
                        Tell(false);
                    }
                }
            }
        }

        using var reading = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task tail = Task.Run(async () =>
        {
            while (!reading.IsCancellationRequested)
            {
                TakeLfs();
                try
                {
                    await Task.Delay(TellEvery, reading.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }

            TakeLfs();
        });

        char[] buffer = new char[4096];
        int read;
        while ((read = await error.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            for (int at = 0; at < read; at++)
            {
                char each = buffer[at];
                if (each is not ('\r' or '\n'))
                {
                    line.Append(each);
                    continue;
                }

                string stretch = line.ToString();
                line.Clear();
                bool progressed;
                lock (gate)
                {
                    progressed = reader.TakeGit(stretch);
                    if (progressed)
                    {
                        Tell(false);
                    }
                }

                if (!progressed && each == '\n')
                {
                    said.Append(stretch).Append('\n');
                }
            }
        }

        said.Append(line);
        await reading.CancelAsync().ConfigureAwait(false);
        await tail.ConfigureAwait(false);
        lock (gate)
        {
            Tell(true);
        }

        return said.ToString();
    }

    /// <summary>Runs git with <paramref name="arguments"/> and every one of <paramref name="paths"/> after them, given in a file.</summary>
    /// <param name="arguments">What comes before the paths.</param>
    /// <param name="paths">The paths, from the game's folder.</param>
    /// <param name="input">What goes on its input, where anything does: a commit's message.</param>
    /// <param name="cancellationToken">What stops it.</param>
    public async Task<GitRun> RunWithPathsAsync(IReadOnlyList<string> arguments, IReadOnlyList<string> paths, string? input = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paths);

        string list = Path.Combine(Path.GetTempPath(), $"abyss-git-{Guid.NewGuid():N}.txt");
        try
        {
            await File.WriteAllTextAsync(list, string.Join('\0', paths) + "\0", new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
            return await RunAsync([.. arguments, "--pathspec-from-file=" + list, "--pathspec-file-nul"], input, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            try
            {
                File.Delete(list);
            }
            catch (IOException)
            {
                // A file in the temporary folder, which the system clears.
            }
        }
    }

    /// <summary>
    /// What <c>git status --porcelain=v2 --branch -z</c> said, read: each file's path from the game's
    /// folder, <paramref name="prefix"/> — the game's folder from the repository's — taken off, and
    /// a file outside it left out.
    /// </summary>
    /// <param name="porcelain">What git wrote, each record ended by a NUL.</param>
    /// <param name="prefix">The game's folder from the repository's, as <c>git rev-parse --show-prefix</c> says it: empty, or ending in <c>/</c>.</param>
    public static GitStatus ParseStatus(string porcelain, string prefix)
    {
        ArgumentNullException.ThrowIfNull(porcelain);
        ArgumentNullException.ThrowIfNull(prefix);

        string branch = string.Empty;
        string? upstream = null;
        int ahead = 0;
        int behind = 0;
        var changes = new List<GitChange>();
        string[] records = porcelain.Split('\0');

        string? InGame(string path) =>
            path.StartsWith(prefix, StringComparison.Ordinal) && path.Length > prefix.Length ? path[prefix.Length..] : null;

        for (int at = 0; at < records.Length; at++)
        {
            string record = records[at];
            if (record.Length == 0)
            {
                continue;
            }

            if (record.StartsWith("# ", StringComparison.Ordinal))
            {
                string[] header = record.Split(' ', 3);
                if (header.Length < 3)
                {
                    continue;
                }

                switch (header[1])
                {
                    case "branch.head":
                        branch = header[2] == "(detached)" ? string.Empty : header[2];
                        break;
                    case "branch.upstream":
                        upstream = header[2];
                        break;
                    case "branch.ab":
                        string[] counts = header[2].Split(' ');
                        if (counts.Length == 2)
                        {
                            _ = int.TryParse(counts[0].TrimStart('+'), out ahead);
                            _ = int.TryParse(counts[1].TrimStart('-'), out behind);
                        }

                        break;
                }

                continue;
            }

            switch (record[0])
            {
                case '1':
                {
                    // 1 <XY> <sub> <mH> <mI> <mW> <hH> <hI> <path>
                    string[] fields = record.Split(' ', 9);
                    if (fields.Length == 9 && InGame(fields[8]) is { } path)
                    {
                        changes.Add(new GitChange(path, Ordinary(fields[1])));
                    }

                    break;
                }

                case '2':
                {
                    // 2 <XY> <sub> <mH> <mI> <mW> <hH> <hI> <X><score> <path>, and the path it was at next.
                    string[] fields = record.Split(' ', 10);
                    string was = at + 1 < records.Length ? records[++at] : string.Empty;
                    if (fields.Length == 10 && InGame(fields[9]) is { } path)
                    {
                        changes.Add(new GitChange(path, GitState.Renamed, InGame(was) ?? was));
                    }

                    break;
                }

                case 'u':
                {
                    // u <XY> <sub> <m1> <m2> <m3> <mW> <h1> <h2> <h3> <path>
                    string[] fields = record.Split(' ', 11);
                    if (fields.Length == 11 && InGame(fields[10]) is { } path)
                    {
                        changes.Add(new GitChange(path, GitState.Conflicted));
                    }

                    break;
                }

                case '?':
                    if (record.Length > 2 && InGame(record[2..]) is { } untracked)
                    {
                        changes.Add(new GitChange(untracked, GitState.Untracked));
                    }

                    break;
            }
        }

        // A file whose deletion is staged while it is there again, as `git rm --cached` leaves one, Git lists twice:
        // deleted in the index, and not tracked. It is one file, changed from the commit's.
        List<GitChange> once = [.. changes.GroupBy(change => change.Path, StringComparer.Ordinal).Select(listed =>
            listed.Skip(1).Any()
                ? listed.Any(change => change.State == GitState.Deleted) && listed.Any(change => change.State == GitState.Untracked)
                    ? new GitChange(listed.Key, GitState.Modified)
                    : listed.FirstOrDefault(change => change.State != GitState.Untracked) ?? listed.First()
                : listed.First())];
        once.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        return new GitStatus(branch, upstream, ahead, behind, once);
    }

    /// <summary>What an ordinary entry's two letters — the index's, then the folder's — make it.</summary>
    private static GitState Ordinary(string xy) =>
        xy.Length < 2 ? GitState.Modified
        : xy[0] == 'A' ? GitState.Added
        : xy[0] == 'D' || xy[1] == 'D' ? GitState.Deleted
        : GitState.Modified;
}
