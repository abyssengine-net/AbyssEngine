using System.Buffers;
using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// The entities under one entity, in the order the hierarchy lists them: a view of Bevy's
/// <c>Children</c> where Bevy keeps it, which a system is given a row at a time.
/// </summary>
/// <remarks>
/// Read, never written: children change as each child's parent does, through
/// <see cref="CommandBuffer.SetParent(ulong, ulong)"/> and <see cref="CommandBuffer.ClearParent(ulong)"/>,
/// which keep the hierarchy whole. Good while the system that was given it runs, as a chunk's spans
/// are; a <c>ref struct</c>, so it cannot be kept longer.
/// </remarks>
public readonly ref struct ChildrenView
{
    private readonly ReadOnlySpan<ulong> _children;

    internal ChildrenView(ReadOnlySpan<ulong> children) => _children = children;

    /// <summary>How many children there are.</summary>
    public int Count => _children.Length;

    /// <summary>The child at <paramref name="index"/>, first first.</summary>
    /// <exception cref="IndexOutOfRangeException">There is no child there.</exception>
    public ulong this[int index] => _children[index];

    /// <summary>The children as a span.</summary>
    public ReadOnlySpan<ulong> AsSpan() => _children;

    /// <summary>Walks the children, first first: <c>foreach (ulong child in children)</c>.</summary>
    public ReadOnlySpan<ulong>.Enumerator GetEnumerator() => _children.GetEnumerator();
}

/// <summary>A chunk's column of <c>Children</c>: each row's, as a <see cref="ChildrenView"/>.</summary>
/// <remarks>See <see cref="Chunk.GetChildren"/>.</remarks>
public readonly unsafe ref struct ChildrenColumn
{
    private readonly byte* _first;
    private readonly int _stride;
    private readonly int _count;

    internal ChildrenColumn(byte* first, int stride, int count)
    {
        _first = first;
        _stride = stride;
        _count = count;
    }

    /// <summary>How many rows it has.</summary>
    public int Length => _count;

    /// <summary>The children of the row at <paramref name="row"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The chunk has no such row.</exception>
    public ChildrenView this[int row]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)row, (uint)_count, nameof(row));
            ulong* items;
            uint count;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_children_at(_first + ((nint)row * _stride), &items, &count), nameof(AbyssFfi.abyss_children_at));
            return new ChildrenView(new ReadOnlySpan<ulong>(items, (int)count));
        }
    }
}

/// <summary>
/// What one entity is called: a view of Bevy's <c>Name</c> where Bevy keeps it, which a system is
/// given a row at a time, to compare without making a string.
/// </summary>
/// <remarks>
/// Read, never written: a system names an entity with <see cref="CommandBuffer.SetName"/>. Good
/// while the system that was given it runs, as a chunk's spans are.
/// </remarks>
public readonly ref struct NameView
{
    /// <summary>The most bytes of UTF-8 a name compared with <see cref="Is(ReadOnlySpan{char})"/> is made on the stack.</summary>
    private const int StackName = 256;

    private readonly ReadOnlySpan<byte> _utf8;

    internal NameView(ReadOnlySpan<byte> utf8) => _utf8 = utf8;

    /// <summary>The name, as UTF-8.</summary>
    public ReadOnlySpan<byte> Utf8 => _utf8;

    /// <summary>Whether it is <paramref name="name"/>, compared as UTF-8: <c>name.Is("Captain"u8)</c>.</summary>
    public bool Is(ReadOnlySpan<byte> name) => _utf8.SequenceEqual(name);

    /// <summary>Whether it is <paramref name="name"/>, exactly: <c>name.Is("Captain")</c>. Makes no string.</summary>
    public bool Is(ReadOnlySpan<char> name)
    {
        int most = Encoding.UTF8.GetMaxByteCount(name.Length);
        byte[]? rented = null;
        Span<byte> utf8 = most <= StackName ? stackalloc byte[StackName] : (rented = ArrayPool<byte>.Shared.Rent(most));
        try
        {
            return _utf8.SequenceEqual(utf8[..Encoding.UTF8.GetBytes(name, utf8)]);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>The name as a string, made for the asking.</summary>
    public override string ToString() => Encoding.UTF8.GetString(_utf8);
}

/// <summary>A chunk's column of <c>Name</c>: each row's, as a <see cref="NameView"/>.</summary>
/// <remarks>See <see cref="Chunk.GetNames"/>.</remarks>
public readonly unsafe ref struct NameColumn
{
    private readonly byte* _first;
    private readonly int _stride;
    private readonly int _count;

    internal NameColumn(byte* first, int stride, int count)
    {
        _first = first;
        _stride = stride;
        _count = count;
    }

    /// <summary>How many rows it has.</summary>
    public int Length => _count;

    /// <summary>The name of the row at <paramref name="row"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The chunk has no such row.</exception>
    public NameView this[int row]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)row, (uint)_count, nameof(row));
            byte* bytes;
            uint length;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_name_at(_first + ((nint)row * _stride), &bytes, &length), nameof(AbyssFfi.abyss_name_at));
            return new NameView(new ReadOnlySpan<byte>(bytes, (int)length));
        }
    }
}

public sealed unsafe partial class World
{
    /// <summary>Bevy's <c>Children</c>, asked for once; see <see cref="Children"/>.</summary>
    private ComponentLayout? _children;

    /// <summary>Bevy's <c>Name</c>, asked for once; see <see cref="Name"/>.</summary>
    private ComponentLayout? _name;

    /// <summary>
    /// Bevy's <c>Children</c>: the entities under an entity, which Bevy keeps as each child's
    /// parent is set. A system reads a row's as a <see cref="ChildrenView"/>, its term this one's
    /// <see cref="ComponentLayout.Read"/>; an entity with no children carries none.
    /// </summary>
    public ComponentLayout Children() => _children ??= LayoutOf("Children");

    /// <summary>
    /// Bevy's <c>Name</c>: what an entity is called. A system reads a row's as a
    /// <see cref="NameView"/>, its term this one's <see cref="ComponentLayout.Read"/>; an entity
    /// nothing named carries none. See <see cref="EntityName"/>.
    /// </summary>
    public ComponentLayout Name() => _name ??= LayoutOf("Name");

    /// <summary>The <c>Children</c> component, where it was asked for already; for a chunk to check a column by, which may be on any thread.</summary>
    internal ComponentId? KnownChildren => _children?.Id;

    /// <summary>The <c>Name</c> component, where it was asked for already; see <see cref="KnownChildren"/>.</summary>
    internal ComponentId? KnownName => _name?.Id;

    /// <summary>The entities under <paramref name="entity"/>, in the order the hierarchy lists them; empty for one with none.</summary>
    /// <remarks>A system reads them a row at a time instead, as a <see cref="ChildrenView"/>.</remarks>
    /// <exception cref="AbyssException">The world does not hold that entity.</exception>
    public ulong[] ChildrenOf(ulong entity)
    {
        ThrowIfDisposed();

        // Asked for with room for most already in hand, and again only for a crowd.
        Span<ulong> room = stackalloc ulong[32];
        uint count;
        fixed (ulong* into = room)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_entity_children(_handle, entity, into, (uint)room.Length, &count), nameof(AbyssFfi.abyss_entity_children));
        }

        if (count <= room.Length)
        {
            return room[..(int)count].ToArray();
        }

        ulong[] children = new ulong[count];
        fixed (ulong* into = children)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_entity_children(_handle, entity, into, count, &count), nameof(AbyssFfi.abyss_entity_children));
        }

        return children.Length == count ? children : children[..(int)count];
    }
}
