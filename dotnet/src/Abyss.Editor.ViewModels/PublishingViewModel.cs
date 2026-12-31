using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The Publishing of the Build Profile Build Settings shows: for Android, the release key its builds are signed with -
/// the keystore, chosen or made, its key, and their passwords, held while the editor runs and remembered on this
/// computer where asked - and the Google Play key an App Bundle is uploaded with; for iOS, the team its builds for a
/// device are signed for and the App Store Connect API key Xcode signs and uploads with. Each change is written at once.
/// </summary>
/// <remarks>
/// A password belongs to its keystore, not to a profile: profiles signed with one keystore share its password.
/// </remarks>
public sealed class PublishingViewModel
{
    private readonly Func<string> _home;
    private readonly Func<BuildProfile> _profile;
    private readonly Action _save;

    // The keys of the keystore last opened, and which keystore that was: another profile's keystore lists none.
    private IReadOnlyList<string> _aliases = [];
    private string? _aliasesOf;
    private string? _problem;
    private string? _problemOf;

    private Task<(IReadOnlyList<string> Aliases, string? Problem, string? Made)>? _keytool;
    private BuildProfile? _keytoolFor;

    /// <summary>The Publishing of whichever profile <paramref name="profile"/> gives, each change written with <paramref name="save"/>.</summary>
    /// <param name="home">The game's folder; empty while none is open.</param>
    /// <param name="profile">The profile shown.</param>
    /// <param name="save">Writes the game's profiles.</param>
    public PublishingViewModel(Func<string> home, Func<BuildProfile> profile, Action save)
    {
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(save);

        _home = home;
        _profile = profile;
        _save = save;
    }

    /// <summary>The passwords of the game's Android release keys, the build's own; none until the editor gives them.</summary>
    public Func<AndroidSigning>? Signing { get; set; }

    /// <summary>
    /// Where Java is, whose keytool opens and makes keystores; null where it is not found. Android Build Support's, unless
    /// a test says.
    /// </summary>
    public Func<string?> Java { get; set; } = static () => AndroidBuildSupport.Find(out _)?.JavaHome;

    private BuildProfile Profile => _profile();

    private string Home => _home();

    private bool HasGame => Home.Length > 0;

    /// <summary>Whether the profile's Android builds are signed with the game's release key rather than this computer's debug key.</summary>
    public bool AndroidReleaseKey
    {
        get => Profile.AndroidReleaseKey;
        set
        {
            if (Profile.AndroidReleaseKey != value)
            {
                Profile.AndroidReleaseKey = value;
                _save();
            }
        }
    }

    /// <summary>The release key's keystore as the profile names it: a path of the game's folder, or whole; empty for none.</summary>
    public string AndroidKeystore => Profile.AndroidKeystore ?? string.Empty;

    /// <summary>The release key's alias; empty for none chosen.</summary>
    public string AndroidKeyAlias => Profile.AndroidKeyAlias ?? string.Empty;

    /// <summary>The keystore's whole path; null for none chosen.</summary>
    public string? KeystorePath => Profile.AndroidKeystore is { Length: > 0 } named && HasGame ? AndroidSigning.PathOf(Home, named) : null;

    /// <summary>The keys the profile's keystore holds, by their aliases, once it has been opened with its password; none before.</summary>
    public IReadOnlyList<string> KeyAliases => KeystorePath is { } path && path == _aliasesOf ? _aliases : [];

    /// <summary>Why the profile's keystore could not be opened, or made; null for nothing wrong.</summary>
    public string? KeystoreProblem => _problemOf == Profile.Id ? _problem : null;

    /// <summary>Whether keytool is opening or making a keystore now.</summary>
    public bool KeytoolBusy => _keytool is not null;

    /// <summary>Whether the keystore's password is held, typed, remembered or given in the environment.</summary>
    public bool KeystorePasswordHeld => KeystorePath is { } path && Signing?.Invoke().StorePassword(path) is { Length: > 0 };

