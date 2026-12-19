using System.Reflection;
using System.Text;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>One piece of software a built game carries, the license it is used under, and that license's text as it ships it.</summary>
/// <param name="Name">What it is called: a crate's name, or <c>.NET runtime</c>.</param>
/// <param name="Version">Its version.</param>
/// <param name="License">Its license, as it names it: an SPDX expression, <c>MIT OR Apache-2.0</c>.</param>
/// <param name="Url">Where it comes from, or null.</param>
/// <param name="Texts">The texts of its license and its notices, as its package ships them; a standard text where it ships none.</param>
public sealed record ThirdPartyNotice(string Name, string Version, string License, string? Url, IReadOnlyList<string> Texts);

/// <summary>
/// The other people's code a built game contains, and the notices their licenses require:
/// <c>THIRD-PARTY-NOTICES.txt</c>, written beside the executable, which it does not change.
/// </summary>
/// <remarks>
/// <para>
/// It covers every crate Cargo links into the player (<see cref="FromCargo"/>): the player's code
/// dependencies for the game's target according to <c>cargo metadata</c>, without build-script and
/// test dependencies and procedural macros (which run at compile time and are not linked), and
/// without the player's and the game's own crates. Each comes with the license files its package
/// ships; the engine's crates, which ship none, with the engine's license found above them; and any
/// other crate that ships none with the standard text of its license, which the editor carries.
/// </para>
/// <para>
/// It also covers the .NET runtime (<see cref="DotNet"/>), linked in since the game's C# is compiled
/// ahead of time, with its MIT license and the notices its NativeAOT package ships; the sources of the
/// packages' native libraries (<see cref="FromPackages"/>), as each package's manifest names them,
/// with their license files; Roboto (<see cref="Roboto"/>), the default UI font compiled into the
/// engine, with its SIL Open Font License; and the licenses of the game's own and its packages'
/// assets (<see cref="FromAssets"/>), each text file imported as a license (<see cref="TextImport"/>),
/// listed after the software under what it covers.
/// </para>
/// <para>
/// Each text is written once (<see cref="Compose"/>): a list of every component and its license, then
/// each text with what ships it, so the Apache license two hundred crates carry appears once.
/// Player's Third-Party Notices option leaves the file out.
/// </para>
/// </remarks>
public static class ThirdPartyNotices
{
    /// <summary>What the file beside the executable is called.</summary>
    public const string FileName = "THIRD-PARTY-NOTICES.txt";

    /// <summary>The target a game is built for, the platform the editor runs on's: what Cargo is asked about.</summary>
    public static string Target => GamePlatform.Host.Target;

    /// <summary>The same target as .NET names it, which a package's native libraries are kept by.</summary>
    public static string Runtime => GamePlatform.Host.Runtime;

    /// <summary>How big a license file is read, at most: a notices file is text, and anything larger is not one.</summary>
    private const int Largest = 256 * 1024;

    /// <summary>How many folders above a crate of the engine's own its license is looked for in.</summary>
    private const int Above = 3;

    private const string Rule = "================================================================================";

    /// <summary>
    /// The crates <c>cargo metadata --format-version 1</c> of the player's crate says are linked into it,
    /// each with its license texts, in order of their names.
    /// </summary>
    /// <param name="json">What <c>cargo metadata</c> wrote.</param>
    /// <param name="target">
    /// The target it was asked about with <c>--filter-platform</c>, whose conditions say which of a
    /// crate's dependencies are built; null to take every one as built.
    /// </param>
    /// <param name="engine">
    /// Whether the engine's own crates, from no registry, are listed: a game carries them as it carries
    /// anybody's, and the editor is them.
    /// </param>
    /// <exception cref="FormatException">It is not what <c>cargo metadata</c> writes.</exception>
    public static IReadOnlyList<ThirdPartyNotice> FromCargo(string json, RustCfg? target = null, bool engine = true)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            var packages = root.GetProperty("packages").EnumerateArray().ToDictionary(package => package.GetProperty("id").GetString()!, package => package.Clone());
            JsonElement resolve = root.GetProperty("resolve");
            var nodes = resolve.GetProperty("nodes").EnumerateArray().ToDictionary(node => node.GetProperty("id").GetString()!, node => node.Clone());
            string top = resolve.GetProperty("root").GetString() ?? throw new FormatException("it names no crate it was asked about");

