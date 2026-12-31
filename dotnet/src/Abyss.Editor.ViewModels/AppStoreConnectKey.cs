using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// An App Store Connect API key, which Xcode signs an iOS app for the App Store and sends it with, in place of an Apple
/// Account signed in to it, and which a macOS app is notarized with: the private key's <c>.p8</c> file, the key's Key
/// ID and its Issuer ID, as App Store Connect's Users and Access &gt; Integrations shows them.
/// </summary>
/// <param name="KeyFile">The <c>.p8</c> file, its whole path.</param>
/// <param name="KeyId">The key's Key ID.</param>
/// <param name="IssuerId">The key's Issuer ID.</param>
/// <remarks>
/// A build server, and a cloud build from the online project's secrets, names iOS's in its environment:
/// <see cref="KeyVariable"/> the file's path, <see cref="KeyIdVariable"/> and <see cref="IssuerVariable"/>; and a
/// build server macOS's, <see cref="MacKeyVariable"/>, <see cref="MacKeyIdVariable"/> and
/// <see cref="MacIssuerVariable"/>. Given whole, the environment's comes before the Build Profile's.
/// </remarks>
public sealed record AppStoreConnectKey(string KeyFile, string KeyId, string IssuerId)
{
    /// <summary>The environment variable naming the <c>.p8</c> file.</summary>
    public const string KeyVariable = "ABYSS_IOS_API_KEY";

    /// <summary>The environment variable holding the Key ID.</summary>
    public const string KeyIdVariable = "ABYSS_IOS_API_KEY_ID";

    /// <summary>The environment variable holding the Issuer ID.</summary>
    public const string IssuerVariable = "ABYSS_IOS_API_ISSUER_ID";

    /// <summary>The environment variable naming the <c>.p8</c> file a macOS app is notarized with.</summary>
    public const string MacKeyVariable = "ABYSS_MAC_API_KEY";

    /// <summary>The environment variable holding the Key ID of the key a macOS app is notarized with.</summary>
    public const string MacKeyIdVariable = "ABYSS_MAC_API_KEY_ID";

    /// <summary>The environment variable holding the Issuer ID of the key a macOS app is notarized with.</summary>
    public const string MacIssuerVariable = "ABYSS_MAC_API_ISSUER_ID";

    /// <summary>
    /// The key the environment gives whole, else the Build Profile's whole; null where neither is, and for a <c>.p8</c> file not
    /// there, which <paramref name="problem"/> says.
    /// </summary>
    /// <param name="game">The game's folder, which the profile's file may be a path of.</param>
    /// <param name="profile">The Build Profile built.</param>
    /// <param name="problem">What is wrong with the key named: a file not there, a part missing; null for nothing.</param>
    /// <param name="environment">Reads an environment variable: the process's own unless a test says.</param>
    public static AppStoreConnectKey? For(string game, BuildProfile profile, out string? problem, Func<string, string?>? environment = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return Of(game, (KeyVariable, KeyIdVariable, IssuerVariable), (profile.IOSApiKey, profile.IOSApiKeyId, profile.IOSApiIssuer), out problem, environment);
    }

    /// <summary>
    /// The key a macOS app is notarized with: the environment's whole (<see cref="MacKeyVariable"/>), else the Build
    /// Profile's whole (<see cref="BuildProfile.MacApiKey"/>); null where neither is, and for a <c>.p8</c> file not
    /// there, which <paramref name="problem"/> says.
    /// </summary>
    /// <param name="game">The game's folder, which the profile's file may be a path of.</param>
    /// <param name="profile">The Build Profile built.</param>
    /// <param name="problem">What is wrong with the key named: a file not there, a part missing; null for nothing.</param>
    /// <param name="environment">Reads an environment variable: the process's own unless a test says.</param>
    public static AppStoreConnectKey? ForMac(string game, BuildProfile profile, out string? problem, Func<string, string?>? environment = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return Of(game, (MacKeyVariable, MacKeyIdVariable, MacIssuerVariable), (profile.MacApiKey, profile.MacApiKeyId, profile.MacApiIssuer), out problem, environment);
    }

    /// <summary>The key the environment's <paramref name="variables"/> give whole, else the profile's <paramref name="named"/> whole.</summary>
    private static AppStoreConnectKey? Of(string game, (string Key, string KeyId, string Issuer) variables, (string? Key, string? KeyId, string? Issuer) named, out string? problem, Func<string, string?>? environment)
    {
        environment ??= Environment.GetEnvironmentVariable;
        problem = null;

        (string? file, string? id, string? issuer) = environment(variables.Key) is { Length: > 0 } given
            ? (given, environment(variables.KeyId), environment(variables.Issuer))
            : named;
        if (file is not { Length: > 0 } && id is not { Length: > 0 } && issuer is not { Length: > 0 })
        {
            return null;
        }

        if (file is not { Length: > 0 } || id is not { Length: > 0 } || issuer is not { Length: > 0 })
        {
            problem = "the App Store Connect API key needs its .p8 file, its Key ID and its Issuer ID";
            return null;
        }

        string path = Path.GetFullPath(Path.Combine(game, file));
        if (!File.Exists(path))
        {
            problem = $"the App Store Connect API key {path} is not there";
            return null;
        }

        return new AppStoreConnectKey(path, id.Trim(), issuer.Trim());
    }

    /// <summary>Whether <paramref name="id"/> is a Key ID App Store Connect gives: ten capital letters and digits.</summary>
    public static bool IsKeyId(string? id) => BuildProfile.IsAppleTeam(id);

    /// <summary>Whether <paramref name="issuer"/> is an Issuer ID App Store Connect gives: a UUID.</summary>
    public static bool IsIssuerId(string? issuer) => Guid.TryParseExact(issuer, "D", out _);

    /// <summary>The arguments that have <c>xcodebuild</c> sign in to App Store Connect with the key.</summary>
    public IReadOnlyList<string> Arguments => ["-authenticationKeyPath", KeyFile, "-authenticationKeyID", KeyId, "-authenticationKeyIssuerID", IssuerId];

    /// <summary>The arguments that have <c>notarytool</c> sign in to Apple's notary service with the key.</summary>
    public IReadOnlyList<string> NotaryArguments => ["--key", KeyFile, "--key-id", KeyId, "--issuer", IssuerId];
}
