// Writes THIRD-PARTY-NOTICES.txt into an editor the Build workflow built, which Help > About opens: the
// notices of everything the editor carries that is other people's, as a built game's are written.
//
//     dotnet run -c Release tools/editor-notices.cs -- <the editor's folder>
//
// Run after the editor is built, on the machine that built it: the crates' license files are read from
// Cargo's registry and the packages' from NuGet's folder there, and the engine's library is asked about
// for this machine's platform, the editor's. In Release, as the view models it is built with build the
// engine's library too, which the editor's build left built in Release. See ThirdPartyNotices.ForEditor.

#:project ../dotnet/src/Abyss.Editor.ViewModels/Abyss.Editor.ViewModels.csproj

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Abyss.Editor.ViewModels;

if (args is not [string editor])
{
    Console.Error.WriteLine("usage: dotnet run -c Release tools/editor-notices.cs -- <the editor's folder>");
    return 2;
}

string repository = Path.GetFullPath(Path.Combine(Here(), ".."));
editor = Path.GetFullPath(editor);

// The crates linked into the engine's library, as the editor's build builds it: its default features, for this machine.
// Not offline: the workspace's members bring their dev-dependencies into what cargo resolves, such as
// jni's JVM for abyss-core's Java tests, which a build downloads none of.
var start = new ProcessStartInfo(Cargo()) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
foreach (string argument in (string[])["metadata", "--format-version", "1", "--manifest-path", Path.Combine(repository, "rust", "crates", "abyss-ffi", "Cargo.toml"), "--filter-platform", ThirdPartyNotices.Target])
{
    start.ArgumentList.Add(argument);
}

using Process cargo = Process.Start(start) ?? throw new InvalidOperationException("cargo could not be started");
Task<string> errors = cargo.StandardError.ReadToEndAsync();
string metadata = cargo.StandardOutput.ReadToEnd();
cargo.WaitForExit();
if (cargo.ExitCode != 0)
{
    Console.Error.WriteLine($"cargo metadata failed: {errors.Result.Trim()}");
    return 1;
}

// Its NuGet packages, as its restore keeps them.
string assets = Path.Combine(repository, "dotnet", "src", "Abyss.Editor.App", "obj", NuGetAssets.FileName);
IReadOnlyList<NuGetPackage> nuget = NuGetAssets.Read(File.ReadAllText(assets));

// The .NET runtimes it carries, where it is self-contained: .NET's and ASP.NET Core's runtime packs, as its
// deps.json names them.
string packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } set
    ? set
    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
List<ThirdPartyNotice> runtimes = [];
string deps = Path.Combine(editor, "AbyssEditor.deps.json");
if (File.Exists(deps))
{
    using JsonDocument read = JsonDocument.Parse(File.ReadAllText(deps));
    List<string> libraries = [.. read.RootElement.GetProperty("libraries").EnumerateObject().Select(library => library.Name)];
    (string Framework, Func<string, string, string, ThirdPartyNotice?> Notice)[] carried =
    [
        ("Microsoft.NETCore.App", ThirdPartyNotices.DotNetRuntime),
        ("Microsoft.AspNetCore.App", ThirdPartyNotices.AspNetCoreRuntime),
    ];
    foreach ((string framework, Func<string, string, string, ThirdPartyNotice?> notice) in carried)
    {
        string prefix = $"runtimepack.{framework}.Runtime.{ThirdPartyNotices.Runtime}/";
        if (libraries.FirstOrDefault(name => name.StartsWith(prefix, StringComparison.Ordinal)) is { } pack)
        {
            runtimes.Add(notice(packages, ThirdPartyNotices.Runtime, pack[prefix.Length..])
                ?? throw new InvalidOperationException($"the editor carries {framework} {pack[prefix.Length..]}, whose runtime pack is not in {packages}"));
        }
    }
}

// Which of the crates' dependencies are built for this machine: those whose conditions hold for it.
RustCfg target = RustCfg.Of(ThirdPartyNotices.Target, Path.Combine(Path.GetDirectoryName(Cargo()) ?? string.Empty, OperatingSystem.IsWindows() ? "rustc.exe" : "rustc"), repository);
IReadOnlyList<ThirdPartyNotice> notices = ThirdPartyNotices.ForEditor(metadata, nuget, editor, runtimes, target);
string file = Path.Combine(editor, ThirdPartyNotices.FileName);
File.WriteAllText(file, ThirdPartyNotices.ComposeEditor(notices), new UTF8Encoding(false));
Console.WriteLine($"{notices.Count} notices into {file}{(runtimes.Count == 0 ? ", and no .NET runtime, which it does not carry" : string.Empty)}");
return 0;

static string Here([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;

// Cargo, as the build finds it: in Cargo's home, where rustup puts it, or on the path.
static string Cargo()
{
    string home = Environment.GetEnvironmentVariable("CARGO_HOME") is { Length: > 0 } set
        ? set
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cargo");
    string cargo = Path.Combine(home, "bin", OperatingSystem.IsWindows() ? "cargo.exe" : "cargo");
    return File.Exists(cargo) ? cargo : "cargo";
}
