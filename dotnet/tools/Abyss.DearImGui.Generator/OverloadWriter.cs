using System.Text.RegularExpressions;

namespace Abyss.DearImGui.Generator;

/// <summary>
/// The binding's own overloads of the library's calls: text as <c>string</c> and
/// <c>ReadOnlySpan&lt;char&gt;</c>, a <c>bool</c> as one, a pointer to a value as <c>ref</c> or
/// <c>out</c>, a struct's pointer wrapped, a returned value through <c>pOut</c> returned, and one
/// overload for each parameter with a default that is left out, from the last.
/// </summary>
internal sealed partial class OverloadWriter
{
    private readonly CTypes _c;
    private readonly CSharpTypes _types;
    private readonly HashSet<string> _written = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _casts = new(StringComparer.Ordinal);

    /// <summary>The parameters given a second overload with another type: an atlas's pixels as a number as well as bytes.</summary>
    private static readonly Dictionary<string, (string Parameter, string Type)> Variants = new(StringComparer.Ordinal)
    {
        ["ImFontAtlas_GetTexDataAsAlpha8"] = ("out_pixels", "nint*"),
        ["ImFontAtlas_GetTexDataAsRGBA32"] = ("out_pixels", "nint*"),
    };

    public OverloadWriter(CTypes c, CSharpTypes types)
    {
        _c = c;
        _types = types;
    }

    /// <summary>The defaults the binding writes otherwise than as C writes them.</summary>
    private static readonly Dictionary<string, string> KnownDefaults = new(StringComparer.Ordinal)
    {
        ["((void *)0)"] = "null",
        ["((void*)0)"] = "null",
        ["NULL"] = "null",
        ["nullptr"] = "null",
        ["ImVec2(0,0)"] = "new Vector2()",
        ["ImVec2(0.0f,0.0f)"] = "new Vector2()",
        ["ImVec2(-FLT_MIN,0)"] = "new Vector2(-1.17549435E-38f, 0.0f)",
        ["ImVec2(-1,0)"] = "new Vector2(-1, 0)",
        ["ImVec2(1,0)"] = "new Vector2(1, 0)",
        ["ImVec2(1,1)"] = "new Vector2(1, 1)",
        ["ImVec2(0,1)"] = "new Vector2(0, 1)",
        ["ImVec4(0,0,0,0)"] = "new Vector4()",
        ["ImVec4(1,1,1,1)"] = "new Vector4(1, 1, 1, 1)",
        ["ImVec4(0,0,0,-1)"] = "new Vector4(0, 0, 0, -1)",
        ["ImGuiCond_Once"] = "ImGuiCond.Once",
        ["ImGuiPopupFlags_None"] = "ImGuiPopupFlags.None",
        ["FLT_MAX"] = "float.MaxValue",
        ["-FLT_MAX"] = "-float.MaxValue",
        ["FLT_MIN"] = "1.17549435E-38f",
        ["-FLT_MIN"] = "-1.17549435E-38f",
        ["(((ImU32)(255)<<24)|((ImU32)(255)<<16)|((ImU32)(255)<<8)|((ImU32)(255)<<0))"] = "0xFFFFFFFF",
        ["sizeof(ImU8)"] = "sizeof(byte)",
        ["sizeof(ImS8)"] = "sizeof(sbyte)",
        ["sizeof(ImU16)"] = "sizeof(ushort)",
        ["sizeof(ImS16)"] = "sizeof(short)",
        ["sizeof(ImU32)"] = "sizeof(uint)",
        ["sizeof(ImS32)"] = "sizeof(int)",
        ["sizeof(ImU64)"] = "sizeof(ulong)",
        ["sizeof(ImS64)"] = "sizeof(long)",
    };

    /// <summary>The library's text calls the binding writes by hand, as their buffer is the caller's (dotnet/src/Abyss.DearImGui/ImGui.Text.cs).</summary>
    public static readonly HashSet<string> WrittenByHand = new(StringComparer.Ordinal) { "igInputText", "igInputTextMultiline", "igInputTextWithHint" };

    /// <summary>Forgets the signatures written, before the next class.</summary>
    public void StartClass() => _written.Clear();

    /// <summary>Whether the binding writes overloads of <paramref name="overload"/> at all.</summary>
    public bool Writes(OverloadDefinition overload)
    {
        if (overload.ExportedName.Contains('~', StringComparison.Ordinal) || overload.IsConstructor || overload.IsTemplated)
        {
            return false;
        }

        if (overload.Parameters.Any(parameter => CTypes.Normal(parameter.Type).Contains('(', StringComparison.Ordinal) || CTypes.Normal(parameter.Type) == "va_list"))
        {
            return false;
        }

        // ImGui::GetID and PushID of a start and an end, which would be the same as those of one text.
        return !((overload.FriendlyName == "GetID" || overload.FriendlyName == "PushID") && overload.Parameters.Count > 1);
    }

