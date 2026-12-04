using System.Text.Json;

namespace Abyss.DearImGui.Generator;

/// <summary>One of an enum's values, as cimgui names it (<c>ImGuiWindowFlags_NoTitleBar</c>) with the value it computed.</summary>
internal sealed record EnumValue(string Name, long Value);

/// <summary>An enum of Dear ImGui's, by its C name (<c>ImGuiWindowFlags_</c>), from its internal header or its public one.</summary>
/// <param name="Underlying">The C type it is declared on (<c>ImU8</c>), or null for <c>int</c>.</param>
internal sealed record EnumDefinition(string Name, bool Internal, string? Underlying, IReadOnlyList<EnumValue> Values)
{
    /// <summary>The name the binding gives it: the C name without its last underscore.</summary>
    public string FriendlyName => Name.EndsWith('_') ? Name[..^1] : Name;
}

/// <summary>A struct's field: its name without any array size, its C type, and the array size or the bitfield's width when it has one.</summary>
internal sealed record FieldDefinition(string Name, string Type, int ArraySize, string? TemplateType, int Bits);

/// <summary>A struct of Dear ImGui's, by its C name, with its fields in their order.</summary>
internal sealed record StructDefinition(string Name, bool Internal, IReadOnlyList<FieldDefinition> Fields);

/// <summary>A parameter as cimgui declares it: its name and its C type, <c>...</c> for the rest of a variadic one.</summary>
internal sealed record ParameterDefinition(string Name, string Type);

/// <summary>One of a function's overloads, as cimgui exports it.</summary>
/// <param name="ExportedName">The library's symbol, <c>igButton</c> or <c>ImDrawList_AddText_Vec2</c>.</param>
/// <param name="FriendlyName">The C++ name, <c>Button</c> or <c>AddText</c>; <c>Destroy</c> for a destructor.</param>
/// <param name="Struct">The struct it is a member of, or empty for one of the <c>ImGui</c> namespace's or a free function.</param>
/// <param name="Location">The header and line it is declared at, <c>imgui:557</c>.</param>
internal sealed record OverloadDefinition(
    string ExportedName,
    string FriendlyName,
    IReadOnlyList<ParameterDefinition> Parameters,
    IReadOnlyDictionary<string, string> Defaults,
    string ReturnType,
    string Struct,
    string Location,
    bool IsConstructor,
    bool IsDestructor,
    bool IsTemplated)
{
    /// <summary>Whether it is declared in Dear ImGui's internal header.</summary>
    public bool Internal => Location.StartsWith("imgui_internal", StringComparison.Ordinal);

    /// <summary>Whether it is a member of a struct, called on one.</summary>
    public bool IsMember => Struct.Length > 0;
}

/// <summary>A function of cimgui's by its C++ name and struct, with every overload it exports.</summary>
internal sealed record FunctionDefinition(string Name, IReadOnlyList<OverloadDefinition> Overloads);

/// <summary>
/// What cimgui's generator wrote of Dear ImGui's headers (generator/output): the enums and structs
/// of <c>structs_and_enums.json</c>, the functions of <c>definitions.json</c>, the typedefs of
/// <c>typedefs_dict.json</c>.
/// </summary>
internal sealed class Definitions
{
    private Definitions(
        IReadOnlyList<EnumDefinition> enums,
        IReadOnlyList<StructDefinition> structs,
        IReadOnlyList<FunctionDefinition> functions,
        IReadOnlyDictionary<string, string> typedefs)
    {
        Enums = enums;
        Structs = structs;
        Functions = functions;
        Typedefs = typedefs;
    }

    /// <summary>Every enum, in cimgui's order.</summary>
    public IReadOnlyList<EnumDefinition> Enums { get; }

    /// <summary>Every struct, in cimgui's order.</summary>
    public IReadOnlyList<StructDefinition> Structs { get; }

    /// <summary>Every function, by name in ordinal order.</summary>
    public IReadOnlyList<FunctionDefinition> Functions { get; }

    /// <summary>Every typedef: the name, and what it names, <c>unsigned int</c> or <c>int (*)(ImGuiInputTextCallbackData* data);</c>.</summary>
    public IReadOnlyDictionary<string, string> Typedefs { get; }

