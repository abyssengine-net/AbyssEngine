using System.Text;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What the Scene view's handles snap to: a move to a multiple of <see cref="Move"/> meters, a turn to
/// one of <see cref="Rotate"/> degrees, a scale to one of <see cref="Scale"/>. See
/// <see cref="SceneHandles.DragTo"/>.
/// </summary>
/// <param name="Move">The step a move lands on, in meters, as the Inspector's Position has them.</param>
/// <param name="Rotate">The step a turn lands on, in degrees.</param>
/// <param name="Scale">The step a scale lands on.</param>
public readonly record struct SnapSteps(float Move, float Rotate, float Scale)
{
    /// <summary>What a project snaps to until somebody says otherwise: a quarter of a meter, fifteen degrees and a tenth.</summary>
    public static SnapSteps Default { get; } = new(0.25f, 15f, 0.1f);

    /// <summary>The smallest step a move or a scale can have.</summary>
    public const float Least = 0.001f;

    /// <summary>The largest step a move can have, in meters.</summary>
    public const float MostMove = 1000f;

    /// <summary>The smallest step a turn can have, in degrees.</summary>
    public const float LeastRotate = 0.01f;

    /// <summary>The largest step a turn can have, in degrees: half a turn.</summary>
    public const float MostRotate = 180f;

    /// <summary>The largest step a scale can have.</summary>
    public const float MostScale = 100f;

    /// <summary>These held to what a step can be: each where a step can have it, and a step that is not a number its default.</summary>
    public SnapSteps Held() => new(
        Hold(Move, Least, MostMove, Default.Move),
        Hold(Rotate, LeastRotate, MostRotate, Default.Rotate),
        Hold(Scale, Least, MostScale, Default.Scale));

    /// <summary>
    /// <paramref name="value"/> at the multiple of <paramref name="step"/> nearest it, exactly as many
    /// decimals as the step has — 0.7 for seven tenths, never 0.70000005 — halfway away from nothing.
    /// A value no step can be taken of, or a step that is not one, leaves it as it is.
    /// </summary>
    public static float Land(float value, float step)
    {
        if (!(step > 0f) || !float.IsFinite(step) || !float.IsFinite(value) || MathF.Abs(value / step) > 1e15f)
        {
            return value;
        }

        // In decimal, which a float of seven digits converts to as it is written: a tenth is 0.1.
        decimal each = (decimal)step;
        return each == 0m ? value : (float)(Math.Round((decimal)value / each, MidpointRounding.AwayFromZero) * each);
    }

    private static float Hold(float step, float least, float most, float otherwise) =>
        float.IsFinite(step) ? Math.Clamp(step, least, most) : otherwise;
}

/// <summary>
/// The steps the Scene view's handles snap to in the project open, <c>settings/snapping.json</c>: kept
/// with the project, for everyone working on it, as its tiles are as big for each of them; and read by
/// the editor alone, which a built game never carries.
/// </summary>
/// <remarks>
/// <para>
/// <b>The file</b> is <c>{"abyssSnapping": 1, "move": 0.25, "rotate": 15, "scale": 0.1}</c>, written
/// the first time a step is changed; a project without one snaps to <see cref="SnapSteps.Default"/>.
/// One that cannot be read is left as it is, the defaults used, and <see cref="Problem"/> says why.
/// </para>
/// <para>
/// <b>Whether a drag snaps</b> is not the project's but whoever is dragging's: Ctrl held, or the
/// Scene row's magnet on (<see cref="SceneViewModel.Snap"/>), which is kept with the layout.
/// </para>
/// </remarks>
public sealed class SceneSnapping
{
    /// <summary>The file, under the game's settings folder.</summary>
    public const string FileName = "snapping.json";

    /// <summary>What it is called in a game's folder: <c>settings/snapping.json</c>.</summary>
    public const string PathName = BuildSettings.FolderName + "/" + FileName;

    /// <summary>The version of the file this build writes, and the newest it reads.</summary>
    public const int CurrentVersion = 1;

    private static readonly JsonWriterOptions Options = new() { Indented = true, NewLine = "\n" };

    private string _home = string.Empty;

    /// <summary>The steps the handles snap to.</summary>
    public SnapSteps Steps { get; private set; } = SnapSteps.Default;

    /// <summary>Why the project's file could not be read, so the defaults are used and it is left as it is; null when it could.</summary>
    public string? Problem { get; private set; }

    /// <summary>Where the game at <paramref name="game"/> keeps them.</summary>
    public static string FileIn(string game) => Path.Combine(game, BuildSettings.FolderName, FileName);

    /// <summary>Reads the steps of the game at <paramref name="home"/>; the defaults for none, or for an empty <paramref name="home"/>.</summary>
    public void Open(string home)
    {
        ArgumentNullException.ThrowIfNull(home);
        _home = home;
        Problem = null;
        Steps = SnapSteps.Default;
        if (home.Length == 0 || !File.Exists(FileIn(home)))
        {
            return;
        }

        try
        {
            Steps = Parse(File.ReadAllText(FileIn(home)));
        }
        catch (Exception refused) when (refused is FormatException or IOException or UnauthorizedAccessException)
        {
            Problem = $"{PathName} could not be read, so the handles snap to a quarter of a meter, fifteen degrees and a tenth, and it is left as it is: {refused.Message}";
            Log.Write(LogSeverity.Warning, "editor", Problem);
        }
    }

    /// <summary>
    /// Snaps to <paramref name="steps"/> from now on, each held to what a step can be, and writes them
    /// to the project's file at once; nothing written where there is no game open, or where its file
    /// could not be read.
    /// </summary>
    /// <exception cref="IOException">The file could not be written.</exception>
    public void Set(SnapSteps steps)
    {
        SnapSteps held = steps.Held();
        if (held == Steps)
        {
            return;
        }

        Steps = held;
        if (_home.Length == 0 || Problem is not null)
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(FileIn(_home))!);
        File.WriteAllText(FileIn(_home), Write(held));
    }

    /// <summary>The steps a file's text says, held to what a step can be; the default for a step it leaves out.</summary>
    /// <exception cref="FormatException">The text is not steps this build reads, saying why.</exception>
    public static SnapSteps Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            using JsonDocument document = JsonDocument.Parse(text);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("abyssSnapping", out JsonElement version) || !version.TryGetInt32(out int number))
            {
                throw new FormatException("it does not say it is the Scene view's snapping steps (\"abyssSnapping\")");
            }

            if (number > CurrentVersion)
            {
                throw new FormatException($"it is version {number}, from a newer editor; this one reads {CurrentVersion}");
            }

            float Step(string name, float otherwise) =>
                !root.TryGetProperty(name, out JsonElement step) ? otherwise
                : step.ValueKind == JsonValueKind.Number && step.TryGetSingle(out float value) ? value
                : throw new FormatException($"its \"{name}\" is not a number");

            return new SnapSteps(Step("move", SnapSteps.Default.Move), Step("rotate", SnapSteps.Default.Rotate), Step("scale", SnapSteps.Default.Scale)).Held();
        }
        catch (JsonException broken)
        {
            throw new FormatException($"it is not JSON: {broken.Message}", broken);
        }
    }

    /// <summary>The text of a file of <paramref name="steps"/>.</summary>
    public static string Write(SnapSteps steps)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, Options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssSnapping", CurrentVersion);
            writer.WriteNumber("move", (decimal)steps.Move);
            writer.WriteNumber("rotate", (decimal)steps.Rotate);
            writer.WriteNumber("scale", (decimal)steps.Scale);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }
}
