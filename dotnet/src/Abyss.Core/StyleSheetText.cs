using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>What a rule of a stylesheet is.</summary>
public enum SheetRuleKind
{
    /// <summary>A selector and a block of declarations.</summary>
    Rule,

    /// <summary><c>@media</c> or <c>@layer</c>: the rules in it follow it, a step in.</summary>
    Group,

    /// <summary>What is edited in the sheet's text alone: <c>@import</c>, <c>@font-face</c>, <c>@keyframes</c>.</summary>
    Other,
}

/// <summary>A declaration of a stylesheet's rule.</summary>
/// <param name="Name">Its property's name, lowercase.</param>
/// <param name="Value">Its value as written, without <c>!important</c>.</param>
/// <param name="Important">Whether it is <c>!important</c>.</param>
public sealed record SheetDeclaration(string Name, string Value, bool Important);

/// <summary>A rule of a stylesheet, as the Style Sheets panel lists it.</summary>
/// <param name="Selector">Its selector as written, or a group's or another at-rule's with its name.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Depth">How many groups and rules it is in.</param>
/// <param name="Line">The line its selector is on, from one.</param>
/// <param name="Valid">Whether bevy_flair reads its selector; one it refuses is skipped as the sheet is read.</param>
/// <param name="Declarations">Its own declarations, in order.</param>
public sealed record SheetRule(
    string Selector,
    SheetRuleKind Kind,
    int Depth,
    int Line,
    bool Valid,
    IReadOnlyList<SheetDeclaration> Declarations);

/// <summary>How a property a stylesheet's rule sets is edited: what its value is.</summary>
public enum StylePropertyKind
{
    /// <summary>A length: a number in a unit, or <c>auto</c>.</summary>
    Length,

    /// <summary>A color.</summary>
    Color,

    /// <summary>One of the words it names.</summary>
    Keyword,

    /// <summary>A number.</summary>
    Number,

    /// <summary>Anything else, edited as its text: a shadow, a gradient, a font, a grid's tracks.</summary>
    Text,
}

/// <summary>A property a stylesheet's rule can set.</summary>
/// <param name="Css">Its name.</param>
/// <param name="Kind">What its value is.</param>
/// <param name="Keywords">The words a keyword's value can be.</param>
/// <param name="Initial">What it is where nothing sets it, as CSS writes it.</param>
public sealed record StyleProperty(string Css, StylePropertyKind Kind, IReadOnlyList<string> Keywords, string Initial);

/// <summary>A property a stylesheet's rule sets, and what to.</summary>
/// <param name="Css">The property's name.</param>
/// <param name="From">The declaration setting it: itself, or a shorthand.</param>
/// <param name="Text">Its value as written; a shorthand's whole value, where it says it in no fixed place.</param>
/// <param name="Important">Whether it is <c>!important</c>.</param>
/// <param name="Unit">A length's unit — <c>px</c>, <c>%</c>, <c>vw</c>, <c>vh</c>, <c>vmin</c>, <c>vmax</c> or <c>auto</c> — where it is one.</param>
/// <param name="Number">A length's number, or a number's.</param>
/// <param name="Color">A color, in sRGB, red, green, blue and alpha, zero to one; null for none.</param>
/// <param name="Keyword">A keyword, as CSS writes it.</param>
public sealed record StyleValue(
    string Css,
    string From,
    string Text,
    bool Important,
    string? Unit,
    float? Number,
    System.Numerics.Vector4? Color,
    string? Keyword);

/// <summary>
/// A stylesheet's text read into its rules, and the edits the Style Sheets panel makes to it, as
/// <c>abyss_core::ui::sheet</c> reads and writes them: the least text changed, what a person wrote
/// kept as they wrote it.
/// </summary>
public static unsafe class StyleSheetText
{
    /// <summary>The rules of a sheet whose text is <paramref name="text"/>, in the order they are written.</summary>
    public static IReadOnlyList<SheetRule> Outline(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        string json;
        fixed (byte* written = bytes)
        {
            byte* given = written;
            json = World.CallForText(
                (output, capacity, done) => AbyssFfi.abyss_ui_sheet_outline(given, (uint)bytes.Length, output, capacity, done),
                nameof(AbyssFfi.abyss_ui_sheet_outline));
        }

        using var document = JsonDocument.Parse(json);
        var rules = new List<SheetRule>();
        foreach (JsonElement rule in document.RootElement.EnumerateArray())
        {
            var declarations = new List<SheetDeclaration>();
            foreach (JsonElement declared in rule.GetProperty("declarations").EnumerateArray())
            {
                declarations.Add(new SheetDeclaration(
                    declared.GetProperty("name").GetString() ?? string.Empty,
                    declared.GetProperty("value").GetString() ?? string.Empty,
                    declared.GetProperty("important").GetBoolean()));
            }

            rules.Add(new SheetRule(
                rule.GetProperty("selector").GetString() ?? string.Empty,
                rule.GetProperty("kind").GetString() switch
                {
                    "group" => SheetRuleKind.Group,
                    "other" => SheetRuleKind.Other,
                    _ => SheetRuleKind.Rule,
                },
                rule.GetProperty("depth").GetInt32(),
                rule.GetProperty("line").GetInt32(),
                rule.GetProperty("valid").GetBoolean(),
                declarations));
        }

        return rules;
    }

