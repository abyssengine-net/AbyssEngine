using System.IO.Compression;

namespace Abyss.Core.Tests;

/// <summary>The packs beside the one a game plays from: in its folder, or in its folder of the archive that holds it.</summary>
public sealed class PacksBesideTests
{
    /// <summary>
    /// A pack an archive holds, as an Android game's APK holds its packs in <c>assets/</c>, has the
    /// other packs of that folder beside it, in the order of their names, each named as it is; not
    /// one a folder under it holds, nor a file that is no pack.
    /// </summary>
    [Fact]
    public void ThePacksBesideOneInAnArchiveAreThoseOfItsFolder()
    {
        string folder = Directory.CreateTempSubdirectory("abyss-packs-beside-").FullName;
        try
        {
            string apk = Path.Combine(folder, "game.apk");
            using (ZipArchive zip = ZipFile.Open(apk, ZipArchiveMode.Create))
            {
                foreach (string name in new[] { "assets/game.abypack", "assets/levels.abypack", "assets/Audio.abypack", "assets/more/inner.abypack", "assets/notes.txt", "classes.dex" })
                {
                    using Stream entry = zip.CreateEntry(name, CompressionLevel.NoCompression).Open();
                    entry.WriteByte(1);
                }
            }

            string main = apk + Pack.InArchive + "assets/game.abypack";
            Assert.Equal(
                [apk + Pack.InArchive + "assets/Audio.abypack", apk + Pack.InArchive + "assets/levels.abypack"],
                Player.PacksBeside(main));

            File.WriteAllBytes(Path.Combine(folder, "game.abypack"), [1]);
            File.WriteAllBytes(Path.Combine(folder, "levels.abypack"), [1]);
            Assert.Equal([Path.Combine(folder, "levels.abypack")], Player.PacksBeside(Path.Combine(folder, "game.abypack")));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
