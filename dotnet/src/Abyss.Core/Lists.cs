using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A list component registered with a <see cref="World"/>: each entity carrying it holds a list of
/// <typeparamref name="T"/>, as many as it needs. See <see cref="AbyssListAttribute"/>.
/// </summary>
/// <typeparam name="T">The plain-data struct one item is.</typeparam>
public readonly struct ListType<T>
    where T : unmanaged
{
    internal ListType(uint id) => Id = new ComponentId(id);

    /// <summary>The native component id.</summary>
    public ComponentId Id { get; }

    /// <summary>A query term that reads each entity's list.</summary>
    public unsafe QueryTerm Read() => new(Id, ComponentAccess.Read, sizeof(NativeListHeader));

    /// <summary>A query term that reads and writes each entity's list: its items, and how many.</summary>
    public unsafe QueryTerm Write() => new(Id, ComponentAccess.Write, sizeof(NativeListHeader));

    /// <summary>A filter requiring entities to carry the list, without selecting it.</summary>
    public QueryFilter With() => new(Id, FilterKind.With);

    /// <summary>A filter requiring entities not to carry the list.</summary>
    public QueryFilter Without() => new(Id, FilterKind.Without);

    /// <summary>Allows a list to be used wherever an untyped id is expected.</summary>
    public static implicit operator ComponentId(ListType<T> type) => type.Id;
}

