using System.Text.RegularExpressions;

namespace Abyss.DearImGui.Generator;

/// <summary>The two ways the compilers the editor is built with lay a struct's bitfields out.</summary>
/// <remarks>
/// Everything else is laid out the same by both on a 64-bit platform, which the binding is for:
/// each field at the next offset its alignment allows, a struct as aligned as its most aligned field.
/// </remarks>
internal enum Abi
{
    /// <summary>MSVC's: a bitfield starts a new unit of its type's size unless the one before is of a type the same size with room left.</summary>
    Msvc,

    /// <summary>GCC's and Clang's on Linux and macOS (the Itanium and AAPCS64 rule): a bitfield goes at the next bit unless it would cross a boundary of its type's size.</summary>
    Itanium,
}

/// <summary>Where a field is: its byte offset, or for a bitfield the offset of the unit of its type's size it is in, the bit in that unit it starts at and its width.</summary>
internal readonly record struct Placement(int Offset, int Bit, int Bits);

/// <summary>A struct's size, alignment and every field's placement, in its fields' order; a union's members follow each other at one offset.</summary>
internal sealed record Layout(int Size, int Align, IReadOnlyList<(StructMember Member, Placement Placement)> Members);

/// <summary>A struct's member as the binding declares it: a field, or one member of an anonymous union, which shares its offset with the union's others.</summary>
/// <param name="Union">Which of the struct's anonymous unions it is in, or -1.</param>
internal sealed record StructMember(string Name, string Type, int ArraySize, string? TemplateType, int Bits, int Union);

/// <summary>
/// The C side of Dear ImGui's types: what each name means after cimgui's typedefs, and how big and
/// how aligned it is on a 64-bit platform, as the binding needs both to lay its structs out the
/// compiler's way.
/// </summary>
internal sealed partial class CTypes
{
    private readonly Definitions _definitions;
    private readonly Dictionary<string, EnumDefinition> _enums = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StructDefinition> _structs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _enumValues = new(StringComparer.Ordinal);
    private readonly Dictionary<(string, Abi), Layout?> _layouts = [];
    private readonly HashSet<(string, Abi)> _laying = [];

    /// <summary>The C types the binding knows by name, with their size and alignment.</summary>
    private static readonly Dictionary<string, (int Size, int Align)> Primitives = new(StringComparer.Ordinal)
    {
        ["bool"] = (1, 1),
        ["char"] = (1, 1),
        ["signed char"] = (1, 1),
        ["unsigned char"] = (1, 1),
        ["short"] = (2, 2),
        ["signed short"] = (2, 2),
        ["unsigned short"] = (2, 2),
        ["int"] = (4, 4),
        ["signed int"] = (4, 4),
        ["unsigned int"] = (4, 4),
        ["float"] = (4, 4),
        ["double"] = (8, 8),
        ["long long"] = (8, 8),
        ["signed long long"] = (8, 8),
        ["unsigned long long"] = (8, 8),
        ["size_t"] = (8, 8),
        ["void*"] = (8, 8),
    };

    /// <summary>The template instances a struct's field can be (<c>ImVector_ImDrawCmd</c>), by the template, with their size and alignment whatever their element is.</summary>
    private static readonly Dictionary<string, (int Size, int Align)> Templates = new(StringComparer.Ordinal)
    {
        // Size, Capacity and Data: two ints and a pointer (imgui.h, ImVector).
        ["ImVector"] = (16, 8),
        // Buf, an ImVector; Map, an ImGuiStorage, itself an ImVector; FreeIdx and AliveCount (imgui_internal.h, ImPool).
        ["ImPool"] = (40, 8),
        // Buf, an ImVector of chars (imgui_internal.h, ImChunkStream).
        ["ImChunkStream"] = (16, 8),
        // Data and DataEnd, two pointers (imgui_internal.h, ImSpan).
        ["ImSpan"] = (16, 8),
    };

    public CTypes(Definitions definitions)
    {
        _definitions = definitions;
        foreach (EnumDefinition type in definitions.Enums)
        {
            _enums[type.Name] = type;
            _enums[type.FriendlyName] = type;
            foreach (EnumValue value in type.Values)
            {
                _enumValues[value.Name] = value.Value;
            }
        }

        foreach (StructDefinition type in definitions.Structs)
        {
            _structs[type.Name] = type;
        }
    }

