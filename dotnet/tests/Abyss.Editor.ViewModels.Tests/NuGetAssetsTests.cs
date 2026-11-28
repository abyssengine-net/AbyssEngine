using System.Text.Json;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The NuGet packages a game's build put into it, as its restore's <c>project.assets.json</c> says:
/// those that give it code for the runtime it was built for, each with its assemblies and the folder
/// NuGet keeps it in; what NativeAOT warned of one, a note naming it; and the notices of each, its
/// license as its nuspec says and the files it ships.
/// </summary>
/// <remarks>What a restore writes, and the packages NuGet keeps, are made up here in a folder of the test's own.</remarks>
public sealed class NuGetAssetsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-nuget-{Guid.NewGuid():N}");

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

    /// <summary>Writes a file under the test's folder, and says where.</summary>
    private string Write(string path, string text = "")
    {
        string full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        return full;
    }

    private static string Nuspec(string id, string license, string? authors = "Acme Games", string? project = "https://acme.example") =>
        $"""
        <?xml version="1.0" encoding="utf-8"?>
        <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
          <metadata>
            <id>{id}</id>
            <version>1.0.0</version>
            {(authors is null ? string.Empty : $"<authors>{authors}</authors>")}
            {license}
            {(project is null ? string.Empty : $"<projectUrl>{project}</projectUrl>")}
          </metadata>
        </package>
        """;

    /// <summary>What a restore for the runtime a game is built for writes: its packages, a project, and what only builds it.</summary>
    private string Assets(bool specific = true)
    {
        static object Package(string? asset = null, string kind = "runtime") =>
            asset is null ? new Dictionary<string, object> { ["type"] = "package" } : new Dictionary<string, object> { ["type"] = "package", [kind] = new Dictionary<string, object> { [asset] = new { } } };

        var target = new Dictionary<string, object>
        {
            ["CommunityToolkit.HighPerformance/8.4.0"] = Package("lib/net8.0/CommunityToolkit.HighPerformance.dll"),
            ["Acme.Bare/1.0.0"] = Package("lib/net8.0/Acme.Bare.dll"),
            ["Acme.Own/2.0.0"] = Package("lib/net8.0/Acme.Own.dll"),
            ["Acme.Url/1.0.0"] = Package("lib/net8.0/Acme.Url.dll"),
            ["Acme.Native/1.0.0"] = Package("runtimes/win-x64/native/acme.dll", "native"),
            ["Acme.Empty/1.0.0"] = Package("lib/net8.0/_._"),
            ["Microsoft.NET.ILLink.Tasks/10.0.11"] = Package("build/Microsoft.NET.ILLink.targets", "build"),
            ["Microsoft.DotNet.ILCompiler/10.0.11"] = Package("lib/ilc.dll"),
            ["runtime.win-x64.Microsoft.DotNet.ILCompiler/10.0.11"] = Package("lib/runtime.dll"),
            ["Acme.Demo/1.0.0"] = new Dictionary<string, object> { ["type"] = "project", ["runtime"] = new Dictionary<string, object> { ["bin/placeholder/Acme.Demo.dll"] = new { } } },
        };

        var libraries = target.Keys.ToDictionary(name => name, name => new { type = "package", path = name.ToLowerInvariant() });
        var targets = new Dictionary<string, object> { ["net10.0"] = new Dictionary<string, object> { ["Acme.Anywhere/1.0.0"] = Package("lib/net8.0/Acme.Anywhere.dll") } };
        if (specific)
        {
            targets["net10.0/win-x64"] = target;
        }

        var folders = new Dictionary<string, object> { [Path.Combine(_root, "missing") + Path.DirectorySeparatorChar] = new { }, [Path.Combine(_root, "packages") + Path.DirectorySeparatorChar] = new { } };
        return JsonSerializer.Serialize(new { version = 3, targets, libraries, packageFolders = folders });
    }

    /// <summary>
    /// The packages that give the game code for the runtime it was built for - an assembly or a
    /// native library - each with its assemblies and NuGet's folder of it, in order of their ids; not
    /// one that gives nothing, one that only builds it, NativeAOT's own compiler, or a project.
    /// </summary>
    [Fact]
    public void ThePackagesThatGiveTheGameCodeAreRead()
    {
        Write("packages/communitytoolkit.highperformance/8.4.0/communitytoolkit.highperformance.nuspec", Nuspec("CommunityToolkit.HighPerformance", """<license type="expression">MIT</license>"""));

        IReadOnlyList<NuGetPackage> read = NuGetAssets.Read(Assets());

        Assert.Equal(["Acme.Bare", "Acme.Native", "Acme.Own", "Acme.Url", "CommunityToolkit.HighPerformance"], read.Select(package => package.Id));
        NuGetPackage toolkit = read[^1];
        Assert.Equal(("8.4.0", Path.Combine(_root, "packages", "communitytoolkit.highperformance/8.4.0")), (toolkit.Version, toolkit.Folder));
        Assert.Equal(["CommunityToolkit.HighPerformance"], toolkit.Assemblies);
        Assert.Empty(read[1].Assemblies);
        Assert.Null(read[0].Folder);

        // A build for no runtime of its own: the one target there is.
        Assert.Equal(["Acme.Anywhere"], NuGetAssets.Read(Assets(specific: false)).Select(package => package.Id));
        Assert.Throws<FormatException>(() => NuGetAssets.Read("""{ "version": 3 }"""));
    }

    /// <summary>
    /// What NativeAOT warned of an assembly, trimming it or compiling it ahead of time, is a note
    /// each, naming the NuGet package it is of, both said once; what it warned of the game's own code
    /// is no note here.
    /// </summary>
    [Fact]
    public void WhatNativeAotWarnedOfAPackageIsANote()
    {
        IReadOnlyList<NuGetPackage> packages = [new NuGetPackage("Newtonsoft.Json", "13.0.3", null, ["Newtonsoft.Json"])];

        // As a publish of a game using Newtonsoft.Json writes them, the .NET it reaches warned of too.
        const string Output = """
            C:\Users\Me\.nuget\packages\newtonsoft.json\13.0.3\lib\net6.0\Newtonsoft.Json.dll : warning IL2104: Assembly 'Newtonsoft.Json' produced trim warnings. For more information see https://aka.ms/il2104 [C:\g\Game.csproj]
            C:\Users\Me\.nuget\packages\newtonsoft.json\13.0.3\lib\net6.0\Newtonsoft.Json.dll : warning IL3053: Assembly 'Newtonsoft.Json' produced AOT analysis warnings. [C:\g\Game.csproj]
            C:\Users\Me\.nuget\packages\microsoft.netcore.app.runtime.nativeaot.win-x64\10.0.11\runtimes\win-x64\lib\net10.0\Microsoft.CSharp.dll : warning IL3053: Assembly 'Microsoft.CSharp' produced AOT analysis warnings. [C:\g\Game.csproj]
            C:\Users\Me\.nuget\packages\newtonsoft.json\13.0.3\lib\net6.0\Newtonsoft.Json.dll : warning IL2104: Assembly 'Newtonsoft.Json' produced trim warnings. [C:\g\Game.csproj]
            ILC : AOT analysis warning IL3053: Assembly 'Stray' produced AOT analysis warnings.
            C:\g\Game.cs(3,5): Trim analysis warning IL2026: Using member 'Load' which has 'RequiresUnreferencedCodeAttribute'
            """;

        Assert.Equal(
            [
                "Microsoft.CSharp, a part of .NET the game's code reaches, may not work in the built game: NativeAOT cannot vouch for compiling it ahead of time (IL3053), so try what of it the game uses in the built game",
                "Newtonsoft.Json 13.0.3, a NuGet package the game uses, may not work in the built game: NativeAOT cannot vouch for trimming it or compiling it ahead of time (IL2104, IL3053), so try what of it the game uses in the built game",
                "Stray, which the game carries, may not work in the built game: NativeAOT cannot vouch for compiling it ahead of time (IL3053), so try what of it the game uses in the built game",
            ],
            NuGetAssets.Warned(Output, packages));
        Assert.Empty(NuGetAssets.Warned("Build succeeded.", packages));
    }

    /// <summary>
    /// Each package's notice is its license as its nuspec says it - an expression, a file of its own, or
    /// a URL - and the license files it ships, the one it names among them; the standard text of its
    /// license, under its authors, where it ships none; and where it comes from.
    /// </summary>
    [Fact]
    public void APackagesNoticeIsWhatItsNuspecSaysAndWhatItShips()
    {
        Write("packages/communitytoolkit.highperformance/8.4.0/communitytoolkit.highperformance.nuspec", Nuspec("CommunityToolkit.HighPerformance", """<license type="expression">MIT</license>""", "Microsoft"));
        Write("packages/communitytoolkit.highperformance/8.4.0/License.md", "The toolkit's MIT license");
        Write("packages/communitytoolkit.highperformance/8.4.0/ThirdPartyNotices.txt", "What the toolkit carries");
        Write("packages/communitytoolkit.highperformance/8.4.0/communitytoolkit.highperformance.8.4.0.nupkg", "not a license");
        Write("packages/acme.bare/1.0.0/acme.bare.nuspec", Nuspec("Acme.Bare", """<license type="expression">MIT</license>""", project: null));
        Write("packages/acme.own/2.0.0/acme.own.nuspec", Nuspec("Acme.Own", """<license type="file">docs/EULA.txt</license>"""));
        Write("packages/acme.own/2.0.0/docs/EULA.txt", "Acme's own terms");
        Write("packages/acme.url/1.0.0/acme.url.nuspec", Nuspec("Acme.Url", "<licenseUrl>https://acme.example/terms</licenseUrl>", project: null));

        Dictionary<string, ThirdPartyNotice> notices = ThirdPartyNotices.FromNuGet(NuGetAssets.Read(Assets())).ToDictionary(notice => notice.Name);

        ThirdPartyNotice toolkit = notices["CommunityToolkit.HighPerformance"];
        Assert.Equal(("8.4.0", "MIT", "https://acme.example"), (toolkit.Version, toolkit.License, toolkit.Url));
        Assert.Equal(["The toolkit's MIT license", "What the toolkit carries"], toolkit.Texts);

        ThirdPartyNotice bare = notices["Acme.Bare"];
        Assert.StartsWith("MIT License", Assert.Single(bare.Texts), StringComparison.Ordinal);
        Assert.Contains("Acme Games", bare.Texts[0], StringComparison.Ordinal);
        Assert.Null(bare.Url);

        ThirdPartyNotice own = notices["Acme.Own"];
        Assert.Equal(("its own license", "Acme's own terms"), (own.License, Assert.Single(own.Texts)));

        ThirdPartyNotice url = notices["Acme.Url"];
        Assert.Equal(("as https://acme.example/terms says", "https://acme.example/terms"), (url.License, url.Url));
        Assert.Equal("Its package ships no license text. Its license is as https://acme.example/terms says.", Assert.Single(url.Texts));

        ThirdPartyNotice native = notices["Acme.Native"];
        Assert.Equal("unknown", native.License);
    }
}
