using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Abyss.Core.Tests;

/// <summary>What every test of this assembly runs under, set as the assembly loads, before any test.</summary>
internal static class TestProcess
{
    /// <summary>Every game's server serves this computer alone, which a firewall asks nothing of: no test reaches another computer.</summary>
    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255:The 'ModuleInitializer' attribute should not be used in libraries", Justification = "Only the test runner loads a test assembly, and every one of its tests is to serve this computer alone.")]
    internal static void Start() => GameNetwork.ServesHereOnly = true;
}
