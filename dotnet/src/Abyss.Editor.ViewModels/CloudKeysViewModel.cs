using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>Whether the online project's secrets hold a platform's key as this computer has it.</summary>
public enum CloudKeyState
{
    /// <summary>Not known yet: the website is being asked, or the fingerprints worked out.</summary>
    Checking,

    /// <summary>The website has no part of the key.</summary>
    Missing,

    /// <summary>The website has the whole key, as this computer has it.</summary>
    Same,

    /// <summary>The website has a part of the key, or another key.</summary>
    Different,

    /// <summary>The website has the whole key, which this computer cannot compare: it has none of its own, or the account sees no fingerprints.</summary>
    Online,
}

/// <summary>
/// Player's Cloud Key: the key a platform's builds are signed with on this computer, Android's release key or iOS's App
/// Store Connect API key, sent to the online project's secrets for its cloud builds; and whether the website has it as
/// this computer does, told by the fingerprints it keeps of each part.
/// </summary>
/// <remarks>
/// <para>
/// <b>Off the interface thread</b>: asking the website, working out fingerprints and sending each land in
/// <see cref="Pump"/>. A fingerprint takes a moment to work out, so each is worked out once for a value.
/// </para>
/// <para>
/// <b>Asked while it is shown</b>: <see cref="Watch"/> is called as the row is drawn, which reads the key on this
/// computer again every half second, and asks the website again every <see cref="AskEvery"/>, as another member may
/// send another key.
/// </para>
/// </remarks>
public sealed class CloudKeysViewModel : ObservableObject
{
    private static readonly TimeSpan ReadEvery = TimeSpan.FromMilliseconds(500);

    private readonly Func<AccountViewModel> _account;
    private readonly OnlineProjectViewModel _online;
    private readonly Func<AndroidSigning> _signing;
    private readonly Func<PlayerSettings> _player;
    private readonly ConcurrentQueue<Action> _landed = new();
    private readonly Dictionary<GamePlatform, Shown> _shown = [];

    // Fingerprints worked out, by the project, the secret's name and a SHA-256 of its value.
    private readonly Dictionary<(Guid Project, string Name, string Digest), string> _fingerprints = [];
    private readonly HashSet<(Guid Project, string Name, string Digest)> _working = [];
    private CloudPlanLimit? _limit;
    private long _opened;

