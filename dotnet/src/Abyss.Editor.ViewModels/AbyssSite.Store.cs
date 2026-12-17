using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The website's store of packages, as the Package Manager's Store asks it: a page of them, one with its versions
/// and what it needs, a free one added to My Assets, and a version's file downloaded.
/// </summary>
public sealed partial class AbyssSite
{
    /// <summary>How many packages a page of the store lists.</summary>
    public const int StorePageSize = 50;

    private HttpClient? _downloads;

    /// <summary>
    /// A page of the store's packages, the most downloaded first, matching <paramref name="search"/> where it says
    /// something; what the account sees, signed in with <paramref name="token"/>, and what anyone does without.
    /// </summary>
    /// <exception cref="SiteException">The website refused it, or could not be reached.</exception>
    public async Task<StoreListing> PackagesAsync(string? search, int page, string? token, CancellationToken cancellationToken)
    {
        string path = string.Create(CultureInfo.InvariantCulture, $"/api/v1/packages?Sort=Downloads&Page={page}&PageSize={StorePageSize}")
            + (search is { Length: > 0 } words ? "&Search=" + Uri.EscapeDataString(words) : string.Empty);
        using HttpRequestMessage request = Asking(HttpMethod.Get, path, token);
        using JsonDocument answer = await SendAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new SiteException("The website listed no packages.");
        return Read(answer, root => new StoreListing(
            [.. root.GetProperty("items").EnumerateArray().Select(StoreItemOf)],
            root.GetProperty("page").GetInt32(),
            root.GetProperty("totalPages").GetInt32(),
            root.GetProperty("totalCount").GetInt32()));
    }

    /// <summary>One of the store's packages, with the versions it lists, what its newest needs, its README and its gallery.</summary>
    /// <exception cref="SiteException">The website refused it - none of that id is to be seen - or could not be reached.</exception>
    public async Task<StoreItem> PackageAsync(string id, string? token, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Asking(HttpMethod.Get, $"/api/v1/packages/{Uri.EscapeDataString(id)}", token);
        using JsonDocument answer = await SendAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new SiteException($"The website said nothing of {id}.");
        return Read(answer, root =>
        {
            StoreItem item = StoreItemOf(root);
            string[] versions = [.. root.GetProperty("versions").EnumerateArray()
                .Where(version => Optional(version, "state") == "Published" && !Has(version, "blocked"))
                .Select(version => Text(version, "version"))
                .OrderByDescending(version => PackageVersionOf(version))];
            PackageNeedOnline[] needs = [.. root.GetProperty("dependencies").EnumerateArray().Select(need => new PackageNeedOnline(Text(need, "id"), Text(need, "range")))];
            return item with { Versions = versions, Needs = needs, Readme = ReadmeOf(item.Id, root), Gallery = GalleryOf(root) };
        });
    }

    /// <summary>
    /// A page of the packages the account owns, its My Assets on the website: acquired, bought, granted, or its
    /// publishers' own; 100 a page.
    /// </summary>
    /// <exception cref="SiteException">The website refused it, or could not be reached.</exception>
    public async Task<StoreListing> AssetsAsync(int page, string token, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Asking(HttpMethod.Get, string.Create(CultureInfo.InvariantCulture, $"/api/v1/account/assets?Kind=Package&Page={page}&PageSize=100"), token);
        using JsonDocument answer = await SendAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new SiteException("The website listed none of what the account owns.");
        return Read(answer, root => new StoreListing(
            [.. root.GetProperty("items").EnumerateArray().Select(asset => StoreItemOf(asset) with { Owned = true })],
            root.GetProperty("page").GetInt32(),
            root.GetProperty("totalPages").GetInt32(),
            root.GetProperty("totalCount").GetInt32()));
    }

    /// <summary>Adds a free Public package to the account's My Assets; one it has already stays as it was.</summary>
    /// <exception cref="SiteException">The website refused it - a paid one, say - or could not be reached.</exception>
    public async Task AcquireAsync(string id, string token, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Asking(HttpMethod.Post, $"/api/v1/packages/{Uri.EscapeDataString(id)}/acquire", token);
        (await SendAsync(request, cancellationToken).ConfigureAwait(false))?.Dispose();
    }

