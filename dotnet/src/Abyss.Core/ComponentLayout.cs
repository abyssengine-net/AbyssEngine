using Abyss.Native;

namespace Abyss.Core;

/// <summary>What kind of value a component field holds.</summary>
public enum FieldKind
{
    /// <summary>32-bit float.</summary>
    F32 = 0,

    /// <summary>64-bit float.</summary>
    F64 = 1,

    /// <summary>Signed 32-bit integer.</summary>
    I32 = 2,

    /// <summary>Unsigned 32-bit integer.</summary>
    U32 = 3,

    /// <summary>Signed 64-bit integer.</summary>
    I64 = 4,

    /// <summary>Unsigned 64-bit integer.</summary>
    U64 = 5,

    /// <summary>A byte.</summary>
    U8 = 6,

    /// <summary>A one-byte boolean.</summary>
    Bool = 7,

    /// <summary>
    /// An entity, as the number C# knows one by: what <c>Entity::to_bits</c> gives, read as a
    /// <see cref="ulong"/>. <b>Read, never written</b> — a parent is the engine's to set, through
    /// commands that keep the hierarchy whole — so <see cref="FieldKinds.Encode"/> refuses one and
    /// no view of one is writable. Only the engine's own components hold one: Bevy's
    /// <c>ChildOf</c>, whose <c>0</c> is the parent.
    /// </summary>
    Entity = 8,

    /// <summary>Signed 8-bit integer.</summary>
    I8 = 9,

    /// <summary>Signed 16-bit integer.</summary>
    I16 = 10,

    /// <summary>Unsigned 16-bit integer.</summary>
    U16 = 11,

    /// <summary>
    /// A <see cref="SharedText"/>: the handle, eight bytes, of a string the engine keeps. Read and
    /// written as its handle's number; never a curve's or a condition's number, and carried by a
    /// rebuild only onto a text or a fixed text's bytes.
    /// </summary>
    Text = 12,
}

/// <summary>Sizes for <see cref="FieldKind"/>.</summary>
public static class FieldKinds
{
    /// <summary>Size of one value of this kind, in bytes.</summary>
    public static int SizeOf(this FieldKind kind) => kind switch
    {
        FieldKind.U8 or FieldKind.I8 or FieldKind.Bool => 1,
        FieldKind.I16 or FieldKind.U16 => 2,
        FieldKind.F32 or FieldKind.I32 or FieldKind.U32 => 4,
        FieldKind.F64 or FieldKind.I64 or FieldKind.U64 or FieldKind.Entity or FieldKind.Text => 8,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown field kind."),
    };

    /// <summary>Whether a value of this kind can be written: every kind but <see cref="FieldKind.Entity"/>.</summary>
    public static bool Writable(this FieldKind kind) => kind != FieldKind.Entity;

    /// <summary>The CLR type a field of this kind holds, for checking a caller's type argument.</summary>
    public static Type ClrType(this FieldKind kind) => kind switch
    {
        FieldKind.F32 => typeof(float),
        FieldKind.F64 => typeof(double),
        FieldKind.I32 => typeof(int),
        FieldKind.U32 => typeof(uint),
        FieldKind.I64 => typeof(long),
        FieldKind.U64 => typeof(ulong),
        FieldKind.U8 => typeof(byte),
        FieldKind.Bool => typeof(bool),
        FieldKind.Entity => typeof(ulong),
        FieldKind.I8 => typeof(sbyte),
        FieldKind.I16 => typeof(short),
        FieldKind.U16 => typeof(ushort),
        FieldKind.Text => typeof(SharedText),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown field kind."),
    };

