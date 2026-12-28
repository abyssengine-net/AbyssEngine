namespace Abyss.Core;

/// <summary>
/// The Profiler's sections: parts of the game's code timed apart under names of their own, each
/// shown in the Profiler beneath the system or section that ran it.
/// </summary>
/// <remarks>
/// <example>
/// <code>
/// [AbyssSystem]
/// private static void Think(ref Brain brain, in Position position)
/// {
///     using (Profiler.Section("Pathfinding"))
///     {
///         brain.Path = FindPath(position.Value, brain.Goal);
///     }
/// }
/// </code>
/// </example>
/// </remarks>
public static class Profiler
{
    /// <summary>
    /// Starts timing a section of the game's code, ended as what it returns is disposed: shown in
    /// the Profiler as <paramref name="name"/>, beneath the system or section it ran in, with how
    /// many times it ran and what it allocated. Nothing is timed while the Profiler is not recording,
    /// and in a build whose profile has no Profiler a section is nothing at all.
    /// </summary>
    /// <param name="name">What the Profiler calls it.</param>
    public static ProfilerSection Section(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return ProfilerLink.IsSupported && HostProfile.Active is { } profile ? profile.Open(name) : default;
    }
}

/// <summary>A section of the game's code being timed for the Profiler, ended as it is disposed; see <see cref="Profiler.Section"/>.</summary>
public ref struct ProfilerSection
{
    private readonly int _line;
    private readonly int _opened;
    private readonly long _started;
    private readonly long _allocated;
    private HostProfile? _profile;

    internal ProfilerSection(HostProfile profile, int line, int opened, long started, long allocated)
    {
        _profile = profile;
        _line = line;
        _opened = opened;
        _started = started;
        _allocated = allocated;
    }

    /// <summary>Ends the section, what ran since it started counted to it; any section opened in it and left open is let go.</summary>
    public void Dispose()
    {
        if (_profile is { } profile)
        {
            _profile = null;
            profile.Close(_line, _opened, _started, _allocated);
        }
    }
}
