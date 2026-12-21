#nullable enable

// What Abyss.Android.targets runs as it writes a game's Android app: its Gradle project's build
// files - the app's, and beside it a module of the engine's Java, which every package's may use, and a
// module for each package with Android code - and the settings naming them; written here rather than
// by MSBuild, whose escaping would change the paths and globs they hold. Compiled by MSBuild's RoslynCodeTaskFactory as the
// build runs, against .NET Standard; the packages' manifests are read before it, by
// AbyssWritePackageProjects, which hands what they say of Android here.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

public sealed class AbyssWriteAndroidProject : Task
{
    /// <summary>
    /// Each package with Android code, by its folder: its Id, the AndroidNamespace its module is
    /// built in, and the Maven Libraries its Java uses, group:name:version with | between.
    /// </summary>
    public ITaskItem[] Packages { get; set; } = Array.Empty<ITaskItem>();

    /// <summary>The app's Gradle project: the game's obj/android.</summary>
    [Required]
    public string App { get; set; } = "";

    /// <summary>The templates: dotnet/build/android.</summary>
    [Required]
    public string Templates { get; set; } = "";

    /// <summary>The Android API level the app and its modules are compiled against.</summary>
    [Required]
    public string CompileSdk { get; set; } = "";

    /// <summary>The oldest Android API level the game runs on.</summary>
    [Required]
    public string MinSdk { get; set; } = "";

    /// <summary>The app's id: its package name, as Player says.</summary>
    [Required]
    public string Package { get; set; } = "";

    /// <summary>The app's version, as Player says: 1.0.0.</summary>
    [Required]
    public string Version { get; set; } = "";

    /// <summary>The app's version code, as Player says or the build works out.</summary>
    [Required]
    public string VersionCode { get; set; } = "";

    /// <summary>The processors the app carries a library for, as Gradle's Kotlin lists them: "arm64-v8a", "x86_64".</summary>
    [Required]
    public string Abis { get; set; } = "";

    /// <summary>
    /// Where the editor wrote the packages' manifests and resources that name the project's
    /// settings, filled: &lt;id&gt;/AndroidManifest.xml and &lt;id&gt;/res, read in place of the
    /// package's own; empty where none name any.
    /// </summary>
    public string Filled { get; set; } = "";

    /// <summary>What starts a placeholder of the project's settings, as SettingsPlaceholders.Opening says.</summary>
    private const string Placeholder = "$(settings:";

    /// <summary>The namespace of what only the editor's build reads off a package's Android XML, as AndroidPackageFiles.Namespace says.</summary>
    private const string OwnNamespace = "https://abyssengine.net/android";