    /// <summary>
    /// Why <paramref name="selector"/> is no selector bevy_flair reads — at a sheet's top, or nested in
    /// a rule — or null where it is one.
    /// </summary>
    public static string? SelectorProblem(string selector, bool nested = false)
    {
        ArgumentNullException.ThrowIfNull(selector);
        byte[] bytes = Encoding.UTF8.GetBytes(selector);
        string problem;
        fixed (byte* written = bytes)
        {
            byte* given = written;
            problem = World.CallForText(
                (output, capacity, done) => AbyssFfi.abyss_ui_selector_problem(given, (uint)bytes.Length, nested ? 1u : 0u, output, capacity, done),
                nameof(AbyssFfi.abyss_ui_selector_problem));
        }

        return problem.Length > 0 ? problem : null;
    }

    /// <summary>An edit setting the property <paramref name="css"/> to <paramref name="value"/> in the rule at <paramref name="rule"/>.</summary>
    public static string Set(int rule, string css, string value) => Edit("set", writer =>
    {
        writer.WriteNumber("rule", rule);
        writer.WriteString("css", css);
        writer.WriteString("value", value);
    });

    /// <summary>An edit by which the rule at <paramref name="rule"/> sets <paramref name="css"/> no more.</summary>
    public static string Unset(int rule, string css) => Edit("unset", writer =>
    {
        writer.WriteNumber("rule", rule);
        writer.WriteString("css", css);
    });

    /// <summary>An edit adding an empty rule of <paramref name="selector"/> at the sheet's end.</summary>
    public static string Add(string selector) => Edit("add", writer => writer.WriteString("selector", selector));

    /// <summary>An edit writing the selector of the rule at <paramref name="rule"/> as <paramref name="selector"/>.</summary>
    public static string Rename(int rule, string selector) => Edit("rename", writer =>
    {
        writer.WriteNumber("rule", rule);
        writer.WriteString("selector", selector);
    });

    /// <summary>An edit copying the rule at <paramref name="rule"/>, its comment with it, right after it.</summary>
    public static string Duplicate(int rule) => Edit("duplicate", writer => writer.WriteNumber("rule", rule));

    /// <summary>An edit taking the rule at <paramref name="rule"/>, its comment with it, out.</summary>
    public static string Delete(int rule) => Edit("delete", writer => writer.WriteNumber("rule", rule));

    /// <summary>An edit moving the rule at <paramref name="rule"/> before the one at <paramref name="before"/>, or to the end.</summary>
    public static string Move(int rule, int? before) => Edit("move", writer =>
    {
        writer.WriteNumber("rule", rule);
        if (before is { } at)
        {
            writer.WriteNumber("before", at);
        }
        else
        {
            writer.WriteNull("before");
        }
    });

