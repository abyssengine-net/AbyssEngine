using Abyss.Core;

namespace Abyss.Analytics;

/// <summary>
/// How the game's events are sent, Project Settings > Analytics: whether the player is asked first,
/// and whether Play in the editor sends too. Kept in <c>settings/analytics.json</c>, which a built
/// game carries. A service's own settings are pages under it, in its own package.
/// </summary>
[ProjectSettings("Analytics")]
public sealed partial class AnalyticsSettings
{
    /// <summary>
    /// Whether nothing is sent until the game sets <see cref="Analytics.Consent"/>: on, the events wait
    /// in memory until the player says yes, and are dropped if they say no. On by default.
    /// </summary>
    [Tooltip("Send nothing until your code sets Analytics.Consent from the player's answer. Turn it off only where no player has to be asked.")]
    public bool WaitForConsent { get; set; } = true;

    /// <summary>Whether Play in the editor sends to the services too, to try them; off, only the Console shows each event.</summary>
    [Tooltip("Send events from Play in the editor too, to try a service. Off, only the Console shows them.")]
    public bool SendInEditor { get; set; }
}
