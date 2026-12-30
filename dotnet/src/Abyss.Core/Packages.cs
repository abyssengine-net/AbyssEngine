using System.Globalization;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// How a path names a file of a package's: its id, <c>://</c>, and its path under the package's own
/// <c>assets</c> - <c>acme.physics://models/rock.glb</c> - or, for a shader, under its own
/// <c>shaders</c>. A path with no id is the game's own.
/// </summary>
public static class PackagePath
{
    /// <summary>What comes between a package's id and the path in it.</summary>
    public const string Separator = "://";

    /// <summary>
    /// Whether <paramref name="id"/> is a package's id: two or more words joined by dots - a
    /// publisher's, then the package's own, <c>acme.physics</c> - each of lowercase letters, digits
    /// and <c>-</c>, starting with a letter. The engine refuses any other.
    /// </summary>
    public static bool IsId(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return false;
        }

        string[] words = id.Split('.');
        return words.Length >= 2 && words.All(word =>
            word.Length > 0
            && char.IsAsciiLetterLower(word[0])
            && word.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-'));
    }

    /// <summary>The package a path names a file of, and the path in it; a null package for one of the game's own.</summary>
    public static (string? Package, string Inside) Split(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        int at = path.IndexOf(Separator, StringComparison.Ordinal);
        return at < 0 ? (null, path) : (path[..at], path[(at + Separator.Length)..]);
    }

    /// <summary>The path <paramref name="rest"/> in the package <paramref name="package"/>, or the game's own for none.</summary>
    public static string Join(string? package, string rest)
    {
        ArgumentNullException.ThrowIfNull(rest);
        return package is null ? rest : $"{package}{Separator}{rest}";
    }

    /// <summary>
    /// What a shader is named by beside the assets, from its path in its <c>shaders</c> folder:
    /// <c>shaders/glow.wesl</c> for the game's <c>glow.wesl</c>, <c>acme.physics://shaders/noise.wesl</c>
    /// for a package's <c>acme.physics://noise.wesl</c> - as a material file and a pack name it.
    /// </summary>
    public static string ShaderNamed(string shader)
    {
        (string? package, string inside) = Split(shader);
        return Join(package, $"{Shaders}/{inside}");
    }

    /// <summary>The path in its <c>shaders</c> folder of the shader <paramref name="name"/> names beside the assets - the other way from <see cref="ShaderNamed"/> - or null where it names no file of a <c>shaders</c> folder.</summary>
    public static string? ShaderIn(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        (string? package, string inside) = Split(name);
        return inside.StartsWith($"{Shaders}/", StringComparison.Ordinal) ? Join(package, inside[(Shaders.Length + 1)..]) : null;
    }

    /// <summary>The folder beside the assets a game's shaders are in, and a package's.</summary>
    private const string Shaders = "shaders";

    /// <summary>
    /// The folders of a package that it carries whole, into a game's copy too: its Rust a crate in
    /// <see cref="Rust"/>, as source, its native libraries built for each platform in <see cref="Native"/>,
    /// its scripts for a web game's page in <see cref="Web"/>, its Java for Android in <see cref="Android"/>,
    /// and its Swift for iOS in <see cref="IOS"/>. Its <see cref="Docs"/> are carried by its archive alone.
    /// </summary>
    public static readonly IReadOnlyList<string> Folders = ["assets", "shaders", "scripts", Rust, Native, Web, Android, IOS];

    /// <summary>
    /// The folder of the pictures a package's README shows, by paths relative to it (<c>docs/overview.png</c>):
    /// its archive carries it, and the Package Manager and the website show it, but a game's copy of the
    /// package leaves it out, as nothing in a game uses it.
    /// </summary>
    public const string Docs = "docs";

    /// <summary>Whether <paramref name="path"/>, a path in a package with forward slashes, is in its <see cref="Docs"/>.</summary>
    public static bool IsDocs(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.StartsWith(Docs + "/", StringComparison.Ordinal);
    }

