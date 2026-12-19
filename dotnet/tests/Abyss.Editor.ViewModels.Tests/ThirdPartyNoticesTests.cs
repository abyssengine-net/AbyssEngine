using System.Text.Json;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A built game's third-party notices: the crates Cargo links into its player - not a build script's,
/// a test's or a procedural macro, and not the game's own - each with the license files its package
/// ships, the engine's found above its crates, and a standard text for a crate that ships none; the
/// .NET runtime's license and notices; and the file, which says each text once.
/// </summary>
/// <remarks>
/// What <c>cargo metadata</c> says is made up here, over packages in a folder of the test's own; the
/// editor's tests ask Cargo about the engine for real.
/// </remarks>
public sealed class ThirdPartyNoticesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-notices-{Guid.NewGuid():N}");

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

    /// <summary>A file written with Windows' line ends, ended as the platform built for ends them.</summary>
    private static string Native(string windows) =>
        GamePlatform.Host == GamePlatform.Windows ? windows : windows.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static object Package(string name, string version, string manifest, string? license, bool local = false, string[]? authors = null, string? repository = null, string? homepage = null, string? licenseFile = null, string kind = "lib") => new Dictionary<string, object?>
    {
        ["name"] = name,
        ["version"] = version,
        ["id"] = name,
        ["license"] = license,
        ["license_file"] = licenseFile,
        ["source"] = local ? null : "registry+https://github.com/rust-lang/crates.io-index",
        ["manifest_path"] = manifest,
        ["targets"] = new[] { new { kind = new[] { kind } } },
        ["authors"] = authors ?? [],
        ["repository"] = repository,
        ["homepage"] = homepage,
    };

    private static object Node(string id, params (string Name, string Package, string?[] Kinds)[] dependencies) => new
    {
        id,
        deps = dependencies.Select(dependency => new
        {
            name = dependency.Name,
            pkg = dependency.Package,
            dep_kinds = dependency.Kinds.Select(kind => new { kind, target = (string?)null }),
        }),
    };

    /// <summary>
    /// A player and what it reaches: the engine's player, from a path, with a build script's crate; the
    /// game's library's crate, renamed <c>game</c>, with the game's own crate in it, renamed <c>game</c>
    /// too, which brings a crate of its own, and a package's crate, its license in its package's folder,
    /// a folder above it; a crate of the registry
    /// with its license files, a test's crate and a procedural macro; one wanted both as code and by a
    /// build script; one naming its license file; and ones shipping none, of a license the editor has the
    /// text of and of one it has not.
    /// </summary>
    private string Metadata()
    {
        Write("registry/LICENSE", "a license nobody here ships");
        string player = Write("game/obj/player/Cargo.toml");
        string engine = Write("engine/rust/crates/abyss-player/Cargo.toml");
        Write("engine/LICENSE-MIT", "the engine's MIT license");
        Write("engine/LICENSE-APACHE", "the engine's Apache license");
        string library = Write("game/obj/abyss/rust/Cargo.toml");
        string orbit = Write("game/rust/Cargo.toml");
        string physics = Write("game/packages/acme.physics/rust/Cargo.toml");
        Write("game/packages/acme.physics/LICENSE", "acme physics's license");
        string core = Write("engine/rust/crates/abyss-core/Cargo.toml");
        Write("engine/rust/crates/abyss-core/LICENSE", "abyss-core's own license");
        string glam = Write("registry/glam-0.30.0/Cargo.toml");
        Write("registry/glam-0.30.0/LICENSE-MIT", "glam's MIT license");
        Write("registry/glam-0.30.0/LICENSE-APACHE", "glam's Apache license");
        Write("registry/glam-0.30.0/README.md", "not a license");
        string libm = Write("registry/libm-0.2.15/Cargo.toml");
        string terms = Write("registry/terms-1.0.0/Cargo.toml");
        Write("registry/terms-1.0.0/legal/terms.txt", "the terms of terms");
        Write("registry/terms-1.0.0/NOTICE", "the notice of terms");
        string tinyvec = Write("registry/tinyvec-1.9.0/Cargo.toml");
        string odd = Write("registry/odd-0.1.0/Cargo.toml");
        string cc = Write("registry/cc-1.2.0/Cargo.toml");
        string rand = Write("registry/rand-0.9.0/Cargo.toml");
        string derive = Write("registry/serde_derive-1.0.0/Cargo.toml");

        return JsonSerializer.Serialize(new
        {
            packages = new[]
            {
                Package("abyss-game", "0.1.0", player, null, local: true, kind: "bin"),
                Package("abyss-player", "0.1.0", engine, "MIT OR Apache-2.0", local: true),
                Package("abyss-game-game", "0.0.0", library, null, local: true),
                Package("abyss-sample-orbit", "0.1.0", orbit, "MIT OR Apache-2.0", local: true),
                Package("acme-physics", "1.0.0", physics, "MIT", local: true),
                Package("abyss-core", "0.1.0", core, "MIT OR Apache-2.0", local: true),
                Package("glam", "0.30.0", glam, "MIT OR Apache-2.0", repository: "https://github.com/bitshifter/glam-rs", homepage: "https://docs.rs/glam", licenseFile: "LICENSE-MIT"),
                Package("libm", "0.2.15", libm, "MIT"),
                Package("terms", "1.0.0", terms, null, licenseFile: "legal/terms.txt"),
                Package("tinyvec", "1.9.0", tinyvec, "Zlib OR Apache-2.0 OR MIT", authors: ["Lokathor <zefria@gmail.com>"], homepage: "https://docs.rs/tinyvec"),
                Package("odd", "0.1.0", odd, "Unicode-3.0"),
                Package("cc", "1.2.0", cc, "MIT OR Apache-2.0"),
                Package("rand", "0.9.0", rand, "MIT OR Apache-2.0"),
                Package("serde_derive", "1.0.0", derive, "MIT OR Apache-2.0", kind: "proc-macro"),
            },
            resolve = new
            {
                root = "abyss-game",
                nodes = new[]
                {
                    Node("abyss-game", ("abyss_player", "abyss-player", [null]), ("game", "abyss-game-game", [null])),
                    Node("abyss-game-game", ("game", "abyss-sample-orbit", [null]), ("package_acme_physics", "acme-physics", [null])),
                    Node("acme-physics"),
                    Node("abyss-player", ("glam", "glam", [null]), ("cc", "cc", ["build"]), ("libm", "libm", ["build", null]), ("terms", "terms", [null]), ("odd", "odd", [null]), ("abyss_core", "abyss-core", [null])),
                    Node("abyss-sample-orbit", ("tinyvec", "tinyvec", [null]), ("abyss_player", "abyss-player", [null])),
                    Node("glam", ("rand", "rand", ["dev"]), ("serde_derive", "serde_derive", [null])),
                    Node("abyss-core"),
                    Node("libm"),
                    Node("terms"),
                    Node("tinyvec"),
                    Node("odd"),
                    Node("cc"),
                    Node("rand"),
                    Node("serde_derive"),
                },
            },
        });
    }

    /// <summary>
    /// A crate wanted as code only for another target, and by a test for every one, is left out of a
    /// target's notices, as cargo metadata keeps it and every way it is wanted; it is in its own target's,
    /// and in all where no target is said.
    /// </summary>
    [Fact]
    public void ACrateBuiltOnlyForAnotherTargetIsLeftOut()
    {
        string library = Write("engine/rust/crates/abyss-ffi/Cargo.toml");
        string jni = Write("registry/jni-0.22.4/Cargo.toml");
        string json = JsonSerializer.Serialize(new
        {
            packages = new[]
            {
                Package("abyss-ffi", "0.1.0", library, "MIT", local: true),
                Package("jni", "0.22.4", jni, "MIT OR Apache-2.0"),
            },
            resolve = new
            {
                root = "abyss-ffi",
                nodes = new object[]
                {
                    new
                    {
                        id = "abyss-ffi",
                        deps = new[]
                        {
                            new
                            {
                                name = "jni",
                                pkg = "jni",
                                dep_kinds = new[] { new { kind = (string?)null, target = (string?)"cfg(target_os = \"android\")" }, new { kind = (string?)"dev", target = (string?)null } },
                            },
                        },
                    },
                    Node("jni"),
                },
            },
        });

        RustCfg windows = new("x86_64-pc-windows-msvc", "target_os=\"windows\"\nwindows");
        RustCfg android = new("aarch64-linux-android", "target_os=\"android\"\nunix");
        Assert.Empty(ThirdPartyNotices.FromCargo(json, windows, engine: false));
        Assert.Equal(["jni"], ThirdPartyNotices.FromCargo(json, android, engine: false).Select(notice => notice.Name));
        Assert.Equal(["jni"], ThirdPartyNotices.FromCargo(json, engine: false).Select(notice => notice.Name));
    }

    /// <summary>
    /// What is linked in, by name: what the player's crate reaches as code, less the player, the game's
    /// library's crate and the game's own crate, less what only a build script or a test wants, and
    /// less procedural macros - but with what the game's crate brings, a package's crate, its maker's,
    /// and what is wanted both as code and by a build script.
    /// </summary>
    [Fact]
    public void WhatTheGameCarriesIsWhatCargoLinksIn()
    {
        IReadOnlyList<ThirdPartyNotice> notices = ThirdPartyNotices.FromCargo(Metadata());

        Assert.Equal(["abyss-core", "abyss-player", "acme-physics", "glam", "libm", "odd", "terms", "tinyvec"], notices.Select(notice => notice.Name));
        Assert.Equal(("glam", "0.30.0", "MIT OR Apache-2.0", "https://github.com/bitshifter/glam-rs"), (notices[3].Name, notices[3].Version, notices[3].License, notices[3].Url));
        Assert.Equal("https://docs.rs/tinyvec", notices[7].Url);
        Assert.Null(notices[0].Url);
    }

    /// <summary>
    /// Each crate's license files, as its package ships them: the one its manifest names, whatever it
    /// is called, first and once, then the rest in order of their names; the engine's, whose crates ship
    /// none, from three folders above them, but not for one of them that ships its own; and a crate of
    /// the registry's from its own folder only.
    /// </summary>
    [Fact]
    public void ACratesLicenseIsWhatItsPackageShips()
    {
        IReadOnlyList<ThirdPartyNotice> notices = ThirdPartyNotices.FromCargo(Metadata());

        Assert.Equal(["the engine's Apache license", "the engine's MIT license"], notices.Single(notice => notice.Name == "abyss-player").Texts);
        Assert.Equal(["abyss-core's own license"], notices.Single(notice => notice.Name == "abyss-core").Texts);
        Assert.Equal(["acme physics's license"], notices.Single(notice => notice.Name == "acme-physics").Texts);
        Assert.Equal(["glam's MIT license", "glam's Apache license"], notices.Single(notice => notice.Name == "glam").Texts);
        ThirdPartyNotice terms = notices.Single(notice => notice.Name == "terms");
        Assert.Equal(["the terms of terms", "the notice of terms"], terms.Texts);
        Assert.Equal("its own license", terms.License);
        Assert.DoesNotContain(notices, notice => notice.Texts.Contains("a license nobody here ships"));
    }

    /// <summary>
    /// A crate that ships no license file has the standard text of each license it names that the
    /// editor carries - MIT's under its authors, or its name's where it names none - and a line saying
    /// so where the editor carries none of them.
    /// </summary>
    [Fact]
    public void ACrateShippingNoLicenseHasItsStandardText()
    {
        IReadOnlyList<ThirdPartyNotice> notices = ThirdPartyNotices.FromCargo(Metadata());

        IReadOnlyList<string> tinyvec = notices.Single(notice => notice.Name == "tinyvec").Texts;
        Assert.Equal(2, tinyvec.Count);
        Assert.StartsWith("Apache License", tinyvec[0].TrimStart(), StringComparison.Ordinal);
        Assert.StartsWith("MIT License", tinyvec[1], StringComparison.Ordinal);
        Assert.Contains("Copyright (c) Lokathor <zefria@gmail.com>", tinyvec[1], StringComparison.Ordinal);
        Assert.Contains("Permission is hereby granted, free of charge", tinyvec[1], StringComparison.Ordinal);
        Assert.DoesNotContain("{0}", tinyvec[1], StringComparison.Ordinal);

        string libm = Assert.Single(notices.Single(notice => notice.Name == "libm").Texts);
        Assert.Contains("Copyright (c) the authors of libm", libm, StringComparison.Ordinal);

        Assert.Equal(["Its package ships no license text. Its license is Unicode-3.0."], notices.Single(notice => notice.Name == "odd").Texts);
    }

    /// <summary>Every standard text the editor carries is there to be had, by its SPDX name.</summary>
    [Theory]
    [InlineData("BSL-1.0", "Boost Software License - Version 1.0")]
    [InlineData("MIT-0", "MIT No Attribution")]
    [InlineData("CC0-1.0", "Creative Commons Legal Code")]
    [InlineData("BSD-3-Clause", "Copyright (c) the authors of lone.")]
    [InlineData("MPL-2.0", "Mozilla Public License Version 2.0")]
    public void TheStandardTextsAreCarried(string license, string start)
    {
        Write("registry/lone-1.0.0/Cargo.toml");
        string json = JsonSerializer.Serialize(new
        {
            packages = new[] { Package("player", "0.1.0", Write("player/Cargo.toml"), null, local: true), Package("lone", "1.0.0", Path.Combine(_root, "registry/lone-1.0.0/Cargo.toml"), license) },
            resolve = new { root = "player", nodes = new[] { Node("player", ("lone", "lone", [null])), Node("lone") } },
        });

        string text = Assert.Single(Assert.Single(ThirdPartyNotices.FromCargo(json)).Texts);
        Assert.StartsWith(start, text, StringComparison.Ordinal);
    }

    /// <summary>
    /// What the WASI SDK links into a game for the web is carried with its texts, which its release
    /// ships none of: wasi-libc's, under MIT among the three it is offered under, with those of the
    /// works it is built from; and LLVM's for libc++, libc++abi and compiler-rt, each as written.
    /// </summary>
    [Fact]
    public void WhatTheWasiSdkLinksInIsCarriedWithItsTexts()
    {
        IReadOnlyList<ThirdPartyNotice> carried = ThirdPartyNotices.FromWasiSdk();

        Assert.Equal(
            ["wasi-libc", "musl, in wasi-libc", "cloudlibc, in wasi-libc", "musl-fts, in wasi-libc", "dlmalloc, in wasi-libc", "libc++", "libc++abi", "compiler-rt"],
            carried.Select(notice => notice.Name));
        Assert.Contains("multi-licensed", carried[0].Texts[0], StringComparison.Ordinal);
        Assert.StartsWith("Permission is hereby granted", carried[0].Texts[1], StringComparison.Ordinal);
        Assert.StartsWith("musl as a whole is licensed under the following standard MIT license", carried[1].Texts[0], StringComparison.Ordinal);
        Assert.StartsWith("Copyright (c) 2015-2017 Nuxi", carried[2].Texts[0], StringComparison.Ordinal);
        Assert.Contains("The Regents of the University of California", carried[3].Texts[0], StringComparison.Ordinal);
        Assert.StartsWith("Creative Commons Legal Code", carried[4].Texts[0], StringComparison.Ordinal);
        Assert.All(carried.Skip(5), notice => Assert.Contains("Apache License v2.0 with LLVM Exceptions", notice.Texts[0], StringComparison.Ordinal));
    }

    /// <summary>What is not what <c>cargo metadata</c> writes is said to be not.</summary>
    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "packages": [], "resolve": { "root": "player", "nodes": [] } }""")]
    [InlineData("cargo: error")]
    public void WhatIsNotCargosIsRefused(string json) =>
        Assert.StartsWith("it is not what cargo metadata writes", Assert.Throws<FormatException>(() => ThirdPartyNotices.FromCargo(json)).Message, StringComparison.Ordinal);

    /// <summary>
    /// The .NET runtime: its license beside <c>dotnet</c>, and the notices of its NativeAOT package -
    /// the runtime's own version's, or the newest there is, by version rather than by name; nothing
    /// where neither is found.
    /// </summary>
    [Fact]
    public void TheDotNetRuntimeHasItsLicenseAndItsNotices()
    {
        string dotnet = Path.Combine(_root, "dotnet");
        string packages = Path.Combine(_root, "packages");
        Write("dotnet/LICENSE.txt", "the runtime's MIT license");
        Write($"packages/runtime.{ThirdPartyNotices.Runtime}.microsoft.dotnet.ilcompiler/10.0.2/THIRD-PARTY-NOTICES.TXT", "the notices of 10.0.2");
        Write($"packages/runtime.{ThirdPartyNotices.Runtime}.microsoft.dotnet.ilcompiler/10.0.10/THIRD-PARTY-NOTICES.TXT", "the notices of 10.0.10");

        ThirdPartyNotice exact = ThirdPartyNotices.DotNet(dotnet, packages, new Version(10, 0, 2, 0))!;
        Assert.Equal((".NET runtime", "10.0.2", "MIT", "https://github.com/dotnet/runtime"), (exact.Name, exact.Version, exact.License, exact.Url));
        Assert.Equal(["the runtime's MIT license", "the notices of 10.0.2"], exact.Texts);

        ThirdPartyNotice newest = ThirdPartyNotices.DotNet(dotnet, packages, new Version(10, 0, 5))!;
        Assert.Equal("10.0.10", newest.Version);
        Assert.Equal(["the runtime's MIT license", "the notices of 10.0.10"], newest.Texts);

        ThirdPartyNotice bare = ThirdPartyNotices.DotNet(dotnet, Path.Combine(_root, "nowhere"), new Version(10, 0, 2))!;
        Assert.Equal("10.0.2", bare.Version);
        Assert.Equal(["the runtime's MIT license"], bare.Texts);

        ThirdPartyNotice packaged = ThirdPartyNotices.DotNet(Path.Combine(_root, "nowhere"), packages, new Version(10, 0, 2))!;
        Assert.Equal(["the notices of 10.0.2"], packaged.Texts);

        Assert.Null(ThirdPartyNotices.DotNet(Path.Combine(_root, "nowhere"), Path.Combine(_root, "nowhere"), new Version(10, 0, 2)));
    }

    /// <summary>Roboto, which the engine compiles into every game as its interface's font, has its Open Font License, with the font's copyright.</summary>
    [Fact]
    public void APackagesNativeLibrariesHaveWhatTheyAreBuiltFrom()
    {
        InstalledPackage Installed(string id, string native, bool built)
        {
            string folder = Path.Combine(_root, "packages", id);
            Write($"packages/{id}/package.json", $$"""{ "abyssPackage": 1, "id": "{{id}}", "version": "1.0.0", "native": [{{native}}] }""");
            if (built)
            {
                Write($"packages/{id}/native/{ThirdPartyNotices.Runtime}/lib.dll", "MZ");
            }

            return new InstalledPackage(folder, PackageManifest.Read(folder));
        }

        Write("packages/abyss.physics2d/native/LICENSE-Box2D.txt", "MIT License\n\nCopyright (c) 2022 Erin Catto");
        InstalledPackage[] packages = [
            Installed("abyss.physics2d", """{ "name": "Box2D", "version": "3.1.1", "license": "MIT", "url": "https://github.com/erincatto/box2d", "licenseFile": "native/LICENSE-Box2D.txt" }""", built: true),
            Installed("acme.zip", """{ "name": "Acme Zip", "version": "1.3.1", "license": "MIT" }""", built: true),
            Installed("acme.mac", """{ "name": "Metal Tools", "version": "2.0.0", "license": "MIT" }""", built: false),
            Installed("acme.none", "", built: true)];

        IReadOnlyList<ThirdPartyNotice> notices = ThirdPartyNotices.FromPackages(packages, ThirdPartyNotices.Runtime);

        Assert.Equal(["Acme Zip", "Box2D"], notices.Select(notice => notice.Name));
        ThirdPartyNotice box2d = notices[1];
        Assert.Equal(("3.1.1", "MIT", "https://github.com/erincatto/box2d"), (box2d.Version, box2d.License, box2d.Url));
        Assert.Equal(["MIT License\n\nCopyright (c) 2022 Erin Catto"], box2d.Texts);
        Assert.Contains("the authors of Acme Zip", Assert.Single(notices[0].Texts), StringComparison.Ordinal);
        Assert.Empty(ThirdPartyNotices.FromPackages(packages, ThirdPartyNotices.Runtime == "linux-x64" ? "win-x64" : "linux-x64"));
    }

    [Fact]
    public void RobotoHasItsOpenFontLicense()
    {
        ThirdPartyNotice roboto = ThirdPartyNotices.Roboto;
        Assert.Equal(("Roboto", "OFL-1.1"), (roboto.Name, roboto.License));
        string text = Assert.Single(roboto.Texts);
        Assert.Contains("The Roboto Project Authors", text, StringComparison.Ordinal);
        Assert.Contains("SIL OPEN FONT LICENSE Version 1.1", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// The file: what it is, a line for each piece, then each text once - whatever its lines and
    /// spaces - under every piece that ships it, each named once; lines end as Windows ends them,
    /// whichever way a text's own ended.
    /// </summary>
    [Fact]
    public void TheFileSaysEachTextOnce()
    {
        string file = ThirdPartyNotices.Compose("Orbit", [
            new ThirdPartyNotice("glam", "0.30.0", "MIT OR Apache-2.0", "https://github.com/bitshifter/glam-rs", ["The Apache license,\nversion 2.0.\n", "glam's MIT\r\nlicense\r\n"]),
            new ThirdPartyNotice("libm", "0.2.15", "Apache-2.0", null, ["The  Apache license,\r\n  version 2.0.", "The Apache license, version 2.0."]),
        ]);

        string rule = new('=', 80);
        Assert.Equal(
            Native("Third-party notices\r\n\r\n"
            + "Orbit is built with AbyssEngine, and carries the software below, each used under the\r\n"
            + "license named beside it. The text of each license follows the list, once for all that ship\r\n"
            + "it word for word.\r\n\r\n"
            + "  glam 0.30.0 — MIT OR Apache-2.0 — https://github.com/bitshifter/glam-rs\r\n"
            + "  libm 0.2.15 — Apache-2.0\r\n"
            + $"\r\n{rule}\r\nglam 0.30.0, libm 0.2.15\r\n{rule}\r\n\r\n"
            + "The Apache license,\r\nversion 2.0.\r\n"
            + $"\r\n{rule}\r\nglam 0.30.0\r\n{rule}\r\n\r\n"
            + "glam's MIT\r\nlicense\r\n"),
            file);
    }

    /// <summary>
    /// The game's own assets are listed after the software, each by what it covers and with only
    /// what it has of a license's name and a URL, and their texts follow with the rest, each once.
    /// </summary>
    [Fact]
    public void TheGamesAssetsAreListedAfterTheSoftware()
    {
        string file = ThirdPartyNotices.Compose(
            "Orbit",
            [new ThirdPartyNotice("glam", "0.30.0", "MIT", null, ["glam's MIT license"])],
            [
                new ThirdPartyNotice("Bytesized", string.Empty, "OFL-1.1", "https://example.net/bytesized", ["Bytesized's OFL"]),
                new ThirdPartyNotice("Rocks", string.Empty, string.Empty, null, ["glam's  MIT\nlicense"]),
            ]);

        string rule = new('=', 80);
        Assert.Equal(
            Native("Third-party notices\r\n\r\n"
            + "Orbit is built with AbyssEngine, and carries the software below, each used under the\r\n"
            + "license named beside it. The text of each license follows the lists, once for all that ship\r\n"
            + "it word for word.\r\n\r\n"
            + "  glam 0.30.0 — MIT\r\n"
            + "\r\nAnd it carries the assets below, each used under the license named beside it.\r\n\r\n"
            + "  Bytesized — OFL-1.1 — https://example.net/bytesized\r\n"
            + "  Rocks\r\n"
            + $"\r\n{rule}\r\nglam 0.30.0, Rocks\r\n{rule}\r\n\r\n"
            + "glam's MIT license\r\n"
            + $"\r\n{rule}\r\nBytesized\r\n{rule}\r\n\r\n"
            + "Bytesized's OFL\r\n"),
            file);
    }

    /// <summary>
    /// A project's text files imported as licenses are its assets' notices, in order of what they
    /// cover, each with its text; one too big to be a license is left out and said.
    /// </summary>
    [Fact]
    public void AProjectsLicensesAreItsAssetsNotices()
    {
        string assets = Path.Combine(_root, "assets");
        Write("assets/fonts/Bytesized/OFL.txt", "Bytesized's OFL");
        Write("assets/models/LICENSE.md", "CC-BY 4.0, the rocks' authors");
        Write("assets/huge/LICENSE.txt", new string('x', 300 * 1024));
        Write("assets/notes.txt", "a note");

        AssetDatabase database = AssetDatabase.Open(assets);
        Assert.True(database.SetTextImport("fonts/Bytesized/OFL.txt", new TextImport(TextImportAs.License, string.Empty, "OFL-1.1", string.Empty)));
        Assert.True(database.SetTextImport("models/LICENSE.md", new TextImport(TextImportAs.License, "Rocks", "CC-BY-4.0", "https://example.net/rocks")));
        Assert.True(database.SetTextImport("huge/LICENSE.txt", new TextImport(TextImportAs.License, string.Empty, string.Empty, string.Empty)));

        (IReadOnlyList<ThirdPartyNotice> found, IReadOnlyList<string> unread) = ThirdPartyNotices.FromAssets(database);
        Assert.Equal(["Bytesized", "Rocks"], found.Select(notice => notice.Name));
        Assert.Equal(("", "OFL-1.1", null), (found[0].Version, found[0].License, found[0].Url));
        Assert.Equal(["Bytesized's OFL"], found[0].Texts);
        Assert.Equal(("CC-BY-4.0", "https://example.net/rocks"), (found[1].License, found[1].Url));
        Assert.Equal(["CC-BY 4.0, the rocks' authors"], found[1].Texts);
        Assert.Contains("huge/LICENSE.txt", Assert.Single(unread), StringComparison.Ordinal);
    }

    /// <summary>
    /// The editor lists no crate of the engine's own, from no registry: it is them. A game lists them as
    /// it lists anybody's.
    /// </summary>
    [Fact]
    public void TheEditorListsNoCrateOfTheEnginesOwn()
    {
        Assert.Equal(["glam", "libm", "odd", "terms", "tinyvec"], ThirdPartyNotices.FromCargo(Metadata(), engine: false).Select(notice => notice.Name));
    }

    /// <summary>
    /// A crate that ships no license of its own but vendors what does, a folder below it, ships that
    /// license, and its own license's standard text for its own code - BSD-3-Clause's under its authors.
    /// </summary>
    [Fact]
    public void ACrateThatVendorsShipsWhatItVendorsAndItsOwnLicense()
    {
        string manifest = Write("registry/ogg-sys-0.1.0/Cargo.toml");
        Write("registry/ogg-sys-0.1.0/ogg_vendor/COPYING", "Copyright (c) 2002, Xiph.org Foundation");
        Write("registry/ogg-sys-0.1.0/ogg_vendor/README.md", "not a license");
        string json = JsonSerializer.Serialize(new
        {
            packages = new[] { Package("player", "0.1.0", Write("player/Cargo.toml"), null, local: true), Package("ogg-sys", "0.1.0", manifest, "BSD-3-Clause", authors: ["Alejandro González"]) },
            resolve = new { root = "player", nodes = new[] { Node("player", ("ogg_sys", "ogg-sys", [null])), Node("ogg-sys") } },
        });

        IReadOnlyList<string> texts = Assert.Single(ThirdPartyNotices.FromCargo(json)).Texts;
        Assert.Equal(2, texts.Count);
        Assert.Equal("Copyright (c) 2002, Xiph.org Foundation", texts[0]);
        Assert.StartsWith("Copyright (c) Alejandro González.", texts[1], StringComparison.Ordinal);
        Assert.Contains("Redistributions in binary form must reproduce the above copyright notice", texts[1], StringComparison.Ordinal);
    }

    /// <summary>
    /// What a shipped editor carries: the .NET runtimes it runs on, first, .NET's and ASP.NET Core's, whose
    /// license file is named in another case; the crates linked into the
    /// engine's library but the engine's own, and the ASTC encoder it vendors; Dear ImGui and cimgui,
    /// which it vendors too, and ImGui.NET, which its binding is made from; its NuGet packages, with the
    /// texts of NativeFileDialogNET, which ships none, and of the library in it,
    /// nativefiledialog-extended; its fonts, each Noto family by its name; and Unicode's data.
    /// Every piece with a text of its license.
    /// </summary>
    [Fact]
    public void TheEditorCarriesItsRuntimeItsCratesItsPackagesAndItsFonts()
    {
        string packages = Path.Combine(_root, "nuget");
        Write($"nuget/microsoft.netcore.app.runtime.{ThirdPartyNotices.Runtime}/10.0.11/LICENSE.TXT", "the runtime's MIT license");
        Write($"nuget/microsoft.netcore.app.runtime.{ThirdPartyNotices.Runtime}/10.0.11/THIRD-PARTY-NOTICES.TXT", "what the runtime carries");
        Write($"nuget/microsoft.aspnetcore.app.runtime.{ThirdPartyNotices.Runtime}/10.0.11/LICENSE.txt", "ASP.NET Core's MIT license");
        Write($"nuget/microsoft.aspnetcore.app.runtime.{ThirdPartyNotices.Runtime}/10.0.11/THIRD-PARTY-NOTICES.TXT", "what ASP.NET Core carries");
        Write("nuget/nativefiledialognet/2.0.2/nativefiledialognet.nuspec", "<package><metadata><id>NativeFileDialogNET</id><licenseUrl>https://example.net/LICENSE</licenseUrl></metadata></package>");
        Write("nuget/system.commandline/2.0.15/LICENSE.TXT", "System.CommandLine's license");
        string editor = Path.Combine(_root, "editor");
        Write("editor/assets/fonts/Noto/NotoSansThai/OFL.txt", "Noto Sans Thai's Open Font License");
        Write("editor/assets/fonts/Phosphor/LICENSE", "Phosphor's MIT license");

        IReadOnlyList<ThirdPartyNotice> notices = ThirdPartyNotices.ForEditor(
            Metadata(),
            [
                new NuGetPackage("NativeFileDialogNET", "2.0.2", Path.Combine(packages, "nativefiledialognet", "2.0.2"), []),
                new NuGetPackage("System.CommandLine", "2.0.15", Path.Combine(packages, "system.commandline", "2.0.15"), []),
            ],
            editor,
            [
                ThirdPartyNotices.DotNetRuntime(packages, ThirdPartyNotices.Runtime, "10.0.11")!,
                ThirdPartyNotices.AspNetCoreRuntime(packages, ThirdPartyNotices.Runtime, "10.0.11")!,
            ]);

        Assert.Equal(
            [".NET runtime", "ASP.NET Core runtime", "glam", "libm", "odd", "terms", "tinyvec", "Arm ASTC Encoder", "Dear ImGui", "cimgui", "ImGui.NET",
                "NativeFileDialogNET", "nativefiledialog-extended, in NativeFileDialogNET", "System.CommandLine", "Roboto", "Noto Sans Thai", "Phosphor Icons",
                "Unicode CLDR, plural rules and formats", "Unicode Character Database"],
            notices.Select(notice => notice.Name));
        ThirdPartyNotice Named(string name) => notices.Single(notice => notice.Name == name);
        Assert.Equal(["the runtime's MIT license", "what the runtime carries"], Named(".NET runtime").Texts);
        Assert.Equal(["ASP.NET Core's MIT license", "what ASP.NET Core carries"], Named("ASP.NET Core runtime").Texts);
        Assert.Equal(("1.93.1", "MIT"), (Named("Dear ImGui").Version, Named("Dear ImGui").License));
        Assert.Contains("Eric Mellino", Assert.Single(Named("ImGui.NET").Texts), StringComparison.Ordinal);
        Assert.Contains("Omar Cornut", Assert.Single(Named("Dear ImGui").Texts), StringComparison.Ordinal);
        Assert.Contains("Stephan Dilly", Assert.Single(Named("cimgui").Texts), StringComparison.Ordinal);
        Assert.Equal("Zlib", Named("NativeFileDialogNET").License);
        Assert.All([Named("NativeFileDialogNET"), Named("nativefiledialog-extended, in NativeFileDialogNET")], notice => Assert.StartsWith("This software is provided 'as-is'", Assert.Single(notice.Texts), StringComparison.Ordinal));
        Assert.Contains("Apache License", Assert.Single(Named("Arm ASTC Encoder").Texts), StringComparison.Ordinal);
        Assert.Equal(["Noto Sans Thai's Open Font License"], Named("Noto Sans Thai").Texts);
        Assert.Equal(["Phosphor's MIT license"], Named("Phosphor Icons").Texts);
        Assert.Equal(Named("Unicode CLDR, plural rules and formats").Texts, Named("Unicode Character Database").Texts);
        // But the made-up crate of a license the editor carries no text of.
        Assert.DoesNotContain(notices.Where(notice => notice.Name != "odd"), notice => notice.Texts.Any(text => text.StartsWith("Its package ships no license text", StringComparison.Ordinal)));

        Assert.Null(ThirdPartyNotices.DotNetRuntime(packages, ThirdPartyNotices.Runtime, "9.0.0"));
        Assert.Null(ThirdPartyNotices.AspNetCoreRuntime(packages, ThirdPartyNotices.Runtime, "9.0.0"));
    }

    /// <summary>The editor's file says it is the editor's, and is written as a game's is.</summary>
    [Fact]
    public void TheEditorsFileSaysItIsTheEditors()
    {
        string file = ThirdPartyNotices.ComposeEditor([new ThirdPartyNotice("glam", "0.30.0", "MIT", null, ["glam's MIT license"])]);

        Assert.StartsWith(
            Native("Third-party notices\r\n\r\nThe AbyssEngine editor carries the software below, each used under the license named beside\r\n"
            + "it. The text of each license follows the list, once for all that ship it word for word.\r\n\r\n  glam 0.30.0 — MIT\r\n"),
            file,
            StringComparison.Ordinal);
        Assert.EndsWith(Native("glam 0.30.0\r\n================================================================================\r\n\r\nglam's MIT license\r\n"), file, StringComparison.Ordinal);
    }
}
