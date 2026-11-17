using System.Diagnostics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The release key an Android build is signed with: the keystore, its password, the key's alias and
/// its password. Never written to a file or a command line: Gradle is given it in its environment
/// (<c>dotnet/build/android/build.gradle.kts.in</c>).
/// </summary>
/// <param name="Keystore">The keystore, its whole path.</param>
/// <param name="Alias">The key's alias in it.</param>
/// <param name="StorePassword">The keystore's password.</param>
/// <param name="KeyPassword">The key's password: the keystore's, unless the key has its own.</param>
public sealed record AndroidKey(string Keystore, string Alias, string StorePassword, string KeyPassword)
{
    /// <summary>The key, never its passwords: what a log or a test's failure may say.</summary>
    public override string ToString() => $"{Alias} in {Keystore}";
}

/// <summary>
/// The passwords of a game's Android release key, and the keystores they open: each typed in the
/// editor and held while it runs, remembered on this computer where its owner ticks Remember — in
/// the platform's store of secrets, never a file of the project's — or given a build server in its
/// environment, which comes first; and Java's keytool, which makes a keystore and lists its keys.
/// </summary>
/// <remarks>
/// A build server names the key in its environment: <see cref="KeystoreVariable"/> the keystore,
/// where Player names none or another; <see cref="KeystorePasswordVariable"/>,
/// <see cref="KeyAliasVariable"/> and <see cref="KeyPasswordVariable"/>. A password is handed to keytool
/// and to Gradle in their environment alone, never on a command line another process could read.
/// </remarks>
public sealed class AndroidSigning
{
    /// <summary>The environment variable naming the keystore, past Player's.</summary>
    public const string KeystoreVariable = "ABYSS_ANDROID_KEYSTORE";

    /// <summary>The environment variable holding the keystore's password.</summary>
    public const string KeystorePasswordVariable = "ABYSS_ANDROID_KEYSTORE_PASSWORD";

    /// <summary>The environment variable naming the key's alias, past Player's.</summary>
    public const string KeyAliasVariable = "ABYSS_ANDROID_KEY_ALIAS";

    /// <summary>The environment variable holding the key's password.</summary>
    public const string KeyPasswordVariable = "ABYSS_ANDROID_KEY_PASSWORD";

    /// <summary>How long a key made here is good for, in days: Google Play asks for 25 years and more.</summary>
    public const int ValidDays = 10_000;

    private readonly Func<ISecretStore?> _secrets;
    private readonly Dictionary<string, string> _typed = new(StringComparer.Ordinal);

    // What the store of secrets held under each name, read once: Player asks every frame it is shown,
    // and a read is a call into Credential Manager or the Keychain, or a process on Linux.
    private readonly Dictionary<string, string?> _stored = new(StringComparer.Ordinal);

    /// <param name="secrets">The platform's store of secrets, asked for as a password is first remembered or read; null where there is none.</param>
    /// <param name="environment">Reads an environment variable: the process's own unless a test says.</param>
    public AndroidSigning(Func<ISecretStore?> secrets, Func<string, string?>? environment = null)
    {
        ArgumentNullException.ThrowIfNull(secrets);
        _secrets = secrets;
        Environment = environment ?? System.Environment.GetEnvironmentVariable;
    }

    /// <summary>Reads an environment variable.</summary>
    public Func<string, string?> Environment { get; set; }

    /// <summary>A keystore's whole path as Player names it: under the game's folder, or whole already.</summary>
    /// <param name="game">The game's folder.</param>
    /// <param name="keystore">The keystore as Player names it.</param>
    public static string PathOf(string game, string keystore) => Path.GetFullPath(Path.Combine(game, keystore));

    /// <summary>A keystore as Player names it: under the game's folder by its path there, with forward slashes; elsewhere whole.</summary>
    /// <param name="game">The game's folder.</param>
    /// <param name="keystore">The keystore, its whole path.</param>
    public static string NameFor(string game, string keystore)
    {
        string relative = Path.GetRelativePath(game, keystore);
        return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? keystore : relative.Replace('\\', '/');
    }

    /// <summary>What the store of secrets keeps a keystore's password under.</summary>
    public static string StoreSecret(string keystore) => $"AbyssEngine Android keystore {Normal(keystore)}";

    /// <summary>What the store of secrets keeps a key's password under.</summary>
    public static string KeySecret(string keystore, string alias) => $"AbyssEngine Android key {Normal(keystore)}#{alias}";

    /// <summary>A keystore's password: the environment's, the one typed while the editor runs, or the one remembered; null for none.</summary>
    /// <param name="keystore">The keystore, its whole path.</param>
    public string? StorePassword(string keystore) =>
        Environment(KeystorePasswordVariable) is { Length: > 0 } given ? given : Held(StoreSecret(keystore));