    /// <summary>Writes every overload of <paramref name="overload"/>, a member of the struct <paramref name="self"/> points at or none for a static one.</summary>
    public void Write(CodeWriter writer, OverloadDefinition overload, string? self, string native)
    {
        WriteEach(writer, overload, self, native);
        if (Variants.TryGetValue(overload.ExportedName, out (string Parameter, string Type) variant))
        {
            ParameterDefinition original = overload.Parameters.First(parameter => parameter.Name == variant.Parameter);
            _casts[variant.Parameter] = _types.Of(CSharpTypes.Normal(original.Type));
            WriteEach(writer, overload with { Parameters = [.. overload.Parameters.Select(parameter => parameter == original ? parameter with { Type = variant.Type } : parameter)] }, self, native);
            _casts.Clear();
        }
    }

    private void WriteEach(CodeWriter writer, OverloadDefinition overload, string? self, string native)
    {
        List<KeyValuePair<string, string>> defaults = [.. overload.Defaults.OrderByDescending(value => IndexOf(overload, value.Key))];
        for (int left = defaults.Count; left >= 0; left--)
        {
            Dictionary<string, string> taken = [];
            bool known = true;
            for (int at = 0; at < left; at++)
            {
                taken[defaults[at].Key] = defaults[at].Value;
            }

            foreach ((string name, string value) in taken)
            {
                ParameterDefinition parameter = overload.Parameters.First(each => each.Name == name);
                if (CTypes.Normal(parameter.Type) != "char*" && DefaultOf(value, parameter) is null)
                {
                    known = false;
                }
            }

            if (known)
            {
                Emit(writer, overload, taken, self, native);
            }
        }
    }

    private static int IndexOf(OverloadDefinition overload, string name)
    {
        for (int at = 0; at < overload.Parameters.Count; at++)
        {
            if (overload.Parameters[at].Name == name)
            {
                return at;
            }
        }

        throw new InvalidOperationException($"{overload.ExportedName} has no parameter {name}");
    }

    private sealed class Marshalled
    {
        public Marshalled(string type, bool pinned, string variable, bool hasDefault)
        {
            Type = type;
            Pinned = pinned;
            Variable = variable;
            HasDefault = hasDefault;
        }

        public string Type { get; }

        public bool Pinned { get; }

        public string Variable { get; }

        public bool HasDefault { get; }

        public string? PinTarget { get; init; }
    }

