namespace Abyss.Editor.ViewModels.Tests;

/// <summary>The tests that record a profile, run one at a time.</summary>
/// <remarks>
/// A recording is the whole process's: sections time into whichever profile started last
/// (<c>HostProfile.Active</c>), so two of these tests at once would each count some of the other's
/// sections, and fail only now and then.
/// </remarks>
[CollectionDefinition(Name)]
public sealed class ProfilerCollection
{
    /// <summary>What to put in <c>[Collection]</c>.</summary>
    public const string Name = "profiler";
}
