using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The numbers an online project's builds for the stores are made with, kept on the website so that builds on several
/// computers and in the cloud never reuse one: each app's latest, asked for by every build for a store.
/// </summary>
public sealed partial class AbyssSite
{
    /// <summary>The online project's numbers, by store and app.</summary>
    /// <exception cref="SiteException">The website refused it, or could not be reached.</exception>
    public async Task<IReadOnlyList<SiteStoreNumber>> StoreNumbersAsync(Guid project, string token, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Asking(HttpMethod.Get, $"/api/v1/projects/{project:D}/store-numbers", token);
        using JsonDocument answer = await SendAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new SiteException("The website listed no store numbers.");
        return Read<IReadOnlyList<SiteStoreNumber>>(answer, root => [.. root.EnumerateArray().Select(number => new SiteStoreNumber(
            StoreOf(Text(number, "store")),
            Text(number, "appId"),
            number.GetProperty("last").GetInt32(),
            Optional(number, "updatedBy")))]);
    }

    /// <summary>
    /// The number a build of the online project's app for a store is made with: <paramref name="desired"/>, what Player
    /// gives, where it is above the last any build was given, else the one after the last; kept as the last.
    /// </summary>
    /// <exception cref="SiteException">The website refused it - the app's identifier or the number one the store takes not, or every number used - or could not be reached.</exception>
    public async Task<int> ReserveStoreNumberAsync(Guid project, BuildStore store, string appId, int desired, string token, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(appId);
        using HttpRequestMessage request = Asking(HttpMethod.Post, $"/api/v1/projects/{project:D}/store-numbers/reserve", token);
        request.Content = NumberAsked(null, store, appId, desired);
        return await NumberAsync(request, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The number a cloud build for a store is made with, asked as <see cref="ReserveStoreNumberAsync"/> is, with the
    /// build's own token at the address the build's machine gives (<see cref="StoreNumbers.UrlVariable"/>).
    /// </summary>
    /// <exception cref="SiteException">The website refused it, or could not be reached.</exception>
    public async Task<int> ReserveCloudStoreNumberAsync(Uri at, string buildToken, BuildStore store, string appId, int desired, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(at);
        ArgumentException.ThrowIfNullOrEmpty(buildToken);
        ArgumentException.ThrowIfNullOrEmpty(appId);
        using var request = new HttpRequestMessage(HttpMethod.Post, at) { Content = NumberAsked(buildToken, store, appId, desired) };
        return await NumberAsync(request, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Takes <paramref name="last"/> as the latest build's number of the online project's app for a store, lower or higher: the next is above it.</summary>
    /// <exception cref="SiteException">The website refused it - <c>403</c> for one who does not manage the project - or could not be reached.</exception>
    public async Task SetStoreNumberAsync(Guid project, BuildStore store, string appId, int last, string token, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(appId);
        using HttpRequestMessage request = Asking(HttpMethod.Put, $"/api/v1/projects/{project:D}/store-numbers", token);
        request.Content = new StringContent(
            Json(writer =>
            {
                writer.WriteString("store", store.ToString());
                writer.WriteString("appId", appId);
                writer.WriteNumber("last", last);
            }),
            Encoding.UTF8,
            "application/json");
        using JsonDocument? answer = await SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private static StringContent NumberAsked(string? buildToken, BuildStore store, string appId, int desired) => new(
        Json(writer =>
        {
            if (buildToken is not null)
            {
                writer.WriteString("token", buildToken);
            }

            writer.WriteString("store", store.ToString());
            writer.WriteString("appId", appId);
            writer.WriteNumber("desired", desired);
        }),
        Encoding.UTF8,
        "application/json");

    private async Task<int> NumberAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using JsonDocument answer = await SendAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new SiteException("The website gave no number.");
        return Read(answer, root => root.GetProperty("number").GetInt32());
    }

    private static BuildStore StoreOf(string name) => Enum.TryParse(name, out BuildStore store) && Enum.IsDefined(store)
        ? store
        : throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"'{name}' is no store builds are numbered for"));
}

/// <summary>A store whose builds of an app are numbered, each above the last it took.</summary>
public enum BuildStore
{
    /// <summary>Google Play: an Android app's version code.</summary>
    GooglePlay,

    /// <summary>The App Store: an iOS app's build number.</summary>
    AppStore,
}

/// <summary>The number of an online project's latest build of an app for a store, as the website keeps it.</summary>
/// <param name="Store">The store.</param>
/// <param name="AppId">The app's package name or bundle identifier.</param>
/// <param name="Last">The latest build's number: the next is above it.</param>
/// <param name="UpdatedBy">Who last asked for one or set it; null once their account is gone.</param>
public sealed record SiteStoreNumber(BuildStore Store, string AppId, int Last, string? UpdatedBy);
