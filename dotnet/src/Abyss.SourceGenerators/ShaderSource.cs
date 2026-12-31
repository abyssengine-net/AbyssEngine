using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Abyss.Core;

namespace Abyss.SourceGenerators;

/// <summary>
/// What a game's shader takes, read from its text for the keys the build writes: each value of the struct at its
/// first binding, by its name and the C# type it holds, and each texture at the odd bindings after it, by its name.
/// </summary>
/// <remarks>
/// <para>
/// Read as the engine reads a shader it loads (abyss-core, <c>src/shading/layout.rs</c>): comments taken out, the
/// file's <c>@group(..) @binding(..) var</c> declarations found by hand, the material's group
/// <c>constants::MATERIAL_BIND_GROUP</c> or its number, a sprite's values and textures from binding 20, and the
/// struct by its name in the same file. The engine lays the struct out with naga and says where each value sits;
/// the keys need only names and types, so neither is restated here. A test holds the two readers to the same
/// values over every shader the engine ships and its templates.
/// </para>
/// <para>
/// A value no C# type holds as the shader does - a vector of integers - has no key, and is set by its name.
/// </para>
/// </remarks>
internal static class ShaderSource
{
    /// <summary>The material's bind group, which <c>constants::MATERIAL_BIND_GROUP</c> stands for (bevy_pbr 0.20.1, <c>src/material.rs:75</c>).</summary>
    private const int MaterialGroup = 3;

    /// <summary>Where a sprite shader's values are, after the sprite's own bindings (layout.rs, <c>SPRITE_BINDINGS</c>).</summary>
    private const int SpriteBindings = 20;

    /// <summary>How many textures a shader takes, at the odd bindings after its values (layout.rs, <c>TEXTURES</c>).</summary>
    private const int Textures = 4;

    /// <summary>What a UI shader imports, and a sprite shader (layout.rs, <c>UI_INPUT</c> and <c>SPRITE_INPUT</c>).</summary>
    private const string UiInput = "bevy_ui_render::ui_vertex_output";
    private const string SpriteInput = "bevy_sprite_render::mesh2d::vertex_output";

    /// <summary>The values and textures <paramref name="source"/> takes; none of either for a file the engine would refuse.</summary>
    internal static (List<AddressShaderValue> Values, List<string> Textures) Read(string source)
    {
        string bare = WithoutComments(source);
        int first = !bare.Contains(UiInput) && bare.Contains(SpriteInput) ? SpriteBindings : 0;

        var values = new List<AddressShaderValue>();
        var textures = new string?[Textures];
        foreach (Declaration declaration in Declarations(bare))
        {
            int binding = declaration.Binding - first;
            if (!declaration.Material || binding < 0)
            {
                continue;
            }

            if (binding == 0 && declaration.Space == "uniform" && StructBody(bare, declaration.Type) is { } body)
            {
                values = Members(body);
            }
            else if (binding % 2 == 1 && binding < 2 * Textures && declaration.Type.StartsWith("texture_2d", StringComparison.Ordinal))
            {
                textures[(binding - 1) / 2] = declaration.Name;
            }
        }

        var named = new List<string>();
        foreach (string? texture in textures)
        {
            if (texture is not null)
            {
                named.Add(texture);
            }
        }

        return (values, named);
    }

    /// <summary>The C# type a WGSL type holds as a material value, or null for one no C# type holds as the shader does.</summary>
    /// <param name="type">The type, its whitespace taken out: <c>vec4&lt;f32&gt;</c>, <c>vec4f</c>.</param>
    internal static string? CSharpOf(string type) => type switch
    {
        "f32" => "float",
        "i32" => "int",
        "u32" => "uint",
        "vec2<f32>" or "vec2f" => "global::System.Numerics.Vector2",
        "vec3<f32>" or "vec3f" => "global::System.Numerics.Vector3",
        "vec4<f32>" or "vec4f" => "global::System.Numerics.Vector4",
        "mat4x4<f32>" or "mat4x4f" => "global::System.Numerics.Matrix4x4",
        _ => null,
    };

    /// <summary>Each member of a struct's body, its attributes passed over, that a C# type holds.</summary>
    private static List<AddressShaderValue> Members(string body)
    {
        var found = new List<AddressShaderValue>();
        foreach (string member in TopLevel(body, ','))
        {
            var attributes = new List<string>();
            string rest = WithoutAttributes(member, attributes);
            int colon = rest.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }

            string name = rest.Substring(0, colon).Trim();
            string held = Squeezed(rest.Substring(colon + 1));

            // A color of three or four floats is a Color, which the engine converts to the linear numbers the shader reads.
            bool color = attributes.Contains("color") || attributes.Contains("hdr_color");
            string? type = color && held is "vec3<f32>" or "vec3f" or "vec4<f32>" or "vec4f"
                ? "global::Abyss.Core.Color"
                : CSharpOf(held);
            if (type is not null && name.Length > 0)
            {
                found.Add(new AddressShaderValue(name, type));
            }
        }

