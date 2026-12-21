#nullable enable

// What Abyss.Packages.targets runs before a game's project does anything else: writes the project
// each of the game's packages is built by, the game's .slnx and the hook MSBuild reads with it.
// Compiled by MSBuild's RoslynCodeTaskFactory as the build starts, against .NET Standard, so it reads
// a package's manifest with the few lines of JSON reading below rather than a library a build may not
// have.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

public sealed class AbyssWritePackageProjects : Task
{
    /// <summary>Every package's package.json: packages/acme.demo/package.json.</summary>
    [Required]
    public ITaskItem[] Manifests { get; set; } = Array.Empty<ITaskItem>();

    /// <summary>Where each package is built to, a folder each: the game's obj/packages. Its project is in its own folder (<see cref="ProjectPath"/>).</summary>
    [Required]
    public string Into { get; set; } = "";

    /// <summary>The game's project file, its whole path.</summary>
    [Required]
    public string Game { get; set; } = "";

    /// <summary>Abyss.Package.targets, which each project imports.</summary>
    [Required]
    public string Package { get; set; } = "";

    /// <summary>The game's own settings a package is built with too: TargetFramework=net10.0;Nullable=enable.</summary>
    [Required]
    public string Settings { get; set; } = "";

    /// <summary>The version of the engine's SDK the game is built with; empty for a game built from the engine's repository.</summary>
    public string Sdk { get; set; } = "";

    /// <summary>Each package's project as written, which the game references.</summary>
    [Output]
    public ITaskItem[] Projects { get; set; } = Array.Empty<ITaskItem>();

    /// <summary>
    /// Each package with Android code, by its folder: its Id, the AndroidNamespace its module is
    /// built in, and the Maven Libraries its Java uses, group:name:version with | between.
    /// </summary>
    [Output]
    public ITaskItem[] Android { get; set; } = Array.Empty<ITaskItem>();

    /// <summary>Each package with iOS code, by its folder: its Id, the Swift Module its Swift is compiled as, whether it has Swift to build, and the Delegate class of its Swift the app's callbacks are handed to, if any.</summary>
    [Output]
    public ITaskItem[] IOS { get; set; } = Array.Empty<ITaskItem>();

    /// <summary>The system frameworks the packages' iOS code names, each once, in the order they are first named.</summary>
    [Output]
    public ITaskItem[] IOSFrameworks { get; set; } = Array.Empty<ITaskItem>();

    /// <summary>
    /// The Swift packages the packages' iOS code uses, by their URL, one for each package that names
    /// it: its Id and Module, the exact Version, and the Products its Swift imports, with | between.
    /// </summary>
    [Output]
    public ITaskItem[] IOSSwiftPackages { get; set; } = Array.Empty<ITaskItem>();

