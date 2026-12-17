#nullable enable

// What Abyss.Packages.targets runs first, before a game's project does anything else: puts back each
// package settings/packages.json lists that the game's packages folder is missing - git leaves out an
// engine package nobody changed - and moves an engine package nobody changed to the version the list
// says, which a teammate's update changed, both from the package registry. Compiled by MSBuild's
// RoslynCodeTaskFactory as the build starts, against .NET Standard, so it reads JSON with the few
// lines below rather than a library a build may not have, and runs in Visual Studio's MSBuild as in
// dotnet's. The engine's tests compile this file too, with ABYSS_RESTORE_TESTED, which leaves the
// MSBuild task out and tests what it does (AbyssPackageRestore).
//
// What it does is what the editor's Package Manager does with Abyss.Tooling's PackageArchive and
// PackageFiles, written again here: which files a package carries, their hashes, and an archive
// checked against them as it is written out.
//
// A version the registry has not is downloaded into it from the website first, abyssengine.net, as
// the editor's Store downloads one: asked with ABYSS_REGISTRY_TOKEN where it is set, a build
// server's, else with the computer's sign-in, which the editor and the Hub keep in the platform's
// store of secrets, else as nobody, which the engine's own packages need no more than. The few
// lines that read that sign-in are the editor's SecretStores, written again here, read only.
//
// A version downloaded is kept only where the website signed it, with a key Abyss.Tooling's PackageSigner
// trusts, and an archive whose signature such a key did not make is refused, from the registry too: as
// PackageSignature reads one, written again here.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
#if !ABYSS_RESTORE_TESTED
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

public sealed class AbyssRestorePackages : Task
{
    /// <summary>The game's folder, its packages folder and settings in it.</summary>
    [Required]
    public string Game { get; set; } = "";

    /// <summary>The registry's folder, as AbyssRegistry or ABYSS_REGISTRY names it; empty for the one the editor's preferences choose.</summary>
    public string Registry { get; set; } = "";

    /// <summary>The file each package put back or moved is added to a line of, which the editor reads and says in its Logs.</summary>
    [Required]
    public string Report { get; set; } = "";

    /// <summary>The website a version the registry has not is downloaded from, as AbyssSite or ABYSS_SITE names it; empty for abyssengine.net.</summary>
    public string Site { get; set; } = "";

    /// <summary>The access token the website is asked with, as AbyssRegistryToken or ABYSS_REGISTRY_TOKEN gives it; empty for the computer's sign-in.</summary>
    public string Token { get; set; } = "";

    /// <summary>"true" where nothing is to be downloaded, as AbyssOffline or ABYSS_OFFLINE says.</summary>
    public string Offline { get; set; } = "";

    public override bool Execute()
    {
        AbyssPackageRestore.Outcome outcome = AbyssPackageRestore.Restore(
            Game,
            AbyssPackageRestore.RegistryFolder(Registry),
            AbyssPackageRestore.WebsiteFor(Site, Token, Offline));
        string list = AbyssPackageRestore.ListIn(Game);
        foreach (string done in outcome.Done)
        {
            Log.LogMessage(MessageImportance.High, "abyss: " + done);
        }

        foreach (string warning in outcome.Warnings)
        {
            Log.LogWarning(null, null, null, list, 0, 0, 0, 0, warning);
        }

        foreach (string error in outcome.Errors)
        {
            Log.LogError(null, null, null, list, 0, 0, 0, 0, error);
        }

        if (outcome.Done.Count > 0)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Report)!);
                File.AppendAllLines(Report, outcome.Done);
            }
            catch (Exception unwritten) when (unwritten is IOException || unwritten is UnauthorizedAccessException)
            {
                // Said in the build's output already; the editor's Logs go without it.
            }
        }

        return !Log.HasLoggedErrors;
    }
}
#endif

/// <summary>What <c>AbyssRestorePackages</c> does: a game's listed packages put back and moved, from a registry.</summary>
public static class AbyssPackageRestore
{
    /// <summary>What the list is called in a game's folder.</summary>
    public const string ListName = "settings/packages.json";

    private const string FilesName = "package.files.json";

    private const string SignatureName = "package.signature.json";

    // Abyss.Core's PackagePath.Docs: the pictures a README shows, which an archive carries and a game's copy leaves out.
    private const string Docs = "docs";

    // Abyss.Tooling's PackageSigner.Site, the public halves of abyssengine.net's keys, which this task cannot
    // reference: TheBuildTrustsTheEditorsKeys holds them equal.
    public static readonly string[] SiteKeys = { "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEHYEkO80/dQITRdPQRg5M/ODjGHfJlR51EZqvxBknagbJISGG9gBu0YZVw2lCg0Maw/bRcNskss33hrpPEWFJcg==" };

    // What a P-256 public key's SubjectPublicKeyInfo starts with, up to the point's X and Y (RFC 5480): the
    // algorithm id-ecPublicKey, the curve secp256r1, and an uncompressed point.
    private static readonly byte[] P256Prefix =
    {
        0x30, 0x59, 0x30, 0x13, 0x06, 0x07, 0x2a, 0x86, 0x48, 0xce, 0x3d, 0x02, 0x01, 0x06, 0x08, 0x2a,
        0x86, 0x48, 0xce, 0x3d, 0x03, 0x01, 0x07, 0x03, 0x42, 0x00, 0x04,
    };

    // Abyss.Core's PackagePath.Folders, which this task cannot reference: EveryFolderAPackageCarriesIsPutBack holds them equal.
    private static readonly string[] Folders = { "assets", "shaders", "scripts", "rust", "native", "web", "android", "ios" };

