using Abyss.Core;

namespace Abyss.Core.Tests;

/// <summary>
/// A test's models imported as the editor imports them, into a cache of the test run's own, and a
/// world told of each: a model is drawn from its import and never from its source.
/// </summary>
internal static class TestModels
{
    private static readonly Lock Gate = new();
    private static readonly Dictionary<(string Root, ImportSettings Settings), IReadOnlyList<(string Path, string Artifact)>> Imported = [];
    private static readonly string Caches = Path.Combine(Path.GetTempPath(), $"abyss-test-models-{Environment.ProcessId}");

    static TestModels() =>
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try
            {
                Directory.Delete(Caches, recursive: true);
            }
            catch (IOException)
            {
                // A run that cannot tidy up is not a run that failed.
            }
        };

    /// <summary>
    /// Tells <paramref name="world"/> of every model under <paramref name="root"/>, imported with
    /// <paramref name="settings"/> the first time a run asks: its meshes, materials and the textures
    /// it carries are then read out of the import.
    /// </summary>
    public static World WithModels(this World world, string root, ImportSettings settings = default)
    {
        foreach ((string path, string artifact) in ImportsOf(root, settings))
        {
            ModelImporter.Use(world, path, artifact);
        }

        return world;
    }

    private static IReadOnlyList<(string Path, string Artifact)> ImportsOf(string root, ImportSettings settings)
    {
        string full = Path.GetFullPath(root);
        lock (Gate)
        {
            if (Imported.TryGetValue((full, settings), out IReadOnlyList<(string, string)>? known))
            {
                return known;
            }

            string cache = Path.Combine(Caches, Imported.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var made = new List<(string Path, string Artifact)>();
            foreach (string file in Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories).Where(ModelImporter.IsModel))
            {
                string path = Path.GetRelativePath(full, file).Replace('\\', '/');
                string artifact = Path.Combine(cache, path + ModelImporter.Extension);
                ModelImporter.Import(file, settings, artifact);
                made.Add((path, artifact));
            }

            Imported[(full, settings)] = made;
            return made;
        }
    }
}