    public override bool Execute()
    {
        var packages = new List<PackageCode>();
        foreach (ITaskItem manifest in Manifests.OrderBy(item => item.GetMetadata("FullPath"), StringComparer.Ordinal))
        {
            PackageCode? read = Read(manifest.GetMetadata("FullPath"));
            if (read != null)
            {
                packages.Add(read);
            }
        }

        var ids = new HashSet<string>(packages.Select(package => package.Id), StringComparer.Ordinal);
        foreach (PackageCode package in packages)
        {
            foreach (string needed in package.Needs.Where(needed => !ids.Contains(needed)))
            {
                Log.LogError(null, null, null, package.Manifest, 0, 0, 0, 0,
                    "{0} needs the package {1}, which the game does not have in its packages folder", package.Id, needed);
            }
        }

        // Each package's Swift is a module of the app's, by a name no other package's may have, as
        // two modules of one name would be one library written over the other.
        foreach (IGrouping<string, PackageCode> same in packages.Where(package => package.HasIOS).GroupBy(package => package.SwiftModule, StringComparer.Ordinal).Where(group => group.Count() > 1))
        {
            Log.LogError(null, null, null, same.Last().Manifest, 0, 0, 0, 0,
                "{0} compile their Swift as the same module, {1}, named after their namespaces: give one of them another namespace",
                string.Join(" and ", same.Select(package => package.Id)), same.Key);
        }

        // A Swift package is built once for the app, at one version, which two packages naming it at
        // two would each be built against only one of.
        foreach (IGrouping<string, (PackageCode Package, SwiftPackage Swift)> same in packages
            .SelectMany(package => package.SwiftPackages.Select(swift => (Package: package, Swift: swift)))
            .GroupBy(each => SwiftPackage.Key(each.Swift.Url), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Select(each => each.Swift.Version).Distinct(StringComparer.Ordinal).Count() > 1))
        {
            Log.LogError(null, null, null, same.Last().Package.Manifest, 0, 0, 0, 0,
                "{0} use the Swift package {1} at different versions, {2}, and the app is built with one: give them the same",
                string.Join(" and ", same.Select(each => each.Package.Id).Distinct()), same.First().Swift.Url, string.Join(" and ", same.Select(each => each.Swift.Version).Distinct()));
        }

        if (Log.HasLoggedErrors)
        {
            return false;
        }

        // Each in the package's folder, as the game's is in the game's, so a code editor shows its
        // folders as they are and makes a file where it is asked to; named as its namespace and
        // assembly are, Acme.Demo. One this wrote under another name - by the id, or a namespace
        // since changed - is gone.
        var namespaces = packages.ToDictionary(package => package.Id, package => package.Namespace, StringComparer.Ordinal);
        foreach (PackageCode package in packages)
        {
            string project = ProjectPath(package);
            foreach (string other in Directory.GetFiles(package.Folder, "*.csproj"))
            {
                if (!string.Equals(Path.GetFileName(other), Path.GetFileName(project), StringComparison.Ordinal) && File.ReadAllText(other).Contains(Written))
                {
                    File.Delete(other);
                }
            }

            WriteIfChanged(project, ProjectOf(package, namespaces));
        }

        Projects = packages.Select(package => (ITaskItem)new TaskItem(ProjectPath(package))).ToArray();

        // Those with Android code, for a build for Android to make a module of each.
        Android = packages.Where(package => package.HasAndroid).Select(package =>
        {
            var item = new TaskItem(package.Folder);
            item.SetMetadata("Id", package.Id);
            item.SetMetadata("AndroidNamespace", package.AndroidNamespace);
            item.SetMetadata("Libraries", string.Join("|", package.Maven));
            return (ITaskItem)item;
        }).ToArray();

        // Those with iOS code, for a build for iOS to compile each one's Swift and link it in.
        IOS = packages.Where(package => package.HasIOS).Select(package =>
        {
            var item = new TaskItem(package.Folder);
            item.SetMetadata("Id", package.Id);
            item.SetMetadata("Module", package.SwiftModule);
            item.SetMetadata("Swift", package.HasSwift ? "true" : "false");
            item.SetMetadata("Delegate", package.Delegate);
            return (ITaskItem)item;
        }).ToArray();
        IOSFrameworks = packages.SelectMany(package => package.Frameworks).Distinct(StringComparer.Ordinal).Select(framework => (ITaskItem)new TaskItem(framework)).ToArray();
        IOSSwiftPackages = packages.SelectMany(package => package.SwiftPackages.Select(swift =>
        {
            var item = new TaskItem(swift.Url);
            item.SetMetadata("Id", package.Id);
            item.SetMetadata("Module", package.SwiftModule);
            item.SetMetadata("Version", swift.Version);
            item.SetMetadata("Products", string.Join("|", swift.Products));
            return (ITaskItem)item;
        })).ToArray();

        WriteIfChanged(Path.ChangeExtension(Game, ".slnx"), SolutionOf(packages));
        HookTheSolution(Path.Combine(Path.GetDirectoryName(Game)!, "Directory.Solution.targets"), packages.Count > 0);
        return true;
    }