    /// <summary>
    /// The folder of a package's iOS code - its Swift in <c>swift/</c> - which a build for iOS
    /// compiles as one Swift module and links into the app, with the system frameworks its manifest
    /// names.
    /// </summary>
    public const string IOS = "ios";

    /// <summary>
    /// The folder of a package's Android code - its Java in <c>java/</c>, an <c>AndroidManifest.xml</c>
    /// merged into the app's, resources in <c>res/</c> and libraries in <c>libs/</c> - which a build
    /// for Android makes a module of the app of, with the Maven libraries its manifest names.
    /// </summary>
    public const string Android = "android";

    /// <summary>
    /// The folder of a package's scripts for a web game's page, which its <c>[JSImport]</c> methods
    /// call: a web build puts them in packages/&lt;id&gt; beside the page, apart from the game's own.
    /// </summary>
    public const string Web = "web";

    /// <summary>The folder of a package's Rust, a crate, which the game's build links into the game's library.</summary>
    public const string Rust = "rust";

    /// <summary>
    /// The folder of a package's native libraries, a folder each by the runtime they are built for -
    /// <c>native/win-x64/box2d.dll</c>, <c>native/linux-x64/libbox2d.so</c> - which the game's build
    /// puts beside the game for the machine's own, and its C# calls by name; with the licenses of
    /// what they are built from, anywhere in it, which a built game's notices carry.
    /// </summary>
    public const string Native = "native";

    /// <summary>Whether a path is one a package keeps a file at: its manifest or a note at its top, or inside one of its folders or its docs, with nothing that leaves it.</summary>
    internal static bool IsCarried(string path)
    {
        string[] parts = path.Split('/');
        if (parts.Any(part => part.Length == 0 || part is "." or ".." || part.StartsWith('.')) || path.Contains('\\', StringComparison.Ordinal) || Path.IsPathRooted(path))
        {
            return false;
        }

        return parts.Length == 1
            ? parts[0] == PackageManifest.FileName || new[] { "README", "CHANGELOG", "LICENSE", "LICENCE" }.Any(note => parts[0].StartsWith(note, StringComparison.OrdinalIgnoreCase))
            : parts[0] == Docs || Folders.Contains(parts[0], StringComparer.Ordinal);
    }
}

/// <summary>Who made a package.</summary>
/// <param name="Name">Their name, as a package's page shows it.</param>
/// <param name="Url">Their site, if they gave one.</param>
/// <param name="Email">Where to write to them, if they gave one.</param>
public sealed record PackageAuthor(string Name, string? Url = null, string? Email = null);

/// <summary>
/// What a package says about itself in the <c>package.json</c> at the top of its folder: its id and
/// version, author and license, the engine it targets and the packages it depends on.
/// </summary>
/// <remarks>
/// Since <c>package.json</c> is a common file name, a package's says <c>"abyssPackage": 1</c>, as every
/// engine file declares what it is, and a file without it is not taken for a package. A dependency's
/// range (<c>^1.2.0</c>, <c>~1.2.0</c> or <c>1.2.0</c>) is read as <see cref="PackageVersion.Satisfies"/>
/// reads one, and installing a package installs the newest registry version that satisfies it;
/// <see cref="Engine"/> is kept as written.
/// </remarks>
public sealed class PackageManifest
{
    /// <summary>The version of the file this build writes and reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The file's name, at the top of a package's folder.</summary>
    public const string FileName = "package.json";

    /// <summary>The characters the store takes a <see cref="Description"/> of at most, on one line.</summary>
    public const int DescriptionMaxLength = 200;

    /// <summary>The package's id, which names its folder and its files' paths; see <see cref="PackagePath.IsId"/>.</summary>
    public required string Id { get; init; }

    /// <summary>What a person reads it as; its id where it gives none.</summary>
    public required string DisplayName { get; init; }

