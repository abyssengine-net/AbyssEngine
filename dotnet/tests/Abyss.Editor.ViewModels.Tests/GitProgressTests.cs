using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// What Git and git-lfs say of a push's or a pull's progress, read as they write it: Git's stages by their
/// percentage, git-lfs's files side by side summed with their speed, and the file git-lfs appends to read a whole
/// line at a time.
/// </summary>
public sealed class GitProgressTests : IDisposable
{
    private const long Mib = 1024 * 1024;

    private readonly string _file = Path.Combine(Path.GetTempPath(), $"abyss-progress-{Guid.NewGuid():N}.txt");

    public void Dispose() => File.Delete(_file);

    /// <summary>Git's stages are told by their percentage, as it writes them, a remote's too; its other lines are not progress.</summary>
    [Fact]
    public void GitsStagesAreToldByTheirPercentage()
    {
        var reader = new GitProgressReader();
        Assert.False(reader.TakeGit("Enumerating objects: 6, done."));
        Assert.Null(reader.Current);

        Assert.True(reader.TakeGit("Counting objects:  16% (1/6)"));
        Assert.Equal(new GitProgress("Counting objects: 16% (1/6)", 0.16f), reader.Current);

        Assert.True(reader.TakeGit("Writing objects: 100% (6/6), 682 bytes | 682.00 KiB/s, done."));
        Assert.Equal(new GitProgress("Writing objects: 100% (6/6), 682 bytes | 682.00 KiB/s", 1f), reader.Current);

        Assert.True(reader.TakeGit("remote: Resolving deltas:  50% (1/2)"));
        Assert.Equal(new GitProgress("Resolving deltas: 50% (1/2)", 0.5f), reader.Current);

        Assert.False(reader.TakeGit("To https://example.com/game.git"));
        Assert.False(reader.TakeGit(" * [new branch]      main -> main"));
        Assert.Equal("Resolving deltas: 50% (1/2)", reader.Current?.Text);
    }

    /// <summary>
    /// git-lfs's files moving side by side are summed: the bytes of all of them, how many are done, and how fast they
    /// go over the last seconds; downloads are said as downloads.
    /// </summary>
    [Fact]
    public void LargeFilesSideBySideAreSummedWithTheirSpeed()
    {
        var reader = new GitProgressReader();
        Assert.True(reader.TakeLfs($"upload 1/2 {Mib}/{40 * Mib} textures/rock.png", TimeSpan.Zero));
        Assert.Equal(new GitProgress("Uploading large files: 1 MB of 40 MB, 0 of 2 files", 1 / 40f), reader.Current);

        Assert.True(reader.TakeLfs($"upload 2/2 {Mib}/{20 * Mib} audio/engine.wav", TimeSpan.FromSeconds(1)));
        Assert.Equal(new GitProgress("Uploading large files: 2 MB of 60 MB, 0 of 2 files, 1 MB/s", 2 / 60f), reader.Current);

        Assert.True(reader.TakeLfs($"upload 1/2 {40 * Mib}/{40 * Mib} textures/rock.png", TimeSpan.FromSeconds(2)));
        Assert.Equal(new GitProgress("Uploading large files: 41 MB of 60 MB, 1 of 2 files, 20 MB/s", 41 / 60f), reader.Current);

        Assert.False(reader.TakeLfs("Uploading LFS objects: 100% (2/2), 60 MB | 20 MB/s, done.", TimeSpan.FromSeconds(3)));

        var pulling = new GitProgressReader();
        Assert.True(pulling.TakeLfs($"download 1/1 {512 * 1024}/{Mib} models/ship file.fbx", TimeSpan.Zero));
        Assert.Equal(new GitProgress("Downloading large files: 512 KB of 1 MB, 0 of 1 files", 0.5f), pulling.Current);
    }

    /// <summary>The file git-lfs appends to is read a whole line at a time, the rest kept for the next read; none before it is there.</summary>
    [Fact]
    public void AGrowingFileIsReadAWholeLineAtATime()
    {
        var file = new GrowingFile(_file);
        Assert.Empty(file.ReadNew());

        File.WriteAllText(_file, "upload 1/2 32768/40000000 rock.png\nupload 2/2 32768/20");
        Assert.Equal(["upload 1/2 32768/40000000 rock.png"], file.ReadNew());
        Assert.Empty(file.ReadNew());

        File.AppendAllText(_file, "000000 engine.wav\r\nupload 1/2 65536/40000000 rock.png\n");
        Assert.Equal(["upload 2/2 32768/20000000 engine.wav", "upload 1/2 65536/40000000 rock.png"], file.ReadNew());
    }
}