    /// <summary>Whether the keystore's password is remembered on this computer.</summary>
    public bool KeystorePasswordRemembered => KeystorePath is { } path && Signing?.Invoke().StoreRemembered(path) == true;

    /// <summary>Whether the environment gives the keystore's password, which the field then cannot change.</summary>
    public bool KeystorePasswordGiven => Signing?.Invoke().StorePasswordGiven == true;

    /// <summary>Whether the key has a password of its own held, rather than the keystore's.</summary>
    public bool KeyPasswordHeld => KeystorePath is { } path && Profile.AndroidKeyAlias is { Length: > 0 } alias && Signing?.Invoke().KeyPassword(path, alias) is { Length: > 0 };

    /// <summary>Whether the key's own password is remembered on this computer.</summary>
    public bool KeyPasswordRemembered => KeystorePath is { } path && Profile.AndroidKeyAlias is { Length: > 0 } alias && Signing?.Invoke().KeyRemembered(path, alias) == true;

    /// <summary>Whether the environment gives the key's password.</summary>
    public bool KeyPasswordGiven => Signing?.Invoke().KeyPasswordGiven == true;

    /// <summary>Chooses the keystore: a path, under the game's folder written by its path there; empty for none.</summary>
    public void SetAndroidKeystore(string text)
    {
        string? named = Named(text);
        if (named == Profile.AndroidKeystore)
        {
            return;
        }

        Profile.AndroidKeystore = named;
        Said(null);
        _save();
        ListKeys();
    }

    /// <summary>Chooses the key by its alias; empty for none.</summary>
    public void SetAndroidKeyAlias(string alias)
    {
        string? chosen = string.IsNullOrWhiteSpace(alias) ? null : alias.Trim();
        if (chosen != Profile.AndroidKeyAlias)
        {
            Profile.AndroidKeyAlias = chosen;
            _save();
        }
    }

    /// <summary>The Google Play service account's JSON key as the profile names it; empty for none.</summary>
    public string AndroidGooglePlayKey => Profile.AndroidGooglePlayKey ?? string.Empty;

    /// <summary>What is wrong with the Google Play key, for the field to say; null where it is one, or none is chosen.</summary>
    public string? AndroidGooglePlayKeyProblem
    {
        get
        {
            if (Profile.AndroidGooglePlayKey is not { Length: > 0 } || !HasGame)
            {
                return null;
            }

            GooglePlayKey.For(Home, Profile, out string? problem, static _ => null);
            return problem is null ? null : char.ToUpperInvariant(problem[0]) + problem[1..];
        }
    }

    /// <summary>Chooses the Google Play key's JSON file: a path, under the game's folder written by its path there; empty for none.</summary>
    public void SetAndroidGooglePlayKey(string text)
    {
        string? named = Named(text);
        if (named != Profile.AndroidGooglePlayKey)
        {
            Profile.AndroidGooglePlayKey = named;
            _save();
        }
    }

    /// <summary>
    /// Holds the keystore's password while the editor runs, remembered on this computer or not, and
    /// opens the keystore with it to list its keys.
    /// </summary>
    public void SetKeystorePassword(string password, bool remember)
    {
        if (KeystorePath is not { } path || Signing?.Invoke() is not { } signing)
        {
            return;
        }

        Said(signing.SetStorePassword(path, password, remember));
        ListKeys();
    }

    /// <summary>Holds the key's own password while the editor runs, remembered on this computer or not; empty to open it with the keystore's.</summary>
    public void SetKeyPassword(string password, bool remember)
    {
        if (KeystorePath is { } path && Profile.AndroidKeyAlias is { Length: > 0 } alias && Signing?.Invoke() is { } signing)
        {
            Said(signing.SetKeyPassword(path, alias, password, remember));
        }
    }

    /// <summary>Remembers the keystore's password held on this computer, or forgets it there.</summary>
    public void RememberKeystorePassword(bool remember)
    {
        if (KeystorePath is { } path && Signing?.Invoke() is { } signing)
        {
            Said(signing.RememberStorePassword(path, remember));
        }
    }