    /// <summary>Cloud keys sent with the account <paramref name="account"/> gives, to the project <paramref name="online"/> links.</summary>
    /// <param name="account">The account the website is asked with.</param>
    /// <param name="online">The online project the game is linked to.</param>
    /// <param name="signing">The passwords of the game's Android release key.</param>
    /// <param name="player">The game's Player as Project Settings has it, saved or not.</param>
    public CloudKeysViewModel(Func<AccountViewModel> account, OnlineProjectViewModel online, Func<AndroidSigning> signing, Func<PlayerSettings> player)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(online);
        ArgumentNullException.ThrowIfNull(signing);
        ArgumentNullException.ThrowIfNull(player);
        _account = account;
        _online = online;
        _signing = signing;
        _player = player;
    }

    /// <summary>How often the website is asked again while a platform's key is shown.</summary>
    public TimeSpan AskEvery { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>The game's folder; empty while no game is open.</summary>
    public string Home { get; private set; } = string.Empty;

    /// <summary>The limit of the plan the last sending was refused by, for the panel to offer plans; null where none.</summary>
    public CloudPlanLimit? Limit
    {
        get => _limit;
        private set => Set(ref _limit, value);
    }

    /// <summary>Opens the game in <paramref name="home"/>; nothing is asked until a platform's key is shown.</summary>
    public void Open(string home)
    {
        ArgumentNullException.ThrowIfNull(home);
        Home = home;
        Interlocked.Increment(ref _opened);
        _shown.Clear();
        Limit = null;
        Notify(nameof(Home));
    }

    /// <summary>Whether the website has the platform's key as this computer has it.</summary>
    public CloudKeyState StateOf(GamePlatform platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        if (!_shown.TryGetValue(platform, out Shown? shown) || shown.Site is not { } site || shown.Sending)
        {
            return CloudKeyState.Checking;
        }

        // The parts this computer has, Google Play's key among them where Player names one; the platform's own where it lacks one.
        IReadOnlyList<string> names = shown.Local is { } parts ? [.. parts.Select(part => part.Name)] : CloudKey.NamesOf(platform);
        List<SiteSecret> there = [.. names.Select(name => site.FirstOrDefault(secret => secret.Name == name)).OfType<SiteSecret>()];
        if (there.Count == 0)
        {
            return CloudKeyState.Missing;
        }

        if (shown.Local is not { } local || there.Any(secret => secret.Fingerprint is null))
        {
            return there.Count == names.Count ? CloudKeyState.Online : CloudKeyState.Different;
        }

        if (there.Count < names.Count)
        {
            return CloudKeyState.Different;
        }

        Guid project = shown.Project;
        bool known = true;
        foreach ((CloudSecret part, string digest) in local.Zip(shown.Digests))
        {
            if (!_fingerprints.TryGetValue((project, part.Name, digest), out string? fingerprint))
            {
                known = false;
            }
            else if (there.First(secret => secret.Name == part.Name).Fingerprint != fingerprint)
            {
                return CloudKeyState.Different;
            }
        }

        return known ? CloudKeyState.Same : CloudKeyState.Checking;
    }

    /// <summary>What went wrong the last time the platform's key was asked about or sent; null where nothing did.</summary>
    public string? ProblemOf(GamePlatform platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        return _shown.TryGetValue(platform, out Shown? shown) ? shown.Problem : null;
    }

    /// <summary>Why the platform's key cannot be sent now; null where it can.</summary>
    public string? WhyNotSync(GamePlatform platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        _shown.TryGetValue(platform, out Shown? shown);
        return Home.Length == 0 ? "No game is open"
            : _account().Token is null ? "Sign in to abyssengine.net first"
            : _online.Linked is null ? "Link the game to an online project in Project Settings > Services first"
            : _online.Project is { Role: "Member" } ? "Only the project's owners and admins set its secrets"
            : shown?.Sending == true ? "Sending the key"
            : shown is null ? "Reading the key"
            : shown.Lacking is { } lacking ? lacking.TrimEnd('.')
            : null;
    }

    /// <summary>
    /// Keeps the platform's key known while its row is shown: the key on this computer read again, its fingerprints
    /// worked out for a value they are not known for, and the website asked where it was not lately.
    /// </summary>
    public void Watch(GamePlatform platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        if (Home.Length == 0 || _account().Token is not { } token || _online.Linked is not { } project)
        {
            return;
        }

        if (!_shown.TryGetValue(platform, out Shown? shown) || shown.Project != project)
        {
            _shown[platform] = shown = new Shown(project);
        }

        if (!shown.SinceRead.IsRunning || shown.SinceRead.Elapsed >= ReadEvery)
        {
            shown.SinceRead.Restart();
            Read(platform, shown);
        }

        if (!shown.Asking && !shown.Sending && (!shown.SinceAsked.IsRunning || shown.SinceAsked.Elapsed >= AskEvery))
        {
            Ask(platform, shown, token);
        }
    }

    /// <summary>
    /// Sends the platform's key on this computer to the online project's secrets, each part in place of the one it had,
    /// and asks the website again after; nothing where <see cref="WhyNotSync"/> says it cannot. A plan that keeps no
    /// secrets says so in <see cref="Limit"/>.
    /// </summary>
    public void Sync(GamePlatform platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        if (WhyNotSync(platform) is not null || _account().Token is not { } token || !_shown.TryGetValue(platform, out Shown? shown) || shown.Local is not { } local)
        {
            return;
        }

        AbyssSite site = _account().Site;
        Guid project = shown.Project;
        long opened = Interlocked.Read(ref _opened);
        shown.Sending = true;
        shown.Problem = null;
        Limit = null;
        _ = Task.Run(async () =>
        {
            try
            {
                foreach (CloudSecret part in local)
                {
                    await site.SetSecretAsync(project, part.Name, part.Value, part.File, token, CancellationToken.None).ConfigureAwait(false);
                }

                Land(opened, () =>
                {
                    shown.Sending = false;
                    shown.SinceAsked.Reset();
                });
            }
            catch (SiteException refused)
            {
                Land(opened, () =>
                {
                    shown.Sending = false;
                    shown.SinceAsked.Reset();
                    if (CloudBuildViewModel.LimitOf(refused) is { } limit)
                    {
                        Limit = limit;
                    }
                    else
                    {
                        shown.Problem = refused.Message;
                    }
                });
            }
        });
    }

    /// <summary>Opens the pricing page on the website, and puts <see cref="Limit"/> away.</summary>
    public void SeePlans()
    {
        _account().OpenPage("/pricing");
        Limit = null;
    }

    /// <summary>Puts <see cref="Limit"/> away.</summary>
    public void DismissLimit() => Limit = null;

    /// <summary>Takes in what the website and the fingerprints worked out have said since the last time.</summary>
    public void Pump()
    {
        while (_landed.TryDequeue(out Action? landed))
        {
            landed();
        }
    }

    private void Land(long opened, Action landed) => _landed.Enqueue(() =>
    {
        if (opened == Interlocked.Read(ref _opened))
        {
            landed();
        }
    });

    private void Read(GamePlatform platform, Shown shown)
    {
        shown.Local = CloudKey.Of(platform, Home, _player(), _signing(), out string? lacking);
        shown.Lacking = lacking;
        shown.Digests = shown.Local is { } local ? [.. local.Select(part => Convert.ToHexString(SHA256.HashData(part.Value)))] : [];
        if (shown.Local is not { } read)
        {
            return;
        }

        List<(CloudSecret Part, (Guid, string, string) Key)> unknown = [.. read.Zip(shown.Digests)
            .Select(each => (each.First, (shown.Project, each.First.Name, each.Second)))
            .Where(each => !_fingerprints.ContainsKey(each.Item2) && !_working.Contains(each.Item2))];
        if (unknown.Count == 0)
        {
            return;
        }

        foreach ((_, (Guid, string, string) key) in unknown)
        {
            _working.Add(key);
        }

        long opened = Interlocked.Read(ref _opened);
        _ = Task.Run(() =>
        {
            List<((Guid, string, string) Key, string Fingerprint)> worked = [.. unknown.Select(each => (each.Key, CloudKey.Fingerprint(each.Part.Value, each.Key.Item1, each.Key.Item2)))];
            _landed.Enqueue(() =>
            {
                foreach (((Guid, string, string) key, string fingerprint) in worked)
                {
                    _working.Remove(key);
                    if (opened == Interlocked.Read(ref _opened))
                    {
                        _fingerprints[key] = fingerprint;
                    }
                }
            });
        });
    }

    private void Ask(GamePlatform platform, Shown shown, string token)
    {
        shown.Asking = true;
        shown.SinceAsked.Restart();
        AbyssSite site = _account().Site;
        long opened = Interlocked.Read(ref _opened);
        _ = Task.Run(async () =>
        {
            try
            {
                IReadOnlyList<SiteSecret> secrets = await site.SecretsAsync(shown.Project, token, CancellationToken.None).ConfigureAwait(false);
                Land(opened, () =>
                {
                    shown.Asking = false;
                    shown.Site = secrets;
                    shown.Problem = null;
                });
            }
            catch (SiteException refused)
            {
                Land(opened, () =>
                {
                    shown.Asking = false;
                    shown.Problem = refused.Message;
                });
            }
        });
    }

    /// <summary>What is known of a platform's key while its row is shown, for the online project <see cref="Project"/>.</summary>
    private sealed class Shown(Guid project)
    {
        public Guid Project { get; } = project;

        /// <summary>The project's secrets as the website listed them last; null before it did.</summary>
        public IReadOnlyList<SiteSecret>? Site { get; set; }

        /// <summary>The key on this computer as it was read last; null where a part is missing.</summary>
        public IReadOnlyList<CloudSecret>? Local { get; set; }

        /// <summary>A SHA-256 of each part of <see cref="Local"/>, in hexadecimal, which its fingerprint is known by.</summary>
        public IReadOnlyList<string> Digests { get; set; } = [];

        /// <summary>What <see cref="Local"/> lacks, as a sentence.</summary>
        public string? Lacking { get; set; }

        public string? Problem { get; set; }

        public bool Asking { get; set; }

        public bool Sending { get; set; }

        public Stopwatch SinceAsked { get; } = new();

        public Stopwatch SinceRead { get; } = new();
    }
}
