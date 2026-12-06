using System.Collections.Concurrent;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Build Settings' Cloud Build: the game built for a platform on abyssengine.net's machines from its
/// files as they are on this computer, for the online project <c>settings/project.json</c> links it
/// to; the project's latest builds; and a built game downloaded into <c>builds</c>, automatically for
/// a build this editor requested.
/// </summary>
/// <remarks>
/// <para>
/// Packing, uploading, asking and downloading run off the interface thread and land in
/// <see cref="Pump"/>. While a build of the project is running, the website is polled every few
/// seconds. A build requested here is downloaded when it finishes, as <see cref="Download"/> does,
/// while the game stays open; one requested elsewhere, or before the editor started, is downloaded
/// on request.
/// </para>
/// <para>
/// Removing a build removes it from this list only, recorded in the game's
/// <c>cache/cloud-builds.json</c> on this computer; it stays on the website for the project's other
/// members and its page.
/// </para>
/// <para>
/// What is sent is what a clone has: the game's files except <c>cache</c>, <c>builds</c>, Git's
/// folder, C#'s <c>bin</c> and <c>obj</c>, and the engine packages a build restores from the
/// registry. The machine imports every asset from source, as a command-line build of a fresh clone
/// does.
/// </para>
/// </remarks>
public sealed class CloudBuildViewModel
{
    /// <summary>The folders of the game's no build is sent: what the editor and its builds make, and Git's.</summary>
    private static readonly string[] Left = ["cache", GameBuilder.BuildsFolder, ".git", ".vs", ".idea"];

    private readonly Func<AccountViewModel> _account;
    private readonly OnlineProjectViewModel _online;
    private readonly ConcurrentQueue<Action> _landed = new();
    private readonly Stopwatch _sinceAsked = new();
    private readonly HashSet<Guid> _awaited = [];
    private readonly HashSet<Guid> _removed = [];
    private CancellationTokenSource? _stop;
    private IReadOnlyList<CloudBuild> _listed = [];
    private string? _working;
    private string? _problem;
    private CloudPlanLimit? _limit;
    private string? _note;
    private bool _asking;
    private Guid? _lookedFor;
    private string? _lookedWith;
    private long _opened;

