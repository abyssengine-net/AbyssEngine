using System.Runtime.CompilerServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// The chunks a <see cref="Query"/> resolved to. Enumerate with <c>foreach</c>.
/// </summary>
/// <remarks>
/// A <c>ref struct</c>, so it cannot be stored in a field, boxed or captured: its pointers are valid only
/// until the next resolve or structural change.
/// </remarks>
public readonly unsafe ref struct ChunkCollection
{
    private readonly Query _query;
    private readonly NativeChunk* _chunks;
    private readonly uint _count;
    private readonly ulong _version;

    internal ChunkCollection(Query query, NativeChunk* chunks, uint count, ulong version)
    {
        _query = query;
        _chunks = chunks;
        _count = count;
        _version = version;
    }

    /// <summary>Number of chunks. One per Bevy table matching the query.</summary>
    public int Length => (int)_count;

    /// <summary>
    /// The resolved chunk array, for handing straight back to a native body.
    /// </summary>
    /// <remarks>
    /// Internal, as it is what this type keeps from escaping; a native system passes it back within the
    /// same call, which is as long as it is valid.
    /// </remarks>
    internal NativeChunk* Pointer => _chunks;

    /// <summary>The query these chunks were resolved from; null for a system without one.</summary>
    internal Query Query => _query;

    /// <summary>The world's version when these chunks were resolved.</summary>
    internal ulong Version => _version;

    /// <summary>Total entities across every chunk.</summary>
    public int EntityCount
    {
        get
        {
            int total = 0;
            for (uint i = 0; i < _count; i++)
            {
                total += (int)_chunks[i].Count;
            }

            return total;
        }
    }

    /// <summary>Gets one chunk by index.</summary>
    public Chunk this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, _count);
            return new Chunk(_query, _chunks + index, _version);
        }
    }

    /// <summary>Returns an enumerator over the chunks.</summary>
    public Enumerator GetEnumerator() => new(this);

    /// <summary>
    /// Releases the borrows the resolve took, when borrow checking is on.
    /// </summary>
    /// <remarks>
    /// <c>using var chunks = query.Resolve();</c> ends the borrows where the spans' scope ends. Inside a
    /// registered system it is not needed: its borrows are scoped around its whole run.
    /// </remarks>
    public void Dispose()
    {
        ParallelBody.ThrowIfInside("ChunkCollection.Dispose");

        // Publishing before releasing, because the borrow is what says the writes are finished.
        _query.PublishWrites();
        _query.Release();
    }

    /// <summary>Allocation-free enumerator over <see cref="ChunkCollection"/>.</summary>
    public ref struct Enumerator
    {
        private readonly ChunkCollection _chunks;
        private int _index;

        internal Enumerator(ChunkCollection chunks)
        {
            _chunks = chunks;
            _index = -1;
        }

        /// <summary>The current chunk.</summary>
        public readonly Chunk Current => _chunks[_index];

        /// <summary>Advances to the next chunk.</summary>
        public bool MoveNext() => ++_index < _chunks.Length;
    }
}