    /// <summary>Reads the three files of <paramref name="folder"/>.</summary>
    public static Definitions Read(string folder)
    {
        using JsonDocument types = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "structs_and_enums.json")));
        using JsonDocument functions = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "definitions.json")));
        using JsonDocument typedefs = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "typedefs_dict.json")));

        JsonElement root = types.RootElement;
        JsonElement locations = root.GetProperty("locations");
        bool Internal(string name) => locations.TryGetProperty(name, out JsonElement at) && at.GetString()!.StartsWith("imgui_internal", StringComparison.Ordinal);
        Dictionary<string, string> underlying = root.GetProperty("enumtypes").EnumerateObject().ToDictionary(type => type.Name, type => type.Value.GetString()!);

        List<EnumDefinition> enums = [.. root.GetProperty("enums").EnumerateObject().Select(type => new EnumDefinition(
            type.Name,
            Internal(type.Name),
            underlying.GetValueOrDefault(type.Name.TrimEnd('_')),
            [.. type.Value.EnumerateArray().Select(value => new EnumValue(value.GetProperty("name").GetString()!, value.GetProperty("calc_value").GetInt64()))]))];

        // The text editor's state is only declared by imgui_internal.h (imgui_internal.h:1334-1335 at
        // v1.93.1-docking); imstb_textedit.h, which cimgui reads too, is included by imgui_widgets.cpp
        // alone, under the defines that size it, so no header the binding is laid out from has its fields.
        bool OnlyDeclared(string name) => locations.TryGetProperty(name, out JsonElement at) && at.GetString()!.StartsWith("imstb_textedit", StringComparison.Ordinal);
        List<StructDefinition> structs = [.. root.GetProperty("structs").EnumerateObject().Where(type => !OnlyDeclared(type.Name)).Select(type => WithLeftOut(new StructDefinition(
            type.Name,
            Internal(type.Name),
            [.. type.Value.EnumerateArray().Select(Field).Where(field => !field.Type.Contains("static", StringComparison.Ordinal))])))];

        List<FunctionDefinition> functionList = [];
        foreach (JsonProperty function in functions.RootElement.EnumerateObject())
        {
            List<OverloadDefinition> overloads = [];
            foreach (JsonElement overload in function.Value.EnumerateArray())
            {
                string? friendly = Text(overload, "funcname");
                string cimguiName = Text(overload, "cimguiname")!;
                if (cimguiName.EndsWith("_destroy", StringComparison.Ordinal))
                {
                    friendly = "Destroy";
                }

                // cimgui's twins of the variadic calls without their arguments, igText0, are compiled
                // only under CIMGUI_VARGS0 (cimgui.cpp:663 at v1.93.1-docking), which the library is
                // not, and read their text as a format as the variadic ones do.
                if (friendly is null || Flag(overload, "isVARG0"))
                {
                    continue;
                }

                bool constructor = Flag(overload, "constructor");
                string structName = Text(overload, "stname") ?? string.Empty;
                overloads.Add(new OverloadDefinition(
                    Text(overload, "ov_cimguiname") ?? cimguiName,
                    friendly,
                    [.. overload.GetProperty("argsT").EnumerateArray().Select(parameter => new ParameterDefinition(Text(parameter, "name")!, Text(parameter, "type")!))],
                    overload.GetProperty("defaults").ValueKind == JsonValueKind.Object
                        ? overload.GetProperty("defaults").EnumerateObject().ToDictionary(value => value.Name, value => value.Value.GetString()!)
                        : new Dictionary<string, string>(),
                    constructor ? structName + "*" : Text(overload, "ret") ?? "void",
                    structName,
                    Text(overload, "location") ?? string.Empty,
                    constructor,
                    Flag(overload, "destructor"),
                    Flag(overload, "templated")));
            }

            if (overloads.Count > 0)
            {
                functionList.Add(new FunctionDefinition(function.Name, overloads));
            }
        }

        functionList.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        return new Definitions(
            enums,
            structs,
            functionList,
            typedefs.RootElement.EnumerateObject().ToDictionary(type => type.Name, type => type.Value.GetString()!));
    }

    /// <summary>A field as cimgui writes it: <c>MouseDown[5]</c> with a size of 5, a bitfield with its width as text.</summary>
    private static FieldDefinition Field(JsonElement field)
    {
        string name = Text(field, "name")!;
        int bracket = name.IndexOf('[', StringComparison.Ordinal);
        int size = field.TryGetProperty("size", out JsonElement count) ? count.GetInt32() : 0;
        return new FieldDefinition(
            bracket < 0 ? name : name[..bracket],
            Text(field, "type")!,
            size,
            Text(field, "template_type"),
            field.TryGetProperty("bitfield", out JsonElement bits) ? int.Parse(bits.GetString()!, System.Globalization.CultureInfo.InvariantCulture) : 0);
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool Flag(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.True;

    /// <summary>
    /// Fields cimgui leaves out of its description, each with the one it follows: a function pointer
    /// written with a space before its parameters, <c>void (*CleanupFn) (ImGuiContext* ctx, ...)</c>
    /// (imgui_internal.h:2333 at v1.93.1-docking), which would put every field after it eight bytes early.
    /// </summary>
    private static readonly (string Struct, string After, FieldDefinition Field)[] LeftOut =
    [
        ("ImGuiSettingsHandler", "WriteAllFn", new FieldDefinition("CleanupFn", "void(*)(ImGuiContext* ctx,ImGuiSettingsHandler* handler,ImGuiSettingsCleanupArgs* args)", 0, null, 0)),
    ];

    /// <summary><paramref name="type"/> with the fields cimgui left out of it put back, where it still leaves them out.</summary>
    private static StructDefinition WithLeftOut(StructDefinition type)
    {
        foreach ((string name, string after, FieldDefinition field) in LeftOut)
        {
            if (type.Name == name && !type.Fields.Any(each => each.Name == field.Name))
            {
                List<FieldDefinition> fields = [.. type.Fields];
                fields.Insert(fields.FindIndex(each => each.Name == after) + 1, field);
                type = type with { Fields = fields };
            }
        }

        return type;
    }
}