    private static readonly string[] Notes = { "README", "CHANGELOG", "LICENSE", "LICENCE" };

    /// <summary>What was done, what was left as it is and why, and what could not be done.</summary>
    public sealed class Outcome
    {
        /// <summary>Each package put back or moved, a line each: "put back abyss.physics3d 0.9.0 from the registry".</summary>
        public List<string> Done { get; } = new List<string>();

        /// <summary>Each package left as it is although the list says otherwise, and why.</summary>
        public List<string> Warnings { get; } = new List<string>();

        /// <summary>Each package that could not be had as the list says, which stops the build.</summary>
        public List<string> Errors { get; } = new List<string>();
    }

    /// <summary>The list's file in the game <paramref name="game"/>.</summary>
    public static string ListIn(string game) => Path.Combine(game, "settings", "packages.json");

    /// <summary>
    /// The registry's folder: the one <paramref name="given"/>, where it names one; else the one the
    /// editor's preferences choose (editor.json's "registry"); else the editor's default, as
    /// PackageRegistry.DefaultFolder and EditorPreferences.DefaultFile are.
    /// </summary>
    public static string RegistryFolder(string? given)
    {
        if (!string.IsNullOrWhiteSpace(given))
        {
            return Path.GetFullPath(given!.Trim());
        }

        string engine = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AbyssEngine");
        try
        {
            string preferences = Path.Combine(engine, "editor.json");
            if (File.Exists(preferences)
                && new Json(File.ReadAllText(preferences)).Document() is Dictionary<string, object?> read
                && read.TryGetValue("registry", out object? chosen)
                && chosen is string folder
                && folder.Length > 0)
            {
                return folder;
            }
        }
        catch (Exception unread) when (unread is IOException || unread is UnauthorizedAccessException || unread is FormatException)
        {
            // The editor starts from none as well (EditorPreferences).
        }

        return Path.Combine(engine, "Registry");
    }

    /// <summary>
    /// Puts back each package the game's list names that its packages folder is missing, and moves
    /// each engine package nobody changed to the version the list says, from <paramref name="registry"/>,
    /// each version it has not downloaded into it from <paramref name="website"/> first where one is
    /// given; nothing where the game has no list. Signatures are checked with <paramref name="keys"/>,
    /// the public halves in base64, else <see cref="TrustedKeys"/>.
    /// </summary>
    public static Outcome Restore(string game, string registry, Website? website = null, List<string>? keys = null)
    {
        var outcome = new Outcome();
        List<string> trusted = keys ?? TrustedKeys();
        string list = ListIn(game);
        if (!File.Exists(list))
        {
            return outcome;
        }

        List<Listed> listed;
        try
        {
            listed = Read(File.ReadAllText(list));
        }
        catch (Exception unread) when (unread is IOException || unread is UnauthorizedAccessException || unread is FormatException)
        {
            outcome.Errors.Add(ListName + " cannot be read, so no package of it is put back: " + unread.Message);
            return outcome;
        }

        // What the registry has not, downloaded into it from the website first, all asked for at once.
        var refused = new Dictionary<string, string>(StringComparer.Ordinal);
        if (website != null)
        {
            List<(string Id, string Version)> wanted = listed.Where(package => Wants(game, registry, package)).Select(package => (package.Id, package.Version)).ToList();
            if (wanted.Count > 0)
            {
                refused = website.Fetch(wanted, registry, outcome.Done, trusted);
            }
        }

        foreach (Listed package in listed)
        {
            try
            {
                Bring(game, registry, package, outcome, refused.TryGetValue(package.Id, out string? why) ? why : null, trusted);
            }
            catch (Exception failed) when (failed is IOException || failed is UnauthorizedAccessException || failed is InvalidDataException || failed is FormatException)
            {
                outcome.Errors.Add(package.Id + " " + package.Version + " could not be put back from the registry at " + registry + ": " + failed.Message);
            }
        }

        return outcome;
    }

    /// <summary>
    /// The keys a build trusts, the public halves in base64: the website's, and the one ABYSS_PACKAGE_KEY
    /// gives, a website run for development, as PackageSigner.Trusted is.
    /// </summary>
    public static List<string> TrustedKeys()
    {
        var keys = new List<string>(SiteKeys);
        string? named = Environment.GetEnvironmentVariable("ABYSS_PACKAGE_KEY");
        if (!string.IsNullOrWhiteSpace(named))
        {
            keys.Add(named!.Trim());
        }

        return keys;
    }

    /// <summary>
    /// Who signed an archive whose package.files.json is <paramref name="files"/> and package.signature.json
    /// <paramref name="signature"/>, as Abyss.Tooling's PackageSignature reads it: null where it holds none,
    /// else the id of the key, <paramref name="trusted"/> where it is one of <paramref name="keys"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">It is not a signature, or a trusted key did not sign those files.</exception>
    private static string? SignedBy(byte[] files, byte[]? signature, List<string> keys, out bool trusted)
    {
        trusted = false;
        if (signature == null)
        {
            return null;
        }

        string id;
        byte[] signed;
        try
        {
            if (!(new Json(Encoding.UTF8.GetString(signature)).Document() is Dictionary<string, object?> root)
                || !root.TryGetValue("abyssPackageSignature", out object? kind) || !(kind is double version) || version != 1)
            {
                throw new InvalidDataException("its " + SignatureName + " is not a signature this build reads");
            }

            if (!root.TryGetValue("key", out object? key) || !(key is string named) || named.Length != 16 || !named.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')))
            {
                throw new InvalidDataException("its " + SignatureName + " names no key");
            }

            id = named;
            signed = root.TryGetValue("signature", out object? value) && value is string text ? Convert.FromBase64String(text) : Array.Empty<byte>();
            if (signed.Length != 64)
            {
                throw new InvalidDataException("its " + SignatureName + " holds no signature");
            }
        }
        catch (FormatException unread)
        {
            throw new InvalidDataException("its " + SignatureName + " cannot be read: " + unread.Message, unread);
        }

        foreach (string each in keys)
        {
            byte[] publicKey;
            try
            {
                publicKey = Convert.FromBase64String(each);
            }
            catch (FormatException)
            {
                continue;
            }

            if (publicKey.Length != P256Prefix.Length + 64 || !publicKey.Take(P256Prefix.Length).SequenceEqual(P256Prefix) || IdOf(publicKey) != id)
            {
                continue;
            }

            var point = new ECPoint { X = publicKey.Skip(P256Prefix.Length).Take(32).ToArray(), Y = publicKey.Skip(P256Prefix.Length + 32).ToArray() };
            using (ECDsa verifier = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = point }))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] context = Encoding.ASCII.GetBytes("abyss-package-signature-1\n");
                byte[] digest = sha.ComputeHash(context.Concat(files).ToArray());

