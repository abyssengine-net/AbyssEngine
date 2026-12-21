using System.Text;
using System.Xml;
using System.Xml.Linq;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A game's packages' Android files that name the project's settings, filled for its build: the
/// manifest a package's module has (<c>android/AndroidManifest.xml</c>) and its resources'
/// XML (<c>android/res</c>), whose text and attributes may name <c>$(settings:ads.AndroidAppId)</c> as
/// <see cref="SettingsPlaceholders"/> says, and whose elements may be kept only while a yes or no of
/// the settings is yes: <c>abyss:if="$(settings:ads.MadeForChildren)"</c>, in <see cref="Namespace"/>.
/// A package's that name any are written filled into a folder of the build's own, in a folder named
/// by its id, which the app's Gradle project reads in place of the package's
/// (<c>dotnet/build/AbyssWriteAndroidProject.cs</c>); a package's that name none are read where they lie.
/// </summary>
/// <remarks>
/// A value is put in as Android reads it back as the text it is: a backslash, a quote, an
/// apostrophe, a tab and a new line escaped, and an <c>@</c> or <c>?</c>, which would make it a
/// resource's name.
/// </remarks>
public static class AndroidPackageFiles
{
    /// <summary>The manifest of a package's module, in its <c>android</c> folder.</summary>
    public const string Manifest = "AndroidManifest.xml";

    /// <summary>The resources of a package's module, in its <c>android</c> folder.</summary>
    public const string Resources = "res";

    /// <summary>
    /// The namespace of what the build reads off a package's Android XML and takes away before Android
    /// reads it: <c>xmlns:abyss="https://abyssengine.net/android"</c>.
    /// </summary>
    public const string Namespace = "https://abyssengine.net/android";

    /// <summary>The attribute that keeps its element only while a yes or no of the settings is yes.</summary>
    private static readonly XName If = XName.Get("if", Namespace);

    /// <summary>How <see cref="If"/> is written, for the problems.</summary>
    private const string IfExample = "abyss:if=\"$(settings:ads.MadeForChildren)\" keeps its element while that yes or no of the settings is yes";

    /// <summary>Where a game's build writes its packages' files filled: <c>cache/build/android-packages</c>.</summary>
    /// <param name="game">The game's folder.</param>
    public static string FolderIn(string game) => Path.Combine(game, TextureCache.FolderName, "build", "android-packages");