    private void Emit(CodeWriter writer, OverloadDefinition overload, Dictionary<string, string> defaults, string? self, string native)
    {
        ParameterDefinition[] parameters = [.. overload.Parameters];
        ParameterDefinition[] ranges = [.. parameters.Where(parameter => parameter.Name.EndsWith("_begin", StringComparison.Ordinal) || parameter.Name.EndsWith("_end", StringComparison.Ordinal))];
        if (ranges.Any(parameter => CTypes.Normal(parameter.Type) != "char*"))
        {
            // A start and an end of anything but text, which the binding takes as given.
            return;
        }

        if (ranges.Any(parameter => parameter.Name.EndsWith("_end", StringComparison.Ordinal) && defaults.ContainsKey(parameter.Name)))
        {
            // Text's end is always the end of the text given, so an overload without one would be the same as one with.
            return;
        }

        string returnType = CTypes.Normal(overload.ReturnType);
        string nativeReturn = _types.Of(returnType);
        string? wrappedReturn = _types.WrapperOf(nativeReturn);
        string safeReturn = wrappedReturn ?? returnType switch
        {
            "bool" => "bool",
            "char*" => "string",
            "ImWchar*" or "void*" => "nint",
            _ => nativeReturn,
        };

        List<(string Type, string Name)> arguments = [];
        Marshalled?[] marshalled = new Marshalled?[parameters.Length];
        List<string> before = [];
        List<string> after = [];
        int selfAt = -1;
        int outAt = -1;
        string? outType = null;
        for (int at = 0; at < parameters.Length; at++)
        {
            ParameterDefinition parameter = parameters[at];
            string type = CSharpTypes.Normal(parameter.Type);
            if (parameter.Name == "self")
            {
                selfAt = at;
                continue;
            }

            if (parameter.Name == "...")
            {
                continue;
            }

            string name = CSharpTypes.Identifier(parameter.Name);
            string nativeType = _types.Of(type);
            if (name == "pOut" && returnType == "void")
            {
                outAt = at;
                outType = nativeType.TrimEnd('*');
                before.Add($"{outType} __retval;");
                continue;
            }

            if (type == "char*")
            {
                string text = name;
                bool hasDefault = false;
                if (defaults.TryGetValue(parameter.Name, out string? value))
                {
                    hasDefault = true;
                    text = DefaultOf(value, parameter) ?? value;
                }

                string variable = "native_" + parameter.Name;
                marshalled[at] = new Marshalled("string", false, variable, hasDefault);
                if (text == "null")
                {
                    before.Add($"byte* {variable} = null;");
                }
                else if (parameter.Name.EndsWith("_end", StringComparison.Ordinal))
                {
                    string start = parameters[at - 1].Name;
                    marshalled[at] = new Marshalled(nativeType, false, $"native_{start}+{start}_byteCount", false);
                    continue;
                }
                else
                {
                    // A text's start must not be null, so one not given is empty.
                    bool nullable = !hasDefault && !parameter.Name.EndsWith("_begin", StringComparison.Ordinal);
                    before.Add($"byte* {variable};");
                    before.Add($"int {name}_byteCount = 0;");
                    if (nullable)
                    {
                        before.Add($"if ({text} != null)");
                        before.Add("{");
                    }

                    // The text a variadic call reads as its format is written with each % doubled,
                    // so it prints as it is: the binding passes C no arguments for a format to read.
                    bool format = at + 1 < parameters.Length && parameters[at + 1].Name == "...";
                    before.Add(format
                        ? $"    {name}_byteCount = Util.FormatByteCount({text});"
                        : $"    {name}_byteCount = Encoding.UTF8.GetByteCount({text});");
                    before.Add($"    if ({name}_byteCount > Util.StackAllocationSizeLimit)");
                    before.Add("    {");
                    before.Add($"        {variable} = Util.Allocate({name}_byteCount + 1);");
                    before.Add("    }");
                    before.Add("    else");
                    before.Add("    {");
                    before.Add($"        byte* {variable}_stackBytes = stackalloc byte[{name}_byteCount + 1];");
                    before.Add($"        {variable} = {variable}_stackBytes;");
                    before.Add("    }");
                    before.Add($"    int {variable}_offset = Util.{(format ? "GetFormatUtf8" : "GetUtf8")}({text}, {variable}, {name}_byteCount);");
                    before.Add($"    {variable}[{variable}_offset] = 0;");
                    if (nullable)
                    {
                        before.Add("}");
                        before.Add($"else {{ {variable} = null; }}");
                    }

                    after.Add($"if ({name}_byteCount > Util.StackAllocationSizeLimit)");
                    after.Add("{");
                    after.Add($"    Util.Free({variable});");
                    after.Add("}");
                }
            }
            else if (defaults.TryGetValue(parameter.Name, out string? value))
            {
                // C's null for a callback, which the binding takes as the number its address is.
                string given = DefaultOf(value, parameter)!;
                marshalled[at] = new Marshalled(nativeType, false, name, true);
                before.Add($"{nativeType} {name} = {(given == "null" && !nativeType.EndsWith('*') ? "default" : given)};");
            }
            else if (type == "char* []")
            {
                string variable = "native_" + parameter.Name;
                marshalled[at] = new Marshalled("string[]", false, variable, false);
                before.Add($"int* {name}_byteCounts = stackalloc int[{name}.Length];");
                before.Add($"int {name}_byteCount = 0;");
                before.Add($"for (int i = 0; i < {name}.Length; i++)");
                before.Add("{");
                before.Add($"    string s = {name}[i];");
                before.Add($"    {name}_byteCounts[i] = Encoding.UTF8.GetByteCount(s);");
                before.Add($"    {name}_byteCount += {name}_byteCounts[i] + 1;");
                before.Add("}");
                before.Add($"byte* {variable}_data = stackalloc byte[{name}_byteCount];");
                before.Add("int offset = 0;");
                before.Add($"for (int i = 0; i < {name}.Length; i++)");
                before.Add("{");
                before.Add($"    string s = {name}[i];");
                before.Add($"    offset += Util.GetUtf8(s, {variable}_data + offset, {name}_byteCounts[i]);");
                before.Add($"    {variable}_data[offset++] = 0;");
                before.Add("}");
                before.Add($"byte** {variable} = stackalloc byte*[{name}.Length];");
                before.Add("offset = 0;");
                before.Add($"for (int i = 0; i < {name}.Length; i++)");
                before.Add("{");
                before.Add($"    {variable}[i] = &{variable}_data[offset];");
                before.Add($"    offset += {name}_byteCounts[i] + 1;");
                before.Add("}");
            }
            else if (type == "bool")
            {
                string variable = "native_" + parameter.Name;
                marshalled[at] = new Marshalled("bool", false, variable, false);
                before.Add($"byte {variable} = {name} ? (byte)1 : (byte)0;");
            }
            else if (type == "bool*")
            {
                string variable = "native_" + parameter.Name;
                marshalled[at] = new Marshalled("ref bool", false, variable, false);
                before.Add($"byte {variable}_val = {name} ? (byte)1 : (byte)0;");
                before.Add($"byte* {variable} = &{variable}_val;");
                after.Add($"{name} = {variable}_val != 0;");
            }
            else if (type is "void*" or "ImWchar*")
            {
                string pointer = type == "void*" ? "void*" : "ushort*";
                string variable = "native_" + parameter.Name;
                marshalled[at] = new Marshalled("nint", false, variable, false);
                before.Add($"{pointer} {variable} = ({pointer}){name}.ToPointer();");
            }
            else if (CSharpTypes.Delegates.Contains(type))
            {
                string variable = "native_" + parameter.Name;
                marshalled[at] = new Marshalled(type, false, variable, false);
                before.Add($"nint {variable} = {name} is null ? 0 : Marshal.GetFunctionPointerForDelegate({name});");
                after.Add($"GC.KeepAlive({name});");
            }
            else if (_types.WrapperOf(nativeType) is string wrapper && !CSharpTypes.WellKnown.ContainsKey(type) && !CSharpTypes.WellKnown.ContainsKey(type[..^1]))
            {
                string variable = "native_" + parameter.Name;
                marshalled[at] = new Marshalled(wrapper, false, variable, false);
                before.Add($"{nativeType} {variable} = {name}.NativePtr;");
            }
            // A pointer the binding names as a handle, ImGuiContext* or ImDrawListSharedData* as nint,
            // is passed as it is, not as a reference to what it points at.
            else if ((type.EndsWith('*') || type.Contains('[', StringComparison.Ordinal) || type.EndsWith('&')) && type != "void*"
                && !(CSharpTypes.WellKnown.TryGetValue(type, out string? handle) && !handle.EndsWith('*')))
            {
                string target = _types.Of(type);
                string pointee = target.EndsWith('*') ? target[..^1] : target;
                bool output = parameter.Name.Contains("out_", StringComparison.Ordinal) || parameter.Name == "out";
                marshalled[at] = new Marshalled($"{(output ? "out" : "ref")} {pointee}", true, "native_" + parameter.Name, false)
                {
                    PinTarget = name,
                };
            }
            else
            {
                marshalled[at] = new Marshalled(nativeType, false, name, false);
            }

            if (!marshalled[at]!.HasDefault)
            {
                arguments.Add((marshalled[at]!.Type, name));
            }
        }

        if (arguments.Any(argument => argument.Type == "string"))
        {
            string spans = string.Join(", ", arguments.Select(argument => $"{(argument.Type == "string" ? "ReadOnlySpan<char>" : argument.Type)} {argument.Name}"));
            Method(writer, overload, self, native, outType, safeReturn, spans, before, marshalled, selfAt, outAt, nativeReturn, after, wrappedReturn is not null, parameters);
        }

        string list = string.Join(", ", arguments.Select(argument => $"{argument.Type} {argument.Name}"));
        Method(writer, overload, self, native, outType, safeReturn, list, before, marshalled, selfAt, outAt, nativeReturn, after, wrappedReturn is not null, parameters);
    }