    /// <summary>
    /// The namespace its C# is in, which its project builds it in and its types are held to: what it
    /// says, or what its id spells where it says nothing; see <see cref="NamespaceOf"/>.
    /// </summary>
    public string Namespace
    {
        get => _namespace ?? NamespaceOf(Id);
        init => _namespace = value;
    }

    private readonly string? _namespace;

    /// <summary>Its version, as <c>major.minor.patch</c>, with a pre-release after <c>-</c> if it is one.</summary>
    public required string Version { get; init; }

    /// <summary>
    /// One plain line on what it is: what lists, the store's cards and its search show, which take
    /// <see cref="DescriptionMaxLength"/> characters at most. Its README.md says the rest.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>Who made it.</summary>
    public PackageAuthor? Author { get; init; }

    /// <summary>Whose it is: <c>© 2026 Acme Games</c>.</summary>
    public string? Copyright { get; init; }

    /// <summary>What may be done with it: an SPDX name - <c>MIT</c>, <c>Apache-2.0</c> - or <c>Proprietary</c>.</summary>
    public string? License { get; init; }

    /// <summary>The engine versions it is made for, as a range: <c>^0.1</c>.</summary>
    public string? Engine { get; init; }

    /// <summary>The other packages it needs, each by its id and the range of its versions that will do.</summary>
    public IReadOnlyDictionary<string, string> Dependencies { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// The NuGet packages its code uses, each by its id and the one version it is built with, which
    /// its project references: <c>"nuget": { "Newtonsoft.Json": "13.0.3" }</c>; see <see cref="IsNuGetVersion"/>.
    /// </summary>
    public IReadOnlyDictionary<string, string> NuGet { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// What the libraries in its native folder (<see cref="PackagePath.Native"/>) are built from,
    /// each as the notices beside a built game name it: <c>"native": [{ "name": "Box2D", "version":
    /// "3.1.1", "license": "MIT", "url": "https://box2d.org", "licenseFile": "native/LICENSE-Box2D.txt" }]</c>.
    /// </summary>
    public IReadOnlyList<PackageNativeSource> Native { get; init; } = [];

    /// <summary>
    /// The store's category it is listed in, by its id: <c>tools/physics</c>, <c>3d/props</c>, <c>2d/fonts</c>.
    /// The store keeps the list, and refuses a package naming one not in it.
    /// </summary>
    public string? Category { get; init; }

    /// <summary>Words it is found by.</summary>
    public IReadOnlyList<string> Keywords { get; init; } = [];

    /// <summary>
    /// The platforms it is built into games for, each as <see cref="PlatformNames"/> names it - a store's
    /// package for its platform alone, <c>["android"]</c> - and empty for every platform.
    /// </summary>
    public IReadOnlyList<string> Platforms { get; init; } = [];

    /// <summary>
    /// What it is one of, of which a build takes one alone - <c>purchases-store</c>, as each store's
    /// package is - or null where any number of its kind go together.
    /// </summary>
    public string? Exclusive { get; init; }

    /// <summary>The names <see cref="Platforms"/> takes: <c>windows</c>, <c>linux</c>, <c>macos</c>, <c>web</c>, <c>android</c>, <c>ios</c>.</summary>
    public static IReadOnlyList<string> PlatformNames { get; } = ["windows", "linux", "macos", "web", "android", "ios"];

    /// <summary>Whether it is built into a game for <paramref name="platform"/>, one of <see cref="PlatformNames"/>.</summary>
    public bool IsFor(string platform) => Platforms.Count == 0 || Platforms.Contains(platform, StringComparer.Ordinal);


    /// <summary>Where it is documented.</summary>
    public string? Documentation { get; init; }

    /// <summary>The manifest of the package in <paramref name="folder"/>.</summary>
    /// <exception cref="FormatException">There is no manifest, or it is not one this build reads, saying why.</exception>
    /// <exception cref="IOException">The file is there and cannot be read.</exception>
    public static PackageManifest Read(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);

        string file = Path.Combine(folder, FileName);
        if (!File.Exists(file))
        {
            throw new FormatException($"it has no {FileName}");
        }

        return Parse(File.ReadAllText(file));
    }

    /// <summary>A manifest from its text.</summary>
    /// <exception cref="FormatException">It is not a manifest this build reads, saying why.</exception>
    public static PackageManifest Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssPackage", out JsonElement marker)
                || marker.ValueKind != JsonValueKind.Number)
            {
                throw new FormatException("it does not say it is a package's (\"abyssPackage\")");
            }