    /// <summary>Reads one value of this kind.</summary>
    /// <remarks>
    /// <para>
    /// <b>Every field kind is a number</b>, which makes a generic Inspector possible: it reads a number,
    /// shows it and writes one back. A boolean is carried as zero or one; a caller wanting a checkbox asks
    /// the kind.
    /// </para>
    /// <para>
    /// <b>A whole number is read whole</b>, all 64 bits of an <see cref="FieldKind.I64"/> or
    /// <see cref="FieldKind.U64"/>, where a double past 2^53 would skip it; see <see cref="FieldValue"/>.
    /// </para>
    /// </remarks>
    /// <param name="kind">The kind to read as.</param>
    /// <param name="bytes">At least <see cref="SizeOf"/> bytes of the field's storage.</param>
    public static FieldValue Decode(this FieldKind kind, ReadOnlySpan<byte> bytes) => kind switch
    {
        FieldKind.F32 => BitConverter.ToSingle(bytes),
        FieldKind.F64 => BitConverter.ToDouble(bytes),
        FieldKind.I32 => FieldValue.Whole(BitConverter.ToInt32(bytes)),
        FieldKind.U32 => FieldValue.Whole((ulong)BitConverter.ToUInt32(bytes)),
        FieldKind.I64 => FieldValue.Whole(BitConverter.ToInt64(bytes)),
        FieldKind.U64 => FieldValue.Whole(BitConverter.ToUInt64(bytes)),
        FieldKind.U8 => FieldValue.Whole((ulong)bytes[0]),
        FieldKind.Bool => FieldValue.Whole(bytes[0] != 0 ? 1UL : 0UL),
        FieldKind.Entity => FieldValue.Whole(BitConverter.ToUInt64(bytes)),
        FieldKind.I8 => FieldValue.Whole((long)unchecked((sbyte)bytes[0])),
        FieldKind.I16 => FieldValue.Whole((long)BitConverter.ToInt16(bytes)),
        FieldKind.U16 => FieldValue.Whole((ulong)BitConverter.ToUInt16(bytes)),
        FieldKind.Text => FieldValue.Whole(BitConverter.ToUInt64(bytes)),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown field kind."),
    };

    /// <summary>Writes a value into one value of this kind.</summary>
    /// <remarks>
    /// Integers are <b>clamped, not cast</b>: an out-of-range cast is undefined in C and saturating in .NET,
    /// and a drag one pixel too far should not wrap a counter. A whole value is written as itself, every
    /// bit; a fraction into an integer is cut toward zero.
    /// </remarks>
    /// <param name="kind">The kind to write as.</param>
    /// <param name="value">The value to store.</param>
    /// <param name="bytes">At least <see cref="SizeOf"/> bytes of the field's storage.</param>
    public static void Encode(this FieldKind kind, FieldValue value, Span<byte> bytes)
    {
        switch (kind)
        {
            case FieldKind.F32:
                BitConverter.TryWriteBytes(bytes, (float)value.Number);
                break;
            case FieldKind.F64:
                BitConverter.TryWriteBytes(bytes, value.Number);
                break;
            case FieldKind.I32:
                BitConverter.TryWriteBytes(bytes, (int)value.ToInt64(int.MinValue, int.MaxValue));
                break;
            case FieldKind.U32:
                BitConverter.TryWriteBytes(bytes, (uint)value.ToUInt64(uint.MaxValue));
                break;
            case FieldKind.I64:
                BitConverter.TryWriteBytes(bytes, value.ToInt64());
                break;
            case FieldKind.U64:
                BitConverter.TryWriteBytes(bytes, value.ToUInt64());
                break;
            case FieldKind.U8:
                bytes[0] = (byte)value.ToUInt64(byte.MaxValue);
                break;
            case FieldKind.Bool:
                bytes[0] = value.Number != 0 ? (byte)1 : (byte)0;
                break;
            case FieldKind.I8:
                bytes[0] = unchecked((byte)(sbyte)value.ToInt64(sbyte.MinValue, sbyte.MaxValue));
                break;
            case FieldKind.I16:
                BitConverter.TryWriteBytes(bytes, (short)value.ToInt64(short.MinValue, short.MaxValue));
                break;
            case FieldKind.Text:
                BitConverter.TryWriteBytes(bytes, value.ToUInt64());
                break;
            case FieldKind.U16:
                BitConverter.TryWriteBytes(bytes, (ushort)value.ToUInt64(ushort.MaxValue));
                break;
            case FieldKind.Entity:
                throw new InvalidOperationException("An entity field is read, never written: its entity is the engine's to set.");
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown field kind.");
        }
    }

