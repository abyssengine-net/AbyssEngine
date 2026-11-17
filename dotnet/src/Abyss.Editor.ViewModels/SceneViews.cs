using System.Numerics;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Where the Scene panel's camera is, as it is kept: the point it looks at, the way it looks, the
/// size it takes in, whether it is orthographic and whether it is in its 2D view — and, in 2D, the
/// way it looked and whether it was orthographic before, which leaving 2D turns back to. See
/// <see cref="FlyCamera.Kept"/> and <see cref="FlyCamera.PutBack"/>.
/// </summary>
/// <param name="Pivot">The point it looks at.</param>
/// <param name="Rotation">The way it looks.</param>
/// <param name="Size">How large the sphere round the pivot is that fills its view, in world units.</param>
/// <param name="Orthographic">Whether it is orthographic.</param>
/// <param name="TwoD">Whether it is in its 2D view.</param>
/// <param name="Before2D">In its 2D view, the way it looked before; null where it has none to turn back to.</param>
/// <param name="OrthographicBefore2D">In its 2D view, whether it was orthographic before.</param>
public sealed record SceneCameraPlace(
    Vector3 Pivot,
    Quaternion Rotation,
    float Size,
    bool Orthographic,
    bool TwoD,
    Quaternion? Before2D,
    bool OrthographicBefore2D);

/// <summary>
/// Where the Scene panel's camera was in each of a project's scenes, and which scene was open last,
/// kept in its <c>cache</c> folder so the editor opens again on the scene it was closed on, looked
/// at from where it was, and a scene opened again is looked at as it was left.
/// </summary>
/// <remarks>
/// <para>
/// <b>The editor's, and this computer's</b>: in <c>cache/scene-views.json</c>, which version control
/// leaves out (see <see cref="TextureCache.MakeFolder"/>); a file that cannot be read is no record,
/// and every scene opens as one never opened before.
/// </para>
/// <para><b>Each scene by its identity</b>, so one renamed or moved keeps where it was looked at.</para>
/// <para>Interface thread.</para>
/// </remarks>
public sealed class SceneViews
{
    /// <summary>Its file's name, in the cache folder.</summary>
    public const string FileName = "scene-views.json";

    private const int FileVersion = 1;

    private readonly Dictionary<AssetGuid, SceneCameraPlace> _places = [];
    private string _file = string.Empty;

    /// <summary>The scene open last, or <see cref="AssetGuid.None"/> for none kept.</summary>
    public AssetGuid LastScene { get; private set; } = AssetGuid.None;

    /// <summary>Whether anything kept has changed since it was last written.</summary>
    public bool Changed { get; private set; }

    /// <summary>What went wrong reading or writing it, which is never fatal: a scene with nothing kept opens with the default view.</summary>
    public string? Problem { get; private set; }

    /// <summary>
    /// Reads what a project's cache folder keeps, making the folder where it is not there.
    /// </summary>
    /// <param name="home">The project's folder, which holds <c>assets</c>; empty for none, which keeps nothing.</param>
    /// <returns>Whether there is a file to keep it in.</returns>
    public bool Open(string home)
    {
        ArgumentNullException.ThrowIfNull(home);

        _places.Clear();
        LastScene = AssetGuid.None;
        Changed = false;
        _file = string.Empty;

        if (TextureCache.MakeFolder(home, out string? problem) is not { } root)
        {
            Problem = problem;
            return false;
        }

        _file = Path.Combine(root, FileName);
        Problem = null;
        Read();
        return true;
    }

