// Releases the editor to the website as an engine version, for the Hub to install, from what the Build workflow
// left: its editor-win-x64 folder and its editor-linux-x64.tar.gz and editor-osx-arm64.tar.gz, in one folder:
//
//     dotnet run tools/release-editor.cs -- <version, 0.1.0> <folder> [--notes notes.md] [--channel Alpha] [--draft]
//
// ABYSS_RELEASES_TOKEN is an access token with the Releases scope, which only a platform admin makes, on the
// website's Access tokens page; where it is unset, the first line of ~/.abyss/releases-token. ABYSS_SITE is the
// website, https://abyssengine.net when unset. The token is never written out.
//
// The version's notes, which the website's Download page and the Hub show, come from CHANGELOG.md unless --notes names
// a file. A Stable or LTS version's are its own section, from its heading to the next, and one with none is not
// released. An Alpha or Beta version has no section: its notes are ## Unreleased as it stands, every change since the
// last Stable or LTS, which stays there until the next one renames it.
//
// Each platform's editor is zipped with a requirements.json at its root, what a machine needs before the Hub
// installs it: the .NET SDK a game's C# is compiled with, as global.json names it, the Rust a game's own Rust and
// its player are built with, the release rust/rust-toolchain.toml pins, and the platform's own build tools. A
// version of the number is made on the website, or the one made already taken,
// each platform's build uploaded into it, and the version published, unless --draft.

using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

List<string> rest = [.. args];
string? Option(string name)
{
    int at = rest.IndexOf(name);
    if (at < 0 || at + 1 >= rest.Count)
    {
        return null;
    }

    string value = rest[at + 1];
    rest.RemoveRange(at, 2);
    return value;
}

string? notesFile = Option("--notes");
// Alpha until 1.0: a version before it does not promise what Stable says.
string channel = Option("--channel") ?? "Alpha";
// The channels the website lists a version in, as the Release editor workflow offers them.
string[] channels = ["Alpha", "Beta", "Stable", "LongTermSupport"];
bool lasting = channel is "Stable" or "LongTermSupport";
bool draft = rest.Remove("--draft");
if (rest is not [string version, string from] || !Regex.IsMatch(version, @"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$"))
{
    Console.Error.WriteLine("Usage: dotnet run tools/release-editor.cs -- <version, 0.1.0> <folder> [--notes notes.md] [--channel Alpha] [--draft]");
    return 2;
}

if (!channels.Contains(channel))
{
    return Fail($"No channel {channel}: one of {string.Join(", ", channels)}.");
}

string site = (Environment.GetEnvironmentVariable("ABYSS_SITE") is { Length: > 0 } named ? named : "https://abyssengine.net").TrimEnd('/');
string kept = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".abyss", "releases-token");
string token = Environment.GetEnvironmentVariable("ABYSS_RELEASES_TOKEN") is { Length: > 0 } given ? given
    : File.Exists(kept) ? File.ReadLines(kept).FirstOrDefault()?.Trim() ?? string.Empty
    : string.Empty;
if (token.Length == 0)
{
    return Fail($"No token: set ABYSS_RELEASES_TOKEN, or put one in {kept}, an access token with the Releases scope from the website's Access tokens page.");
}

string repository = Path.GetFullPath(Path.Combine(Here(), ".."));

string notes;
if (notesFile is not null)
{
    notes = File.ReadAllText(notesFile).Trim();
}
else
{
    string[] changelog = File.ReadAllText(Path.Combine(repository, "CHANGELOG.md")).ReplaceLineEndings("\n").Split('\n');
    int own = Array.FindIndex(changelog, line => line == $"## {version}" || line.StartsWith($"## {version} ", StringComparison.Ordinal));
    int heading = lasting ? own : Array.FindIndex(changelog, line => line.TrimEnd() == "## Unreleased");
    if (lasting && heading < 0)
    {
        return Fail($"CHANGELOG.md has no section for {version}: rename its ## Unreleased to ## {version} - <date>, and start a new ## Unreleased above it.");
    }

    if (!lasting && own >= 0)
    {
        return Fail($"CHANGELOG.md has a section for {version}, which only a Stable or LTS version has: a {channel} version's notes are ## Unreleased, left as it is.");
    }

    if (heading < 0)
    {
        return Fail($"CHANGELOG.md has no ## Unreleased, which a {channel} version's notes are.");
    }

    int end = Array.FindIndex(changelog, heading + 1, line => line.StartsWith("## ", StringComparison.Ordinal));
    notes = string.Join('\n', changelog[(heading + 1)..(end < 0 ? changelog.Length : end)]).Trim();
}

if (notes.Length == 0)
{
    return Fail($"{version}'s notes say nothing: write its changes in CHANGELOG.md.");
}

