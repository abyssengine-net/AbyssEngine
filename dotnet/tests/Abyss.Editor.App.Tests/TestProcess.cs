using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Runtime.CompilerServices;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>What every test of this assembly runs under, set as the assembly loads, before any test.</summary>
internal static class TestProcess
{
    /// <summary>The editor's Test Server answers this computer alone, even asked to answer the network, which a firewall then asks nothing of.</summary>
    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255:The 'ModuleInitializer' attribute should not be used in libraries", Justification = "Only the test runner loads a test assembly, and none of its tests is to listen on the network.")]
    internal static void Start() => AddOnServer.Everywhere = IPAddress.Loopback;
}
