using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.Agents.Tests;

/// <summary>The engine's thread in a test: work posted is done at once, on the thread that posts it.</summary>
internal sealed class Immediately(World world) : IEngineGateway
{
    private readonly Lock _one = new();

    // Calls arrive on the server's threads; the engine's world is used by one at a time, as the editor's
    // frame loop uses it.
    public void Post(Action<World> work)
    {
        lock (_one)
        {
            work(world);
        }
    }
}
