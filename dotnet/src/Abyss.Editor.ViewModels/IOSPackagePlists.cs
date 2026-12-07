using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What a game's packages add to its iOS app, each from its own <c>ios</c> folder: keys of the app's
/// <c>Info.plist</c> (<c>ios/Info.plist</c>), the entitlements it is signed with
/// (<c>ios/Entitlements.plist</c>), and its privacy manifest (<c>ios/PrivacyInfo.xcprivacy</c>).
/// </summary>
/// <remarks>
/// Each is a plist whose dictionary is merged into the app's: a key it lacks is added, two
/// dictionaries are merged key by key, and two arrays are joined, an item both have kept once - so
/// the <c>SKAdNetworkItems</c> of two ad networks are both there. A key given two other values -
/// by two packages, or by a package and the engine - is a problem naming both. In a privacy manifest,
/// the APIs and the data collected are merged by their type, each with every reason or purpose given,
/// and a yes (tracking, linked to the player) wins over a no.
/// <para>
/// A value may name the game's own of the project's settings, <c>$(settings:ads.IOSAppId)</c>, as
/// <see cref="SettingsPlaceholders"/> says: filled before it is merged, so each game gives its own
/// app id to one package.
/// </para>
/// <para>
/// Where a package names a class of its Swift to be handed the app's delegate callbacks
/// (<c>"ios": { "delegate": "PushDelegate" }</c>), the app's scene is given the engine's own scene
/// delegate, <see cref="SceneDelegate"/>, which hands them on.
/// </para>
/// </remarks>
public static class IOSPackagePlists
{
    /// <summary>What a package adds to the app's <c>Info.plist</c>, in its <c>ios</c> folder.</summary>
    public const string InfoPlist = "Info.plist";

    /// <summary>What a package asks the app to be signed with, in its <c>ios</c> folder.</summary>
    public const string Entitlements = "Entitlements.plist";

    /// <summary>What a package adds to the app's privacy manifest, in its <c>ios</c> folder, named as the app's own is.</summary>
    public const string PrivacyManifest = "PrivacyInfo.xcprivacy";

    /// <summary>
    /// The scene delegate a game's build writes where a package names a delegate of its own
    /// (<c>dotnet/build/ios/AbyssDelegates.swift</c>), by its Objective-C name: the app's
    /// <c>Info.plist</c> names it in its scene configuration, as UIKit makes it as the scene connects.
    /// </summary>
    public const string SceneDelegate = "AbyssSceneDelegate";

    /// <summary>The arrays of a privacy manifest whose items are one each of a type, by the key naming it.</summary>
    private static readonly Dictionary<string, string> PrivacyTypes = new(StringComparer.Ordinal)
    {
        ["NSPrivacyAccessedAPITypes"] = "NSPrivacyAccessedAPIType",
        ["NSPrivacyCollectedDataTypes"] = "NSPrivacyCollectedDataType",
    };

    /// <summary>
    /// Adds to the app <paramref name="app"/> what <paramref name="packages"/> give of its
    /// <c>Info.plist</c> and its privacy manifest; neither is written again where no package gives
    /// any.
    /// </summary>
    /// <param name="app">The app's folder.</param>
    /// <param name="packages">The game's packages.</param>
    /// <param name="settings">The project's settings, which a value may name.</param>
    /// <returns>What stops the app being made: a plist that is not one, a key given two values, or settings named that have no value.</returns>
    public static IReadOnlyList<string> AddTo(string app, IReadOnlyList<InstalledPackage> packages, SettingsPlaceholders settings)
    {
        ArgumentException.ThrowIfNullOrEmpty(app);
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentNullException.ThrowIfNull(settings);
        List<string> problems = [];
        string? sceneDelegate = packages.Any(NamesADelegate) ? SceneDelegate : null;
        AddTo(Path.Combine(app, InfoPlist), Given(packages, InfoPlist, settings, problems), "Info.plist", privacy: false, problems, sceneDelegate);
        AddTo(Path.Combine(app, PrivacyManifest), Given(packages, PrivacyManifest, settings, problems), "privacy manifest", privacy: true, problems, sceneDelegate: null);
        return problems;
    }

    /// <summary>Whether a package's <c>package.json</c> names a delegate of its Swift, <c>"ios": { "delegate": "PushDelegate" }</c>, which the build checks.</summary>
    private static bool NamesADelegate(InstalledPackage package)
    {
        string manifest = Path.Combine(package.Folder, PackageManifest.FileName);
        try
        {
            using JsonDocument read = JsonDocument.Parse(File.ReadAllText(manifest));
            return read.RootElement.ValueKind == JsonValueKind.Object
                && read.RootElement.TryGetProperty("ios", out JsonElement ios) && ios.ValueKind == JsonValueKind.Object
                && ios.TryGetProperty("delegate", out JsonElement named) && named.ValueKind == JsonValueKind.String && named.GetString()!.Length > 0;
        }
        catch (Exception unread) when (unread is JsonException or IOException or UnauthorizedAccessException)
        {
            // The package was read as the game was built, which would have stopped over this.
            return false;
        }
    }