// What a machine needs is what the engine is built with: the Rust release rust-toolchain.toml pins, and the .NET SDK
// global.json names, with the newer ones it rolls forward to.
string toolchain = File.ReadAllText(Path.Combine(repository, "rust", "rust-toolchain.toml"));
if (Regex.Match(toolchain, @"channel\s*=\s*""(\d+\.\d+\.\d+)""") is not { Success: true } pinned)
{
    return Fail("rust/rust-toolchain.toml pins no Rust release, 1.100.0 say, so no editor says which Rust it needs.");
}

string rust = pinned.Groups[1].Value;
string dotnetSdk;
string rollForward;
using (JsonDocument global = JsonDocument.Parse(File.ReadAllText(Path.Combine(repository, "global.json"))))
{
    JsonElement sdk = global.RootElement.GetProperty("sdk");
    dotnetSdk = sdk.GetProperty("version").GetString()!;
    rollForward = sdk.GetProperty("rollForward").GetString()!;
}

// Each platform: where its editor is, what it runs, and what its machine needs besides the .NET SDK and Rust.
(string Platform, string Runtime, string Executable, Action<Utf8JsonWriter> Tools)[] platforms =
[
    ("WindowsX64", "win-x64", "AbyssEditor.exe", writer =>
    {
        writer.WriteString("tool", "msvc-build-tools");
        writer.WriteString("version", "17");
        writer.WriteString("for", "builds");
    }),
    ("LinuxX64", "linux-x64", "AbyssEditor", writer =>
    {
        writer.WriteString("tool", "linux-packages");
        writer.WriteString("for", "builds");
        // Bevy's libraries - pkg-config, ALSA, udev, X11, xkbcommon - and the clang and zlib .NET's NativeAOT links a
        // game with, which a GitHub runner has already and a fresh machine does not; by each package manager's names,
        // each list installed in that system's container and its headers found.
        writer.WriteStartObject("packages");
        foreach ((string manager, string[] packages) in (ReadOnlySpan<(string, string[])>)
        [
            ("apt", ["pkg-config", "libasound2-dev", "libudev-dev", "libx11-dev", "libxkbcommon-dev", "clang", "zlib1g-dev"]),
            ("dnf", ["pkgconf-pkg-config", "alsa-lib-devel", "systemd-devel", "libX11-devel", "libxkbcommon-devel", "clang", "zlib-devel"]),
            ("pacman", ["pkgconf", "alsa-lib", "systemd-libs", "libx11", "libxkbcommon", "clang", "zlib"]),
            ("zypper", ["pkg-config", "alsa-devel", "libudev-devel", "libX11-devel", "libxkbcommon-devel", "clang", "zlib-devel"]),
        ])
        {
            writer.WriteStartArray(manager);
            foreach (string package in packages)
            {
                writer.WriteStringValue(package);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }),
    // The program in the editor's app, Abyss Engine.app (EditorBundle.Executable).
    ("MacOSArm64", "osx-arm64", "Abyss Engine.app/Contents/MacOS/AbyssEditor", writer =>
    {
        writer.WriteString("tool", "xcode-clt");
        writer.WriteString("for", "builds");
    }),
];

string work = Path.Combine(Path.GetTempPath(), $"abyss-editor-{version}");
if (Directory.Exists(work))
{
    Directory.Delete(work, recursive: true);
}

Directory.CreateDirectory(work);
var zips = new List<(string Platform, string Executable, string Zip)>();
foreach ((string platform, string runtime, string executable, Action<Utf8JsonWriter> tools) in platforms)
{
    // The Windows editor is a folder; the others a tar, which keeps what is executable as it was built.
    string folder = Path.Combine(from, $"editor-{runtime}");
    string tar = Path.Combine(from, $"editor-{runtime}.tar.gz");
    if (!Directory.Exists(folder))
    {
        if (!File.Exists(tar))
        {
            Console.WriteLine($"No editor for {platform} in {from}: left out.");
            continue;
        }

        folder = Path.Combine(work, runtime);
        Directory.CreateDirectory(folder);
        if (Run("tar", "-xzf", tar, "-C", folder) != 0)
        {
            return Fail($"{tar} did not unpack.");
        }
    }

    if (!File.Exists(Path.Combine(folder, executable)))
    {
        return Fail($"The {platform} editor has no {executable}.");
    }

    using (FileStream file = File.Create(Path.Combine(folder, "requirements.json")))
    using (var writer = new Utf8JsonWriter(file, new JsonWriterOptions { Indented = true }))
    {
        writer.WriteStartObject();
        writer.WriteStartArray("requirements");
        writer.WriteStartObject();
        writer.WriteString("tool", "dotnet-sdk");
        writer.WriteString("version", dotnetSdk);
        writer.WriteString("rollForward", rollForward);
        writer.WriteString("for", "scripts");
        writer.WriteEndObject();
        writer.WriteStartObject();
        writer.WriteString("tool", "rust");
        writer.WriteString("version", rust);
        writer.WriteString("for", "builds");
        writer.WriteEndObject();
        writer.WriteStartObject();
        tools(writer);
        writer.WriteEndObject();
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    string zip = Path.Combine(work, $"AbyssEditor-{version}-{runtime}.zip");
    ZipFile.CreateFromDirectory(folder, zip, CompressionLevel.Optimal, includeBaseDirectory: false);
    zips.Add((platform, executable, zip));
    Console.WriteLine($"{platform}: {new FileInfo(zip).Length / 1048576d:0.0} MB");
}

if (zips.Count == 0)
{
    return Fail($"No editor in {from}.");
}

using var http = new HttpClient { BaseAddress = new Uri(site + "/"), Timeout = TimeSpan.FromMinutes(60) };
http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
http.DefaultRequestHeaders.UserAgent.ParseAdd("AbyssEditorRelease/1");

using var body = new MemoryStream();
using (var writer = new Utf8JsonWriter(body))
{
    writer.WriteStartObject();
    writer.WriteString("version", version);
    writer.WriteString("channel", channel);
    writer.WriteString("releaseNotes", notes);
    writer.WriteEndObject();
}

HttpResponseMessage created = await http.PostAsync("api/v1/admin/engine-versions", new ByteArrayContent(body.ToArray()) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } });
string id;
if (created.StatusCode == HttpStatusCode.Conflict && await Existing(version) is string other)
{
    id = other;
    Console.WriteLine($"{version} is on {site} already: the builds go into it.");
}
else if (!created.IsSuccessStatusCode)
{
    return Fail($"The website made no engine version {version}: {await Said(created)}");
}
else
{
    using JsonDocument made = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
    id = made.RootElement.GetProperty("id").GetString()!;
}

foreach ((string platform, string executable, string zip) in zips)
{
    using var form = new MultipartFormDataContent();
    var content = new StreamContent(File.OpenRead(zip));
    content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
    form.Add(content, "File", Path.GetFileName(zip));
    form.Add(new StringContent(executable), "ExecutablePath");
    HttpResponseMessage uploaded = await http.PutAsync($"api/v1/admin/engine-versions/{id}/builds/{platform}", form);
    if (!uploaded.IsSuccessStatusCode)
    {
        return Fail($"The {platform} editor was not taken: {await Said(uploaded)}");
    }

    Console.WriteLine($"uploaded the {platform} editor");
}

if (draft)
{
    Console.WriteLine($"{version} is a draft on {site}; publish it once it holds what it should.");
    return 0;
}

HttpResponseMessage published = await http.PostAsync($"api/v1/admin/engine-versions/{id}/publish", null);
if (!published.IsSuccessStatusCode)
{
    return Fail($"{version} was not published: {await Said(published)}");
}

Console.WriteLine($"Abyss Engine {version} is out on {site}, for the Hub to install.");
return 0;

// The engine version of the number, by its id; null where there is none.
async Task<string?> Existing(string wanted)
{
    for (int page = 1; page <= 100; page++)
    {
        using JsonDocument listed = JsonDocument.Parse(await http.GetStringAsync($"api/v1/admin/engine-versions?page={page}&pageSize=100"));
        JsonElement items = listed.RootElement.GetProperty("items");
        foreach (JsonElement item in items.EnumerateArray())
        {
            if (item.GetProperty("version").GetString() == wanted)
            {
                return item.GetProperty("id").GetString();
            }
        }

        if (items.GetArrayLength() < 100)
        {
            return null;
        }
    }

    return null;
}

static string Here([System.Runtime.CompilerServices.CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;

static int Run(string program, params string[] arguments)
{
    var start = new ProcessStartInfo(program) { UseShellExecute = false };
    foreach (string argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    using Process process = Process.Start(start)!;
    process.WaitForExit();
    return process.ExitCode;
}

static async Task<string> Said(HttpResponseMessage response)
{
    string body = await response.Content.ReadAsStringAsync();
    try
    {
        using JsonDocument problem = JsonDocument.Parse(body);
        if (problem.RootElement.TryGetProperty("detail", out JsonElement detail) && detail.GetString() is { Length: > 0 } text)
        {
            return text;
        }
    }
    catch (JsonException)
    {
        // Not a problem the website wrote: said as it came.
    }

    return $"{(int)response.StatusCode} {response.ReasonPhrase}";
}

static int Fail(string why)
{
    Console.Error.WriteLine(why);
    return 1;
}
