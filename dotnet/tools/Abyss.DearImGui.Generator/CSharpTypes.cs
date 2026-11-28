namespace Abyss.DearImGui.Generator;

/// <summary>
/// What the binding calls a C type: the names ImGui.NET gave Dear ImGui's types, which the editor
/// was written against (<c>bool</c> as <c>byte</c> where the library reads it, <c>ImVec2</c> as
/// <c>Vector2</c>, a pointer to an <c>Im</c> struct wrapped as its <c>Ptr</c>), and the internal
/// header's types followed through cimgui's typedefs.
/// </summary>
internal sealed class CSharpTypes
{
    /// <summary>
    /// The names given outright, by ImGui.NET's choice (its CodeGenerator/TypeInfo.cs at 1.91.6.1)
    /// but for <c>size_t</c>, which is 64 bits where the binding runs and ImGui.NET declared as 32.
    /// </summary>
    public static readonly Dictionary<string, string> WellKnown = new(StringComparer.Ordinal)
    {
        ["bool"] = "byte",
        ["unsigned char"] = "byte",
        ["signed char"] = "sbyte",
        ["char"] = "byte",
        ["ImWchar"] = "ushort",
        ["ImFileHandle"] = "nint",
        ["ImU8"] = "byte",
        ["ImS8"] = "sbyte",
        ["ImU16"] = "ushort",
        ["ImS16"] = "short",
        ["ImU32"] = "uint",
        ["ImS32"] = "int",
        ["ImU64"] = "ulong",
        ["ImS64"] = "long",
        ["unsigned short"] = "ushort",
        ["unsigned int"] = "uint",
        ["ImVec2"] = "Vector2",
        ["ImVec3"] = "Vector3",
        ["ImVec4"] = "Vector4",
        ["ImWchar16"] = "ushort",
        ["ImWchar32"] = "uint",
        ["ImTextureID"] = "nint",
        ["ImGuiID"] = "uint",
        ["ImDrawIdx"] = "ushort",
        ["ImDrawListSharedData"] = "nint",
        ["ImDrawListSharedData*"] = "nint",
        ["ImDrawCallback"] = "nint",
        ["size_t"] = "nuint",
        ["ImGuiContext*"] = "nint",
        ["ImGuiMemAllocFunc"] = "nint",
        ["ImGuiMemFreeFunc"] = "nint",
        ["ImFontBuilderIO"] = "nint",
        ["float[2]"] = "Vector2*",
        ["float[3]"] = "Vector3*",
        ["float[4]"] = "Vector4*",
        ["int[2]"] = "int*",
        ["int[3]"] = "int*",
        ["int[4]"] = "int*",
        ["float&"] = "float*",
        ["ImVec2[2]"] = "Vector2*",
        ["char* []"] = "byte**",
        ["unsigned char[256]"] = "byte*",
        ["ImGuiKeyChord"] = "ImGuiKey",
        ["ImGuiSelectionUserData"] = "long",
        ["short"] = "short",
        ["signed short"] = "short",
        ["int"] = "int",
        ["signed int"] = "int",
        ["float"] = "float",
        ["double"] = "double",
        ["long long"] = "long",
        ["signed long long"] = "long",
        ["unsigned long long"] = "ulong",
        ["void"] = "void",
        ["void*"] = "void*",
        ["nint"] = "nint",
    };

    /// <summary>The templates' instances by their template, each declared once by hand whatever its element (dotnet/src/Abyss.DearImGui/ImVector.cs).</summary>
    public static readonly HashSet<string> Templates = new(StringComparer.Ordinal) { "ImVector", "ImPool", "ImChunkStream", "ImSpan" };

    /// <summary>The callbacks a parameter can be that the binding has a delegate for, taken as one where a call is made with one.</summary>
    public static readonly HashSet<string> Delegates = new(StringComparer.Ordinal) { "ImGuiSizeCallback", "ImGuiInputTextCallback" };

    /// <summary>The C# types a fixed-size buffer can be of.</summary>
    public static readonly HashSet<string> FixedTypes = new(StringComparer.Ordinal)
    {
        "byte", "sbyte", "char", "ushort", "short", "uint", "int", "ulong", "long", "float", "double",
    };