/// <summary>
/// One entity's list, read and written where the engine keeps it: a view, which code holds while it
/// works on the list and cannot keep.
/// </summary>
/// <remarks>
/// <para>
/// <b>Valid until the world's next structural change</b> - an entity spawned or despawned, a
/// component added or taken away - as a <see cref="Chunk"/> is; used after one, it throws rather
/// than reading memory the change may have moved. A span from <see cref="AsSpan"/> is valid until
/// the list next needs more room, as one from <c>CollectionsMarshal.AsSpan</c> over a
/// <see cref="List{T}"/> is.
/// </para>
/// <para>
/// Growing asks the engine for room and touches only this list, so a system running over its
/// chunks on several threads can grow the lists of its own rows on each of them.
/// </para>
/// </remarks>
/// <typeparam name="T">The plain-data struct one item is.</typeparam>
public readonly unsafe ref struct DynamicList<T>
    where T : unmanaged
{
    private readonly NativeListHeader* _header;
    private readonly World _world;
    private readonly ulong _version;

    internal DynamicList(NativeListHeader* header, World world, ulong version)
    {
        if (header->ItemSize != sizeof(T))
        {
            throw new InvalidOperationException(
                $"The list holds {header->ItemSize}-byte items, but {typeof(T).Name} is {sizeof(T)} bytes. " +
                "Reading a list as items of another type would reinterpret native memory.");
        }

        _header = header;
        _world = world;
        _version = version;
    }

    /// <summary>How many items it holds.</summary>
    public int Count => (int)Math.Min(Header->Len, Header->Capacity);

    /// <summary>How many it has room for before it needs more.</summary>
    public int Capacity => (int)Header->Capacity;

    /// <summary>The item at <paramref name="index"/>, to read or write in place.</summary>
    /// <exception cref="ArgumentOutOfRangeException">No item is there.</exception>
    public ref T this[int index]
    {
        get
        {
            NativeListHeader* header = Header;
            if ((uint)index >= Math.Min(header->Len, header->Capacity))
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, $"The list holds {Count} items.");
            }

            return ref ((T*)header->Data)[index];
        }
    }

    /// <summary>The items it holds, as a span: valid until it next needs more room.</summary>
    public Span<T> AsSpan() => new(Header->Data, Count);

    /// <summary>Adds <paramref name="item"/> at the end.</summary>
    public void Add(in T item)
    {
        int count = Count;
        Reserve(count + 1);
        ((T*)_header->Data)[count] = item;
        _header->Len = (uint)(count + 1);
    }

    /// <summary>Adds every one of <paramref name="items"/> at the end, in order.</summary>
    public void AddRange(ReadOnlySpan<T> items)
    {
        int count = Count;
        Reserve(count + items.Length);
        items.CopyTo(new Span<T>((T*)_header->Data + count, items.Length));
        _header->Len = (uint)(count + items.Length);
    }

    /// <summary>Puts <paramref name="item"/> at <paramref name="index"/>, moving those from there on one along.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is past the end.</exception>
    public void Insert(int index, in T item)
    {
        int count = Count;
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)index, (uint)count, nameof(index));
        Reserve(count + 1);

        Span<T> items = new(_header->Data, count + 1);
        items[index..count].CopyTo(items[(index + 1)..]);
        items[index] = item;
        _header->Len = (uint)(count + 1);
    }

    /// <summary>Takes out the item at <paramref name="index"/>, moving those after it one back.</summary>
    /// <exception cref="ArgumentOutOfRangeException">No item is there.</exception>
    public void RemoveAt(int index)
    {
        int count = Count;
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)count, nameof(index));

        Span<T> items = new(Header->Data, count);
        items[(index + 1)..].CopyTo(items[index..]);
        _header->Len = (uint)(count - 1);
    }

    /// <summary>
    /// Takes out the item at <paramref name="index"/> and puts the last in its place: what
    /// <see cref="RemoveAt"/> does without moving the rest, for a list whose order does not matter.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">No item is there.</exception>
    public void RemoveAtSwapBack(int index)
    {
        int count = Count;
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)count, nameof(index));

        T* items = (T*)Header->Data;
        items[index] = items[count - 1];
        _header->Len = (uint)(count - 1);
    }

    /// <summary>Lets go of every item; the room stays, for the next ones.</summary>
    public void Clear() => Header->Len = 0;

    /// <summary>Makes room for at least <paramref name="capacity"/> items without asking again.</summary>
    public void EnsureCapacity(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        Reserve(capacity);
    }

    /// <summary>A copy of the items it holds.</summary>
    public T[] ToArray() => AsSpan().ToArray();

    /// <summary>Walks the items in order, each to read or write in place.</summary>
    public Span<T>.Enumerator GetEnumerator() => AsSpan().GetEnumerator();

    /// <summary>The header, checked to be where it was.</summary>
    private NativeListHeader* Header
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            if (_world.Version != _version)
            {
                throw new InvalidOperationException(
                    $"This list was reached at world version {_version}, but the world is now at {_world.Version}. " +
                    "A structural change may have moved it; reach it again.");
            }

            return _header;
        }
    }

    private void Reserve(int capacity)
    {
        NativeListHeader* header = Header;
        if (capacity <= header->Capacity)
        {
            return;
        }

        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_list_reserve(header, (uint)capacity), nameof(AbyssFfi.abyss_list_reserve));
    }
}

/// <summary>One entity's list, to read: a view, as <see cref="DynamicList{T}"/> is.</summary>
/// <typeparam name="T">The plain-data struct one item is.</typeparam>
public readonly unsafe ref struct ReadOnlyDynamicList<T>
    where T : unmanaged
{
    private readonly DynamicList<T> _list;

    internal ReadOnlyDynamicList(NativeListHeader* header, World world, ulong version) =>
        _list = new DynamicList<T>(header, world, version);

    /// <summary>How many items it holds.</summary>
    public int Count => _list.Count;

    /// <summary>The item at <paramref name="index"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">No item is there.</exception>
    public ref readonly T this[int index] => ref _list[index];

    /// <summary>The items it holds, as a span.</summary>
    public ReadOnlySpan<T> AsSpan() => _list.AsSpan();

    /// <summary>A copy of the items it holds.</summary>
    public T[] ToArray() => _list.ToArray();

    /// <summary>Walks the items in order.</summary>
    public ReadOnlySpan<T>.Enumerator GetEnumerator() => AsSpan().GetEnumerator();
}

