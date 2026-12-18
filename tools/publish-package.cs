// Publishes one of the engine's packages, as the repository keeps it in packages/, to the Abyss package
// registry, as the packages workflow does for each package whose version the registry lacks:
//
//     dotnet run tools/publish-package.cs -- packages/abyss.physics2d
//
// ABYSS_REGISTRY_TOKEN is an access token with the Read and Publish scopes, publishing for the abyss
// publisher; ABYSS_SITE the website whose registry it goes to, https://abyssengine.net when unset.
//
// The package is packed as the editor's Export packs it (Abyss.Tooling's PackageFiles and PackageArchive,
// written again here so nothing of the engine is built for it): its manifest and notes, and every file
// of its assets, shaders, scripts, rust, native, web, android and ios folders and of the docs its README
// shows but those whose names start with a dot, each listed with its SHA-256 in package.files.json; the
// registry checks every one as it takes it. A package that declares native libraries is published only
// with them built for every runtime the engine runs on. Its version goes up as a draft and is published;
// the first time, the package is then made Public, which waits for the malware scanner, and later
// versions of a Public package wait for it before they are published. A version the registry has
// published already is left as it is. A package that needs another of the packages here waits for
// that one's version here to be published first, as another job of the same run publishes it.

using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

string[] runtimes = ["win-x64", "linux-x64", "osx-arm64"];
string[] folders = ["assets", "shaders", "scripts", "rust", "native", "web", "android", "ios"];
string docs = "docs";
string[] notes = ["README", "CHANGELOG", "LICENSE", "LICENCE"];

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: dotnet run tools/publish-package.cs -- <package folder>");
    return 2;
}

string folder = Path.GetFullPath(args[0]);
string registry = (Environment.GetEnvironmentVariable("ABYSS_SITE") is { Length: > 0 } named ? named : "https://abyssengine.net").TrimEnd('/');
string token = Environment.GetEnvironmentVariable("ABYSS_REGISTRY_TOKEN") ?? string.Empty;
if (token.Length == 0)
{
    return Fail("ABYSS_REGISTRY_TOKEN is not set: an access token with the Read and Publish scopes is needed.");
}

using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "package.json")));
string id = manifest.RootElement.GetProperty("id").GetString()!;
string version = manifest.RootElement.GetProperty("version").GetString()!;
Console.WriteLine($"{id} {version}, to {registry}");

if (manifest.RootElement.TryGetProperty("native", out JsonElement native) && native.GetArrayLength() > 0)
{
    foreach (string runtime in runtimes)
    {
        string built = Path.Combine(folder, "native", runtime);
        if (!Directory.Exists(built) || !Directory.EnumerateFiles(built).Any())
        {
            return Fail($"{id} has no native libraries built for {runtime} (native/{runtime}): it is published with every runtime's.");
        }
    }

    foreach (JsonElement source in native.EnumerateArray())
    {
        if (source.TryGetProperty("licenseFile", out JsonElement license) && !File.Exists(Path.Combine(folder, license.GetString()!)))
        {
            return Fail($"{id}'s {license.GetString()} is missing: a built game's notices carry it.");
        }
    }
}

using var http = new HttpClient { BaseAddress = new Uri(registry + "/"), Timeout = TimeSpan.FromMinutes(10) };
http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

// A version published already is never uploaded again; a draft a run before left is replaced.
bool published = await GetAsync($"api/v1/packages/{id}/versions/{version}") is { } had && had.GetProperty("state").GetString() != "Draft";
if (!published)
{
    // The registry takes no version whose dependency has no published version in its range, and a
    // dependency new with this one is published by another job of the same run, in parallel.
    if (await DependenciesPublishedAsync() is { } missing)
    {
        return Fail(missing);
    }

    string archive = Path.Combine(Path.GetTempPath(), $"{id}-{version}.abypackage");
    int count = Pack(folder, archive);
    Console.WriteLine($"Packed {count} files into {Path.GetFileName(archive)}, {new FileInfo(archive).Length / 1024} KB.");

    using var form = new MultipartFormDataContent();
    var file = new StreamContent(File.OpenRead(archive));
    file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
    form.Add(file, "File", Path.GetFileName(archive));
    using HttpResponseMessage uploaded = await http.PostAsync($"api/v1/packages/{id}/versions", form);
    if (!uploaded.IsSuccessStatusCode)
    {
        return Fail($"The upload was refused: {await ProblemAsync(uploaded)}");
    }

    Console.WriteLine("Uploaded as a draft.");
}