    private readonly CTypes _c;
    private readonly HashSet<string> _opaque = new(StringComparer.Ordinal);

    public CSharpTypes(CTypes c) => _c = c;

    /// <summary>The struct names the binding uses that cimgui does not describe, which it declares as types with no fields, for pointers to them.</summary>
    public IReadOnlyCollection<string> Undescribed => _opaque;

    /// <summary>
    /// What the binding calls <paramref name="type"/>, a C type with <c>const</c> taken out
    /// (<see cref="CTypes.Normal"/>), where the library itself reads it: in a struct's field or a call
    /// of the library's.
    /// </summary>
    public string Of(string type)
    {
        type = Normal(type);
        int stars = type.EndsWith("**", StringComparison.Ordinal) ? 2 : type.EndsWith('*') ? 1 : 0;
        if (WellKnown.TryGetValue(type, out string? known))
        {
            return known;
        }

        string bare = type[..^stars].Trim();
        string pointers = new('*', stars);
        if (WellKnown.TryGetValue(bare, out known))
        {
            return known + pointers;
        }

        if (_c.IsFunctionPointer(type))
        {
            return stars > 1 ? "nint*" : "nint";
        }

        if (CTypes.TemplateOf(bare) is string template)
        {
            return template + pointers;
        }

        if (Templates.Contains(bare))
        {
            return bare + pointers;
        }

        int bracket = type.IndexOf('[', StringComparison.Ordinal);
        if (bracket > 0)
        {
            return Of(type[..bracket]) + "*";
        }

        if (_c.EnumOf(bare) is EnumDefinition enumType)
        {
            return enumType.FriendlyName + pointers;
        }

        if (_c.StructOf(bare) is not null)
        {
            return bare + pointers;
        }

        string underlying = _c.Underlying(bare);
        if (underlying != bare)
        {
            return Of(underlying + pointers);
        }

        if (!bare.Contains(' ', StringComparison.Ordinal) && bare.Length > 0 && char.IsLetter(bare[0]))
        {
            _opaque.Add(bare);
            return bare + pointers;
        }

        throw new InvalidOperationException($"the binding has no name for {type}");
    }

    /// <summary>
    /// The wrapper of a pointer to one of the library's structs, <c>ImDrawListPtr</c> for
    /// <c>ImDrawList*</c>, as the binding gives one where it is taken or returned; null for a pointer
    /// to anything else, or to a pointer.
    /// </summary>
    public string? WrapperOf(string csharpType)
    {
        if (!csharpType.StartsWith("Im", StringComparison.Ordinal) || !csharpType.EndsWith('*') || csharpType.StartsWith("ImVector", StringComparison.Ordinal))
        {
            return null;
        }

        int stars = csharpType.Length - csharpType.IndexOf('*', StringComparison.Ordinal);
        if (stars > 1)
        {
            return null;
        }

        string bare = csharpType[..^stars];
        return WellKnown.ContainsKey(bare) || Templates.Contains(bare) || CTypes.TemplateOf(bare) is not null || _c.EnumOf(bare) is not null ? null : bare + "Ptr";
    }

    /// <summary>A C type with <c>const</c> taken out, and a template instance by its template where ImGui.NET named it so.</summary>
    public static string Normal(string type)
    {
        string normal = CTypes.Normal(type);
        if (normal.StartsWith("ImVector_", StringComparison.Ordinal))
        {
            return normal.EndsWith('*') ? "ImVector*" : "ImVector";
        }

        if (normal.StartsWith("ImChunkStream_", StringComparison.Ordinal))
        {
            return normal.EndsWith('*') ? "ImChunkStream*" : "ImChunkStream";
        }

        return normal;
    }

    /// <summary><paramref name="name"/> as a C# identifier: a keyword escaped.</summary>
    public static string Identifier(string name) => Keywords.Contains(name) ? "@" + name : name;

    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const",
        "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern",
        "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface",
        "internal", "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out", "override",
        "params", "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
        "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof",
        "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile", "while",
    };
}