            if (!marker.TryGetInt32(out int number) || number != CurrentVersion)
            {
                throw new FormatException($"it is version {marker.GetRawText()}, and this build reads version {CurrentVersion} alone");
            }

            string id = JsonFiles.StringOrNull(root, "id") ?? throw new FormatException("it gives no \"id\"");
            if (!PackagePath.IsId(id))
            {
                throw new FormatException($"\"{id}\" is no package's id: two or more words of lowercase letters, digits and - joined by dots, such as acme.physics");
            }

            string version = JsonFiles.StringOrNull(root, "version") ?? throw new FormatException("it gives no \"version\"");
            if (!IsVersion(version))
            {
                throw new FormatException($"\"{version}\" is no version: major.minor.patch, such as 1.2.0");
            }

            var dependencies = new Dictionary<string, string>(StringComparer.Ordinal);
            if (root.TryGetProperty("dependencies", out JsonElement needs))
            {
                if (needs.ValueKind != JsonValueKind.Object)
                {
                    throw new FormatException("its \"dependencies\" are not each a package's id and the versions that will do");
                }

                foreach (JsonProperty need in needs.EnumerateObject())
                {
                    if (!PackagePath.IsId(need.Name) || need.Value.ValueKind != JsonValueKind.String)
                    {
                        throw new FormatException($"its dependency \"{need.Name}\" is not a package's id and the versions that will do");
                    }

                    if (!PackageVersion.IsRange(need.Value.GetString()))
                    {
                        throw new FormatException($"its dependency \"{need.Name}\" asks for {need.Value.GetRawText()}, which is no range of versions: ^1.2.0, ~1.2.0 or 1.2.0");
                    }

                    dependencies[need.Name] = need.Value.GetString()!;
                }
            }

            var nuget = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (root.TryGetProperty("nuget", out JsonElement used) && used.ValueKind != JsonValueKind.Null)
            {
                if (used.ValueKind != JsonValueKind.Object)
                {
                    throw new FormatException("its \"nuget\" is not each NuGet package's id and its version: \"Newtonsoft.Json\": \"13.0.3\"");
                }

                foreach (JsonProperty reference in used.EnumerateObject())
                {
                    if (!IsNuGetId(reference.Name))
                    {
                        throw new FormatException($"its NuGet package '{reference.Name}' is no NuGet package's id: letters, digits, dots, hyphens and underscores");
                    }

                    if (reference.Value.ValueKind != JsonValueKind.String || !IsNuGetVersion(reference.Value.GetString()!))
                    {
                        throw new FormatException($"its NuGet package {reference.Name} asks for {reference.Value.GetRawText()}, which is no exact version: a range or a floating one builds as the feed has it that day, so give one, 13.0.3");
                    }

                    nuget[reference.Name] = reference.Value.GetString()!;
                }
            }

            List<PackageNativeSource> native = [];
            if (root.TryGetProperty("native", out JsonElement sources) && sources.ValueKind != JsonValueKind.Null)
            {
                if (sources.ValueKind != JsonValueKind.Array)
                {
                    throw new FormatException("its \"native\" is not a list of what its native libraries are built from");
                }

                foreach (JsonElement source in sources.EnumerateArray())
                {
                    native.Add(NativeSourceOf(source));
                }
            }

            string space = NamespaceOf(id);
            if (root.TryGetProperty("namespace", out JsonElement named) && named.ValueKind != JsonValueKind.Null)
            {
                if (named.ValueKind != JsonValueKind.String || !IsNamespace(named.GetString()!))
                {
                    throw new FormatException($"its \"namespace\" is no C# namespace: {named.GetRawText()}");
                }

                space = named.GetString()!;
            }