    /// <summary>The value of one of an enum's values, by its C name (<c>ImGuiKey_NamedKey_COUNT</c>).</summary>
    public long ValueOf(string name) => _enumValues[name];

    /// <summary>Whether <paramref name="name"/> is one of an enum's values by its C name.</summary>
    public bool IsEnumValue(string name) => _enumValues.ContainsKey(name);

    /// <summary>The enum <paramref name="type"/> names, by its C name or the binding's, if it names one.</summary>
    public EnumDefinition? EnumOf(string type) => _enums.GetValueOrDefault(type);

    /// <summary>The struct <paramref name="type"/> names, if cimgui describes it.</summary>
    public StructDefinition? StructOf(string type) => _structs.GetValueOrDefault(type);

    /// <summary>
    /// <paramref name="type"/> with <c>const</c> taken out and an array's size or brackets kept, as
    /// cimgui writes parameters and fields: <c>const char*</c> is <c>char*</c>. A struct returned by
    /// value is named by its C twin, <c>ImVec2_c</c>, which is the struct itself to C
    /// (cimgui.h:50-55, <c>typedef struct ImVec2_c ImVec2</c>): it is read as the struct.
    /// </summary>
    public static string Normal(string type) =>
        Twin().Replace(type.Replace("const", string.Empty, StringComparison.Ordinal).Replace("struct ", string.Empty, StringComparison.Ordinal), "$1").Trim();

    [GeneratedRegex(@"\b(Im\w+?)_c\b")]
    private static partial Regex Twin();

    [GeneratedRegex(@"^ImSmallStack__(?<element>\w+?)__(?<capacity>\d+)$")]
    private static partial Regex SmallStack();

    /// <summary>What a typedef'd name means, followed through every typedef, or the name itself.</summary>
    public string Underlying(string type)
    {
        string current = Normal(type);
        for (int depth = 0; depth < 16; depth++)
        {
            int stars = current.Length - current.TrimEnd('*').Length;
            string bare = current.TrimEnd('*').Trim();
            if (Primitives.ContainsKey(bare) || _structs.ContainsKey(bare) || _enums.ContainsKey(bare) || !_definitions.Typedefs.TryGetValue(bare, out string? named))
            {
                return current;
            }

            // A typedef of a struct of the same name, `typedef struct ImGuiDockRequest ImGuiDockRequest`, names nothing more.
            named = Normal(named.TrimEnd(';'));
            if (named == bare || named.Contains('(', StringComparison.Ordinal) || named.Contains('<', StringComparison.Ordinal) || named.Contains("::", StringComparison.Ordinal))
            {
                return current;
            }

            current = named + new string('*', stars);
        }

        throw new InvalidOperationException($"the typedefs of {type} do not end");
    }

    /// <summary>Whether <paramref name="type"/>, followed through its typedefs, is a pointer to a function.</summary>
    public bool IsFunctionPointer(string type)
    {
        string normal = Normal(type);
        if (normal.Contains('(', StringComparison.Ordinal))
        {
            return true;
        }

        string bare = Underlying(normal);
        return !bare.EndsWith('*') && _definitions.Typedefs.TryGetValue(bare, out string? named) && named.Contains('(', StringComparison.Ordinal);
    }

    /// <summary>The template <paramref name="type"/> is an instance of (<c>ImVector</c> for <c>ImVector_ImDrawCmd</c>), or null.</summary>
    public static string? TemplateOf(string type)
    {
        string normal = Normal(type).TrimEnd('*');
        foreach (string template in Templates.Keys)
        {
            if (normal.StartsWith(template + "_", StringComparison.Ordinal))
            {
                return template;
            }
        }

        return null;
    }

