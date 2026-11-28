using System.Text.Json;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The scene the editor opens a game on when it is asked for none: the first of the game's build, as
/// the game plays first - a project new from a template opening on the template's scene - seen in the
/// Scene panel's 2D view where every camera in it is 2D, and in its 3D view where one is 3D, whichever
/// view the last project was left in.
/// </summary>
public static class StartScene
{
    /// <summary>
    /// The first ticked scene of the game's build, relative to its assets, found by its identity where
    /// it was moved; null where the build lists none, its settings cannot be read, or it is not there.
    /// </summary>
    /// <param name="game">The game's folder.</param>
    /// <param name="assets">Its assets' folder.</param>
    /// <param name="database">Its assets, as scanned.</param>
    public static string? Of(string game, string assets, AssetDatabase database)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);
        ArgumentException.ThrowIfNullOrEmpty(assets);
        ArgumentNullException.ThrowIfNull(database);
        try
        {
            BuildScene? first = BuildSettings.Read(game).Resolved(database).FirstScene;
            return first is not null && File.Exists(Path.Combine(assets, first.Path)) ? first.Path : null;
        }
        catch (Exception unread) when (unread is FormatException or JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether a scene is seen in 2D: true where it has a camera and every one is 2D, false where one is 3D;
    /// null for a scene with no camera, or one that cannot be read, which says nothing of how it is seen.
    /// </summary>
    /// <param name="file">The scene's file.</param>
    public static bool? TwoD(string file)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        try
        {
            using FileStream stream = File.OpenRead(file);
            SceneDocument document = SceneJson.Read(stream);
            List<string> cameras = [.. document.Entities.SelectMany(entity => entity.Components)
                .Select(component => component.Name)
                .Where(name => name is "Camera2d" or "Camera3d")];
            return cameras.Count == 0 ? null : cameras.All(name => name == "Camera2d");
        }
        catch (Exception unread) when (unread is SceneFormatException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
