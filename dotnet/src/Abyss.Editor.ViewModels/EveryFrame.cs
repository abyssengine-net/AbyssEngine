using System.Collections.Concurrent;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Work done once each frame on the engine's thread, between the editor's interface and the game's frame, until
/// it says it is done: what an AI agent's input plays into the game over frames, and its waits.
/// </summary>
/// <remarks>
/// Work posted to the engine (<see cref="IEngineGateway.Post"/>) all runs in one frame, what it posts in turn
/// included, so it cannot wait for the next one; this runs each piece once a frame.
/// </remarks>
public sealed class EveryFrame
{
    private readonly ConcurrentQueue<Job> _added = new();
    private readonly List<Job> _running = [];

    /// <summary>
    /// Runs <paramref name="work"/> once each frame from the next, given the world and the time since the frame
    /// before, until it says it is done. Any thread.
    /// </summary>
    /// <param name="work">The frame's work; true once there is no more.</param>
    /// <returns>Done once the work is, or faulted with what it threw, which ends it.</returns>
    public Task Run(Func<World, TimeSpan, bool> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var job = new Job(work);
        _added.Enqueue(job);
        return job.Done.Task;
    }

    /// <summary>Whether any work is running, or waits for the next frame.</summary>
    public bool Busy => _running.Count > 0 || !_added.IsEmpty;

    /// <summary>Does each piece of work's part of a frame. The editor's to call once a frame, on the engine's thread.</summary>
    /// <param name="world">The world, inside its frame.</param>
    /// <param name="delta">How long since the frame before.</param>
    public void Frame(World world, TimeSpan delta)
    {
        ArgumentNullException.ThrowIfNull(world);
        while (_added.TryDequeue(out Job? added))
        {
            _running.Add(added);
        }

        for (int i = 0; i < _running.Count; i++)
        {
            Job job = _running[i];
            bool done;
            try
            {
                done = job.Work(world, delta);
            }
            catch (Exception failed)
            {
                job.Done.TrySetException(failed);
                done = true;
            }

            if (done)
            {
                job.Done.TrySetResult();
                _running.RemoveAt(i--);
            }
        }
    }

    private sealed record Job(Func<World, TimeSpan, bool> Work)
    {
        public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
