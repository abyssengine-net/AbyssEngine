using System.ComponentModel;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Abyss.Editor.ViewModels;

/// <summary>A tool Web Build Support installs: one release's archive for this system, unpacked into a folder of its own.</summary>
/// <param name="Name">What it is called, as Build Settings says it: <c>the WASI SDK</c>.</param>
/// <param name="Folder">
/// Its folder under <see cref="WebBuildSupport.Folder"/>, named by its version as
/// <c>dotnet/build/Abyss.Web.targets</c> names it, so engines wanting other versions each find theirs.
/// </param>
/// <param name="Download">The archive: a <c>.tar.gz</c> of one folder, from the tool's own releases.</param>
/// <param name="Sha256">The archive's SHA-256 in hexadecimal; a download that is not it is refused.</param>
/// <param name="Size">How many bytes the archive is.</param>
public sealed record WebTool(string Name, string Folder, Uri Download, string Sha256, long Size);

/// <summary>How far Install Web Build Support has come: what it is doing, and how much of what it downloads has come, from 0 to 1.</summary>
public sealed record WebBuildSupportProgress(string Doing, float Fraction);

/// <summary>
/// What building a game for the web needs beyond a desktop's tools, installed once per computer:
/// the WASI SDK, at the version .NET's compiler for WebAssembly is built against; wasm-bindgen, at
/// the version the engine's crates call the browser through; and Binaryen's wasm-opt, which makes a
/// module smaller; and Rust's WebAssembly target, which rustup adds. <c>dotnet/build/Abyss.Web.targets</c>
/// is given <see cref="Folder"/> and finds each in its folder there (<see cref="WebTool.Folder"/>).
/// </summary>
/// <remarks>
/// Each tool is its release's own archive for Windows or Linux on x64, the systems .NET's compiler
/// for WebAssembly runs on, checked against the SHA-256 it was released with, and put in its folder
/// whole once it is unpacked: a folder there is a tool installed.
/// </remarks>
public static class WebBuildSupport
{
    /// <summary>The WASI SDK's version: the one NativeAOT-LLVM, .NET's compiler for WebAssembly, is built against.</summary>
    public const string WasiSdkVersion = "29.0";

    /// <summary>wasm-bindgen's version: the engine's crates' (<c>rust/Cargo.lock</c>), as its command line must be the same one.</summary>
    public const string WasmBindgenVersion = "0.2.128";

    /// <summary>Binaryen's version.</summary>
    public const string BinaryenVersion = "133";

    /// <summary>The Rust target the engine is built for in a browser, which rustup adds.</summary>
    public const string RustTarget = "wasm32-unknown-unknown";

    /// <summary>NativeAOT-LLVM's version, the compiler a game's C# is compiled to WebAssembly by: a NuGet package the build restores, not installed here.</summary>
    public const string CompilerVersion = "10.0.0-rc.1.26357.1";

    // First, as the tools below are made of them.

    /// <summary>The archives' SHA-256 and sizes for Windows on x64, as released.</summary>
    private static readonly (string Sha256, long Size)[] Windows =
    [
        ("6c19b820577486f00332ad8d04ac506da67b0892316b8d485371a58cbf216dee", 535368492),
        ("8fd8e2165da16b21ee3f5efd19e7f97d8d27cb7832f54edaef4b18e830283ec0", 7802241),
        ("17a2cbeac6b5693c5fbafab3838d3c65fd9c1eb38b05f5baec6c657e8c84995b", 111045528),
    ];

    /// <summary>The archives' SHA-256 and sizes for Linux on x64, as released.</summary>
    private static readonly (string Sha256, long Size)[] Linux =
    [
        ("87d1d1a2879d139cdc624b968efad3d4a97b8078cdff95e63ac88ecafd1a0171", 119441678),
        ("b51f0208fdff83515a787bd8ab9ac5865ed84dabb66d0c709957bb59793c645f", 11644901),
        ("2dc9c7813f5375db93d96ead4b78222fcc3e2677bbb832297af4797782a37489", 111200018),
    ];

