#nullable enable

// What Abyss.Game.targets runs before a game is compiled: writes the game's keys - Addresses, Labels,
// Shaders - to obj/abyss/Addresses.g.cs from the sidecars and localized assets the source generator
// is handed, which the game compiles in place of the generator's own. The editor writes the same file
// as assets change, so a code editor shows them at once; this has it there, and as the assets are,
// without the editor too - a clone, a pull. The text is the generator's (AddressesSource), loaded from
// its file's bytes, so a build that lives on does not hold the file, and kept while it is unchanged.
// Compiled by MSBuild's RoslynCodeTaskFactory as the build starts, against .NET Standard.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

public sealed class AbyssWriteAddresses : Task
{
    /// <summary>The generator's file, among the project's analyzers.</summary>
    private const string GeneratorFile = "Abyss.SourceGenerators.dll";

    /// <summary>What writes the keys, in it.</summary>
    private const string SourceType = "Abyss.SourceGenerators.AddressesSource";

    /// <summary>What writes them, of each generator's file loaded, as it was when it was loaded.</summary>
    private static readonly Dictionary<string, KeyValuePair<DateTime, MethodInfo>> Loaded = new Dictionary<string, KeyValuePair<DateTime, MethodInfo>>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Where the keys are written: the game's obj/abyss/Addresses.g.cs.</summary>
    [Required]
    public string File { get; set; } = "";

    /// <summary>The project's analyzers, the engine's source generator among them.</summary>
    public ITaskItem[] Generators { get; set; } = Array.Empty<ITaskItem>();

    /// <summary>The project's additional files, its sidecars and localized assets among them.</summary>
    public ITaskItem[] Sources { get; set; } = Array.Empty<ITaskItem>();

    /// <summary>The game's assets' folder.</summary>
    public string Assets { get; set; } = "";

    /// <summary>The game's shaders' folder.</summary>
    public string Shaders { get; set; } = "";

    /// <summary>The namespace the keys are in: the project's RootNamespace.</summary>
    public string Namespace { get; set; } = "";

    public override bool Execute()
    {
        string? generator = null;
        foreach (ITaskItem item in Generators)
        {
            if (string.Equals(Path.GetFileName(item.ItemSpec), GeneratorFile, StringComparison.OrdinalIgnoreCase))
            {
                generator = item.GetMetadata("FullPath");
                break;
            }
        }

        // A design-time build may come before the generator is built: the build after it writes them.
        if (generator is null || !System.IO.File.Exists(generator))
        {
            Log.LogMessage(MessageImportance.Low, "The game's keys are not written: the engine's source generator is not built.");
            return true;
        }

        MethodInfo? write = WriteOf(generator);
        if (write is null)
        {
            Log.LogError($"The game's keys cannot be written: {generator} has no {SourceType}, so it is older than the engine's build.");
            return false;
        }

        // The files the generator reads them from, as it reads them: an unreadable one as no text.
        var found = new List<(string Path, string? Text)>();
        foreach (ITaskItem source in Sources)
        {
            // Sidecars, localized assets, data assets, and the shaders themselves, whose values and textures have keys.
            string path = source.GetMetadata("FullPath");
            if (!path.EndsWith(".abyss", StringComparison.OrdinalIgnoreCase) && !path.EndsWith(".localized", StringComparison.OrdinalIgnoreCase) && !path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)
                && !path.EndsWith(".wesl", StringComparison.OrdinalIgnoreCase) && !path.EndsWith(".wgsl", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string? text;
            try
            {
                text = System.IO.File.ReadAllText(path);
            }
            catch (Exception unread) when (unread is IOException || unread is UnauthorizedAccessException)
            {
                text = null;
            }

            found.Add((path, text));
        }

        string keys = (string)write.Invoke(null, new object?[] { found, Given(Assets), Given(Shaders), Given(Namespace), false, null })!;
        try
        {
            if (System.IO.File.Exists(File) && System.IO.File.ReadAllText(File) == keys)
            {
                return true;
            }

            // Whole or not at all: a code editor reads it the moment it changes, and the editor may be
            // writing it too.
            Directory.CreateDirectory(Path.GetDirectoryName(File)!);
            string partial = File + "." + Guid.NewGuid().ToString("N") + ".tmp";
            System.IO.File.WriteAllText(partial, keys, new UTF8Encoding(false));
            if (System.IO.File.Exists(File))
            {
                System.IO.File.Replace(partial, File, null);
            }
            else
            {
                System.IO.File.Move(partial, File);
            }
        }
        catch (Exception failed) when (failed is IOException || failed is UnauthorizedAccessException)
        {
            Log.LogError($"The game's keys could not be written to {File}: {failed.Message}");
            return false;
        }

        return true;
    }

    /// <summary>What writes the keys in the generator at <paramref name="path"/>; null for one that has nothing to.</summary>
    private static MethodInfo? WriteOf(string path)
    {
        DateTime written = System.IO.File.GetLastWriteTimeUtc(path);
        lock (Loaded)
        {
            if (Loaded.TryGetValue(path, out KeyValuePair<DateTime, MethodInfo> known) && known.Key == written)
            {
                return known.Value;
            }

            MethodInfo? write = Assembly.Load(System.IO.File.ReadAllBytes(path)).GetType(SourceType)?.GetMethod("Write", BindingFlags.Public | BindingFlags.Static);
            if (write is not null)
            {
                Loaded[path] = new KeyValuePair<DateTime, MethodInfo>(written, write);
            }

            return write;
        }
    }

    private static string? Given(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
