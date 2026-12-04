#nullable enable

// What Abyss.IOS.targets runs before it compiles a game's packages' Swift: takes the Swift half of each
// package's [SwiftImport] methods, which the engine's source generator writes as text in a comment of
// SwiftGlue.g.cs (dotnet/src/Abyss.SourceGenerators/SwiftGenerator.cs), from where the compiler wrote
// the package's generated sources (Abyss.Package.targets), and writes it as a Swift file of the
// package's module. Compiled by MSBuild's RoslynCodeTaskFactory as the build starts, against .NET
// Standard.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

public sealed class AbyssWriteSwiftGlue : Task
{
    /// <summary>Where SwiftGlue.g.cs is, under a package's generated sources.</summary>
    private const string Written = "abyss-generated/Abyss.SourceGenerators/Abyss.SourceGenerators.SwiftGenerator/SwiftGlue.g.cs";

    /// <summary>Where the Swift starts in it and where it ends: SwiftGenerator's GlueStart and GlueEnd.</summary>
    private const string Start = "/*abyss:swift";
    private const string End = "abyss:swift*/";

    /// <summary>The packages with iOS code: AbyssWritePackageProjects' IOS, each with its Id and its Swift Module.</summary>
    [Required]
    public ITaskItem[] Packages { get; set; } = Array.Empty<ITaskItem>();

    /// <summary>Where each package is built to, a folder each by its id: the game's obj/packages.</summary>
    [Required]
    public string Generated { get; set; } = "";

    /// <summary>Where the modules are compiled, a folder each by its module, for the Swift written.</summary>
    [Required]
    public string Into { get; set; } = "";

    /// <summary>Each Swift file written, with the Module it is of; none for a package whose methods call no Swift.</summary>
    [Output]
    public ITaskItem[] Glue { get; set; } = Array.Empty<ITaskItem>();

    public override bool Execute()
    {
        var glue = new List<ITaskItem>();
        foreach (ITaskItem package in Packages)
        {
            string module = package.GetMetadata("Module");
            string source = Path.Combine(Generated, package.GetMetadata("Id"), "obj", Written.Replace('/', Path.DirectorySeparatorChar));
            string file = Path.Combine(Into, module, "__AbyssGlue.swift");
            string swift = File.Exists(source) ? Between(File.ReadAllText(source)) : "";

            // One that calls no Swift, or no longer does: nothing of it compiled, nor left from before.
            if (swift.Trim().Length == 0)
            {
                if (File.Exists(file))
                {
                    File.Delete(file);
                }

                continue;
            }

            // Written only where it changed, so its module is not compiled again for nothing.
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            if (!File.Exists(file) || File.ReadAllText(file) != swift)
            {
                File.WriteAllText(file, swift, new UTF8Encoding(false));
            }

            var item = new TaskItem(file);
            item.SetMetadata("Module", module);
            glue.Add(item);
        }

        Glue = glue.ToArray();
        return true;
    }

    /// <summary>What is between the marks; nothing where they are not both there.</summary>
    private static string Between(string text)
    {
        int start = text.IndexOf(Start, StringComparison.Ordinal);
        int end = start < 0 ? -1 : text.IndexOf(End, start, StringComparison.Ordinal);
        if (start < 0 || end < 0)
        {
            return "";
        }

        start += Start.Length;
        if (start < text.Length && text[start] == '\n')
        {
            start++;
        }

        return text.Substring(start, end - start);
    }
}
