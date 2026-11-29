using System.Text;
using System.Text.Json;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The secrets of an online project, as Player's Cloud Key asks the website: their names and fingerprints, never their
/// values, and one set.
/// </summary>
public sealed partial class AbyssSite
{
    /// <summary>The online project's secrets by name, never their values; each one's fingerprint where the account may set it.</summary>
    /// <exception cref="SiteException">The website refused it, or could not be reached.</exception>
    public async Task<IReadOnlyList<SiteSecret>> SecretsAsync(Guid project, string token, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Asking(HttpMethod.Get, $"/api/v1/projects/{project:D}/secrets", token);
        using JsonDocument answer = await SendAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new SiteException("The website listed no secrets.");
        return Read<IReadOnlyList<SiteSecret>>(answer, root => [.. root.EnumerateArray().Select(secret => new SiteSecret(
            Text(secret, "name"),
            Optional(secret, "kind") == "File",
            Optional(secret, "fingerprint")))]);
    }

    /// <summary>
    /// Sets the online project's secret <paramref name="name"/>, new or in place of the one it had: a build is given the
    /// path of a file of <paramref name="value"/> where <paramref name="file"/>, else the value as text.
    /// </summary>
    /// <exception cref="SiteException">The website refused it - <c>403</c> with the code <c>secrets-need-pro</c> on Free - or could not be reached.</exception>
    public async Task SetSecretAsync(Guid project, string name, ReadOnlyMemory<byte> value, bool file, string token, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using HttpRequestMessage request = Asking(HttpMethod.Put, $"/api/v1/projects/{project:D}/secrets/{Uri.EscapeDataString(name)}", token);
        request.Content = new StringContent(
            Json(writer =>
            {
                writer.WriteString("kind", file ? "File" : "Text");
                writer.WriteBase64String("value", value.Span);
            }),
            Encoding.UTF8,
            "application/json");
        using JsonDocument? answer = await SendAsync(request, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>A secret of an online project, as the website tells the account of it: never its value.</summary>
/// <param name="Name">The environment variable a cloud build has it in.</param>
/// <param name="File">Whether the variable holds a file's path, rather than the value itself.</param>
/// <param name="Fingerprint">
/// What tells a copy of the value from another, for those who may set it; null for others. See
/// <see cref="CloudKey.Fingerprint"/>.
/// </param>
public sealed record SiteSecret(string Name, bool File, string? Fingerprint);
