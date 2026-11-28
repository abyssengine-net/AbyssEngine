using System.Text;
using System.Xml.Linq;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The engine's SDK offered to every game on the machine: the editor's package put into one folder,
/// NuGet told of the folder in the person's own settings, and what NuGet kept of a version let go of
/// when its package changes; and the version a game names moved to another.
/// </summary>
public sealed class SdkFeedTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-sdk-feed-{Guid.NewGuid():N}");

    private string Editor => Path.Combine(_root, "editor", "sdk");

    private string Feed => Path.Combine(_root, "local", "AbyssEngine", "Sdk");

    private string Settings => Path.Combine(_root, "roaming", "NuGet", "NuGet.Config");

    private string Packages => Path.Combine(_root, "nuget", "packages");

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

    private string Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private IReadOnlyList<string> Offer() => SdkFeed.Offer(Editor, Feed, Settings, Packages);

    private (string Key, string Value)[] Sources() =>
        [.. XDocument.Load(Settings).Root!.Element("packageSources")!.Elements("add").Select(add => ((string)add.Attribute("key")!, (string)add.Attribute("value")!))];

    /// <summary>
    /// The editor's package is put in the feed, the feed named in settings written afresh with
    /// nuget.org as dotnet writes them, and what NuGet kept of that version let go of; offered again
    /// as it is, nothing is done; changed, it is put in again and NuGet's copy let go of again.
    /// </summary>
    [Fact]
    public void TheEditorsPackageIsOfferedToEveryGame()
    {
        string package = Write(Path.Combine(Editor, "AbyssEngine.Sdk.0.1.0.nupkg"), "the engine");
        Write(Path.Combine(Packages, "abyssengine.sdk", "0.1.0", "abyssengine.sdk.nuspec"), "kept");
        Write(Path.Combine(Packages, "abyssengine.sdk", "0.0.9", "abyssengine.sdk.nuspec"), "another");

        IReadOnlyList<string> said = Offer();

        Assert.Equal(2, said.Count);
        Assert.Equal("the engine", File.ReadAllText(Path.Combine(Feed, "AbyssEngine.Sdk.0.1.0.nupkg")));
        Assert.Equal([("nuget.org", "https://api.nuget.org/v3/index.json"), (SdkFeed.Source, Path.GetFullPath(Feed))], Sources());
        Assert.False(Directory.Exists(Path.Combine(Packages, "abyssengine.sdk", "0.1.0")));
        Assert.True(Directory.Exists(Path.Combine(Packages, "abyssengine.sdk", "0.0.9")));

        DateTime told = File.GetLastWriteTimeUtc(Settings);
        Write(Path.Combine(Packages, "abyssengine.sdk", "0.1.0", "abyssengine.sdk.nuspec"), "kept again");
        Assert.Empty(Offer());
        Assert.Equal(told, File.GetLastWriteTimeUtc(Settings));
        Assert.True(Directory.Exists(Path.Combine(Packages, "abyssengine.sdk", "0.1.0")));

        // Built again at one length, as a package often is: its time says it changed.
        File.WriteAllText(package, "THE ENGINE");
        File.SetLastWriteTimeUtc(package, DateTime.UtcNow.AddMinutes(1));
        Assert.Single(Offer());
        Assert.Equal("THE ENGINE", File.ReadAllText(Path.Combine(Feed, "AbyssEngine.Sdk.0.1.0.nupkg")));
        Assert.Equal(File.GetLastWriteTimeUtc(package), File.GetLastWriteTimeUtc(Path.Combine(Feed, "AbyssEngine.Sdk.0.1.0.nupkg")));
        Assert.False(Directory.Exists(Path.Combine(Packages, "abyssengine.sdk", "0.1.0")));
    }

    /// <summary>
    /// The person's own settings keep everything they say - their sources, a comment, a source they
    /// disabled - the feed added among them, or moved where a source of its name was elsewhere.
    /// </summary>
    [Fact]
    public void ThePersonsOwnSettingsAreKept()
    {
        Write(Path.Combine(Editor, "AbyssEngine.Sdk.0.1.0.nupkg"), "the engine");
        Write(Settings, $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <!-- the team's -->
              <packageSources>
                <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
                <add key="team" value="https://feed.example/v3/index.json" />
                <add key="{SdkFeed.Source}" value="C:\somewhere\else" />
              </packageSources>
              <disabledPackageSources>
                <add key="team" value="true" />
              </disabledPackageSources>
            </configuration>
            """);

        Assert.Equal(2, Offer().Count);

        Assert.Equal([("nuget.org", "https://api.nuget.org/v3/index.json"), ("team", "https://feed.example/v3/index.json"), (SdkFeed.Source, Path.GetFullPath(Feed))], Sources());
        string text = File.ReadAllText(Settings);
        Assert.Contains("<!-- the team's -->", text, StringComparison.Ordinal);
        Assert.Contains("<disabledPackageSources>", text, StringComparison.Ordinal);
    }

    /// <summary>An editor carrying no package - one built for Debug - offers nothing, and writes no settings.</summary>
    [Fact]
    public void AnEditorCarryingNoPackageOffersNothing()
    {
        Assert.Empty(Offer());
        Directory.CreateDirectory(Editor);
        Assert.Empty(Offer());
        Assert.False(File.Exists(Settings));
        Assert.False(Directory.Exists(Feed));
    }

    /// <summary>
    /// The engine's library for the machine, packed beside the SDK, is offered with it, and what
    /// NuGet kept of it let go of by its own name, not the SDK's or another runtime's.
    /// </summary>
    [Fact]
    public void TheEnginesLibraryIsOfferedBesideIt()
    {
        Write(Path.Combine(Editor, "AbyssEngine.Sdk.0.1.0.nupkg"), "the engine");
        Write(Path.Combine(Editor, "AbyssEngine.Sdk.Native.win-x64.0.1.0.nupkg"), "its library");
        Write(Path.Combine(Packages, "abyssengine.sdk.native.win-x64", "0.1.0", "abyssengine.sdk.native.win-x64.nuspec"), "kept");
        Write(Path.Combine(Packages, "abyssengine.sdk.native.linux-x64", "0.1.0", "abyssengine.sdk.native.linux-x64.nuspec"), "another's");

        Assert.Equal(3, Offer().Count);

        Assert.Equal("its library", File.ReadAllText(Path.Combine(Feed, "AbyssEngine.Sdk.Native.win-x64.0.1.0.nupkg")));
        Assert.False(Directory.Exists(Path.Combine(Packages, "abyssengine.sdk.native.win-x64", "0.1.0")));
        Assert.True(Directory.Exists(Path.Combine(Packages, "abyssengine.sdk.native.linux-x64", "0.1.0")));
    }

    /// <summary>A package's file is of the package and version its name says.</summary>
    [Theory]
    [InlineData("AbyssEngine.Sdk.0.1.0.nupkg", "AbyssEngine.Sdk", "0.1.0")]
    [InlineData("AbyssEngine.Sdk.0.0.0-test.rust.nupkg", "AbyssEngine.Sdk", "0.0.0-test.rust")]
    [InlineData("abyssengine.sdk.12.3.4.nupkg", "abyssengine.sdk", "12.3.4")]
    [InlineData("AbyssEngine.Sdk.Native.win-x64.0.1.0.nupkg", "AbyssEngine.Sdk.Native.win-x64", "0.1.0")]
    [InlineData("AbyssEngine.Sdk.Native.osx-arm64.0.0.0-test.ab12.nupkg", "AbyssEngine.Sdk.Native.osx-arm64", "0.0.0-test.ab12")]
    [InlineData("AbyssEngine.Sdk.Native.0.1.0.nupkg", null, null)]
    [InlineData("Other.0.1.0.nupkg", null, null)]
    public void APackageIsWhatItsNameSays(string file, string? id, string? version) =>
        Assert.Equal(id is null ? null : (id, version!), SdkFeed.PackageOf(file));

    /// <summary>
    /// A game's SDK version is moved wherever its files name it - its project's Sdk attribute, among
    /// others too, an Sdk element, an Import, global.json - in the encoding each was read in and
    /// nothing else of them changed; a project naming .NET's own SDK alone is left as it is.
    /// </summary>
    [Fact]
    public void AGamesSdkVersionIsMovedWhereverItIsNamed()
    {
        string game = Path.Combine(_root, "game");
        string project = Path.Combine(game, "Game.csproj");
        Directory.CreateDirectory(game);
        File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk;AbyssEngine.Sdk/0.0.1\">\n  <Sdk Name=\"AbyssEngine.Sdk\" Version=\"0.0.1\" />\n  <Import Project=\"Sdk.props\" Sdk=\"AbyssEngine.Sdk\" Version=\"0.0.1\" />\n</Project>\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        string json = Write(Path.Combine(game, "global.json"), "{ \"msbuild-sdks\": { \"AbyssEngine.Sdk\": \"0.0.1\", \"Other.Sdk\": \"0.0.1\" } }");
        string plain = Write(Path.Combine(game, "Tools.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />");

        Assert.Equal("0.0.1", GameSdk.VersionIn(game));
        Assert.Equal([project, json], GameSdk.Move(game, "0.2.0"));

        Assert.Equal("<Project Sdk=\"Microsoft.NET.Sdk;AbyssEngine.Sdk/0.2.0\">\n  <Sdk Name=\"AbyssEngine.Sdk\" Version=\"0.2.0\" />\n  <Import Project=\"Sdk.props\" Sdk=\"AbyssEngine.Sdk\" Version=\"0.2.0\" />\n</Project>\n", File.ReadAllText(project));
        Assert.Equal([0xEF, 0xBB, 0xBF], File.ReadAllBytes(project)[..3]);
        Assert.Equal("{ \"msbuild-sdks\": { \"AbyssEngine.Sdk\": \"0.2.0\", \"Other.Sdk\": \"0.0.1\" } }", File.ReadAllText(json));
        Assert.Equal("<Project Sdk=\"Microsoft.NET.Sdk\" />", File.ReadAllText(plain));
        Assert.Empty(GameSdk.Move(game, "0.2.0"));

        File.Delete(project);
        File.Delete(json);
        Assert.Null(GameSdk.VersionIn(game));
    }
}