/// <summary>The lists of a chunk's rows, one for each, in the order of its entities.</summary>
/// <typeparam name="T">The plain-data struct one item is.</typeparam>
public readonly unsafe ref struct ListColumn<T>
    where T : unmanaged
{
    private readonly NativeListHeader* _first;
    private readonly int _count;
    private readonly World _world;
    private readonly ulong _version;

    internal ListColumn(NativeListHeader* first, int count, World world, ulong version)
    {
        _first = first;
        _count = count;
        _world = world;
        _version = version;
    }

    /// <summary>How many rows it has.</summary>
    public int Length => _count;

    /// <summary>The list of the row at <paramref name="row"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The chunk has no such row.</exception>
    public DynamicList<T> this[int row]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)row, (uint)_count, nameof(row));
            return new DynamicList<T>(_first + row, _world, _version);
        }
    }
}

/// <summary>The lists of a chunk's rows, to read.</summary>
/// <typeparam name="T">The plain-data struct one item is.</typeparam>
public readonly unsafe ref struct ReadOnlyListColumn<T>
    where T : unmanaged
{
    private readonly NativeListHeader* _first;
    private readonly int _count;
    private readonly World _world;
    private readonly ulong _version;

    internal ReadOnlyListColumn(NativeListHeader* first, int count, World world, ulong version)
    {
        _first = first;
        _count = count;
        _world = world;
        _version = version;
    }

    /// <summary>How many rows it has.</summary>
    public int Length => _count;

    /// <summary>The list of the row at <paramref name="row"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The chunk has no such row.</exception>
    public ReadOnlyDynamicList<T> this[int row]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)row, (uint)_count, nameof(row));
            return new ReadOnlyDynamicList<T>(_first + row, _world, _version);
        }
    }
}

/// <summary>What one item of a list component is: how big, and where its fields are.</summary>
/// <param name="Component">The list component.</param>
/// <param name="ItemSize">How big one item is, in bytes.</param>
/// <param name="ItemAlign">How aligned one item is.</param>
/// <param name="Fields">Where each field is in an item, as offsets into it.</param>
public sealed record ListLayout(ComponentId Component, int ItemSize, int ItemAlign, IReadOnlyList<ComponentField> Fields);

public sealed unsafe partial class World
{
    /// <summary>The list components registered here, by id.</summary>
    private readonly HashSet<uint> _lists = [];

    /// <summary>
    /// Registers a list component whose items are <typeparamref name="T"/>, with where its fields are
    /// and how to show them, as <see cref="RegisterComponent{T}(ReadOnlySpan{ComponentFieldSpec}, ReadOnlySpan{FieldHint}, string?, in T)"/>
    /// registers a component; <paramref name="start"/> is what a new item starts as. The generator
    /// behind <see cref="AbyssListAttribute"/> calls this.
    /// </summary>
    /// <typeparam name="T">The plain-data struct one item is.</typeparam>
    /// <param name="fields">Where an item's fields are.</param>
    /// <param name="hints">How to show them.</param>
    /// <param name="name">The name the engine knows it by; defaults to the type's.</param>
    /// <param name="start">A new item, as it starts.</param>
    /// <exception cref="ArgumentException">A hint does not fit the fields.</exception>
    /// <exception cref="AbyssException">The fields do not fit an item, or the item has no size.</exception>
    public ListType<T> RegisterList<T>(
        ReadOnlySpan<ComponentFieldSpec> fields,
        ReadOnlySpan<FieldHint> hints,
        string? name,
        in T start)
        where T : unmanaged
    {
        ThrowIfDisposed();
        CheckHints(fields, hints);

        uint id;
        byte[] names = new byte[fields.Length == 0 ? 1 : NamesLength(fields)];
        var descriptors = new NativeFieldDescriptor[fields.Length];
        fixed (byte* held = names)
        fixed (NativeFieldDescriptor* table = descriptors)
        {
            FillTable(fields, held, table);
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_list_register(_handle, name ?? typeof(T).Name, (uint)sizeof(T), (uint)AlignmentOf<T>(), table, (uint)fields.Length, &id),
                nameof(AbyssFfi.abyss_list_register));
        }