    /// <summary>
    /// How big and how aligned <paramref name="type"/> is, laid out <paramref name="abi"/>'s way, or
    /// null when it is one the binding cannot lay out: a struct cimgui does not describe, or one with
    /// a field of such a type.
    /// </summary>
    public (int Size, int Align)? SizeOf(string type, Abi abi)
    {
        string normal = Normal(type);
        if (normal.EndsWith('*') || IsFunctionPointer(normal))
        {
            return (8, 8);
        }

        if (TemplateOf(normal) is string template)
        {
            return Templates[template];
        }

        // ImBitArray<ImGuiKey_NamedKey_COUNT, -ImGuiKey_NamedKey_BEGIN>: as many ImU32 as hold a bit for each named key (imgui_internal.h, ImBitArray).
        if (normal == "ImBitArrayForNamedKeys")
        {
            return (4 * (int)((ValueOf("ImGuiKey_NamedKey_COUNT") + 31) >> 5), 4);
        }

        // ImSmallStack_<T, Capacity, SZ_T = ImU16>, which cimgui names ImSmallStack__ImDrawFlags__3: Capacity
        // of T, then how many there are as an ImU16 (imgui.h:3037-3047 at v1.93.1-docking).
        if (SmallStack().Match(normal) is { Success: true } stack && SizeOf(stack.Groups["element"].Value, abi) is (int elementSize, int elementAlign))
        {
            int capacity = int.Parse(stack.Groups["capacity"].Value, System.Globalization.CultureInfo.InvariantCulture);
            int stackAlign = Math.Max(elementAlign, 2);
            return (Up(Up(elementSize * capacity, 2) + 2, stackAlign), stackAlign);
        }

        string bare = Underlying(normal);
        if (bare.EndsWith('*'))
        {
            return (8, 8);
        }

        if (Primitives.TryGetValue(bare, out (int, int) primitive))
        {
            return primitive;
        }

        if (_enums.TryGetValue(bare, out EnumDefinition? enumType))
        {
            return enumType.Underlying is null ? (4, 4) : SizeOf(enumType.Underlying, abi);
        }

        if (_structs.ContainsKey(bare) && LayoutOf(bare, abi) is Layout layout)
        {
            return (layout.Size, layout.Align);
        }

        return null;
    }

    /// <summary>The members <paramref name="type"/> is declared with, each of its anonymous unions' members in its place.</summary>
    public IReadOnlyList<StructMember> MembersOf(StructDefinition type)
    {
        List<StructMember> members = [];
        int unions = 0;
        foreach (FieldDefinition field in type.Fields)
        {
            if (field.Type.StartsWith("union", StringComparison.Ordinal))
            {
                foreach ((string name, string memberType, int size) in UnionMembers(field.Type))
                {
                    members.Add(new StructMember(name, memberType, size, null, 0, unions));
                }

                unions++;
            }
            else
            {
                members.Add(new StructMember(field.Name, field.Type, field.ArraySize, field.TemplateType, field.Bits, -1));
            }
        }

        return members;
    }

    /// <summary>
    /// How <paramref name="name"/> is laid out <paramref name="abi"/>'s way, or null when the binding
    /// cannot lay it out.
    /// </summary>
    public Layout? LayoutOf(string name, Abi abi)
    {
        if (_layouts.TryGetValue((name, abi), out Layout? known))
        {
            return known;
        }

        if (!_laying.Add((name, abi)))
        {
            throw new InvalidOperationException($"{name} holds itself");
        }

        Layout? layout = Lay(_structs[name], abi);
        _laying.Remove((name, abi));
        _layouts[(name, abi)] = layout;
        return layout;
    }

    /// <summary>
    /// Whether both compilers lay <paramref name="name"/> out alike, which a struct with fields of
    /// types the binding knows does unless its bitfields are placed differently, and so whether the
    /// binding can declare its fields at all.
    /// </summary>
    public bool IsPortable(string name)
    {
        Layout? msvc = LayoutOf(name, Abi.Msvc);
        Layout? itanium = LayoutOf(name, Abi.Itanium);
        return msvc is not null && itanium is not null && msvc.Size == itanium.Size && msvc.Align == itanium.Align
            && msvc.Members.Select(member => member.Placement).SequenceEqual(itanium.Members.Select(member => member.Placement))
            && msvc.Members.Where(member => member.Member.Bits == 0).All(member => IsByValuePortable(member.Member.Type));
    }

    private bool IsByValuePortable(string type)
    {
        string normal = Normal(type);
        if (normal.EndsWith('*') || IsFunctionPointer(normal) || TemplateOf(normal) is not null)
        {
            return true;
        }

        string bare = Underlying(normal);
        return !_structs.ContainsKey(bare) || IsPortable(bare);
    }