    private static string Edit(string op, Action<Utf8JsonWriter> fields)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("op", op);
            fields(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    internal static IReadOnlyList<StyleProperty> ReadProperties(string json)
    {
        using var document = JsonDocument.Parse(json);
        var properties = new List<StyleProperty>();
        foreach (JsonElement property in document.RootElement.EnumerateArray())
        {
            properties.Add(new StyleProperty(
                property.GetProperty("css").GetString() ?? string.Empty,
                KindOf(property.GetProperty("kind").GetString()),
                [.. property.GetProperty("keywords").EnumerateArray().Select(word => word.GetString() ?? string.Empty)],
                property.GetProperty("initial").GetString() ?? string.Empty));
        }

        return properties;
    }

    internal static IReadOnlyList<StyleValue> ReadValues(string json)
    {
        using var document = JsonDocument.Parse(json);
        var values = new List<StyleValue>();
        foreach (JsonElement value in document.RootElement.EnumerateArray())
        {
            JsonElement written = value.GetProperty("color");
            System.Numerics.Vector4? color = written.ValueKind == JsonValueKind.Array && written.GetArrayLength() == 4
                ? new System.Numerics.Vector4(written[0].GetSingle(), written[1].GetSingle(), written[2].GetSingle(), written[3].GetSingle())
                : null;
            JsonElement number = value.GetProperty("number");
            values.Add(new StyleValue(
                value.GetProperty("css").GetString() ?? string.Empty,
                value.GetProperty("from").GetString() ?? string.Empty,
                value.GetProperty("text").GetString() ?? string.Empty,
                value.GetProperty("important").GetBoolean(),
                value.GetProperty("unit").GetString(),
                number.ValueKind == JsonValueKind.Number ? number.GetSingle() : null,
                color,
                value.GetProperty("keyword").GetString()));
        }

        return values;
    }

    private static StylePropertyKind KindOf(string? kind) => kind switch
    {
        "length" => StylePropertyKind.Length,
        "color" => StylePropertyKind.Color,
        "keyword" => StylePropertyKind.Keyword,
        "number" => StylePropertyKind.Number,
        _ => StylePropertyKind.Text,
    };
}

public sealed unsafe partial class World
{
    /// <summary>Every property a stylesheet's rule can set, as bevy_flair has them, with what each is and starts as.</summary>
    /// <exception cref="AbyssException">The world has no interface.</exception>
    public IReadOnlyList<StyleProperty> StyleProperties()
    {
        ThrowIfDisposed();
        string json = CallForText(
            (output, capacity, written) => AbyssFfi.abyss_ui_sheet_properties(_handle, output, capacity, written),
            nameof(AbyssFfi.abyss_ui_sheet_properties));
        return StyleSheetText.ReadProperties(json);
    }

    /// <summary>
    /// What the rule at <paramref name="rule"/> among the rules of the sheet whose text is
    /// <paramref name="text"/> sets, each property once, as it sets it last.
    /// </summary>
    /// <exception cref="AbyssException">The world has no interface.</exception>
    public IReadOnlyList<StyleValue> StyleRuleValues(string text, int rule)
    {
        ArgumentNullException.ThrowIfNull(text);
        ThrowIfDisposed();
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        string json;
        fixed (byte* written = bytes)
        {
            byte* given = written;
            json = CallForText(
                (output, capacity, done) => AbyssFfi.abyss_ui_sheet_values(_handle, given, (uint)bytes.Length, (uint)rule, output, capacity, done),
                nameof(AbyssFfi.abyss_ui_sheet_values));
        }

        return StyleSheetText.ReadValues(json);
    }

    /// <summary>
    /// The sheet whose text is <paramref name="text"/> with <paramref name="edit"/> — one of
    /// <see cref="StyleSheetText"/>'s — done to it; or why it cannot be.
    /// </summary>
    /// <returns>The text edited and true, or why it cannot be and false.</returns>
    /// <exception cref="AbyssException">The world has no interface.</exception>
    public (string Text, bool Done) EditStyleSheet(string text, string edit)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(edit);
        ThrowIfDisposed();
        byte[] sheet = Encoding.UTF8.GetBytes(text);
        byte[] asked = Encoding.UTF8.GetBytes(edit);
        uint done = 0;
        string written;
        fixed (byte* sheetBytes = sheet)
        fixed (byte* askedBytes = asked)
        {
            byte* givenSheet = sheetBytes;
            byte* givenEdit = askedBytes;
            uint* doneAt = &done;
            written = CallForText(
                (output, capacity, count) => AbyssFfi.abyss_ui_sheet_edit(
                    _handle, givenSheet, (uint)sheet.Length, givenEdit, (uint)asked.Length, output, capacity, count, doneAt),
                nameof(AbyssFfi.abyss_ui_sheet_edit));
        }

        return (written, done != 0);
    }

    /// <summary>Why <paramref name="value"/> is no value of the property <paramref name="css"/> bevy_flair reads, or null where it is one.</summary>
    /// <exception cref="AbyssException">The world has no interface.</exception>
    public string? StyleValueProblem(string css, string value)
    {
        ArgumentNullException.ThrowIfNull(css);
        ArgumentNullException.ThrowIfNull(value);
        ThrowIfDisposed();
        byte[] name = Encoding.UTF8.GetBytes(css);
        byte[] given = Encoding.UTF8.GetBytes(value);
        string problem;
        fixed (byte* nameBytes = name)
        fixed (byte* givenBytes = given)
        {
            byte* namedAt = nameBytes;
            byte* givenAt = givenBytes;
            problem = CallForText(
                (output, capacity, written) => AbyssFfi.abyss_ui_sheet_value_problem(
                    _handle, namedAt, (uint)name.Length, givenAt, (uint)given.Length, output, capacity, written),
                nameof(AbyssFfi.abyss_ui_sheet_value_problem));
        }

        return problem.Length > 0 ? problem : null;
    }
}
