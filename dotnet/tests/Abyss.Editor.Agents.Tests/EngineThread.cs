using System.Collections.Concurrent;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.Agents.Tests;

/// <summary>
/// The engine's thread in a test that runs the game's frames: a thread of its own, which makes the world and does
/// what is posted to it one piece after another, as the editor's frame loop does. A world runs its frames on the
/// thread that made it, which holds what Bevy keeps to one thread, such as the audio output.
/// </summary>
internal sealed class EngineThread : IEngineGateway, IDisposable
{
    private readonly BlockingCollection<Action> _work = [];
    private readonly ConcurrentQueue<Exception> _failed = new();
    private readonly Thread _thread;
    private World? _world;

    /// <summary>Starts the thread, and makes the world on it with <paramref name="make"/>.</summary>
    public EngineThread(Func<World> make)
    {
        _thread = new Thread(() =>
        {
            foreach (Action work in _work.GetConsumingEnumerable())
            {
                work();
            }
        })
        {
            IsBackground = true,
            Name = "Engine",
        };
        _thread.Start();
        Do(_ => _world = make());
    }

    /// <inheritdoc/>
    public void Post(Action<World> work) => _work.Add(() =>
    {
        try
        {
            work(_world!);
        }
        catch (Exception failed)
        {
            // Kept for Dispose to throw: a posted piece that fails fails the test that posted it.
            _failed.Enqueue(failed);
        }
    });

    /// <summary>Does <paramref name="work"/> on the engine's thread and waits for it; what it throws is thrown here.</summary>
    public T Do<T>(Func<World, T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _work.Add(() =>
        {
            try
            {
                done.SetResult(work(_world!));
            }
            catch (Exception failed)
            {
                done.SetException(failed);
            }
        });
        return done.Task.GetAwaiter().GetResult();
    }

    /// <summary>Does <paramref name="work"/> on the engine's thread and waits for it.</summary>
    public void Do(Action<World> work) => Do(world =>
    {
        work(world);
        return 0;
    });

    /// <summary>Disposes the world on its thread and ends the thread; throws what posted work threw.</summary>
    public void Dispose()
    {
        Do(world => world?.Dispose());
        _work.CompleteAdding();
        _thread.Join();
        _work.Dispose();
        if (!_failed.IsEmpty)
        {
            throw new AggregateException("work posted to the engine failed", _failed);
        }
    }
}
