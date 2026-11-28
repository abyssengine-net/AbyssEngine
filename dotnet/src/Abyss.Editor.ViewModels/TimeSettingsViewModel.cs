using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Project Settings' Time: how often the game's fixed systems run, how far one frame may move the
/// game's time on, and how fast that time runs as the game starts.
/// </summary>
/// <remarks>
/// <para>
/// <b>They are <c>settings/time.json</c></b> (<see cref="TimeSettings"/>), read as a game opens,
/// written as each field is let go of, and told to the world as they change - so what always runs
/// goes by them at once - and again at every Play and Stop, so a game that changed its time scale as
/// it played starts and ends at the project's. A file that cannot be read is left as it is, and the
/// page says why and changes nothing.
/// </para>
/// <para>
/// <b>Each number is held to what a clock can be given</b>: a fixed timestep from a ten-thousandth of
/// a second to a second, a largest frame no shorter than a step and no longer than a second - made
/// as long as a new step where it was shorter - and a scale from 0 to 100.
/// </para>
/// <para>Interface thread, but for the work it posts to the engine.</para>
/// </remarks>
public sealed class TimeSettingsViewModel
{
    private const string Source = "time";

    private readonly IEngineGateway _engine;
    private TimeSettings _settings = new();
    private string _home = string.Empty;
    private bool _opened;

    /// <param name="engine">The world whose clock these are.</param>
    public TimeSettingsViewModel(IEngineGateway engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
    }

    /// <summary>Whether a game is open, whose settings these are.</summary>
    public bool HasGame => _home.Length > 0;

    /// <summary>Why they cannot be changed now - no game open, or its file could not be read - or null when they can.</summary>
    public string? WhyNot => !HasGame ? "There is no game open, whose clock this would be" : Problem;

    /// <summary>Why the game's settings could not be read, said in amber on the page; null when they could.</summary>
    public string? Problem { get; private set; }

    /// <summary>Seconds between two runs of the game's fixed systems.</summary>
    public double FixedTimestep => _settings.FixedTimestep;

    /// <summary>How many times a second the fixed systems run.</summary>
    public double FixedRate => _settings.FixedRate;

    /// <summary>The most seconds one frame may move the game's time on.</summary>
    public double MaximumAllowedTimestep => _settings.MaximumAllowedTimestep;

    /// <summary>How fast the game's time runs as it starts.</summary>
    public double TimeScale => _settings.TimeScale;

    /// <summary>
    /// Reads the settings of the game at <paramref name="home"/> and tells them to the world: what
    /// opening a game does. The game open already is not read again.
    /// </summary>
    /// <param name="home">The game's folder; empty for none.</param>
    public void Open(string home)
    {
        ArgumentNullException.ThrowIfNull(home);

        if (_opened && home == _home)
        {
            return;
        }

        _opened = true;
        _home = home;
        Problem = null;
        try
        {
            _settings = home.Length > 0 ? TimeSettings.Read(home) : new TimeSettings();
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            _settings = new TimeSettings();
            Problem = $"{TimeSettings.PathName} could not be read, so it is left as it is and the game takes sixty fixed steps a second: {refused.Message}";
        }

        Tell();
    }

    /// <summary>Tells the world the settings again: what Play and Stop do, as a game's code may have changed its time scale.</summary>
    public void Retell() => Tell();

    /// <summary>
    /// Runs the fixed systems every <paramref name="seconds"/>, held to a ten-thousandth of a second
    /// to a second; the largest frame made as long where it was shorter.
    /// </summary>
    public void SetFixedTimestep(double seconds)
    {
        if (WhyNot is not null || !double.IsFinite(seconds))
        {
            return;
        }

        double step = Math.Clamp(seconds, TimeSettings.ShortestStep, TimeSettings.LongestStep);
        if (step == _settings.FixedTimestep)
        {
            return;
        }

        _settings.FixedTimestep = step;
        _settings.MaximumAllowedTimestep = Math.Max(_settings.MaximumAllowedTimestep, step);
        Changed();
    }

    /// <summary>Lets one frame move the game's time on by at most <paramref name="seconds"/>, held to a fixed step to a second.</summary>
    public void SetMaximumAllowedTimestep(double seconds)
    {
        if (WhyNot is not null || !double.IsFinite(seconds))
        {
            return;
        }

        double largest = Math.Clamp(seconds, _settings.FixedTimestep, TimeSettings.LongestStep);
        if (largest == _settings.MaximumAllowedTimestep)
        {
            return;
        }

        _settings.MaximumAllowedTimestep = largest;
        Changed();
    }

    /// <summary>Starts the game's time at <paramref name="scale"/> times as fast as time passes, held to 0 to 100.</summary>
    public void SetTimeScale(double scale)
    {
        if (WhyNot is not null || !double.IsFinite(scale))
        {
            return;
        }

        double held = Math.Clamp(scale, 0.0, TimeSettings.Fastest);
        if (held == _settings.TimeScale)
        {
            return;
        }

        _settings.TimeScale = held;
        Changed();
    }

    /// <summary>Writes the settings and tells them to the world.</summary>
    private void Changed()
    {
        try
        {
            _settings.Write(_home);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{TimeSettings.PathName} could not be written: {refused.Message}");
        }

        Tell();
    }

    private void Tell()
    {
        TimeSettings told = _settings.Copy();
        _engine.Post(world =>
        {
            try
            {
                world.UseTimeSettings(told);
            }
            catch (Exception refused) when (refused is ArgumentException or AbyssException)
            {
                Log.Write(LogSeverity.Warning, Source, $"the world could not use the time settings: {refused.Message}");
            }
        });
    }
}
