using System.Runtime.ExceptionServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// What <see cref="SystemContext.ForEachChunkParallel"/> runs for each slice of the system's
/// chunks: a part of one chunk, on whichever thread took it.
/// </summary>
/// <param name="chunk">The slice, a chunk of its own: its spans start at the slice's first row.</param>
/// <param name="context">
/// The system's context as a slice sees it: the delta time, the frame, the resources it reads and
/// the editor's selection. Nothing that changes the world - see
/// <see cref="SystemContext.ForEachChunkParallel"/>.
/// </param>
public delegate void ParallelChunkBody(Chunk chunk, in SystemContext context);

/// <summary>
/// Whether this thread is running a slice of <see cref="SystemContext.ForEachChunkParallel"/>, and
/// the refusal of what a slice may not do.
/// </summary>
/// <remarks>
/// A slice runs beside other slices of the same system, so anything the world keeps for the system
/// as a whole - its command buffer, its gizmos, the world's own calls - would be written from
/// several threads at once. The context a slice is given refuses them; this catches the same done
/// through something the body brought with it, a buffer or the world kept in a field.
/// </remarks>
internal static class ParallelBody
{
    [ThreadStatic]
    private static bool t_inside;

    /// <summary>Throws if this thread is inside a slice.</summary>
    /// <param name="what">What was used, for the message: <c>"context.Commands"</c>, <c>"The world"</c>.</param>
    internal static void ThrowIfInside(string what)
    {
        if (t_inside)
        {
            throw Refusal(what);
        }
    }

    /// <summary>The exception for <paramref name="what"/> used inside a slice.</summary>
    internal static InvalidOperationException Refusal(string what) => new(
        $"{what} cannot be used inside {nameof(SystemContext.ForEachChunkParallel)}'s body, which runs " +
        "on several threads at once. Read what the body needs before the call, and record commands, " +
        "draw gizmos, write resources and call the world after it.");

    internal static void Enter() => t_inside = true;

    internal static void Leave() => t_inside = false;
}

/// <summary>
/// One run of <see cref="SystemContext.ForEachChunkParallel"/>: the slices, and the threads taking them
/// one at a time until none are left.
/// </summary>
/// <remarks>
/// <para>
/// It runs on the .NET thread pool and allocates nothing after a frame or two: a run is a work item
/// queued once per helping thread, the same object each time, kept for the next run once the last
/// thread releases it. The calling thread takes slices too, so the run finishes even if no pool thread
/// arrives.
/// </para>
/// <para>
/// Work is split as Bevy splits a parallel query: rows divided by threads times slices per thread,
/// never below a minimum, each slice a range of rows within one table, never two (bevy_ecs 0.20.1, MIT
/// OR Apache-2.0, <c>src/batching.rs:94-105</c> and <c>src/query/state.rs:1667-1681</c>); here four slices
/// per thread and at least 1,024 rows, where Bevy's defaults are one and one. A slice's spans are spans
/// of one table. A throwing body stops the slices not yet started, and the first exception is thrown on
/// the calling thread, as the body's own would have been.
/// </para>
/// </remarks>
internal sealed unsafe class ParallelSlices : IThreadPoolWorkItem
{
    /// <summary>How many slices each thread is given, about: enough that one late is made up for.</summary>
    private const int SlicesPerThread = 4;

    private static readonly Stack<ParallelSlices> Kept = new();

    private readonly ManualResetEventSlim _done = new(false);

    private Query? _query;
    private NativeChunk* _chunks;
    private ulong _version;
    private nint* _resources;
    private int _resourceCount;
    private float _deltaTime;
    private long _frame;
    private EditorSelection? _selection;
    private ParallelChunkBody? _body;

    /// <summary>The system the slices are of and its plugin, while the Profiler times it: what the pool's threads run them as.</summary>
    private string? _system;
    private Type? _plugin;

    /// <summary>For each slice: its chunk, its first row and how many rows.</summary>
    private int[] _sliceChunk = [];
    private int[] _sliceStart = [];
    private int[] _sliceLength = [];
    private int _sliceCount;

    /// <summary>Slices taken, counting past the end once every slice is.</summary>
    private int _next;

    /// <summary>Slices finished, run or skipped.</summary>
    private int _finished;

    /// <summary>1 once a slice has thrown, so those not begun are skipped.</summary>
    private int _failed;
    private ExceptionDispatchInfo? _error;

    /// <summary>The asking thread and every queued helper that has not yet let go.</summary>
    private int _holders;

    private ParallelSlices()
    {
    }