    /// <summary>A key's own password, as <see cref="StorePassword"/> finds one; null where it has none of its own, and is opened with the keystore's.</summary>
    public string? KeyPassword(string keystore, string alias) =>
        Environment(KeyPasswordVariable) is { Length: > 0 } given ? given : Held(KeySecret(keystore, alias));

    /// <summary>Whether a keystore's password is remembered on this computer.</summary>
    public bool StoreRemembered(string keystore) => Remembered(StoreSecret(keystore));

    /// <summary>Whether a key's own password is remembered on this computer.</summary>
    public bool KeyRemembered(string keystore, string alias) => Remembered(KeySecret(keystore, alias));

    /// <summary>Whether the environment gives the keystore's password, which no field changes then.</summary>
    public bool StorePasswordGiven => Environment(KeystorePasswordVariable) is { Length: > 0 };

    /// <summary>Whether the environment gives the key's password.</summary>
    public bool KeyPasswordGiven => Environment(KeyPasswordVariable) is { Length: > 0 };

    /// <summary>
    /// Holds a keystore's password while the editor runs, and remembers it on this computer, or forgets
    /// it there; an empty one is no password.
    /// </summary>
    /// <returns>Why the store of secrets would not; null where it did.</returns>
    public string? SetStorePassword(string keystore, string password, bool remember) => Set(StoreSecret(keystore), password, remember);

    /// <summary>Holds a key's own password as <see cref="SetStorePassword"/> holds a keystore's.</summary>
    /// <returns>Why the store of secrets would not; null where it did.</returns>
    public string? SetKeyPassword(string keystore, string alias, string password, bool remember) => Set(KeySecret(keystore, alias), password, remember);

    /// <summary>Remembers the keystore's password held on this computer, or forgets it there, still held while the editor runs.</summary>
    /// <returns>Why the store of secrets would not; null where it did, or nothing is held.</returns>
    public string? RememberStorePassword(string keystore, bool remember) => Remember(StoreSecret(keystore), remember);

    /// <summary>Remembers a key's own password held, or forgets it, as <see cref="RememberStorePassword"/> does a keystore's.</summary>
    /// <returns>Why the store of secrets would not; null where it did, or nothing is held.</returns>
    public string? RememberKeyPassword(string keystore, string alias, bool remember) => Remember(KeySecret(keystore, alias), remember);

    /// <summary>
    /// The key a game's Android build is signed with: the keystore the environment names, else
    /// Player's where its release key is switched on; null for the debug key, where neither is.
    /// </summary>
    /// <param name="game">The game's folder.</param>
    /// <param name="player">Its Player.</param>
    /// <param name="problem">What stops the build: a keystore not there, no alias, no password; null for nothing.</param>
    public AndroidKey? KeyFor(string game, PlayerSettings player, out string? problem)
    {
        ArgumentNullException.ThrowIfNull(player);
        problem = null;

        string? named = Environment(KeystoreVariable) is { Length: > 0 } given ? given : player.AndroidReleaseKey ? player.AndroidKeystore : null;
        if (named is null)
        {
            if (player.AndroidReleaseKey)
            {
                problem = "the release key is switched on and no keystore is chosen: choose one in Project Settings > Player > Android's Publishing, or make one with New…";
            }

            return null;
        }

        string keystore = PathOf(game, named);
        if (!File.Exists(keystore))
        {
            problem = $"the keystore {keystore} is not there";
            return null;
        }

        string? alias = Environment(KeyAliasVariable) is { Length: > 0 } aliased ? aliased : player.AndroidKeyAlias;
        if (alias is not { Length: > 0 })
        {
            problem = $"no key of {keystore} is chosen: pick its Key Alias in Project Settings > Player > Android's Publishing, or give one in {KeyAliasVariable}";
            return null;
        }

        if (StorePassword(keystore) is not { Length: > 0 } password)
        {
            problem = $"the password of {keystore} is not given: type it in Project Settings > Player > Android's Publishing, or give it in {KeystorePasswordVariable}";
            return null;
        }

        return new AndroidKey(keystore, alias, password, KeyPassword(keystore, alias) ?? password);
    }