        T value = start;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_set_start(_handle, id, (byte*)&value, (uint)sizeof(T)),
            nameof(AbyssFfi.abyss_component_set_start));

        if (hints.Length > 0)
        {
            _hints[id] = [.. hints.ToArray().Select(Kept)];
        }

        _lists.Add(id);
        if (_registered.TryAdd(typeof(T), id))
        {
            _formerlyDeclared = null;
        }

        ComponentsVersion++;
        return new ListType<T>(id);
    }

    /// <summary>The list component <typeparamref name="T"/> is the item of, as it was registered here.</summary>
    /// <exception cref="InvalidOperationException">Nothing has registered it in this world.</exception>
    public ListType<T> List<T>()
        where T : unmanaged
    {
        ThrowIfDisposed();

        return _registered.TryGetValue(typeof(T), out uint id) && _lists.Contains(id)
            ? new ListType<T>(id)
            : throw new InvalidOperationException(
                $"{typeof(T).Name} is not registered in this world as a list's item: register it before anything asks for it " +
                $"— {typeof(T).Name}.Register(world) for a struct marked [AbyssList].");
    }

    /// <summary>Whether a component is a list.</summary>
    public bool IsList(ComponentId component) =>
        _lists.Contains(component.Value) || (TraitsOf(component) & ComponentTraits.List) != 0;

    /// <summary>
    /// An entity's list of <typeparamref name="T"/>, to read and write in place, and marked changed.
    /// Valid until the world's next structural change; see <see cref="DynamicList{T}"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">Nothing has registered <typeparamref name="T"/> as a list's item.</exception>
    /// <exception cref="AbyssException">The entity is gone, or carries no such list.</exception>
    public DynamicList<T> ListOf<T>(ulong entity)
        where T : unmanaged
    {
        ListType<T> list = List<T>();
        NativeListHeader* header;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entity_list_pointer(_handle, entity, list.Id.Value, &header),
            nameof(AbyssFfi.abyss_entity_list_pointer));
        return new DynamicList<T>(header, this, _version);
    }

    /// <summary>What one item of a list component is; null for one that is no list.</summary>
    public ListLayout? ListLayoutOf(ComponentId component)
    {
        ThrowIfDisposed();
        if (!IsList(component))
        {
            return null;
        }

        uint size;
        uint align;
        uint written;
        uint total;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_list_item(_handle, component.Value, &size, &align, null, 0, &written, &total),
            nameof(AbyssFfi.abyss_list_item));

        var native = new NativeFieldDescriptor[total];
        var fields = new ComponentField[total];
        fixed (NativeFieldDescriptor* buffer = native)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_list_item(_handle, component.Value, &size, &align, buffer, total, &written, &total),
                nameof(AbyssFfi.abyss_list_item));
            for (int i = 0; i < written; i++)
            {
                fields[i] = new ComponentField(component, Marshal.PtrToStringUTF8((nint)native[i].Name) ?? string.Empty, (int)native[i].Offset, (FieldKind)native[i].Kind, (int)native[i].Count);
            }
        }

        return new ListLayout(component, (int)size, (int)align, fields);
    }

    /// <summary>How many items an entity's list holds.</summary>
    /// <exception cref="AbyssException">The entity is gone, or the component is no list it carries.</exception>
    public int ListCount(ulong entity, ComponentId list)
    {
        ThrowIfDisposed();
        uint count;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_entity_list_len(_handle, entity, list.Value, &count), nameof(AbyssFfi.abyss_entity_list_len));
        return (int)count;
    }

    /// <summary>A copy of an entity's list's items, as bytes: <see cref="ListLayout.ItemSize"/> of them to an item.</summary>
    /// <exception cref="AbyssException">The entity is gone, or the component is no list it carries.</exception>
    public byte[] ReadList(ulong entity, ComponentId list)
    {
        ThrowIfDisposed();
        uint size;
        uint align;
        uint written;
        uint total;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_list_item(_handle, list.Value, &size, &align, null, 0, &written, &total), nameof(AbyssFfi.abyss_list_item));

        byte[] bytes = new byte[ListCount(entity, list) * (int)size];
        uint count;
        fixed (byte* into = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_entity_list_read(_handle, entity, list.Value, into, (uint)bytes.Length, &count), nameof(AbyssFfi.abyss_entity_list_read));
        }

        return bytes;
    }

    /// <summary>Writes <paramref name="bytes"/> into an entity's list's items, <paramref name="offset"/> bytes in, and marks it changed.</summary>
    /// <exception cref="AbyssException">The write reaches past the items the list holds, the entity is gone, or the component is no list it carries.</exception>
    public void WriteList(ulong entity, ComponentId list, int offset, ReadOnlySpan<byte> bytes)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        fixed (byte* from = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_entity_list_write(_handle, entity, list.Value, (uint)offset, from, (uint)bytes.Length), nameof(AbyssFfi.abyss_entity_list_write));
        }
    }

    /// <summary>Gives an entity's list <paramref name="bytes"/> as its items, in place of what it held.</summary>
    /// <exception cref="AbyssException">The bytes are not whole items, the entity is gone, or the component is no list it carries.</exception>
    public void SetList(ulong entity, ComponentId list, ReadOnlySpan<byte> bytes)
    {
        ThrowIfDisposed();
        fixed (byte* from = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_entity_list_set(_handle, entity, list.Value, from, (uint)bytes.Length), nameof(AbyssFfi.abyss_entity_list_set));
        }
    }

    /// <summary>Gives an entity's list <paramref name="items"/>, in place of what it held.</summary>
    /// <exception cref="AbyssException">The entity is gone, or carries no such list.</exception>
    public void SetList<T>(ulong entity, ListType<T> list, ReadOnlySpan<T> items)
        where T : unmanaged =>
        SetList(entity, list.Id, MemoryMarshal.AsBytes(items));

    /// <summary>
    /// Makes an entity's list hold <paramref name="count"/> items: those past it let go of, and each
    /// new one a copy of the last it held, or a new item as its declaration starts one where it
    /// held none. What the Inspector's size does.
    /// </summary>
    /// <exception cref="AbyssException">The entity is gone, or the component is no list it carries.</exception>
    public void ResizeList(ulong entity, ComponentId list, int count)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_entity_list_resize(_handle, entity, list.Value, (uint)count), nameof(AbyssFfi.abyss_entity_list_resize));
    }

    /// <summary>How many bytes the fields' names take, each null-terminated.</summary>
    private static int NamesLength(ReadOnlySpan<ComponentFieldSpec> fields)
    {
        int bytes = 0;
        foreach (ComponentFieldSpec field in fields)
        {
            bytes += System.Text.Encoding.UTF8.GetByteCount(field.Name) + 1;
        }

        return bytes;
    }

    /// <summary>Writes a field table for the boundary into <paramref name="table"/>, each name null-terminated into <paramref name="names"/>, which is held still and has room for them.</summary>
    private static void FillTable(ReadOnlySpan<ComponentFieldSpec> fields, byte* names, NativeFieldDescriptor* table)
    {
        int at = 0;
        for (int i = 0; i < fields.Length; i++)
        {
            ComponentFieldSpec field = fields[i];
            table[i] = new NativeFieldDescriptor
            {
                Name = names + at,
                Offset = (uint)field.Offset,
                Kind = (uint)field.Kind,
                Count = (uint)field.Count,
            };
            int length = System.Text.Encoding.UTF8.GetByteCount(field.Name);
            System.Text.Encoding.UTF8.GetBytes(field.Name, new Span<byte>(names + at, length));
            names[at + length] = 0;
            at += length + 1;
        }
    }
}
