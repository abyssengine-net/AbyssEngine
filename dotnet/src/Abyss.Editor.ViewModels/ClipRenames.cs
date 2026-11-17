using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A model's clips renamed, followed in the project's animator controllers: each state, and each
/// blend space's clip, that plays one of them by its old name plays it by its new name.
/// </summary>
/// <remarks>
/// A controller names a model's clip by the model's path, <c>#</c> and the clip's name, beside the
/// model's identity (<see cref="ControllerState.Model"/>); the model is found by its identity where
/// the controller has it, and by its path where it has none. What else names a clip by its name —
/// a game's code by its generated address, a string in a script — is the game's to change: it no
/// longer builds, or finds nothing, which says where.
/// </remarks>
public static class ClipRenames
{
    /// <summary>
    /// Rewrites every controller under the asset root whose states play one of
    /// <paramref name="model"/>'s clips by a name <paramref name="renamed"/> has, by its new name;
    /// the controllers written, by their paths under the asset root.
    /// </summary>
    /// <param name="database">The project's files.</param>
    /// <param name="model">The model, by its path under the asset root.</param>
    /// <param name="renamed">Each clip's new name, by its old.</param>
    public static IReadOnlyList<string> InControllers(AssetDatabase database, string model, IReadOnlyDictionary<string, string> renamed)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(renamed);
        if (renamed.Count == 0 || database.Root.Length == 0 || !Directory.Exists(database.Root))
        {
            return [];
        }

        AssetGuid id = database.IdOf(model);
        var written = new List<string>();
        foreach (string file in Directory.EnumerateFiles(database.Root, "*" + ControllerFiles.Extension, SearchOption.AllDirectories))
        {
            ControllerDocument document;
            try
            {
                document = ControllerDocument.Parse(File.ReadAllText(file));
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or FormatException)
            {
                continue;
            }

            bool changed = false;
            foreach (ControllerState state in document.Layers.SelectMany(layer => layer.States))
            {
                if (Followed(state.Clip, state.Model, id, model, renamed) is { } clip)
                {
                    state.Clip = clip;
                    changed = true;
                }

                foreach (BlendPoint point in state.Blend?.Points ?? [])
                {
                    if (Followed(point.Clip, point.Model, id, model, renamed) is { } pointed)
                    {
                        point.Clip = pointed;
                        changed = true;
                    }
                }
            }

            if (!changed)
            {
                continue;
            }

            try
            {
                File.WriteAllText(file, document.Text());
                written.Add(Path.GetRelativePath(database.Root, file).Replace('\\', '/'));
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                Log.Write(LogSeverity.Warning, "animation", $"{file} still plays {model}'s clips by their old names: {refused.Message}");
            }
        }

        return written;
    }

    /// <summary>A clip as a controller names it, by the model's path now and the clip's new name, where it is one renamed; null otherwise.</summary>
    private static string? Followed(string clip, AssetGuid owner, AssetGuid id, string model, IReadOnlyDictionary<string, string> renamed)
    {
        int hash = clip.IndexOf('#', StringComparison.Ordinal);
        if (hash < 0 || !renamed.TryGetValue(clip[(hash + 1)..], out string? name))
        {
            return null;
        }

        bool ours = owner.Known && id.Known ? owner == id : string.Equals(clip[..hash], model, StringComparison.OrdinalIgnoreCase);
        return ours ? $"{model}#{name}" : null;
    }
}