    /// <summary>Remembers the key's own password held on this computer, or forgets it there.</summary>
    public void RememberKeyPassword(bool remember)
    {
        if (KeystorePath is { } path && Profile.AndroidKeyAlias is { Length: > 0 } alias && Signing?.Invoke() is { } signing)
        {
            Said(signing.RememberKeyPassword(path, alias, remember));
        }
    }

    /// <summary>Opens the profile's keystore with its password in the background, for its keys; nothing without both, or Java.</summary>
    public void ListKeys()
    {
        if (_keytool is not null || KeystorePath is not { } path || Signing?.Invoke().StorePassword(path) is not { Length: > 0 } password)
        {
            return;
        }

        if (!File.Exists(path))
        {
            Said($"{path} is not there");
            return;
        }

        if (Java() is not { } java)
        {
            Said("Java is not found, whose keytool opens a keystore: Android Studio installs it");
            return;
        }

        _keytoolFor = Profile;
        _keytool = Task.Run(() =>
        {
            IReadOnlyList<string> aliases = AndroidSigning.Aliases(java, path, password, out string? problem);
            return (aliases, problem, (string?)null);
        });
    }

    /// <summary>
    /// Makes a keystore with one key in the background, as <see cref="AndroidSigning.MakeKeystore"/>
    /// does, and once it is made chooses it, its key and the release key for the profile shown now, and
    /// holds its password, remembered on this computer or not.
    /// </summary>
    /// <param name="keystore">Where it is made, its whole path.</param>
    /// <param name="alias">The key's alias.</param>
    /// <param name="password">Its password.</param>
    /// <param name="owner">Who its certificate says made it.</param>
    /// <param name="remember">Whether the password is remembered on this computer.</param>
    /// <returns>Why it cannot be started; null where it was.</returns>
    public string? MakeKeystore(string keystore, string alias, string password, string owner, bool remember)
    {
        ArgumentNullException.ThrowIfNull(keystore);
        ArgumentNullException.ThrowIfNull(alias);
        ArgumentNullException.ThrowIfNull(owner);

        if (_keytool is not null)
        {
            return "keytool is busy";
        }

        if (!HasGame || Signing?.Invoke() is not { } signing)
        {
            return "no game is open";
        }

        if (alias.Trim().Length == 0 || owner.Trim().Length == 0)
        {
            return "a key needs an alias, and its certificate a name";
        }

        if (Java() is not { } java)
        {
            return "Java is not found, whose keytool makes a keystore: Android Studio installs it";
        }

        string made = Path.GetFullPath(keystore);
        string key = alias.Trim();
        _keytoolFor = Profile;
        _keytool = Task.Run(() =>
        {
            if (AndroidSigning.MakeKeystore(java, made, key, password, owner) is { } refused)
            {
                return ((IReadOnlyList<string>)[], (string?)refused, (string?)null);
            }

            signing.SetStorePassword(made, password, remember);
            return ((IReadOnlyList<string>)[key], (string?)null, (string?)made);
        });
        return null;
    }

    /// <summary>
    /// Takes what keytool found or made once it has: the keys, or why not; a keystore made is chosen with its key and
    /// the release key by the profile it was made for, and written.
    /// </summary>
    public void Poll()
    {
        if (_keytool is not { IsCompleted: true } done || _keytoolFor is not { } profile)
        {
            return;
        }

        _keytool = null;
        _keytoolFor = null;
        (IReadOnlyList<string> aliases, string? problem, string? made) = done.Result;
        _problem = problem;
        _problemOf = profile.Id;
        if (made is not null)
        {
            profile.AndroidKeystore = AndroidSigning.NameFor(Home, made);
            profile.AndroidKeyAlias = aliases[0];
            profile.AndroidReleaseKey = true;
            _save();
        }
        else if (problem is null && aliases.Count > 0 && profile.AndroidKeyAlias is null)
        {
            profile.AndroidKeyAlias = aliases[0];
            _save();
        }

        _aliases = aliases;
        _aliasesOf = profile.AndroidKeystore is { Length: > 0 } named ? AndroidSigning.PathOf(Home, named) : null;
    }