            // The player, the game's library's crate and the game's own crate in it, each named `game`
            // by the one before, are the game's code, not anybody else's; its packages' crates are
            // their makers'.
            var own = new HashSet<string>(StringComparer.Ordinal) { top };
            for (JsonElement? at = nodes[top]; at is { } node;)
            {
                string? below = node.GetProperty("deps").EnumerateArray()
                    .Where(dependency => dependency.GetProperty("name").GetString() == "game")
                    .Select(dependency => dependency.GetProperty("pkg").GetString())
                    .FirstOrDefault();
                at = below is not null && own.Add(below) && nodes.TryGetValue(below, out JsonElement next) ? next : null;
            }

            var linked = new HashSet<string>(StringComparer.Ordinal);
            var waiting = new Queue<string>([top]);
            while (waiting.TryDequeue(out string? id))
            {
                if (!linked.Add(id) || !nodes.TryGetValue(id, out JsonElement node))
                {
                    continue;
                }

                foreach (JsonElement dependency in node.GetProperty("deps").EnumerateArray())
                {
                    // Code, not a build script's or a test's: a kind of null is a normal dependency, for
                    // the target where its own holds, as one a test wants for every target keeps it listed.
                    if (dependency.GetProperty("dep_kinds").EnumerateArray().Any(kind => kind.GetProperty("kind").ValueKind == JsonValueKind.Null
                        && (target is null || target.Holds(kind.TryGetProperty("target", out JsonElement only) && only.ValueKind == JsonValueKind.String ? only.GetString() : null))))
                    {
                        waiting.Enqueue(dependency.GetProperty("pkg").GetString()!);
                    }
                }
            }

            List<ThirdPartyNotice> notices = [];
            foreach (string id in linked.Where(id => !own.Contains(id)))
            {
                JsonElement package = packages[id];
                if (package.GetProperty("targets").EnumerateArray().Any(target => target.GetProperty("kind").EnumerateArray().Any(kind => kind.GetString() == "proc-macro")))
                {
                    continue;
                }

                bool local = package.GetProperty("source").ValueKind == JsonValueKind.Null;
                if (local && !engine)
                {
                    continue;
                }

                string name = package.GetProperty("name").GetString()!;
                string version = package.GetProperty("version").GetString()!;
                string license = Text(package, "license") ?? (Text(package, "license_file") is null ? "unknown" : "its own license");
                string manifest = package.GetProperty("manifest_path").GetString()!;
                string? url = Text(package, "repository") ?? Text(package, "homepage");

                List<string> texts = Licenses(Path.GetDirectoryName(manifest)!, Text(package, "license_file"), local ? Above : 0);
                if (texts.Count == 0)
                {
                    // The license of what it vendors, and its own license's standard text for its own code.
                    string authors = string.Join(", ", package.TryGetProperty("authors", out JsonElement named) ? named.EnumerateArray().Select(author => author.GetString()) : []);
                    texts = [.. Vendored(Path.GetDirectoryName(manifest)!), .. Standard(license, authors.Length > 0 ? authors : $"the authors of {name}")];
                }

                notices.Add(new ThirdPartyNotice(name, version, license, url, texts));
            }