    public override bool Execute()
    {
        var settings = new StringBuilder(File.ReadAllText(Path.Combine(Templates, "settings.gradle.kts")).TrimEnd());
        settings.AppendLine();
        settings.AppendLine();
        var dependencies = new StringBuilder();

        // The engine's own, which every package's module may use.
        string engine = Path.Combine(App, "abyss");
        WriteIfChanged(Path.Combine(engine, "build.gradle.kts"), WithSdks(File.ReadAllText(Path.Combine(Templates, "abyss", "build.gradle.kts.in"))));
        foreach (string java in Directory.GetFiles(Path.Combine(Templates, "abyss"), "*.java"))
        {
            WriteIfChanged(Path.Combine(engine, "src", "main", "java", "net", "abyssengine", Path.GetFileName(java)), File.ReadAllText(java));
        }
        Include(settings, "abyss", "abyss");
        dependencies.AppendLine("    implementation(project(\":abyss\"))");

        // Each package's, in a folder named by its id, its code read where the package keeps it. One
        // written for a package the game no longer has is gone.
        string modules = Path.Combine(App, "packages");
        var written = new HashSet<string>(StringComparer.Ordinal);
        string template = File.ReadAllText(Path.Combine(Templates, "package.gradle.kts.in"));
        foreach (ITaskItem package in Packages.OrderBy(package => package.GetMetadata("Id"), StringComparer.Ordinal))
        {
            string id = package.GetMetadata("Id");
            string folder = package.GetMetadata("FullPath");
            string android = Path.Combine(folder, "android");
            string module = ModuleOf(id);

            var sources = new List<string>();
            if (Directory.Exists(Path.Combine(android, "java")))
            {
                sources.Add($"            java.directories.add({Kotlin(Path.Combine(android, "java"))})");
            }

            // Its resources and manifest as the editor filled them where they name the project's
            // settings, and as the package has them where they do not: naming any unfilled, they
            // would be built as they are.
            string res = Path.Combine(android, "res");
            string manifest = Path.Combine(android, "AndroidManifest.xml");
            var unfilled = new List<string>();
            if (Filled.Length > 0 && Directory.Exists(Path.Combine(Filled, id, "res")))
            {
                res = Path.Combine(Filled, id, "res");
            }
            else if (Directory.Exists(res))
            {
                unfilled.AddRange(Directory.GetFiles(res, "*.xml", SearchOption.AllDirectories).Where(NamesSettings));
            }

            if (Filled.Length > 0 && File.Exists(Path.Combine(Filled, id, "AndroidManifest.xml")))
            {
                manifest = Path.Combine(Filled, id, "AndroidManifest.xml");
            }
            else if (File.Exists(manifest) && NamesSettings(manifest))
            {
                unfilled.Add(manifest);
            }

            if (unfilled.Count > 0)
            {
                IEnumerable<string> named = unfilled.Select(file => "android/" + file.Substring(android.Length).TrimStart('/', '\\').Replace('\\', '/')).OrderBy(file => file, StringComparer.Ordinal);
                Log.LogError($"{id}'s {string.Join(", ", named)} name the project's settings, {Placeholder}...) or abyss:if, which only the editor reads as it builds the game: build it there, or with its --build");
                return false;
            }

            if (Directory.Exists(res))
            {
                sources.Add($"            res.directories.add({Kotlin(res)})");
            }

            if (File.Exists(manifest))
            {
                sources.Add($"            manifest.srcFile({Kotlin(manifest)})");
            }

            var libraries = package.GetMetadata("Libraries").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(library => $"    implementation({Kotlin(library)})")
                .ToList();
            string libs = Path.Combine(android, "libs");
            if (Directory.Exists(libs))
            {
                libraries.Add($"    compileOnly({FilesIn(libs)})");
                dependencies.AppendLine($"    implementation({FilesIn(libs)})");
            }

            string text = WithSdks(template)
                .Replace("@ABYSS_ID@", id)
                .Replace("@ABYSS_NAMESPACE@", package.GetMetadata("AndroidNamespace"))
                .Replace("@ABYSS_SOURCES@", string.Join("\n", sources))
                .Replace("@ABYSS_LIBRARIES@", string.Join("\n", libraries));
            WriteIfChanged(Path.Combine(modules, id, "build.gradle.kts"), text);
            written.Add(id);

            Include(settings, module, "packages/" + id);
            dependencies.AppendLine($"    implementation(project(\":{module}\"))");
        }

        if (Directory.Exists(modules))
        {
            foreach (string gone in Directory.GetDirectories(modules).Where(folder => !written.Contains(Path.GetFileName(folder))))
            {
                Directory.Delete(gone, recursive: true);
            }
        }

        WriteIfChanged(Path.Combine(App, "settings.gradle.kts"), settings.ToString());

        // The app's own, with each module and the libraries in each package's android/libs, which
        // only an app can carry, a package's module compiling against them alone.
        string app = WithSdks(File.ReadAllText(Path.Combine(Templates, "build.gradle.kts.in")))
            .Replace("@ABYSS_PACKAGE@", Package)
            .Replace("@ABYSS_VERSION_CODE@", VersionCode)
            .Replace("@ABYSS_VERSION@", Version)
            .Replace("@ABYSS_ABIS@", Abis)
            .Replace("@ABYSS_MODULES@", dependencies.ToString().TrimEnd());
        WriteIfChanged(Path.Combine(App, "build.gradle.kts"), app);
        return true;
    }

    /// <summary>A template with the SDK levels the app is built with.</summary>
    private string WithSdks(string template) =>
        template.Replace("@ABYSS_COMPILE_SDK@", CompileSdk).Replace("@ABYSS_MIN_SDK@", MinSdk);

    /// <summary>
    /// The Gradle project a package's module is: its id with underscores for its dots, which a
    /// project's path would read as nothing, acme.fx-pack's acme_fx-pack; an id has no underscores
    /// of its own, so no two are the same.
    /// </summary>
    private static string ModuleOf(string id) => id.Replace('.', '_');

    private static void Include(StringBuilder settings, string module, string folder)
    {
        settings.AppendLine($"include(\":{module}\")");
        settings.AppendLine($"project(\":{module}\").projectDir = file({Kotlin(folder)})");
    }

    /// <summary>
    /// Whether a file's text names the project's settings, or what only the editor's build reads,
    /// in the namespace AndroidPackageFiles.Namespace says, which Android must not.
    /// </summary>
    private static bool NamesSettings(string file)
    {
        string text = File.ReadAllText(file);
        return text.Contains(Placeholder) || text.Contains(OwnNamespace);
    }

    /// <summary>The .aar and .jar files in a folder, as Gradle's Kotlin names them.</summary>
    private static string FilesIn(string folder) =>
        $"fileTree(mapOf(\"dir\" to {Kotlin(folder)}, \"include\" to listOf(\"*.aar\", \"*.jar\")))";

    /// <summary>A path or a word as a Kotlin string: forward slashes, and its quotes, backslashes and dollars escaped.</summary>
    private static string Kotlin(string text) =>
        "\"" + text.Replace('\\', '/').Replace("\"", "\\\"").Replace("$", "\\$") + "\"";

    private static void WriteIfChanged(string path, string text)
    {
        text = text.Replace("\r\n", "\n");
        if (File.Exists(path) && File.ReadAllText(path) == text)
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }
}