    /// <summary>
    /// A package at an exact <paramref name="version"/>, or the newest the store lists in <paramref name="range"/>,
    /// with the link its file downloads from, or why the account cannot have it.
    /// </summary>
    /// <exception cref="SiteException">The website refused to say, or could not be reached.</exception>
    public async Task<ResolvedDownload> ResolveAsync(string id, string? version, string? range, string? token, CancellationToken cancellationToken)
    {
        string body = Json(writer =>
        {
            writer.WriteStartArray("packages");
            writer.WriteStartObject();
            writer.WriteString("id", id);
            if (version is not null)
            {
                writer.WriteString("version", version);
            }

            if (range is not null)
            {
                writer.WriteString("range", range);
            }

            writer.WriteEndObject();
            writer.WriteEndArray();
        });
        using HttpRequestMessage request = Asking(HttpMethod.Post, "/api/v1/packages/resolve", token);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        using JsonDocument answer = await SendAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new SiteException($"The website said nothing of {id}.");
        return Read(answer, root =>
        {
            JsonElement resolved = root.EnumerateArray().FirstOrDefault();
            if (resolved.ValueKind != JsonValueKind.Object)
            {
                throw new SiteException($"The website said nothing of {id}.");
            }

            if (resolved.TryGetProperty("refusal", out JsonElement refusal) && refusal.ValueKind == JsonValueKind.Object)
            {
                return new ResolvedDownload(id, null, null, Optional(refusal, "reason"), Optional(refusal, "message") ?? $"{id} cannot be had.");
            }

            JsonElement download = resolved.GetProperty("download");
            var ticket = new DownloadTicket(new Uri(Text(download, "url")), Text(download, "fileName"), download.GetProperty("sizeBytes").GetInt64(), Text(download, "sha256"));
            return new ResolvedDownload(id, Text(resolved, "version"), ticket, null, null);
        });
    }

    /// <summary>
    /// Downloads a version's file to <paramref name="file"/>, from the link the website signed: straight from where
    /// the files are kept, never through the website. A file not of the size and SHA-256 the website gave is
    /// deleted, and refused.
    /// </summary>
    /// <exception cref="SiteException">It could not be downloaded, or is not the file the website said.</exception>
    public async Task DownloadAsync(DownloadTicket ticket, string file, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await Downloads.GetAsync(ticket.Url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new SiteException($"{ticket.FileName} could not be downloaded: {(int)response.StatusCode} {response.ReasonPhrase}.");
            }

            string hash;
            await using (Stream from = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var to = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                byte[] buffer = new byte[81920];
                int read;
                while ((read = await from.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    sha.AppendData(buffer, 0, read);
                    await to.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                }

                hash = Convert.ToHexStringLower(sha.GetHashAndReset());
            }

            if (new FileInfo(file).Length != ticket.SizeBytes || !string.Equals(hash, ticket.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(file);
                throw new SiteException($"{ticket.FileName} was not downloaded whole: it is not the file the website said.");
            }
        }
        catch (HttpRequestException unreachable)
        {
            File.Delete(file);
            throw new SiteException($"{ticket.FileName} could not be downloaded: {unreachable.Message}", unreachable);
        }
        catch (IOException lost)
        {
            // The connection lost partway, or the file not written: what there is of it is no use.
            File.Delete(file);
            throw new SiteException($"{ticket.FileName} could not be downloaded: {lost.Message}", lost);
        }
    }

    /// <summary>
    /// Downloads a package's icon, which the store keeps apart from any version, to <paramref name="file"/>: the
    /// website sends the browser on to where it is kept. Whether it has one.
    /// </summary>
    /// <exception cref="SiteException">It could not be downloaded.</exception>
    public async Task<bool> IconAsync(string id, string file, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await Downloads.GetAsync(new Uri(Address, $"/api/v1/packages/{Uri.EscapeDataString(id)}/icon"), cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return false;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new SiteException($"{id}'s icon could not be downloaded: {(int)response.StatusCode} {response.ReasonPhrase}.");
            }

            await using var to = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None);
            await response.Content.CopyToAsync(to, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception lost) when (lost is HttpRequestException or IOException)
        {
            throw new SiteException($"{id}'s icon could not be downloaded: {lost.Message}", lost);
        }
    }

    /// <summary>
    /// Downloads a file of a store page - a README's picture, or a gallery's picture, video, model or sound - to
    /// <paramref name="file"/>, from the address the website signed: straight from where the files are kept. One larger
    /// than <paramref name="most"/> bytes, the store's limit for its kind, is refused, and nothing is left of it.
    /// </summary>
    /// <exception cref="SiteException">It could not be downloaded, or is larger than it can be.</exception>
    public async Task MediaAsync(Uri url, string file, long most, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        ArgumentException.ThrowIfNullOrEmpty(file);
        // Written beside it first, so a download cut short never stands as the file.
        string part = file + ".part";
        string named = Uri.UnescapeDataString(url.Segments[^1]);
        try
        {
            using HttpResponseMessage response = await Downloads.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new SiteException($"{named} could not be downloaded: {(int)response.StatusCode} {response.ReasonPhrase}.");
            }

            if (response.Content.Headers.ContentLength > most)
            {
                throw new SiteException($"{named} is larger than the store keeps.");
            }

            await using (Stream from = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var to = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                byte[] buffer = new byte[81920];
                long written = 0;
                int read;
                while ((read = await from.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    written += read;
                    if (written > most)
                    {
                        throw new SiteException($"{named} is larger than the store keeps.");
                    }

                    await to.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                }
            }

            File.Move(part, file, overwrite: true);
        }
        catch (Exception lost) when (lost is HttpRequestException or IOException or SiteException)
        {
            File.Delete(part);
            throw lost as SiteException ?? new SiteException($"{named} could not be downloaded: {lost.Message}", lost);
        }
    }