            List<string> keywords = [];
            if (root.TryGetProperty("keywords", out JsonElement words) && words.ValueKind == JsonValueKind.Array)
            {
                keywords.AddRange(words.EnumerateArray().Where(word => word.ValueKind == JsonValueKind.String).Select(word => word.GetString()!));
            }

            List<string> platforms = [];
            if (root.TryGetProperty("platforms", out JsonElement built) && built.ValueKind != JsonValueKind.Null)
            {
                if (built.ValueKind != JsonValueKind.Array)
                {
                    throw new FormatException($"its \"platforms\" is not a list of the platforms it is for: {string.Join(", ", PlatformNames)}");
                }

                foreach (JsonElement platform in built.EnumerateArray())
                {
                    string? name = platform.ValueKind == JsonValueKind.String ? platform.GetString() : null;
                    if (name is null || !PlatformNames.Contains(name, StringComparer.Ordinal))
                    {
                        throw new FormatException($"its platform {platform.GetRawText()} is none a game is built for: {string.Join(", ", PlatformNames)}");
                    }

                    if (!platforms.Contains(name))
                    {
                        platforms.Add(name);
                    }
                }
            }

            string? exclusive = JsonFiles.StringOrNull(root, "exclusive");
            if (exclusive is not null && !IsExclusive(exclusive))
            {
                throw new FormatException($"its \"exclusive\" \"{exclusive}\" is not lowercase letters, digits and hyphens, starting with a letter, such as purchases-store");
            }