                // VerifyHash takes r and s of 32 bytes each, as the website writes them, on every runtime a build runs on.
                if (!verifier.VerifyHash(digest, signed))
                {
                    throw new InvalidDataException("its signature is not the website's: it was changed after it was signed");
                }
            }

            trusted = true;
            return id;
        }

        return id;
    }

    /// <summary>A key's id: the first 8 bytes of the SHA-256 of its public half, in lowercase hexadecimal, as PackageSigner.Id is.</summary>
    private static string IdOf(byte[] publicKey)
    {
        using (SHA256 sha = SHA256.Create())
        {
            return string.Concat(sha.ComputeHash(publicKey).Take(8).Select(each => each.ToString("x2", System.Globalization.CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>One package as the list names it.</summary>
    private sealed class Listed
    {
        public Listed(string id, string version, string from)
        {
            Id = id;
            Version = version;
            From = from;
        }

        public string Id { get; }

        public string Version { get; }

        public string From { get; }
    }

    /// <summary>The list's packages, in order of their ids, each checked to be a package's id and a version, so neither can name a path outside the game.</summary>
    private static List<Listed> Read(string text)
    {
        if (!(new Json(text).Document() is Dictionary<string, object?> root))
        {
            throw new FormatException("it is not a JSON object");
        }

        if (!root.TryGetValue("abyssPackages", out object? kind) || !(kind is double number) || number < 1)
        {
            throw new FormatException("it does not say which version of a package list it is (\"abyssPackages\")");
        }

        if (number > 1)
        {
            throw new FormatException("it is a package list of version " + number + ", which a later editor wrote");
        }

        if (!root.TryGetValue("packages", out object? packages) || !(packages is Dictionary<string, object?> named))
        {
            throw new FormatException("it has no \"packages\" object");
        }

        var listed = new List<Listed>();
        foreach (KeyValuePair<string, object?> package in named.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (!IsId(package.Key))
            {
                throw new FormatException("\"" + package.Key + "\" is not a package's id");
            }

            var fields = package.Value as Dictionary<string, object?>;
            string? version = fields != null && fields.TryGetValue("version", out object? at) ? at as string : null;
            string? from = fields != null && fields.TryGetValue("from", out object? source) ? source as string : null;
            if (version == null || !IsVersion(version))
            {
                throw new FormatException(package.Key + " has no version it can be put back at");
            }

            if (from != "abyss" && from != "assets" && from != "project")
            {
                throw new FormatException(package.Key + " came from \"" + from + "\", which is none of abyss, assets and project");
            }

            listed.Add(new Listed(package.Key, version, from!));
        }

        return listed;
    }

    /// <summary>
    /// Whether putting a package back needs a version the registry has not: one missing from the game,
    /// or an engine package nobody changed at another version, as <see cref="Bring"/> moves; never one
    /// made in the game, which no website has.
    /// </summary>
    private static bool Wants(string game, string registry, Listed package)
    {
        if (package.From == "project" || File.Exists(Path.Combine(registry, package.Id, package.Version + ".abypackage")))
        {
            return false;
        }

        string folder = Path.Combine(game, "packages", package.Id);
        string manifest = Path.Combine(folder, "package.json");
        if (!File.Exists(manifest))
        {
            return true;
        }

        try
        {
            return package.From == "abyss" && VersionOf(File.ReadAllText(manifest)) != package.Version && Unchanged(folder);
        }
        catch (Exception unread) when (unread is IOException || unread is UnauthorizedAccessException || unread is FormatException)
        {
            return false;
        }
    }

    /// <summary>
    /// One package put back, moved, or left as it is, as <paramref name="package"/> is listed;
    /// <paramref name="website"/> why the website did not give a version the registry has not, where it was asked.
    /// </summary>
    private static void Bring(string game, string registry, Listed package, Outcome outcome, string? website, List<string> keys)
    {
        string folder = Path.Combine(game, "packages", package.Id);
        string manifest = Path.Combine(folder, "package.json");
        string archive = Path.Combine(registry, package.Id, package.Version + ".abypackage");
        string named = package.Id + " " + package.Version;

        if (!File.Exists(manifest))
        {
            if (!File.Exists(archive))
            {
                outcome.Errors.Add(ListName + " lists " + named + ", the game's packages folder has no " + package.Id + ", and the registry at " + registry + " has no " + named + ": " + Remedy(package, website));
                return;
            }

            string staging = Stage(game, archive, keys);
            if (Directory.Exists(folder))
            {
                // A folder without its manifest - what a build left in one - written into, as it may be held open.
                Replace(folder, staging);
                Directory.Delete(staging, true);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(folder)!);
                Directory.Move(staging, folder);
            }

            outcome.Done.Add("put back " + named + " from the registry, as " + ListName + " lists it");
            return;
        }

        string has = VersionOf(File.ReadAllText(manifest));
        if (has == package.Version)
        {
            return;
        }

        if (package.From != "abyss")
        {
            outcome.Warnings.Add(package.Id + " here is " + has + ", and " + ListName + " lists " + package.Version + ": the copy here is kept, as git keeps it");
            return;
        }

        if (!Unchanged(folder))
        {
            outcome.Warnings.Add(package.Id + " here is " + has + ", changed, and " + ListName + " lists " + package.Version + ": your changed copy is kept as it is; update it in the Package Manager");
            return;
        }

        if (!File.Exists(archive))
        {
            outcome.Errors.Add(ListName + " lists " + named + ", the copy here is " + has + ", and the registry at " + registry + " has no " + named + ": " + Remedy(package, website));
            return;
        }

        // Written over in place, file by file: a code editor may hold the folder itself open.
        string next = Stage(game, archive, keys);
        Replace(folder, next);
        Directory.Delete(next, true);
        outcome.Done.Add("moved " + package.Id + " from " + has + " to " + package.Version + ", as " + ListName + " lists it");
    }

    /// <summary>What to do where the registry has not the version a package is listed at, after why the website did not give it.</summary>
    private static string Remedy(Listed package, string? website) =>
        (website != null ? website + "; else " : string.Empty)
        + (package.From == "abyss"
            ? "open the game in an editor that offers that version, or name a registry that has it with AbyssRegistry"
            : "add that version to the registry, or put the package's folder back, as git keeps it");

    /// <summary>
    /// The website versions the registry has not are downloaded from: the one <paramref name="site"/>
    /// names, else abyssengine.net; asked with <paramref name="token"/>, else the computer's sign-in
    /// to it, else as nobody. None where <paramref name="offline"/> is "true" or "1".
    /// </summary>
    public static Website? WebsiteFor(string? site, string? token, string? offline)
    {
        if (offline != null && (offline.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) || offline.Trim() == "1"))
        {
            return null;
        }

        Uri origin = Uri.TryCreate(site?.Trim(), UriKind.Absolute, out Uri? named) && (named.Scheme == Uri.UriSchemeHttps || named.Scheme == Uri.UriSchemeHttp)
            ? named
            : new Uri("https://abyssengine.net");
        // The computer's sign-in read only once something is to be downloaded: on Linux it asks a program, which may ask for the keyring's password.
        string? given = !string.IsNullOrWhiteSpace(token) ? token!.Trim() : null;
        return new Website(origin, () => given ?? ComputerSignIn(origin));
    }

    /// <summary>
    /// The website a registry's missing versions are downloaded from, asked with an access token or as
    /// nobody: its resolve gives each version's link, signed for minutes, and the file comes straight
    /// from where it is kept, checked against the size and SHA-256 the website said, and kept only where the
    /// website signed it.
    /// </summary>
    public sealed class Website
    {
        private readonly HttpMessageHandler? _handler;
        private readonly Lazy<string?> _token;

        public Website(Uri origin, string? token, HttpMessageHandler? handler = null)
            : this(origin, () => token, handler)
        {
        }

        public Website(Uri origin, Func<string?> token, HttpMessageHandler? handler = null)
        {
            Origin = new Uri(origin.GetLeftPart(UriPartial.Authority));
            _token = new Lazy<string?>(token);
            _handler = handler;
        }

        /// <summary>The website's origin.</summary>
        public Uri Origin { get; }

        /// <summary>The access token it is asked with, read the first time it is wanted; null to ask as nobody.</summary>
        public string? Token => _token.Value;

        /// <summary>
        /// Downloads each version the registry has not into it, checked, each one said in
        /// <paramref name="done"/>; why the website did not give one, by its id, for each it did not.
        /// </summary>
        public Dictionary<string, string> Fetch(List<(string Id, string Version)> wanted, string registry, List<string> done, List<string> keys)
        {
            var refused = new Dictionary<string, string>(StringComparer.Ordinal);
            string host = Origin.Host;
            using (var client = new HttpClient(_handler ?? new HttpClientHandler(), _handler == null) { Timeout = Timeout.InfiniteTimeSpan })
            {
                List<object?> resolved;
                try
                {
                    string body = "{\"packages\":[" + string.Join(",", wanted.Select(package => "{\"id\":\"" + package.Id + "\",\"version\":\"" + package.Version + "\"}")) + "]}";
                    using (var request = new HttpRequestMessage(HttpMethod.Post, new Uri(Origin, "/api/v1/packages/resolve")) { Content = new StringContent(body, Encoding.UTF8, "application/json") })
                    using (var late = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
                    {
                        if (Token != null)
                        {
                            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
                        }

                        using (HttpResponseMessage response = client.SendAsync(request, late.Token).GetAwaiter().GetResult())
                        {
                            string answer = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                            if (!response.IsSuccessStatusCode)
                            {
                                string why = response.StatusCode == HttpStatusCode.Unauthorized
                                    ? host + " does not take the access token it was asked with (" + DetailOf(answer) + "): sign in again in the editor, or set another ABYSS_REGISTRY_TOKEN"
                                    : host + " answered " + (int)response.StatusCode + " " + DetailOf(answer);
                                return Everyone(wanted, why);
                            }

                            resolved = new Json(answer).Document() as List<object?> ?? throw new FormatException("its answer is not a list");
                        }
                    }
                }
                catch (Exception unreachable) when (unreachable is HttpRequestException || unreachable is OperationCanceledException)
                {
                    return Everyone(wanted, host + " cannot be reached (" + unreachable.Message + ")");
                }
                catch (FormatException unreadable)
                {
                    return Everyone(wanted, host + " answered with what the build cannot read (" + unreadable.Message + ")");
                }

                foreach (object? each in resolved)
                {
                    if (!(each is Dictionary<string, object?> one) || !(one.TryGetValue("id", out object? named) && named is string id) || !wanted.Any(package => package.Id == id))
                    {
                        continue;
                    }

                    string version = wanted.First(package => package.Id == id).Version;
                    if (one.TryGetValue("refusal", out object? refusal) && refusal is Dictionary<string, object?> no)
                    {
                        string reason = no.TryGetValue("reason", out object? kind) ? kind as string ?? string.Empty : string.Empty;
                        string message = no.TryGetValue("message", out object? said) ? said as string ?? reason : reason;
                        refused[id] = host + " would not give it: " + message
                            + (reason == "SignInNeeded" || reason == "NotOwned" ? " (sign in in the editor as an account that owns it, or set ABYSS_REGISTRY_TOKEN to such an account's token)" : string.Empty);
                        continue;
                    }

                    try
                    {
                        if (!(one.TryGetValue("download", out object? link) && link is Dictionary<string, object?> ticket))
                        {
                            throw new FormatException("it gave no link to the file");
                        }

                        Download(client, ticket, registry, id, version, keys);
                        done.Add("downloaded " + id + " " + version + " from " + host + " into the registry");
                    }
                    catch (Exception failed) when (failed is HttpRequestException || failed is OperationCanceledException || failed is IOException || failed is UnauthorizedAccessException || failed is FormatException || failed is InvalidDataException)
                    {
                        refused[id] = id + " " + version + " could not be downloaded from " + host + " (" + failed.Message + ")";
                    }
                }
            }

            foreach ((string id, _) in wanted)
            {
                if (!refused.ContainsKey(id) && !done.Any(line => line.StartsWith("downloaded " + id + " ", StringComparison.Ordinal)))
                {
                    refused[id] = host + " said nothing of it";
                }
            }

            return refused;
        }

        /// <summary>One version's file, into the registry: written beside where it goes, checked, then moved there.</summary>
        private static void Download(HttpClient client, Dictionary<string, object?> ticket, string registry, string id, string version, List<string> keys)
        {
            string url = ticket.TryGetValue("url", out object? at) ? at as string ?? string.Empty : string.Empty;
            long size = ticket.TryGetValue("sizeBytes", out object? bytes) && bytes is double length ? (long)length : -1;
            string sha256 = ticket.TryGetValue("sha256", out object? hash) ? hash as string ?? string.Empty : string.Empty;
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? from))
            {
                throw new FormatException("its link is not one");
            }

            string folder = Path.Combine(registry, id);
            Directory.CreateDirectory(folder);
            string archive = Path.Combine(folder, version + ".abypackage");
            string partial = archive + "." + Guid.NewGuid().ToString("N") + ".download";
            try
            {
                using (var late = new CancellationTokenSource(TimeSpan.FromMinutes(10)))
                using (HttpResponseMessage response = client.GetAsync(from, HttpCompletionOption.ResponseHeadersRead, late.Token).GetAwaiter().GetResult())
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new IOException("its file answered " + (int)response.StatusCode + " " + response.ReasonPhrase);
                    }

                    using (Stream body = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                    using (FileStream write = File.Create(partial))
                    {
                        body.CopyTo(write);
                    }
                }

                if (new FileInfo(partial).Length != size || !string.Equals(HashOf(partial), sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new IOException("it is not the file the website said: not downloaded whole");
                }

                // Kept only where the website signed it: the file comes from where files are kept, not from the website.
                string? key;
                bool trusted;
                using (FileStream read = File.OpenRead(partial))
                using (var zip = new ZipArchive(read, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry files = zip.GetEntry(FilesName) ?? throw new InvalidDataException("it carries no " + FilesName);
                    ZipArchiveEntry? signature = zip.GetEntry(SignatureName);
                    key = SignedBy(BytesOf(files), signature != null ? BytesOf(signature) : null, keys, out trusted);
                }

                if (!trusted)
                {
                    throw new InvalidDataException(key == null ? "the website did not sign it" : "it is signed with a key this build does not trust (" + key + ")");
                }

                if (File.Exists(archive))
                {
                    // Another build put the same version here meanwhile.
                    return;
                }

                File.Move(partial, archive);
            }
            finally
            {
                if (File.Exists(partial))
                {
                    File.Delete(partial);
                }
            }
        }

        private static Dictionary<string, string> Everyone(List<(string Id, string Version)> wanted, string why)
        {
            var refused = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach ((string id, _) in wanted)
            {
                refused[id] = why;
            }

            return refused;
        }

        /// <summary>What a problem the website answered says (its detail), or the answer itself, cut short.</summary>
        private static string DetailOf(string answer)
        {
            try
            {
                if (new Json(answer).Document() is Dictionary<string, object?> problem && problem.TryGetValue("detail", out object? detail) && detail is string text)
                {
                    return text;
                }
            }
            catch (FormatException)
            {
                // Not a problem's JSON: said as it is.
            }

            return answer.Length > 200 ? answer.Substring(0, 200) : answer;
        }
    }

    /// <summary>
    /// The computer's sign-in to a website, as the editor and the Hub keep it, under AbyssEngine: and the
    /// website's origin in the platform's store of secrets (the editor's SecretStores); null where none
    /// is kept, or it cannot be read.
    /// </summary>
    public static string? ComputerSignIn(Uri origin)
    {
        string name = "AbyssEngine:" + origin.GetLeftPart(UriPartial.Authority);
        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return Credentials.Read(name);
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                return Keychain.Read(name);
            }

            return SecretTool(name);
        }
        catch (Exception unread) when (unread is DllNotFoundException || unread is EntryPointNotFoundException || unread is System.ComponentModel.Win32Exception || unread is IOException || unread is InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Windows' Credential Manager: a generic credential, its blob UTF-8.</summary>
    private static class Credentials
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Credential
        {
            public int Flags;
            public int Type;
            public IntPtr TargetName;
            public IntPtr Comment;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
            public int CredentialBlobSize;
            public IntPtr CredentialBlob;
            public int Persist;
            public int AttributeCount;
            public IntPtr Attributes;
            public IntPtr TargetAlias;
            public IntPtr UserName;
        }

        [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CredRead(string target, int type, int flags, out IntPtr credential);

        [DllImport("advapi32.dll")]
        private static extern void CredFree(IntPtr buffer);

        public static string? Read(string name)
        {
            if (!CredRead(name, 1, 0, out IntPtr found))
            {
                return null;
            }

            try
            {
                Credential credential = Marshal.PtrToStructure<Credential>(found);
                byte[] blob = new byte[credential.CredentialBlobSize];
                Marshal.Copy(credential.CredentialBlob, blob, 0, blob.Length);
                return Encoding.UTF8.GetString(blob);
            }
            finally
            {
                CredFree(found);
            }
        }
    }

    /// <summary>The macOS keychain: a generic password of the name and the account sign-in.</summary>
    private static class Keychain
    {
        private const string Security = "/System/Library/Frameworks/Security.framework/Security";

        [DllImport(Security)]
        private static extern int SecKeychainFindGenericPassword(IntPtr keychainOrArray, uint serviceNameLength, byte[] serviceName, uint accountNameLength, byte[] accountName, out uint passwordLength, out IntPtr passwordData, IntPtr itemRef);

        [DllImport(Security)]
        private static extern int SecKeychainItemFreeContent(IntPtr attributes, IntPtr data);

        public static string? Read(string name)
        {
            byte[] service = Encoding.UTF8.GetBytes(name);
            byte[] account = Encoding.UTF8.GetBytes("sign-in");
            if (SecKeychainFindGenericPassword(IntPtr.Zero, (uint)service.Length, service, (uint)account.Length, account, out uint length, out IntPtr data, IntPtr.Zero) != 0)
            {
                return null;
            }

            try
            {
                byte[] password = new byte[length];
                Marshal.Copy(data, password, 0, password.Length);
                return Encoding.UTF8.GetString(password);
            }
            finally
            {
                SecKeychainItemFreeContent(IntPtr.Zero, data);
            }
        }
    }

    /// <summary>The Secret Service on Linux, through libsecret's secret-tool: an item whose attribute service is the name.</summary>
    private static string? SecretTool(string name)
    {
        // The name is AbyssEngine: and an origin, which has no quote or space in it to escape.
        var start = new ProcessStartInfo("secret-tool", "lookup service \"" + name + "\"")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using (Process? lookup = Process.Start(start))
        {
            if (lookup == null)
            {
                return null;
            }

            string found = lookup.StandardOutput.ReadToEnd();
            return lookup.WaitForExit(30000) && lookup.ExitCode == 0 && found.Length > 0 ? found.TrimEnd('\n') : null;
        }
    }

    /// <summary>
    /// The archive written out beside the game's packages, in its obj, and checked against the hashes it
    /// carries and, where a trusted key signed it, its signature; where. The signature stays in the archive.
    /// </summary>
    private static string Stage(string game, string archive, List<string> keys)
    {
        string staging = Path.Combine(game, "obj", "restoring", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            byte[]? signature = null;
            using (FileStream read = File.OpenRead(archive))
            using (var zip = new ZipArchive(read, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (entry.FullName == SignatureName)
                    {
                        signature = BytesOf(entry);
                        continue;
                    }

                    if (entry.FullName != FilesName && !IsCarried(entry.FullName))
                    {
                        throw new InvalidDataException("it holds " + entry.FullName + ", which no package carries");
                    }

                    // A game's copy leaves its docs out, as PackageArchive.Extract does.
                    if (IsDocs(entry.FullName))
                    {
                        continue;
                    }

                    string to = Path.Combine(staging, entry.FullName.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    using (Stream from = entry.Open())
                    using (FileStream write = File.Create(to))
                    {
                        from.CopyTo(write);
                    }
                }
            }

            string files = Path.Combine(staging, FilesName);
            if (!File.Exists(files))
            {
                throw new InvalidDataException("it carries no " + FilesName);
            }

            // Checked against what was written out, so an entry the archive holds twice is checked as it was left.
            SignedBy(File.ReadAllBytes(files), signature, keys, out _);
            Dictionary<string, string> hashes = HashesIn(File.ReadAllText(files));

            // Its hashes as a game's copy keeps them, without its docs', as PackageFiles.ForGame gives them.
            if (hashes.Keys.Any(IsDocs))
            {
                hashes = hashes.Where(file => !IsDocs(file.Key)).ToDictionary(file => file.Key, file => file.Value, StringComparer.Ordinal);
                File.WriteAllText(files, FilesJson(hashes), new UTF8Encoding(false));
            }
            List<string> carried = Carried(staging);
            if (carried.Count != hashes.Count || carried.Any(path => !hashes.TryGetValue(path, out string? hash) || hash != HashOf(Path.Combine(staging, path))))
            {
                throw new InvalidDataException("its files are not those its " + FilesName + " names");
            }

            return staging;
        }
        catch
        {
            Directory.Delete(staging, true);
            throw;
        }
    }

    /// <summary>An entry's bytes, whole.</summary>
    private static byte[] BytesOf(ZipArchiveEntry entry)
    {
        using (Stream read = entry.Open())
        using (var bytes = new MemoryStream())
        {
            read.CopyTo(bytes);
            return bytes.ToArray();
        }
    }

    /// <summary>
    /// <paramref name="folder"/> made what <paramref name="next"/> is, in place: each file the package
    /// carries that the new one has not deleted, every one it has written over, its hashes last, and
    /// its folders left empty taken out.
    /// </summary>
    private static void Replace(string folder, string next)
    {
        var keeps = new HashSet<string>(Carried(next), StringComparer.Ordinal);
        foreach (string path in Carried(folder).Where(path => !keeps.Contains(path)))
        {
            File.Delete(Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar)));
        }

        foreach (string path in keeps)
        {
            string to = Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(Path.Combine(next, path.Replace('/', Path.DirectorySeparatorChar)), to, true);
        }

        File.Copy(Path.Combine(next, FilesName), Path.Combine(folder, FilesName), true);
        foreach (string top in Folders.Select(top => Path.Combine(folder, top)).Where(Directory.Exists))
        {
            Prune(top);
        }
    }

    private static void Prune(string at)
    {
        foreach (string inner in Directory.GetDirectories(at))
        {
            Prune(inner);
        }

        if (!Directory.EnumerateFileSystemEntries(at).Any())
        {
            Directory.Delete(at);
        }
    }

    /// <summary>Whether the package in <paramref name="folder"/> is as it was installed: every file it carries, and no other, has the hash its package.files.json gives. False where it keeps none.</summary>
    private static bool Unchanged(string folder)
    {
        string files = Path.Combine(folder, FilesName);
        if (!File.Exists(files))
        {
            return false;
        }

        Dictionary<string, string> hashes;
        try
        {
            hashes = HashesIn(File.ReadAllText(files));
        }
        catch (FormatException)
        {
            return false;
        }

        List<string> carried = Carried(folder);
        return carried.Count == hashes.Count
            && carried.All(path => hashes.TryGetValue(path, out string? hash) && hash == HashOf(Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar))));
    }

    /// <summary>Every file the package in <paramref name="folder"/> carries, by its path in it with forward slashes, in order: as PackageFiles.CarriedBy says.</summary>
    private static List<string> Carried(string folder)
    {
        var carried = new List<string>();
        foreach (string file in Directory.EnumerateFiles(folder))
        {
            string name = Path.GetFileName(file);
            if (name == "package.json" || Notes.Any(note => name.StartsWith(note, StringComparison.OrdinalIgnoreCase)))
            {
                carried.Add(name);
            }
        }

        foreach (string top in Folders.Concat(new[] { Docs }).Where(top => Directory.Exists(Path.Combine(folder, top))))
        {
            Walk(Path.Combine(folder, top), top, carried);
        }

        carried.Sort(StringComparer.Ordinal);
        return carried;
    }

    private static void Walk(string at, string relative, List<string> carried)
    {
        foreach (string file in Directory.EnumerateFiles(at).Where(file => !Path.GetFileName(file).StartsWith(".", StringComparison.Ordinal)))
        {
            carried.Add(relative + "/" + Path.GetFileName(file));
        }

        foreach (string inner in Directory.EnumerateDirectories(at).Where(inner => !Path.GetFileName(inner).StartsWith(".", StringComparison.Ordinal)))
        {
            Walk(inner, relative + "/" + Path.GetFileName(inner), carried);
        }
    }

    /// <summary>Whether a path in an archive is one a package keeps a file at: as PackagePath.IsCarried says.</summary>
    private static bool IsCarried(string path)
    {
        string[] parts = path.Split('/');
        if (parts.Any(part => part.Length == 0 || part == "." || part == ".." || part.StartsWith(".", StringComparison.Ordinal)) || path.IndexOf('\\') >= 0 || path.IndexOf(':') >= 0)
        {
            return false;
        }

        return parts.Length == 1
            ? parts[0] == "package.json" || Notes.Any(note => parts[0].StartsWith(note, StringComparison.OrdinalIgnoreCase))
            : parts[0] == Docs || Folders.Contains(parts[0], StringComparer.Ordinal);
    }

    /// <summary>Whether a path in a package is in its docs, as PackagePath.IsDocs says.</summary>
    private static bool IsDocs(string path) => path.StartsWith(Docs + "/", StringComparison.Ordinal);

    /// <summary>Hashes by path as a package.files.json gives them, written as PackageFiles.ToJson writes them.</summary>
    private static string FilesJson(Dictionary<string, string> hashes)
    {
        var text = new StringBuilder("{\n  \"abyssPackageFiles\": 1,\n  \"files\": {");
        string comma = "\n";
        foreach (KeyValuePair<string, string> file in hashes.OrderBy(file => file.Key, StringComparer.Ordinal))
        {
            text.Append(comma).Append("    \"");
            foreach (char c in file.Key)
            {
                text.Append(c == '"' || c == '\\' ? "\\" + c : c < ' ' ? "\\u" + ((int)c).ToString("x4") : c.ToString());
            }

            text.Append("\": \"").Append(file.Value).Append('"');
            comma = ",\n";
        }

        return text.Append("\n  }\n}\n").ToString();
    }

    /// <summary>The SHA-256 of a file's bytes, in lowercase hexadecimal.</summary>
    private static string HashOf(string file)
    {
        using (FileStream read = File.OpenRead(file))
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(read);
            var text = new StringBuilder(hash.Length * 2);
            foreach (byte each in hash)
            {
                text.Append(each.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
            }

            return text.ToString();
        }
    }

    /// <summary>The hashes a package.files.json gives, by path.</summary>
    private static Dictionary<string, string> HashesIn(string text)
    {
        if (!(new Json(text).Document() is Dictionary<string, object?> root) || !root.TryGetValue("files", out object? files) || !(files is Dictionary<string, object?> named))
        {
            throw new FormatException("it is not a package's hashes");
        }

        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, object?> file in named)
        {
            hashes[file.Key] = file.Value as string ?? throw new FormatException(file.Key + "'s hash is not a string");
        }

        return hashes;
    }

    /// <summary>The version a package's manifest says.</summary>
    private static string VersionOf(string manifest) =>
        new Json(manifest).Document() is Dictionary<string, object?> root && root.TryGetValue("version", out object? version) && version is string text
            ? text
            : throw new FormatException("its package.json names no version");

    /// <summary>Whether a text is a package's id, as Abyss.Core's Packages.IsId says: two or more lowercase words joined by dots, each starting with a letter, with digits and hyphens after it.</summary>
    private static bool IsId(string id)
    {
        string[] words = id.Split('.');
        return words.Length >= 2 && words.All(word =>
            word.Length > 0
            && word[0] >= 'a' && word[0] <= 'z'
            && word.All(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-'));
    }

    /// <summary>Whether a text can be a version a file is named by: letters, digits, dots, hyphens and pluses, starting with a digit.</summary>
    private static bool IsVersion(string version) =>
        version.Length > 0 && version[0] >= '0' && version[0] <= '9' && !version.Contains("..")
        && version.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '.' || c == '-' || c == '+');

    /// <summary>
    /// JSON read into objects - a Dictionary for an object, a List for an array, a string, a double,
    /// a bool, null - enough for a manifest; a FormatException saying where it is not JSON.
    /// </summary>
    private sealed class Json
    {
        private readonly string _text;
        private int _at;

        public Json(string text) => _text = text;

        public object? Document()
        {
            object? value = Value();
            Space();
            if (_at < _text.Length)
            {
                throw Wrong("more after the end");
            }

            return value;
        }

        private object? Value()
        {
            Space();
            if (_at >= _text.Length)
            {
                throw Wrong("it ends too soon");
            }

            char c = _text[_at];
            if (c == '{')
            {
                return Object();
            }

            if (c == '[')
            {
                return Array();
            }

            if (c == '"')
            {
                return Text();
            }

            if (Word("true"))
            {
                return true;
            }

            if (Word("false"))
            {
                return false;
            }

            if (Word("null"))
            {
                return null;
            }

            return Number();
        }

        private Dictionary<string, object?> Object()
        {
            var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
            _at++;
            Space();
            if (Take('}'))
            {
                return fields;
            }

            do
            {
                Space();
                if (_at >= _text.Length || _text[_at] != '"')
                {
                    throw Wrong("a field's name is a string");
                }

                string name = Text();
                Space();
                if (!Take(':'))
                {
                    throw Wrong("a ':' after a field's name");
                }

                fields[name] = Value();
                Space();
            }
            while (Take(','));

            if (!Take('}'))
            {
                throw Wrong("a ',' or a '}'");
            }

            return fields;
        }

        private List<object?> Array()
        {
            var items = new List<object?>();
            _at++;
            Space();
            if (Take(']'))
            {
                return items;
            }

            do
            {
                items.Add(Value());
                Space();
            }
            while (Take(','));

            if (!Take(']'))
            {
                throw Wrong("a ',' or a ']'");
            }

            return items;
        }

        private string Text()
        {
            var text = new StringBuilder();
            _at++;
            while (_at < _text.Length)
            {
                char c = _text[_at++];
                if (c == '"')
                {
                    return text.ToString();
                }

                if (c != '\\')
                {
                    text.Append(c);
                    continue;
                }

                if (_at >= _text.Length)
                {
                    break;
                }

                char escaped = _text[_at++];
                switch (escaped)
                {
                    case 'n': text.Append('\n'); break;
                    case 't': text.Append('\t'); break;
                    case 'r': text.Append('\r'); break;
                    case 'b': text.Append('\b'); break;
                    case 'f': text.Append('\f'); break;
                    case 'u':
                        if (_at + 4 > _text.Length)
                        {
                            throw Wrong("four hex digits");
                        }

                        text.Append((char)Convert.ToInt32(_text.Substring(_at, 4), 16));
                        _at += 4;
                        break;
                    default: text.Append(escaped); break;
                }
            }

            throw Wrong("a string that ends");
        }

        private double Number()
        {
            int start = _at;
            while (_at < _text.Length && "+-0123456789.eE".IndexOf(_text[_at]) >= 0)
            {
                _at++;
            }

            if (_at == start || !double.TryParse(_text.Substring(start, _at - start), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double number))
            {
                throw Wrong("a value");
            }

            return number;
        }

        private bool Word(string word)
        {
            if (string.CompareOrdinal(_text, _at, word, 0, word.Length) != 0)
            {
                return false;
            }

            _at += word.Length;
            return true;
        }

        private bool Take(char c)
        {
            if (_at < _text.Length && _text[_at] == c)
            {
                _at++;
                return true;
            }

            return false;
        }

        private void Space()
        {
            while (_at < _text.Length && char.IsWhiteSpace(_text[_at]))
            {
                _at++;
            }

            // A byte order mark, which an editor on Windows may have put first.
            if (_at == 0 && _text.Length > 0 && _text[0] == (char)0xFEFF)
            {
                _at++;
                Space();
            }
        }

        private FormatException Wrong(string wanted) => new FormatException("at character " + _at + ": " + wanted);
    }
}