    /// <summary>
    /// Runs <paramref name="body"/> over <paramref name="chunks"/> a slice at a time, across the
    /// pool's threads and this one, and returns when every slice has run.
    /// </summary>
    internal static void Run(
        ChunkCollection chunks,
        int minimumSlice,
        float deltaTime,
        long frame,
        nint* resources,
        int resourceCount,
        EditorSelection selection,
        ParallelChunkBody body)
    {
        int total = chunks.EntityCount;
        if (total == 0)
        {
            return;
        }

        // A few slices a thread, so a thread that started late or ran slow is made up for by the
        // others, and no slice so small that taking it costs more than running it.
        int threads = Environment.ProcessorCount;
        int slices = threads * SlicesPerThread;
        int size = Math.Max(minimumSlice, (int)(((long)total + slices - 1) / slices));

        ParallelSlices run = Take();
        run._query = chunks.Query;
        run._chunks = chunks.Pointer;
        run._version = chunks.Version;
        run._resources = resources;
        run._resourceCount = resourceCount;
        run._deltaTime = deltaTime;
        run._frame = frame;
        run._selection = selection;
        run._body = body;
        (run._system, run._plugin) = HostProfile.RunningHere;
        run.Slice(chunks, size);

        int helpers = Math.Min(run._sliceCount - 1, threads - 1);
        run._next = 0;
        run._finished = 0;
        run._failed = 0;
        run._error = null;
        run._done.Reset();
        run._holders = 1 + helpers;

        for (int i = 0; i < helpers; i++)
        {
            ThreadPool.UnsafeQueueUserWorkItem(run, preferLocal: false);
        }

        run.Work();
        if (Volatile.Read(ref run._finished) < run._sliceCount)
        {
            run._done.Wait();
        }

        ExceptionDispatchInfo? error = run._error;

        // Nothing is kept alive by a run waiting in the pool, and a helper that comes late finds
        // every slice taken before it reads any of this.
        run._query = null;
        run._chunks = null;
        run._resources = null;
        run._selection = null;
        run._body = null;
        run._error = null;
        run._system = null;
        run._plugin = null;
        run.LetGo();

        error?.Throw();
    }

    /// <inheritdoc/>
    void IThreadPoolWorkItem.Execute()
    {
        // A slice is its system's work whichever thread runs it, so the sections opened in one the
        // pool runs are under the system, as those of the slices the system's own thread runs are.
        string? system = _system;
        if (system is not null)
        {
            HostProfile.Running(system, _plugin);
        }

        try
        {
            Work();
        }
        finally
        {
            if (system is not null)
            {
                HostProfile.Running(null, null);
            }
        }

        LetGo();
    }

    private static ParallelSlices Take()
    {
        lock (Kept)
        {
            if (Kept.TryPop(out ParallelSlices? kept))
            {
                return kept;
            }
        }

        return new ParallelSlices();
    }

    private void LetGo()
    {
        if (Interlocked.Decrement(ref _holders) != 0)
        {
            return;
        }

        lock (Kept)
        {
            Kept.Push(this);
        }
    }

    /// <summary>Cuts every chunk into slices of <paramref name="size"/> rows, the last of each chunk shorter.</summary>
    private void Slice(ChunkCollection chunks, int size)
    {
        int count = 0;
        for (int c = 0; c < chunks.Length; c++)
        {
            count += (int)((_chunks[c].Count + (uint)size - 1) / (uint)size);
        }

        if (_sliceChunk.Length < count)
        {
            _sliceChunk = new int[count];
            _sliceStart = new int[count];
            _sliceLength = new int[count];
        }

        int slice = 0;
        for (int c = 0; c < chunks.Length; c++)
        {
            int rows = (int)_chunks[c].Count;
            for (int start = 0; start < rows; start += size)
            {
                _sliceChunk[slice] = c;
                _sliceStart[slice] = start;
                _sliceLength[slice] = Math.Min(size, rows - start);
                slice++;
            }
        }

        _sliceCount = count;
    }

    /// <summary>Takes slices and runs them until none are left.</summary>
    private void Work()
    {
        while (true)
        {
            int slice = Interlocked.Increment(ref _next) - 1;
            if (slice >= _sliceCount)
            {
                return;
            }

            if (Volatile.Read(ref _failed) == 0)
            {
                try
                {
                    RunSlice(slice);
                }
                catch (Exception error)
                {
                    if (Interlocked.Exchange(ref _failed, 1) == 0)
                    {
                        _error = ExceptionDispatchInfo.Capture(error);
                    }
                }
            }

            if (Interlocked.Increment(ref _finished) == _sliceCount)
            {
                _done.Set();
            }
        }
    }

    /// <summary>
    /// Runs the body over one slice: a chunk of its own on the stack, whose entities and columns
    /// start at the slice's first row.
    /// </summary>
    private void RunSlice(int slice)
    {
        Query query = _query!;
        NativeChunk* whole = _chunks + _sliceChunk[slice];
        int start = _sliceStart[slice];

        int columns = query.ColumnCount;
        byte** starts = stackalloc byte*[columns];
        for (int c = 0; c < columns; c++)
        {
            starts[c] = whole->Columns[c] + ((nint)start * query.ElementSizeOf(c));
        }

        NativeChunk part = new()
        {
            Entities = whole->Entities + start,
            Columns = starts,
            Count = (uint)_sliceLength[slice],
        };

        ParallelBody.Enter();
        try
        {
            var context = new SystemContext(
                new ChunkCollection(query, &part, 1, _version),
                _deltaTime,
                _frame,
                _resources,
                _resourceCount,
                _selection!);
            _body!(new Chunk(query, &part, _version), in context);
        }
        finally
        {
            ParallelBody.Leave();
        }
    }
}