    /// <summary>What a value becomes once this kind has stored it.</summary>
    /// <remarks>
    /// 0.1 in an <see cref="FieldKind.F32"/> reads back as 0.100000001490116, and 3.7 in an
    /// <see cref="FieldKind.I32"/> as 3: compare what the world reports against this, not the original,
    /// or a write that landed looks lost.
    /// </remarks>
    /// <param name="kind">The kind that would store it.</param>
    /// <param name="value">The value.</param>
    public static FieldValue Roundtrip(this FieldKind kind, FieldValue value)
    {
        // Nothing stores one, so nothing changes it.
        if (kind == FieldKind.Entity)
        {
            return value;
        }

        Span<byte> bytes = stackalloc byte[8];
        Span<byte> slot = bytes[..kind.SizeOf()];
        kind.Encode(value, slot);
        return kind.Decode(slot);
    }
}

/// <summary>
/// One field of a component C# declares, on its way to the engine.
/// </summary>
/// <remarks>
/// <para>
/// The mirror of <see cref="ComponentField"/>, which is what the engine says of its components; no
/// <see cref="ComponentId"/>, as it is handed over at registration, before there is one.
/// </para>
/// <para>
/// <b>Do not write an offset by hand.</b> The generator behind <see cref="AbyssComponentAttribute"/>
/// measures each from a real value; a typed number goes wrong once a field is added above it, and the
/// engine can check only that it fits.
/// </para>
/// </remarks>
/// <param name="Name">The field's name, as an inspector should show it.</param>
/// <param name="Offset">Byte offset from the start of the component.</param>
/// <param name="Kind">What kind of value it holds.</param>
/// <param name="Count">How many: 1 for a scalar, N for an array.</param>
public readonly record struct ComponentFieldSpec(string Name, int Offset, FieldKind Kind, int Count)
{
    /// <summary>Total size of the field in bytes.</summary>
    public int Size => Kind.SizeOf() * Count;
}

/// <summary>
/// One field of a component, at the offset the engine reported rather than one C# assumed.
/// </summary>
/// <param name="Component">The component it belongs to, so it cannot be applied to another.</param>
/// <param name="Name">The field's name in Rust.</param>
/// <param name="Offset">Byte offset from the start of the component.</param>
/// <param name="Kind">What kind of value it holds.</param>
/// <param name="Count">How many: 1 for a scalar, N for an array.</param>
public readonly record struct ComponentField(
    ComponentId Component,
    string Name,
    int Offset,
    FieldKind Kind,
    int Count)
{
    /// <summary>Total size of the field in bytes.</summary>
    public int Size => Kind.SizeOf() * Count;
}

/// <summary>
/// Where every field of a component actually sits.
/// </summary>
/// <remarks>
/// <para>
/// Bevy's and its plugins' components are <c>#[repr(Rust)]</c>: the compiler may reorder fields and
/// pad them, so a C# look-alike struct would silently misread after a Bevy, Rust or optimization change.
/// The engine reports every offset from the compiler, and C# reads there, straight into Bevy's storage.
/// </para>
/// <para>
/// <b>Not free:</b> one field is a strided walk, a whole component between values. For a
/// <c>#[repr(C)]</c> component, a C# mirror with <see cref="Chunk.GetSpan{T}"/> is faster.
/// </para>
/// </remarks>
public sealed class ComponentLayout
{
    private readonly ComponentField[] _fields;

