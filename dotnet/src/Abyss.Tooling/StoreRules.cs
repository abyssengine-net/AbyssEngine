using System.Globalization;
using System.Text;
using Abyss.Core;

namespace Abyss.Tooling;

/// <summary>
/// What the website's store takes of a package beyond what the engine reads: a description of one line,
/// <see cref="PackageManifest.DescriptionMaxLength"/> characters at most, a category of its list or none, a README.md
/// of <see cref="ReadmeMaxBytes"/> at most, and a <see cref="PackagePath.Docs"/> folder of the pictures it shows alone.
/// </summary>
public static class StoreRules
{
    /// <summary>The bytes of README.md the store takes at most, counted in thousands as its pages say them.</summary>
    public const long ReadmeMaxBytes = 64_000;

    /// <summary>The bytes the pictures of a package's <see cref="PackagePath.Docs"/> folder add up to at most.</summary>
    public const long DocsMaxBytes = 5_000_000;

    /// <summary>The name of the file at a package's top the store shows as its page, in any case.</summary>
    public const string ReadmeName = "README.md";

    /// <summary>
    /// Why the store would refuse the package in <paramref name="folder"/>, which <paramref name="manifest"/> says it
    /// is, a line each; none where it takes it.
    /// </summary>
    public static IReadOnlyList<string> ProblemsOf(string folder, PackageManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(manifest);
        List<string> problems = [.. new[] { DescriptionProblemOf(manifest.Description), CategoryProblemOf(manifest.Category) }.OfType<string>()];
        if (ReadmeProblemOf(folder) is { } readme)
        {
            problems.Add(readme);
        }

        problems.AddRange(DocsProblemsOf(folder));
        return problems;
    }

    /// <summary>Why the store would refuse <paramref name="description"/> as a package's; null where it takes it, and where there is none.</summary>
    public static string? DescriptionProblemOf(string? description) =>
        description is null ? null
        : description.AsSpan().ContainsAny('\r', '\n') ? $"Its description is more than one line: the store shows one, and {ReadmeName} says the rest"
        : description.Length > PackageManifest.DescriptionMaxLength ? $"Its description is {description.Length} characters, and the store takes {PackageManifest.DescriptionMaxLength} at most: {ReadmeName} says the rest"
        : null;

    /// <summary>Why the store would refuse <paramref name="id"/> as a package's category; null where it takes it, and where there is none.</summary>
    public static string? CategoryProblemOf(string? id) =>
        id is null || (StoreCategories.Of(id) is not null && !id.StartsWith(StoreCategories.TemplatesGroup + "/", StringComparison.Ordinal)) ? null
        : StoreCategories.Of(id) is not null ? $"Its category, {id}, is a template's: a package's is any but those of Templates, such as tools/physics"
        : $"Its category, {id}, is none of the store's, such as tools/physics or 3d/props";

    /// <summary>The README.md at the top of a package's <paramref name="folder"/>, its name in any case; null where it has none.</summary>
    public static string? ReadmeIn(string folder) =>
        Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder).FirstOrDefault(file => string.Equals(Path.GetFileName(file), ReadmeName, StringComparison.OrdinalIgnoreCase))
            : null;

    /// <summary>Whether <paramref name="bytes"/> begin as a PNG, JPEG, WebP or GIF picture's do, the kinds the store shows.</summary>
    public static bool IsPicture(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith(Png) || bytes.StartsWith(Jpeg)
        || bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8)
        || (bytes.Length >= 12 && bytes.StartsWith("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8));

    private static ReadOnlySpan<byte> Png => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static ReadOnlySpan<byte> Jpeg => [0xFF, 0xD8, 0xFF];

    // The store reads README.md as UTF-8 and refuses it otherwise (the backend's ReadmeReader.ReadReadme).
    private static string? ReadmeProblemOf(string folder)
    {
        if (ReadmeIn(folder) is not { } readme)
        {
            return null;
        }

        long size = new FileInfo(readme).Length;
        if (size > ReadmeMaxBytes)
        {
            return $"Its {ReadmeName} is {Kilobytes(size)} KB, and the store takes {ReadmeMaxBytes / 1000} KB at most";
        }

        try
        {
            _ = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(File.ReadAllBytes(readme));
            return null;
        }
        catch (DecoderFallbackException)
        {
            return $"Its {ReadmeName} is not UTF-8 text, the only text the store reads";
        }
    }

    // A package's docs folder is its README's pictures alone: the store refuses an archive with anything else there,
    // and SVG too, as it can carry script.
    private static List<string> DocsProblemsOf(string folder)
    {
        string docs = Path.Combine(folder, PackagePath.Docs);
        List<string> problems = [];
        if (!Directory.Exists(docs))
        {
            return problems;
        }

        long total = 0;
        foreach (string file in Directory.EnumerateFiles(docs, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            total += new FileInfo(file).Length;
            if (!IsPictureFile(file))
            {
                problems.Add($"{PackagePath.Docs}/{Path.GetRelativePath(docs, file).Replace('\\', '/')} is not a PNG, JPEG, WebP or GIF picture: the {PackagePath.Docs} folder holds the pictures {ReadmeName} shows, and nothing else");
            }
        }

        if (total > DocsMaxBytes)
        {
            problems.Add(string.Create(CultureInfo.InvariantCulture, $"The pictures in its {PackagePath.Docs} folder are {Math.Ceiling(total / 100_000.0) / 10:0.#} MB, and the store takes {DocsMaxBytes / 1_000_000} MB at most"));
        }

        return problems;
    }

    // Named as a picture, and its bytes saying so too, as the store reads them.
    private static bool IsPictureFile(string file)
    {
        if (Path.GetExtension(file).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg" or ".webp" or ".gif"))
        {
            return false;
        }

        Span<byte> head = stackalloc byte[12];
        using FileStream stream = File.OpenRead(file);
        return IsPicture(head[..stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false)]);
    }

    // Rounded up, so a size just over a limit never reads as the limit itself.
    private static long Kilobytes(long bytes) => (bytes + 999) / 1000;
}