    /// <summary>A package's README as its details have it, each picture named by the version it is of; null for none.</summary>
    private static ShownReadme? ReadmeOf(string id, JsonElement root)
    {
        if (!root.TryGetProperty("readme", out JsonElement readme) || readme.ValueKind != JsonValueKind.Object || Optional(readme, "text") is not { } text)
        {
            return null;
        }

        string version = Optional(readme, "version") ?? string.Empty;
        Dictionary<string, PictureSource> pictures = new(StringComparer.Ordinal);
        if (readme.TryGetProperty("pictures", out JsonElement each) && each.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty picture in each.EnumerateObject())
            {
                if (picture.Value.ValueKind == JsonValueKind.String && Uri.TryCreate(picture.Value.GetString(), UriKind.Absolute, out Uri? url))
                {
                    // A version, once published, never changes: its pictures are named by it.
                    pictures[picture.Name] = new PictureSource($"{id}@{version}/{picture.Name}", Url: url);
                }
            }
        }

        return new ShownReadme(ReadmeDocument.Read(text), pictures);
    }

    /// <summary>A store page's gallery as its details have it, its entries in their order; empty for none.</summary>
    private static StoreGalleryEntry[] GalleryOf(JsonElement root)
    {
        if (!root.TryGetProperty("media", out JsonElement media) || media.ValueKind != JsonValueKind.Object
            || !media.TryGetProperty("gallery", out JsonElement gallery) || gallery.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        List<StoreGalleryEntry> entries = [];
        foreach (JsonElement entry in gallery.EnumerateArray())
        {
            if (Optional(entry, "kind") == "Sounds")
            {
                StoreMedia[] sounds = entry.TryGetProperty("sounds", out JsonElement list) && list.ValueKind == JsonValueKind.Array
                    ? [.. list.EnumerateArray().Select(MediaOf).OfType<StoreMedia>()]
                    : [];
                if (sounds.Length > 0)
                {
                    entries.Add(new StoreGalleryEntry(null, sounds));
                }
            }
            else if (entry.TryGetProperty("media", out JsonElement one) && MediaOf(one) is { Kind: not StoreMediaKind.Sound } shown)
            {
                entries.Add(new StoreGalleryEntry(shown, []));
            }
        }

        return [.. entries];
    }

    /// <summary>A piece of a gallery; null for one of a kind this editor does not know, or with no file to show.</summary>
    private static StoreMedia? MediaOf(JsonElement media)
    {
        if (media.ValueKind != JsonValueKind.Object
            || Optional(media, "id") is not { } id
            || !Enum.TryParse(Optional(media, "kind"), out StoreMediaKind kind) || !Enum.IsDefined(kind)
            || !Uri.TryCreate(Optional(media, "url"), UriKind.Absolute, out Uri? url))
        {
            return null;
        }

        static int? Whole(JsonElement media, string name) =>
            media.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int whole) ? whole : null;

        byte[] waveform = media.TryGetProperty("waveform", out JsonElement peaks) && peaks.ValueKind == JsonValueKind.Array
            ? [.. peaks.EnumerateArray().Where(peak => peak.ValueKind == JsonValueKind.Number).Select(peak => (byte)Math.Clamp(peak.GetInt32(), 0, 255))]
            : [];
        return new StoreMedia(
            id,
            kind,
            url,
            Uri.TryCreate(Optional(media, "poster"), UriKind.Absolute, out Uri? poster) ? poster : null,
            Optional(media, "caption"),
            Whole(media, "width"),
            Whole(media, "height"),
            media.TryGetProperty("duration", out JsonElement duration) && duration.ValueKind == JsonValueKind.Number ? duration.GetDouble() : null,
            waveform,
            media.TryGetProperty("size", out JsonElement size) && size.ValueKind == JsonValueKind.Number ? size.GetInt64() : 0);
    }

    /// <summary>A request to the website, signed in with <paramref name="token"/> where there is one.</summary>
    private static HttpRequestMessage Asking(HttpMethod method, string path, string? token)
    {
        var request = new HttpRequestMessage(method, path);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    /// <summary>What downloads files: with no time limit, as a large package may take minutes.</summary>
    private HttpClient Downloads => _downloads ??= new HttpClient(_handler ?? new SocketsHttpHandler(), disposeHandler: _handler is null)
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };

    private static StoreItem StoreItemOf(JsonElement item)
    {
        JsonElement publisher = item.GetProperty("publisher");
        decimal? price = item.TryGetProperty("price", out JsonElement priced) && priced.ValueKind == JsonValueKind.Number ? priced.GetDecimal() : null;
        return new StoreItem(
            Text(item, "id"),
            Text(item, "displayName"),
            Optional(item, "description"),
            Text(publisher, "displayName"),
            publisher.TryGetProperty("isEngine", out JsonElement engine) && engine.ValueKind == JsonValueKind.True,
            Optional(item, "latestVersion"),
            Optional(item, "engineRange"),
            price is > 0m ? price : null,
            Optional(item, "currency"),
            item.TryGetProperty("owned", out JsonElement owned) && owned.ValueKind == JsonValueKind.True,
            item.TryGetProperty("downloadCount", out JsonElement count) && count.ValueKind == JsonValueKind.Number ? count.GetInt64() : 0,
            Has(item, "blocked"),
            [],
            []);
    }

    private static string? Optional(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool Has(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);

    private static Abyss.Core.PackageVersion PackageVersionOf(string version) =>
        Abyss.Core.PackageVersion.Parse(version) ?? default;
}

