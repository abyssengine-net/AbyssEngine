using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The files that say a game's Git LFS: the editor's lines in <c>.gitattributes</c> written, read and taken out
/// with a person's own lines and the file's line endings kept; the server in <c>.lfsconfig</c>; and where the
/// files are kept, said from both.
/// </summary>
public sealed class GitLfsTests
{
    private const string Own = "* text=auto\r\n*.cs diff=csharp\r\n";

    /// <summary>The editor's lines go after a person's own, in the file's line endings, and come out leaving the file as it was.</summary>
    [Fact]
    public void TheEditorsLinesComeAndGo_APersonsOwnStayAsTheyAre()
    {
        string on = GitLfs.With(Own, [LfsKind.Images, LfsKind.Audio]);

        Assert.StartsWith(Own + "\r\n" + GitLfs.Begin + "\r\n", on, StringComparison.Ordinal);
        Assert.Contains(GitLfs.LineOf("png") + "\r\n", on, StringComparison.Ordinal);
        Assert.Contains(GitLfs.LineOf("wav") + "\r\n", on, StringComparison.Ordinal);
        Assert.DoesNotContain("*.fbx", on, StringComparison.Ordinal);
        Assert.EndsWith(GitLfs.End + "\r\n", on, StringComparison.Ordinal);
        Assert.True(GitLfs.IsOn(on));
        Assert.Equal([LfsKind.Images, LfsKind.Audio], GitLfs.KindsIn(on).Order());

        string fewer = GitLfs.With(on, [LfsKind.Fonts]);
        Assert.Equal([LfsKind.Fonts], GitLfs.KindsIn(fewer));
        Assert.Equal(Own, GitLfs.With(fewer, null));
        Assert.False(GitLfs.IsOn(Own));

        string alone = GitLfs.With(null, []);
        Assert.Equal($"{GitLfs.Begin}\n{GitLfs.End}\n", alone);
        Assert.True(GitLfs.IsOn(alone));
        Assert.Empty(GitLfs.KindsIn(alone));
        Assert.Equal(string.Empty, GitLfs.With(alone, null));
    }

    /// <summary>A kind is ticked only where the lines name all its files; one taken out by hand leaves it unticked, the rest as they are.</summary>
    [Fact]
    public void AKindIsKeptWhereEveryOneOfItsFilesIs()
    {
        string all = GitLfs.With(null, GitLfs.Kinds);
        Assert.Equal(GitLfs.Kinds, GitLfs.KindsIn(all).Order());

        string handEdited = all.Replace(GitLfs.LineOf("ogg") + "\n", string.Empty, StringComparison.Ordinal);
        Assert.Equal([LfsKind.Images, LfsKind.Models, LfsKind.Video, LfsKind.Fonts], GitLfs.KindsIn(handEdited).Order());
        Assert.True(GitLfs.IsOf("assets/Textures/Rock.PNG", [LfsKind.Images]));
        Assert.False(GitLfs.IsOf("assets/Rock.cs", GitLfs.Kinds));
        Assert.False(GitLfs.IsOf("assets/README", GitLfs.Kinds));
    }

    /// <summary>The server goes into the <c>[lfs]</c> section, made where there is none, and out again with anything else the file says kept.</summary>
    [Fact]
    public void TheServerIsWrittenAndTakenOutOfLfsconfig()
    {
        string config = GitLfs.WithServer(null, "https://abyss.test/api/v1/projects/01a1ecfa-0000-7000-8000-000000000001/lfs");
        Assert.Equal("[lfs]\n\turl = https://abyss.test/api/v1/projects/01a1ecfa-0000-7000-8000-000000000001/lfs\n", config);
        Assert.Equal("https://abyss.test/api/v1/projects/01a1ecfa-0000-7000-8000-000000000001/lfs", GitLfs.ServerIn(config));

        string theirs = "[core]\n\tbare = false\n[lfs]\n\tlocksverify = false\n\turl = \"https://old.example.com/lfs\"\n";
        Assert.Equal("https://old.example.com/lfs", GitLfs.ServerIn(theirs));
        string moved = GitLfs.WithServer(theirs, "https://lfs.example.com/game");
        Assert.Equal("[core]\n\tbare = false\n[lfs]\n\tlocksverify = false\n\turl = https://lfs.example.com/game\n", moved);
        Assert.Equal("[core]\n\tbare = false\n[lfs]\n\tlocksverify = false\n", GitLfs.WithServer(moved, null));
        Assert.Equal(string.Empty, GitLfs.WithServer(config, null));
        Assert.Null(GitLfs.ServerIn("[core]\n\turl = https://not.lfs\n"));
    }

    /// <summary>Where the files are kept follows from the lines and the server: the website's for one of its projects' addresses.</summary>
    [Fact]
    public void WhereTheFilesAreKeptIsSaidFromTheLinesAndTheServer()
    {
        var site = new Uri("https://abyss.test");
        Assert.Equal(LfsStorage.Off, GitLfs.StorageOf(false, "https://lfs.example.com", site));
        Assert.Equal(LfsStorage.GitHost, GitLfs.StorageOf(true, null, site));
        Assert.Equal(LfsStorage.AbyssEngine, GitLfs.StorageOf(true, "https://abyss.test/api/v1/projects/01a1ecfa-0000-7000-8000-000000000001/lfs", site));
        Assert.Equal(LfsStorage.Custom, GitLfs.StorageOf(true, "https://lfs.example.com/api/v1/projects/x/lfs", site));
        Assert.Equal(LfsStorage.Custom, GitLfs.StorageOf(true, "https://abyss.test/somewhere/else", site));
    }

    /// <summary>Sizes are said as people read them.</summary>
    [Fact]
    public void SizesAreSaidAsPeopleReadThem()
    {
        Assert.Equal("0 bytes", GitLfs.Size(0));
        Assert.Equal("340 MB", GitLfs.Size(340L << 20));
        Assert.Equal("1.2 GB", GitLfs.Size(1_288_490_188));
        Assert.Equal("10 GB", GitLfs.Size(10L << 30));
    }
}
