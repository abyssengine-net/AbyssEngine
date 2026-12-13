using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Project Settings' Multiplayer: how many players the editor's Play plays with, and whether they connect by themselves,
/// on this computer or through the engine's relay.
/// </summary>
/// <remarks>
/// <para>
/// The settings are <c>settings/multiplayer.json</c> (<see cref="MultiplayerSettings"/>): read when a game opens and
/// written as each is changed; Play reads them as it starts. An unreadable file is left alone, and the page says why and
/// changes nothing.
/// </para>
/// <para>Interface thread.</para>
/// </remarks>
public sealed class MultiplayerSettingsViewModel
{
    private const string Source = "multiplayer";

    private MultiplayerSettings _settings = new();
    private string _home = string.Empty;

    /// <summary>Whether a game is open, whose settings these are.</summary>
    public bool HasGame => _home.Length > 0;

    /// <summary>Why they cannot be changed now - no game open, or its file could not be read - or null when they can.</summary>
    public string? WhyNot => !HasGame ? "There is no game open, whose players these would be" : Problem;

    /// <summary>Why the game's settings could not be read, said in amber on the page; null when they could.</summary>
    public string? Problem { get; private set; }

    /// <summary>How many players Play plays with: the editor's own and a window for each other.</summary>
    public int PlayersInPlay => _settings.PlayersInPlay;

    /// <summary>Whether, with more than one player, the editor's Play hosts by itself and every other window joins it.</summary>
    public bool ConnectAutomatically => _settings.ConnectAutomatically;

    /// <summary>Whether Play, connecting by itself, hosts through the engine's relay and every other window joins by its code.</summary>
    public bool ThroughRelay => _settings.ThroughRelay;

    /// <summary>Milliseconds a worse network made on purpose adds to each round trip in Play.</summary>
    public int SimulatedPing => _settings.SimulatedPing;

    /// <summary>The percent of packets a worse network made on purpose loses in Play.</summary>
    public int SimulatedLoss => _settings.SimulatedLoss;

    /// <summary>The settings as they are now, for Play to start with: a copy.</summary>
    public MultiplayerSettings Current => _settings.Copy();

    /// <summary>Reads the settings of the game at <paramref name="home"/>: what opening a game does.</summary>
    /// <param name="home">The game's folder; empty for none.</param>
    public void Open(string home)
    {
        ArgumentNullException.ThrowIfNull(home);

        _home = home;
        Problem = null;
        try
        {
            _settings = home.Length > 0 ? MultiplayerSettings.Read(home) : new MultiplayerSettings();
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            _settings = new MultiplayerSettings();
            Problem = $"{MultiplayerSettings.PathName} could not be read, so it is left as it is and Play plays with one player: {refused.Message}";
        }
    }

    /// <summary>Plays with <paramref name="players"/>, held to 1 to <see cref="MultiplayerSettings.MostPlayers"/>.</summary>
    public void SetPlayersInPlay(int players)
    {
        int held = Math.Clamp(players, 1, MultiplayerSettings.MostPlayers);
        if (WhyNot is not null || held == _settings.PlayersInPlay)
        {
            return;
        }

        _settings.PlayersInPlay = held;
        Write();
    }

    /// <summary>Connects the players by themselves, or leaves it to the game's code.</summary>
    public void SetConnectAutomatically(bool connect)
    {
        if (WhyNot is not null || connect == _settings.ConnectAutomatically)
        {
            return;
        }

        _settings.ConnectAutomatically = connect;
        Write();
    }

    /// <summary>Connects the players through the engine's relay, by its code, or on this computer.</summary>
    public void SetThroughRelay(bool relay)
    {
        if (WhyNot is not null || relay == _settings.ThroughRelay)
        {
            return;
        }

        _settings.ThroughRelay = relay;
        Write();
    }

    /// <summary>Adds <paramref name="milliseconds"/> to each round trip in Play, held to 0 to <see cref="MultiplayerSettings.LongestPing"/>.</summary>
    public void SetSimulatedPing(int milliseconds)
    {
        int held = Math.Clamp(milliseconds, 0, MultiplayerSettings.LongestPing);
        if (WhyNot is not null || held == _settings.SimulatedPing)
        {
            return;
        }

        _settings.SimulatedPing = held;
        Write();
    }

    /// <summary>Loses <paramref name="percent"/> of the packets in Play, held to 0 to <see cref="MultiplayerSettings.MostLoss"/>.</summary>
    public void SetSimulatedLoss(int percent)
    {
        int held = Math.Clamp(percent, 0, MultiplayerSettings.MostLoss);
        if (WhyNot is not null || held == _settings.SimulatedLoss)
        {
            return;
        }

        _settings.SimulatedLoss = held;
        Write();
    }

    private void Write()
    {
        try
        {
            _settings.Write(_home);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{MultiplayerSettings.PathName} could not be written: {refused.Message}");
        }
    }
}
