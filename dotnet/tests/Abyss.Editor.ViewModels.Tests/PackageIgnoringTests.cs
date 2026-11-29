using System.Diagnostics;
using Abyss.Core;
using Abyss.Tooling;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A game's packages/.gitignore kept as its packages are, in a git repository of its own: an engine
/// package as installed left out and, where git tracks it, untracked with its files left on disk; one
/// changed kept; one put back as installed after a commit untracked again; and the file written alike
/// where the game is in no repository, or there is no git.
/// </summary>
public sealed class PackageIgnoringTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "abyss-ignoring-" + Guid.NewGuid().ToString("N"));

    public PackageIgnoringTests()
    {
        foreach (string id in (string[])["abyss.rocks", "acme.mine"])
        {
            string made = Path.Combine(_root, "made", id);
            Directory.CreateDirectory(Path.Combine(made, "scripts"));
            File.WriteAllText(Path.Combine(made, PackageManifest.FileName), $$"""{ "abyssPackage": 1, "id": "{{id}}", "version": "0.0.1" }""");
            File.WriteAllText(Path.Combine(made, "scripts", "Code.cs"), $"namespace {PackageManifest.NamespaceOf(id)};");
            new PackageRegistry(Path.Combine(_root, "registry")).Export(made, "1.0.0");
            new PackageRegistry(Path.Combine(_root, "registry")).Install(id, "1.0.0", Game);
        }
    }

    private string Game => Path.Combine(_root, "game");

    private string Code => Path.Combine(Game, GamePackages.FolderName, "abyss.rocks", "scripts", "Code.cs");

    public void Dispose()
    {
        try
        {
            // Git marks what it keeps read-only.
            foreach (string file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(_root, recursive: true);
        }
        catch (Exception left) when (left is IOException or UnauthorizedAccessException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private string Git(params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Game };
        foreach (string argument in (string[])["-c", "user.name=Abyss", "-c", "user.email=abyss@example.com", "-c", "init.defaultBranch=main", "-c", "core.autocrlf=false", .. arguments])
        {
            start.ArgumentList.Add(argument);
        }

        using Process git = Process.Start(start)!;
        Task<string> errors = git.StandardError.ReadToEndAsync();
        string output = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        Assert.True(git.ExitCode == 0, $"git {string.Join(' ', arguments)}: {errors.Result}");
        return output;
    }

    private string[] Tracked(string folder) => Git("ls-files", "--", folder).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// In a repository that committed every package, the engine's as installed is left out and
    /// untracked, said, its files on disk, and the person's own still tracked; changed, it is kept and
    /// nothing is said; committed so and put back as installed, it is untracked again.
    /// </summary>
    [Fact]
    public void AnEnginePackageAsInstalledIsLeftOutAndUntracked()
    {
        Git("init", "--quiet");
        Git("add", "-A");
        Git("commit", "--quiet", "-m", "every package");
        var ignoring = new PackageIgnoring(Game);

        (LogSeverity severity, string text) = Assert.Single(ignoring.Update());
        Assert.Equal(LogSeverity.Info, severity);
        Assert.StartsWith("git no longer tracks packages/abyss.rocks, as it is as installed", text, StringComparison.Ordinal);
        Assert.Equal(["abyss.rocks"], ignoring.Ignored);
        Assert.Contains("/abyss.rocks/", File.ReadAllText(PackageIgnore.FileIn(Game)), StringComparison.Ordinal);
        Assert.Empty(Tracked("packages/abyss.rocks"));
        Assert.True(File.Exists(Code));
        Assert.NotEmpty(Tracked("packages/acme.mine"));
        Assert.Empty(ignoring.Update());

        // Changed and put back before a commit: kept, then left out again, git tracking nothing to untrack.
        File.AppendAllText(Code, " // for a moment");
        Assert.Empty(ignoring.Update());
        File.WriteAllText(Code, "namespace Abyss.Rocks;");
        Assert.Empty(ignoring.Update());
        Assert.Equal(["abyss.rocks"], ignoring.Ignored);

        // Changed: kept, and committed so.
        File.AppendAllText(Code, " // mine");
        Assert.Empty(ignoring.Update());
        Assert.Empty(ignoring.Ignored);
        Assert.DoesNotContain("/abyss.rocks/", File.ReadAllText(PackageIgnore.FileIn(Game)), StringComparison.Ordinal);
        Git("add", "-A");
        Git("commit", "--quiet", "-m", "a changed copy");
        Assert.NotEmpty(Tracked("packages/abyss.rocks"));

        // Put back as installed: left out, and untracked again.
        File.WriteAllText(Code, "namespace Abyss.Rocks;");
        Assert.StartsWith("git no longer tracks packages/abyss.rocks", Assert.Single(ignoring.Update()).Text, StringComparison.Ordinal);
        Assert.Empty(Tracked("packages/abyss.rocks"));
        Assert.True(File.Exists(Code));
    }

    /// <summary>Where the game is in no repository, or there is no git to run, the file is written and nothing else is said.</summary>
    [Fact]
    public void WithoutARepositoryOrGitTheFileIsStillWritten()
    {
        Assert.Empty(new PackageIgnoring(Game).Update());
        Assert.Contains("/abyss.rocks/", File.ReadAllText(PackageIgnore.FileIn(Game)), StringComparison.Ordinal);

        File.Delete(PackageIgnore.FileIn(Game));
        var nowhere = new PackageIgnoring(Game, git: Path.Combine(_root, "no-git-here", "git.exe"));
        Assert.Empty(nowhere.Update());
        Assert.Equal(["abyss.rocks"], nowhere.Ignored);
        Assert.True(File.Exists(PackageIgnore.FileIn(Game)));
    }
}
