using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>Work another thread asks the engine for and waits on: answered with what it returns or throws, or not run at all once given up on.</summary>
public sealed class EngineGatewaysTests
{
    /// <summary>The answer is what the work returned, once the engine has run it in a frame; and what it threw, thrown.</summary>
    [Fact]
    public async Task TheAnswerIsWhatTheWorkReturnedOrThrew()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        var engine = new Queued();

        Task<string> named = engine.Ask(_ => "answered");
        Task<int> failed = engine.Ask<int>(_ => throw new InvalidOperationException("refused"));
        Assert.False(named.IsCompleted);

        engine.Drain(world);
        Assert.Equal("answered", await named);
        Assert.Equal("refused", (await Assert.ThrowsAsync<InvalidOperationException>(() => failed)).Message);
    }

    /// <summary>Work given up on before the engine came to it is not run when it does.</summary>
    [Fact]
    public async Task WorkGivenUpOnIsNotRun()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        var engine = new Queued();
        bool ran = false;

        using var giveUp = new CancellationTokenSource();
        Task<bool> asked = engine.Ask(_ => ran = true, giveUp.Token);
        await giveUp.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => asked);

        engine.Drain(world);
        Assert.False(ran);
    }

    /// <summary>A gateway that runs what is posted when told to, as the editor's frame loop does.</summary>
    private sealed class Queued : IEngineGateway
    {
        private readonly Queue<Action<World>> _work = new();

        public void Post(Action<World> work) => _work.Enqueue(work);

        public void Drain(World world)
        {
            while (_work.TryDequeue(out Action<World>? work))
            {
                work(world);
            }
        }
    }
}
