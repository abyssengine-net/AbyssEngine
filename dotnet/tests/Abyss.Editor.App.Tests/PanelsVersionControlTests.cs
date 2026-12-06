using System.Diagnostics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>Window > Version Control: Git's changes listed and committed, and each file's state on its tile in the Project panel.</summary>
public sealed partial class PanelsTests
{
    /// <summary>Runs git in <paramref name="folder"/>, failing the test where it fails; what it wrote.</summary>
    private static string Git(string folder, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.Environment["GIT_AUTHOR_NAME"] = start.Environment["GIT_COMMITTER_NAME"] = "Tester";
        start.Environment["GIT_AUTHOR_EMAIL"] = start.Environment["GIT_COMMITTER_EMAIL"] = "tester@example.com";
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)!;
        string output = process.StandardOutput.ReadToEnd();
        string error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)}: {error}");
        return output;
    }

    /// <summary>
    /// The panel opens beside the Scene panel and lists what changed, each ticked; a tick clicked leaves a
    /// file out, a message typed and Commit commit the rest; and the Project panel marks a changed
    /// file's tile, and a new one's, with its state.
    /// </summary>
    [Fact]
    public void TheVersionControlPanelCommitsWhatIsTicked()
    {
        Environment.SetEnvironmentVariable("GIT_AUTHOR_NAME", "Tester");
        Environment.SetEnvironmentVariable("GIT_AUTHOR_EMAIL", "tester@example.com");
        Environment.SetEnvironmentVariable("GIT_COMMITTER_NAME", "Tester");
        Environment.SetEnvironmentVariable("GIT_COMMITTER_EMAIL", "tester@example.com");

        using var folder = new Folders("rock.mat", "sand.mat");
        Git(folder.Home, "init", "--quiet", "--initial-branch=main");
        Git(folder.Home, "add", "--all");
        Git(folder.Home, "commit", "--quiet", "--message", "first");
        File.WriteAllText(Path.Combine(folder.Root, "rock.mat"), "rougher");
        File.WriteAllText(Path.Combine(folder.Root, "sand.mat"), "finer");
        File.WriteAllText(Path.Combine(folder.Root, "moss.mat"), "new");

        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Immediately(world)) { UsesGit = true };
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        editor.VersionControl.Finish();
        editor.Show();

        var panels = new Panels(editor);
        Settle(gui, panels);
        panels.Show(Panels.VersionControlPanel);
        Settle(gui, panels);
        Assert.Equal(panels.DockOf(Panels.Viewport), panels.DockOf(Panels.VersionControlPanel));
        Assert.Equal($"{Icons.GitBranch} Version Control###Version Control", Panels.Label(Panels.VersionControlPanel));
        Assert.NotNull(panels.PlaceOfGitItem("git:row:assets/moss.mat"));
        Assert.Equal(3, editor.VersionControl.TickedCount);

        // The new moss left out, a message typed, and Commit.
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfGitItem("git:tick:assets/moss.mat"))));
        Assert.False(editor.VersionControl.IsTicked("assets/moss.mat"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfGitItem("git:message"))));
        Type(gui, panels, "A rougher rock, finer sand");
        Settle(gui, panels);
        Assert.Equal("A rougher rock, finer sand", editor.VersionControl.Message);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfGitItem("git:commit"))));
        editor.VersionControl.Finish();
        editor.Show();
        Settle(gui, panels);

        Assert.Null(editor.VersionControl.Problem);
        Assert.Equal("A rougher rock, finer sand", Git(folder.Home, "log", "-1", "--format=%s").Trim());
        Assert.Equal(["assets/moss.mat"], editor.VersionControl.Rows.Select(row => row.Change.Path));

        // A change discarded from its row's menu, asked in a dialog, not in the panel.
        File.WriteAllText(Path.Combine(folder.Root, "rock.mat"), "smoother");
        editor.VersionControl.Refresh();
        editor.VersionControl.Finish();
        editor.Show();
        Settle(gui, panels);
        RightClick(gui, panels, Center(Assert.NotNull(panels.PlaceOfGitItem("git:row:assets/rock.mat"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfGitItem("git:menu:discard"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfGitItem("git:discard:yes"))));
        editor.VersionControl.Finish();
        editor.Show();
        Settle(gui, panels);
        Assert.Equal("rougher", File.ReadAllText(Path.Combine(folder.Root, "rock.mat")));
        Assert.Null(panels.PlaceOfGitItem("git:discard:yes"));

        // The Project panel marks the moss, still new, and a file changed since.
        File.WriteAllText(Path.Combine(folder.Root, "sand.mat"), "coarser");
        editor.VersionControl.Refresh();
        editor.VersionControl.Finish();
        editor.Show();
        panels.Show(Panels.Project);
        Settle(gui, panels);
        Assert.Equal(GitState.Untracked, panels.GitMarked["assets/moss.mat"]);
        Assert.Equal(GitState.Modified, panels.GitMarked["assets/sand.mat"]);
        Assert.False(panels.GitMarked.ContainsKey("assets/rock.mat"), "committed");

        // The sand's change discarded from its own menu in the Project panel, asked first.
        RightClick(gui, panels, Middle(panels, "assets/sand.mat"));
        ClickOn(gui, panels, "menu:discard");
        Click(gui, panels, Middle(panels, "discard:yes"));
        editor.VersionControl.Finish();
        editor.Show();
        Settle(gui, panels);
        Assert.Equal("finer", File.ReadAllText(Path.Combine(folder.Root, "sand.mat")));
        Assert.False(panels.GitMarked.ContainsKey("assets/sand.mat"));
    }

    /// <summary>
    /// A game whose <c>settings/project.json</c> says it uses no version control has Use Git in the
    /// Version Control panel, which writes Git in it; and Project Settings' Version Control, showing
    /// Git, writes None picked there.
    /// </summary>
    [Fact]
    public void ProjectSettingsPicksWhatKeepsTheGamesHistory()
    {
        using var folder = new Folders("rock.mat");
        new ProjectStamp(EngineVersion.Current) { VersionControl = ProjectStamp.NoVersionControl }.Write(folder.Home);
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(folder.Root);
        var panels = new Panels(editor);
        Settle(gui, panels);
        Assert.Equal(GitPresence.Off, editor.VersionControl.Presence);

        panels.Show(Panels.VersionControlPanel);
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfGitItem("git:use"))));
        Assert.Equal(ProjectStamp.Git, ProjectStamp.Read(folder.Home)?.VersionControl);
        Assert.Equal(ProjectStamp.Git, editor.VersionControl.Mode);

        OnEdit(gui, panels, "Edit/Project Settings...");
        Click(gui, panels, Middle(panels.SettingsPlaces[$"category:{ProjectSettingsViewModel.VersionControlCategory}"]));
        Click(gui, panels, Middle(panels.SettingsPlaces["version-control-mode"]));
        Click(gui, panels, Middle(panels.SettingsPlaces[$"version-control-mode:{ProjectStamp.NoVersionControl}"]));
        Assert.Equal(ProjectStamp.NoVersionControl, ProjectStamp.Read(folder.Home)?.VersionControl);
        Assert.Equal(GitPresence.Off, editor.VersionControl.Presence);
    }

    /// <summary>
    /// Project Settings > Version Control's Large Files: the Git host's own storage picked keeps every kind in Git
    /// LFS, the game's picture moved in for the next commit; Images clicked takes the kind out, and Off all of them.
    /// </summary>
    [Fact]
    public void ProjectSettingsKeepsTheGamesLargeFilesInGitLfs()
    {
        Environment.SetEnvironmentVariable("GIT_AUTHOR_NAME", "Tester");
        Environment.SetEnvironmentVariable("GIT_AUTHOR_EMAIL", "tester@example.com");
        Environment.SetEnvironmentVariable("GIT_COMMITTER_NAME", "Tester");
        Environment.SetEnvironmentVariable("GIT_COMMITTER_EMAIL", "tester@example.com");
        using var folder = new Folders("rock.mat");
        File.WriteAllBytes(Path.Combine(folder.Root, "rock.png"), [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3]);
        (ProjectStamp.Now with { VersionControl = ProjectStamp.Git }).Write(folder.Home);
        Git(folder.Home, "init", "--quiet", "--initial-branch=main");
        Git(folder.Home, "add", "--all");
        Git(folder.Home, "commit", "--quiet", "--message", "first");

        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Immediately(world)) { UsesGit = true };
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor);
        Settle(gui, panels);
        editor.VersionControl.Finish();
        editor.Show();
        Settle(gui, panels);
        Assert.Equal((GitPresence.Repository, (bool?)true), (editor.VersionControl.Presence, editor.VersionControl.LfsInstalled));
        Assert.Equal(LfsStorage.Off, editor.LargeFiles.Storage);

        OnEdit(gui, panels, "Edit/Project Settings...");
        Click(gui, panels, Middle(panels.SettingsPlaces[$"category:{ProjectSettingsViewModel.VersionControlCategory}"]));
        Click(gui, panels, Middle(panels.SettingsPlaces["large-files-storage"]));
        Click(gui, panels, Middle(panels.SettingsPlaces[$"large-files-storage:{LfsStorage.GitHost}"]));
        editor.VersionControl.Finish();
        editor.Show();
        Settle(gui, panels);
        Assert.Equal(LfsStorage.GitHost, editor.LargeFiles.Storage);
        Assert.Contains(GitLfs.LineOf("png"), File.ReadAllText(Path.Combine(folder.Home, GitLfs.AttributesName)), StringComparison.Ordinal);
        Assert.StartsWith("version https://git-lfs.github.com/spec/v1", Git(folder.Home, "show", ":assets/rock.png"), StringComparison.Ordinal);

        Click(gui, panels, Middle(panels.SettingsPlaces[$"large-files-kind:{LfsKind.Images}"]));
        editor.VersionControl.Finish();
        editor.Show();
        Settle(gui, panels);
        Assert.DoesNotContain(LfsKind.Images, editor.LargeFiles.Kinds);
        Assert.Contains(LfsKind.Audio, editor.LargeFiles.Kinds);

        Click(gui, panels, Middle(panels.SettingsPlaces["large-files-storage"]));
        Click(gui, panels, Middle(panels.SettingsPlaces[$"large-files-storage:{LfsStorage.Off}"]));
        editor.VersionControl.Finish();
        editor.Show();
        Settle(gui, panels);
        Assert.Equal(LfsStorage.Off, editor.LargeFiles.Storage);
        Assert.False(File.Exists(Path.Combine(folder.Home, GitLfs.AttributesName)));
    }

    /// <summary>
    /// Show in Explorer on a changed file the Project panel does not list, the game's settings/project.json, shows it
    /// in the platform's file manager all the same; one the panel lists is picked there as it is shown.
    /// </summary>
    [Fact]
    public void ShowInExplorerShowsAChangedFileTheProjectPanelDoesNotList()
    {
        Environment.SetEnvironmentVariable("GIT_AUTHOR_NAME", "Tester");
        Environment.SetEnvironmentVariable("GIT_AUTHOR_EMAIL", "tester@example.com");
        Environment.SetEnvironmentVariable("GIT_COMMITTER_NAME", "Tester");
        Environment.SetEnvironmentVariable("GIT_COMMITTER_EMAIL", "tester@example.com");
        using var folder = new Folders("rock.mat");
        ProjectStamp.Now.Write(folder.Home);
        Git(folder.Home, "init", "--quiet", "--initial-branch=main");
        Git(folder.Home, "add", "--all");
        Git(folder.Home, "commit", "--quiet", "--message", "first");
        (ProjectStamp.Read(folder.Home)! with { VersionControl = ProjectStamp.Git }).Write(folder.Home);
        File.WriteAllText(Path.Combine(folder.Root, "rock.mat"), "rougher");

        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Immediately(world)) { UsesGit = true };
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), []);
        List<string> revealed = [];
        editor.Project.RevealRequested += revealed.Add;
        editor.VersionControl.Finish();
        editor.Show();
        var panels = new Panels(editor);
        Settle(gui, panels);
        panels.Show(Panels.VersionControlPanel);
        Settle(gui, panels);

        RightClick(gui, panels, Center(Assert.NotNull(panels.PlaceOfGitItem("git:row:settings/project.json"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfGitItem("git:menu:reveal"))));
        Settle(gui, panels);
        Assert.Equal([ProjectStamp.FileIn(folder.Home)], revealed);

        RightClick(gui, panels, Center(Assert.NotNull(panels.PlaceOfGitItem("git:row:assets/rock.mat"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfGitItem("git:menu:reveal"))));
        Settle(gui, panels);
        Assert.Equal(Path.Combine(folder.Root, "rock.mat"), revealed[^1]);
        Assert.Equal("rock.mat", Assert.Single(editor.Project.PickedItems).Name);
    }

    /// <summary>
    /// A repository with no remote has Publish to GitHub, whose dialog offers the accounts GitHub lists and the game's
    /// folder's name; Publish makes the repository, adds it as the remote and pushes, and Publish to GitHub is gone.
    /// </summary>
    [Fact]
    public void PublishToGitHubMakesTheRemoteAndPushes()
    {
        Environment.SetEnvironmentVariable("GIT_AUTHOR_NAME", "Tester");
        Environment.SetEnvironmentVariable("GIT_AUTHOR_EMAIL", "tester@example.com");
        Environment.SetEnvironmentVariable("GIT_COMMITTER_NAME", "Tester");
        Environment.SetEnvironmentVariable("GIT_COMMITTER_EMAIL", "tester@example.com");

        using var folder = new Folders("rock.mat");
        Git(folder.Home, "init", "--quiet", "--initial-branch=main");
        Git(folder.Home, "add", "--all");
        Git(folder.Home, "commit", "--quiet", "--message", "first");
        string made = Path.Combine(Path.GetDirectoryName(folder.Home)!, $"made-{Guid.NewGuid():N}.git");

        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Immediately(world)) { UsesGit = true };
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var github = new GitHubStandIn(made);
        editor.VersionControl.GitHub = new GitHubRepositories(_ => Task.FromResult<string?>("gho_signed_in"), github);
        editor.VersionControl.Finish();
        editor.Show();

        var panels = new Panels(editor);
        Settle(gui, panels);
        panels.Show(Panels.VersionControlPanel);
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfGitItem("git:publish"))));
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (panels.PlaceOfGitItem("git:publish-owner") is null)
        {
            editor.Show();
            Settle(gui, panels);
            Assert.True(DateTime.UtcNow < until, "GitHub's accounts were not offered");
        }

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfGitItem("git:publish-make"))));
        editor.VersionControl.Finish();
        editor.Show();
        Settle(gui, panels);
        Assert.Null(editor.VersionControl.Problem);
        Assert.True(editor.VersionControl.HasRemote);
        Assert.Contains($$"""{"name":"{{editor.VersionControl.RepositoryName}}","private":true,"auto_init":false}""", github.Bodies);
        Assert.Equal(Git(folder.Home, "rev-parse", "HEAD"), Git(made, "rev-parse", "main"));
        Assert.Null(panels.PlaceOfGitItem("git:publish"));
    }

    /// <summary>GitHub as Publish to GitHub asks it: an account, and a repository made as a bare one on disk.</summary>
    private sealed class GitHubStandIn(string made) : HttpMessageHandler
    {
        /// <summary>The bodies sent, in order.</summary>
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            if (path == "/user")
            {
                return Json("""{"login":"ada"}""");
            }

            if (path == "/user/orgs")
            {
                return Json("[]");
            }

            string body = await request.Content!.ReadAsStringAsync(cancellationToken);
            lock (Bodies)
            {
                Bodies.Add(body);
            }

            Git(Path.GetDirectoryName(made)!, "init", "--quiet", "--bare", made);
            return Json($$"""{"clone_url":"{{new Uri(made).AbsoluteUri}}"}""");
        }

        private static HttpResponseMessage Json(string json) =>
            new(System.Net.HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
    }
}