    private void Method(
        CodeWriter writer,
        OverloadDefinition overload,
        string? self,
        string native,
        string? outType,
        string safeReturn,
        string list,
        List<string> before,
        Marshalled?[] marshalled,
        int selfAt,
        int outAt,
        string nativeReturn,
        List<string> after,
        bool wrapped,
        ParameterDefinition[] parameters)
    {
        string returned = outType ?? safeReturn;
        string name = CSharpTypes.Identifier(overload.FriendlyName);
        string signature = $"{name}({Regex.Replace(list, @" [@\w]+(,|$)", "$1")})";
        if (!_written.Add(signature))
        {
            return;
        }

        writer.Open($"public {(self is null ? "static " : string.Empty)}{returned} {name}({list})");
        foreach (string line in before)
        {
            writer.Line(line);
        }

        List<string> passed = [];
        int pins = 0;
        for (int at = 0; at < marshalled.Length; at++)
        {
            if (at == selfAt)
            {
                passed.Add($"({_types.Of(CSharpTypes.Normal(parameters[at].Type))})({self})");
                continue;
            }

            if (at == outAt)
            {
                passed.Add("&__retval");
                continue;
            }

            Marshalled? each = marshalled[at];
            if (each is null)
            {
                continue;
            }

            if (each.Pinned)
            {
                writer.Open($"fixed ({_types.Of(CSharpTypes.Normal(parameters[at].Type))} native_{parameters[at].Name} = &{each.PinTarget})");
                pins++;
            }

            passed.Add(_casts.TryGetValue(parameters[at].Name, out string? cast) ? $"({cast}){each.Variable}" : each.Variable);
        }

        string call = $"{native}.{overload.ExportedName}({string.Join(", ", passed)});";
        writer.Line(safeReturn == "void" ? call : $"{nativeReturn} ret = {call}");
        foreach (string line in after)
        {
            writer.Line(line);
        }

        if (safeReturn != "void")
        {
            string returnType = CTypes.Normal(overload.ReturnType);
            writer.Line(safeReturn switch
            {
                "bool" => "return ret != 0;",
                _ when returnType == "char*" => "return Util.StringFromPtr(ret);",
                _ when returnType is "ImWchar*" or "void*" => "return (nint)ret;",
                _ => wrapped ? $"return new {safeReturn}(ret);" : "return ret;",
            });
        }

        if (outType is not null)
        {
            writer.Line("return __retval;");
        }

        for (int pin = 0; pin < pins; pin++)
        {
            writer.Close();
        }

        writer.Close();
    }