    private static readonly HttpClient s_downloads = new() { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>Where they are: with the editor's other files for this user.</summary>
    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AbyssEngine", "WebBuildSupport");

    /// <summary>The tools for this system: Windows' or Linux's; none on a Mac, which builds no web game.</summary>
    public static IReadOnlyList<WebTool> Tools { get; } = OperatingSystem.IsWindows() ? For("x86_64-windows", "x86_64-pc-windows-msvc", "x86_64-windows", Windows)
        : OperatingSystem.IsLinux() ? For("x86_64-linux", "x86_64-unknown-linux-musl", "x86_64-linux", Linux)
        : [];

    /// <summary>How many bytes Install downloads, every tool's archive.</summary>
    public static long DownloadSize => Tools.Sum(tool => tool.Size);

    /// <summary>Whether every tool is installed: its folder there, which is put there whole once it is unpacked.</summary>
    public static bool Installed => Tools.Count > 0 && Tools.All(tool => Directory.Exists(Path.Combine(Folder, tool.Folder)));

    /// <summary>
    /// Downloads each tool not installed yet, checks it, unpacks it into its folder, and has rustup
    /// add Rust's WebAssembly target, saying how far it has come as it goes.
    /// </summary>
    /// <exception cref="HttpRequestException">A download could not be made.</exception>
    /// <exception cref="InvalidDataException">A download was not the archive released.</exception>
    /// <exception cref="IOException">A tool could not be written, or rustup could not add the target.</exception>
    /// <exception cref="OperationCanceledException">It was told to stop; what was half done is gone.</exception>
    public static Task Install(IProgress<WebBuildSupportProgress>? progress, CancellationToken stop) => Install(s_downloads, Folder, Tools, AddRustTarget, progress, stop);

    /// <summary>
    /// Downloads <paramref name="tools"/> into <paramref name="folder"/> with <paramref name="http"/>,
    /// each checked and unpacked, then does <paramref name="afterwards"/>: rustup adding the target.
    /// See <see cref="Install(IProgress{WebBuildSupportProgress}?, CancellationToken)"/>.
    /// </summary>
    public static async Task Install(HttpClient http, string folder, IReadOnlyList<WebTool> tools, Func<CancellationToken, Task> afterwards, IProgress<WebBuildSupportProgress>? progress, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(afterwards);

        Directory.CreateDirectory(folder);
        long total = Math.Max(1, tools.Sum(tool => tool.Size));
        long before = 0;
        foreach (WebTool tool in tools)
        {
            string installed = Path.Combine(folder, tool.Folder);
            if (Directory.Exists(installed))
            {
                before += tool.Size;
                continue;
            }

            string archive = installed + ".tar.gz.part";
            string unpacking = installed + ".unpacking";
            try
            {
                await Download(http, tool, archive, got => progress?.Report(new WebBuildSupportProgress(
                    $"Downloading {tool.Name} · {got / 1048576} of {tool.Size / 1048576} MB", (before + got) / (float)total)), stop).ConfigureAwait(false);

                progress?.Report(new WebBuildSupportProgress($"Unpacking {tool.Name}", (before + tool.Size) / (float)total));
                if (Directory.Exists(unpacking))
                {
                    Directory.Delete(unpacking, recursive: true);
                }

                await using (FileStream file = File.OpenRead(archive))
                await using (var unzipped = new GZipStream(file, CompressionMode.Decompress))
                {
                    Directory.CreateDirectory(unpacking);
                    await TarFile.ExtractToDirectoryAsync(unzipped, unpacking, overwriteFiles: false, stop).ConfigureAwait(false);
                }

                // The archive's one folder, put in place whole: a folder there is a tool installed.
                string[] folders = Directory.GetDirectories(unpacking);
                Directory.Move(folders.Length == 1 && Directory.GetFiles(unpacking).Length == 0 ? folders[0] : unpacking, installed);
            }
            finally
            {
                File.Delete(archive);
                if (Directory.Exists(unpacking))
                {
                    Directory.Delete(unpacking, recursive: true);
                }
            }

            before += tool.Size;
        }

        progress?.Report(new WebBuildSupportProgress($"Adding Rust's {RustTarget} target", 1f));
        await afterwards(stop).ConfigureAwait(false);
    }

    /// <summary>Downloads a tool's archive to a file, its SHA-256 checked as it comes; a download that is not the one released is deleted.</summary>
    private static Task Download(HttpClient http, WebTool tool, string archive, Action<long> came, CancellationToken stop) =>
        Download(http, tool.Name, tool.Download, tool.Sha256, archive, came, stop);

    /// <summary>
    /// Downloads <paramref name="name"/>'s archive from <paramref name="from"/> to a file, its SHA-256
    /// checked against <paramref name="sha256"/> as it comes, saying how many bytes have come.
    /// </summary>
    /// <exception cref="InvalidDataException">What came is not the archive released.</exception>
    internal static async Task Download(HttpClient http, string name, Uri from, string sha256, string archive, Action<long> came, CancellationToken stop, HashAlgorithmName? algorithm = null)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(came);
        HashAlgorithmName hashed = algorithm ?? HashAlgorithmName.SHA256;

        using HttpResponseMessage response = await http.GetAsync(from, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        using var hash = IncrementalHash.CreateHash(hashed);
        await using (Stream body = await response.Content.ReadAsStreamAsync(stop).ConfigureAwait(false))
        await using (FileStream file = File.Create(archive))
        {
            byte[] buffer = new byte[1 << 16];
            long got = 0;
            int read;
            while ((read = await body.ReadAsync(buffer, stop).ConfigureAwait(false)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, read), stop).ConfigureAwait(false);
                hash.AppendData(buffer, 0, read);
                got += read;
                came(got);
            }
        }

        string found = Convert.ToHexStringLower(hash.GetHashAndReset());
        if (!string.Equals(found, sha256, StringComparison.OrdinalIgnoreCase))
        {
            string said = hashed == HashAlgorithmName.SHA1 ? "SHA-1" : "SHA-256";
            throw new InvalidDataException($"{name} downloaded from {from} is not the archive released: its {said} is {found}, not {sha256}");
        }
    }