    /// <summary>
    /// Names <paramref name="name"/> the delegate of each scene configuration the app's
    /// <c>Info.plist</c> declares for its window's role, where one names none: UIKit makes it as the
    /// scene connects, and as a scene restored from a run before connects too.
    /// </summary>
    private static void NameSceneDelegate(XElement dict, string name)
    {
        if (ValueOf(dict, "UIApplicationSceneManifest") is not { Name.LocalName: "dict" } manifest
            || ValueOf(manifest, "UISceneConfigurations") is not { Name.LocalName: "dict" } configurations
            || ValueOf(configurations, "UIWindowSceneSessionRoleApplication") is not { Name.LocalName: "array" } window)
        {
            return;
        }

        foreach (XElement configuration in window.Elements("dict").Where(configuration => ValueOf(configuration, "UISceneDelegateClassName") is null))
        {
            configuration.Add(new XElement("key", "UISceneDelegateClassName"), new XElement("string", name));
        }
    }

    /// <summary>The entitlements <paramref name="packages"/> ask for, merged into one dictionary; empty where none asks for any.</summary>
    /// <param name="packages">The game's packages.</param>
    /// <param name="settings">The project's settings, which a value may name.</param>
    /// <param name="problems">Told of a plist that is not one, of an entitlement asked for with two values, and of settings named that have no value.</param>
    public static XElement EntitlementsOf(IReadOnlyList<InstalledPackage> packages, SettingsPlaceholders settings, List<string> problems)
    {
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(problems);
        var asked = new XElement("dict");
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string id, XElement given) in Given(packages, Entitlements, settings, problems))
        {
            foreach ((string key, _) in Pairs(given).Where(pair => IOSSigning.SignaturesOwn.Contains(pair.Key, StringComparer.Ordinal)).ToList())
            {
                problems.Add($"{id}'s entitlements give {key}, which the signature has of its own, from the profile: leave it out");
            }

            Merge(asked, given, id, string.Empty, owners, "entitlements", privacy: false, problems);
        }

        return asked;
    }

    /// <summary>A plist of the dictionary <paramref name="dict"/>, written as Xcode writes one.</summary>
    /// <remarks>codesign reads entitlements with AMFI's own XML parser, which takes an empty element only as <c>&lt;true/&gt;</c>.</remarks>
    public static string Write(XElement dict)
    {
        ArgumentNullException.ThrowIfNull(dict);
        var text = new StringBuilder();
        var settings = new XmlWriterSettings { Indent = true, IndentChars = "\t", NewLineChars = "\n", OmitXmlDeclaration = true };
        using (var writer = XmlWriter.Create(text, settings))
        {
            // The dictionary at the margin, its keys a tab in, as Xcode writes a plist.
            new XElement(dict).WriteTo(writer);
        }

        // No text in a plist holds " />" unescaped: XmlWriter writes > in text as &gt;.
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n"
            + "<plist version=\"1.0\">\n"
            + text.ToString().Replace(" />", "/>", StringComparison.Ordinal) + "\n"
            + "</plist>\n";
    }

    /// <summary>
    /// Merges <paramref name="from"/>, which <paramref name="by"/> gives, into
    /// <paramref name="into"/>, as the remarks say; <paramref name="owners"/> keeps who gave each key
    /// first, by its path, the engine's having none.
    /// </summary>
    internal static void Merge(XElement into, XElement from, string by, string at, Dictionary<string, string> owners, string what, bool privacy, List<string> problems)
    {
        foreach ((string key, XElement value) in Pairs(from))
        {
            string path = at + key;
            if (ValueOf(into, key) is not { } had)
            {
                into.Add(new XElement("key", key), new XElement(value));
                owners.TryAdd(path, by);
                continue;
            }

            if (had.Name == "dict" && value.Name == "dict")
            {
                Merge(had, value, by, path + "/", owners, what, privacy, problems);
            }
            else if (had.Name == "array" && value.Name == "array")
            {
                Join(had, value, by, path, owners, what, privacy, problems);
            }
            else if (privacy && IsBoolean(had) && IsBoolean(value))
            {
                // Tracking, or data linked to the player, by any of the app's code is the app's.
                if (value.Name == "true")
                {
                    had.ReplaceWith(new XElement("true"));
                }
            }
            else if (!XNode.DeepEquals(had, value))
            {
                string first = owners.TryGetValue(path, out string? owner) ? $"{owner}'s is" : "the engine writes";
                problems.Add($"{by}'s {what} gives {path} as {Said(value)}, where {first} {Said(had)}: one value is kept, so one of the two must change");
            }
        }
    }

    /// <summary>Joins the array <paramref name="from"/> into <paramref name="into"/>: an item both have kept once; in a privacy manifest, one of each type merged.</summary>
    private static void Join(XElement into, XElement from, string by, string path, Dictionary<string, string> owners, string what, bool privacy, List<string> problems)
    {
        string? typedBy = privacy && PrivacyTypes.TryGetValue(path, out string? typeKey) ? typeKey : null;
        foreach (XElement item in from.Elements())
        {
            if (typedBy is not null && item.Name == "dict" && ValueOf(item, typedBy)?.Value is { } type
                && into.Elements("dict").FirstOrDefault(each => ValueOf(each, typedBy)?.Value == type) is { } same)
            {
                Merge(same, item, by, $"{path}/{type}/", owners, what, privacy, problems);
            }
            else if (!into.Elements().Any(each => XNode.DeepEquals(each, item)))
            {
                into.Add(new XElement(item));
            }
        }
    }

    /// <summary>
    /// Merges what <paramref name="given"/> gives into the plist <paramref name="file"/>, its scenes
    /// given <paramref name="sceneDelegate"/> where that is not null; written again only where there
    /// is any of that, and no problems.
    /// </summary>
    private static void AddTo(string file, IReadOnlyList<(string Id, XElement Dict)> given, string what, bool privacy, List<string> problems, string? sceneDelegate)
    {
        if (given.Count == 0 && sceneDelegate is null)
        {
            return;
        }

        XElement dict = Read(File.ReadAllText(file)) ?? throw new IOException($"the app's {what} is not a plist's dictionary: {file}");
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string id, XElement from) in given)
        {
            Merge(dict, from, id, string.Empty, owners, what, privacy, problems);
        }

        if (sceneDelegate is not null)
        {
            NameSceneDelegate(dict, sceneDelegate);
        }

        // Not written once anything stops the app being made, such as settings named with no value.
        if (problems.Count == 0)
        {
            File.WriteAllText(file, Write(dict), new UTF8Encoding(false));
        }
    }

    /// <summary>
    /// Each package's plist <paramref name="name"/> in its <c>ios</c> folder, by its id, in the order
    /// the packages come, the settings its values name filled; one that is no plist's dictionary is a
    /// problem.
    /// </summary>
    private static List<(string Id, XElement Dict)> Given(IReadOnlyList<InstalledPackage> packages, string name, SettingsPlaceholders settings, List<string> problems)
    {
        List<(string, XElement)> given = [];
        foreach (InstalledPackage package in packages)
        {
            string file = Path.Combine(package.Folder, PackagePath.IOS, name);
            if (!File.Exists(file))
            {
                continue;
            }

            XElement? dict;
            try
            {
                dict = Read(File.ReadAllText(file));
            }
            catch (XmlException unread)
            {
                problems.Add($"{package.Manifest.Id}'s ios/{name} could not be read: {unread.Message}");
                continue;
            }

            if (dict is null || Pairs(dict).Count() * 2 != dict.Elements().Count())
            {
                problems.Add($"{package.Manifest.Id}'s ios/{name} is not a plist of one dictionary, each key followed by its value");
                continue;
            }

            // A value's text alone: a key is a name, not the game's.
            foreach (XElement value in dict.DescendantsAndSelf().Where(element => element.Name == "string" || element.Name == "integer" || element.Name == "real"))
            {
                if (value.Value.Contains(SettingsPlaceholders.Opening, StringComparison.Ordinal))
                {
                    value.Value = settings.Fill(value.Value, $"{package.Manifest.Id}'s ios/{name}", problems);
                }
            }

            given.Add((package.Manifest.Id, dict));
        }

        return given;
    }

    /// <summary>The dictionary a plist holds; null where it holds none.</summary>
    /// <exception cref="XmlException">It is not XML.</exception>
    private static XElement? Read(string plist)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, IgnoreWhitespace = true };
        using var reader = XmlReader.Create(new StringReader(plist), settings);
        return XDocument.Load(reader).Root is { Name.LocalName: "plist" } root ? root.Element("dict") : null;
    }

    /// <summary>A dictionary's keys, each with the value after it.</summary>
    private static IEnumerable<(string Key, XElement Value)> Pairs(XElement dict)
    {
        foreach (XElement key in dict.Elements("key"))
        {
            if (key.ElementsAfterSelf().FirstOrDefault() is { } value && value.Name != "key")
            {
                yield return (key.Value, value);
            }
        }
    }

    private static XElement? ValueOf(XElement dict, string key) =>
        dict.Elements("key").FirstOrDefault(each => each.Value == key)?.ElementsAfterSelf().FirstOrDefault();

    private static bool IsBoolean(XElement value) => value.Name == "true" || value.Name == "false";

    private static string Said(XElement value)
    {
        string said = value.ToString(SaveOptions.DisableFormatting).Replace(" />", "/>", StringComparison.Ordinal);
        return said.Length > 120 ? said[..117] + "..." : said;
    }
}
