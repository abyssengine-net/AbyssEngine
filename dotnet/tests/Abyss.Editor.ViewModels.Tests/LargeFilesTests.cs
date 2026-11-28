using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Project Settings > Version Control's Large Files, with the computer's own <c>git</c> and git-lfs in folders of the
/// test's: Git LFS turned on moves the game's files of the ticked kinds into it for the next commit, a kind unticked
/// and Off move them back; the website's storage offered to a linked game where it is open, kept on the project's
/// address, with what it keeps said and the sign-in handed to Git's credential store and taken back; and a server of
/// the person's own.
/// </summary>
public sealed class LargeFilesTests : IDisposable
{
    private const string Pointer = "version https://git-lfs.github.com/spec/v1";
    private static readonly Guid Rocket = Guid.Parse("01a1ecfa-0000-7000-8000-000000000001");
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0, 1, 2, 3];
    private static readonly byte[] Wav = [0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 9, 8, 7];

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-lfs-{Guid.NewGuid():N}");
    private readonly ConcurrentQueue<(string Verb, string Input)> _credentials = new();
    private readonly Website _website = new();

    public LargeFilesTests()
    {
        Directory.CreateDirectory(_root);

        // Who commits, for a computer whose Git has not been told.
        Environment.SetEnvironmentVariable("GIT_AUTHOR_NAME", "Tester");
        Environment.SetEnvironmentVariable("GIT_AUTHOR_EMAIL", "tester@example.com");
        Environment.SetEnvironmentVariable("GIT_COMMITTER_NAME", "Tester");
        Environment.SetEnvironmentVariable("GIT_COMMITTER_EMAIL", "tester@example.com");
    }

    public void Dispose()
    {
        try
        {
            // Git keeps its objects read-only.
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

    /// <summary>
    /// The Git host's own storage turns Git LFS on for every kind: the game's picture and sound are added again as
    /// Git LFS files, which the next commit takes; Audio unticked puts the sound back in Git, and Off the picture.
    /// </summary>
    [Fact]
    public void TurnedOnTheGamesFilesMoveIntoGitLfs_AndBackAsTheyAreTakenOut()
    {
        string game = Game();
        (VersionControlViewModel git, LargeFilesViewModel large, _) = Opened(game, signedIn: false);
        Assert.True(large.Installed);
        Assert.Equal(LfsStorage.Off, large.Storage);
        Assert.Equal([LfsStorage.GitHost, LfsStorage.Custom, LfsStorage.Off], large.Offered);

        large.Use(LfsStorage.GitHost);
        Landed(git);
        Assert.Null(git.Problem);
        Assert.Equal(LfsStorage.GitHost, large.Storage);
        Assert.Equal(GitLfs.Kinds, large.Kinds.Order());
        Assert.False(File.Exists(Path.Combine(game, GitLfs.ConfigName)));
        Assert.StartsWith(Pointer, Git(game, "show", ":assets/rock.png"), StringComparison.Ordinal);
        Assert.StartsWith(Pointer, Git(game, "show", ":assets/engine.wav"), StringComparison.Ordinal);
        Assert.Contains(git.Rows, row => row.Change.Path == "assets/rock.png");

        git.TickAll(true);
        git.Message = "Large files in Git LFS";
        Assert.True(git.Commit());
        Landed(git);
        Assert.StartsWith(Pointer, Git(game, "show", "HEAD:assets/rock.png"), StringComparison.Ordinal);

        large.Tick(LfsKind.Audio, false);
        Landed(git);
        Assert.DoesNotContain(LfsKind.Audio, large.Kinds);
        Assert.Equal(Wav, GitBytes(game, ":assets/engine.wav"));
        Assert.StartsWith(Pointer, Git(game, "show", ":assets/rock.png"), StringComparison.Ordinal);

        large.Use(LfsStorage.Off);
        Landed(git);
        Assert.Equal(LfsStorage.Off, large.Storage);
        Assert.False(File.Exists(Path.Combine(game, GitLfs.AttributesName)));
        Assert.Equal(Png, GitBytes(game, ":assets/rock.png"));
    }

    /// <summary>
    /// Git LFS turned on and committed, then turned off and on again before the next commit, leaves the game as the
    /// commit has it: nothing changed to list, .gitattributes among it.
    /// </summary>
    [Fact]
    public void OffAndOnAgainBeforeACommitLeavesTheGameAsCommitted()
    {
        string game = Game();
        (VersionControlViewModel git, LargeFilesViewModel large, _) = Opened(game, signedIn: false);
        large.Use(LfsStorage.GitHost);
        Landed(git);
        git.TickAll(true);
        git.Message = "Large files in Git LFS";
        Assert.True(git.Commit());
        Landed(git);
        Assert.Empty(git.Rows);

        large.Use(LfsStorage.Off);
        Landed(git);
        Assert.Contains(git.Rows, row => row.Change == new GitChange(GitLfs.AttributesName, GitState.Deleted));

        large.Use(LfsStorage.GitHost);
        Landed(git);
        Assert.Null(git.Problem);
        Assert.Equal(LfsStorage.GitHost, large.Storage);
        Assert.Empty(git.Rows);
        Assert.StartsWith(Pointer, Git(game, "show", ":assets/rock.png"), StringComparison.Ordinal);
    }

    /// <summary>
    /// A game linked to an online project is offered the website's storage where the website says it is open: kept
    /// on the project's address, it says what the website keeps, and the computer's sign-in is handed to Git's
    /// credential store, and taken back as the computer signs out.
    /// </summary>
    [Fact]
    public void TheWebsitesStorageKeepsALinkedGamesFiles_AndGitIsHandedTheSignIn()
    {
        string game = Game();
        (ProjectStamp.Read(game)! with { OnlineProject = Rocket }).Write(game);
        (VersionControlViewModel git, LargeFilesViewModel large, OnlineProjectViewModel services) = Opened(game, signedIn: true);
        Until(git, large, services, () => services.LfsStorage is not null && services.Project is not null);
        Assert.True(large.SiteOpen);
        Assert.Equal(LfsStorage.AbyssEngine, large.Offered[0]);

        large.Use(LfsStorage.AbyssEngine);
        Landed(git);
        Assert.Equal(LfsStorage.AbyssEngine, large.Storage);
        Assert.Equal($"https://abyss.test/api/v1/projects/{Rocket:D}/lfs", GitLfs.ServerIn(File.ReadAllText(Path.Combine(game, GitLfs.ConfigName))));
        Assert.Equal("1.2 GB of 10 GB", large.Kept);

        Until(git, large, services, () => !_credentials.IsEmpty);
        Assert.Equal(("approve", "protocol=https\nhost=abyss.test\nusername=ada\npassword=abyss_pat_ada\n\n"), Assert.Single(_credentials));

        services.Account.SignOut.Execute(null);
        Until(git, large, services, () => _credentials.Count == 2);
        Assert.Equal(("reject", "protocol=https\nhost=abyss.test\nusername=ada\n\n"), _credentials.Last());

        _website.Open = false;
        (VersionControlViewModel closedGit, LargeFilesViewModel closed, OnlineProjectViewModel closedServices) = Opened(Game("closed"), signedIn: true);
        Until(closedGit, closed, closedServices, () => closedServices.LfsStorage is not null);
        Assert.False(closed.SiteOpen);
        Assert.DoesNotContain(LfsStorage.AbyssEngine, closed.Offered);
    }

    /// <summary>Custom URL waits for a server's address, takes only one git-lfs reaches, and keeps the files there.</summary>
    [Fact]
    public void ACustomServerIsKeptOnceItsAddressIsOne()
    {
        string game = Game();
        (VersionControlViewModel git, LargeFilesViewModel large, _) = Opened(game, signedIn: false);

        large.Use(LfsStorage.Custom);
        Assert.True(large.ShowsServer);
        Assert.Equal(LfsStorage.Off, large.Storage);

        large.Server = "ftp://lfs.example.com/game";
        Assert.NotNull(large.WhyNotServer);
        large.UseServer();
        Landed(git);
        Assert.Equal(LfsStorage.Off, large.Storage);

        large.Server = " https://lfs.example.com/game ";
        large.UseServer();
        Landed(git);
        Assert.Equal(LfsStorage.Custom, large.Storage);
        Assert.Equal("https://lfs.example.com/game", git.LfsServer);
        Assert.Equal("https://lfs.example.com/game", large.Server);
        Assert.False(large.ShowsServer && large.Storage != LfsStorage.Custom);
    }

    /// <summary>Runs git in <paramref name="folder"/>, failing the test where it fails; what it wrote.</summary>
    private static string Git(string folder, params string[] arguments) => Encoding.UTF8.GetString(GitRaw(folder, arguments));

    /// <summary>What a file is in Git, as it is kept: <c>:path</c> in the index, <c>HEAD:path</c> committed.</summary>
    private static byte[] GitBytes(string folder, string at) => GitRaw(folder, "cat-file", "blob", at);

    private static byte[] GitRaw(string folder, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)!;
        using var output = new MemoryStream();
        Task copied = process.StandardOutput.BaseStream.CopyToAsync(output);
        string error = process.StandardError.ReadToEnd();
        copied.Wait();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)}: {error}");
        return output.ToArray();
    }

    /// <summary>A game with a picture, a sound and a scene, made a repository with its first commit.</summary>
    private string Game(string name = "game")
    {
        string game = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.Combine(game, "assets"));
        File.WriteAllBytes(Path.Combine(game, "assets", "rock.png"), Png);
        File.WriteAllBytes(Path.Combine(game, "assets", "engine.wav"), Wav);
        File.WriteAllText(Path.Combine(game, "assets", "main.scene"), "{}\n");
        (ProjectStamp.Now with { Game = new AssetGuid(Guid.NewGuid()), VersionControl = ProjectStamp.Git }).Write(game);
        Git(game, "init", "--quiet", "--initial-branch=main");
        Git(game, "add", "--all");
        Git(game, "commit", "--quiet", "--message", "first");
        return game;
    }

    private (VersionControlViewModel Git, LargeFilesViewModel Large, OnlineProjectViewModel Services) Opened(string game, bool signedIn)
    {
        var kept = new Kept();
        var site = new AbyssSite(new Uri("https://abyss.test"), _website);
        if (signedIn)
        {
            kept.Write(site.CredentialName, "abyss_pat_ada");
        }

        var account = new AccountViewModel(site, kept, "ADA-PC");
        account.Begin();
        var services = new OnlineProjectViewModel(() => account);
        var git = new VersionControlViewModel(() => null);
        var large = new LargeFilesViewModel(git, services, (verb, input) =>
        {
            _credentials.Enqueue((verb, input));
            return Task.CompletedTask;
        });
        git.Open(game);
        services.Open(game);
        Landed(git);
        if (signedIn)
        {
            Until(git, large, services, () => account.Token is not null);
        }

        services.Look();
        return (git, large, services);
    }

    private static void Landed(VersionControlViewModel git)
    {
        git.Finish();
        git.Pump();
    }

    private static void Until(VersionControlViewModel git, LargeFilesViewModel large, OnlineProjectViewModel services, Func<bool> done)
    {
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (true)
        {
            services.Account.Pump();
            services.Pump();
            git.Pump();
            large.Pump();
            if (done())
            {
                return;
            }

            Assert.True(DateTime.UtcNow < until, "what was waited for did not happen");
            Thread.Sleep(5);
        }
    }

    private sealed class Kept : ISecretStore
    {
        private readonly ConcurrentDictionary<string, string> _kept = new();

        public string? Read(string name) => _kept.GetValueOrDefault(name);

        public void Write(string name, string secret) => _kept[name] = secret;

        public void Delete(string name) => _kept.TryRemove(name, out _);
    }

    /// <summary>The website, as far as a game's large files go, answering as the real one does.</summary>
    private sealed class Website : HttpMessageHandler
    {
        public bool Open { get; set; } = true;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string key = $"{request.Method} {request.RequestUri!.AbsolutePath}";
            return Task.FromResult(key switch
            {
                "GET /api/v1/account/tokens/current" => Json("""{"id":"7b2d0c3e-0000-0000-0000-000000000001","name":"Abyss Engine on ADA-PC","userName":"ada","scopes":["Read","Acquire","Projects"],"expiresAt":"2027-10-24T00:00:00+00:00"}"""),
                "DELETE /api/v1/account/tokens/current" => new HttpResponseMessage(HttpStatusCode.NoContent),
                "GET /api/v1/projects/lfs" => Json($$"""{"open":{{(Open ? "true" : "false")}},"projectQuota":10737418240,"fileMaxSize":5368709120}"""),
                "GET /api/v1/projects" => Json("[]"),
                "GET /api/v1/projects/teams" => Json("[]"),
                _ when key == $"GET /api/v1/projects/{Rocket:D}" => Json($$"""{"id":"{{Rocket:D}}","name":"Rocket","owner":{"kind":"User","name":"ada","displayName":"ada"},"role":"Owner","createdAt":"2026-11-18T00:00:00+00:00","lfsUsed":1288490188}"""),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"status":404,"detail":"You have no such project."}""", Encoding.UTF8, "application/problem+json") },
            });
        }

        private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
