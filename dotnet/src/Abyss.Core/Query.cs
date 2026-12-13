using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A prepared query over a fixed set of components.
/// </summary>
/// <remarks>
/// <para>
/// Resolving is a system's one boundary crossing a frame: it yields the contiguous blocks matching the
/// query, one per Bevy table, and iteration then runs in managed code over spans into native storage.
/// </para>
/// <para>
/// Create a query once and reuse it: the native side keeps its scratch buffers between resolves, so a
/// steady frame allocates nothing on either side.
/// </para>
/// </remarks>
public sealed unsafe class Query : IDisposable
{
    private readonly World _world;
    private readonly int[] _elementSizes;
    private readonly ComponentAccess[] _accesses;

    /// <summary>The component each column selects, so a field view can check it belongs.</summary>
    private readonly ComponentId[] _components;

    /// <summary>Whether each column's values are made of bytes, and so may be written a row at a time.</summary>
    private readonly bool[] _plainData;

    /// <summary>Whether each column holds lists, reached through <see cref="Chunk.GetLists{T}"/>.</summary>
    private readonly bool[] _lists;

    /// <summary>
    /// Whether this query writes a component with a Rust type (the engine's, Bevy's or a plugin's), and
    /// so has to publish its writes through Bevy's change ticks. Fixed by the terms.
    /// </summary>
    private readonly bool _publishesWrites;
    private nint _handle;

    private Query(
        World world,
        nint handle,
        int[] elementSizes,
        ComponentAccess[] accesses,
        ComponentId[] components,
        bool[] plainData,
        bool[] lists,
        bool publishesWrites)
    {
        _world = world;
        _handle = handle;
        _elementSizes = elementSizes;
        _accesses = accesses;
        _components = components;
        _plainData = plainData;
        _lists = lists;
        _publishesWrites = publishesWrites;
    }

