// Releases the editor to the website as an engine version, for the Hub to install, from what the Build workflow
// left: its editor-win-x64 folder and its editor-linux-x64.tar.gz and editor-osx-arm64.tar.gz, in one folder:
//
//     dotnet run tools/release-editor.cs -- <version, 0.1.0> <folder> [--notes notes.md] [--channel Alpha] [--rust 1.98.1] [--draft]
//
// ABYSS_RELEASES_TOKEN is an access token with the Releases scope, which only a platform admin makes, on the
// website's Access tokens page; where it is unset, the first line of ~/.abyss/releases-token. ABYSS_SITE is the
// website, https://abyssengine.net when unset. The token is never written out.
//
// Each platform's editor is zipped with a requirements.json at its root, what a machine needs before the Hub
// installs it: the .NET SDK a game's C# is compiled with, the Rust a game's own Rust and its player are built
// with (--rust, the version the Build workflow's stable was, this computer's rustc where unsaid), and the
// platform's own build tools. A version of the number is made on the website, or the one made already taken,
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
string? rust = Option("--rust");
bool draft = rest.Remove("--draft");
if (rest is not [string version, string from] || !Regex.IsMatch(version, @"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$"))
{
    Console.Error.WriteLine("Usage: dotnet run tools/release-editor.cs -- <version, 0.1.0> <folder> [--notes notes.md] [--channel Alpha] [--rust 1.98.1] [--draft]");
    return 2;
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

rust ??= Rustc();
if (rust is null)
{
    return Fail("No Rust version: say --rust, the version the Build workflow's stable was.");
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
        writer.WriteStartObject("packages");
        writer.WriteStartArray("apt");
        // Bevy's libraries, and the clang and zlib .NET's NativeAOT links a game with, which a GitHub runner has
        // already and a fresh machine does not.
        foreach (string package in new[] { "pkg-config", "libasound2-dev", "libudev-dev", "libx11-dev", "libxkbcommon-dev", "clang", "zlib1g-dev" })
        {
            writer.WriteStringValue(package);
        }

        writer.WriteEndArray();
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
        writer.WriteString("version", "10.0.100");
        writer.WriteString("rollForward", "latestFeature");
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

string notes = notesFile is not null ? File.ReadAllText(notesFile) : string.Empty;
using var body = new MemoryStream();
using (var writer = new Utf8JsonWriter(body))
{
    writer.WriteStartObject();
    writer.WriteString("version", version);
    writer.WriteString("channel", channel);
    writer.WriteString("releaseNotes", notes.Length > 0 ? notes : null);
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

// This computer's Rust, which the Build workflow's stable was where both were the latest.
static string? Rustc()
{
    try
    {
        var start = new ProcessStartInfo("rustc", "--version") { RedirectStandardOutput = true, UseShellExecute = false };
        using Process process = Process.Start(start)!;
        string said = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return Regex.Match(said, @"\d+\.\d+\.\d+") is { Success: true } found ? found.Value : null;
    }
    catch (System.ComponentModel.Win32Exception)
    {
        return null;
    }
}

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