JsonElement package = (await GetAsync($"api/v1/packages/{id}"))!.Value;
bool isPublic = package.GetProperty("visibility").GetString() == "Public"
    || package.TryGetProperty("pendingVisibility", out JsonElement pending) && pending.GetString() == "Public";

if (!published)
{
    // A Public package's new version is scanned as it is uploaded, and published once it is clean; any
    // other's is published at once, and scanned as the package is made Public below.
    if (isPublic && await ScannedAsync() is { } unclean)
    {
        return Fail(unclean);
    }

    if (await PostAsync($"api/v1/packages/{id}/versions/{version}/publish", null) is { } refused)
    {
        return Fail($"Publishing was refused: {refused}");
    }

    Console.WriteLine("Published.");
}
else if (isPublic)
{
    Console.WriteLine($"{id} {version} is published already, and Public: nothing to do.");
    return 0;
}

if (!isPublic)
{
    // Made Public, its published versions are scanned first, and it is Public once they are clean.
    using HttpResponseMessage widened = await http.PutAsync(
        $"api/v1/packages/{id}",
        new StringContent("""{ "visibility": "Public", "price": null, "currency": null }""", Encoding.UTF8, "application/json"));
    if (!widened.IsSuccessStatusCode)
    {
        return Fail($"Making it Public was refused: {await ProblemAsync(widened)}");
    }

    if (await ScannedAsync() is { } unclean)
    {
        return Fail(unclean);
    }

    DateTime until = DateTime.UtcNow.AddMinutes(30);
    while ((await GetAsync($"api/v1/packages/{id}"))!.Value.GetProperty("visibility").GetString() != "Public")
    {
        if (DateTime.UtcNow > until)
        {
            return Fail($"{id} did not become Public within 30 minutes.");
        }

        await Task.Delay(TimeSpan.FromSeconds(5));
    }

    Console.WriteLine("Public.");
}

Console.WriteLine($"{id} {version} is on the registry: {registry}/store/packages/{id}");
return 0;