        return found;
    }

    /// <summary>
    /// A member with the attributes before it passed over: <c>@color @default(1, 0, 0, 1) tint: vec4f</c> is
    /// <c>tint: vec4f</c>, and <paramref name="names"/> is given <c>color</c> and <c>default</c>.
    /// </summary>
    private static string WithoutAttributes(string member, List<string> names)
    {
        string rest = member.TrimStart();
        while (rest.StartsWith("@", StringComparison.Ordinal))
        {
            int at = 1;
            while (at < rest.Length && (char.IsLetterOrDigit(rest[at]) || rest[at] == '_'))
            {
                at++;
            }

            names.Add(rest.Substring(1, at - 1));
            rest = rest.Substring(at).TrimStart();
            if (rest.StartsWith("(", StringComparison.Ordinal))
            {
                int close = Closing(rest);
                rest = close < 0 ? string.Empty : rest.Substring(close + 1).TrimStart();
            }
        }

        return rest;
    }

    /// <summary>Where the parenthesis closing the one <paramref name="text"/> starts with is.</summary>
    private static int Closing(string text)
    {
        int depth = 0;
        for (int at = 0; at < text.Length; at++)
        {
            if (text[at] == '(')
            {
                depth++;
            }
            else if (text[at] == ')' && --depth == 0)
            {
                return at;
            }
        }

        return -1;
    }

    /// <summary>A <c>var</c> the file declares in a group and at a binding, as layout.rs's <c>Declaration</c>.</summary>
    private sealed class Declaration(bool material, int binding, string space, string name, string type)
    {
        public bool Material { get; } = material;

        public int Binding { get; } = binding;

        /// <summary>What is between <c>var&lt;</c> and <c>&gt;</c>, empty for a texture or a sampler.</summary>
        public string Space { get; } = space;

        public string Name { get; } = name;

        /// <summary>Its type, its whitespace taken out.</summary>
        public string Type { get; } = type;
    }

    /// <summary>Every <c>@group(..) @binding(..) var</c> in the file, as layout.rs's <c>declarations</c> finds them: a statement ends at a semicolon.</summary>
    private static List<Declaration> Declarations(string bare)
    {
        var found = new List<Declaration>();
        foreach (string whole in bare.Split(';'))
        {
            int start = whole.LastIndexOf("@group", StringComparison.Ordinal);
            if (start < 0)
            {
                continue;
            }

            string statement = whole.Substring(start);
            if (Attribute(statement, "@group") is not { } group
                || Attribute(statement, "@binding") is not { } said
                || !int.TryParse(said.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int binding))
            {
                continue;
            }

            int var = statement.IndexOf("var", StringComparison.Ordinal);
            if (var < 0)
            {
                continue;
            }

            string rest = statement.Substring(var + 3).TrimStart();
            string space = string.Empty;
            if (rest.StartsWith("<", StringComparison.Ordinal))
            {
                int end = rest.IndexOf('>');
                if (end < 0)
                {
                    continue;
                }

                space = rest.Substring(1, end - 1).Trim();
                rest = rest.Substring(end + 1);
            }

            int colon = rest.IndexOf(':');
            if (colon < 0)
            {
                continue;
            }

            group = group.Trim();
            bool material = group == "constants::MATERIAL_BIND_GROUP"
                || (int.TryParse(group, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number == MaterialGroup);
            found.Add(new Declaration(material, binding, space, rest.Substring(0, colon).Trim(), Squeezed(rest.Substring(colon + 1))));
        }

        return found;
    }

    /// <summary>What is between the parentheses after <paramref name="name"/>, as layout.rs's <c>attribute</c>.</summary>
    private static string? Attribute(string statement, string name)
    {
        int at = statement.IndexOf(name, StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }

        string after = statement.Substring(at + name.Length);
        int open = after.IndexOf('(');
        int close = after.IndexOf(')');
        return open >= 0 && open < close ? after.Substring(open + 1, close - open - 1) : null;
    }

    /// <summary>What is between the braces of <c>struct <paramref name="type"/></c>, as layout.rs's <c>struct_body</c>.</summary>
    private static string? StructBody(string text, string type)
    {
        int from = 0;
        while (text.IndexOf("struct", from, StringComparison.Ordinal) is int start && start >= 0)
        {
            int after = start + "struct".Length;
            int end = after;
            while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] == '_' || char.IsWhiteSpace(text[end])))
            {
                end++;
            }

            if (end < text.Length && text.Substring(after, end - after).Trim() == type && text[end] == '{')
            {
                int close = text.IndexOf('}', end + 1);
                return close < 0 ? null : text.Substring(end + 1, close - end - 1);
            }

            from = after;
        }

        return null;
    }

    /// <summary>The parts between each separator outside parentheses and angle brackets, as layout.rs's <c>top_level</c>.</summary>
    private static List<string> TopLevel(string text, char separator)
    {
        var parts = new List<string>();
        int depth = 0;
        int from = 0;
        for (int at = 0; at < text.Length; at++)
        {
            char c = text[at];
            if (c is '(' or '<')
            {
                depth++;
            }
            else if (c is ')' or '>')
            {
                depth--;
            }
            else if (c == separator && depth == 0)
            {
                parts.Add(text.Substring(from, at - from));
                from = at + 1;
            }
        }

        parts.Add(text.Substring(from));
        return parts;
    }

    /// <summary>The text with its whitespace taken out, as layout.rs gives a declaration's type.</summary>
    private static string Squeezed(string text)
    {
        var built = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (!char.IsWhiteSpace(c))
            {
                built.Append(c);
            }
        }

        return built.ToString();
    }

    /// <summary>The file with its comments taken out, line breaks kept, as layout.rs's <c>without_comments</c>.</summary>
    private static string WithoutComments(string source)
    {
        var built = new StringBuilder(source.Length);
        int depth = 0;
        for (int at = 0; at < source.Length; at++)
        {
            char c = source[at];
            char next = at + 1 < source.Length ? source[at + 1] : '\0';
            if (c == '/' && next == '*')
            {
                at++;
                depth++;
            }
            else if (c == '*' && next == '/' && depth > 0)
            {
                at++;
                depth--;
            }
            else if (c == '/' && next == '/' && depth == 0)
            {
                int line = source.IndexOf('\n', at);
                if (line < 0)
                {
                    break;
                }

                built.Append('\n');
                at = line;
            }
            else if (c == '\n')
            {
                built.Append('\n');
            }
            else if (depth == 0)
            {
                built.Append(c);
            }
        }

        return built.ToString();
    }
}
