using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Offers the engine's SDK to every game on the machine: each editor build's packages
/// (<c>sdk/AbyssEngine.Sdk.&lt;version&gt;.nupkg</c> and the native library's
/// <c>sdk/AbyssEngine.Sdk.Native.&lt;runtime&gt;.&lt;version&gt;.nupkg</c>) go into one folder of the
/// person's that NuGet knows, so a game names <c>&lt;Project Sdk="AbyssEngine.Sdk/0.1.0"&gt;</c> with
/// no <c>nuget.config</c> and builds offline.
/// </summary>
/// <remarks>
/// <para>
/// All editors share one folder, <see cref="Folder"/>, and each version's package stays as others
/// arrive, so a game builds with the version it was made with in any editor, as long as that version
/// has run on this machine.
/// </para>
/// <para>
/// It is registered once as a source named <see cref="Source"/> in the person's NuGet settings, which
/// <c>dotnet</c> and code editors read. A source of that name pointing elsewhere is repointed, and a
/// disabled one stays disabled. Missing settings are written as <c>dotnet</c> would, with nuget.org,
/// which a file naming no source would drop.
/// </para>
/// <para>
/// A package that changed at a version already offered (the engine's own builds between releases)
/// replaces the old one, and NuGet's cached copy of that version is removed, as packing does, so the
/// next game build reads it.
/// </para>
/// </remarks>
public static partial class SdkFeed
{
    /// <summary>What NuGet calls the feed among the person's sources.</summary>
    public const string Source = "AbyssEngine";

    /// <summary>The folder every editor offers its SDK in: <c>%LOCALAPPDATA%\AbyssEngine\Sdk</c>, <c>~/.local/share/AbyssEngine/Sdk</c>.</summary>
    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AbyssEngine", "Sdk");

    /// <summary>The person's own NuGet settings: <c>%APPDATA%\NuGet\NuGet.Config</c>, <c>~/.nuget/NuGet/NuGet.Config</c>.</summary>
    public static string UserSettings { get; } = OperatingSystem.IsWindows()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NuGet", "NuGet.Config")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "NuGet", "NuGet.Config");

    /// <summary>Where NuGet keeps each package it was given, by its id and version: <c>NUGET_PACKAGES</c>, or <c>~/.nuget/packages</c>.</summary>
    public static string Packages { get; } = Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } named
        ? named
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");

    /// <summary>
    /// Offers the SDK packages in <paramref name="from"/> - the editor's own - to every game: each
    /// copied into <paramref name="feed"/> where it is not there as it is, NuGet's copy of that version
    /// in <paramref name="packages"/> let go of, and the feed named in <paramref name="settings"/>.
    /// Nothing at all where the editor carries none.
    /// </summary>
    /// <returns>What was done, a line each for the log; empty where everything was as it is.</returns>
    /// <exception cref="IOException">A package or the settings could not be written.</exception>
    public static IReadOnlyList<string> Offer(string from, string feed, string settings, string packages)
    {
        ArgumentException.ThrowIfNullOrEmpty(from);
        ArgumentException.ThrowIfNullOrEmpty(feed);
        ArgumentException.ThrowIfNullOrEmpty(settings);
        ArgumentException.ThrowIfNullOrEmpty(packages);

        string[] offered = Directory.Exists(from) ? Directory.GetFiles(from, "AbyssEngine.Sdk.*.nupkg") : [];
        if (offered.Length == 0)
        {
            return [];
        }

        List<string> said = [];
        Directory.CreateDirectory(feed);
        foreach (string package in offered.Order(StringComparer.Ordinal))
        {
            var source = new FileInfo(package);
            var kept = new FileInfo(Path.Combine(feed, source.Name));
            if (kept.Exists && kept.Length == source.Length && kept.LastWriteTimeUtc == source.LastWriteTimeUtc)
            {
                continue;
            }

            File.Copy(source.FullName, kept.FullName, overwrite: true);
            File.SetLastWriteTimeUtc(kept.FullName, source.LastWriteTimeUtc);
            said.Add($"the engine's SDK {source.Name} offered to every game, in {feed}");

            // The version NuGet kept of it, let go of so the next game built reads this one.
            if (PackageOf(source.Name) is { } named)
            {
                string cached = Path.Combine(packages, named.Id.ToLowerInvariant(), named.Version.ToLowerInvariant());
                if (Directory.Exists(cached))
                {
                    Directory.Delete(cached, recursive: true);
                }
            }
        }

        if (Named(settings, Path.GetFullPath(feed)) is { } told)
        {
            said.Add(told);
        }

        return said;
    }

    /// <summary>
    /// The package and version an SDK package's file is of: <c>AbyssEngine.Sdk.0.1.0.nupkg</c> is
    /// <c>AbyssEngine.Sdk</c> at <c>0.1.0</c>, and
    /// <c>AbyssEngine.Sdk.Native.win-x64.0.1.0.nupkg</c> the engine's library for <c>win-x64</c> at
    /// it; null for any other.
    /// </summary>
    public static (string Id, string Version)? PackageOf(string file) =>
        Package().Match(Path.GetFileName(file)) is { Success: true } found ? (found.Groups[1].Value, found.Groups[2].Value) : null;

    /// <summary>The feed named among the sources of the settings, as <see cref="Source"/>; what was done, or null where it was named so already.</summary>
    private static string? Named(string settings, string feed)
    {
        XDocument document = File.Exists(settings)
            ? XDocument.Load(settings)
            : new XDocument(new XElement("configuration", new XElement("packageSources",
                new XElement("add", new XAttribute("key", "nuget.org"), new XAttribute("value", "https://api.nuget.org/v3/index.json"), new XAttribute("protocolVersion", "3")))));

        XElement root = document.Root ?? throw new IOException($"{settings} has no settings in it");
        XElement sources = root.Element("packageSources") ?? new XElement("packageSources");
        if (sources.Parent is null)
        {
            root.Add(sources);
        }

        XElement? named = sources.Elements("add").FirstOrDefault(add => (string?)add.Attribute("key") == Source);
        if (named is not null && string.Equals(Path.TrimEndingDirectorySeparator((string?)named.Attribute("value") ?? string.Empty), feed, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (named is null)
        {
            sources.Add(new XElement("add", new XAttribute("key", Source), new XAttribute("value", feed)));
        }
        else
        {
            named.SetAttributeValue("value", feed);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
        document.Save(settings);
        return $"NuGet told of the engine's SDKs in {feed}, as the source {Source}, in {settings}";
    }

    [GeneratedRegex(@"^(AbyssEngine\.Sdk(?:\.Native\.[0-9A-Za-z\-]+)?)\.(\d+\.\d+\.\d+(?:[-+][0-9A-Za-z.\-]+)?)\.nupkg$", RegexOptions.IgnoreCase)]
    private static partial Regex Package();
}
