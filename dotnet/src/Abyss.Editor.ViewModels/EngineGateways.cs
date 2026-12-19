using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>What another thread asks of the engine through <see cref="IEngineGateway"/>, and waits for the answer to.</summary>
public static class EngineGateways
{
    /// <summary>
    /// Runs <paramref name="work"/> on the engine thread, inside its next frame, and gives back what it
    /// returns or throws. For a thread that is not the engine's: the engine's own would wait for a frame
    /// that cannot come until it stops waiting.
    /// </summary>
    /// <typeparam name="T">What the work answers.</typeparam>
    /// <param name="engine">The gateway to the engine.</param>
    /// <param name="work">What to run there.</param>
    /// <param name="cancellationToken">Gives up waiting; work not run by then is not run at all.</param>
    /// <returns>What the work returned.</returns>
    public static Task<T> Ask<T>(this IEngineGateway engine, Func<World, T> work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(work);

        // Run asynchronously, so whoever waits carries on off the engine's thread, not inside its frame.
        var answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationTokenRegistration giveUp = cancellationToken.Register(() => answer.TrySetCanceled(cancellationToken));
        engine.Post(world =>
        {
            giveUp.Dispose();
            if (answer.Task.IsCompleted)
            {
                return;
            }

            try
            {
                answer.TrySetResult(work(world));
            }
            catch (Exception failed)
            {
                answer.TrySetException(failed);
            }
        });

        return answer.Task;
    }
}