/// <summary>A page of the store's packages.</summary>
/// <param name="Items">Its packages.</param>
/// <param name="Page">Which page it is, from 1.</param>
/// <param name="Pages">How many pages there are.</param>
/// <param name="Count">How many packages there are in all.</param>
public sealed record StoreListing(IReadOnlyList<StoreItem> Items, int Page, int Pages, int Count);

/// <summary>One of the store's packages, as the website lists it.</summary>
/// <param name="Id">Its id, <c>maker.name</c>.</param>
/// <param name="Name">Its display name.</param>
/// <param name="Description">What it is, in a line or two.</param>
/// <param name="Publisher">Who publishes it.</param>
/// <param name="ByEngine">Whether it is the engine's own.</param>
/// <param name="LatestVersion">Its newest listed version; null for none.</param>
/// <param name="EngineRange">The engine versions it is made for; null when it names none.</param>
/// <param name="Price">Its price; null when free.</param>
/// <param name="Currency">The price's currency.</param>
/// <param name="Owned">Whether the account owns it: acquired, bought, granted, or published by it.</param>
/// <param name="Downloads">How many times it was downloaded.</param>
/// <param name="Blocked">Whether downloads are blocked, for malware, abuse or a legal reason.</param>
/// <param name="Versions">Its listed versions, newest first; only read for a single package.</param>
/// <param name="Needs">The newest version's dependencies; only read for a single package.</param>
/// <param name="Readme">The newest version's README; only read for a single package, null for none.</param>
/// <param name="Gallery">Its store page's gallery; only read for a single package.</param>
public sealed record StoreItem(
    string Id,
    string Name,
    string? Description,
    string Publisher,
    bool ByEngine,
    string? LatestVersion,
    string? EngineRange,
    decimal? Price,
    string? Currency,
    bool Owned,
    long Downloads,
    bool Blocked,
    IReadOnlyList<string> Versions,
    IReadOnlyList<PackageNeedOnline> Needs,
    ShownReadme? Readme = null,
    IReadOnlyList<StoreGalleryEntry>? Gallery = null);

/// <summary>A package a store's package needs, by the versions that will do.</summary>
public sealed record PackageNeedOnline(string Id, string Range);

/// <summary>Where a version's file downloads from, as the website signed it: for minutes, its size and SHA-256 said.</summary>
public sealed record DownloadTicket(Uri Url, string FileName, long SizeBytes, string Sha256);

/// <summary>A package resolved to a version and its file's link, or why the account cannot have it.</summary>
/// <param name="Id">The package asked for.</param>
/// <param name="Version">The version chosen; null where it is refused.</param>
/// <param name="Download">Its file's link; null where it is refused.</param>
/// <param name="Refusal">Why it is refused, as the website names it: <c>NotOwned</c>, <c>SignInNeeded</c>, <c>Blocked</c>...</param>
/// <param name="Why">Why, in words.</param>
public sealed record ResolvedDownload(string Id, string? Version, DownloadTicket? Download, string? Refusal, string? Why);