    /// <summary>The Apple Developer team the profile's iOS builds for a device are signed for, its Team ID; empty for none.</summary>
    public string IOSTeam => Profile.IOSTeam ?? string.Empty;

    /// <summary>What is wrong with the Team ID typed, for the field to say; null when it is one Apple gives, or none is typed.</summary>
    public string? IOSTeamProblem =>
        Profile.IOSTeam is { } team && !BuildProfile.IsAppleTeam(team)
            ? "A Team ID is ten capital letters and digits"
            : null;

    /// <summary>Types the Apple Developer team's Team ID, its letters in capitals; empty for none.</summary>
    public void SetIOSTeam(string text) => Change(Profile.IOSTeam, string.IsNullOrWhiteSpace(text) ? null : text.Trim().ToUpperInvariant(), team => Profile.IOSTeam = team);

    /// <summary>The Apple Developer team the profile's macOS apps are signed for, its Team ID; empty for none, signed ad hoc.</summary>
    public string MacTeam => Profile.MacTeam ?? string.Empty;

    /// <summary>What is wrong with the macOS Team ID typed, for the field to say; null when it is one Apple gives, or none is typed.</summary>
    public string? MacTeamProblem =>
        Profile.MacTeam is { } team && !BuildProfile.IsAppleTeam(team)
            ? "A Team ID is ten capital letters and digits"
            : null;

    /// <summary>Types the Apple Developer team's Team ID a macOS app is signed for, its letters in capitals; empty for none.</summary>
    public void SetMacTeam(string text) => Change(Profile.MacTeam, string.IsNullOrWhiteSpace(text) ? null : text.Trim().ToUpperInvariant(), team => Profile.MacTeam = team);

    /// <summary>Whether the profile's macOS builds are notarized, so macOS opens a copy downloaded on another Mac rather than refusing it.</summary>
    public bool MacNotarize
    {
        get => Profile.MacNotarize;
        set
        {
            if (Profile.MacNotarize != value)
            {
                Profile.MacNotarize = value;
                _save();
            }
        }
    }

    /// <summary>The <c>.p8</c> file of the App Store Connect API key a macOS app is notarized with, as the profile names it; empty for none.</summary>
    public string MacApiKey => Profile.MacApiKey ?? string.Empty;

    /// <summary>What is wrong with the notarizing API key's file, for the field to say; null where it is there, or none is chosen.</summary>
    public string? MacApiKeyProblem =>
        Profile.MacApiKey is { Length: > 0 } named && HasGame && !File.Exists(Path.GetFullPath(Path.Combine(Home, named)))
            ? "The file is not there"
            : null;

    /// <summary>Chooses the notarizing API key's <c>.p8</c> file: a path, under the game's folder written by its path there; empty for none.</summary>
    public void SetMacApiKey(string text) => Change(Profile.MacApiKey, Named(text), key => Profile.MacApiKey = key);

    /// <summary>The notarizing API key's Key ID; empty for none.</summary>
    public string MacApiKeyId => Profile.MacApiKeyId ?? string.Empty;

    /// <summary>What is wrong with the notarizing Key ID typed; null where it is one App Store Connect gives, or none is typed.</summary>
    public string? MacApiKeyIdProblem => Profile.MacApiKeyId is { } id && !AppStoreConnectKey.IsKeyId(id) ? "A Key ID is ten capital letters and digits" : null;

    /// <summary>Types the notarizing API key's Key ID, its letters in capitals; empty for none.</summary>
    public void SetMacApiKeyId(string text) => Change(Profile.MacApiKeyId, string.IsNullOrWhiteSpace(text) ? null : text.Trim().ToUpperInvariant(), id => Profile.MacApiKeyId = id);

