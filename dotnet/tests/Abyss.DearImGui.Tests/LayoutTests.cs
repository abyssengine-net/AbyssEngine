using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.DearImGui.Tests;

/// <summary>
/// Every struct the binding lays out is laid out as the compiler the library was built with lays
/// it out, on the platform the tests run on: its size, each field's offset, and the bits each
/// bitfield takes, as the library of layouts says them (rust/crates/abyss-imgui/layout/layout.cpp).
/// </summary>
public sealed unsafe partial class LayoutTests
{
    /// <summary>One of the table's entries: a struct's size and alignment, with no member; a field's offset; a bitfield's first bit and how many it takes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Entry
    {
        public readonly byte* Type;
        public readonly byte* Member;
        public readonly int Offset;
        public readonly int Bit;
        public readonly int Bits;
    }

    [LibraryImport("cimgui_layout")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int abyss_imgui_layout(Entry** entries);

    /// <summary>
    /// Every struct's size, every field's offset and every bitfield's bits are the compiler's. The
    /// binding the editor used before read a glyph's box eight bytes off, with its three bitfields
    /// taken as three fields.
    /// </summary>
    [Fact]
    public void EveryStructIsLaidOutAsTheCompilerLaysItOut()
    {
        Entry* table;
        int count = abyss_imgui_layout(&table);
        List<string> wrong = [];
        int structs = 0;
        for (int at = 0; at < count; at++)
        {
            Entry entry = table[at];
            string name = Marshal.PtrToStringUTF8((nint)entry.Type)!;
            Type type = TypeOf(name);
            if (entry.Member == null)
            {
                structs++;
                int size = SizeOf(type);
                if (size != entry.Offset)
                {
                    wrong.Add($"{name} is {size} bytes, the compiler's {entry.Offset}");
                }

                continue;
            }

            string member = Marshal.PtrToStringUTF8((nint)entry.Member)!;
            if (entry.Bits > 0)
            {
                (int bit, int bits) = BitsOf(type, member);
                if ((bit, bits) != (entry.Bit, entry.Bits))
                {
                    wrong.Add($"{name}.{member} takes {bits} bits from bit {bit}, the compiler's {entry.Bits} from {entry.Bit}");
                }

                continue;
            }

            int offset = (int)Marshal.OffsetOf(type, FieldOf(type, member).Name);
            if (offset != entry.Offset)
            {
                wrong.Add($"{name}.{member} is at {offset}, the compiler's {entry.Offset}");
            }
        }

        Assert.True(structs > 100, $"the table has {structs} structs");
        Assert.Empty(wrong);
    }

    private static Type TypeOf(string name) => name switch
    {
        "ImVec2" => typeof(Vector2),
        "ImVec4" => typeof(Vector4),
        _ => typeof(ImGuiNative).Assembly.GetType($"Abyss.DearImGui.{name}", throwOnError: true)!,
    };

    /// <summary>A field by its C name, or an array of structs' first element, <c>Colors_0</c> for <c>Colors</c>.</summary>
    private static FieldInfo FieldOf(Type type, string member)
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        return type.GetField(member, Instance) ?? type.GetField(member + "_0", Instance)
            ?? throw new InvalidOperationException($"{type.Name} has no field {member}");
    }

    private static int SizeOf(Type type) =>
        (int)typeof(Unsafe).GetMethod(nameof(Unsafe.SizeOf))!.MakeGenericMethod(type).Invoke(null, null)!;

    /// <summary>The bits a bitfield's property takes, found by setting them all in a struct with every byte clear.</summary>
    private static (int Bit, int Bits) BitsOf(Type type, string member)
    {
        object value = Activator.CreateInstance(type)!;
        PropertyInfo property = type.GetProperty(member) ?? throw new InvalidOperationException($"{type.Name} has no bitfield {member}");
        Type kind = property.PropertyType;
        object all = kind.IsEnum ? Enum.ToObject(kind, ulong.MaxValue) : kind switch
        {
            _ when kind == typeof(bool) => true,
            _ when kind == typeof(byte) => byte.MaxValue,
            _ when kind == typeof(ushort) => ushort.MaxValue,
            _ when kind == typeof(uint) => uint.MaxValue,
            _ when kind == typeof(ulong) => ulong.MaxValue,
            _ when kind == typeof(sbyte) => (sbyte)-1,
            _ when kind == typeof(short) => (short)-1,
            _ when kind == typeof(int) => -1,
            _ when kind == typeof(long) => -1L,
            _ => throw new InvalidOperationException($"{type.Name}.{member} is a {kind.Name}"),
        };
        property.SetValue(value, all);

        GCHandle pinned = GCHandle.Alloc(value, GCHandleType.Pinned);
        try
        {
            byte* bytes = (byte*)pinned.AddrOfPinnedObject();
            int first = -1;
            int count = 0;
            for (int bit = 0; bit < SizeOf(type) * 8; bit++)
            {
                if ((bytes[bit / 8] & (1 << (bit % 8))) != 0)
                {
                    first = first < 0 ? bit : first;
                    count++;
                }
            }

            return (first, count);
        }
        finally
        {
            pinned.Free();
        }
    }
}
