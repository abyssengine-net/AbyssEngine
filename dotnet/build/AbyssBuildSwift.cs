#nullable enable

// What Abyss.IOS.targets runs to build a game's packages' Swift for iOS: one Swift package of them
// all, written under the game's obj, a target each package's module (AcmeBilling) of its own Swift
// and the Swift the engine wrote for its [SwiftImport] methods, depending on the Swift packages its
// package.json names and the .xcframeworks it carries; built by Swift Package Manager into one static
// library, libAbyssSwift.a, with the frameworks it needs beside it. What the app carries of those
// frameworks, and the resource bundles Swift packages have, are made ready in a folder of their own,
// which the editor moves into the app (IOSBundle.Make). Compiled by MSBuild's RoslynCodeTaskFactory
// as the build starts, against .NET Standard.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

public sealed class AbyssBuildSwift : Task
{
    /// <summary>What the library of every module is called, and the Swift package of them.</summary>
    private const string Library = "AbyssSwift";

    /// <summary>The target of the app's delegates, which no package's module is named, as no namespace starts with two underscores.</summary>
    private const string DelegatesTarget = "__AbyssApp";

    /// <summary>What a framework copied into the app keeps out: what only compiling against it reads.</summary>
    private static readonly string[] LeftOut = { "Headers", "PrivateHeaders", "Modules", "_CodeSignature" };

    /// <summary>The modules: each package's, by its Swift module's name, with its Package folder and Id, Glue, the Swift written for it, where there is any, and the Delegate class its package.json names, if any.</summary>
    [Required]
    public ITaskItem[] Modules { get; set; } = Array.Empty<ITaskItem>();

    /// <summary>The Swift packages the modules use: AbyssWritePackageProjects' IOSSwiftPackages, by URL, each with the Module, Version and Products.</summary>
    public ITaskItem[] Packages { get; set; } = Array.Empty<ITaskItem>();

    /// <summary>The folder the Swift package is written and built in, under the game's obj.</summary>
    [Required]
    public string Folder { get; set; } = "";

    /// <summary>The SDK it is built with: iphoneos, or iphonesimulator.</summary>
    [Required]
    public string Sdk { get; set; } = "";

    /// <summary>What it is built for: arm64-apple-ios18.0, with -simulator for the Simulator.</summary>
    [Required]
    public string Triple { get; set; } = "";

    /// <summary>The folder what the app carries is made ready in: its Frameworks, and the resource bundles at its top.</summary>
    [Required]
    public string Embed { get; set; } = "";

    /// <summary>The Swift of the app's delegates, ios/AbyssDelegates.swift, which hand UIKit's callbacks on to the packages' delegates.</summary>
    [Required]
    public string Delegates { get; set; } = "";

    /// <summary>Whether the library has the app's delegates, which a package's delegate is given to: the linker is to keep them.</summary>
    [Output]
    public bool Delegated { get; set; }

    /// <summary>The library of every module, to link; empty where there are no modules.</summary>
    [Output]
    public string Built { get; set; } = "";

    /// <summary>The folder the frameworks were built into, for the linker to look in.</summary>
    [Output]
    public string FrameworkFolder { get; set; } = "";

    /// <summary>
    /// Xcode's own Swift libraries for the SDK, for the linker to look in: the compatibility
    /// libraries Swift built for an older iOS than the app's asks for, which a Swift package that
    /// says it runs on iOS 12 is built for; no Swift runtime, which the system's is.
    /// </summary>
    [Output]
    public string SwiftLibraries { get; set; } = "";

    /// <summary>Each framework the modules use, by its name, Dynamic where the app loads it rather than having it linked in.</summary>
    [Output]
    public ITaskItem[] Frameworks { get; set; } = Array.Empty<ITaskItem>();

    public override bool Execute()
    {
        // What the app carries is made again each build, so nothing from a build before stays in it.
        if (Directory.Exists(Embed))
        {
            Directory.Delete(Embed, recursive: true);
        }

        if (Modules.Length == 0)
        {
            return true;
        }

        string package = Path.Combine(Folder, "package");
        var copies = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!Write(package, copies))
        {
            return false;
        }

        string? sdkPath = Run("xcrun", new[] { "--sdk", Sdk, "--show-sdk-path" }, out string sdkSaid);
        if (sdkPath == null)
        {
            Log.LogError("The iOS SDK, {0}, could not be found by xcrun: {1}", Sdk, sdkSaid.Trim());
            return false;
        }