    /// <summary>A package's manifest, read for what its project says; null, said, where it cannot be.</summary>
    private PackageCode? Read(string manifest)
    {
        string folder = Path.GetFileName(Path.GetDirectoryName(manifest)) ?? "";
        object? root;
        try
        {
            root = new Json(File.ReadAllText(manifest)).Document();
        }
        catch (Exception unread) when (unread is FormatException or IOException or UnauthorizedAccessException)
        {
            Log.LogError(null, null, null, manifest, 0, 0, 0, 0, "the package's manifest could not be read: {0}", unread.Message);
            return null;
        }

        if (root is not Dictionary<string, object?> fields)
        {
            Log.LogError(null, null, null, manifest, 0, 0, 0, 0, "the package's manifest is not a JSON object");
            return null;
        }

        string? id = fields.TryGetValue("id", out object? said) ? said as string : null;
        if (id == null || id != folder || !IsId(id))
        {
            Log.LogError(null, null, null, manifest, 0, 0, 0, 0,
                "the package's id is '{0}', where it is its folder's name, '{1}', in dotted lowercase words: acme.demo", id ?? "", folder);
            return null;
        }

        string space = DefaultNamespace(id);
        if (fields.TryGetValue("namespace", out object? named) && named != null)
        {
            if (named is not string text || !IsNamespace(text))
            {
                Log.LogError(null, null, null, manifest, 0, 0, 0, 0,
                    "{0}'s namespace is not a C# namespace: '{1}'", id, named);
                return null;
            }

            space = text;
        }

        var needs = new List<string>();
        if (fields.TryGetValue("dependencies", out object? dependencies) && dependencies is Dictionary<string, object?> versions)
        {
            needs.AddRange(versions.Keys.OrderBy(name => name, StringComparer.Ordinal));
        }

        // The NuGet packages its code uses, each at the version it says exactly, so it builds the
        // same wherever it is built, whatever the feed has since.
        var nuget = new List<KeyValuePair<string, string>>();
        if (fields.TryGetValue("nuget", out object? used) && used != null)
        {
            if (used is not Dictionary<string, object?> referenced)
            {
                Log.LogError(null, null, null, manifest, 0, 0, 0, 0,
                    "{0}'s \"nuget\" is not each NuGet package's id and its version: \"Newtonsoft.Json\": \"13.0.3\"", id);
                return null;
            }

            foreach (KeyValuePair<string, object?> reference in referenced.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (!IsNuGetId(reference.Key))
                {
                    Log.LogError(null, null, null, manifest, 0, 0, 0, 0,
                        "{0}'s NuGet package '{1}' is no NuGet package's id: letters, digits, dots, hyphens and underscores", id, reference.Key);
                }
                else if (reference.Value is not string version || !IsExactVersion(version))
                {
                    Log.LogError(null, null, null, manifest, 0, 0, 0, 0,
                        "{0}'s NuGet package {1} asks for '{2}', which is no exact version: a range or a floating one builds as the feed has it that day, so give one, 13.0.3",
                        id, reference.Key, reference.Value ?? "");
                }
                else
                {
                    nuget.Add(new KeyValuePair<string, string>(reference.Key, version));
                }
            }

            if (nuget.Count < referenced.Count)
            {
                return null;
            }
        }

        // Its Android code's own settings: the Java package its module is built in, and the Maven
        // libraries its Java uses, each at the version it says exactly, as its NuGet packages are.
        string androidNamespace = id.Replace('-', '_');
        var maven = new List<string>();
        if (fields.TryGetValue("android", out object? android) && android != null)
        {
            if (android is not Dictionary<string, object?> settings)
            {
                Log.LogError(null, null, null, manifest, 0, 0, 0, 0,
                    "{0}'s \"android\" is not an object: {{ \"dependencies\": [\"com.android.billingclient:billing:8.0.0\"] }}", id);
                return null;
            }

            if (settings.TryGetValue("namespace", out object? javaPackage) && javaPackage != null)
            {
                if (javaPackage is not string text || !IsJavaPackage(text))
                {
                    Log.LogError(null, null, null, manifest, 0, 0, 0, 0,
                        "{0}'s Android namespace is not a Java package's name, dotted words of letters, digits and underscores: '{1}'", id, javaPackage);
                    return null;
                }

                androidNamespace = text;
            }

            if (settings.TryGetValue("dependencies", out object? libraries) && libraries != null)
            {
                if (libraries is not List<object?> listed)
                {
                    Log.LogError(null, null, null, manifest, 0, 0, 0, 0,
                        "{0}'s Android \"dependencies\" is not a list of Maven libraries: [\"com.android.billingclient:billing:8.0.0\"]", id);
                    return null;
                }

                foreach (object? library in listed)
                {
                    if (library is string coordinate && IsMavenLibrary(coordinate))
                    {
                        maven.Add(coordinate);
                    }
                    else
                    {
                        Log.LogError(null, null, null, manifest, 0, 0, 0, 0,
                            "{0}'s Android library '{1}' is not group:name:version with one exact version: a range or a + builds as the repository has it that day, so give one, com.android.billingclient:billing:8.0.0",
                            id, library ?? "");
                    }
                }

                if (maven.Count < listed.Count)
                {
                    return null;
                }
            }
        }

        // Its iOS code's own settings: the system frameworks the app links for it, beyond those its
        // Swift imports, which link themselves; the Swift packages its Swift uses; and the class of
        // its Swift that the app's delegate callbacks are handed to.
        var frameworks = new List<string>();
        var swiftPackages = new List<SwiftPackage>();
        string iosDelegate = string.Empty;
        if (fields.TryGetValue("ios", out object? ios) && ios != null)
        {
            if (ios is not Dictionary<string, object?> settings)
            {
                Log.LogError(null, null, null, manifest, 0, 0, 0, 0,
                    "{0}'s \"ios\" is not an object: {{ \"frameworks\": [\"AudioToolbox\"] }}", id);
                return null;
            }

            if (settings.TryGetValue("frameworks", out object? linked) && linked != null)
            {
                if (linked is not List<object?> listed)
                {
                    Log.LogError(null, null, null, manifest, 0, 0, 0, 0,
                        "{0}'s iOS \"frameworks\" is not a list of the system's frameworks: [\"AudioToolbox\"]", id);
                    return null;
                }

                bool refused = false;
                foreach (object? framework in listed)
                {
                    if (framework is string name && IsFramework(name))
                    {
                        if (!frameworks.Contains(name))
                        {
                            frameworks.Add(name);
                        }
                    }
                    else
                    {
                        Log.LogError(null, null, null, manifest, 0, 0, 0, 0,
                            "{0}'s iOS framework '{1}' is not a framework's name, a word of letters, digits and underscores, as Xcode lists it: AudioToolbox", id, framework ?? "");
                        refused = true;
                    }
                }

                if (refused)
                {
                    return null;
                }
            }

            if (settings.TryGetValue("packages", out object? swiftUsed) && swiftUsed != null)
            {
                const string Example = "[{ \"url\": \"https://github.com/acme/acme-ads-ios.git\", \"version\": \"2.1.0\", \"products\": [\"AcmeAds\"] }]";
                if (swiftUsed is not List<object?> listed)
                {
                    Log.LogError(null, null, null, manifest, 0, 0, 0, 0, "{0}'s iOS \"packages\" is not a list of Swift packages: {1}", id, Example);
                    return null;
                }

                foreach (object? entry in listed)
                {
                    if (entry is not Dictionary<string, object?> swift
                        || !(swift.TryGetValue("url", out object? url) && url is string address && IsSwiftPackageUrl(address))
                        || !(swift.TryGetValue("products", out object? products) && products is List<object?> productNames && productNames.Count > 0 && productNames.All(product => product is string name && IsSwiftProduct(name))))
                    {
                        Log.LogError(null, null, null, manifest, 0, 0, 0, 0,
                            "{0}'s iOS package is not a Swift package's url, exact version and the products its Swift imports: {1}", id, Example);
                        return null;
                    }

                    if (!(swift.TryGetValue("version", out object? version) && version is string exact && IsSwiftVersion(exact)))
                    {
                        Log.LogError(null, null, null, manifest, 0, 0, 0, 0,
                            "{0}'s Swift package {1} has no exact version, major.minor.patch: a range builds as the repository has it that day, so give one, 2.1.0", id, address);
                        return null;
                    }

                    swiftPackages.Add(new SwiftPackage(address, exact, productNames.Cast<string>().Distinct(StringComparer.Ordinal).ToList()));
                }
            }

            if (settings.TryGetValue("delegate", out object? delegated) && delegated != null)
            {
                if (delegated is not string type || !IsSwiftType(type))
                {
                    Log.LogError(null, null, null, manifest, 0, 0, 0, 0,
                        "{0}'s iOS \"delegate\" is not the name of a class of its Swift, words of letters, digits and underscores with a dot between a type and one inside it: \"PushDelegate\"", id);
                    return null;
                }

                string swift = Path.Combine(Path.GetDirectoryName(manifest)!, "ios", "swift");
                if (!Directory.Exists(swift) || !Directory.EnumerateFiles(swift, "*.swift", SearchOption.AllDirectories).Any())
                {
                    Log.LogError(null, null, null, manifest, 0, 0, 0, 0,
                        "{0}'s iOS \"delegate\" names {1}, and the package has no Swift in ios/swift to declare it", id, type);
                    return null;
                }

                iosDelegate = type;
            }
        }

        return new PackageCode(manifest, Path.GetDirectoryName(manifest)!, id, space, needs, nuget, androidNamespace, maven, frameworks, swiftPackages, iosDelegate);
    }