            return new PackageManifest
            {
                Id = id,
                DisplayName = JsonFiles.StringOrNull(root, "displayName") is { Length: > 0 } shown ? shown : id,
                Namespace = space,
                Version = version,
                Description = JsonFiles.StringOrNull(root, "description"),
                Author = AuthorOf(root),
                Copyright = JsonFiles.StringOrNull(root, "copyright"),
                License = JsonFiles.StringOrNull(root, "license"),
                Engine = JsonFiles.StringOrNull(root, "engine"),
                Dependencies = dependencies,
                NuGet = nuget,
                Native = native,
                Category = JsonFiles.StringOrNull(root, "category"),
                Keywords = keywords,
                Documentation = JsonFiles.StringOrNull(root, "documentation"),
                Platforms = platforms,
                Exclusive = exclusive,
            };
        }
        catch (JsonException error)
        {
            throw new FormatException($"it cannot be read: {error.Message}", error);
        }
    }

    /// <summary>Whether <paramref name="label"/> can be an <see cref="Exclusive"/>: a lowercase letter, then lowercase letters, digits and hyphens.</summary>
    public static bool IsExclusive(string? label) =>
        label is { Length: > 0 } && label[0] is >= 'a' and <= 'z' && label.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

    /// <summary>
    /// Whether <paramref name="version"/> is one the registry takes: three numbers,
    /// <c>major.minor.patch</c>, and a pre-release after <c>-</c> if it has one, its words letters,
    /// digits and hyphens; no number with a leading zero, no build after <c>+</c>, 64 characters at most.
    /// </summary>
    public static bool IsVersion(string? version)
    {
        // The registry's own limit and form (the backend's SemanticVersion.MaxLength and TryParse): it
        // keys versions by their text, in URLs, where a build's + has no place.
        if (string.IsNullOrEmpty(version) || version.Length > 64)
        {
            return false;
        }

        string[] parts = version.Split('-', 2);
        if (parts.Length == 2 && (parts[1].Length == 0 || !parts[1].Split('.').All(IsPreReleaseWord)))
        {
            return false;
        }

        string[] numbers = parts[0].Split('.');
        return numbers.Length == 3 && numbers.All(number => IsVersionNumber(number) && int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out _));
    }

    /// <summary>Whether <paramref name="word"/> is one of a pre-release's: letters, digits and hyphens, a number with no leading zero.</summary>
    private static bool IsPreReleaseWord(string word) =>
        word.Length > 0
        && word.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
        && (!word.All(char.IsAsciiDigit) || IsVersionNumber(word));

    /// <summary>Whether <paramref name="text"/> is a number as a version writes one: digits, with no leading zero.</summary>
    private static bool IsVersionNumber(string text) =>
        text.Length > 0 && text.All(char.IsAsciiDigit) && (text.Length == 1 || text[0] != '0');

    /// <summary>
    /// Whether <paramref name="id"/> is a NuGet package's id: letters, digits, underscores, dots and
    /// hyphens, a letter, a digit or an underscore first, a hundred at most.
    /// </summary>
    public static bool IsNuGetId(string? id) =>
        id is { Length: > 0 and <= 100 }
        && (char.IsLetterOrDigit(id[0]) || id[0] == '_')
        && id.All(c => char.IsLetterOrDigit(c) || c is '_' or '.' or '-');

    /// <summary>
    /// Whether <paramref name="version"/> is one exact version as NuGet writes it: two to four numbers,
    /// then a pre-release after <c>-</c> and build metadata after <c>+</c>, if any - <c>13.0.3</c>,
    /// <c>2.0.0-beta.1</c> - and no range, <c>[1.0,2.0)</c>, nor a floating one, <c>13.*</c>.
    /// </summary>
    public static bool IsNuGetVersion(string? version)
    {
        if (string.IsNullOrEmpty(version))
        {
            return false;
        }

        static bool Label(string label) => label.Split('.').All(word => word.Length > 0 && word.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'));

        string[] built = version.Split('+', 2);
        if (built.Length == 2 && !Label(built[1]))
        {
            return false;
        }

        string[] parts = built[0].Split('-', 2);
        if (parts.Length == 2 && !Label(parts[1]))
        {
            return false;
        }

        string[] numbers = parts[0].Split('.');
        return numbers.Length is >= 2 and <= 4 && numbers.All(number => number.Length > 0 && number.All(char.IsAsciiDigit));
    }

    /// <summary>
    /// The namespace a package's id spells, where its manifest names none: each word's parts between
    /// hyphens capitalized and joined, <c>acme.fx-pack</c> is <c>Acme.FxPack</c>. As the project the
    /// engine writes for a package spells it (<c>dotnet/build/AbyssWritePackageProjects.cs</c>).
    /// </summary>
    /// <param name="id">A package's id; see <see cref="PackagePath.IsId"/>.</param>
    public static string NamespaceOf(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return string.Join('.', id.Split('.').Select(word => string.Concat(word.Split('-')
            .Where(part => part.Length > 0)
            .Select(part => char.ToUpperInvariant(part[0]) + part[1..]))));
    }

    /// <summary>Whether a name is a C# namespace: dotted identifiers, each a letter or an underscore first.</summary>
    public static bool IsNamespace(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Split('.').All(part =>
            part.Length > 0
            && (char.IsLetter(part[0]) || part[0] == '_')
            && part.All(c => char.IsLetterOrDigit(c) || c == '_'));
    }


    /// <summary>One entry of <c>"native"</c>: its name, version and license, each given; where it comes from and its license's file, if said.</summary>
    private static PackageNativeSource NativeSourceOf(JsonElement source)
    {
        if (source.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException($"its \"native\" lists {source.GetRawText()}, which is not what a native library is built from: a name, a version and a license");
        }

        string name = JsonFiles.StringOrNull(source, "name") is { Length: > 0 } given ? given : throw new FormatException("one of its \"native\" gives no \"name\"");
        string version = JsonFiles.StringOrNull(source, "version") is { Length: > 0 } built ? built : throw new FormatException($"its native {name} gives no \"version\"");
        string license = JsonFiles.StringOrNull(source, "license") is { Length: > 0 } under ? under : throw new FormatException($"its native {name} gives no \"license\"");

        string? file = JsonFiles.StringOrNull(source, "licenseFile");
        if (file is not null && !(file.StartsWith(PackagePath.Native + "/", StringComparison.Ordinal) && PackagePath.IsCarried(file)))
        {
            throw new FormatException($"its native {name}'s \"licenseFile\", \"{file}\", is not a file in its {PackagePath.Native} folder: native/LICENSE-{name}.txt");
        }

        return new PackageNativeSource(name, version, license, JsonFiles.StringOrNull(source, "url"), file);
    }

    private static PackageAuthor? AuthorOf(JsonElement root)
    {
        if (!root.TryGetProperty("author", out JsonElement author))
        {
            return null;
        }

        return author.ValueKind switch
        {
            JsonValueKind.String when author.GetString() is { Length: > 0 } name => new PackageAuthor(name),
            JsonValueKind.Object when JsonFiles.StringOrNull(author, "name") is { Length: > 0 } name => new PackageAuthor(name, JsonFiles.StringOrNull(author, "url"), JsonFiles.StringOrNull(author, "email")),
            _ => null,
        };
    }
}