        // Swift 5's language mode, whatever the newest Swift's is (Package.swift's tools version), so
        // a package compiles the same with a later Xcode; swiftc's errors one to a line.
        // The iOS SDK given to swift build alone: Package.swift is compiled for this Mac, with its own
        // SDK, which xcrun --sdk would name for the whole run in SDKROOT.
        string[] arguments =
        {
            "swift", "build", "-c", "release", "--triple", Triple, "--sdk", sdkPath.Trim(),
            "--package-path", package, "--scratch-path", Path.Combine(Folder, "build"),
            "-Xswiftc", "-diagnostic-style", "-Xswiftc", "llvm",
        };
        Log.LogMessage(MessageImportance.High, "abyss: swift build, the Swift modules {0} for {1}", string.Join(", ", Modules.Select(module => module.ItemSpec)), Triple);
        int exit = Stream("xcrun", arguments, line => Said(line, package, copies), out List<string> refusals);
        if (exit != 0)
        {
            // Swift Package Manager's own errors, such as a package it could not fetch, where no
            // compiler error said why.
            if (!Log.HasLoggedErrors)
            {
                foreach (string refusal in refusals.DefaultIfEmpty($"swift build failed ({exit})"))
                {
                    Log.LogError(refusal);
                }
            }

            return false;
        }

        string? bin = Run("xcrun", arguments.Concat(new[] { "--show-bin-path" }).ToArray(), out string binSaid);
        if (bin == null || !File.Exists(Path.Combine(bin.Trim(), "lib" + Library + ".a")))
        {
            Log.LogError("swift build left no lib{0}.a: {1}", Library, binSaid.Trim());
            return false;
        }