/// <summary>
/// One contiguous block of entities, exposing each queried component as a span over Bevy's own
/// storage.
/// </summary>
/// <remarks>
/// Spans obtained here point into native memory. Writing to one writes to the world; no copy is
/// made in either direction.
/// </remarks>
public readonly unsafe ref struct Chunk
{
    private readonly Query _query;
    private readonly NativeChunk* _chunk;
    private readonly ulong _version;

    internal Chunk(Query query, NativeChunk* chunk, ulong version)
    {
        _query = query;
        _chunk = chunk;
        _version = version;
    }

    /// <summary>Number of entities in this chunk.</summary>
    public int Count
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (int)_chunk->Count;
    }

    /// <summary>
    /// The entity ids of this chunk's rows, in the same order as every component column.
    /// </summary>
    /// <remarks>
    /// Each value is a Bevy <c>Entity</c> in its packed 64-bit form: index in the low 32 bits,
    /// generation in the high 32.
    /// </remarks>
    public ReadOnlySpan<ulong> Entities
    {
        get
        {
            ThrowIfStale();
            return new ReadOnlySpan<ulong>(_chunk->Entities, Count);
        }
    }

    /// <summary>
    /// Gets a writable span over one component column.
    /// </summary>
    /// <typeparam name="T">
    /// The component struct. Must be the same size as the registered component; a mismatch is
    /// rejected rather than reinterpreted, because reinterpreting native storage as the wrong
    /// type is unrecoverable.
    /// </typeparam>
    /// <param name="column">Index of the column, matching the order the query's terms were given.</param>
    /// <exception cref="InvalidOperationException">
    /// The column was declared read-only, holds a component whose values are not plain data -
    /// Bevy's or a plugin's, which <see cref="GetFieldView{T}"/> writes a field at a time - or the
    /// chunk's pointers have gone stale.
    /// </exception>
    public Span<T> GetSpan<T>(int column)
        where T : unmanaged
    {
        // Bounds first: the access lookup below indexes an array, and would otherwise report an
        // out-of-range column as IndexOutOfRangeException from inside the query.
        ValidateColumn(column);

        if (_query.AccessOf(column) != ComponentAccess.Write)
        {
            throw new InvalidOperationException(
                $"Column {column} was declared with {ComponentAccess.Read} access. Build the term " +
                $"with Write() to obtain a writable span, or use {nameof(GetReadOnlySpan)}.");
        }

        // A whole row written from C# is a byte pattern chosen by C#, and for a component that
        // holds a handle, an enum or a string that is not a value of it. The fields the engine
        // describes are the part every bit pattern is good for, and those are what a field view
        // writes; reading a whole row stays open, because bytes read are only bytes.
        if (!_query.IsPlainData(column))
        {
            throw new InvalidOperationException(
                $"Column {column} holds component {_query.ComponentOf(column).Value}, which has a " +
                "Rust type of its own — Bevy's or a plugin's — and is not plain data, so a whole " +
                $"row cannot be written from C#. Write its fields with {nameof(GetFieldView)}, or " +
                $"read it with {nameof(GetReadOnlySpan)}.");
        }

        return new Span<T>(ColumnPointer<T>(column), Count);
    }

    /// <summary>
    /// Gets the lists of one column, one for each row: a list component's, each to read and write
    /// in place. See <see cref="DynamicList{T}"/>.
    /// </summary>
    /// <typeparam name="T">The plain-data struct one item is; must be the size the list says.</typeparam>
    /// <param name="column">Index of the column, matching the order the query's terms were given.</param>
    /// <exception cref="InvalidOperationException">
    /// The column was declared read-only, holds no lists, or the chunk's pointers have gone stale.
    /// </exception>
    public ListColumn<T> GetLists<T>(int column)
        where T : unmanaged
    {
        ValidateColumn(column);

        if (_query.AccessOf(column) != ComponentAccess.Write)
        {
            throw new InvalidOperationException(
                $"Column {column} was declared with {ComponentAccess.Read} access. Build the term " +
                $"with Write() to change its lists, or use {nameof(GetReadOnlyLists)}.");
        }

        return new ListColumn<T>(ListHeaders(column), Count, _query.World, _version);
    }

    /// <summary>Gets the lists of one column, one for each row, to read.</summary>
    /// <typeparam name="T">The plain-data struct one item is; must be the size the list says.</typeparam>
    /// <param name="column">Index of the column, matching the order the query's terms were given.</param>
    /// <exception cref="InvalidOperationException">The column holds no lists, or the chunk's pointers have gone stale.</exception>
    public ReadOnlyListColumn<T> GetReadOnlyLists<T>(int column)
        where T : unmanaged
        => new(ListHeaders(column), Count, _query.World, _version);

    /// <summary>Gets the children of each row of one column, Bevy's <c>Children</c>, to read.</summary>
    /// <param name="column">Index of the column, matching the order the query's terms were given.</param>
    /// <exception cref="InvalidOperationException">
    /// The column holds no <c>Children</c>, its term not <see cref="World.Children"/>'s, or the
    /// chunk's pointers have gone stale.
    /// </exception>
    public ChildrenColumn GetChildren(int column) =>
        new((byte*)Holding(column, _query.World.KnownChildren, "Children"), _query.ElementSizeOf(column), Count);

    /// <summary>Gets the name of each row of one column, Bevy's <c>Name</c>, to read.</summary>
    /// <param name="column">Index of the column, matching the order the query's terms were given.</param>
    /// <exception cref="InvalidOperationException">
    /// The column holds no <c>Name</c>, its term not <see cref="World.Name"/>'s, or the chunk's
    /// pointers have gone stale.
    /// </exception>
    public NameColumn GetNames(int column) =>
        new((byte*)Holding(column, _query.World.KnownName, "Name"), _query.ElementSizeOf(column), Count);

    /// <summary>One column's values, checked to be of the one of Bevy's components <paramref name="what"/> is, read only through the engine.</summary>
    private void* Holding(int column, ComponentId? held, string what)
    {
        ValidateColumn(column);

        if (held is not ComponentId component || _query.ComponentOf(column) != component)
        {
            throw new InvalidOperationException(
                $"Column {column} holds component {_query.ComponentOf(column).Value}, which is not Bevy's {what}. " +
                $"Build its term with world.{what}().Read().");
        }

        ThrowIfStale();
        return _chunk->Columns[column];
    }

    /// <summary>Where the headers of one column's lists are, a row's after another's: for the engine's own walks over items it does not have a type for.</summary>
    internal NativeListHeader* ListHeadersOf(int column) => ListHeaders(column);

    private NativeListHeader* ListHeaders(int column)
    {
        ValidateColumn(column);

        if (!_query.IsList(column))
        {
            throw new InvalidOperationException(
                $"Column {column} holds component {_query.ComponentOf(column).Value}, which is not a list. " +
                $"Read it with {nameof(GetSpan)} or {nameof(GetReadOnlySpan)}.");
        }

        ThrowIfStale();
        return (NativeListHeader*)_chunk->Columns[column];
    }

    /// <summary>Gets a read-only span over one component column.</summary>
    /// <typeparam name="T">The component struct; must match the registered element size.</typeparam>
    /// <param name="column">Index of the column, matching the order the query's terms were given.</param>
    public ReadOnlySpan<T> GetReadOnlySpan<T>(int column)
        where T : unmanaged
        => new(ColumnPointer<T>(column), Count);

    /// <summary>
    /// Gets a view over one <i>field</i> of a written column, at the offset the engine reported, to
    /// read and write.
    /// </summary>
    /// <remarks>
    /// For components C# cannot mirror safely: anything Bevy or a plugin declares, <c>#[repr(Rust)]</c>, the
    /// offset from <see cref="ComponentLayout"/>. Prefer <see cref="GetSpan{T}"/> where the layout is known:
    /// this strides a whole component per value. A column only read is viewed with
    /// <see cref="GetReadOnlyFieldView{T}"/>.
    /// </remarks>
    /// <typeparam name="T">Must match the field's <see cref="ComponentField.Kind"/>.</typeparam>
    /// <param name="column">Index of the column the field belongs to.</param>
    /// <param name="field">The field, from the component's layout.</param>
    /// <exception cref="InvalidOperationException">
    /// The column was declared read-only, the field names an entity (<see cref="FieldKind.Entity"/>), which
    /// a system reads and never writes, <typeparamref name="T"/> is not what the field holds, the field is
    /// another component's, or the chunk's pointers have gone stale.
    /// </exception>
    public FieldView<T> GetFieldView<T>(int column, ComponentField field)
        where T : unmanaged
    {
        byte* origin = FieldOrigin<T>(column, field);

        if (_query.AccessOf(column) != ComponentAccess.Write)
        {
            throw new InvalidOperationException(
                $"Column {column} was declared with {ComponentAccess.Read} access. Build the term " +
                $"with Write() to write its fields, or use {nameof(GetReadOnlyFieldView)}.");
        }

        // A parent is changed through commands, which keep the hierarchy whole, whatever the column
        // was asked for (`FieldKind.Entity`).
        if (!field.Kind.Writable())
        {
            throw new InvalidOperationException(
                $"Field '{field.Name}' names an entity, which a system reads and never writes; read it " +
                $"with {nameof(GetReadOnlyFieldView)}, and change a parent through commands.");
        }

        return new FieldView<T>(origin, Count, _query.ElementSizeOf(column), field.Count);
    }

    /// <summary>
    /// Gets a view over one <i>field</i> of a column, read or written, at the offset the engine reported,
    /// to read.
    /// </summary>
    /// <typeparam name="T">Must match the field's <see cref="ComponentField.Kind"/>.</typeparam>
    /// <param name="column">Index of the column the field belongs to.</param>
    /// <param name="field">The field, from the component's layout.</param>
    /// <exception cref="InvalidOperationException">
    /// <typeparamref name="T"/> is not what the field holds, the field is another component's, or the
    /// chunk's pointers have gone stale.
    /// </exception>
    public ReadOnlyFieldView<T> GetReadOnlyFieldView<T>(int column, ComponentField field)
        where T : unmanaged
        => new(FieldOrigin<T>(column, field), Count, _query.ElementSizeOf(column), field.Count);

    /// <summary>Where one field's first value is in a column, checked to be the column's and of <typeparamref name="T"/>.</summary>
    private byte* FieldOrigin<T>(int column, ComponentField field)
        where T : unmanaged
    {
        ValidateColumn(column);

        if (typeof(T) != field.Kind.ClrType())
        {
            throw new InvalidOperationException(
                $"Field '{field.Name}' holds {field.Kind} ({field.Kind.ClrType().Name}), but " +
                $"{typeof(T).Name} was asked for. Reading a field as the wrong type would " +
                "reinterpret native memory.");
        }

        // Checked by identity rather than by whether the offset happens to fit. A field from
        // another component can easily land inside this one's bytes - the probe's 8-byte double
        // sits comfortably inside a 12-byte Position - and a size check would wave that through
        // and reinterpret unrelated memory.
        ComponentId owner = _query.ComponentOf(column);
        if (field.Component != owner)
        {
            throw new InvalidOperationException(
                $"Field '{field.Name}' describes component {field.Component.Value}, but column " +
                $"{column} holds component {owner.Value}. The layout does not belong to this " +
                "column.");
        }

        int stride = _query.ElementSizeOf(column);
        if (field.Offset + field.Size > stride)
        {
            throw new InvalidOperationException(
                $"Field '{field.Name}' claims bytes {field.Offset}..{field.Offset + field.Size} " +
                $"of a {stride}-byte component, which is not a layout the engine reported.");
        }

        ThrowIfStale();
        return (byte*)_chunk->Columns[column] + field.Offset;
    }

    private void ValidateColumn(int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, _query.ColumnCount);
    }

    private void* ColumnPointer<T>(int column)
        where T : unmanaged
    {
        ValidateColumn(column);

        // A row of a list holds where its items are, which is the engine's to read.
        if (_query.IsList(column))
        {
            throw new InvalidOperationException(
                $"Column {column} holds lists. Reach them with {nameof(GetLists)} or {nameof(GetReadOnlyLists)}.");
        }

        int expected = _query.ElementSizeOf(column);
        if (sizeof(T) != expected)
        {
            throw new InvalidOperationException(
                $"Column {column} holds {expected}-byte elements, but {typeof(T).Name} is " +
                $"{sizeof(T)} bytes. Reading a column as the wrong type would corrupt the world.");
        }

        ThrowIfStale();
        return _chunk->Columns[column];
    }

    /// <summary>
    /// Verifies the world has not changed shape since these chunks were resolved.
    /// </summary>
    /// <remarks>
    /// A structural change may move entities and reallocate columns, so the pointers may dangle: an
    /// exception naming the cause, instead of a read of freed memory. One compare per column per chunk.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ThrowIfStale()
    {
        if (_query.World.Version != _version)
        {
            throw new InvalidOperationException(
                $"These chunks were resolved at world version {_version}, but the world is now at " +
                $"{_query.World.Version}. A structural change invalidated them; call Resolve() again.");
        }
    }
}
