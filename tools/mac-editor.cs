// Makes the editor the Build workflow built on a Mac into Abyss Engine.app, and signs it: what the Hub installs
// on a Mac, which the Dock and the menu bar show by its name and its icon.
//
//     dotnet run -c Release tools/mac-editor.cs -- <the editor's folder> <where the app goes>
//
// Signed with ABYSS_SIGN_APP, the Developer ID Application identity the keychain holds, under the hardened
// runtime, and notarized with ABYSS_NOTARY_PROFILE, the notarytool profile stored with the credentials to
// notarize with, its ticket stapled to it; ad hoc where no identity is given. Its icon is the editor's two layers
// on Apple's plate, made by the engine's library as a game's is: in Release, as the view models build that
// library too, which the editor's build left built in Release. Away from a Mac the app is made and not signed.
// See EditorBundle.

#:project ../dotnet/src/Abyss.Editor.ViewModels/Abyss.Editor.ViewModels.csproj

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Abyss.Core;
using Abyss.Editor.ViewModels;

if (args is not [string editor, string into])
{
    Console.Error.WriteLine("usage: dotnet run -c Release tools/mac-editor.cs -- <the editor's folder> <where the app goes>");
    return 2;
}

string logo = Path.Combine(Here(), "..", "assets", "icons", "logo");
var icons = new Dictionary<int, byte[]>();
foreach (int size in MacBundle.IconSizes)
{
    icons[size] = LayeredIcon.MacPng(Path.Combine(logo, "abyss_macos_background.png"), 0xFFFFFFFF, Path.Combine(logo, "abyss_macos_foreground.png"), size);
}

string? identity = OperatingSystem.IsMacOS() && Environment.GetEnvironmentVariable("ABYSS_SIGN_APP") is { Length: > 0 } named ? named : null;
string entitlements = Path.Combine(Path.GetTempPath(), $"abyss-editor-{Guid.NewGuid():N}.entitlements");

// The code in the editor's NuGet packages, the SDK's library for a Mac, signed where they are, before the app is
// made of them: Apple's notary looks inside them, and the SDK the workflow uploads after is then the same.
if (identity is not null)
{
    foreach (string package in Directory.EnumerateFiles(editor, "*.nupkg", SearchOption.AllDirectories))
    {
        foreach (string inside in EditorBundle.SignInside(package, file => Sign(file, withEntitlements: false)))
        {
            Console.WriteLine($"Signed {inside} in {Path.GetFileName(package)}");
        }
    }
}

string app = EditorBundle.Make(editor, into, EngineVersion.Current, icons);
Console.WriteLine($"{app} made of {Path.GetFullPath(editor)}");
if (!OperatingSystem.IsMacOS())
{
    Console.WriteLine("Not signed: codesign is a Mac's.");
    return 0;
}

File.WriteAllText(entitlements, EditorBundle.Entitlements);
try
{
    // Each Mach-O file inside first, then the app, which seals them with everything else in it.
    IReadOnlyList<string> code = EditorBundle.Code(app);
    foreach (string file in code)
    {
        if (!Sign(file, withEntitlements: false))
        {
            return Fail($"{file} was not signed.");
        }
    }

    if (!Sign(app, withEntitlements: true))
    {
        return Fail("The app was not signed.");
    }

    if (Run("codesign", "--verify", "--strict", "--verbose=2", app) != 0)
    {
        return Fail("The app's signature does not hold.");
    }

    Console.WriteLine($"Signed {(identity is null ? "ad hoc" : $"by {identity}")}: the app and the {code.Count} Mach-O files in it.");
}
finally
{
    File.Delete(entitlements);
}

if (identity is null || Environment.GetEnvironmentVariable("ABYSS_NOTARY_PROFILE") is not { Length: > 0 } profile)
{
    Console.WriteLine("Not notarized: no ABYSS_SIGN_APP and ABYSS_NOTARY_PROFILE.");
    return 0;
}

// Sent to Apple as a zip ditto makes, and waited for; its log said where Apple refused it.
string zip = Path.Combine(Path.GetTempPath(), $"abyss-editor-{Guid.NewGuid():N}.zip");
try
{
    if (Run("ditto", "-c", "-k", "--keepParent", app, zip) != 0)
    {
        return Fail("The app was not zipped to be notarized.");
    }

    (int exit, string said) = Capture("xcrun", "notarytool", "submit", zip, "--keychain-profile", profile, "--wait", "--output-format", "json");
    Console.WriteLine(said);
    string? id = null;
    string? status = null;
    try
    {
        using JsonDocument answer = JsonDocument.Parse(said);
        id = answer.RootElement.TryGetProperty("id", out JsonElement i) ? i.GetString() : null;
        status = answer.RootElement.TryGetProperty("status", out JsonElement s) ? s.GetString() : null;
    }
    catch (JsonException)
    {
        // Said in words, not JSON: notarytool failed before Apple answered.
    }

    if (exit != 0 || status != "Accepted")
    {
        if (id is not null)
        {
            Run("xcrun", "notarytool", "log", id, "--keychain-profile", profile);
        }

        return Fail($"Apple did not notarize the app: {status ?? "no answer"}.");
    }
}
finally
{
    File.Delete(zip);
}

if (Run("xcrun", "stapler", "staple", app) != 0)
{
    return Fail("The notarization's ticket was not stapled to the app.");
}

if (Run("spctl", "--assess", "--type", "execute", "--verbose=2", app) != 0)
{
    return Fail("Gatekeeper refuses the app.");
}

Console.WriteLine("Notarized, and the ticket stapled.");
return 0;

// Under the hardened runtime and timestamped for an identity, as notarizing asks; tried three times, as Apple's
// timestamp server sometimes does not answer.
bool Sign(string path, bool withEntitlements)
{
    var arguments = new List<string> { "--force", "--sign", identity ?? "-" };
    if (identity is not null)
    {
        arguments.AddRange(["--options", "runtime", "--timestamp"]);
    }

    if (withEntitlements)
    {
        arguments.AddRange(["--entitlements", entitlements]);
    }

    arguments.Add(path);
    for (int attempt = 0; attempt < 3; attempt++)
    {
        if (Run("codesign", [.. arguments]) == 0)
        {
            return true;
        }
    }

    return false;
}

static int Run(string program, params string[] arguments)
{
    var start = new ProcessStartInfo(program) { UseShellExecute = false };
    foreach (string argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    using Process run = Process.Start(start) ?? throw new InvalidOperationException($"{program} could not be started");
    run.WaitForExit();
    return run.ExitCode;
}

static (int Exit, string Said) Capture(string program, params string[] arguments)
{
    var start = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true };
    foreach (string argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    using Process run = Process.Start(start) ?? throw new InvalidOperationException($"{program} could not be started");
    string said = run.StandardOutput.ReadToEnd();
    run.WaitForExit();
    return (run.ExitCode, said.Trim());
}

static int Fail(string why)
{
    Console.Error.WriteLine(why);
    return 1;
}

static string Here([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