    /// <summary>What every project this writes says of itself, by which one it wrote is told from one a person did.</summary>
    private const string Written = "written by the engine from the";

    /// <summary>Where a package's project is: in its own folder, named by its namespace.</summary>
    private static string ProjectPath(PackageCode package) => Path.Combine(package.Folder, package.Namespace + ".csproj");

    /// <summary>
    /// The project a package is built by, the packages it needs referenced by their namespaces; what
    /// building it leaves in the game's obj, and every path in it from the package's folder, so it
    /// says nothing of the machine it was written on.
    /// </summary>
    private string ProjectOf(PackageCode package, Dictionary<string, string> namespaces)
    {
        string built = Path.Combine(Into, package.Id);
        var text = new StringBuilder();
        text.AppendLine("<!--");
        text.AppendLine("  The C# of the package " + package.Id + ", as a project of its own: " + Written);
        text.AppendLine("  package's package.json each time the game builds, over whatever is here, and never carried");
        text.AppendLine("  with the package. See the engine's dotnet/build/Abyss.Packages.targets.");
        text.AppendLine("-->");
        text.AppendLine("<Project>");
        text.AppendLine();
        text.AppendLine("  <PropertyGroup>");
        Property(text, "BaseIntermediateOutputPath", Relative(package.Folder, Path.Combine(built, "obj")) + "/");
        Property(text, "BaseOutputPath", Relative(package.Folder, Path.Combine(built, "bin")) + "/");
        text.AppendLine("  </PropertyGroup>");
        text.AppendLine();
        text.AppendLine("  <Import Project=\"Sdk.props\" " + SdkOf() + " />");
        text.AppendLine();
        text.AppendLine("  <PropertyGroup>");
        foreach (string setting in Settings.Split(';'))
        {
            int at = setting.IndexOf('=');
            if (at > 0 && at < setting.Length - 1)
            {
                Property(text, setting.Substring(0, at), setting.Substring(at + 1));
            }
        }

        Property(text, "AbyssPackageId", package.Id);
        // Joined by | rather than ;, as the compiler hands the property to the source generator through its
        // analyzer config, an .editorconfig, where a ; starts a comment and ends the value there.
        Property(text, "AbyssPackageNeeds", string.Join("|", package.Needs));
        Property(text, "AbyssAndroidNamespace", package.AndroidNamespace);
        Property(text, "AbyssSwiftModule", package.SwiftModule);
        if (package.HasAndroid || package.HasIOS)
        {
            // Its [JavaExport] methods' entry points are bound to its Java by their addresses, and its
            // [SwiftImport] methods give their strings to Swift by pointers, which only unsafe code
            // takes (dotnet/src/Abyss.SourceGenerators/JavaGenerator.cs, SwiftGenerator.cs).
            Property(text, "AllowUnsafeBlocks", "true");
        }

        Property(text, "RootNamespace", package.Namespace);
        Property(text, "AssemblyName", package.Namespace);
        text.AppendLine("  </PropertyGroup>");
        text.AppendLine();

        if (package.Needs.Count > 0)
        {
            text.AppendLine("  <ItemGroup>");
            foreach (string needed in package.Needs)
            {
                text.AppendLine("    <ProjectReference Include=\"../" + needed + "/" + namespaces[needed] + ".csproj\" />");
            }

            text.AppendLine("  </ItemGroup>");
            text.AppendLine();
        }

        if (package.NuGet.Count > 0)
        {
            text.AppendLine("  <ItemGroup>");
            foreach (KeyValuePair<string, string> reference in package.NuGet)
            {
                text.AppendLine("    <PackageReference Include=\"" + SecurityElement.Escape(reference.Key) + "\" Version=\"" + SecurityElement.Escape(reference.Value) + "\" />");
            }

            text.AppendLine("  </ItemGroup>");
            text.AppendLine();
        }

        if (Sdk.Length == 0)
        {
            text.AppendLine("  <Import Project=\"" + SecurityElement.Escape(Relative(package.Folder, Package)) + "\" />");
            text.AppendLine();
        }

        text.AppendLine("  <Import Project=\"Sdk.targets\" " + SdkOf() + " />");
        text.AppendLine();
        text.AppendLine("</Project>");
        return text.ToString();
    }