    /// <summary>
    /// The keys in a keystore, by their aliases, as Java's keytool lists them with its password: what
    /// opens it with the password and finds the key a build is signed with.
    /// </summary>
    /// <param name="javaHome">The Java whose keytool is run.</param>
    /// <param name="keystore">The keystore, its whole path.</param>
    /// <param name="password">Its password.</param>
    /// <param name="problem">Why it cannot be listed: a wrong password, a file that is no keystore; null where it was.</param>
    public static IReadOnlyList<string> Aliases(string javaHome, string keystore, string password, out string? problem)
    {
        (int exit, string output) = Keytool(
            javaHome,
            ["-list", "-v", "-keystore", keystore, "-storepass:env", "ABYSS_KEYTOOL_STORE"],
            new Dictionary<string, string> { ["ABYSS_KEYTOOL_STORE"] = password });
        if (exit != 0)
        {
            problem = Said(output, $"{keystore} could not be opened with its password");
            return [];
        }

        problem = null;
        return [.. output.Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.StartsWith("Alias name:", StringComparison.Ordinal))
            .Select(line => line["Alias name:".Length..].Trim())];
    }

    /// <summary>
    /// Makes a keystore with one key in it, RSA of 2048 bits and good for <see cref="ValidDays"/>, its
    /// certificate saying who <paramref name="owner"/> is: a PKCS #12 file, whose key is opened with
    /// the keystore's own password, as keytool makes one.
    /// </summary>
    /// <param name="javaHome">The Java whose keytool is run.</param>
    /// <param name="keystore">Where it is made, its whole path; none may be there.</param>
    /// <param name="alias">The key's alias.</param>
    /// <param name="password">The keystore's password, six characters or more.</param>
    /// <param name="owner">Who the certificate says made it: a name, or a company.</param>
    /// <returns>Why it could not be made; null where it was.</returns>
    public static string? MakeKeystore(string javaHome, string keystore, string alias, string password, string owner)
    {
        if (File.Exists(keystore))
        {
            return $"{keystore} is there already: a keystore is never made over another, whose keys would be lost";
        }

        if (password.Length < 6)
        {
            return "a keystore's password is six characters or more";
        }

        string? folder = Path.GetDirectoryName(keystore);
        if (folder is { Length: > 0 })
        {
            Directory.CreateDirectory(folder);
        }

        // A comma, a plus and the like end a part of a distinguished name, so they are written escaped.
        string name = string.Concat(owner.Trim().Select(letter => ",+\"\\<>;=".Contains(letter, StringComparison.Ordinal) ? $"\\{letter}" : letter.ToString()));
        (int exit, string output) = Keytool(
            javaHome,
            [
                "-genkeypair", "-keystore", keystore, "-storetype", "PKCS12", "-alias", alias, "-keyalg", "RSA", "-keysize", "2048",
                "-validity", ValidDays.ToString(System.Globalization.CultureInfo.InvariantCulture), "-dname", $"CN={name}",
                "-storepass:env", "ABYSS_KEYTOOL_STORE", "-keypass:env", "ABYSS_KEYTOOL_STORE",
            ],
            new Dictionary<string, string> { ["ABYSS_KEYTOOL_STORE"] = password });
        return exit == 0 && File.Exists(keystore) ? null : Said(output, $"{keystore} could not be made");
    }

    private static (int Exit, string Output) Keytool(string javaHome, IEnumerable<string> arguments, Dictionary<string, string> environment)
    {
        string keytool = Path.Combine(javaHome, "bin", OperatingSystem.IsWindows() ? "keytool.exe" : "keytool");
        var start = new ProcessStartInfo(keytool)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        // In English whatever the computer speaks, as what it says is read here.
        start.ArgumentList.Add("-J-Duser.language=en");
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach ((string name, string value) in environment)
        {
            start.Environment[name] = value;
        }

        try
        {
            using Process process = Process.Start(start) ?? throw new IOException("keytool did not start");
            Task<string> errors = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode, output + "\n" + errors.Result);
        }
        catch (Exception refused) when (refused is System.ComponentModel.Win32Exception or IOException)
        {
            return (-1, $"keytool could not be run from {keytool}: {refused.Message}");
        }
    }

    /// <summary>What keytool said went wrong, its <c>keytool error:</c> line, after what was being done.</summary>
    private static string Said(string output, string doing)
    {
        string? error = output.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.StartsWith("keytool error:", StringComparison.Ordinal));
        return error is null ? doing : $"{doing}: {error["keytool error:".Length..].Trim()}";
    }

    private static string Normal(string keystore) => Path.GetFullPath(keystore).Replace('\\', '/');

    private string? Held(string name)
    {
        return _typed.TryGetValue(name, out string? typed) ? typed : Stored(name);
    }

    private bool Remembered(string name) => Stored(name) is not null;

    private string? Stored(string name)
    {
        if (_stored.TryGetValue(name, out string? kept))
        {
            return kept;
        }

        try
        {
            kept = _secrets()?.Read(name);
        }
        catch (SecretStoreException)
        {
            kept = null;
        }

        _stored[name] = kept;
        return kept;
    }

    private string? Remember(string name, bool remember)
    {
        if (Held(name) is not { Length: > 0 } password)
        {
            return null;
        }

        _typed[name] = password;
        return Set(name, password, remember);
    }

    private string? Set(string name, string password, bool remember)
    {
        if (password.Length == 0)
        {
            _typed.Remove(name);
        }
        else
        {
            _typed[name] = password;
        }

        try
        {
            if (remember && password.Length > 0)
            {
                _secrets()?.Write(name, password);
                _stored[name] = password;
            }
            else
            {
                _secrets()?.Delete(name);
                _stored[name] = null;
            }

            return null;
        }
        catch (SecretStoreException refused)
        {
            _stored.Remove(name);
            return refused.Message;
        }
    }
}
