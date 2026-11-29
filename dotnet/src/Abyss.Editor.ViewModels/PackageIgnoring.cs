using System.Diagnostics;
using Abyss.Core;
using Abyss.Tooling;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Keeps a game's <c>packages/.gitignore</c> as its packages are (<see cref="PackageIgnore"/>), as the
/// editor opens the game and whenever a package's files change: each engine package as installed
/// left out, and one changed kept. A package newly left out that git still tracks - committed when it
/// was changed, and put back since, or a game from before the file - is untracked, its files left on
/// disk, so the next commit takes it out of the repository.
/// </summary>
/// <remarks>
/// Git is run as the person has it, on the game's folder; where there is none, or the game is not in a
/// repository, the file is still written and nothing is untracked.
/// </remarks>
public sealed class PackageIgnoring
{
    private readonly string _game;
    private readonly string _git;
    private HashSet<string> _ignored = new(StringComparer.Ordinal);

    /// <summary>Keeps the file of the game in <paramref name="game"/>.</summary>
    /// <param name="game">The game's folder.</param>
    /// <param name="git">The git to run: <c>git</c>, as the path finds it, unless a test says otherwise.</param>
    public PackageIgnoring(string game, string git = "git")
    {
        ArgumentException.ThrowIfNullOrEmpty(game);
        ArgumentException.ThrowIfNullOrEmpty(git);
        _game = game;
        _git = git;
    }

    /// <summary>The packages left out, by id, as of the last <see cref="Update"/>.</summary>
    public IReadOnlySet<string> Ignored => _ignored;

    /// <summary>
    /// Writes the file as the game's packages are now, where that changes it, and untracks each package
    /// newly left out that git tracks - at the first update, each left out - saying what it did and
    /// what it could not do, a line each.
    /// </summary>
    public IReadOnlyList<(LogSeverity Severity, string Text)> Update()
    {
        List<(LogSeverity, string)> said = [];
        var ignored = new HashSet<string>(PackageIgnore.Ignorable(_game), StringComparer.Ordinal);
        try
        {
            PackageIgnore.Write(_game, ignored);
        }
        catch (Exception unwritten) when (unwritten is IOException or UnauthorizedAccessException)
        {
            said.Add((LogSeverity.Warning, $"{PackageIgnore.PathName} could not be written: {unwritten.Message}"));
            return said;
        }

        // Each newly left out; at the first update, each left out.
        foreach (string id in ignored.Except(_ignored).Order(StringComparer.Ordinal))
        {
            string folder = $"{GamePackages.FolderName}/{id}";
            (int listedExit, string tracked) = Git("ls-files", "--", folder);
            if (listedExit != 0 || tracked.Trim().Length == 0)
            {
                continue;
            }

            (int removedExit, string why) = Git("rm", "-r", "--cached", "--quiet", "--", folder);
            said.Add(removedExit == 0
                ? (LogSeverity.Info, $"git no longer tracks {folder}, as it is as installed: {PackageList.PathName} lists it and every build puts it back; the next commit takes it out of the repository, its files staying here")
                : (LogSeverity.Warning, $"git still tracks {folder}, which is left out as it is as installed: {why.Trim()}"));
        }

        _ignored = ignored;
        return said;
    }

    /// <summary>Runs git on the game's folder; its exit code and what it printed, or -1 and why where it cannot be run.</summary>
    private (int Exit, string Said) Git(params string[] arguments)
    {
        var start = new ProcessStartInfo(_git)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = _game,
        };

        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using Process git = Process.Start(start) ?? throw new InvalidOperationException("git did not start");
            Task<string> errors = git.StandardError.ReadToEndAsync();
            string output = git.StandardOutput.ReadToEnd();
            git.WaitForExit();
            return (git.ExitCode, git.ExitCode == 0 ? output : errors.Result);
        }
        catch (Exception unrun) when (unrun is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return (-1, unrun.Message);
        }
    }
}