    /// <summary>
    /// Writes into <paramref name="into"/>, emptied first, the manifest and the resources of each of
    /// <paramref name="packages"/> that name the project's settings, filled: the manifest as
    /// <c>&lt;id&gt;/AndroidManifest.xml</c>, and every file of the resources, each XML file
    /// filled, under <c>&lt;id&gt;/res</c>.
    /// </summary>
    /// <param name="into">The build's folder for them, <see cref="FolderIn"/>.</param>
    /// <param name="packages">The game's packages.</param>
    /// <param name="settings">The project's settings, which a file may name.</param>
    /// <returns>What stops the app being made: a file that is not XML, or settings named that have no value.</returns>
    /// <exception cref="IOException">A file cannot be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">A file cannot be read or written.</exception>
    public static IReadOnlyList<string> Write(string into, IReadOnlyList<InstalledPackage> packages, SettingsPlaceholders settings)
    {
        ArgumentException.ThrowIfNullOrEmpty(into);
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentNullException.ThrowIfNull(settings);
        if (Directory.Exists(into))
        {
            Directory.Delete(into, recursive: true);
        }

        List<string> problems = [];
        foreach (InstalledPackage package in packages)
        {
            string id = package.Manifest.Id;
            string android = Path.Combine(package.Folder, PackagePath.Android);
            string manifest = Path.Combine(android, Manifest);
            if (File.Exists(manifest) && NamesSettings(manifest))
            {
                Fill(manifest, Path.Combine(into, id, Manifest), $"{id}'s android/{Manifest}", settings, problems);
            }

            // Every resource, as Gradle reads the module's from one folder, each XML file naming the
            // settings filled.
            string res = Path.Combine(android, Resources);
            if (!Directory.Exists(res) || !Directory.EnumerateFiles(res, "*.xml", SearchOption.AllDirectories).Any(NamesSettings))
            {
                continue;
            }

            foreach (string file in Directory.EnumerateFiles(res, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(res, file);
                string to = Path.Combine(into, id, Resources, relative);
                if (string.Equals(Path.GetExtension(file), ".xml", StringComparison.OrdinalIgnoreCase) && NamesSettings(file))
                {
                    Fill(file, to, $"{id}'s android/{Resources}/{relative.Replace('\\', '/')}", settings, problems);
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    File.Copy(file, to);
                }
            }
        }

        return problems;
    }

    /// <summary>Whether a file's text names the project's settings, or what only the build reads, which Android must not.</summary>
    private static bool NamesSettings(string file)
    {
        string text = File.ReadAllText(file);
        return text.Contains(SettingsPlaceholders.Opening, StringComparison.Ordinal) || text.Contains(Namespace, StringComparison.Ordinal);
    }

    /// <summary>
    /// Writes <paramref name="to"/> the XML <paramref name="from"/>, each element kept by a yes or no
    /// of the settings kept or dropped, and each text and attribute naming the settings filled: the
    /// names of its elements and attributes are the package's own, not the game's.
    /// </summary>
    private static void Fill(string from, string to, string where, SettingsPlaceholders settings, List<string> problems)
    {
        XDocument document;
        try
        {
            document = XDocument.Parse(File.ReadAllText(from), LoadOptions.PreserveWhitespace);
        }
        catch (XmlException unread)
        {
            problems.Add($"{where} could not be read: {unread.Message}");
            return;
        }

        // Before the rest is filled, so what a dropped element names needs no value.
        Keep(document, where, settings, problems);

        foreach (XText text in document.DescendantNodes().OfType<XText>().Where(text => Names(text.Value)))
        {
            text.Value = settings.Fill(text.Value, where, problems, Escaped);
        }

        foreach (XAttribute attribute in document.Descendants().Attributes().Where(attribute => Names(attribute.Value)))
        {
            attribute.Value = settings.Fill(attribute.Value, where, problems, Escaped);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        // Its lines as the package has them, which a writer would end as the computer's.
        using XmlWriter writer = XmlWriter.Create(to, new XmlWriterSettings { Encoding = new UTF8Encoding(false), NewLineHandling = NewLineHandling.None });
        document.Save(writer);

        static bool Names(string text) => text.Contains(SettingsPlaceholders.Opening, StringComparison.Ordinal);
    }

    /// <summary>
    /// Drops each element whose <c>abyss:if</c> names a yes or no of the settings that is no, with
    /// all it holds, and takes the build's own attributes and their namespace off what is left, as
    /// Android knows neither.
    /// </summary>
    private static void Keep(XDocument document, string where, SettingsPlaceholders settings, List<string> problems)
    {
        foreach (XElement element in document.Descendants().Where(element => element.Attributes().Any(Ours)).ToList())
        {
            // One inside an element dropped already went with it.
            if (element.Document is null)
            {
                continue;
            }

            foreach (XAttribute unknown in element.Attributes().Where(attribute => Ours(attribute) && attribute.Name != If).ToList())
            {
                problems.Add($"{where} has abyss:{unknown.Name.LocalName}, which the build does not know: {IfExample}");
                unknown.Remove();
            }

            if (element.Attribute(If) is not { } condition)
            {
                continue;
            }

            condition.Remove();
            if (element.Parent is null)
            {
                problems.Add($"{where} has abyss:if on the element that holds the rest, which the file cannot be without: put it on the elements inside");
                continue;
            }

            int told = problems.Count;
            string value = settings.Fill(condition.Value, where, problems);
            if (problems.Count > told)
            {
                continue;
            }

            if (value == "false")
            {
                // With the line it stood on, which would be left blank.
                if (element.PreviousNode is XText space && string.IsNullOrWhiteSpace(space.Value))
                {
                    space.Remove();
                }

                element.Remove();
            }
            else if (value != "true")
            {
                problems.Add($"{where} has abyss:if=\"{condition.Value}\", which is not a yes or no: {IfExample}");
            }
        }

        foreach (XAttribute declaration in document.Descendants().Attributes().Where(attribute => attribute.IsNamespaceDeclaration && attribute.Value == Namespace).ToList())
        {
            declaration.Remove();
        }

        static bool Ours(XAttribute attribute) => attribute.Name.Namespace == Namespace;
    }

    /// <summary>
    /// <paramref name="value"/> as Android's resource compiler reads text back as it is: a backslash
    /// before each character it reads otherwise, as StringBuilder::AppendText in aapt2's
    /// ResourceUtils.cpp undoes, which keeps an <c>@</c> or <c>?</c> from naming a resource.
    /// </summary>
    internal static string Escaped(string value)
    {
        var escaped = new StringBuilder(value.Length);
        foreach (char each in value)
        {
            _ = each switch
            {
                '\\' or '\'' or '"' or '@' or '?' => escaped.Append('\\').Append(each),
                '\n' => escaped.Append("\\n"),
                '\t' => escaped.Append("\\t"),
                _ => escaped.Append(each),
            };
        }

        return escaped.ToString();
    }
}
