using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// An App Store Connect API key, which Xcode signs an app for the App Store and sends it with, in place of an Apple
/// Account signed in to it: the private key's <c>.p8</c> file, the key's Key ID and its Issuer ID, as App Store
/// Connect's Users and Access &gt; Integrations shows them.
/// </summary>
/// <param name="KeyFile">The <c>.p8</c> file, its whole path.</param>
/// <param name="KeyId">The key's Key ID.</param>
/// <param name="IssuerId">The key's Issuer ID.</param>
/// <remarks>
/// A build server, and a cloud build from the online project's secrets, names it in its environment:
/// <see cref="KeyVariable"/> the file's path, <see cref="KeyIdVariable"/> and <see cref="IssuerVariable"/>; given
/// whole, the environment's comes before the Build Profile's.
/// </remarks>
public sealed record AppStoreConnectKey(string KeyFile, string KeyId, string IssuerId)
{
    /// <summary>The environment variable naming the <c>.p8</c> file.</summary>
    public const string KeyVariable = "ABYSS_IOS_API_KEY";

    /// <summary>The environment variable holding the Key ID.</summary>
    public const string KeyIdVariable = "ABYSS_IOS_API_KEY_ID";

    /// <summary>The environment variable holding the Issuer ID.</summary>
    public const string IssuerVariable = "ABYSS_IOS_API_ISSUER_ID";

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
        environment ??= Environment.GetEnvironmentVariable;
        problem = null;

        (string? file, string? id, string? issuer) = environment(KeyVariable) is { Length: > 0 } given
            ? (given, environment(KeyIdVariable), environment(IssuerVariable))
            : (profile.IOSApiKey, profile.IOSApiKeyId, profile.IOSApiIssuer);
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
}