            return [.. notices.OrderBy(notice => notice.Name, StringComparer.OrdinalIgnoreCase).ThenBy(notice => notice.Version, StringComparer.Ordinal)];
        }
        catch (Exception refused) when (refused is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new FormatException($"it is not what cargo metadata writes: {refused.Message}", refused);
        }
    }

    /// <summary>
    /// The NuGet packages a game's build put into it (<see cref="NuGetAssets.Read"/>), each with the
    /// license its nuspec names and the license files it ships - the file its nuspec names, and a
    /// LICENSE or a THIRD-PARTY-NOTICES beside it - or the standard text of its license where it ships
    /// none, in order of their ids.
    /// </summary>
    /// <param name="packages">What the build restored, each where NuGet keeps it.</param>
    public static IReadOnlyList<ThirdPartyNotice> FromNuGet(IReadOnlyList<NuGetPackage> packages)
    {
        ArgumentNullException.ThrowIfNull(packages);

        List<ThirdPartyNotice> notices = [];
        foreach (NuGetPackage package in packages)
        {
            (string license, string? file, string? url, string authors) = Nuspec(package.Folder);
            List<string> texts = package.Folder is null ? [] : Licenses(package.Folder, file, 0);
            if (texts.Count == 0)
            {
                texts = Standard(license, authors.Length > 0 ? authors : $"the authors of {package.Id}");
            }

            notices.Add(new ThirdPartyNotice(package.Id, package.Version, license, url, texts));
        }

        return [.. notices.OrderBy(notice => notice.Name, StringComparer.OrdinalIgnoreCase).ThenBy(notice => notice.Version, StringComparer.Ordinal)];
    }

    /// <summary>
    /// What a game's packages' native libraries are built from, as their manifests name it
    /// (<see cref="PackageManifest.Native"/>), for each package with a library for
    /// <paramref name="runtime"/> - the one a built game's are - which the build puts beside it:
    /// each with the license file the package carries for it, or its license's standard text, in
    /// order of their names.
    /// </summary>
    /// <param name="packages">The game's packages.</param>
    /// <param name="runtime">The runtime the game is built for: <c>win-x64</c>.</param>
    public static IReadOnlyList<ThirdPartyNotice> FromPackages(IReadOnlyList<InstalledPackage> packages, string runtime)
    {
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentException.ThrowIfNullOrEmpty(runtime);

        List<ThirdPartyNotice> notices = [];
        foreach (InstalledPackage package in packages.Where(package => Directory.Exists(Path.Combine(package.Folder, PackagePath.Native, runtime))))
        {
            foreach (PackageNativeSource source in package.Manifest.Native)
            {
                List<string> texts = source.LicenseFile is { } file && ReadFile(Path.Combine(package.Folder, file)) is { } text
                    ? [text]
                    : Standard(source.License, $"the authors of {source.Name}");
                notices.Add(new ThirdPartyNotice(source.Name, source.Version, source.License, source.Url, texts));
            }
        }

        return [.. notices.OrderBy(notice => notice.Name, StringComparer.OrdinalIgnoreCase).ThenBy(notice => notice.Version, StringComparer.Ordinal)];
    }

    /// <summary>
    /// The licenses of a game's own assets: each text file it, or a package of its, imports as a license
    /// (<see cref="AssetDatabase.Licenses"/>), under what it covers, with its license's name and where
    /// it comes from where they were typed, in order of what they cover; and each that could not be
    /// read, said for the build's notes.
    /// </summary>
    /// <param name="database">The game's assets.</param>
    public static (IReadOnlyList<ThirdPartyNotice> Assets, IReadOnlyList<string> Unread) FromAssets(AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);

        List<ThirdPartyNotice> assets = [];
        List<string> unread = [];
        foreach ((string path, TextImport license) in database.Licenses)
        {
            if (database.FileOf(path) is { } file && ReadFile(file) is { } text)
            {
                assets.Add(new ThirdPartyNotice(license.CoversFor(path), string.Empty, license.License, license.Url.Length > 0 ? license.Url : null, [text]));
            }
            else
            {
                unread.Add($"the license '{path}' is not in {FileName}: it could not be read, or is larger than {Largest / 1024} KB");
            }
        }

        return ([.. assets.OrderBy(asset => asset.Name, StringComparer.OrdinalIgnoreCase)], unread);
    }

    /// <summary>
    /// What a NuGet package's nuspec says of it: its license's SPDX expression, or that it has its own
    /// in a file it names; where it comes from; and who made it.
    /// </summary>
    private static (string License, string? File, string? Url, string Authors) Nuspec(string? folder)
    {
        string? path = folder is not null && Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.nuspec").FirstOrDefault() : null;
        if (path is null)
        {
            return ("unknown", null, null, string.Empty);
        }

        try
        {
            System.Xml.Linq.XElement? metadata = System.Xml.Linq.XDocument.Load(path).Root?.Elements().FirstOrDefault(element => element.Name.LocalName == "metadata");
            System.Xml.Linq.XElement? Element(string name) => metadata?.Elements().FirstOrDefault(element => element.Name.LocalName == name);
            string? Value(string name) => Element(name)?.Value.Trim() is { Length: > 0 } value ? value : null;

            System.Xml.Linq.XElement? given = Element("license");
            string? type = given?.Attribute("type")?.Value;
            string? said = given?.Value.Trim() is { Length: > 0 } text ? text : null;
            string license = type == "expression" && said is not null ? said
                : type == "file" ? "its own license"
                : Value("licenseUrl") is { } at ? $"as {at} says"
                : "unknown";
            string? url = Value("projectUrl") ?? Element("repository")?.Attribute("url")?.Value ?? Value("licenseUrl");
            return (license, type == "file" ? said : null, url, Value("authors") ?? string.Empty);
        }
        catch (Exception unread) when (unread is System.Xml.XmlException or IOException or UnauthorizedAccessException)
        {
            return ("unknown", null, null, string.Empty);
        }
    }

    /// <summary>
    /// Roboto, the font a game's interface is drawn in until it names its own, which the engine compiles
    /// into every game (<c>abyss_core::ui</c>): its SIL Open Font License, with the font's copyright.
    /// </summary>
    public static ThirdPartyNotice Roboto { get; } = new(
        "Roboto",
        "3.015",
        "OFL-1.1",
        "https://github.com/googlefonts/roboto-classic",
        [Resource("Abyss.Editor.ViewModels.Fonts.Roboto-OFL.txt") ?? throw new InvalidOperationException("Roboto's license is not in the editor.")]);

    /// <summary>
    /// Unicode CLDR's plural rules and number, date and duration formats, which the engine compiles into
    /// every game (<c>abyss_core::localization::plural</c> and <c>format</c>): the Unicode License v3, as
    /// CLDR's JSON release ships it.
    /// </summary>
    public static ThirdPartyNotice Cldr { get; } = new(
        "Unicode CLDR, plural rules and formats",
        "49",
        "Unicode-3.0",
        "https://github.com/unicode-org/cldr-json",
        [Resource("Abyss.Editor.ViewModels.Licenses.Cldr-LICENSE.txt") ?? throw new InvalidOperationException("CLDR's license is not in the editor.")]);

    /// <summary>
    /// The .NET runtime, as the game's executable carries it: its license, from the SDK's folder, and the
    /// notices of what it carries, from its NativeAOT package; null where neither can be found.
    /// </summary>
    /// <param name="dotnet">The .NET folder, where <c>LICENSE.txt</c> is.</param>
    /// <param name="packages">The NuGet packages folder.</param>
    /// <param name="version">The runtime's version, whose package's notices are read; the newest there is, where it has none.</param>
    public static ThirdPartyNotice? DotNet(string dotnet, string packages, Version version)
    {
        ArgumentNullException.ThrowIfNull(dotnet);
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentNullException.ThrowIfNull(version);

        string compiler = Path.Combine(packages, $"runtime.{Runtime}.microsoft.dotnet.ilcompiler");
        string wanted = version.ToString(3);
        string? folder = Directory.Exists(Path.Combine(compiler, wanted))
            ? Path.Combine(compiler, wanted)
            : Directory.Exists(compiler)
                ? Directory.EnumerateDirectories(compiler).OrderByDescending(found => Version.TryParse(Path.GetFileName(found), out Version? parsed) ? parsed : new Version()).FirstOrDefault()
                : null;

        List<string> texts = [];
        if (ReadFile(Path.Combine(dotnet, "LICENSE.txt")) is { } license)
        {
            texts.Add(license);
        }

        if (folder is not null && ReadFile(Path.Combine(folder, "THIRD-PARTY-NOTICES.TXT")) is { } notices)
        {
            texts.Add(notices);
        }

        return texts.Count == 0
            ? null
            : new ThirdPartyNotice(".NET runtime", folder is null ? wanted : Path.GetFileName(folder), "MIT", "https://github.com/dotnet/runtime", texts);
    }

    /// <summary>
    /// The .NET runtime as a game for the web carries it, compiled to WebAssembly with the game's C#
    /// by NativeAOT-LLVM: its license, from the SDK's folder, and the notices of what it carries, from
    /// the compiler's package for WebAssembly at <see cref="WebBuildSupport.CompilerVersion"/>; null
    /// where neither can be found.
    /// </summary>
    /// <param name="dotnet">The .NET folder, where <c>LICENSE.txt</c> is.</param>
    /// <param name="packages">The NuGet packages folder.</param>
    public static ThirdPartyNotice? DotNetForWeb(string dotnet, string packages)
    {
        ArgumentNullException.ThrowIfNull(dotnet);
        ArgumentNullException.ThrowIfNull(packages);

        string folder = Path.Combine(packages, $"runtime.{GamePlatform.Web.Runtime}.microsoft.dotnet.ilcompiler.llvm", WebBuildSupport.CompilerVersion);
        List<string> texts = [];
        if (ReadFile(Path.Combine(dotnet, "LICENSE.txt")) is { } license)
        {
            texts.Add(license);
        }

        if (ReadFile(Path.Combine(folder, "THIRD-PARTY-NOTICES.TXT")) is { } notices)
        {
            texts.Add(notices);
        }

        return texts.Count == 0
            ? null
            : new ThirdPartyNotice(".NET runtime (NativeAOT-LLVM)", WebBuildSupport.CompilerVersion, "MIT", "https://github.com/dotnet/runtimelab", texts);
    }

    /// <summary>
    /// What the WASI SDK links into a game's module for the web beside its C# - WASI's C library and
    /// LLVM's C++ libraries and builtins - whose release ships none of their texts: each with the
    /// texts the editor carries, from the commits WASI SDK <see cref="WebBuildSupport.WasiSdkVersion"/>
    /// names (wasi-libc ac020b8, LLVM 21.1.4, 222fc11). wasi-libc as a whole is used under MIT, one
    /// of the three licenses it is offered under; musl, cloudlibc, musl-fts and dlmalloc are the works
    /// it is built from, each under its own.
    /// </summary>
    public static IReadOnlyList<ThirdPartyNotice> FromWasiSdk()
    {
        const string sdk = "https://github.com/WebAssembly/wasi-libc";
        const string llvm = "https://github.com/llvm/llvm-project";
        string version = $"WASI SDK {WebBuildSupport.WasiSdkVersion}";
        return
        [
            new("wasi-libc", version, "Apache-2.0 WITH LLVM-exception OR Apache-2.0 OR MIT", sdk, [WasiSdk("wasi-libc-LICENSE.txt"), WasiSdk("wasi-libc-LICENSE-MIT.txt")]),
            new("musl, in wasi-libc", version, "MIT", "https://musl.libc.org", [WasiSdk("musl-COPYRIGHT.txt")]),
            new("cloudlibc, in wasi-libc", version, "BSD-2-Clause", "https://github.com/NuxiNL/cloudlibc", [WasiSdk("cloudlibc-LICENSE.txt")]),
            new("musl-fts, in wasi-libc", version, "BSD-3-Clause", "https://github.com/void-linux/musl-fts", [WasiSdk("musl-fts-COPYING.txt")]),
            new("dlmalloc, in wasi-libc", "2.8.6", "CC0-1.0", "https://gee.cs.oswego.edu/dl/html/malloc.html", Standard("CC0-1.0", "Doug Lea")),
            new("libc++", "21.1.4", "Apache-2.0 WITH LLVM-exception", llvm, [WasiSdk("llvm-libcxx-LICENSE.txt")]),
            new("libc++abi", "21.1.4", "Apache-2.0 WITH LLVM-exception", llvm, [WasiSdk("llvm-libcxxabi-LICENSE.txt")]),
            new("compiler-rt", "21.1.4", "Apache-2.0 WITH LLVM-exception", llvm, [WasiSdk("llvm-compiler-rt-LICENSE.txt")]),
        ];
    }

    /// <summary>
    /// What an editor carries of other people's, for its own file (<see cref="ComposeEditor"/>): the .NET
    /// runtimes it runs on, where it carries them; every crate linked into the engine's library but the
    /// engine's own, whose vendored ASTC encoder is listed apart; Dear ImGui and what its binding is made
    /// from; its NuGet packages, the texts of those whose packages ship none carried here, and the
    /// library in one of them, nativefiledialog-extended in NativeFileDialogNET's; its packages' native
    /// libraries; its fonts; and Unicode's data.
    /// </summary>
    /// <param name="cargo">What <c>cargo metadata</c> says of the engine's library, <c>abyss-ffi</c>, with its default features, as the editor builds it.</param>
    /// <param name="nuget">The editor's NuGet packages, as its restore keeps them (<see cref="NuGetAssets.Read"/>).</param>
    /// <param name="editor">The editor's folder: its packages and its fonts.</param>
    /// <param name="runtimes">
    /// The runtimes it carries (<see cref="DotNetRuntime"/>, <see cref="AspNetCoreRuntime"/>), or none for an
    /// editor an installed .NET runs.
    /// </param>
    /// <param name="target">The editor's target, which <paramref name="cargo"/> was asked about, whose conditions say which dependencies are built; null to take every one as built.</param>
    /// <exception cref="FormatException"><paramref name="cargo"/> is not what <c>cargo metadata</c> writes.</exception>
    public static IReadOnlyList<ThirdPartyNotice> ForEditor(string cargo, IReadOnlyList<NuGetPackage> nuget, string editor, IReadOnlyList<ThirdPartyNotice> runtimes, RustCfg? target = null)
    {
        ArgumentNullException.ThrowIfNull(cargo);
        ArgumentNullException.ThrowIfNull(nuget);
        ArgumentException.ThrowIfNullOrEmpty(editor);
        ArgumentNullException.ThrowIfNull(runtimes);

        List<ThirdPartyNotice> notices = [.. runtimes];
        notices.AddRange(FromCargo(cargo, target, engine: false));
        notices.Add(AstcEncoder);
        notices.AddRange(DearImGui);

        foreach (ThirdPartyNotice package in FromNuGet(nuget))
        {
            if (package.Name == "NativeFileDialogNET")
            {
                notices.Add(package with { License = "Zlib", Texts = [EditorText("NativeFileDialogNET-LICENSE.txt")] });
                notices.Add(new("nativefiledialog-extended, in NativeFileDialogNET", string.Empty, "Zlib", "https://github.com/btzy/nativefiledialog-extended", [EditorText("nativefiledialog-extended-LICENSE.txt")]));
            }
            else if (package.Name == "Markdig")
            {
                notices.Add(package with { Texts = [EditorText("Markdig-LICENSE.txt")] });
            }
            else
            {
                notices.Add(package);
            }
        }

        notices.AddRange(FromPackages(GamePackages.In(editor), Runtime));

        string fonts = Path.Combine(editor, "assets", "fonts");
        notices.Add(Roboto);
        string noto = Path.Combine(fonts, "Noto");
        foreach (string family in Directory.Exists(noto) ? Directory.EnumerateDirectories(noto).Order(StringComparer.Ordinal) : Enumerable.Empty<string>())
        {
            if (ReadFile(Path.Combine(family, "OFL.txt")) is { } license)
            {
                string name = System.Text.RegularExpressions.Regex.Replace(Path.GetFileName(family), "(?<=[a-z])(?=[A-Z])", " ");
                notices.Add(new(name, string.Empty, "OFL-1.1", "https://notofonts.github.io", [license]));
            }
        }

        if (ReadFile(Path.Combine(fonts, "Phosphor", "LICENSE")) is { } phosphor)
        {
            notices.Add(new("Phosphor Icons", "2.1.2", "MIT", "https://github.com/phosphor-icons/web", [phosphor]));
        }

        notices.Add(Cldr);
        notices.Add(new("Unicode Character Database", "17.0.0", "Unicode-3.0", "https://www.unicode.org/ucd", Cldr.Texts));
        return notices;
    }

    /// <summary>
    /// The .NET runtime a self-contained editor carries: its license and the notices of what it carries,
    /// as its runtime pack ships them; null where the pack is not there.
    /// </summary>
    /// <param name="packages">The NuGet packages folder.</param>
    /// <param name="runtime">The runtime it was built for: <c>win-x64</c>.</param>
    /// <param name="version">Its version, as the editor's <c>deps.json</c> names its runtime pack.</param>
    public static ThirdPartyNotice? DotNetRuntime(string packages, string runtime, string version) =>
        RuntimePack(packages, "microsoft.netcore.app.runtime", runtime, version, ".NET runtime", "https://github.com/dotnet/runtime");

    /// <summary>
    /// ASP.NET Core's runtime, which a self-contained editor carries beside .NET's for the server AI agents
    /// reach it through: its license and the notices of what it carries, as its runtime pack ships them; null
    /// where the pack is not there.
    /// </summary>
    /// <param name="packages">The NuGet packages folder.</param>
    /// <param name="runtime">The runtime it was built for: <c>win-x64</c>.</param>
    /// <param name="version">Its version, as the editor's <c>deps.json</c> names its runtime pack.</param>
    public static ThirdPartyNotice? AspNetCoreRuntime(string packages, string runtime, string version) =>
        RuntimePack(packages, "microsoft.aspnetcore.app.runtime", runtime, version, "ASP.NET Core runtime", "https://github.com/dotnet/aspnetcore");

    private static ThirdPartyNotice? RuntimePack(string packages, string pack, string runtime, string version, string name, string page)
    {
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentException.ThrowIfNullOrEmpty(runtime);
        ArgumentException.ThrowIfNullOrEmpty(version);

        // LICENSE.TXT in .NET's pack and LICENSE.txt in ASP.NET Core's: found whatever their case, which a
        // Linux disk tells apart.
        string folder = Path.Combine(packages, $"{pack}.{runtime}", version);
        string[] files = Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
        List<string> texts =
        [
            .. ((string[])["LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT"])
                .Select(wanted => files.FirstOrDefault(file => string.Equals(Path.GetFileName(file), wanted, StringComparison.OrdinalIgnoreCase)))
                .OfType<string>()
                .Select(ReadFile)
                .OfType<string>(),
        ];
        return texts.Count == 0 ? null : new ThirdPartyNotice(name, version, "MIT", page, texts);
    }

    /// <summary>
    /// Arm's ASTC encoder, which the engine vendors and the editor compresses textures with
    /// (<c>rust/crates/abyss-astcenc/astcenc</c>): the Apache License 2.0, as it ships it.
    /// </summary>
    public static ThirdPartyNotice AstcEncoder { get; } = new(
        "Arm ASTC Encoder",
        "5.7.1",
        "Apache-2.0",
        "https://github.com/ARM-software/astc-encoder",
        [EditorText("astcenc-LICENSE.txt")]);

    /// <summary>
    /// Dear ImGui with cimgui's entry points, which the engine vendors and the editor draws with
    /// (<c>rust/crates/abyss-imgui/cimgui</c>), each under the license it ships; and ImGui.NET, whose
    /// generator and calls written by hand the editor's binding to it is made from
    /// (<c>dotnet/src/Abyss.DearImGui</c>), under its own.
    /// </summary>
    public static IReadOnlyList<ThirdPartyNotice> DearImGui { get; } =
    [
        new("Dear ImGui", "1.93.1", "MIT", "https://github.com/ocornut/imgui", [EditorText("DearImGui-LICENSE.txt")]),
        new("cimgui", "1.93.1", "MIT", "https://github.com/cimgui/cimgui", [EditorText("cimgui-LICENSE.txt")]),
        new("ImGui.NET", "1.91.6.1", "MIT", "https://github.com/ImGuiNET/ImGui.NET", [EditorText("ImGui.NET-LICENSE.txt")]),
    ];

    /// <summary>One of the texts the editor carries for its own file, of what ships none of its own.</summary>
    private static string EditorText(string file) =>
        Resource($"Abyss.Editor.ViewModels.Licenses.Editor.{file}") ?? throw new InvalidOperationException($"{file}, of what the editor carries, is not in the editor.");

    /// <summary>One of the WASI SDK's texts the editor carries.</summary>
    private static string WasiSdk(string file) =>
        Resource($"Abyss.Editor.ViewModels.Licenses.WasiSdk.{file}") ?? throw new InvalidOperationException($"{file}, of what the WASI SDK links into a game for the web, is not in the editor.");

    /// <summary>
    /// The file: what carries it, a list of every piece and its license, then of its own assets', then
    /// each text once, under every piece that ships it word for word. Lines end as the platform built
    /// for ends them: on Windows, Windows' way.
    /// </summary>
    /// <param name="game">What the game is called.</param>
    /// <param name="notices">What it carries.</param>
    /// <param name="assets">Its own assets under the licenses its project keeps beside them (<see cref="FromAssets"/>); none for null.</param>
    public static string Compose(string game, IReadOnlyList<ThirdPartyNotice> notices, IReadOnlyList<ThirdPartyNotice>? assets = null)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(notices);
        assets ??= [];

        return Written(
            $"{game} is built with AbyssEngine, and carries the software below, each used under the\n" +
            $"license named beside it. The text of each license follows the {(assets.Count > 0 ? "lists" : "list")}, once for all that ship\n" +
            "it word for word.\n\n",
            notices,
            assets);
    }

    /// <summary>
    /// The editor's own file, which the release workflow writes beside it (<c>tools/editor-notices.cs</c>)
    /// and Help > About opens: as a game's is (<see cref="Compose"/>), of what the editor carries
    /// (<see cref="ForEditor"/>).
    /// </summary>
    /// <param name="notices">What it carries.</param>
    public static string ComposeEditor(IReadOnlyList<ThirdPartyNotice> notices)
    {
        ArgumentNullException.ThrowIfNull(notices);

        return Written(
            "The AbyssEngine editor carries the software below, each used under the license named beside\n" +
            "it. The text of each license follows the list, once for all that ship it word for word.\n\n",
            notices,
            []);
    }

    /// <summary>The file, under <paramref name="opening"/>: see <see cref="Compose"/>.</summary>
    private static string Written(string opening, IReadOnlyList<ThirdPartyNotice> notices, IReadOnlyList<ThirdPartyNotice> assets)
    {
        var file = new StringBuilder();
        file.Append("Third-party notices\n\n");
        file.Append(opening);

        foreach (ThirdPartyNotice notice in notices)
        {
            file.Append(Line(notice));
        }

        if (assets.Count > 0)
        {
            file.Append("\nAnd it carries the assets below, each used under the license named beside it.\n\n");
            foreach (ThirdPartyNotice asset in assets)
            {
                file.Append(Line(asset));
            }
        }

        // Each text once, in the order it is first met, with every piece that ships it.
        var order = new List<string>();
        var texts = new Dictionary<string, (string Text, List<string> Names)>(StringComparer.Ordinal);
        foreach (ThirdPartyNotice notice in notices.Concat(assets))
        {
            foreach (string text in notice.Texts)
            {
                string key = Key(text);
                if (!texts.TryGetValue(key, out (string Text, List<string> Names) held))
                {
                    held = (text, []);
                    texts[key] = held;
                    order.Add(key);
                }

                string name = Named(notice);
                if (!held.Names.Contains(name))
                {
                    held.Names.Add(name);
                }
            }
        }

        foreach (string key in order)
        {
            (string text, List<string> names) = texts[key];
            file.Append($"\n{Rule}\n{string.Join(", ", names)}\n{Rule}\n\n");
            file.Append(text.Replace("\r\n", "\n").Trim('\n'));
            file.Append('\n');
        }

        return GamePlatform.Host == GamePlatform.Windows ? file.ToString().Replace("\n", "\r\n") : file.ToString();
    }

    /// <summary>A piece as the file names it: its name and its version, which an asset has none of.</summary>
    private static string Named(ThirdPartyNotice notice) =>
        notice.Version.Length > 0 ? $"{notice.Name} {notice.Version}" : notice.Name;

    /// <summary>A piece's line in a list: its name, its license and where it comes from, each that it has.</summary>
    private static string Line(ThirdPartyNotice notice) =>
        $"  {Named(notice)}{(notice.License.Length > 0 ? $" — {notice.License}" : string.Empty)}{(notice.Url is null ? string.Empty : $" — {notice.Url}")}\n";

    /// <summary>
    /// The license files a crate ships: the one its manifest names, and the others in its folder - a
    /// NOTICE beside it, say - and, for one of the engine's own, which ships none, those in the
    /// nearest folder above it that has any.
    /// </summary>
    private static List<string> Licenses(string folder, string? named, int above)
    {
        List<string> texts = [];
        string? own = named is null ? null : Path.GetFullPath(Path.Combine(folder, named));
        if (own is not null && ReadFile(own) is { } file)
        {
            texts.Add(file);
        }

        for (string? at = folder; at is not null && above >= 0; at = Path.GetDirectoryName(at), above--)
        {
            if (!Directory.Exists(at))
            {
                break;
            }

            foreach (string path in Directory.EnumerateFiles(at).Where(IsLicense).Where(path => !string.Equals(Path.GetFullPath(path), own, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase))
            {
                if (ReadFile(path) is { } text)
                {
                    texts.Add(text);
                }
            }

            if (texts.Count > 0)
            {
                break;
            }
        }

        return texts;
    }

    /// <summary>Whether a file is a license or a notice by its name: <c>LICENSE-MIT</c>, <c>COPYING</c>, <c>NOTICE</c>, <c>THIRD-PARTY-NOTICES.TXT</c>.</summary>
    private static bool IsLicense(string path)
    {
        string name = Path.GetFileName(path);
        return new[] { "LICENSE", "LICENCE", "COPYING", "NOTICE", "UNLICENSE", "COPYRIGHT", "THIRD-PARTY", "THIRDPARTY" }.Any(start => name.StartsWith(start, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The license files of what a package carries of other people's, one folder below it - a crate
    /// of bindings that builds a C library it vendors, Xiph's <c>ogg_vendor/COPYING</c> - for one
    /// that ships none of its own.
    /// </summary>
    private static List<string> Vendored(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return [.. Directory.EnumerateDirectories(folder).Order(StringComparer.OrdinalIgnoreCase)
            .SelectMany(below => Directory.EnumerateFiles(below).Where(IsLicense).Order(StringComparer.OrdinalIgnoreCase))
            .Select(ReadFile)
            .OfType<string>()];
    }

    /// <summary>
    /// The standard texts of the licenses an expression names that the editor carries; MIT's and
    /// BSD-3-Clause's with <paramref name="authors"/> as the copyright holders.
    /// </summary>
    private static List<string> Standard(string license, string authors)
    {
        List<string> texts = [];
        foreach (string id in license.Split([' ', '(', ')', '/'], StringSplitOptions.RemoveEmptyEntries).Where(word => word is not ("OR" or "AND" or "WITH")).Distinct())
        {
            if (Carried(id) is { } text)
            {
                texts.Add(text.Replace("{0}", authors, StringComparison.Ordinal));
            }
        }

        if (texts.Count == 0)
        {
            texts.Add($"Its package ships no license text. Its license is {license}.");
        }

        return texts;
    }

    /// <summary>A license's standard text the editor carries, by its SPDX name; null for one it does not.</summary>
    private static string? Carried(string id) => Resource($"Abyss.Editor.ViewModels.Licenses.{id}.txt");

    /// <summary>A text the editor carries, by its resource's name; null for one it does not.</summary>
    private static string? Resource(string name)
    {
        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>A text as two are the same text: its words, whatever its lines and spaces.</summary>
    private static string Key(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string? Text(JsonElement package, string name) =>
        package.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string? ReadFile(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists && file.Length <= Largest ? File.ReadAllText(path) : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