    /// <summary>
    /// What a parameter's default of <paramref name="value"/>, as C writes it, is in C#, or null when
    /// the binding cannot say, and then writes no overload that leaves the parameter out.
    /// </summary>
    private string? DefaultOf(string value, ParameterDefinition parameter)
    {
        string type = CTypes.Normal(parameter.Type);
        if (type == "ImGuiContext*")
        {
            return "0";
        }

        if (KnownDefaults.TryGetValue(value, out string? known))
        {
            return known;
        }

        if (type == "bool")
        {
            return bool.Parse(value) ? "1" : "0";
        }

        if (value.Contains('%', StringComparison.Ordinal))
        {
            return null;
        }

        // An enum's values by name, alone or or'd: the numbers they are.
        if (EnumValues().IsMatch(value) && value.Split('|').All(name => _c.IsEnumValue(name.Trim())))
        {
            long number = value.Split('|').Aggregate(0L, (sum, name) => sum | _c.ValueOf(name.Trim()));
            string target = _types.Of(type);
            return number < 0 ? $"({target})({number})" : $"({target}){number}";
        }

        bool isEnum = _c.EnumOf(type) is not null || type == "ImGuiMouseButton";
        if (isEnum)
        {
            string target = _types.Of(type);
            return value.StartsWith('-') ? $"({target})({value})" : $"({target}){value}";
        }

        // A number, numbers worked out or a primitive's size, which C# reads as C does.
        if (Number().IsMatch(value) || Arithmetic().IsMatch(value) || value is "sizeof(float)" or "sizeof(int)" or "sizeof(double)")
        {
            // C's 1.f has no digit after its point, which C# wants: 1.0f.
            return PointWithoutDigits().Replace(value, "$1.0f");
        }

        if (Vector().Match(value) is { Success: true } vector)
        {
            string[] parts = [.. vector.Groups["parts"].Value.Split(',').Select(part => DefaultOf(part.Trim(), new ParameterDefinition(parameter.Name, "float")) ?? string.Empty)];
            if (parts.All(part => part.Length > 0))
            {
                return $"new Vector{vector.Groups["size"].Value}({string.Join(", ", parts)})";
            }
        }

        return null;
    }

    [GeneratedRegex(@"^[A-Za-z_][\w]*(\s*\|\s*[A-Za-z_][\w]*)*$")]
    private static partial Regex EnumValues();

    [GeneratedRegex(@"^-?(0x[0-9A-Fa-f]+|\d+(\.\d*)?(e-?\d+)?f?)$")]
    private static partial Regex Number();

    [GeneratedRegex(@"^[-+*/(). \d]+(\.\d*f?)?[-+*/(). \df]*$")]
    private static partial Regex Arithmetic();

    [GeneratedRegex(@"(\d)\.f\b")]
    private static partial Regex PointWithoutDigits();

    [GeneratedRegex(@"^ImVec(?<size>[24])\((?<parts>[^()]*)\)$")]
    private static partial Regex Vector();
}