    internal ComponentLayout(string component, ComponentId id, int size, ComponentField[] fields)
    {
        Component = component;
        Id = id;
        Size = size;
        _fields = fields;
    }

    /// <summary>The name the component is bound by.</summary>
    public string Component { get; }

    /// <summary>The component's id, so a query can select it without a mirror type.</summary>
    public ComponentId Id { get; }

    /// <summary>A term selecting this component for reading.</summary>
    public QueryTerm Read() => new(Id, ComponentAccess.Read, Size);

    /// <summary>A term selecting this component for writing.</summary>
    /// <exception cref="InvalidOperationException">
    /// It holds an entity, which is read, never written: a parent is changed through commands, which
    /// keep the hierarchy whole (<see cref="FieldKind.Entity"/>).
    /// </exception>
    public QueryTerm Write() => _fields.Any(field => !field.Kind.Writable())
        ? throw new InvalidOperationException(
            $"{Component} holds an entity, which a system reads and never writes; a parent is changed through commands.")
        : new(Id, ComponentAccess.Write, Size);

    /// <summary>Size of one value, which is also the stride between rows in a column.</summary>
    public int Size { get; }

    /// <summary>The fields, in the order the engine reported them.</summary>
    public IReadOnlyList<ComponentField> Fields => _fields;

    /// <summary>
    /// The same layout without its entities: what a scene keeps, writes and reads of a component, as
    /// an entity's number names it only in the world it was read from (<see cref="FieldKind.Entity"/>).
    /// </summary>
    internal ComponentLayout WithoutEntities() =>
        _fields.Any(field => !field.Kind.Writable()) ? new(Component, Id, Size, [.. _fields.Where(field => field.Kind.Writable())]) : this;

    /// <summary>Finds a field by name.</summary>
    /// <exception cref="ArgumentException">No field of that name is described.</exception>
    public ComponentField this[string name]
    {
        get
        {
            foreach (ComponentField field in _fields)
            {
                if (field.Name == name)
                {
                    return field;
                }
            }

            throw new ArgumentException(
                $"'{Component}' has no field called '{name}'. It describes: " +
                $"{string.Join(", ", _fields.Select(f => f.Name))}.",
                nameof(name));
        }
    }

    /// <summary>Whether a field of that name is described.</summary>
    public bool Has(string name)
    {
        foreach (ComponentField field in _fields)
        {
            if (field.Name == name)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Loads a field table by component id, whoever declared it.
    /// </summary>
    /// <remarks>
    /// A component with nothing describable comes back with no fields, not an error: a Rust enum is no
    /// number at an offset, and its component can still be queried for.
    /// </remarks>
    internal static unsafe ComponentLayout LoadById(
        nint world,
        string component,
        ComponentId id,
        int size)
    {
        uint written;
        uint total;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_fields(world, id.Value, null, 0, &written, &total),
            nameof(AbyssFfi.abyss_component_fields));

        var fields = new ComponentField[total];
        if (total == 0)
        {
            return new ComponentLayout(component, id, size, fields);
        }

        var native = new NativeFieldDescriptor[total];
        fixed (NativeFieldDescriptor* buffer = native)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_component_fields(world, id.Value, buffer, total, &written, &total),
                nameof(AbyssFfi.abyss_component_fields));

            for (uint i = 0; i < written; i++)
            {
                ref NativeFieldDescriptor descriptor = ref native[i];
                fields[i] = new ComponentField(
                    id,
                    Utf8(descriptor.Name),
                    (int)descriptor.Offset,
                    (FieldKind)descriptor.Kind,
                    (int)descriptor.Count);
            }
        }

        return new ComponentLayout(component, id, size, fields);
    }

    private static unsafe string Utf8(byte* value)
    {
        int length = 0;
        while (value[length] != 0)
        {
            length++;
        }

        return System.Text.Encoding.UTF8.GetString(value, length);
    }
}