/// <summary>What a package's native libraries are built from, as the notices beside a built game name it.</summary>
/// <param name="Name">What it is called: <c>Box2D</c>.</param>
/// <param name="Version">The version built: <c>3.1.1</c>.</param>
/// <param name="License">Its license, as an SPDX expression: <c>MIT</c>.</param>
/// <param name="Url">Where it comes from, or null.</param>
/// <param name="LicenseFile">Its license's text, a file in the package's native folder by its path in the package, or null for the license's standard text.</param>
public sealed record PackageNativeSource(string Name, string Version, string License, string? Url, string? LicenseFile);

/// <summary>A package a game has: its folder, and what its manifest says.</summary>
/// <param name="Folder">Its folder, whole: <c>packages/acme.physics</c> in the game's.</param>
/// <param name="Manifest">What it says of itself.</param>
public sealed record InstalledPackage(string Folder, PackageManifest Manifest);

/// <summary>The packages a game has: each a folder under its <c>packages</c> folder, named by the package's id.</summary>
public static partial class GamePackages
{
    /// <summary>The folder a game keeps its packages in, beside its <c>assets</c>.</summary>
    public const string FolderName = "packages";

    /// <summary>
    /// Every package in the game <paramref name="home"/>, by id; a folder that is not one -
    /// no manifest, one that cannot be read, or one whose id is not the folder's name - is told
    /// to <paramref name="refused"/>, saying why, and left out.
    /// </summary>
    /// <param name="home">The game's folder, the one its <c>assets</c> are in.</param>
    /// <param name="refused">Told of each folder left out.</param>
    public static IReadOnlyList<InstalledPackage> In(string home, Action<string>? refused = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(home);

        string root = Path.Combine(home, FolderName);
        if (!Directory.Exists(root))
        {
            return [];
        }

        List<InstalledPackage> found = [];
        foreach (string folder in Directory.EnumerateDirectories(root).Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(folder);
            try
            {
                PackageManifest manifest = PackageManifest.Read(folder);
                if (!string.Equals(manifest.Id, name, StringComparison.Ordinal))
                {
                    refused?.Invoke($"{FolderName}/{name} is not read as a package: its {PackageManifest.FileName} says it is {manifest.Id}, and a package's folder is named by its id");
                    continue;
                }

                found.Add(new InstalledPackage(Path.GetFullPath(folder), manifest));
            }
            catch (Exception error) when (error is FormatException or IOException or UnauthorizedAccessException)
            {
                refused?.Invoke($"{FolderName}/{name} is not read as a package: {error.Message}");
            }
        }

        return found;
    }

    /// <summary>
    /// Puts every package in the game <paramref name="home"/> into <paramref name="world"/>, so a path
    /// in one is read from its folder, telling <paramref name="refused"/> of each folder left out;
    /// what was put in.
    /// </summary>
    public static IReadOnlyList<InstalledPackage> PutInto(World world, string home, Action<string>? refused = null)
    {
        ArgumentNullException.ThrowIfNull(world);

        IReadOnlyList<InstalledPackage> found = In(home, refused);
        foreach (InstalledPackage package in found)
        {
            world.PutPackage(package.Manifest.Id, package.Folder);
        }

        return found;
    }
}

