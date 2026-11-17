using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Project Settings' UI: the theme every document is styled by beneath its own sheets, and the
/// screen documents are laid out for, scaled from there to the one they are drawn on.
/// </summary>
/// <remarks>
/// <para>
/// <b>They are <c>settings/ui.json</c></b> (<see cref="UiSettings"/>), read as a game opens, written as
/// each change is finished — a theme picked, a field let go of, a box ticked — and told to the world
/// as they change, so the Game panel shows a document by them at once, a game playing or not. A
/// file that cannot be read is left as it is, and the page says why and changes nothing.
/// </para>
/// <para>Interface thread, but for the work it posts to the engine.</para>
/// </remarks>
public sealed class UiSettingsViewModel
{
    private const string Source = "ui";

    private readonly IEngineGateway _engine;
    private readonly Func<string, AssetGuid> _idOf;
    private UiSettings _settings = new();
    private string _home = string.Empty;
    private bool _opened;

    /// <param name="engine">The world documents are shown in.</param>
    /// <param name="idOf">The identity a file under the assets is known by, by its path there.</param>
    public UiSettingsViewModel(IEngineGateway engine, Func<string, AssetGuid> idOf)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(idOf);
        _engine = engine;
        _idOf = idOf;
    }

    /// <summary>Whether a game is open, whose settings these are.</summary>
    public bool HasGame => _home.Length > 0;

    /// <summary>Why they cannot be changed now — no game open, or its file could not be read — or null when they can.</summary>
    public string? WhyNot => !HasGame ? "There is no game open, whose interface this would be" : Problem;

    /// <summary>Why the game's settings could not be read, said in amber on the page; null when they could.</summary>
    public string? Problem { get; private set; }

    /// <summary>The theme, by its path under the assets; null for none.</summary>
    public string? Theme => _settings.Theme;

    /// <summary>How wide a screen documents are laid out for, in pixels.</summary>
    public float ReferenceWidth => _settings.ReferenceWidth;

    /// <summary>How high a screen documents are laid out for, in pixels.</summary>
    public float ReferenceHeight => _settings.ReferenceHeight;

    /// <summary>How far towards matching the height they are scaled: zero the width, one the height.</summary>
    public float MatchHeight => _settings.MatchHeight;

    /// <summary>Whether they are scaled with the screen at all.</summary>
    public bool Scaled => _settings.Scaled;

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
            _settings = home.Length > 0 ? UiSettings.Read(home) : new UiSettings();
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            _settings = new UiSettings();
            Problem = $"{UiSettings.PathName} could not be read, so it is left as it is and documents have no theme: {refused.Message}";
        }

        Tell();
    }

    /// <summary>Tells the world the settings again: what Play does, as a game's code may have laid its interface out otherwise.</summary>
    public void Retell() => Tell();

    /// <summary>Styles every document by the sheet at <paramref name="path"/> under the assets, beneath its own; null for none.</summary>
    public void SetTheme(string? path)
    {
        if (WhyNot is not null || path == _settings.Theme)
        {
            return;
        }

        _settings.Theme = path is { Length: > 0 } ? path : null;
        _settings.ThemeId = _settings.Theme is { } named ? _idOf(named) : AssetGuid.None;
        Changed();
    }

    /// <summary>Lays documents out for a screen <paramref name="width"/> by <paramref name="height"/> pixels; a size of nothing or less is no change.</summary>
    public void SetReference(float width, float height)
    {
        if (WhyNot is not null || !(width > 0f && height > 0f && float.IsFinite(width) && float.IsFinite(height))
            || (width == _settings.ReferenceWidth && height == _settings.ReferenceHeight))
        {
            return;
        }

        _settings.ReferenceWidth = width;
        _settings.ReferenceHeight = height;
        Changed();
    }

    /// <summary>Scales documents matching the width at zero, the height at one, and between them between.</summary>
    public void SetMatchHeight(float match)
    {
        float clamped = Math.Clamp(float.IsFinite(match) ? match : 1f, 0f, 1f);
        if (WhyNot is not null || clamped == _settings.MatchHeight)
        {
            return;
        }

        _settings.MatchHeight = clamped;
        Changed();
    }

    /// <summary>Scales documents with the screen, or draws them at the window's own scale.</summary>
    public void SetScaled(bool scaled)
    {
        if (WhyNot is not null || scaled == _settings.Scaled)
        {
            return;
        }

        _settings.Scaled = scaled;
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
            Log.Write(LogSeverity.Warning, Source, $"{UiSettings.PathName} could not be written: {refused.Message}");
        }

        Tell();
    }

    private void Tell()
    {
        UiSettings told = _settings.Copy();
        _engine.Post(world =>
        {
            try
            {
                world.UseUiSettings(told);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, Source, $"the world could not use the interface's settings: {refused.Message}");
            }
        });
    }
}