    /// <summary><c>rustup target add wasm32-unknown-unknown</c>, which the engine is built for in a browser; nothing where it is added already.</summary>
    public static Task AddRustTarget(CancellationToken stop) => AddRustTarget(RustTarget, stop);

    /// <summary>
    /// <c>rustup target add</c> a target the engine is built for, to the toolchain a game's Rust is
    /// built with (<see cref="AndroidBuildSupport.RustToolchain"/>), not the machine's default, which
    /// may be another; nothing where it is added already.
    /// </summary>
    /// <exception cref="IOException">rustup could not be started, or could not add it.</exception>
    internal static async Task AddRustTarget(string target, CancellationToken stop)
    {
        string home = Environment.GetEnvironmentVariable("CARGO_HOME") is { Length: > 0 } set
            ? set
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cargo");
        string rustup = Path.Combine(home, "bin", OperatingSystem.IsWindows() ? "rustup.exe" : "rustup");
        var start = new ProcessStartInfo(File.Exists(rustup) ? rustup : "rustup")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in RustTargetAdd(target))
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using Process added = Process.Start(start) ?? throw new IOException("rustup could not be started");
            Task<string> errors = added.StandardError.ReadToEndAsync(stop);
            _ = added.StandardOutput.ReadToEndAsync(stop);
            await added.WaitForExitAsync(stop).ConfigureAwait(false);
            if (added.ExitCode != 0)
            {
                throw new IOException($"rustup could not add Rust's {target} target: {(await errors.ConfigureAwait(false)).Trim()}");
            }
        }
        catch (Win32Exception missing)
        {
            throw new IOException($"rustup, which adds Rust's {target} target, could not be started: {missing.Message}. Rust is installed from https://rustup.rs", missing);
        }
    }

    /// <summary>What rustup is asked to add a target with.</summary>
    internal static string[] RustTargetAdd(string target) => ["target", "add", target, "--toolchain", AndroidBuildSupport.RustToolchain];

    /// <summary>The three tools of a system, by the names their releases give it.</summary>
    private static WebTool[] For(string wasiSdk, string wasmBindgen, string binaryen, (string Sha256, long Size)[] archives) =>
    [
        new("the WASI SDK", $"wasi-sdk-{WasiSdkVersion}",
            new Uri($"https://github.com/WebAssembly/wasi-sdk/releases/download/wasi-sdk-{WasiSdkVersion.Split('.')[0]}/wasi-sdk-{WasiSdkVersion}-{wasiSdk}.tar.gz"),
            archives[0].Sha256, archives[0].Size),
        new("wasm-bindgen", $"wasm-bindgen-{WasmBindgenVersion}",
            new Uri($"https://github.com/wasm-bindgen/wasm-bindgen/releases/download/{WasmBindgenVersion}/wasm-bindgen-{WasmBindgenVersion}-{wasmBindgen}.tar.gz"),
            archives[1].Sha256, archives[1].Size),
        new("Binaryen", $"binaryen-{BinaryenVersion}",
            new Uri($"https://github.com/WebAssembly/binaryen/releases/download/version_{BinaryenVersion}/binaryen-version_{BinaryenVersion}-{binaryen}.tar.gz"),
            archives[2].Sha256, archives[2].Size),
    ];
}
