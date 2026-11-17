using System.Globalization;
using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A game's clock: <c>settings/time.json</c> beside the game's assets, which Project Settings' Time
/// page lays out — how often its fixed systems run, how far one frame may move the game's time on,
/// and how fast that time runs.
/// </summary>
/// <remarks>
/// <para>
/// <b>The fixed timestep</b> is the time between two runs of the game's fixed systems
/// (<see cref="Schedule.Fixed"/>): a sixtieth of a second unless a game says otherwise, and the
/// <see cref="SystemContext.DeltaTime"/> each of them is given. They run as many times a frame as
/// the game's time has moved on by a step, so a game runs them as often at 30 frames a second as at
/// 144.
/// </para>
/// <para>
/// <b>The maximum allowed timestep</b> is the most one frame may move the game's time on: a frame
/// that took longer — a load, a breakpoint — moves it on by this much, and is followed by as many
/// fixed steps as fit in it rather than in the whole frame.
/// </para>
/// <para>
/// <b>The time scale</b> is how fast the game's time runs as the game starts: 1 as fast as time
/// passes, a half at half speed, 0 not at all. A game changes it as it plays with
/// <see cref="GameTime.Scale"/>.
/// </para>
/// </remarks>
public sealed class TimeSettings
{
    /// <summary>The file, under the game's settings folder.</summary>
    public const string FileName = "time.json";

    /// <summary>What it is called in a game's folder and in its pack: <c>settings/time.json</c>.</summary>
    public const string PathName = BuildSettings.FolderName + "/" + FileName;

    /// <summary>The version of the file this build writes, and the newest it reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The shortest fixed timestep a game can have: ten thousand steps a second.</summary>
    public const double ShortestStep = 0.0001;

    /// <summary>The longest fixed timestep, and the largest frame, a game can have: a second.</summary>
    public const double LongestStep = 1.0;

    /// <summary>The fastest a game's time can run.</summary>
    public const double Fastest = 100.0;

    private static readonly JsonWriterOptions Options = new() { Indented = true, NewLine = "\n" };

    /// <summary>Seconds between two runs of the game's fixed systems.</summary>
    public double FixedTimestep { get; set; } = 1.0 / 60.0;

    /// <summary>The most seconds one frame may move the game's time on, however long it took.</summary>
    public double MaximumAllowedTimestep { get; set; } = 1.0 / 3.0;

    /// <summary>How fast the game's time runs as it starts: 1 as fast as time passes, 0 not at all.</summary>
    public double TimeScale { get; set; } = 1.0;

    /// <summary>How many times a second the fixed systems run: 60 for a sixtieth of a second.</summary>
    public double FixedRate => 1.0 / FixedTimestep;

    /// <summary>Where a game keeps it: <c>settings/time.json</c> in its folder.</summary>
    public static string FileIn(string game) => Path.Combine(game, BuildSettings.FolderName, FileName);

    /// <summary>A game's settings; the defaults for one with no <c>time.json</c>.</summary>
    /// <exception cref="FormatException">The file is not settings this build reads, saying why.</exception>
    /// <exception cref="IOException">The file is there and cannot be read.</exception>
    public static TimeSettings Read(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        return File.Exists(file) ? Parse(File.ReadAllText(file)) : new TimeSettings();
    }

    /// <summary>Settings from their text.</summary>
    /// <exception cref="FormatException">It is not settings this build reads, or a number in it is one no clock can be given, saying why.</exception>
    public static TimeSettings Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssTime", out JsonElement version)
                || !version.TryGetInt32(out int number))
            {
                throw new FormatException("it does not say which version of time settings it is (\"abyssTime\")");
            }

            if (number < 1 || number > CurrentVersion)
            {
                throw new FormatException($"it is version {number}, and this build reads up to {CurrentVersion}");
            }

            var settings = new TimeSettings();
            if (root.TryGetProperty("fixedTimestep", out JsonElement step))
            {
                settings.FixedTimestep = step.GetDouble();
            }

            if (root.TryGetProperty("maximumAllowedTimestep", out JsonElement largest))
            {
                settings.MaximumAllowedTimestep = largest.GetDouble();
            }

            if (root.TryGetProperty("timeScale", out JsonElement scale))
            {
                settings.TimeScale = scale.GetDouble();
            }

            return settings.WhyNot() is { } why ? throw new FormatException(why) : settings;
        }
        catch (Exception refused) when (refused is JsonException or InvalidOperationException or FormatException)
        {
            throw new FormatException($"it is not time settings: {refused.Message}", refused);
        }
    }

    /// <summary>
    /// What is wrong with the numbers for a clock: a step shorter than <see cref="ShortestStep"/> or
    /// longer than <see cref="LongestStep"/>, a largest frame shorter than a step or longer than a
    /// second, or a scale below 0 or above <see cref="Fastest"/>; null when nothing is.
    /// </summary>
    public string? WhyNot()
    {
        static string Seconds(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);

        if (!(FixedTimestep >= ShortestStep && FixedTimestep <= LongestStep))
        {
            return $"its fixed timestep is {Seconds(FixedTimestep)} s, and a step is from {Seconds(ShortestStep)} s to {Seconds(LongestStep)} s";
        }

        if (!(MaximumAllowedTimestep >= FixedTimestep && MaximumAllowedTimestep <= LongestStep))
        {
            return $"its maximum allowed timestep is {Seconds(MaximumAllowedTimestep)} s, and a frame may move the time on by no less than a fixed step and no more than {Seconds(LongestStep)} s";
        }

        if (!(TimeScale >= 0.0 && TimeScale <= Fastest))
        {
            return $"its time scale is {TimeScale.ToString(CultureInfo.InvariantCulture)}, and time runs from 0 to {Fastest.ToString(CultureInfo.InvariantCulture)} times as fast as it passes";
        }

        return null;
    }

    /// <summary>The settings as their file holds them.</summary>
    public string ToJson()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, Options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssTime", CurrentVersion);
            writer.WriteNumber("fixedTimestep", FixedTimestep);
            writer.WriteNumber("maximumAllowedTimestep", MaximumAllowedTimestep);
            writer.WriteNumber("timeScale", TimeScale);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }

    /// <summary>Writes the settings into a game's folder.</summary>
    public void Write(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, ToJson());
    }

    /// <summary>A copy, to change without changing this.</summary>
    public TimeSettings Copy() => (TimeSettings)MemberwiseClone();
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Gives the game's clock a game's Time settings: its fixed timestep, its largest frame and its
    /// time scale. What the editor tells the world as Project Settings changes them and at every
    /// Play, and a game as it starts.
    /// </summary>
    /// <exception cref="ArgumentException">A number is one no clock can be given (<see cref="TimeSettings.WhyNot"/>).</exception>
    public void UseTimeSettings(TimeSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ThrowIfDisposed();
        if (settings.WhyNot() is { } why)
        {
            throw new ArgumentException($"The time settings cannot be used: {why}.", nameof(settings));
        }

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_time_use(_handle, settings.FixedTimestep, settings.MaximumAllowedTimestep, settings.TimeScale),
            nameof(AbyssFfi.abyss_time_use));
        Time.Settled(settings);
    }
}