        FrameworkFolder = bin.Trim();
        string? swift = Run("xcrun", new[] { "--find", "swift" }, out _);
        if (swift != null)
        {
            SwiftLibraries = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(swift.Trim())!)!, "lib", "swift", Sdk);
        }

        Built = Path.Combine(FrameworkFolder, "lib" + Library + ".a");
        var frameworks = new List<ITaskItem>();
        foreach (string framework in Directory.GetDirectories(FrameworkFolder, "*.framework").OrderBy(path => path, StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(framework);
            bool dynamic = IsDynamic(Path.Combine(framework, name));
            if (!Copy(framework, Path.Combine(Embed, "Frameworks", name + ".framework"), name, dynamic))
            {
                return false;
            }

            var item = new TaskItem(name);
            item.SetMetadata("Dynamic", dynamic ? "true" : "false");
            frameworks.Add(item);
        }

        // Resources of the Swift packages, which their code finds in the app's own folder.
        foreach (string bundle in Directory.GetDirectories(FrameworkFolder, "*.bundle"))
        {
            CopyFolder(bundle, Path.Combine(Embed, Path.GetFileName(bundle)), LeftOut);
        }

        Frameworks = frameworks.ToArray();
        return !Log.HasLoggedErrors;
    }

    /// <summary>
    /// Writes the Swift package of the modules into <paramref name="package"/>: each module's Swift
    /// copied into Sources/<c>Module</c>, a copy rewritten only where it changed, so Swift Package
    /// Manager builds again only what did; the .xcframeworks a package carries linked from Binaries;
    /// and Package.swift. <paramref name="copies"/> is told where each copy came from.
    /// </summary>
    private bool Write(string package, Dictionary<string, string> copies)
    {
        var targets = new StringBuilder();
        var binaries = new StringBuilder();
        var dependencies = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var binaryOf = new Dictionary<string, string>(StringComparer.Ordinal);
        string sources = Path.Combine(package, "Sources");
        Directory.CreateDirectory(sources);
        ITaskItem[] delegating = Modules.Where(module => module.GetMetadata("Delegate").Length > 0).ToArray();
        foreach (string stale in Directory.GetDirectories(sources).Where(folder => !Modules.Any(module => module.ItemSpec == Path.GetFileName(folder)) && !(delegating.Length > 0 && Path.GetFileName(folder) == DelegatesTarget)))
        {
            Directory.Delete(stale, recursive: true);
        }

        foreach (ITaskItem module in Modules)
        {
            string name = module.ItemSpec;
            string folder = module.GetMetadata("Package");
            string into = Path.Combine(sources, name);
            var kept = new HashSet<string>(StringComparer.Ordinal);
            string swift = Path.Combine(folder, "ios", "swift");
            if (Directory.Exists(swift))
            {
                foreach (string file in Directory.GetFiles(swift, "*.swift", SearchOption.AllDirectories))
                {
                    string copy = Path.Combine(into, file.Substring(swift.Length).TrimStart(Path.DirectorySeparatorChar));
                    CopyIfChanged(file, copy);
                    kept.Add(copy);
                    copies[copy] = file;
                }
            }

            string glue = module.GetMetadata("Glue");
            if (glue.Length > 0 && File.Exists(glue))
            {
                string copy = Path.Combine(into, Path.GetFileName(glue));
                CopyIfChanged(glue, copy);
                kept.Add(copy);
                copies[copy] = glue;
            }

            // What makes the delegate its package names, for the app's delegate to hand UIKit's
            // callbacks on to: in its own module, where the class need not be public.
            string delegateType = module.GetMetadata("Delegate");
            if (delegateType.Length > 0)
            {
                string maker = Path.Combine(into, "__AbyssDelegate.swift");
                WriteIfChanged(maker,
                    "// Written by the engine's build: the delegate " + module.GetMetadata("Id") + "'s package.json names, an NSObject that is a\n"
                    + "// UIApplicationDelegate, a UIWindowSceneDelegate or both, made for the app's delegate to hand UIKit's\n"
                    + "// callbacks on to.\n"
                    + "import Foundation\n\n"
                    + "@MainActor\n"
                    + "public func " + MakerOf(name) + "() -> NSObject {\n"
                    + "    " + delegateType + "()\n"
                    + "}\n");
                kept.Add(maker);
            }

            // A target needs a source: one whose package has only Swift packages or frameworks to link.
            if (kept.Count == 0)
            {
                string empty = Path.Combine(into, "__AbyssLinked.swift");
                WriteIfChanged(empty, "// The Swift packages and frameworks " + module.GetMetadata("Id") + " links, which it has no Swift of its own to call.\n");
                kept.Add(empty);
            }

            if (Directory.Exists(into))
            {
                foreach (string file in Directory.GetFiles(into, "*", SearchOption.AllDirectories).Where(file => !kept.Contains(file)))
                {
                    File.Delete(file);
                }
            }

            var needs = new List<string>();
            foreach (ITaskItem used in Packages.Where(used => used.GetMetadata("Module") == name))
            {
                string identity = Identity(used.ItemSpec);
                dependencies[identity] = $"        .package(url: \"{used.ItemSpec}\", exact: \"{used.GetMetadata("Version")}\"),";
                needs.AddRange(used.GetMetadata("Products").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Select(product => $".product(name: \"{product}\", package: \"{identity}\")"));
            }

            string carried = Path.Combine(folder, "ios", "frameworks");
            if (Directory.Exists(carried))
            {
                foreach (string xcframework in Directory.GetDirectories(carried, "*.xcframework").OrderBy(path => path, StringComparer.Ordinal))
                {
                    string binary = Path.GetFileNameWithoutExtension(xcframework);
                    if (binaryOf.TryGetValue(binary, out string? other))
                    {
                        Log.LogError("{0} and {1} each carry {2}.xcframework, which the app can link once: leave it in one of them", other, module.GetMetadata("Id"), binary);
                        return false;
                    }

                    binaryOf[binary] = module.GetMetadata("Id");
                    string link = Path.Combine(package, "Binaries", binary + ".xcframework");
                    Directory.CreateDirectory(Path.GetDirectoryName(link)!);
                    if (Run("/bin/ln", new[] { "-sfn", xcframework, link }, out string linkSaid) == null)
                    {
                        Log.LogError("{0}.xcframework could not be linked into the Swift package: {1}", binary, linkSaid.Trim());
                        return false;
                    }

                    binaries.AppendLine($"        .binaryTarget(name: \"{binary}\", path: \"Binaries/{binary}.xcframework\"),");
                    needs.Add($".target(name: \"{binary}\")");
                }
            }

            // Each file a library's, with no top-level code, whatever it is named.
            targets.AppendLine($"        .target(name: \"{name}\", dependencies: [{string.Join(", ", needs)}], path: \"Sources/{name}\", swiftSettings: [.unsafeFlags([\"-parse-as-library\"])]),");
        }

        // The app's delegate and its scene's, depending on the modules of the delegates they hand
        // UIKit's callbacks on to.
        Delegated = delegating.Length > 0;
        if (Delegated)
        {
            // As a Windows checkout may have its lines end.
            string written = File.ReadAllText(Delegates).Replace("\r\n", "\n")
                .Replace("//abyss:imports\n", string.Concat(delegating.Select(module => "import " + module.ItemSpec + "\n")))
                .Replace("//abyss:delegates\n", string.Concat(delegating.Select(module => "            " + MakerOf(module.ItemSpec) + "(),\n")));
            string folder = Path.Combine(sources, DelegatesTarget);
            string file = Path.Combine(folder, "AbyssDelegates.swift");
            WriteIfChanged(file, written);
            targets.AppendLine($"        .target(name: \"{DelegatesTarget}\", dependencies: [{string.Join(", ", delegating.Select(module => $"\"{module.ItemSpec}\""))}], path: \"Sources/{DelegatesTarget}\", swiftSettings: [.unsafeFlags([\"-parse-as-library\"])]),");
        }

        IEnumerable<string> products = Modules.Select(module => module.ItemSpec).Concat(Delegated ? new[] { DelegatesTarget } : Array.Empty<string>());
        string manifest = "// swift-tools-version:5.9\n"
            + "// Written by the engine's build (dotnet/build/AbyssBuildSwift.cs) of the game's packages' Swift; written again each build.\n"
            + "import PackageDescription\n\n"
            + "let package = Package(\n"
            + $"    name: \"{Library}\",\n"
            + $"    platforms: [.iOS(\"{Triple.Substring(Triple.IndexOf("ios", StringComparison.Ordinal) + 3).Replace("-simulator", "")}\")],\n"
            + $"    products: [.library(name: \"{Library}\", type: .static, targets: [{string.Join(", ", products.Select(target => $"\"{target}\""))}])],\n"
            + "    dependencies: [\n" + string.Concat(dependencies.Values.Select(line => line + "\n")) + "    ],\n"
            + "    targets: [\n" + targets + binaries + "    ]\n"
            + ")\n";
        WriteIfChanged(Path.Combine(package, "Package.swift"), manifest);
        return true;
    }

    /// <summary>The function of a module that makes the delegate its package names: unique to the module, which every one imports into the app's delegates.</summary>
    private static string MakerOf(string module) => "__abyssDelegateOf" + module;

    /// <summary>Says a line of swift build's: a compiler's error, of a copy said as of the file it was copied from, as the build's error; the rest as messages.</summary>
    private void Said(string line, string package, Dictionary<string, string> copies)
    {
        // Swift Package Manager colors the compiler's lines whatever swiftc is told.
        string said = System.Text.RegularExpressions.Regex.Replace(line, "\u001b\\[[0-9;]*m", "");
        foreach (KeyValuePair<string, string> copy in copies)
        {
            // Swift says a file by its path with /tmp, /var and the like resolved: /private/tmp.
            foreach (string path in new[] { copy.Key, "/private" + copy.Key })
            {
                if (said.StartsWith(path + ":", StringComparison.Ordinal))
                {
                    said = copy.Value + said.Substring(path.Length);
                }
            }
        }

        if (said.Contains(": error: "))
        {
            Log.LogError(said);
        }
        else
        {
            Log.LogMessage(MessageImportance.Low, said);
        }
    }

    /// <summary>Copies a framework into what the app carries, as Xcode embeds one: what only compiling reads left out; a static one's library left out too, as it is linked in, with a library of nothing in its place, which keeps its bundle one iOS takes.</summary>
    private bool Copy(string framework, string into, string name, bool dynamic)
    {
        CopyFolder(framework, into, dynamic ? LeftOut : LeftOut.Concat(new[] { name }).ToArray());
        if (dynamic)
        {
            return true;
        }

        // An empty library for an iOS no device runs, 100.0, which nothing loads; ad hoc signed, as
        // the app is signed over it.
        string target = Triple.EndsWith("-simulator", StringComparison.Ordinal) ? "arm64-apple-ios100.0-simulator" : "arm64-apple-ios100.0";
        string empty = Path.Combine(Folder, "stub.o");
        string? compiled = Run("xcrun", new[] { "--sdk", Sdk, "clang", "-x", "c", "-c", "/dev/null", "-target", target, "-o", empty }, out string compileSaid);
        string? linked = compiled == null ? null : Run("xcrun", new[] { "--sdk", Sdk, "clang", "-dynamiclib", "-Xlinker", "-adhoc_codesign", "-target", target, "-install_name", $"@rpath/{name}.framework/{name}", "-o", Path.Combine(into, name), empty }, out compileSaid);
        if (linked == null)
        {
            Log.LogError("{0}.framework could not be made ready for the app, as its stand-in library could not be built: {1}", name, compileSaid.Trim());
            return false;
        }

        return true;
    }

    /// <summary>Whether a framework's library is one the app loads: a Mach-O dynamic library, rather than an archive linked in.</summary>
    private static bool IsDynamic(string library)
    {
        if (!File.Exists(library))
        {
            return false;
        }

        using var read = new BinaryReader(File.OpenRead(library));
        byte[] head = read.ReadBytes(24);
        if (head.Length < 16)
        {
            return false;
        }

        // A universal one (<mach-o/fat.h>), big-endian: its magic, how many architectures, then the
        // first one's CPU type and subtype, and at byte 16 the offset its library starts at - 4 bytes,
        // or 8 in a 64-bit header (FAT_MAGIC_64).
        if (head[0] == 0xCA && head[1] == 0xFE && head[2] == 0xBA && (head[3] == 0xBE || head[3] == 0xBF) && head.Length == 24)
        {
            long offset = 0;
            for (int at = 16; at < (head[3] == 0xBE ? 20 : 24); at++)
            {
                offset = (offset << 8) | head[at];
            }

            read.BaseStream.Seek(offset, SeekOrigin.Begin);
            head = read.ReadBytes(16);
            if (head.Length < 16)
            {
                return false;
            }
        }

        // A 64-bit Mach-O, little-endian, whose file type is a dynamic library (MH_DYLIB, 6).
        return head[0] == 0xCF && head[1] == 0xFA && head[2] == 0xED && head[3] == 0xFE && head[12] == 6;
    }

    /// <summary>A Swift package's identity, as Swift Package Manager names it by its URL: the last part, without .git.</summary>
    private static string Identity(string url)
    {
        string last = url.TrimEnd('/');
        last = last.Substring(Math.Max(last.LastIndexOf('/'), last.LastIndexOf(':')) + 1);
        return (last.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? last.Substring(0, last.Length - 4) : last).ToLowerInvariant();
    }

    private static void CopyFolder(string from, string into, string[] leftOut)
    {
        Directory.CreateDirectory(into);
        foreach (string entry in Directory.GetFileSystemEntries(from))
        {
            string name = Path.GetFileName(entry);
            if (leftOut.Contains(name) || name.EndsWith(".tbd", StringComparison.Ordinal))
            {
                continue;
            }

            if (Directory.Exists(entry))
            {
                CopyFolder(entry, Path.Combine(into, name), Array.Empty<string>());
            }
            else
            {
                File.Copy(entry, Path.Combine(into, name), overwrite: true);
            }
        }
    }

    private static void CopyIfChanged(string from, string to)
    {
        byte[] bytes = File.ReadAllBytes(from);
        if (File.Exists(to) && File.ReadAllBytes(to).SequenceEqual(bytes))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.WriteAllBytes(to, bytes);
    }

    private static void WriteIfChanged(string path, string text)
    {
        if (File.Exists(path) && File.ReadAllText(path) == text)
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /// <summary>Runs a tool to its end; what it wrote to its output where it exited 0, else null, <paramref name="said"/> holding both its outputs.</summary>
    private static string? Run(string tool, string[] arguments, out string said)
    {
        ProcessStartInfo start = Started(tool, arguments);
        using Process process = Process.Start(start)!;
        System.Threading.Tasks.Task<string> errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        said = output + errors.Result;
        return process.ExitCode == 0 ? output : null;
    }

    /// <summary>Runs a tool to its end, each line it writes told to <paramref name="line"/> as it comes; <paramref name="refusals"/> holds its lines that start error:.</summary>
    private static int Stream(string tool, string[] arguments, Action<string> line, out List<string> refusals)
    {
        ProcessStartInfo start = Started(tool, arguments);
        var lines = new List<string>();
        var refused = new List<string>();
        using Process process = Process.Start(start)!;
        process.OutputDataReceived += (_, data) => { if (data.Data != null) { lock (lines) { lines.Add(data.Data); } } };
        process.ErrorDataReceived += (_, data) => { if (data.Data != null) { lock (lines) { lines.Add(data.Data); } } };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit();

        // Said on this thread, as a task's log is, once the tool is over.
        foreach (string each in lines)
        {
            line(each);
            if (each.StartsWith("error: ", StringComparison.Ordinal) && !each.StartsWith("error: SwiftCompile", StringComparison.Ordinal))
            {
                refused.Add(each);
            }
        }

        refusals = refused;
        return process.ExitCode;
    }

    /// <summary>How a tool is started: its outputs read, and no SDKROOT from the build, which would name an SDK for all it runs.</summary>
    private static ProcessStartInfo Started(string tool, string[] arguments)
    {
        var start = new ProcessStartInfo(tool, Quoted(arguments)) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment.Remove("SDKROOT");
        return start;
    }

    private static string Quoted(IEnumerable<string> arguments) =>
        string.Join(" ", arguments.Select(argument => argument.Length > 0 && argument.All(c => char.IsLetterOrDigit(c) || "-_./=:@,+".IndexOf(c) >= 0) ? argument : "\"" + argument.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""));
}