    /// <summary>
    /// The SDK a package's project imports: the engine's, at the version the game is built with,
    /// which imports what a package is itself; or, a game built in the engine's repository, .NET's,
    /// the project importing Abyss.Package.targets from where the repository keeps it.
    /// </summary>
    private string SdkOf() =>
        Sdk.Length > 0 ? "Sdk=\"AbyssEngine.Sdk\" Version=\"" + SecurityElement.Escape(Sdk) + "\"" : "Sdk=\"Microsoft.NET.Sdk\"";

    private static void Property(StringBuilder text, string name, string value) =>
        text.AppendLine("    <" + name + ">" + SecurityElement.Escape(value) + "</" + name + ">");

    /// <summary>The game's .slnx: its project, and every package's under a folder of the solution's.</summary>
    private string SolutionOf(List<PackageCode> packages)
    {
        string home = Path.GetDirectoryName(Game)!;
        var text = new StringBuilder();
        text.AppendLine("<Solution>");
        text.AppendLine("  <Project Path=\"" + SecurityElement.Escape(Path.GetFileName(Game)) + "\" />");
        if (packages.Count > 0)
        {
            text.AppendLine("  <Folder Name=\"/packages/\">");
            foreach (PackageCode package in packages)
            {
                text.AppendLine("    <Project Path=\"" + SecurityElement.Escape(Relative(home, ProjectPath(package))) + "\" />");
            }

            text.AppendLine("  </Folder>");
        }

        text.AppendLine("</Solution>");
        return text.ToString();
    }

    /// <summary>What the solution's hook says of itself, by which the one this wrote is told from one a person did.</summary>
    private const string Hooked = "written by the engine beside the game's solution";

    /// <summary>
    /// Writes Directory.Solution.targets beside the game's .slnx while the solution lists packages, and
    /// takes the one it wrote away with the last package; one a person wrote is theirs, left as it is.
    /// MSBuild reads it with the solution, which <c>dotnet build</c> in the game's folder builds, as the
    /// solution is named as the game's project is. The solution's restore loads every project the
    /// solution lists before any of the game's targets runs, and stops at one that is not there
    /// (MSB3202): a package's folder gone since the solution was written, deleted by hand or by a
    /// checkout, or a project named by a namespace since changed.
    /// </summary>
    private static void HookTheSolution(string hook, bool packages)
    {
        bool there = File.Exists(hook);
        bool ours = there && File.ReadAllText(hook).Contains(Hooked);
        if (packages && (ours || !there))
        {
            WriteIfChanged(hook, SolutionHook());
        }
        else if (!packages && ours)
        {
            File.Delete(hook);
        }
    }

    /// <summary>
    /// The solution's hook: a project the solution lists that is not there is left out of its restore
    /// and its build, before either reads the list. Restoring the game's project puts its packages back
    /// and writes their projects first (Abyss.Packages.targets' InitialTargets), and the restore takes
    /// those from the game's references; building the game builds them as it references them.
    /// </summary>
    private static string SolutionHook()
    {
        var text = new StringBuilder();
        text.AppendLine("<!--");
        text.AppendLine("  Read by MSBuild with the game's .slnx: " + Hooked + " each");
        text.AppendLine("  time the game builds. A project the solution lists that is not there - a package's folder");
        text.AppendLine("  deleted since - is left out of its restore and build; building the game puts it back.");
        text.AppendLine("  See the engine's dotnet/build/Abyss.Packages.targets.");
        text.AppendLine("-->");
        text.AppendLine("<Project>");
        text.AppendLine();
        text.AppendLine("  <!-- MSBuild reads only the nearest one: a solution hook above the game's folder still is. -->");
        text.AppendLine("  <PropertyGroup>");
        text.AppendLine("    <AbyssSolutionTargetsAbove>$([MSBuild]::GetPathOfFileAbove('Directory.Solution.targets', '$(MSBuildThisFileDirectory)../'))</AbyssSolutionTargetsAbove>");
        text.AppendLine("  </PropertyGroup>");
        text.AppendLine("  <Import Project=\"$(AbyssSolutionTargetsAbove)\" Condition=\"'$(AbyssSolutionTargetsAbove)' != ''\" />");
        text.AppendLine();
        text.AppendLine("  <!-- _LoadRestoreGraphEntryPoints is the first of NuGet's restore targets to read the solution's projects. -->");
        text.AppendLine("  <Target Name=\"AbyssLeaveOutProjectsGone\"");
        text.AppendLine("          BeforeTargets=\"_LoadRestoreGraphEntryPoints;Build;Rebuild;Clean;Publish\"");
        text.AppendLine("          Condition=\"Exists('$(MSBuildThisFileDirectory)$(SolutionName).csproj')\">");
        text.AppendLine("    <ItemGroup>");
        text.AppendLine("      <ProjectReference Remove=\"@(ProjectReference)\" Condition=\"!Exists('%(ProjectReference.FullPath)')\" />");
        text.AppendLine("    </ItemGroup>");
        text.AppendLine("  </Target>");
        text.AppendLine();
        text.AppendLine("</Project>");
        return text.ToString();
    }

