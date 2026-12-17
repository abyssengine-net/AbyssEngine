using Abyss.Core;
using Abyss.Editor.ViewModels;
using Abyss.Tooling;
using Abyss.Tooling.Tests;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The README the Package Manager shows of a package in the game or the registry, with its pictures read from where
/// the package keeps them; and the pictures kept read while they are shown.
/// </summary>
public sealed class PackageReadmeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-readme-{Guid.NewGuid():N}");

    public PackageReadmeTests()
    {
        Make("game/Game.csproj", "<Project />");
        Make("game/assets/textures/wall.png", "wall");
    }

    private string Game => Path.Combine(_root, "game");

    private PackageRegistry Registry => new(Path.Combine(_root, "registry")) { Signers = TestSigning.Signers };

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// A registry's package shows its archive's README and pictures; installed, the game's copy has no docs folder, so
    /// its pictures come from the archive of its version; given a docs folder of its own, as one made in the game has,
    /// they come from there, read again once written again.
    /// </summary>
    [Fact]
    public void APackagesReadmeIsShownWithItsPicturesFromWhereItKeepsThem()
    {
        Make("made/acme.trees/package.json", """{ "abyssPackage": 1, "id": "acme.trees", "displayName": "Acme Trees", "version": "1.0.0" }""");
        Make("made/acme.trees/README.md", "# Trees\n\n![Grove](docs/grove.png)\n\n![Gone](docs/gone.png)\n");
        Directory.CreateDirectory(Path.Combine(_root, "made", "acme.trees", "docs"));
        File.Copy(Logo(16), Path.Combine(_root, "made", "acme.trees", "docs", "grove.png"));
        string archive = Registry.Export(Path.Combine(_root, "made", "acme.trees"), "1.0.0");
        PackagesViewModel window = Window(out _);

        window.Picked = "acme.trees";
        ShownReadme registered = window.PickedReadme!;
        Assert.Equal(["docs/grove.png", "docs/gone.png"], registered.Document.Pictures);
        Assert.Equal(new PictureSource($"zip:{archive}:docs/grove.png", File: archive, Entry: "docs/grove.png"), Assert.Single(registered.Pictures).Value);

        var pictures = new MediaPictures(new StoreMediaFiles(Path.Combine(_root, "media"), (_, _, _, _) => throw new InvalidOperationException("Nothing is downloaded.")));
        ShownPicture read = Read(pictures, registered.Pictures["docs/grove.png"]);
        Assert.Equal((16, 16, null), (read.Width, read.Height, read.Problem));

        Assert.True(window.Install("1.0.0"));
        string copy = Path.Combine(Game, "packages", "acme.trees");
        Assert.False(Directory.Exists(Path.Combine(copy, PackagePath.Docs)));
        Assert.Equal(registered.Pictures, window.PickedReadme!.Pictures);

        Directory.CreateDirectory(Path.Combine(copy, PackagePath.Docs));
        string own = Path.Combine(copy, PackagePath.Docs, "grove.png");
        File.Copy(Logo(32), own);
        window.Refresh();
        PictureSource first = window.PickedReadme!.Pictures["docs/grove.png"];
        Assert.Equal((own, (string?)null), (first.File, first.Entry));
        Assert.Equal((32, 32), (Read(pictures, first).Width, Read(pictures, first).Height));

        File.SetLastWriteTimeUtc(own, File.GetLastWriteTimeUtc(own).AddMinutes(1));
        window.Refresh();
        Assert.NotEqual(first.Key, window.PickedReadme!.Pictures["docs/grove.png"].Key);
    }

    /// <summary>A package with no README shows none, and the game's copy of a README in another case is the one shown.</summary>
    [Fact]
    public void APackageWithNoReadmeShowsNone()
    {
        PackagesViewModel window = Window(out _);
        window.Picked = "acme.demo";
        Assert.Null(window.PickedReadme);

        Make("game/packages/acme.demo/readme.MD", "Plain.");
        window.Refresh();
        Assert.Equal([new ReadmeRun("Plain.", ReadmeStyle.None, null)], Assert.IsType<ReadmeText>(Assert.Single(window.PickedReadme!.Document.Blocks)).Runs);
        Assert.Empty(window.PickedReadme.Pictures);
    }

    /// <summary>
    /// Past their budget, the pictures shown least lately are let go - never the one being shown - and read again
    /// when they are shown again; one that cannot be read says why.
    /// </summary>
    [Fact]
    public void PicturesShownLeastLatelyAreLetGoPastTheBudget()
    {
        string[] files = [.. Enumerable.Range(0, 3).Select(index =>
        {
            string file = Path.Combine(_root, $"picture-{index}.png");
            File.Copy(Logo(16), file);
            return file;
        })];
        var pictures = new MediaPictures(new StoreMediaFiles(Path.Combine(_root, "media"), (_, _, _, _) => throw new InvalidOperationException("Nothing is downloaded.")), budget: 16 * 16 * 4 * 2);
        PictureSource[] sources = [.. files.Select(file => new PictureSource("file:" + file, File: file))];

        int firstReading = Read(pictures, sources[0]).Version;
        Read(pictures, sources[1]);
        ShownPicture third = Read(pictures, sources[2]);

        // The third read past the budget: the first, shown least lately, was let go, and is read again shown again,
        // the second let go for it.
        Assert.Equal(16 * 16 * 4 * 2, pictures.Kept);
        Assert.NotEqual(firstReading, Read(pictures, sources[0]).Version);
        Assert.Equal(16 * 16 * 4 * 2, pictures.Kept);
        Assert.Same(third, pictures.Of(sources[2]));

        var broken = new PictureSource("file:nothing", File: Path.Combine(_root, "nothing.png"));
        ShownPicture unread = Read(pictures, broken);
        Assert.Null(unread.Pixels);
        Assert.NotNull(unread.Problem);
    }

    /// <summary>Asks for a picture until it is read, for ten seconds at most.</summary>
    private static ShownPicture Read(MediaPictures pictures, PictureSource source)
    {
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (true)
        {
            if (pictures.Of(source) is { } read)
            {
                return read;
            }

            Assert.True(DateTime.UtcNow < until, $"{source.Key} was not read");
            Thread.Sleep(10);
        }
    }

    private PackagesViewModel Window(out ProjectViewModel project)
    {
        Make("game/packages/acme.demo/package.json", """{ "abyssPackage": 1, "id": "acme.demo", "version": "1.0.0" }""");
        project = new ProjectViewModel();
        string assets = Path.Combine(Game, "assets");
        project.Scan(assets, AssetDatabase.Open(assets), ["shaders", "scripts"]);
        var window = new PackagesViewModel(() => Registry, project);
        window.Refresh();
        return window;
    }

    private void Make(string path, string text)
    {
        string full = Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private static string Logo(int size, [System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "assets", "icons", "logo", $"abyss_{size}.png"));
}
