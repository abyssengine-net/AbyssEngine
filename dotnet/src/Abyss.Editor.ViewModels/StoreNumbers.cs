using System.Net;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The number a build for a store is made with, asked of the website, so that builds on several computers and in the
/// cloud never reuse one: the number Player gives where it is above the last any build was given, else the one after.
/// A cloud build asks with its own token, at the address its machine gives in its environment; any other with the
/// account signed in, for the game's online project.
/// </summary>
/// <param name="account">The account signed in, whose token asks; read as each build asks.</param>
/// <param name="project">The game's online project; null for none, which no number is kept for.</param>
/// <param name="environment">The editor's environment, where a cloud build's machine names its address and token.</param>
public sealed class StoreNumbers(Func<AccountViewModel> account, Func<Guid?> project, Func<string, string?> environment)
{
    /// <summary>Where a cloud build's machine says the number is asked: the website's address of it for the build.</summary>
    public const string UrlVariable = "ABYSS_STORE_NUMBER_URL";

    /// <summary>What a cloud build's machine asks with: the build's own token.</summary>
    public const string TokenVariable = "ABYSS_STORE_NUMBER_TOKEN";

    /// <summary>The number a build of <paramref name="appId"/> for <paramref name="store"/> is made with, and where it is from.</summary>
    /// <param name="store">The store the build is for.</param>
    /// <param name="appId">The app's package name or bundle identifier.</param>
    /// <param name="desired">The number the build has without the website: Player's, or what the command line gives.</param>
    /// <param name="cancellationToken">Stops the asking.</param>
    /// <returns>The number; null where nobody keeps one: no cloud build, and no online project or nobody signed in.</returns>
    /// <exception cref="SiteException">The website refused it, or could not be reached.</exception>
    public async Task<StoreNumber?> AskAsync(BuildStore store, string appId, int desired, CancellationToken cancellationToken)
    {
        AccountViewModel signedIn = account();
        if (environment(UrlVariable) is { Length: > 0 } url && environment(TokenVariable) is { Length: > 0 } token)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? at) || at.Scheme is not ("https" or "http"))
            {
                throw new SiteException($"{UrlVariable} names no website's address: '{url}'.");
            }

            int number = await signedIn.Site.ReserveCloudStoreNumberAsync(at, token, store, appId, desired, cancellationToken).ConfigureAwait(false);
            return new StoreNumber(number, at.Host);
        }

        if (project() is not { } online || signedIn.Token is not { } accountToken)
        {
            return null;
        }

        try
        {
            int reserved = await signedIn.Site.ReserveStoreNumberAsync(online, store, appId, desired, accountToken, cancellationToken).ConfigureAwait(false);
            return new StoreNumber(reserved, signedIn.Site.Address.Host);
        }
        catch (SiteException refused) when (refused.Status == HttpStatusCode.Forbidden)
        {
            // The website keeps numbers only for those its cloud builds are open to: none kept for this account.
            return null;
        }
    }
}

/// <summary>The number a build for a store is made with, as the website gave it.</summary>
/// <param name="Number">The number.</param>
/// <param name="From">The website that gave it, by its host: <c>abyssengine.net</c>.</param>
public sealed record StoreNumber(int Number, string From);