/// <summary>A world's packages: folders whose files are named after their id.</summary>
public sealed unsafe partial class World
{
    private readonly Dictionary<string, string> _packages = new(StringComparer.Ordinal);

    /// <summary>Each package put in, by id, and its folder, whole.</summary>
    public IReadOnlyDictionary<string, string> PackageFolders => _packages;

    /// <summary>
    /// Says the package <paramref name="id"/> is <paramref name="folder"/>, which holds its own
    /// <c>assets</c> and <c>shaders</c>, so a path in it - <c>acme.physics://models/rock.glb</c> - is
    /// read from there from now on, in place of any folder it was.
    /// </summary>
    /// <exception cref="AbyssException">The id is not a package's; see <see cref="PackagePath.IsId"/>.</exception>
    public void PutPackage(string id, string folder)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(folder);

        string whole = Path.GetFullPath(folder);
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_package_put(_handle, id, whole));
        }

        _packages[id] = whole;
    }

    /// <summary>
    /// Takes the package <paramref name="id"/> out, so nothing more is read from it, and says whether
    /// there was one; what was read from it already stays.
    /// </summary>
    public bool TakeOutPackage(string id)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(id);

        uint taken;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_package_take_out(_handle, id, &taken));
        }

        _packages.Remove(id);
        return taken != 0;
    }

    /// <summary>
    /// The file on disk an asset path names: under <see cref="AssetRoot"/>, or under its package's
    /// <c>assets</c>; null for a world with no asset root, or a path in a package it has not.
    /// </summary>
    public string? AssetFileOf(string path) => FileOf(path, "assets", AssetRoot);

    /// <summary>
    /// The file on disk a shader's path names: under the <c>shaders</c> folder beside
    /// <see cref="AssetRoot"/>, or under its package's <c>shaders</c>; null as for <see cref="AssetFileOf"/>.
    /// </summary>
    public string? ShaderFileOf(string path) =>
        FileOf(path, "shaders", AssetRoot is { } root && Path.GetDirectoryName(root) is { } home ? Path.Combine(home, "shaders") : null);

    private string? FileOf(string path, string kind, string? own)
    {
        ArgumentNullException.ThrowIfNull(path);

        (string? package, string rest) = PackagePath.Split(path);
        if (package is null)
        {
            return own is null ? null : Path.Combine(own, rest);
        }

        return _packages.TryGetValue(package, out string? folder) ? Path.Combine(folder, kind, rest) : null;
    }
}

/// <summary>
/// Says an assembly is a package's, and what registers it: what the engine's source generator writes
/// into a package's code, beside its <c>AbyssPackage</c>, and reads off each package a game references,
/// to call every package's registration from the game's own.
/// </summary>
/// <param name="id">The package's id.</param>
/// <param name="registrar">Its <c>AbyssPackage</c>: a static class whose <c>Register(World)</c> registers what it declares.</param>
/// <param name="needs">The ids of the packages it needs, which are registered and played before it.</param>
/// <remarks>
/// What it needs is said here rather than read off what the assembly references, since a game is
/// compiled against its packages' reference assemblies, which reference only what their public
/// surface names.
/// </remarks>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = false)]
public sealed class AbyssPackageAttribute(string id, Type registrar, params string[] needs) : Attribute
{
    /// <summary>The package's id.</summary>
    public string Id { get; } = id;

    /// <summary>Its <c>AbyssPackage</c>, whose <c>Register(World)</c> registers its components, its events and its UI documents' classes.</summary>
    public Type Registrar { get; } = registrar;

    /// <summary>The ids of the packages it needs.</summary>
    public IReadOnlyList<string> Needs { get; } = needs;
}