    /// <summary>Cloud builds for the account <paramref name="account"/> gives, of the project <paramref name="online"/> links.</summary>
    public CloudBuildViewModel(Func<AccountViewModel> account, OnlineProjectViewModel online)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(online);
        _account = account;
        _online = online;
    }

    /// <summary>How often the website is asked again while a build has not ended.</summary>
    public TimeSpan AskEvery { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>The game's folder; empty while no game is open.</summary>
    public string Home { get; private set; } = string.Empty;

    /// <summary>The project's latest builds, the newest first, but those <see cref="Remove"/>d on this computer.</summary>
    public IReadOnlyList<CloudBuild> Builds { get; private set; } = [];

    /// <summary>What is being done for a build now: packing the game's files, uploading them, downloading a game; null for nothing.</summary>
    public string? Working
    {
        get => _working;
        private set => _working = value;
    }

    /// <summary>How far <see cref="Working"/> is, 0 to 1; null where it cannot be said.</summary>
    public float? Fraction { get; private set; }

    /// <summary>What went wrong the last time, as the website or the disk said it; null where nothing did.</summary>
    public string? Problem
    {
        get => _problem;
        private set => _problem = value;
    }

    /// <summary>The limit of the plan the last build was refused by, for the panel to offer plans or minutes; null where none.</summary>
    public CloudPlanLimit? Limit
    {
        get => _limit;
        private set => _limit = value;
    }

    /// <summary>The key the last build needs on the website and was not there, for the panel to offer Player; null where none.</summary>
    public CloudKeyNeeded? KeyNeeded { get; private set; }

    /// <summary>What the last download did: where the game is.</summary>
    public string? Note
    {
        get => _note;
        private set => _note = value;
    }

    /// <summary>The folder the last download was unpacked into; null before one.</summary>
    public string? Downloaded { get; private set; }

    /// <summary>
    /// A build of a profile was sent to be uploaded to its store with Player's number, which the store takes once only: iOS's build
    /// number, or Android's version code. Raised past it at once, so the next build, here or in the cloud, takes
    /// another; a number is left unused where this one fails.
    /// </summary>
    public event Action<BuildProfile, int>? StoreNumberSent;

    /// <summary>The online project the builds are of; null where the game is linked to none.</summary>
    public Guid? Project => _online.Linked;

    /// <summary>
    /// Why a build for <paramref name="platform"/> cannot be asked for now; null where it can. The website says itself
    /// what it does not build.
    /// </summary>
    public string? WhyNot(GamePlatform platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        return Home.Length == 0 ? "No game is open"
            : _account().Token is null ? "Sign in to abyssengine.net to build there"
            : Project is null ? "Link the game to an online project in Project Settings > Services to build on abyssengine.net"
            : Working is not null ? "A cloud build is being sent"
            : null;
    }

    /// <summary>What problems in Project Settings keep builds waiting, as one line; null for none. The editor's to set.</summary>
    public Func<string?> Unsettled { get; set; } = static () => null;

    /// <summary>
    /// What in the game's Project Settings or Player, as <paramref name="profile"/> makes it, stops a build of it, asked
    /// before its files are packed or sent, as the editor's own build asks before it compiles; null for nothing.
    /// </summary>
    public string? Refused(BuildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (BuildProfiles.PlatformOf(profile) is not { } platform)
        {
            return null;
        }

        if (Unsettled() is { } unsettled)
        {
            return unsettled;
        }

        PlayerSettings player = PlayerSettings.Read(Home).For(profile);
        if (GameBuilder.PlayerRefused(platform, player) is { Length: > 0 } refused)
        {
            // The build's own words go after "Build failed:"; standing alone, they are a sentence.
            return char.ToUpperInvariant(refused[0]) + refused[1..] + (refused.EndsWith('.') ? string.Empty : ".");
        }

        return null;
    }

    /// <summary>
    /// The secrets a build of <paramref name="profile"/> needs on the website: Android's release key where the profile signs
    /// with it, and with it the Google Play key where the profile uploads the App Bundle; and iOS's App Store Connect
    /// API key, as every iOS cloud build is sent to TestFlight. None for others.
    /// </summary>
    public static IReadOnlyList<string> KeyFor(BuildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        GamePlatform? platform = BuildProfiles.PlatformOf(profile);
        if (platform == GamePlatform.IOS)
        {
            return CloudKey.NamesOf(platform);
        }

        bool play = platform == GamePlatform.Android && profile is { AndroidAppBundle: true, AndroidUpload: true };
        return platform == GamePlatform.Android && (profile.AndroidReleaseKey || play)
            ? [.. CloudKey.NamesOf(platform), .. play ? (string[])[GooglePlayKey.Variable] : []]
            : [];
    }

    /// <summary>
    /// What Build in Cloud says of a key <see cref="KeyFor"/> needs that is not on the website, for a build of the profile
    /// named <paramref name="profile"/>: the Google Play key among them where <paramref name="googlePlay"/>.
    /// </summary>
    public static CloudKeyNeeded KeyNeededFor(GamePlatform platform, string profile, bool googlePlay = false)
    {
        ArgumentNullException.ThrowIfNull(platform);
        ArgumentNullException.ThrowIfNull(profile);
        return platform == GamePlatform.IOS
            ? new CloudKeyNeeded(platform, "API key needed", $"Cloud builds send iOS apps to TestFlight with an App Store Connect API key. Add one in {profile}'s Publishing, then press Sync beside Cloud Key.")
            : googlePlay
            ? new CloudKeyNeeded(platform, "Google Play key needed", $"Cloud builds upload to Google Play with the release key and a Google Play key once both are on abyssengine.net. Choose the Google Play key in {profile}'s Publishing, then press Sync beside Cloud Key.")
            : new CloudKeyNeeded(platform, "Release key needed", $"Cloud builds sign with the release key once it is on abyssengine.net. Press Sync beside Cloud Key in {profile}'s Publishing, or untick Release Key to sign with a debug key.");
    }

    /// <summary>Puts <see cref="KeyNeeded"/> away.</summary>
    public void DismissKeyNeeded() => KeyNeeded = null;

    /// <summary>Opens the game in <paramref name="home"/>; its project's builds are asked for at the next <see cref="Pump"/>.</summary>
    public void Open(string home)
    {
        ArgumentNullException.ThrowIfNull(home);
        Home = home;
        Interlocked.Increment(ref _opened);
        Builds = [];
        Problem = null;
        Note = null;
        Downloaded = null;
        _lookedFor = null;
        _lookedWith = null;
        _awaited.Clear();
        _listed = [];
        _removed.Clear();
        _removed.UnionWith(ReadRemoved(home));
    }

    /// <summary>
    /// Takes a build off this list on this computer, for good; it stays on the website, and a build of this editor's
    /// is no longer waited for.
    /// </summary>
    public void Remove(CloudBuild build)
    {
        ArgumentNullException.ThrowIfNull(build);
        if (Home.Length == 0)
        {
            return;
        }

        _removed.Add(build.Id);
        _awaited.Remove(build.Id);
        Builds = Shown();

        // Only what the website still lists is worth remembering: a build it no longer lists is gone for good.
        _removed.IntersectWith(_listed.Select(listed => listed.Id).Append(build.Id));
        try
        {
            string file = RemovedFile(Home);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            using var written = new MemoryStream();
            using (var writer = new Utf8JsonWriter(written, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                writer.WriteStartArray("removed");
                foreach (Guid id in _removed.Order())
                {
                    writer.WriteStringValue(id);
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            File.WriteAllBytes(file, written.ToArray());
        }
        catch (Exception unwritten) when (unwritten is IOException or UnauthorizedAccessException)
        {
            Problem = $"The builds removed here could not be remembered: {unwritten.Message}";
        }
    }

    /// <summary>Where the builds removed from the list on this computer are kept: the game's <c>cache/cloud-builds.json</c>.</summary>
    public static string RemovedFile(string home) => Path.Combine(home, TextureCache.FolderName, "cloud-builds.json");

    /// <summary>Opens the build's page on the website, with its whole log and its game to download.</summary>
    public void Visit(CloudBuild build)
    {
        ArgumentNullException.ThrowIfNull(build);
        _account().OpenPage($"/account/builds/{build.Id:D}");
    }

    /// <summary>Opens the pricing page on the website, at its minutes to buy where <paramref name="minutes"/>, and puts <see cref="Limit"/> away.</summary>
    public void SeePlans(bool minutes = false)
    {
        _account().OpenPage(minutes ? "/pricing#minutes" : "/pricing");
        Limit = null;
    }

    /// <summary>Puts <see cref="Limit"/> away.</summary>
    public void DismissLimit() => Limit = null;

    /// <summary>What a refusal by the account's plan says, by its code; null for a refusal of another kind.</summary>
    public static CloudPlanLimit? LimitOf(SiteException refused)
    {
        ArgumentNullException.ThrowIfNull(refused);
        return refused.Code switch
        {
            "mac-needs-pro" or "secrets-need-pro" => new CloudPlanLimit("Pro needed", refused.Message, Minutes: false),
            "minutes-used-up" => new CloudPlanLimit("Out of build minutes", refused.Message, Minutes: true),
            "team-too-big" => new CloudPlanLimit("Team too big for Free", refused.Message, Minutes: false),
            _ => null,
        };
    }

    /// <summary>Asks the website for the project's latest builds.</summary>
    public void Look()
    {
        if (_account().Token is not { } token || Project is not { } project || _asking)
        {
            return;
        }

        _asking = true;
        _sinceAsked.Restart();
        AbyssSite site = _account().Site;
        long opened = Interlocked.Read(ref _opened);
        _ = Task.Run(async () =>
        {
            try
            {
                IReadOnlyList<CloudBuild> builds = await site.CloudBuildsAsync(project, token, CancellationToken.None).ConfigureAwait(false);
                _landed.Enqueue(() =>
                {
                    _asking = false;
                    if (opened == Interlocked.Read(ref _opened))
                    {
                        _listed = builds;
                        Builds = Shown();
                    }
                });
            }
            catch (SiteException refused)
            {
                _landed.Enqueue(() =>
                {
                    _asking = false;
                    Problem = refused.Message;
                });
            }
        });
    }

    /// <summary>
    /// Makes a build of <paramref name="profile"/>, packs the game's files, uploads them and queues it; nothing where
    /// <see cref="WhyNot"/> says it cannot, and only <see cref="Problem"/> where <see cref="Refused"/> says the game's
    /// Player stops it. The build is asked for first, so a plan that refuses it does so before anything is packed, and
    /// says so in <see cref="Limit"/>.
    /// </summary>
    public void Start(BuildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (BuildProfiles.PlatformOf(profile) is not { } platform)
        {
            return;
        }

        if (WhyNot(platform) is not null || _account().Token is not { } token || Project is not { } project)
        {
            return;
        }

        // Said before anything is sent, rather than by the machine minutes later.
        if (Refused(profile) is { } refused)
        {
            Problem = refused;
            Note = null;
            return;
        }

        AbyssSite site = _account().Site;
        string home = Home;
        string version = EngineVersion.Current;
        string name = AbyssSite.CloudPlatformOf(platform);
        BuildProfile sent = profile.Copy(profile.Id, profile.Name);
        PlayerSettings player = PlayerSettings.Read(home).For(profile);
        IReadOnlyList<string> key = KeyFor(profile);
        bool googlePlay = key.Contains(GooglePlayKey.Variable);

        // The number the store takes once only: every iOS cloud build is uploaded, and an Android one where it says so.
        int? storeNumber = platform == GamePlatform.IOS ? player.EffectiveIOSBuildNumber : googlePlay ? player.EffectiveAndroidVersionCode : null;
        Problem = null;
        Limit = null;
        KeyNeeded = null;
        Note = null;
        Working = "Packing the game's files";
        Fraction = null;
        CancellationToken stop = (_stop = new CancellationTokenSource()).Token;
        _ = Task.Run(async () =>
        {
            string zip = Path.Combine(Path.GetTempPath(), $"abyss-cloud-{Guid.NewGuid():N}.zip");
            CloudBuild? made = null;
            try
            {
                // Asked before the build is made, as a machine would sign with no key, or send nothing to TestFlight.
                if (key.Count > 0)
                {
                    IReadOnlyList<SiteSecret> secrets = await site.SecretsAsync(project, token, stop).ConfigureAwait(false);
                    if (key.Any(part => secrets.All(secret => secret.Name != part)))
                    {
                        _landed.Enqueue(() =>
                        {
                            Working = null;
                            Fraction = null;
                            KeyNeeded = KeyNeededFor(platform, sent.Name, googlePlay);
                        });
                        return;
                    }
                }

                (CloudBuild created, Uri upload) = await site.CreateCloudBuildAsync(project, name, version, sent, token, stop).ConfigureAwait(false);
                made = created;
                long size = Pack(home, zip, stop);
                long opened = Interlocked.Read(ref _opened);
                _landed.Enqueue(() =>
                {
                    Working = $"Sending the game's files for {platform.Name}";
                    if (opened == Interlocked.Read(ref _opened))
                    {
                        _awaited.Add(created.Id);
                    }
                });
                await site.UploadAsync(upload, zip, sent => _landed.Enqueue(() => Fraction = size == 0 ? null : (float)sent / size), stop).ConfigureAwait(false);
                await site.QueueCloudBuildAsync(project, created.Id, token, stop).ConfigureAwait(false);
                _landed.Enqueue(() =>
                {
                    Working = null;
                    Fraction = null;
                    if (storeNumber is { } number && opened == Interlocked.Read(ref _opened))
                    {
                        StoreNumberSent?.Invoke(sent, number);
                    }

                    Look();
                });
            }
            catch (Exception) when (stop.IsCancellationRequested)
            {
                // The build made for what was being sent is canceled, so no machine builds half of it; one the website
                // cannot be told of is swept away with the files never queued.
                if (made is not null)
                {
                    try
                    {
                        await site.CancelCloudBuildAsync(project, made.Id, token, CancellationToken.None).ConfigureAwait(false);
                    }
                    catch (SiteException)
                    {
                    }
                }

                _landed.Enqueue(() =>
                {
                    Working = null;
                    Fraction = null;
                    Note = "Stopped before it was sent: nothing is built";
                    Look();
                });
            }
            catch (SiteException refused) when (LimitOf(refused) is { } limit)
            {
                _landed.Enqueue(() =>
                {
                    Working = null;
                    Fraction = null;
                    Limit = limit;
                });
            }
            catch (Exception failed) when (failed is SiteException or IOException or UnauthorizedAccessException)
            {
                _landed.Enqueue(() =>
                {
                    Working = null;
                    Fraction = null;
                    Problem = failed.Message;
                });
            }
            finally
            {
                TryDelete(zip);
            }
        });
    }

    /// <summary>
    /// Stops what is being done: packing or sending the game's files, whose build is canceled on the website so nothing
    /// is built, or downloading a game, which leaves the game downloaded before as it was.
    /// </summary>
    public void Stop()
    {
        if (Working is not null)
        {
            _stop?.Cancel();
        }
    }

    /// <summary>Stops a build that has not ended.</summary>
    public void Cancel(CloudBuild build)
    {
        ArgumentNullException.ThrowIfNull(build);
        if (_account().Token is not { } token || Project is not { } project || build.Ended)
        {
            return;
        }

        AbyssSite site = _account().Site;
        _ = Task.Run(async () =>
        {
            try
            {
                await site.CancelCloudBuildAsync(project, build.Id, token, CancellationToken.None).ConfigureAwait(false);
                _landed.Enqueue(Look);
            }
            catch (SiteException refused)
            {
                _landed.Enqueue(() => Problem = refused.Message);
            }
        });
    }

    /// <summary>
    /// Downloads a built game and unpacks it into <c>builds/cloud-&lt;platform&gt;</c>, in place of what was there;
    /// nothing while something else is being done.
    /// </summary>
    public void Download(CloudBuild build)
    {
        ArgumentNullException.ThrowIfNull(build);
        if (_account().Token is not { } token || Project is not { } project || build.State != CloudBuildState.Succeeded || Working is not null || Home.Length == 0)
        {
            return;
        }

        AbyssSite site = _account().Site;
        string folder = FolderOf(Home, build);
        Problem = null;
        Note = null;
        Working = $"Downloading {build.Name}";
        Fraction = build.OutputSize is > 0 ? 0f : null;
        CancellationToken stop = (_stop = new CancellationTokenSource()).Token;
        _ = Task.Run(async () =>
        {
            string archive = Path.Combine(Path.GetTempPath(), $"abyss-cloud-{build.Id:N}-{build.OutputFile}");
            try
            {
                await site.DownloadCloudBuildAsync(project, build.Id, token, archive, received =>
                {
                    if (build.OutputSize is long size and > 0)
                    {
                        _landed.Enqueue(() => Fraction = (float)received / size);
                    }
                }, stop).ConfigureAwait(false);

                // Stopped from here on, what was there is left as it was: a game half unpacked would be no game.
                stop.ThrowIfCancellationRequested();
                Unpack(archive, folder);
                _landed.Enqueue(() =>
                {
                    Working = null;
                    Fraction = null;
                    Downloaded = folder;
                    Note = $"Downloaded into {Path.GetRelativePath(Home, folder).Replace('\\', '/')}";
                });
            }
            catch (Exception) when (stop.IsCancellationRequested)
            {
                _landed.Enqueue(() =>
                {
                    Working = null;
                    Fraction = null;
                    Note = $"Stopped downloading {build.Name}";
                });
            }
            catch (Exception failed) when (failed is SiteException or IOException or UnauthorizedAccessException or InvalidDataException)
            {
                _landed.Enqueue(() =>
                {
                    Working = null;
                    Fraction = null;
                    Problem = failed.Message;
                });
            }
            finally
            {
                TryDelete(archive);
            }
        });
    }

    /// <summary>
    /// Lands what the website and the disk answered; asks for the builds again as the link or the sign-in changes, and
    /// every few seconds while one has not ended.
    /// </summary>
    public void Pump()
    {
        while (_landed.TryDequeue(out Action? landed))
        {
            landed();
        }

        string? token = _account().Token;
        if (Home.Length > 0 && (Project != _lookedFor || token != _lookedWith))
        {
            _lookedFor = Project;
            _lookedWith = token;
            _listed = [];
            Builds = [];
            Problem = null;
            Look();
            return;
        }

        if (!_asking && Builds.Any(build => !build.Ended) && _sinceAsked.Elapsed >= AskEvery)
        {
            Look();
        }

        FetchAwaited();
    }

    /// <summary>Downloads a build this editor asked for once it is built, and stops waiting for one that ended otherwise.</summary>
    private void FetchAwaited()
    {
        if (_awaited.Count == 0)
        {
            return;
        }

        foreach (CloudBuild build in Builds)
        {
            if (!_awaited.Contains(build.Id) || !build.Ended)
            {
                continue;
            }

            if (build.State != CloudBuildState.Succeeded)
            {
                _awaited.Remove(build.Id);
            }
            else if (Working is null)
            {
                _awaited.Remove(build.Id);
                Download(build);
                return;
            }
        }
    }

    /// <summary>
    /// Where a downloaded build is unpacked: by its Build Profile's id, <c>builds/cloud-windows-steam</c>, beside the profile's
    /// own builds; by its platform for one made before builds were of profiles.
    /// </summary>
    public static string FolderOf(string home, CloudBuild build) =>
        Path.Combine(home, GameBuilder.BuildsFolder, $"cloud-{build.Profile ?? build.Platform.ToLowerInvariant()}");

    /// <summary>The game's files a cloud build is sent, by their paths from its folder with forward slashes.</summary>
    public static IReadOnlyList<string> FilesOf(string home)
    {
        var packages = PackagesLeft(home);
        var files = new List<string>();
        var folders = new Stack<string>([home]);
        while (folders.TryPop(out string? folder))
        {
            foreach (string inside in Directory.EnumerateDirectories(folder))
            {
                string relative = Path.GetRelativePath(home, inside).Replace('\\', '/');
                string name = Path.GetFileName(inside);
                bool left = (folder == home && Left.Contains(name, StringComparer.OrdinalIgnoreCase))
                    || name is "bin" or "obj"
                    || packages.Contains(relative);
                if (!left)
                {
                    folders.Push(inside);
                }
            }

            files.AddRange(Directory.EnumerateFiles(folder).Select(file => Path.GetRelativePath(home, file).Replace('\\', '/')));
        }

        files.Sort(StringComparer.Ordinal);
        return files;
    }

    /// <summary>Packs the game's files into <paramref name="zip"/>; how many bytes it is.</summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled, between one file and the next.</exception>
    public static long Pack(string home, string zip, CancellationToken cancellationToken = default)
    {
        using (ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            foreach (string file in FilesOf(home))
            {
                cancellationToken.ThrowIfCancellationRequested();
                archive.CreateEntryFromFile(Path.Combine(home, file), file, CompressionLevel.Fastest);
            }
        }

        return new FileInfo(zip).Length;
    }

    /// <summary>The engine's packages the game's <c>packages/.gitignore</c> leaves out, which every build puts back from the registry.</summary>
    private static HashSet<string> PackagesLeft(string home)
    {
        string ignore = Path.Combine(home, "packages", ".gitignore");
        if (!File.Exists(ignore))
        {
            return [];
        }

        return [.. File.ReadAllLines(ignore)
            .Select(line => line.Trim())
            .Where(line => line.StartsWith('/') && line.EndsWith('/') && line.IndexOfAny(['*', '?']) < 0)
            .Select(line => $"packages{line.TrimEnd('/')}")];
    }

    /// <summary>Unpacks a downloaded game, a zip or a tar.gz, into <paramref name="folder"/> in place of what was there.</summary>
    private static void Unpack(string archive, string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        Directory.CreateDirectory(folder);
        if (archive.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            ZipFile.ExtractToDirectory(archive, folder, overwriteFiles: true);
            return;
        }

        using FileStream read = File.OpenRead(archive);
        using var unzipped = new GZipStream(read, CompressionMode.Decompress);
        TarFile.ExtractToDirectory(unzipped, folder, overwriteFiles: true);
    }

    /// <summary>The builds the website lists but those removed here.</summary>
    private IReadOnlyList<CloudBuild> Shown() => [.. _listed.Where(build => !_removed.Contains(build.Id))];

    /// <summary>The builds removed from the list in <paramref name="home"/>; none where the file is not there or not one.</summary>
    private static IEnumerable<Guid> ReadRemoved(string home)
    {
        if (home.Length == 0 || !File.Exists(RemovedFile(home)))
        {
            return [];
        }

        try
        {
            using JsonDocument read = JsonDocument.Parse(File.ReadAllBytes(RemovedFile(home)));
            return read.RootElement.TryGetProperty("removed", out JsonElement removed) && removed.ValueKind == JsonValueKind.Array
                ? [.. removed.EnumerateArray().Select(id => id.ValueKind == JsonValueKind.String && Guid.TryParse(id.GetString(), out Guid parsed) ? parsed : Guid.Empty).Where(id => id != Guid.Empty)]
                : [];
        }
        catch (Exception unread) when (unread is JsonException or IOException or UnauthorizedAccessException)
        {
            // A file the editor writes for itself alone: one it cannot read hides nothing.
            return [];
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception gone) when (gone is IOException or UnauthorizedAccessException)
        {
            // A file in the temporary folder, which the system clears.
        }
    }
}

/// <summary>A cloud build the account's plan refused, as the editor offers the way past it.</summary>
/// <param name="Title">The dialog's title: <c>Pro needed</c>, <c>Out of build minutes</c> or <c>Team too big for Free</c>.</param>
/// <param name="Message">Why, as the website said it.</param>
/// <param name="Minutes">Whether buying minutes gets past it, rather than Pro alone.</param>
public sealed record CloudPlanLimit(string Title, string Message, bool Minutes);

/// <summary>A cloud build refused for a key not on the website, as the editor offers Player to send it from.</summary>
/// <param name="Platform">The platform whose key it is, whose Player tab is opened.</param>
/// <param name="Title">The dialog's title.</param>
/// <param name="Message">What is needed.</param>
public sealed record CloudKeyNeeded(GamePlatform Platform, string Title, string Message);
