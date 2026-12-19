using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Editor.ViewModels;
using Abyss.Tooling;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Abyss.Editor.Agents;

/// <remarks>
/// The tools for the game's packages, as the Package Manager has them: what the game has, what it can be given,
/// and giving it or taking it away. An agent installs only the engine's own packages and those the developer's
/// account owns, signed by someone the editor trusts and made for this engine; it never buys one, nor adds one
/// to the account. What the window would ask the developer about first is refused, saying so.
/// </remarks>
public sealed partial class EditorTools
{
    /// <summary>How long a call that asks the website waits for its answer before it goes on with the registry's alone.</summary>
    public TimeSpan WebsitePatience { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>How long <c>install_package</c> waits for a package to download from the website.</summary>
    public TimeSpan DownloadPatience { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>The <c>packages</c> tool.</summary>
    [McpServerTool(Name = "packages", Title = "Packages", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = true)]
    [Description("The game's packages, each with a newer version the registry or the Abyss Engine website has of it; and what install_package can add: the engine's own packages, and those the developer's account owns on the website. Asks the website, waiting a few seconds at most.")]
    public Task<string> Packages(CancellationToken cancellationToken = default) =>
        Call(
            nameof(Packages),
            async token =>
            {
                bool answered = await AskWebsite(token).ConfigureAwait(false);
                return await _engine.Ask(_ => Catalog(answered).ToJsonString(Written), token).ConfigureAwait(false);
            },
            cancellationToken,
            Patience + WebsitePatience);

    /// <summary>The <c>install_package</c> tool.</summary>
    [McpServerTool(Name = "install_package", Title = "Install a package", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = true)]
    [Description("Installs a package in the game with the packages it needs, as the Package Manager does, or changes the game's package to another version. Only the engine's own packages and those the developer's account owns, from the registry or downloaded from the website, signed by someone the editor trusts and made for this engine; nothing is bought. A change the Package Manager would ask the developer about first is refused, such as one over files of the package changed here. The game's scripts build again after.")]
    public Task<string> InstallPackage(
        [Description("The package's id, as packages lists it.")] string id,
        [Description("The version; the newest where none is given.")] string? version = null,
        CancellationToken cancellationToken = default) =>
        Call(nameof(InstallPackage), token => Installing(id, version, token), cancellationToken, Patience + WebsitePatience + DownloadPatience);

    /// <summary>The <c>remove_package</c> tool.</summary>
    [McpServerTool(Name = "remove_package", Title = "Remove a package", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Takes a package out of the game, into the system's trash, as the Package Manager's Remove does. Refused while the game's scenes, prefabs, scripts or other packages use it, or where the registry could not give it back as it is. The game's scripts build again after.")]
    public Task<string> RemovePackage(
        [Description("The package's id, as packages lists it.")] string id,
        CancellationToken cancellationToken = default) =>
        Call(
            nameof(RemovePackage),
            token => _engine.Ask(
                _ =>
                {
                    Unasked();
                    string wanted = Id(id);
                    PackagesViewModel packages = _editor.Packages;
                    packages.Refresh();
                    if (packages.LookOverRemoval(wanted) is not { } removal)
                    {
                        throw new McpException($"the game has no package {wanted}");
                    }

                    if (removal.Loses is { } loses)
                    {
                        throw new McpException($"{wanted} was not removed: {loses}");
                    }

                    if (removal.Users.Any)
                    {
                        throw new McpException($"{wanted} was not removed: {Uses(removal.Users)}");
                    }

                    return packages.Remove(wanted)
                        ? Done(packages.Note).ToJsonString(Written)
                        : throw new McpException(packages.Note ?? $"{wanted} was not removed");
                },
                token),
            cancellationToken);

    /// <summary>
    /// Reads the game's and the registry's packages again, and asks the website of them and of what the account owns;
    /// whether it answered within <see cref="WebsitePatience"/>, what it said taken in as the editor's frames go on.
    /// </summary>
    private async Task<bool> AskWebsite(CancellationToken cancellationToken)
    {
        Task asked = await _engine.Ask(
            _ =>
            {
                _editor.Packages.Refresh();
                return _editor.Packages.AskWebsite();
            },
            cancellationToken).ConfigureAwait(false);

        try
        {
            await asked.WaitAsync(WebsitePatience, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    /// <summary>What <c>packages</c> answers: the game's packages, and what can be installed, from where.</summary>
    private JsonObject Catalog(bool answered)
    {
        PackagesViewModel packages = _editor.Packages;
        StoreViewModel store = packages.Store;

        var installed = new JsonArray();
        foreach (PackageRow row in packages.Installed)
        {
            var package = new JsonObject { ["id"] = row.Id, ["name"] = row.Name, ["version"] = row.Version };
            if (Newest([row.Newer, store.LatestOf(row.Id)]) is { } newer && Newer(newer, row.Version))
            {
                package["newer"] = newer;
            }

            if (row.Changed)
            {
                package["changed"] = true;
            }

            installed.Add(package);
        }

        // The registry's, then what the account owns that the registry has not, each at its newest either has.
        var has = packages.Installed.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
        var installable = new JsonArray();
        var listed = new HashSet<string>(StringComparer.Ordinal);
        foreach (PackageRow row in packages.Available)
        {
            StoreItem? owned = store.Assets.FirstOrDefault(asset => asset.Id == row.Id);
            installable.Add(new JsonObject
            {
                ["id"] = row.Id,
                ["name"] = row.Name,
                ["version"] = Newest([row.Version, owned?.LatestVersion]),
                ["from"] = row.Id.StartsWith(PackageList.EnginePrefix, StringComparison.Ordinal) ? "engine" : "registry",
            });
            listed.Add(row.Id);
        }

        foreach (StoreItem asset in store.Assets.Where(asset => asset is { ByEngine: false, LatestVersion: not null } && !listed.Contains(asset.Id) && !has.Contains(asset.Id)))
        {
            installable.Add(new JsonObject { ["id"] = asset.Id, ["name"] = asset.Name, ["version"] = asset.LatestVersion, ["from"] = "website" });
        }

        var answer = new JsonObject { ["installed"] = installed, ["installable"] = installable };
        if (store.Account.Token is null)
        {
            answer["note"] = "the editor is signed out of the website, so what the account owns is not listed";
        }
        else if (!answered)
        {
            answer["note"] = "the website did not answer in time, so what it has may be missing";
        }

        return answer;
    }

    /// <summary>Installs or changes the game's package, downloading the version from the website first where the registry has it not.</summary>
    private async Task<string> Installing(string id, string? version, CancellationToken cancellationToken)
    {
        string wanted = Id(id);
        await AskWebsite(cancellationToken).ConfigureAwait(false);
        (string chosen, bool download) = await _engine.Ask(
            _ =>
            {
                Unasked();
                return Chosen(wanted, version?.Trim());
            },
            cancellationToken).ConfigureAwait(false);

        if (download)
        {
            var got = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            await _engine.Ask(
                _ =>
                {
                    StoreViewModel store = _editor.Packages.Store;
                    if (store.Getting is { } getting)
                    {
                        throw new McpException($"the Package Manager is getting {getting} now: try again once it is done");
                    }

                    // Never adding to the account a package it needs that it does not own: that is the developer's to do.
                    store.Download(wanted, chosen, done => got.TrySetResult(done), acquires: false);
                    return true;
                },
                cancellationToken).ConfigureAwait(false);

            bool downloaded;
            try
            {
                downloaded = await got.Task.WaitAsync(DownloadPatience, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                throw new McpException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{wanted} {chosen} did not download within {DownloadPatience.TotalMinutes:0} minutes: the Package Manager goes on getting it, and install_package installs it once it is in the registry"));
            }

            if (!downloaded)
            {
                string why = await _engine.Ask(_ => _editor.Packages.Store.Note ?? $"{wanted} {chosen} was not downloaded", cancellationToken).ConfigureAwait(false);
                throw new McpException(why);
            }
        }

        return await _engine.Ask(_ => Install(wanted, chosen).ToJsonString(Written), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The version of <paramref name="id"/> to install, the one asked for or the newest, and whether it is the
    /// website's alone, downloaded first: only the engine's own, or what the account owns. Engine thread.
    /// </summary>
    private (string Version, bool Download) Chosen(string id, string? version)
    {
        PackagesViewModel packages = _editor.Packages;
        StoreViewModel store = packages.Store;
        PackageRow? has = packages.Installed.FirstOrDefault(row => row.Id == id);
        PackageRow? registered = packages.Available.FirstOrDefault(row => row.Id == id);
        StoreItem? owned = store.Assets.FirstOrDefault(asset => asset.Id == id);
        List<string> online = [.. store.VersionsOf(id), .. owned?.Versions ?? [], .. owned?.LatestVersion is { } latest ? [latest] : Array.Empty<string>()];

        string chosen = version is { Length: > 0 } asked ? asked
            : Newest([has?.Newer, registered?.Version, .. online]) ?? has?.Version
            ?? throw new McpException($"neither the registry nor the website has a package {id}: packages lists what can be installed");
        if (has is not null && chosen == has.Version)
        {
            throw new McpException($"the game has {id} {chosen} already");
        }

        if (packages.Registered(id, chosen))
        {
            return (chosen, false);
        }

        if (!online.Contains(chosen))
        {
            throw new McpException($"neither the registry nor the website has {id} {chosen}");
        }

        return has is null && owned is null && !id.StartsWith(PackageList.EnginePrefix, StringComparison.Ordinal)
            ? throw new McpException($"the developer's account does not own {id}: they get it in the Package Manager's Store")
            : (chosen, true);
    }

    /// <summary>
    /// Installs <paramref name="version"/> of the registry's package <paramref name="id"/>, or changes the game's to it,
    /// where every package it brings is signed by someone the editor trusts and made for this engine. Engine thread.
    /// </summary>
    private JsonObject Install(string id, string version)
    {
        PackagesViewModel packages = _editor.Packages;
        packages.Refresh();
        if (packages.Installed.Any(row => row.Id == id))
        {
            Trusted(packages, id, version);
            return packages.Update(id, version)
                ? Done(packages.Note)
                : throw new McpException(packages.Note ?? $"{id} was not changed to {version}");
        }

        foreach (RegisteredVersion brought in Said(() => packages.PlanInstall(id, version)))
        {
            Trusted(packages, brought.Manifest.Id, brought.Version);
            if (brought.Manifest.Engine is { } range && !(PackageVersion.Parse(EngineVersion.Current) is { } current && current.Satisfies(range)))
            {
                throw new McpException($"{brought.Manifest.Id} {brought.Version} is made for the engine {range}, and this editor is {EngineVersion.Current}: the developer installs it in the Package Manager, which shows that");
            }
        }

        return packages.Install(id, version)
            ? Done(packages.Note)
            : throw new McpException(packages.Note ?? $"{id} {version} was not installed");
    }

    /// <summary>Refuses a package's version that nobody the editor trusts signed: the developer sees that in the Package Manager, and agrees to it there.</summary>
    private static void Trusted(PackagesViewModel packages, string id, string version)
    {
        if (packages.TrustedSigner(id, version) is null)
        {
            throw new McpException($"{id} {version} is not signed by anyone the editor trusts: the developer installs it in the Package Manager, which shows that");
        }
    }

    /// <summary>What a package tool answers once it is done: what the Package Manager said, and that the scripts build again.</summary>
    private static JsonObject Done(string? said) => new()
    {
        ["done"] = said,
        ["note"] = "the game's scripts build again with its packages: editor_state says building until they have, then whether they built",
    };

    /// <summary>A package's id as given, which must be.</summary>
    private static string Id(string? id) =>
        id?.Trim() is { Length: > 0 } given ? given : throw new McpException("give the package's id, as packages lists it");

    /// <summary>What uses a package: a few of them, and how many more.</summary>
    private static string Uses(PackageUsers users)
    {
        List<string> all = [.. users.Files, .. users.Scripts, .. users.Crates, .. users.Packages.Select(package => $"the package {package}")];
        string named = string.Join(", ", all.Take(3));
        return all.Count > 3
            ? string.Create(CultureInfo.InvariantCulture, $"{named} and {all.Count - 3} more use it")
            : $"{named} {(all.Count == 1 ? "uses" : "use")} it";
    }

    /// <summary>The newest of <paramref name="versions"/>, those that are versions; null for none.</summary>
    private static string? Newest(IEnumerable<string?> versions) =>
        versions.OfType<string>()
            .Select(version => (Text: version, Parsed: PackageVersion.Parse(version)))
            .Where(version => version.Parsed is not null)
            .OrderByDescending(version => version.Parsed)
            .Select(version => version.Text)
            .FirstOrDefault();

    /// <summary>Whether <paramref name="version"/> comes after <paramref name="than"/>.</summary>
    private static bool Newer(string version, string than) =>
        PackageVersion.Parse(version) is { } at && PackageVersion.Parse(than) is { } other && at.CompareTo(other) > 0;
}