    private Layout? Lay(StructDefinition type, Abi abi)
    {
        List<(StructMember, Placement)> placed = [];
        int bit = 0;
        int align = 1;

        // MSVC's open unit: where it starts, its size, and how many of its bits are taken.
        int unitStart = -1;
        int unitSize = 0;
        int unitUsed = 0;

        IReadOnlyList<StructMember> members = MembersOf(type);
        for (int at = 0; at < members.Count;)
        {
            StructMember member = members[at];
            if (member.Union >= 0)
            {
                // An anonymous union: as big and as aligned as its biggest and most aligned member, all of them at its start.
                List<StructMember> union = [.. members.Skip(at).TakeWhile(each => each.Union == member.Union)];
                int unionSize = 0;
                int unionAlign = 1;
                foreach (StructMember each in union)
                {
                    if (SizeOfMember(each, abi) is not (int size, int memberAlign))
                    {
                        return null;
                    }

                    unionSize = Math.Max(unionSize, size);
                    unionAlign = Math.Max(unionAlign, memberAlign);
                }

                unitStart = -1;
                int offset = Up(Bytes(bit), unionAlign);
                placed.AddRange(union.Select(each => (each, new Placement(offset, 0, 0))));
                bit = (offset + Up(unionSize, unionAlign)) * 8;
                align = Math.Max(align, unionAlign);
                at += union.Count;
                continue;
            }

            if (SizeOf(member.Type, abi) is not (int typeSize, int typeAlign))
            {
                return null;
            }

            if (member.Bits > 0)
            {
                int unitBits = typeSize * 8;
                if (abi == Abi.Itanium)
                {
                    if (bit / unitBits != (bit + member.Bits - 1) / unitBits)
                    {
                        bit = Up(bit, unitBits);
                    }

                    int unit = bit / unitBits * typeSize;
                    placed.Add((member, new Placement(unit, bit - (unit * 8), member.Bits)));
                    bit += member.Bits;
                }
                else
                {
                    if (unitStart < 0 || unitSize != typeSize || unitUsed + member.Bits > unitBits)
                    {
                        unitStart = Up(Bytes(bit), typeAlign);
                        unitSize = typeSize;
                        unitUsed = 0;
                        bit = (unitStart + typeSize) * 8;
                    }

                    placed.Add((member, new Placement(unitStart, unitUsed, member.Bits)));
                    unitUsed += member.Bits;
                }

                align = Math.Max(align, typeAlign);
                at++;
                continue;
            }

            unitStart = -1;
            int count = Math.Max(1, member.ArraySize);
            int start = Up(Bytes(bit), typeAlign);
            placed.Add((member, new Placement(start, 0, 0)));
            bit = (start + (typeSize * count)) * 8;
            align = Math.Max(align, typeAlign);
            at++;
        }

        return new Layout(Up(Math.Max(Bytes(bit), 0), align), align, placed);
    }

    private (int Size, int Align)? SizeOfMember(StructMember member, Abi abi) =>
        SizeOf(member.Type, abi) is (int size, int align) ? (size * Math.Max(1, member.ArraySize), align) : null;

    /// <summary>The members of an anonymous union as cimgui writes it: <c>union { int BackupInt[2]; float BackupFloat[2];}</c>.</summary>
    private static IEnumerable<(string Name, string Type, int Size)> UnionMembers(string union)
    {
        string inside = union[(union.IndexOf('{', StringComparison.Ordinal) + 1)..union.LastIndexOf('}')];
        foreach (string declaration in inside.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int split = declaration.LastIndexOfAny([' ', '*']);
            string name = declaration[(split + 1)..].Trim();
            string memberType = declaration[..(split + 1)].Trim();
            int size = 0;
            int bracket = name.IndexOf('[', StringComparison.Ordinal);
            if (bracket >= 0)
            {
                size = int.Parse(name[(bracket + 1)..name.IndexOf(']', StringComparison.Ordinal)], System.Globalization.CultureInfo.InvariantCulture);
                name = name[..bracket];
            }

            yield return (name, memberType, size);
        }
    }

    private static int Bytes(int bits) => (bits + 7) / 8;

    private static int Up(int value, int multiple) => (value + multiple - 1) / multiple * multiple;
}
