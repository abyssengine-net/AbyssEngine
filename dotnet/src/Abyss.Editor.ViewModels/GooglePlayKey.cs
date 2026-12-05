using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The key of a Google Play service account, which uploads App Bundles through Google Play's Developer API: its JSON
/// file, as Google Cloud's console downloads it, with the account's email, its private key and where tokens are asked
/// for. The account is given access to the app in Google Play Console's Users and permissions.
/// </summary>
/// <param name="KeyFile">The JSON file, its whole path.</param>
/// <param name="ClientEmail">The service account's email, which signs in.</param>
/// <param name="PrivateKey">Its private key, in PEM.</param>
/// <param name="TokenUri">Where a token is asked for.</param>
/// <remarks>
/// A build server, and a cloud build from the online project's secrets, names the file in <see cref="Variable"/>,
/// which comes before the Build Profile's.
/// </remarks>
public sealed record GooglePlayKey(string KeyFile, string ClientEmail, string PrivateKey, string TokenUri)
{
    /// <summary>The environment variable naming the key's JSON file.</summary>
    public const string Variable = "ABYSS_GOOGLE_PLAY_KEY";

    /// <summary>Where Google issues tokens, for a key that names none.</summary>
    public const string DefaultTokenUri = "https://oauth2.googleapis.com/token";

    /// <summary>
    /// The key the environment names, else the Build Profile's; null where neither names one, and for a file that is not there or
    /// is no service account's key, which <paramref name="problem"/> says.
    /// </summary>
    /// <param name="game">The game's folder, which the profile's file may be a path of.</param>
    /// <param name="profile">The Build Profile built.</param>
    /// <param name="problem">What is wrong with the key named; null for nothing.</param>
    /// <param name="environment">Reads an environment variable: the process's own unless a test says.</param>
    public static GooglePlayKey? For(string game, BuildProfile profile, out string? problem, Func<string, string?>? environment = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        environment ??= Environment.GetEnvironmentVariable;
        problem = null;
        if ((environment(Variable) is { Length: > 0 } given ? given : profile.AndroidGooglePlayKey) is not { Length: > 0 } named)
        {
            return null;
        }

        string file = Path.GetFullPath(Path.Combine(game, named));
        if (!File.Exists(file))
        {
            problem = $"the Google Play key {file} is not there";
            return null;
        }

        try
        {
            using JsonDocument key = JsonDocument.Parse(File.ReadAllText(file));
            JsonElement root = key.RootElement;
            string? Text(string name) => root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            if (Text("type") != "service_account" || Text("client_email") is not { Length: > 0 } email || Text("private_key") is not { Length: > 0 } privateKey)
            {
                problem = $"the Google Play key {file} is not a service account's JSON key";
                return null;
            }

            return new GooglePlayKey(file, email, privateKey, Text("token_uri") is { Length: > 0 } uri ? uri : DefaultTokenUri);
        }
        catch (Exception unread) when (unread is JsonException or IOException or UnauthorizedAccessException)
        {
            problem = $"the Google Play key {file} could not be read: {unread.Message}";
            return null;
        }
    }

    /// <summary>The key, never its private key: what a log or a test's failure may say.</summary>
    public override string ToString() => $"{ClientEmail} in {KeyFile}";
}