    /// <summary>
    /// The scene open last, relative to the asset root, where it is now: found by its identity
    /// where it was moved; null where none is kept, or its file is not there.
    /// </summary>
    /// <param name="database">The project's assets, as scanned.</param>
    /// <param name="assets">Its assets' folder.</param>
    public string? LastSceneIn(AssetDatabase database, string assets)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrEmpty(assets);
        return LastScene.Known && database.PathOf(LastScene) is { } path && File.Exists(Path.Combine(assets, path))
            ? path
            : null;
    }

    /// <summary>Where the camera was in <paramref name="scene"/> when it was last looked at, or null where nothing is kept.</summary>
    /// <param name="scene">The scene, by its identity.</param>
    public SceneCameraPlace? Of(AssetGuid scene) => _places.GetValueOrDefault(scene);

    /// <summary>
    /// Keeps that <paramref name="scene"/> is open, and the camera <paramref name="place"/> in it:
    /// the frame loop's each frame. Nothing for a scene no identity names, one never saved, nor for
    /// a place with a number that is none, which nobody could look from.
    /// </summary>
    /// <param name="scene">The scene open, by its identity.</param>
    /// <param name="place">Where the camera is.</param>
    public void Follow(AssetGuid scene, SceneCameraPlace place)
    {
        ArgumentNullException.ThrowIfNull(place);
        if (!scene.Known || !Finite(place))
        {
            return;
        }

        if (LastScene != scene)
        {
            LastScene = scene;
            Changed = true;
        }

        if (!_places.TryGetValue(scene, out SceneCameraPlace? kept) || kept != place)
        {
            _places[scene] = place;
            Changed = true;
        }
    }

    /// <summary>Writes what is kept where it has changed; nothing with no project.</summary>
    public void Save()
    {
        if (!Changed || _file.Length == 0)
        {
            return;
        }

        try
        {
            string partial = _file + ".partial";
            using (var stream = new FileStream(partial, FileMode.Create, FileAccess.Write))
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                writer.WriteNumber("version", FileVersion);
                if (LastScene.Known)
                {
                    writer.WriteString("lastScene", LastScene.ToString());
                }

                writer.WriteStartObject("scenes");
                foreach ((AssetGuid id, SceneCameraPlace place) in _places.OrderBy(pair => pair.Key.ToString(), StringComparer.Ordinal))
                {
                    writer.WriteStartObject(id.ToString());
                    Numbers(writer, "pivot", place.Pivot.X, place.Pivot.Y, place.Pivot.Z);
                    Numbers(writer, "rotation", place.Rotation.X, place.Rotation.Y, place.Rotation.Z, place.Rotation.W);
                    writer.WriteNumber("size", place.Size);
                    writer.WriteBoolean("orthographic", place.Orthographic);
                    writer.WriteBoolean("twoD", place.TwoD);
                    if (place.Before2D is { } before)
                    {
                        Numbers(writer, "before2D", before.X, before.Y, before.Z, before.W);
                        writer.WriteBoolean("orthographicBefore2D", place.OrthographicBefore2D);
                    }

                    writer.WriteEndObject();
                }

                writer.WriteEndObject();
                writer.WriteEndObject();
            }

            File.Move(partial, _file, overwrite: true);
            Changed = false;
            Problem = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Problem = $"{FileName} could not be written: {error.Message}";
        }
    }

    private static bool Finite(SceneCameraPlace place)
    {
        Quaternion before = place.Before2D ?? Quaternion.Identity;
        foreach (float number in (ReadOnlySpan<float>)[
            place.Pivot.X, place.Pivot.Y, place.Pivot.Z,
            place.Rotation.X, place.Rotation.Y, place.Rotation.Z, place.Rotation.W,
            place.Size, before.X, before.Y, before.Z, before.W])
        {
            if (!float.IsFinite(number))
            {
                return false;
            }
        }

        return true;
    }

    private static void Numbers(Utf8JsonWriter writer, string name, params ReadOnlySpan<float> numbers)
    {
        writer.WriteStartArray(name);
        foreach (float number in numbers)
        {
            writer.WriteNumberValue(number);
        }

        writer.WriteEndArray();
    }

    private void Read()
    {
        if (!File.Exists(_file))
        {
            return;
        }

        try
        {
            using JsonDocument read = JsonDocument.Parse(File.ReadAllBytes(_file));
            JsonElement root = read.RootElement;
            if (!root.TryGetProperty("version", out JsonElement version) || version.GetInt32() != FileVersion)
            {
                // Another editor's record: every scene opens as one never opened before.
                return;
            }

            if (root.TryGetProperty("lastScene", out JsonElement last))
            {
                LastScene = AssetGuid.Parse(last.GetString());
            }

            if (root.TryGetProperty("scenes", out JsonElement scenes))
            {
                foreach (JsonProperty scene in scenes.EnumerateObject())
                {
                    // One place that cannot be read is passed over, the others kept.
                    try
                    {
                        if (AssetGuid.Parse(scene.Name) is { Known: true } id && Place(scene.Value) is { } place)
                        {
                            _places[id] = place;
                        }
                    }
                    catch (Exception unread) when (unread is FormatException or InvalidOperationException or KeyNotFoundException)
                    {
                    }
                }
            }
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            // A record that cannot be read is no record.
            _places.Clear();
            LastScene = AssetGuid.None;
            Problem = $"{FileName} could not be read, so each scene opens as it always did: {error.Message}";
        }
    }

    // A place with a number that is no number, or a turn of no length, is none: it would put the
    // camera nowhere anybody could look from.
    private static SceneCameraPlace? Place(JsonElement held)
    {
        float[] pivot = Floats(held.GetProperty("pivot"));
        float[] rotation = Floats(held.GetProperty("rotation"));
        float size = held.GetProperty("size").GetSingle();
        float[]? before = held.TryGetProperty("before2D", out JsonElement turned) ? Floats(turned) : null;
        if (pivot.Length != 3 || rotation.Length != 4 || before is { Length: not 4 }
            || !pivot.Concat(rotation).Concat(before ?? []).Append(size).All(float.IsFinite)
            || size <= 0f || !Turn(rotation, out Quaternion turn))
        {
            return null;
        }

        Quaternion? beforeTurn = null;
        if (before is not null)
        {
            if (!Turn(before, out Quaternion was))
            {
                return null;
            }

            beforeTurn = was;
        }

        return new SceneCameraPlace(
            new Vector3(pivot[0], pivot[1], pivot[2]),
            turn,
            size,
            held.GetProperty("orthographic").GetBoolean(),
            held.GetProperty("twoD").GetBoolean(),
            beforeTurn,
            held.TryGetProperty("orthographicBefore2D", out JsonElement flat) && flat.GetBoolean());
    }

    private static float[] Floats(JsonElement array) => [.. array.EnumerateArray().Select(number => number.GetSingle())];

    private static bool Turn(float[] numbers, out Quaternion turn)
    {
        turn = new Quaternion(numbers[0], numbers[1], numbers[2], numbers[3]);
        if (turn.LengthSquared() < 1e-6f)
        {
            return false;
        }

        turn = Quaternion.Normalize(turn);
        return true;
    }
}