    /// <summary>The notarizing API key's Issuer ID; empty for none.</summary>
    public string MacApiIssuer => Profile.MacApiIssuer ?? string.Empty;

    /// <summary>What is wrong with the notarizing Issuer ID typed; null where it is a UUID, or none is typed.</summary>
    public string? MacApiIssuerProblem => Profile.MacApiIssuer is { } issuer && !AppStoreConnectKey.IsIssuerId(issuer) ? "An Issuer ID is a UUID, as App Store Connect shows it" : null;

    /// <summary>Types the notarizing API key's Issuer ID, in small letters as App Store Connect shows it; empty for none.</summary>
    public void SetMacApiIssuer(string text) => Change(Profile.MacApiIssuer, string.IsNullOrWhiteSpace(text) ? null : text.Trim().ToLowerInvariant(), issuer => Profile.MacApiIssuer = issuer);

    /// <summary>The App Store Connect API key's <c>.p8</c> file as the profile names it; empty for none.</summary>
    public string IOSApiKey => Profile.IOSApiKey ?? string.Empty;

    /// <summary>What is wrong with the API key's file, for the field to say; null where it is there, or none is chosen.</summary>
    public string? IOSApiKeyProblem =>
        Profile.IOSApiKey is { Length: > 0 } named && HasGame && !File.Exists(Path.GetFullPath(Path.Combine(Home, named)))
            ? "The file is not there"
            : null;

    /// <summary>Chooses the API key's <c>.p8</c> file: a path, under the game's folder written by its path there; empty for none.</summary>
    public void SetIOSApiKey(string text) => Change(Profile.IOSApiKey, Named(text), key => Profile.IOSApiKey = key);

    /// <summary>The API key's Key ID; empty for none.</summary>
    public string IOSApiKeyId => Profile.IOSApiKeyId ?? string.Empty;

    /// <summary>What is wrong with the Key ID typed; null where it is one App Store Connect gives, or none is typed.</summary>
    public string? IOSApiKeyIdProblem => Profile.IOSApiKeyId is { } id && !AppStoreConnectKey.IsKeyId(id) ? "A Key ID is ten capital letters and digits" : null;

    /// <summary>Types the API key's Key ID, its letters in capitals; empty for none.</summary>
    public void SetIOSApiKeyId(string text) => Change(Profile.IOSApiKeyId, string.IsNullOrWhiteSpace(text) ? null : text.Trim().ToUpperInvariant(), id => Profile.IOSApiKeyId = id);

    /// <summary>The API key's Issuer ID; empty for none.</summary>
    public string IOSApiIssuer => Profile.IOSApiIssuer ?? string.Empty;

    /// <summary>What is wrong with the Issuer ID typed; null where it is a UUID, or none is typed.</summary>
    public string? IOSApiIssuerProblem => Profile.IOSApiIssuer is { } issuer && !AppStoreConnectKey.IsIssuerId(issuer) ? "An Issuer ID is a UUID, as App Store Connect shows it" : null;

    /// <summary>Types the API key's Issuer ID, in small letters as App Store Connect shows it; empty for none.</summary>
    public void SetIOSApiIssuer(string text) => Change(Profile.IOSApiIssuer, string.IsNullOrWhiteSpace(text) ? null : text.Trim().ToLowerInvariant(), issuer => Profile.IOSApiIssuer = issuer);

    // A file as a profile names it: under the game's folder by its path there, elsewhere whole; null for none.
    private string? Named(string text) => string.IsNullOrWhiteSpace(text) ? null
        : Path.IsPathRooted(text) && HasGame ? AndroidSigning.NameFor(Home, text) : text;

    private void Said(string? problem)
    {
        _problem = problem;
        _problemOf = Profile.Id;
    }

    private void Change(string? was, string? now, Action<string?> set)
    {
        if (was != now)
        {
            set(now);
            _save();
        }
    }
}
