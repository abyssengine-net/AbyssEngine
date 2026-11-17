namespace Abyss.Editor.App.Tests;

/// <summary>Which programs have a file open, as the platform says: this one, while it has; none once it has let go, or of a file not there.</summary>
public sealed class FileHoldersTests
{
    /// <summary>A file this test holds open is held by this process, and by nothing once let go. Windows, whose Restart Manager is asked.</summary>
    [Fact]
    public void AProgramWithAFileOpenIsNamed()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Empty(FileHolders.Of(Path.GetTempFileName()));
            return;
        }

        string file = Path.Combine(Path.GetTempPath(), $"abyss-held-{Guid.NewGuid():N}.txt");
        File.WriteAllText(file, "held");
        try
        {
            using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.NotEmpty(FileHolders.Of(file));
            }

            Assert.Empty(FileHolders.Of(file));
            Assert.Empty(FileHolders.Of(file + ".gone"));
        }
        finally
        {
            File.Delete(file);
        }
    }
}