// Writes the package as an archive, as PackageArchive.Write does; how many files it carries.
int Pack(string from, string to)
{
    List<string> carried = [];
    foreach (string file in Directory.EnumerateFiles(from))
    {
        string name = Path.GetFileName(file);
        if (name == "package.json" || notes.Any(note => name.StartsWith(note, StringComparison.OrdinalIgnoreCase)))
        {
            carried.Add(name);
        }
    }

    foreach (string top in folders.Append(docs).Where(top => Directory.Exists(Path.Combine(from, top))))
    {
        Walk(Path.Combine(from, top), top);
    }

    void Walk(string at, string relative)
    {
        foreach (string file in Directory.EnumerateFiles(at).Where(file => !Path.GetFileName(file).StartsWith('.')))
        {
            carried.Add(relative + "/" + Path.GetFileName(file));
        }

        foreach (string inner in Directory.EnumerateDirectories(at).Where(inner => !Path.GetFileName(inner).StartsWith('.')))
        {
            Walk(inner, relative + "/" + Path.GetFileName(inner));
        }
    }

    carried.Sort(StringComparer.Ordinal);
    File.Delete(to);
    using ZipArchive zip = ZipFile.Open(to, ZipArchiveMode.Create);
    using var stream = new MemoryStream();
    using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
    {
        writer.WriteStartObject();
        writer.WriteNumber("abyssPackageFiles", 1);
        writer.WriteStartObject("files");
        foreach (string path in carried)
        {
            string full = Path.Combine(from, path);
            using (FileStream bytes = File.OpenRead(full))
            {
                writer.WriteString(path, Convert.ToHexStringLower(SHA256.HashData(bytes)));
            }

            using (Stream entry = Entry(zip, path).Open())
            using (FileStream bytes = File.OpenRead(full))
            {
                bytes.CopyTo(entry);
            }
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    using (var text = new StreamWriter(Entry(zip, "package.files.json").Open(), new UTF8Encoding(false)))
    {
        text.Write(Encoding.UTF8.GetString(stream.ToArray()).ReplaceLineEndings("\n") + "\n");
    }

    return carried.Count;
}

// A file's entry, saying it was written at zip's earliest time, as PackageArchive's do: the same files make
// the same archive whenever they were checked out.
ZipArchiveEntry Entry(ZipArchive zip, string path)
{
    ZipArchiveEntry entry = zip.CreateEntry(path, CompressionLevel.Optimal);
    entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
    return entry;
}

// Waits for the malware scanner to be done with the version; why it cannot be published, if it cannot.
async Task<string?> ScannedAsync()
{
    DateTime until = DateTime.UtcNow.AddMinutes(30);
    while (true)
    {
        string scan = (await GetAsync($"api/v1/packages/{id}/versions/{version}"))!.Value.GetProperty("scanState").GetString()!;
        if (scan == "Clean")
        {
            Console.WriteLine("Scanned clean.");
            return null;
        }

        if (scan == "Infected")
        {
            return $"{id} {version} was found infected by the malware scanner.";
        }

        // Pending, or Failed until the scanner tries it again.
        if (DateTime.UtcNow > until)
        {
            return $"{id} {version} was not scanned within 30 minutes: it is {scan}.";
        }

        await Task.Delay(TimeSpan.FromSeconds(5));
    }
}

// Waits for each dependency that is another of the packages here to have the version it has here
// published; why not, if one never is. One outside packages/ the registry has, or refuses the upload.
async Task<string?> DependenciesPublishedAsync()
{
    if (!manifest.RootElement.TryGetProperty("dependencies", out JsonElement needs))
    {
        return null;
    }

    string packages = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder))!;
    foreach (JsonProperty need in needs.EnumerateObject())
    {
        string beside = Path.Combine(packages, need.Name, "package.json");
        if (!File.Exists(beside))
        {
            continue;
        }

        using JsonDocument theirs = JsonDocument.Parse(File.ReadAllText(beside));
        string wanted = theirs.RootElement.GetProperty("version").GetString()!;
        // As long as a first publish takes: its scan, then its package made Public.
        DateTime until = DateTime.UtcNow.AddMinutes(60);
        bool said = false;
        while ((await GetAsync($"api/v1/packages/{need.Name}/versions/{wanted}"))?.GetProperty("state").GetString() != "Published")
        {
            if (DateTime.UtcNow > until)
            {
                return $"{need.Name} {wanted}, which {id} needs, was not published within 60 minutes.";
            }

            if (!said)
            {
                Console.WriteLine($"Waiting for {need.Name} {wanted} to be published first.");
                said = true;
            }

            await Task.Delay(TimeSpan.FromSeconds(15));
        }
    }

    return null;
}

async Task<JsonElement?> GetAsync(string path)
{
    using HttpResponseMessage response = await http.GetAsync(path);
    if (response.StatusCode == HttpStatusCode.NotFound)
    {
        return null;
    }

    if (!response.IsSuccessStatusCode)
    {
        throw new InvalidOperationException($"GET {path}: {await ProblemAsync(response)}");
    }

    return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
}

async Task<string?> PostAsync(string path, HttpContent? content)
{
    using HttpResponseMessage response = await http.PostAsync(path, content);
    return response.IsSuccessStatusCode ? null : await ProblemAsync(response);
}

static async Task<string> ProblemAsync(HttpResponseMessage response)
{
    string body = await response.Content.ReadAsStringAsync();
    try
    {
        using JsonDocument problem = JsonDocument.Parse(body);
        return problem.RootElement.TryGetProperty("detail", out JsonElement detail) && detail.GetString() is { } said
            ? $"{(int)response.StatusCode} {said}"
            : $"{(int)response.StatusCode} {body}";
    }
    catch (JsonException)
    {
        return $"{(int)response.StatusCode} {body[..Math.Min(body.Length, 300)]}";
    }
}

static int Fail(string message)
{
    Console.Error.WriteLine($"::error::{message}");
    return 1;
}
