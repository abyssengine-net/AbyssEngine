using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Android's tools, found where their installers put them - the SDK, the NDK and Java - and Gradle,
/// which Install Android Build Support downloads, checked and unpacked.
/// </summary>
public sealed class AndroidBuildSupportTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("abyss-android-support-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>The SDK is where ANDROID_HOME says, before any place an installer uses; a folder that is no SDK is passed over.</summary>
    [Fact]
    public void TheSdkIsWhereItsVariableSaysOrWhereAnInstallerPutIt()
    {
        string named = Sdk("named");
        string installed = Sdk("installed");
        string empty = Directory.CreateDirectory(Path.Combine(_folder, "empty")).FullName;

        Assert.Equal(named, AndroidBuildSupport.FindSdk(Variables(("ANDROID_HOME", named)), [installed]));
        Assert.Equal(installed, AndroidBuildSupport.FindSdk(Variables(("ANDROID_HOME", empty)), [empty, installed]));
        Assert.Null(AndroidBuildSupport.FindSdk(Variables(), [empty]));
    }

    /// <summary>
    /// The NDK is the newest in the SDK's ndk folder of those new enough with tools for this computer:
    /// not one too old, nor one without this computer's tools; ANDROID_NDK_HOME before them.
    /// </summary>
    [Fact]
    public void TheNdkIsTheNewestNewEnoughWithThisComputersTools()
    {
        string sdk = Sdk("sdk");
        Ndk(Path.Combine(sdk, "ndk", "26.3.11579264"), "26.3.11579264");
        string older = Ndk(Path.Combine(sdk, "ndk", "27.0.12077973"), "27.0.12077973");
        string newest = Ndk(Path.Combine(sdk, "ndk", "28.2.13676358"), "28.2.13676358");
        Ndk(Path.Combine(sdk, "ndk", "29.0.14033849"), "29.0.14033849", tools: false);

        Assert.Equal(newest, AndroidBuildSupport.FindNdk(Variables(), sdk));
        Assert.Equal(older, AndroidBuildSupport.FindNdk(Variables(("ANDROID_NDK_HOME", older)), sdk));
        Assert.Equal(newest, AndroidBuildSupport.FindNdk(Variables(("ANDROID_NDK_HOME", Path.Combine(sdk, "ndk", "26.3.11579264"))), sdk));
        Assert.Null(AndroidBuildSupport.FindNdk(Variables(), null));
    }

    /// <summary>
    /// Java is JAVA_HOME's where it is new enough, or else the newest new enough of a vendor's folder;
    /// a version as Java 8 wrote it, 1.8, is 8.
    /// </summary>
    [Fact]
    public void JavaIsTheNewestNewEnough()
    {
        string old = Java(Path.Combine(_folder, "vendor", "jdk-11"), "11.0.24");
        string newer = Java(Path.Combine(_folder, "vendor", "jdk-17"), "17.0.12");
        string newest = Java(Path.Combine(_folder, "vendor", "jdk-21"), "21.0.13");
        string eight = Java(Path.Combine(_folder, "eight"), "1.8.0_402");
        string star = Path.Combine(_folder, "vendor", "*");

        Assert.Equal(8, AndroidBuildSupport.JavaVersion(eight));
        Assert.Equal(newer, AndroidBuildSupport.FindJava(Variables(("JAVA_HOME", newer)), [star]));
        Assert.Equal(newest, AndroidBuildSupport.FindJava(Variables(("JAVA_HOME", old)), [star]));
        Assert.Null(AndroidBuildSupport.FindJava(Variables(("JAVA_HOME", eight)), [eight]));
    }

    /// <summary>With nothing installed, what is missing is said, each with what installs it, and no tools are given.</summary>
    [Fact]
    public void WhatIsMissingIsSaid()
    {
        string nowhere = Path.Combine(_folder, "nowhere");
        AndroidTools? tools = AndroidBuildSupport.Find(Variables(("ANDROID_HOME", nowhere), ("JAVA_HOME", nowhere)), nowhere, nowhere, out IReadOnlyList<string> missing);

        // Java and the SDK are looked for in this computer's own places too, which may have them.
        Assert.Null(tools);
        Assert.Contains(missing, each => each.StartsWith("Gradle " + AndroidBuildSupport.GradleVersion, StringComparison.Ordinal));
        Assert.Contains(missing, each => each.StartsWith("Rust's aarch64-linux-android target", StringComparison.Ordinal));
        Assert.Contains(missing, each => each.StartsWith("Rust's x86_64-linux-android target", StringComparison.Ordinal));
    }

    /// <summary>
    /// The OpenSSL an Android build's notices name is the one tools/android-openssl builds, which the
    /// SDK carries: its version, and its license, the Apache License 2.0.
    /// </summary>
    [Fact]
    public void TheOpenSslTheNoticesNameIsTheOneBuilt()
    {
        string script = File.ReadAllText(Path.Combine(Repository(), "tools", "android-openssl", "build.sh"));
        Assert.Equal(AndroidBuildSupport.OpenSslVersion, Regex.Match(script, @"^OPENSSL_VERSION=(\S+)$", RegexOptions.Multiline).Groups[1].Value);
        Assert.Equal(("OpenSSL", "Apache-2.0"), (ThirdPartyNotices.OpenSsl.Name, ThirdPartyNotices.OpenSsl.License));
        Assert.Contains("Apache License", Assert.Single(ThirdPartyNotices.OpenSsl.Texts), StringComparison.Ordinal);
    }

    private static string Repository([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", ".."));

    /// <summary>
    /// Rust's Android targets, for 64-bit ARM and x86-64, are each added where the toolchain a game's
    /// Rust is built with, the engine's channel, has its standard library; another toolchain's, the
    /// machine's default nightly say, is not the one a build uses.
    /// </summary>
    [Fact]
    public void RustsTargetIsAddedWhereTheEnginesToolchainHasIt()
    {
        string channel = System.Text.RegularExpressions.Regex.Match(
            File.ReadAllText(Path.Combine(Repository(), "rust", "rust-toolchain.toml")), "channel\\s*=\\s*\"([^\"]*)\"").Groups[1].Value;
        Assert.Equal(channel, AndroidBuildSupport.RustToolchain);
        // Compiled in by the build, not the fallback, which a channel of stable would hide.
        Assert.Equal(channel, typeof(AndroidBuildSupport).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().Single(said => said.Key == "RustToolchain").Value);

        string rustup = Path.Combine(_folder, "rustup");
        Directory.CreateDirectory(Path.Combine(rustup, "toolchains", $"{channel}-x86_64-pc-windows-msvc", "lib", "rustlib", "x86_64-pc-windows-msvc"));
        Directory.CreateDirectory(Path.Combine(rustup, "toolchains", "nightly-x86_64-pc-windows-msvc", "lib", "rustlib", AndroidBuildSupport.RustTarget));
        Assert.False(AndroidBuildSupport.RustTargetAdded(rustup, AndroidBuildSupport.RustTarget));

        Directory.CreateDirectory(Path.Combine(rustup, "toolchains", $"{channel}-x86_64-pc-windows-msvc", "lib", "rustlib", AndroidBuildSupport.RustTarget));
        Assert.True(AndroidBuildSupport.RustTargetAdded(rustup, AndroidBuildSupport.RustTarget));
        Assert.False(AndroidBuildSupport.RustTargetAdded(rustup, AndroidBuildSupport.RustTargetX64));
        Assert.Equal(["aarch64-linux-android", "x86_64-linux-android"], AndroidBuildSupport.RustTargets);
        Assert.Equal(["target", "add", AndroidBuildSupport.RustTarget, "--toolchain", channel], WebBuildSupport.RustTargetAdd(AndroidBuildSupport.RustTarget));
    }

    /// <summary>
    /// Gradle is downloaded, checked and unpacked into the folder of its version, its command where
    /// the build looks for it, nothing half made left beside it; and rustup's step comes after.
    /// </summary>
    [Fact]
    public async Task GradleIsCheckedAndUnpackedIntoTheFolderOfItsVersion()
    {
        byte[] archive = Archive($"gradle-{AndroidBuildSupport.GradleVersion}/bin/{Path.GetFileName(AndroidBuildSupport.GradleIn(_folder))}");
        var address = new Uri("https://services.gradle.org/distributions/gradle.zip");
        bool added = false;

        await AndroidBuildSupport.Install(new HttpClient(new Release(address, archive)), _folder, address, Convert.ToHexStringLower(SHA256.HashData(archive)), archive.Length, _ =>
        {
            added = File.Exists(AndroidBuildSupport.GradleIn(_folder));
            return Task.CompletedTask;
        }, null, CancellationToken.None);

        Assert.True(added);
        Assert.Equal("Gradle's own", File.ReadAllText(AndroidBuildSupport.GradleIn(_folder)));
        Assert.Equal([$"gradle-{AndroidBuildSupport.GradleVersion}"], Directory.GetFileSystemEntries(_folder).Select(entry => Path.GetFileName(entry)));
    }

    /// <summary>
    /// What Install would install is what is missing: Gradle and Rust's targets where they are not, and
    /// nothing once the editor's own SDK with its NDK, Java and Gradle are where it puts them; an SDK
    /// the environment names without an NDK new enough has the editor's own installed in its place.
    /// Said as a sentence's end.
    /// </summary>
    [Fact]
    public void TheInstallIsWhatIsMissing()
    {
        string rustup = Path.Combine(_folder, "rustup");
        AndroidInstallPlan bare = AndroidBuildSupport.Plan(Variables(), _folder, rustup);
        Assert.True(bare.Gradle);
        Assert.Equal(AndroidBuildSupport.RustTargets, bare.RustTargets);

        Ndk(Path.Combine(Sdk("sdk"), "ndk", AndroidBuildSupport.NdkRelease), AndroidBuildSupport.NdkRelease);
        Java(Path.Combine(_folder, "java", $"jdk-{AndroidBuildSupport.JavaRelease}"), "21.0.13");
        Directory.CreateDirectory(Path.GetDirectoryName(AndroidBuildSupport.GradleIn(_folder))!);
        File.WriteAllText(AndroidBuildSupport.GradleIn(_folder), string.Empty);
        foreach (string target in AndroidBuildSupport.RustTargets)
        {
            Directory.CreateDirectory(Path.Combine(rustup, "toolchains", $"{AndroidBuildSupport.RustToolchain}-x86_64-pc-windows-msvc", "lib", "rustlib", target));
        }

        Assert.True(AndroidBuildSupport.Plan(Variables(), _folder, rustup).Nothing);
        AndroidInstallPlan named = AndroidBuildSupport.Plan(Variables(("ANDROID_HOME", Sdk("studio"))), _folder, rustup);
        Assert.True(named.Sdk && named.NeedsLicense);

        Assert.Equal($"Java 21, the Android SDK and NDK, Gradle {AndroidBuildSupport.GradleVersion} and Rust's Android targets", new AndroidInstallPlan(true, true, true, AndroidBuildSupport.RustTargets).Says);
        Assert.Equal($"Gradle {AndroidBuildSupport.GradleVersion} and Rust's x86_64-linux-android target", new AndroidInstallPlan(false, false, true, ["x86_64-linux-android"]).Says);
        Assert.False(new AndroidInstallPlan(true, false, false, []).NeedsLicense);
    }

    /// <summary>
    /// Java is checked and unpacked into the editor's own folder for it, under its release's folder,
    /// where it is looked for: from a zip, and from a tar with a Mac's Contents/Home inside.
    /// </summary>
    [Fact]
    public async Task JavaIsCheckedAndUnpackedWhereItIsLookedFor()
    {
        string jdk = $"jdk-{AndroidBuildSupport.JavaRelease}";
        string java = OperatingSystem.IsWindows() ? "java.exe" : "java";
        byte[] zip = Zip(($"{jdk}/release", "JAVA_VERSION=\"21.0.13\"\n"), ($"{jdk}/bin/{java}", string.Empty));
        var address = new Uri("https://github.com/adoptium/temurin21-binaries/jdk.zip");
        await AndroidBuildSupport.InstallJava(new HttpClient(new Release(address, zip)), _folder, new ToolArchive(address, Convert.ToHexStringLower(SHA256.HashData(zip)), zip.Length), null, CancellationToken.None);

        string home = Path.Combine(_folder, "java", jdk);
        Assert.Equal(21, AndroidBuildSupport.JavaVersion(home));
        Assert.Equal(home, AndroidBuildSupport.FindJava(Variables(), [Path.Combine(_folder, "java", "*")]));
        Assert.Equal([jdk], Directory.GetFileSystemEntries(Path.Combine(_folder, "java")).Select(entry => Path.GetFileName(entry)));

        // A Mac's, in a tar: its home is Contents/Home.
        string mac = Path.Combine(_folder, "mac");
        byte[] tar = TarGz(($"{jdk}/Contents/Home/release", "JAVA_VERSION=\"21.0.13\"\n"), ($"{jdk}/Contents/Home/bin/{java}", string.Empty));
        var tarred = new Uri("https://github.com/adoptium/temurin21-binaries/jdk.tar.gz");
        await AndroidBuildSupport.InstallJava(new HttpClient(new Release(tarred, tar)), mac, new ToolArchive(tarred, Convert.ToHexStringLower(SHA256.HashData(tar)), tar.Length), null, CancellationToken.None);
        Assert.Equal(Path.Combine(mac, "java", jdk, "Contents", "Home"), AndroidBuildSupport.FindJava(Variables(), [Path.Combine(mac, "java", "*")]));
    }

    /// <summary>
    /// The SDK's command-line tools are checked against the SHA-1 Google gives and unpacked where
    /// their sdkmanager expects them; a download that is not them is refused, and leaves nothing.
    /// </summary>
    [Fact]
    public async Task TheSdksToolsAreCheckedByTheirSha1()
    {
        byte[] zip = Zip(("cmdline-tools/bin/sdkmanager.bat", "@echo off"), ("cmdline-tools/source.properties", "Pkg.Revision=23.0"));
        var address = new Uri("https://dl.google.com/android/repository/commandlinetools.zip");
        string sdk = Path.Combine(_folder, "sdk");

        InvalidDataException refused = await Assert.ThrowsAsync<InvalidDataException>(() => AndroidBuildSupport.InstallCommandLineTools(new HttpClient(new Release(address, zip)), sdk, new ToolArchive(address, new string('0', 40), zip.Length, Sha1: true), null, CancellationToken.None));
        Assert.Contains("SHA-1", refused.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(sdk, "cmdline-tools")));

        await AndroidBuildSupport.InstallCommandLineTools(new HttpClient(new Release(address, zip)), sdk, new ToolArchive(address, Convert.ToHexStringLower(SHA1.HashData(zip)), zip.Length, Sha1: true), null, CancellationToken.None);
        Assert.True(File.Exists(Path.Combine(sdk, "cmdline-tools", "latest", "bin", "sdkmanager.bat")));
    }

    /// <summary>
    /// sdkmanager's question is answered yes for Google's SDK license once it was accepted, and the
    /// install goes on, saying how far it has come; not accepted, or another license asked, it is
    /// answered no, and the install stops, saying which. A package whose folder is not there once it
    /// ends was not installed, whatever sdkmanager's exit code, and that is said, with what it said.
    /// </summary>
    [Fact]
    public async Task SdkmanagerIsToldYesOnlyForTheLicenseAccepted()
    {
        var told = new Told();
        Directory.CreateDirectory(Path.Combine(_folder, "platform-tools"));
        await AndroidBuildSupport.RunSdkManager(Manager(AndroidBuildSupport.SdkLicense), "java", _folder, ["platform-tools"], licenseAccepted: true, told, CancellationToken.None);
        Assert.Contains(told.Said, said => said.Doing == "Installing the Android SDK and NDK · Installing platform-tools" && said.Fraction == 1f);
        Assert.Contains(told.Said, said => said.Doing == "Installing the Android SDK and NDK · downloading platform-tools_r37.0.1-win.zip (1 of 1)" && said.Fraction == 0f);
        Assert.Contains(told.Said, said => said.Doing == "Installing the Android SDK and NDK · unpacking platform-tools (1 of 1)" && said.Fraction == 0.5f);

        IOException missing = await Assert.ThrowsAsync<IOException>(() => AndroidBuildSupport.RunSdkManager(Manager(AndroidBuildSupport.SdkLicense), "java", _folder, ["platform-tools", "platforms;android-36"], licenseAccepted: true, null, CancellationToken.None));
        Assert.Contains("did not install platforms;android-36", missing.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("platform-tools,", missing.Message, StringComparison.Ordinal);

        IOException unaccepted = await Assert.ThrowsAsync<IOException>(() => AndroidBuildSupport.RunSdkManager(Manager(AndroidBuildSupport.SdkLicense), "java", _folder, ["platform-tools"], licenseAccepted: false, null, CancellationToken.None));
        Assert.Contains("asked for android-sdk-license to be accepted, which was not", unaccepted.Message, StringComparison.Ordinal);

        IOException other = await Assert.ThrowsAsync<IOException>(() => AndroidBuildSupport.RunSdkManager(Manager("android-sdk-preview-license"), "java", _folder, ["platform-tools"], licenseAccepted: true, null, CancellationToken.None));
        Assert.Contains("android-sdk-preview-license", other.Message, StringComparison.Ordinal);
    }

    /// <summary>Google's SDK license is read from its list of packages, its text as the list holds it; a list without it is refused.</summary>
    [Fact]
    public async Task TheSdksLicenseIsReadFromGooglesList()
    {
        var address = new Uri("https://dl.google.com/android/repository/repository2-3.xml");
        byte[] list = Encoding.UTF8.GetBytes("""
            <sdk:sdk-repository xmlns:sdk="http://schemas.android.com/sdk/android/repo/repository2/03">
              <license id="android-sdk-preview-license" type="text">Preview terms</license>
              <license id="android-sdk-license" type="text">Terms &amp; Conditions
            1. Introduction</license>
            </sdk:sdk-repository>
            """);
        string read = await AndroidBuildSupport.SdkLicenseText(new HttpClient(new Release(address, list)), address, CancellationToken.None);
        Assert.Equal(["Terms & Conditions", "1. Introduction"], read.ReplaceLineEndings().Split(Environment.NewLine));

        byte[] none = Encoding.UTF8.GetBytes("<sdk-repository />");
        await Assert.ThrowsAsync<InvalidDataException>(() => AndroidBuildSupport.SdkLicenseText(new HttpClient(new Release(address, none)), address, CancellationToken.None));
    }

    /// <summary>A stand-in sdkmanager that asks for <paramref name="license"/> to be accepted, and installs once it is.</summary>
    private string Manager(string license)
    {
        if (OperatingSystem.IsWindows())
        {
            string script = Path.Combine(_folder, $"sdkmanager-{license}.cmd");
            File.WriteAllText(script, $"""
                @echo off
                echo License {license}:
                echo ---------------------------------------
                echo The terms.
                set /p answer=Accept? (y/N):{" "}
                if /i not "%answer%"=="y" exit /b 1
                echo https://dl.google.com/android/repository/platform-tools_r37.0.1-win.zip...
                echo Unzipping platform-tools......
                echo [=======                                ] 20%% Installing platform-tools
                echo [=======================================] 100%% Installing platform-tools
                exit /b 0
                """);
            return script;
        }

        string shell = Path.Combine(_folder, $"sdkmanager-{license}");
        File.WriteAllText(shell, $"""
            #!/bin/sh
            echo "License {license}:"
            echo "---------------------------------------"
            printf 'Accept? (y/N): '
            read answer
            [ "$answer" = "y" ] || exit 1
            echo "https://dl.google.com/android/repository/platform-tools_r37.0.1-win.zip..."
            echo "Unzipping platform-tools......"
            echo "[=======                                ] 20% Installing platform-tools"
            echo "[=======================================] 100% Installing platform-tools"
            exit 0
            """);
        File.SetUnixFileMode(shell, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return shell;
    }

    /// <summary>What an install said of how far it has come, kept as it says it.</summary>
    private sealed class Told : IProgress<WebBuildSupportProgress>
    {
        public List<WebBuildSupportProgress> Said { get; } = [];

        public void Report(WebBuildSupportProgress value)
        {
            lock (Said)
            {
                Said.Add(value);
            }
        }
    }

    /// <summary>A zip of files and their text.</summary>
    private static byte[] Zip(params (string Path, string Text)[] files)
    {
        using var made = new MemoryStream();
        using (var zip = new ZipArchive(made, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string path, string text) in files)
            {
                using Stream entry = zip.CreateEntry(path).Open();
                entry.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        return made.ToArray();
    }

    /// <summary>A gzipped tar of files and their text.</summary>
    private static byte[] TarGz(params (string Path, string Text)[] files)
    {
        using var made = new MemoryStream();
        using (var gzip = new GZipStream(made, CompressionLevel.Fastest, leaveOpen: true))
        using (var tar = new TarWriter(gzip, TarEntryFormat.Pax, leaveOpen: true))
        {
            foreach ((string path, string text) in files)
            {
                tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, path) { DataStream = new MemoryStream(Encoding.UTF8.GetBytes(text)) });
            }
        }

        return made.ToArray();
    }

    /// <summary>A download that is not Gradle as released is refused, and leaves nothing behind.</summary>
    [Fact]
    public async Task ADownloadThatIsNotGradleIsRefused()
    {
        byte[] archive = Archive("gradle/bin/gradle");
        var address = new Uri("https://services.gradle.org/distributions/gradle.zip");
        bool added = false;

        await Assert.ThrowsAsync<InvalidDataException>(() => AndroidBuildSupport.Install(new HttpClient(new Release(address, archive)), _folder, address, new string('0', 64), archive.Length, _ =>
        {
            added = true;
            return Task.CompletedTask;
        }, null, CancellationToken.None));

        Assert.False(added);
        Assert.Empty(Directory.GetFileSystemEntries(_folder));
    }

    private static Func<string, string?> Variables(params (string Name, string Value)[] set) =>
        name => set.FirstOrDefault(each => each.Name == name).Value;

    private string Sdk(string name)
    {
        string sdk = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.Combine(sdk, "platform-tools"));
        return sdk;
    }

    private static string Ndk(string folder, string version, bool tools = true)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "source.properties"), $"Pkg.Desc = Android NDK\nPkg.Revision = {version}\n");
        if (tools)
        {
            Directory.CreateDirectory(Path.Combine(folder, "toolchains", "llvm", "prebuilt", AndroidBuildSupport.NdkHost, "bin"));
        }

        return folder;
    }

    private static string Java(string home, string version)
    {
        Directory.CreateDirectory(Path.Combine(home, "bin"));
        File.WriteAllText(Path.Combine(home, "bin", OperatingSystem.IsWindows() ? "java.exe" : "java"), string.Empty);
        File.WriteAllText(Path.Combine(home, "release"), $"IMPLEMENTOR=\"Someone\"\nJAVA_VERSION=\"{version}\"\n");
        return home;
    }

    /// <summary>A zip holding one file, which says it is Gradle's own.</summary>
    private static byte[] Archive(string file)
    {
        using var made = new MemoryStream();
        using (var zip = new ZipArchive(made, ZipArchiveMode.Create, leaveOpen: true))
        {
            using Stream entry = zip.CreateEntry(file).Open();
            entry.Write(Encoding.UTF8.GetBytes("Gradle's own"));
        }

        return made.ToArray();
    }

    private sealed class Release(Uri address, byte[] archive) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(request.RequestUri == address
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(archive) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
