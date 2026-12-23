using System.Collections.Concurrent;
using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Install Web Build Support: each tool's release downloaded, checked against the SHA-256 it was
/// released with and unpacked into a folder of its version, which is what the web build looks for.
/// </summary>
public sealed class WebBuildSupportTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "abyss-web-support-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // Nothing was installed.
        }
    }

    /// <summary>
    /// Each tool is downloaded, checked and unpacked: the archive's one folder becomes the tool's,
    /// nothing half made is left beside it, and rustup's step comes last, once all of them are in.
    /// </summary>
    [Fact]
    public async Task EachToolIsCheckedAndUnpackedIntoTheFolderOfItsVersion()
    {
        var releases = new Releases();
        WebTool alpha = releases.Add("alpha", "alpha-1.0-x86_64", "bin/alpha.exe");
        WebTool beta = releases.Add("beta", "beta-2.0-x86_64", "beta.exe");
        var said = new List<WebBuildSupportProgress>();
        bool added = false;

        await WebBuildSupport.Install(new HttpClient(releases), _folder, [alpha, beta], _ =>
        {
            added = Directory.Exists(Path.Combine(_folder, alpha.Folder)) && Directory.Exists(Path.Combine(_folder, beta.Folder));
            return Task.CompletedTask;
        }, new Said(said), CancellationToken.None);

        Assert.Equal("alpha's own", File.ReadAllText(Path.Combine(_folder, "alpha-1", "bin", "alpha.exe")));
        Assert.Equal("beta's own", File.ReadAllText(Path.Combine(_folder, "beta-1", "beta.exe")));
        Assert.Equal(["alpha-1", "beta-1"], Directory.GetFileSystemEntries(_folder).Select(entry => Path.GetFileName(entry)).Order());
        Assert.True(added);
        Assert.Contains(said, each => each.Doing.StartsWith("Downloading alpha", StringComparison.Ordinal));
        Assert.Equal(1f, said[^1].Fraction);
    }

    /// <summary>A download that is not the archive released is refused, and leaves nothing behind: no tool, no download, and rustup's step not taken.</summary>
    [Fact]
    public async Task ADownloadThatIsNotTheOneReleasedIsRefusedAndLeavesNothing()
    {
        var releases = new Releases();
        WebTool alpha = releases.Add("alpha", "alpha-1.0-x86_64", "bin/alpha.exe") with { Sha256 = new string('0', 64) };
        bool added = false;

        InvalidDataException refused = await Assert.ThrowsAsync<InvalidDataException>(() => WebBuildSupport.Install(new HttpClient(releases), _folder, [alpha], _ =>
        {
            added = true;
            return Task.CompletedTask;
        }, null, CancellationToken.None));

        Assert.Contains("is not the archive released", refused.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(_folder));
        Assert.False(added);
    }

    /// <summary>A tool whose folder is there already is not downloaded again: Install after one that failed halfway downloads what is left.</summary>
    [Fact]
    public async Task AToolInstalledAlreadyIsNotDownloadedAgain()
    {
        var releases = new Releases();
        WebTool alpha = releases.Add("alpha", "alpha-1.0-x86_64", "bin/alpha.exe");
        WebTool beta = releases.Add("beta", "beta-2.0-x86_64", "beta.exe");
        Directory.CreateDirectory(Path.Combine(_folder, alpha.Folder));

        await WebBuildSupport.Install(new HttpClient(releases), _folder, [alpha, beta], _ => Task.CompletedTask, null, CancellationToken.None);

        Assert.Equal([beta.Download], releases.Asked);
        Assert.True(File.Exists(Path.Combine(_folder, beta.Folder, "beta.exe")));
    }

    /// <summary>
    /// What it installs is what a web build looks for: each tool's folder named by the versions
    /// Abyss.Web.targets names, and wasm-bindgen at the version the engine's crates are built with,
    /// as its command line must be the same one; each from its own releases, as a .tar.gz.
    /// </summary>
    [Fact]
    public void TheVersionsAreTheOnesTheWebBuildAndTheEngineUse()
    {
        string repository = Repository();
        string targets = File.ReadAllText(Path.Combine(repository, "dotnet", "build", "Abyss.Web.targets"));
        Assert.Contains($"<AbyssWebSdkVersion>{WebBuildSupport.WasiSdkVersion}</AbyssWebSdkVersion>", targets, StringComparison.Ordinal);
        Assert.Contains($"<AbyssWebBindgenVersion>{WebBuildSupport.WasmBindgenVersion}</AbyssWebBindgenVersion>", targets, StringComparison.Ordinal);
        Assert.Contains($"<AbyssWebBinaryenVersion>{WebBuildSupport.BinaryenVersion}</AbyssWebBinaryenVersion>", targets, StringComparison.Ordinal);
        Assert.Contains($"'$(AbyssWebCompiler)' == ''\">{WebBuildSupport.CompilerVersion}</AbyssWebCompiler>", targets, StringComparison.Ordinal);
        Assert.Contains("$(_AbyssWebTools)wasi-sdk-$(AbyssWebSdkVersion)", targets, StringComparison.Ordinal);
        Assert.Contains("$(_AbyssWebTools)wasm-bindgen-$(AbyssWebBindgenVersion)", targets, StringComparison.Ordinal);
        Assert.Contains("$(_AbyssWebTools)binaryen-$(AbyssWebBinaryenVersion)", targets, StringComparison.Ordinal);

        string locked = File.ReadAllText(Path.Combine(repository, "rust", "Cargo.lock"));
        Assert.Matches($"name = \"wasm-bindgen\"\\r?\\nversion = \"{Regex.Escape(WebBuildSupport.WasmBindgenVersion)}\"", locked);

        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
        {
            Assert.Empty(WebBuildSupport.Tools);
            return;
        }

        Assert.Equal(
            [$"wasi-sdk-{WebBuildSupport.WasiSdkVersion}", $"wasm-bindgen-{WebBuildSupport.WasmBindgenVersion}", $"binaryen-{WebBuildSupport.BinaryenVersion}"],
            WebBuildSupport.Tools.Select(tool => tool.Folder));
        Assert.All(WebBuildSupport.Tools, tool =>
        {
            Assert.Equal("https", tool.Download.Scheme);
            Assert.Equal("github.com", tool.Download.Host);
            Assert.EndsWith(".tar.gz", tool.Download.AbsolutePath, StringComparison.Ordinal);
            Assert.Matches("^[0-9a-f]{64}$", tool.Sha256);
            Assert.True(tool.Size > 0);
        });
    }

    /// <summary>
    /// An editor built here in Release gives the engine's packages their web libraries as it gives
    /// them Android's: built from the same crates, into the same packages' native/wasi-wasm, with the
    /// WASI SDK Web Build Support installs. A library built once and left there lacks the entry points
    /// its package's C# gained since, and a web build of a game using the package fails to link.
    /// </summary>
    [Fact]
    public void AnEditorBuiltHereGivesTheEnginesPackagesTheirWebLibraries()
    {
        XDocument project = XDocument.Load(Path.Combine(Repository(), "dotnet", "src", "Abyss.Editor.App", "Abyss.Editor.App.csproj"));
        XElement Target(string name) => project.Root!.Elements("Target").Single(target => (string?)target.Attribute("Name") == name);
        static string[] Crates(XElement target) =>
            [.. target.Elements("Exec").SelectMany(exec => Regex.Matches((string)exec.Attribute("Command")!, @"-p (\S+)")).Select(match => match.Groups[1].Value).Order()];
        static string[] Filled(XElement target, string runtime) =>
            [.. target.Elements("Copy")
                .Select(copy => Regex.Match((string?)copy.Attribute("DestinationFolder") ?? string.Empty, @"^\$\(AbyssEnginePackages\)(abyss\.[a-z0-9.]+)\\native\\" + Regex.Escape(runtime) + "$"))
                .Where(match => match.Success)
                .Select(match => match.Groups[1].Value)
                .Order()];

        XElement android = Target("AbyssEngineAndroidNatives");
        XElement web = Target("AbyssEngineWebNatives");
        Assert.Contains("AbyssEngineWebNatives", ((string)Target("AbyssEnginePackages").Attribute("DependsOnTargets")!).Split(';'));
        Assert.Contains("'$(Configuration)' == 'Release'", (string)web.Attribute("Condition")!, StringComparison.Ordinal);
        Assert.NotEmpty(Crates(android));
        Assert.Equal(Crates(android), Crates(web));
        Assert.All(web.Elements("Exec"), exec => Assert.Contains("--release --target wasm32-wasip1", (string)exec.Attribute("Command")!, StringComparison.Ordinal));
        Assert.NotEmpty(Filled(android, "%(_AbyssAndroidTarget.Runtime)"));
        Assert.Equal(Filled(android, "%(_AbyssAndroidTarget.Runtime)"), Filled(web, "wasi-wasm"));

        Assert.Equal(WebBuildSupport.WasiSdkVersion, web.Descendants("_AbyssWasiSdkVersion").Single().Value);
        Assert.EndsWith(Path.Combine("AbyssEngine", "WebBuildSupport"), WebBuildSupport.Folder, StringComparison.Ordinal);
        Assert.Contains(web.Descendants("_AbyssWasiSdk"), sdk => sdk.Value == @"$(LOCALAPPDATA)\AbyssEngine\WebBuildSupport\wasi-sdk-$(_AbyssWasiSdkVersion)");
        Assert.Contains(web.Descendants("_AbyssWasiSdk"), sdk => sdk.Value == "$(HOME)/.local/share/AbyssEngine/WebBuildSupport/wasi-sdk-$(_AbyssWasiSdkVersion)");
    }

    private static string Repository()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("the repository was not found above " + AppContext.BaseDirectory);
    }

    /// <summary>What a progress said, kept in order as it was said.</summary>
    private sealed class Said(List<WebBuildSupportProgress> kept) : IProgress<WebBuildSupportProgress>
    {
        public void Report(WebBuildSupportProgress value)
        {
            lock (kept)
            {
                kept.Add(value);
            }
        }
    }

    /// <summary>A tool's releases: each a .tar.gz of one folder holding one file, made here, served by its address.</summary>
    private sealed class Releases : HttpMessageHandler
    {
        private readonly ConcurrentDictionary<Uri, byte[]> _archives = new();

        /// <summary>The addresses asked for, in order.</summary>
        public ConcurrentQueue<Uri> Asked { get; } = new();

        /// <summary>A tool released as an archive of <paramref name="inside"/>, a folder holding <paramref name="file"/>, which says it is the tool's own.</summary>
        public WebTool Add(string name, string inside, string file)
        {
            using var made = new MemoryStream();
            using (var zipped = new GZipStream(made, CompressionLevel.Fastest, leaveOpen: true))
            using (var tar = new TarWriter(zipped, TarEntryFormat.Pax, leaveOpen: true))
            {
                tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, inside + "/"));
                string[] parts = file.Split('/');
                for (int depth = 1; depth < parts.Length; depth++)
                {
                    tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, $"{inside}/{string.Join('/', parts[..depth])}/"));
                }

                byte[] contents = Encoding.UTF8.GetBytes($"{name}'s own");
                tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, $"{inside}/{file}") { DataStream = new MemoryStream(contents) });
            }

            byte[] archive = made.ToArray();
            var address = new Uri($"https://github.com/{name}/releases/download/{inside}.tar.gz");
            _archives[address] = archive;
            return new WebTool(name, $"{name}-1", address, Convert.ToHexStringLower(SHA256.HashData(archive)), archive.Length);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Enqueue(request.RequestUri!);
            return Task.FromResult(_archives.TryGetValue(request.RequestUri!, out byte[]? archive)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(archive) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
