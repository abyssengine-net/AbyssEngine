using System.Security.Cryptography;
using System.Text;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The key a platform's builds are signed with, as the online project's secrets hold it for its cloud builds, each part
/// named as a build reads it from its environment: Android's release key, its keystore a file and the rest text; iOS's
/// App Store Connect API key, its <c>.p8</c> a file and its ids text.
/// </summary>
public static class CloudKey
{
    /// <summary>How many times the website's fingerprint hashes a value.</summary>
    public const int FingerprintIterations = 210_000;

    /// <summary>
    /// The secrets a platform's key is sent as, by name; none for a platform no key of the game's signs. Android's Google
    /// Play key, <see cref="GooglePlayKey.Variable"/>, goes with them where Player names one.
    /// </summary>
    public static IReadOnlyList<string> NamesOf(GamePlatform platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        return platform == GamePlatform.Android
            ? [AndroidSigning.KeystoreVariable, AndroidSigning.KeystorePasswordVariable, AndroidSigning.KeyAliasVariable, AndroidSigning.KeyPasswordVariable]
            : platform == GamePlatform.IOS
            ? [AppStoreConnectKey.KeyVariable, AppStoreConnectKey.KeyIdVariable, AppStoreConnectKey.IssuerVariable]
            : [];
    }

    /// <summary>
    /// What tells a copy of a secret's value from another, as the website works it out
    /// (<c>AbyssBackend/src/Abyss.Backend.Application/Projects/SecretEnvelope.cs</c>): PBKDF2 with SHA-256,
    /// <see cref="FingerprintIterations"/> times, salted with <c>&lt;project id&gt;/&lt;name&gt;</c> in UTF-8, in base64.
    /// </summary>
    public static string Fingerprint(ReadOnlySpan<byte> value, Guid project, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(value, Encoding.UTF8.GetBytes($"{project:D}/{name}"), FingerprintIterations, HashAlgorithmName.SHA256, 32);
        return Convert.ToBase64String(hash);
    }

    /// <summary>
    /// The platform's key on this computer, as the secrets it is sent as, in <see cref="NamesOf"/>'s order: Player's, and
    /// the passwords typed or remembered; null where a part is missing, which <paramref name="lacking"/> says.
    /// </summary>
    /// <param name="platform">Android or iOS.</param>
    /// <param name="game">The game's folder.</param>
    /// <param name="player">Its Player.</param>
    /// <param name="signing">The passwords of its Android release key.</param>
    /// <param name="lacking">What is missing, as a sentence; null for nothing.</param>
    public static IReadOnlyList<CloudSecret>? Of(GamePlatform platform, string game, PlayerSettings player, AndroidSigning signing, out string? lacking)
    {
        ArgumentNullException.ThrowIfNull(platform);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(signing);
        try
        {
            return platform == GamePlatform.Android ? Android(game, player, signing, out lacking)
                : platform == GamePlatform.IOS ? IOS(game, player, out lacking)
                : throw new ArgumentException($"{platform.Name} builds sign with no key of the game's.", nameof(platform));
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            lacking = $"The key could not be read: {unread.Message}";
            return null;
        }
    }

    private static List<CloudSecret>? Android(string game, PlayerSettings player, AndroidSigning signing, out string? lacking)
    {
        if (player.AndroidKeystore is not { Length: > 0 } named)
        {
            lacking = "Choose the keystore first.";
            return null;
        }

        string keystore = AndroidSigning.PathOf(game, named);
        if (!File.Exists(keystore))
        {
            lacking = $"The keystore {keystore} is not there.";
            return null;
        }

        if (player.AndroidKeyAlias is not { Length: > 0 } alias)
        {
            lacking = "Choose the key alias first.";
            return null;
        }

        if (signing.StorePassword(keystore) is not { Length: > 0 } password)
        {
            lacking = "Type the keystore's password first.";
            return null;
        }

        // Google Play's key goes with the release key where Player names one, for a cloud build to upload with.
        GooglePlayKey? play = GooglePlayKey.For(game, player, out string? unplayable, static _ => null);
        if (unplayable is not null)
        {
            lacking = char.ToUpperInvariant(unplayable[0]) + unplayable[1..] + ".";
            return null;
        }

        lacking = null;
        return
        [
            new CloudSecret(AndroidSigning.KeystoreVariable, File.ReadAllBytes(keystore), File: true),
            new CloudSecret(AndroidSigning.KeystorePasswordVariable, Encoding.UTF8.GetBytes(password), File: false),
            new CloudSecret(AndroidSigning.KeyAliasVariable, Encoding.UTF8.GetBytes(alias), File: false),

            // A key with no password of its own is opened with the keystore's, as a build here opens it.
            new CloudSecret(AndroidSigning.KeyPasswordVariable, Encoding.UTF8.GetBytes(signing.KeyPassword(keystore, alias) ?? password), File: false),
            .. play is null ? (CloudSecret[])[] : [new CloudSecret(GooglePlayKey.Variable, File.ReadAllBytes(play.KeyFile), File: true)],
        ];
    }

    private static List<CloudSecret>? IOS(string game, PlayerSettings player, out string? lacking)
    {
        if (AppStoreConnectKey.For(game, player, out string? problem, static _ => null) is not { } key)
        {
            lacking = problem is null ? "Choose the API key's .p8 file and type its Key ID and Issuer ID first." : char.ToUpperInvariant(problem[0]) + problem[1..] + ".";
            return null;
        }

        lacking = null;
        return
        [
            new CloudSecret(AppStoreConnectKey.KeyVariable, File.ReadAllBytes(key.KeyFile), File: true),
            new CloudSecret(AppStoreConnectKey.KeyIdVariable, Encoding.UTF8.GetBytes(key.KeyId), File: false),
            new CloudSecret(AppStoreConnectKey.IssuerVariable, Encoding.UTF8.GetBytes(key.IssuerId), File: false),
        ];
    }
}

/// <summary>A part of a key as it is sent to the online project's secrets.</summary>
/// <param name="Name">The environment variable a cloud build has it in.</param>
/// <param name="Value">Its value: a file's bytes, or text's UTF-8.</param>
/// <param name="File">Whether a build is given the path of a file of it, rather than the value itself.</param>
public sealed record CloudSecret(string Name, byte[] Value, bool File)
{
    /// <summary>Its name, never its value: what a log or a test's failure may say.</summary>
    public override string ToString() => Name;
}