    internal static Query Create(
        World world,
        ReadOnlySpan<QueryTerm> terms,
        ReadOnlySpan<QueryFilter> filters)
    {
        ArgumentNullException.ThrowIfNull(world);
        world.ThrowIfDisposed();

        if (terms.IsEmpty)
        {
            throw new ArgumentException("A query must have at least one term.", nameof(terms));
        }

        Span<NativeQueryTerm> nativeTerms = terms.Length <= 16
            ? stackalloc NativeQueryTerm[terms.Length]
            : new NativeQueryTerm[terms.Length];

        var sizes = new int[terms.Length];
        var accesses = new ComponentAccess[terms.Length];
        var components = new ComponentId[terms.Length];

        for (int i = 0; i < terms.Length; i++)
        {
            nativeTerms[i] = terms[i].ToNative();
            sizes[i] = terms[i].ElementSize;
            accesses[i] = terms[i].Access;
            components[i] = terms[i].Component;
        }

        Span<NativeQueryFilter> nativeFilters = filters.Length <= 16
            ? stackalloc NativeQueryFilter[filters.Length]
            : new NativeQueryFilter[filters.Length];

        for (int i = 0; i < filters.Length; i++)
        {
            nativeFilters[i] = filters[i].ToNative();
        }

        nint handle;
        fixed (NativeQueryTerm* t = nativeTerms)
        fixed (NativeQueryFilter* f = nativeFilters)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_query_create(
                    world.Handle,
                    t,
                    (uint)terms.Length,
                    f,
                    (uint)filters.Length,
                    &handle));
        }

        // Decided here rather than left to the caller, for the reason PublishWrites explains. A
        // plugin's systems watch its components the way Bevy's propagation watches a transform,
        // so the rule is "Rust might be looking", not "the engine declared it".
        bool publishes = false;
        var plain = new bool[terms.Length];
        var lists = new bool[terms.Length];
        for (int i = 0; i < terms.Length; i++)
        {
            ComponentTraits traits = world.TraitsOf(terms[i].Component);
            publishes |= terms[i].Access == ComponentAccess.Write && (traits & ComponentTraits.Rust) != 0;
            plain[i] = (traits & ComponentTraits.PlainData) != 0;
            lists[i] = (traits & ComponentTraits.List) != 0;
        }

        return new Query(world, handle, sizes, accesses, components, plain, lists, publishes);
    }

    /// <summary>Number of components this query touches, and so of columns per chunk.</summary>
    public int ColumnCount => _elementSizes.Length;

    /// <summary>The world this query belongs to.</summary>
    public World World => _world;

    /// <summary>
    /// Recomputes the set of matching chunks and returns a view over them.
    /// </summary>
    /// <remarks>
    /// Call it every frame: chunks held across a structural change are what the version stamp catches.
    /// </remarks>
    public ChunkCollection Resolve()
    {
        ThrowIfDisposed();
        _world.ThrowIfDisposed();

        NativeChunk* chunks;
        uint count;
        ulong version;

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_query_resolve(_world.Handle, _handle, &chunks, &count, &version));

        // Resolution does not change the world's shape, but reading the stamp back keeps the
        // managed mirror authoritative even if the native version moved for a reason C# did not
        // initiate.
        _world.RefreshVersion();

        return new ChunkCollection(this, chunks, count, version);
    }

    /// <summary>Marks it a predicted system's: on a player's machine it then sees only the copies that player predicts.</summary>
    internal void SetPredicted(bool predicted)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_query_set_predicted(_handle, predicted ? (byte)1 : (byte)0));
    }

    /// <summary>
    /// Releases the borrows this query holds in the world's ledger.
    /// </summary>
    /// <remarks>
    /// A no-op unless <see cref="World.BorrowChecking"/> is on. Disposing the <see cref="ChunkCollection"/>
    /// <see cref="Resolve"/> returned calls it, hence the <c>using</c> form.
    /// </remarks>
    public void Release()
    {
        // The common case in a release build is that there is nothing to release, and finding
        // that out must not cost a boundary crossing.
        if (!_world.BorrowCheckingCached || _handle == 0 || _world.Handle == 0)
        {
            return;
        }

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_query_release(_world.Handle, _handle));
    }

    /// <summary>
    /// Marks every write column in the resolved chunks as changed, so Bevy-side change detection
    /// sees what C# wrote.
    /// </summary>
    /// <remarks>
    /// A span write bypasses Bevy's change ticks, so a system whose results Bevy systems watch through
    /// <c>Changed&lt;T&gt;</c> calls this after running: one pass over the tick arrays, once a frame.
    /// </remarks>
    public void MarkChanged()
    {
        ThrowIfDisposed();
        _world.ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_query_mark_changed(_world.Handle, _handle));
    }

    /// <summary>
    /// Publishes this query's writes to Bevy's change detection, if it writes anything that needs
    /// it.
    /// </summary>
    /// <remarks>
    /// As <see cref="Schedule"/> does for a system: span writes bypass Bevy's change ticks, which drive its
    /// transform propagation, so an unpublished <see cref="Transform"/> write outside a schedule moves
    /// nothing, silently.
    /// </remarks>
    internal void PublishWrites()
    {
        if (!_publishesWrites || _handle == 0 || _world.Handle == 0)
        {
            return;
        }

        MarkChanged();
    }

    /// <summary>Releases the native query.</summary>
    public void Dispose()
    {
        if (_handle != 0)
        {
            AbyssFfi.abyss_query_destroy(_handle);
            _handle = 0;
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>Releases the native query if <see cref="Dispose"/> was never called.</summary>
    ~Query() => Dispose();

    internal int ElementSizeOf(int column) => _elementSizes[column];

    internal ComponentAccess AccessOf(int column) => _accesses[column];

    internal ComponentId ComponentOf(int column) => _components[column];

    internal bool IsPlainData(int column) => _plainData[column];

    internal bool IsList(int column) => _lists[column];

    /// <summary>Whether writes through this query are published to Bevy's change detection.</summary>
    internal bool PublishesWrites => _publishesWrites;

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_handle == 0, typeof(Query));
}