    /// <summary>
    /// A path as one written from a folder, with forward slashes, climbing out of it with <c>..</c>
    /// where it is not under it; whole where the two share no root, as two drives do.
    /// </summary>
    private static string Relative(string folder, string path)
    {
        string[] from = Path.GetFullPath(folder).TrimEnd('/', '\\').Split('/', '\\');
        string[] to = Path.GetFullPath(path).Split('/', '\\');
        StringComparison compare = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        int same = 0;
        while (same < from.Length && same < to.Length && string.Equals(from[same], to[same], compare))
        {
            same++;
        }

        return same == 0
            ? Path.GetFullPath(path).Replace('\\', '/')
            : string.Join("/", Enumerable.Repeat("..", from.Length - same).Concat(to.Skip(same)));
    }

    /// <summary>Writes a file only where what is there differs, so a build that changes nothing changes no file.</summary>
    private static void WriteIfChanged(string path, string text)
    {
        if (File.Exists(path) && File.ReadAllText(path) == text)
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }

    /// <summary>An id as the engine has one: dotted words of lowercase letters, digits and hyphens, each a letter first, two or more.</summary>
    private static bool IsId(string id)
    {
        string[] words = id.Split('.');
        return words.Length >= 2 && words.All(word =>
            word.Length > 0
            && word[0] >= 'a' && word[0] <= 'z'
            && word.All(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-'));
    }

    /// <summary>The namespace an id spells: each word's parts between hyphens capitalized and joined, acme.fx-pack is Acme.FxPack.</summary>
    private static string DefaultNamespace(string id) =>
        string.Join(".", id.Split('.').Select(word => string.Concat(word.Split('-')
            .Where(part => part.Length > 0)
            .Select(part => char.ToUpperInvariant(part[0]) + part.Substring(1)))));

    /// <summary>Whether a name is a C# namespace: dotted identifiers, each a letter or an underscore first.</summary>
    private static bool IsNamespace(string name) =>
        name.Split('.').All(part =>
            part.Length > 0
            && (char.IsLetter(part[0]) || part[0] == '_')
            && part.All(c => char.IsLetterOrDigit(c) || c == '_'));

    /// <summary>Whether a name is a NuGet package's id: letters, digits, underscores, dots and hyphens, a letter, digit or underscore first, a hundred at most.</summary>
    private static bool IsNuGetId(string id) =>
        id.Length > 0 && id.Length <= 100
        && (char.IsLetterOrDigit(id[0]) || id[0] == '_')
        && id.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '.' || c == '-');

    /// <summary>
    /// Whether a version is one exact version as NuGet writes it: two to four numbers, then a
    /// pre-release label after a hyphen and build metadata after a plus, if any - 13.0.3,
    /// 2.0.0-beta.1 - and no range, [1.0,2.0), nor a floating one, 13.*.
    /// </summary>
    private static bool IsExactVersion(string version)
    {
        string core = version;
        int plus = core.IndexOf('+');
        if (plus >= 0)
        {
            if (!IsLabel(core.Substring(plus + 1)))
            {
                return false;
            }

            core = core.Substring(0, plus);
        }

        int hyphen = core.IndexOf('-');
        if (hyphen >= 0)
        {
            if (!IsLabel(core.Substring(hyphen + 1)))
            {
                return false;
            }

            core = core.Substring(0, hyphen);
        }

        string[] numbers = core.Split('.');
        return numbers.Length >= 2 && numbers.Length <= 4 && numbers.All(number => number.Length > 0 && number.All(c => c >= '0' && c <= '9'));
    }

    /// <summary>Whether a name is a Java package's: dotted words of letters, digits and underscores, each a letter or an underscore first.</summary>
    private static bool IsJavaPackage(string name) =>
        name.Split('.').All(part =>
            part.Length > 0
            && ((part[0] >= 'a' && part[0] <= 'z') || (part[0] >= 'A' && part[0] <= 'Z') || part[0] == '_')
            && part.All(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_'));

    /// <summary>Whether a name is a framework's, as Apple's SDK names them and a linker takes them: a word of letters, digits and underscores, a letter first.</summary>
    private static bool IsFramework(string name) =>
        name.Length > 0
        && ((name[0] >= 'a' && name[0] <= 'z') || (name[0] >= 'A' && name[0] <= 'Z'))
        && name.All(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_');

    /// <summary>
    /// Whether a library is one Maven library at one exact version: group:name:version, each of
    /// letters, digits, dots, hyphens and underscores, and no range, [1.0,2.0), nor a dynamic
    /// version, 8.+ or latest.release.
    /// </summary>
    private static bool IsMavenLibrary(string coordinate)
    {
        string[] parts = coordinate.Split(':');
        return parts.Length == 3
            && parts.All(part => part.Length > 0 && part.All(c => char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_'))
            && char.IsDigit(parts[2][0])
            && !parts[2].StartsWith("latest.", StringComparison.Ordinal);
    }

    /// <summary>
    /// Whether a Swift package's URL can be written into Package.swift as it is: https, ssh or a
    /// file's, with no quote, backslash or white space in it.
    /// </summary>
    private static bool IsSwiftPackageUrl(string url) =>
        (url.StartsWith("https://", StringComparison.Ordinal) || url.StartsWith("ssh://", StringComparison.Ordinal) || url.StartsWith("git@", StringComparison.Ordinal) || url.StartsWith("file://", StringComparison.Ordinal))
        && url.All(c => c > ' ' && c != '"' && c != '\\' && c < 127);

    /// <summary>Whether a name is a Swift type's: identifiers of letters, digits and underscores, not starting with a digit, a dot between a type and one inside it.</summary>
    private static bool IsSwiftType(string name) =>
        name.Split('.').All(part => part.Length > 0 && !(part[0] >= '0' && part[0] <= '9') && part.All(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_'));

    /// <summary>Whether a name is a Swift package product's: letters, digits, underscores, hyphens and dots.</summary>
    private static bool IsSwiftProduct(string name) =>
        name.Length > 0 && name.All(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '.');

    /// <summary>Whether a version is one Swift Package Manager takes as exact: major.minor.patch, a pre-release label after a hyphen if any.</summary>
    private static bool IsSwiftVersion(string version) =>
        IsExactVersion(version) && version.Split('-', '+')[0].Split('.').Length == 3;

    /// <summary>A pre-release label or build metadata: dotted words of letters, digits and hyphens.</summary>
    private static bool IsLabel(string label) =>
        label.Split('.').All(part => part.Length > 0 && part.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '-'));

    private sealed class PackageCode
    {
        public PackageCode(string manifest, string folder, string id, string space, List<string> needs, List<KeyValuePair<string, string>> nuget, string androidNamespace, List<string> maven, List<string> frameworks, List<SwiftPackage> swiftPackages, string iosDelegate)
        {
            SwiftPackages = swiftPackages;
            Delegate = iosDelegate;
            Manifest = manifest;
            Folder = folder;
            Id = id;
            Namespace = space;
            Needs = needs;
            NuGet = nuget;
            AndroidNamespace = androidNamespace;
            Maven = maven;
            Frameworks = frameworks;
        }

        /// <summary>The NuGet packages its code uses, each by its id and its version.</summary>
        public List<KeyValuePair<string, string>> NuGet { get; }

        /// <summary>The Java package its Android module is built in.</summary>
        public string AndroidNamespace { get; }

        /// <summary>The Maven libraries its Android code uses: group:name:version.</summary>
        public List<string> Maven { get; }

        /// <summary>Whether it has Android code: an <c>android</c> folder, or Maven libraries its Java uses.</summary>
        public bool HasAndroid => Maven.Count > 0 || Directory.Exists(Path.Combine(Folder, "android"));

        /// <summary>The system frameworks the app links for its iOS code: AudioToolbox.</summary>
        public List<string> Frameworks { get; }

        /// <summary>
        /// The Swift module its iOS code is compiled as: its namespace without the dots, Acme.Billing's
        /// AcmeBilling, a Swift module's name being one word.
        /// </summary>
        public string SwiftModule => Namespace.Replace(".", "");

        /// <summary>The Swift packages its iOS code uses.</summary>
        public List<SwiftPackage> SwiftPackages { get; }

        /// <summary>The class of its Swift the app's and its scene's delegate callbacks are handed to, PushDelegate; empty for none.</summary>
        public string Delegate { get; }

        /// <summary>
        /// Whether it has iOS code: Swift in <c>ios/swift</c>, frameworks or Swift packages its
        /// manifest names, or frameworks it carries in <c>ios/frameworks</c>.
        /// </summary>
        public bool HasIOS => Frameworks.Count > 0 || HasSwift;

        /// <summary>Whether it has a Swift module to build: Swift of its own, Swift packages its Swift uses, or frameworks it carries.</summary>
        public bool HasSwift =>
            SwiftPackages.Count > 0
            || (Directory.Exists(Path.Combine(Folder, "ios", "swift")) && Directory.EnumerateFiles(Path.Combine(Folder, "ios", "swift"), "*.swift", SearchOption.AllDirectories).Any())
            || (Directory.Exists(Path.Combine(Folder, "ios", "frameworks")) && Directory.EnumerateDirectories(Path.Combine(Folder, "ios", "frameworks"), "*.xcframework").Any());

        public string Manifest { get; }

        public string Folder { get; }

        public string Id { get; }

        public string Namespace { get; }

        public List<string> Needs { get; }
    }

    /// <summary>
    /// JSON read into objects - a Dictionary for an object, a List for an array, a string, a double,
    /// a bool, null - enough for a manifest; a FormatException saying where it is not JSON.
    /// </summary>
    private sealed class Json
    {
        private readonly string _text;
        private int _at;

        public Json(string text) => _text = text;

        public object? Document()
        {
            object? value = Value();
            Space();
            if (_at < _text.Length)
            {
                throw Wrong("more after the end");
            }

            return value;
        }

        private object? Value()
        {
            Space();
            if (_at >= _text.Length)
            {
                throw Wrong("it ends too soon");
            }

            char c = _text[_at];
            if (c == '{')
            {
                return Object();
            }

            if (c == '[')
            {
                return Array();
            }

            if (c == '"')
            {
                return Text();
            }

            if (Word("true"))
            {
                return true;
            }

            if (Word("false"))
            {
                return false;
            }

            if (Word("null"))
            {
                return null;
            }

            return Number();
        }

        private Dictionary<string, object?> Object()
        {
            var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
            _at++;
            Space();
            if (Take('}'))
            {
                return fields;
            }

            do
            {
                Space();
                if (_at >= _text.Length || _text[_at] != '"')
                {
                    throw Wrong("a field's name is a string");
                }

                string name = Text();
                Space();
                if (!Take(':'))
                {
                    throw Wrong("a ':' after a field's name");
                }

                fields[name] = Value();
                Space();
            }
            while (Take(','));

            if (!Take('}'))
            {
                throw Wrong("a ',' or a '}'");
            }

            return fields;
        }

        private List<object?> Array()
        {
            var items = new List<object?>();
            _at++;
            Space();
            if (Take(']'))
            {
                return items;
            }

            do
            {
                items.Add(Value());
                Space();
            }
            while (Take(','));

            if (!Take(']'))
            {
                throw Wrong("a ',' or a ']'");
            }

            return items;
        }

        private string Text()
        {
            var text = new StringBuilder();
            _at++;
            while (_at < _text.Length)
            {
                char c = _text[_at++];
                if (c == '"')
                {
                    return text.ToString();
                }

                if (c != '\\')
                {
                    text.Append(c);
                    continue;
                }

                if (_at >= _text.Length)
                {
                    break;
                }

                char escaped = _text[_at++];
                switch (escaped)
                {
                    case 'n': text.Append('\n'); break;
                    case 't': text.Append('\t'); break;
                    case 'r': text.Append('\r'); break;
                    case 'b': text.Append('\b'); break;
                    case 'f': text.Append('\f'); break;
                    case 'u':
                        if (_at + 4 > _text.Length)
                        {
                            throw Wrong("four hex digits");
                        }

                        text.Append((char)Convert.ToInt32(_text.Substring(_at, 4), 16));
                        _at += 4;
                        break;
                    default: text.Append(escaped); break;
                }
            }

            throw Wrong("a string that ends");
        }

        private double Number()
        {
            int start = _at;
            while (_at < _text.Length && "+-0123456789.eE".IndexOf(_text[_at]) >= 0)
            {
                _at++;
            }

            if (_at == start || !double.TryParse(_text.Substring(start, _at - start), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double number))
            {
                throw Wrong("a value");
            }

            return number;
        }

        private bool Word(string word)
        {
            if (string.CompareOrdinal(_text, _at, word, 0, word.Length) != 0)
            {
                return false;
            }

            _at += word.Length;
            return true;
        }

        private bool Take(char c)
        {
            if (_at < _text.Length && _text[_at] == c)
            {
                _at++;
                return true;
            }

            return false;
        }

        private void Space()
        {
            while (_at < _text.Length && char.IsWhiteSpace(_text[_at]))
            {
                _at++;
            }

            // A byte order mark, which an editor on Windows may have put first.
            if (_at == 0 && _text.Length > 0 && _text[0] == (char)0xFEFF)
            {
                _at++;
                Space();
            }
        }

        private FormatException Wrong(string wanted) => new FormatException("at character " + _at + ": " + wanted);
    }

    /// <summary>A Swift package a package's iOS code uses: where it is, its exact version, and the products its Swift imports.</summary>
    private sealed class SwiftPackage
    {
        public SwiftPackage(string url, string version, List<string> products)
        {
            Url = url;
            Version = version;
            Products = products;
        }

        public string Url { get; }

        public string Version { get; }

        public List<string> Products { get; }

        /// <summary>What tells two URLs of one package apart from another's: a trailing / or .git does not.</summary>
        public static string Key(string url)
        {
            string key = url.TrimEnd('/');
            return key.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? key.Substring(0, key.Length - 4) : key;
        }
    }
}
