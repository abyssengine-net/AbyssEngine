// Writes the engine's number, date and duration formats from Unicode CLDR's, as Rust: for each language
// the engine knows, its number symbols and patterns in Latin digits and in its own, its compact numbers,
// its months, weekdays, day periods, era and date and time patterns, its duration units, its relative
// times, and whether it is written right to left.
//
//     dotnet run tools/cldr-formats.cs -- <cldr-json folder>
//
// <cldr-json folder> holds, of a cldr-json release (https://github.com/unicode-org/cldr-json), for each
// language: main/<code>/numbers.json (cldr-numbers-full), ca-gregorian.json and dateFields.json (cldr-dates-full),
// units.json (cldr-units-full), listPatterns.json and layout.json (cldr-misc-full); and
// numberingSystems.json (cldr-core/supplemental). A language is named as CLDR names it, and the engine
// finds a code it does not have by its shorter one: en-US is en, pt-BR is pt. It writes
// rust/crates/abyss-core/src/localization/format/cldr.rs, from the folder it is run in, the repository's;
// format it with `rustfmt --edition 2024` after, as the repository keeps it. Change the version
// CREDITS.md and ThirdPartyNotices.Cldr name with it.

using System.Globalization;
using System.Text;
using System.Text.Json;

if (args.Length != 1)
{
    Console.Error.WriteLine("usage: dotnet run tools/cldr-formats.cs -- <cldr-json folder>");
    return 1;
}

string root = args[0];
JsonElement Read(string path) => JsonDocument.Parse(File.ReadAllText(Path.Combine(root, path))).RootElement;
// A Rust string of `text`: each invisible format character, a zero-width space or a direction mark,
// written as its code, so the file shows where one is.
static string Literal(string text)
{
    StringBuilder written = new("\"");
    foreach (Rune rune in text.EnumerateRunes())
    {
        written.Append(rune.Value switch
        {
            '\\' => "\\\\",
            '"' => "\\\"",
            _ when Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format => $"\\u{{{rune.Value:X}}}",
            _ => rune.ToString(),
        });
    }
    return written.Append('"').ToString();
}
static string Text(JsonElement value) => value.ValueKind == JsonValueKind.Object ? value.GetProperty("_value").GetString()! : value.GetString()!;
static JsonElement Main(JsonElement file) => file.GetProperty("main").EnumerateObject().First().Value;

JsonElement supplemental = Read("numberingSystems.json").GetProperty("supplemental");
JsonElement systems = supplemental.GetProperty("numberingSystems");
string[] categories = ["zero", "one", "two", "few", "many", "other"];
string[] weekdays = ["sun", "mon", "tue", "wed", "thu", "fri", "sat"];
string version = supplemental.GetProperty("version").GetProperty("_cldrVersion").GetString()!;
string unicode = supplemental.GetProperty("version").GetProperty("_unicodeVersion").GetString()!;

// The integer part of a decimal pattern's groups: `#,##,##0.###` is 3 then 2.
static (int Primary, int Secondary) Grouping(string pattern)
{
    string whole = pattern.Split(';')[0].Split('.')[0];
    string[] groups = whole.Split(',');
    int primary = groups.Length > 1 ? groups[^1].Length : 0;
    int secondary = groups.Length > 2 ? groups[^2].Length : primary;
    return (primary, secondary);
}

string Symbols(JsonElement numbers, string system)
{
    JsonElement symbols = numbers.GetProperty($"symbols-numberSystem-{system}");
    string decimals = Text(numbers.GetProperty($"decimalFormats-numberSystem-{system}").GetProperty("standard"));
    string percent = Text(numbers.GetProperty($"percentFormats-numberSystem-{system}").GetProperty("standard"));
    (int primary, int secondary) = Grouping(decimals);
    return $"Symbols {{ decimal: {Literal(symbols.GetProperty("decimal").GetString()!)}, group: {Literal(symbols.GetProperty("group").GetString()!)}, minus: {Literal(symbols.GetProperty("minusSign").GetString()!)}, percent: {Literal(symbols.GetProperty("percentSign").GetString()!)}, percent_pattern: {Literal(percent)}, primary: {primary}, secondary: {secondary} }}";
}

var output = new StringBuilder();
var entries = new StringBuilder();
foreach (string code in Directory.EnumerateDirectories(Path.Combine(root, "main")).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal))
{
    JsonElement numberFile = Read($"main/{code}/numbers.json");
    JsonElement numbers = Main(numberFile).GetProperty("numbers");
    JsonElement gregorian = Main(Read($"main/{code}/ca-gregorian.json")).GetProperty("dates").GetProperty("calendars").GetProperty("gregorian");
    JsonElement units = Main(Read($"main/{code}/units.json")).GetProperty("units");
    JsonElement lists = Main(Read($"main/{code}/listPatterns.json")).GetProperty("listPatterns");
    JsonElement layout = Main(Read($"main/{code}/layout.json")).GetProperty("layout");
    JsonElement fields = Main(Read($"main/{code}/dateFields.json")).GetProperty("dates").GetProperty("fields");

    string defaultSystem = numbers.GetProperty("defaultNumberingSystem").GetString()!;
    string nativeSystem = numbers.TryGetProperty("otherNumberingSystems", out JsonElement others) && others.TryGetProperty("native", out JsonElement native)
        ? native.GetString()!
        : defaultSystem;
    string nativeData = nativeSystem != "latn"
        && systems.GetProperty(nativeSystem).TryGetProperty("_digits", out JsonElement digits)
        && numbers.TryGetProperty($"symbols-numberSystem-{nativeSystem}", out _)
        && numbers.TryGetProperty($"decimalFormats-numberSystem-{nativeSystem}", out _)
        && numbers.TryGetProperty($"percentFormats-numberSystem-{nativeSystem}", out _)
            ? $"Some(({Literal(digits.GetString()!)}, {Symbols(numbers, nativeSystem)}))"
            : "None";

    // Compact numbers, Latin's, by the power of ten and plural category each is for.
    var compact = new List<string>();
    foreach (JsonProperty pattern in numbers.GetProperty("decimalFormats-numberSystem-latn").GetProperty("short").GetProperty("decimalFormat").EnumerateObject())
    {
        string[] parts = pattern.Name.Split("-count-");
        if (parts.Length != 2 || pattern.Name.Contains("-alt-", StringComparison.Ordinal))
        {
            continue;
        }

        int category = Array.IndexOf(categories, parts[1]);
        compact.Add($"({parts[0].Length - 1}, {category}, {Literal(pattern.Value.GetString()!)})");
    }

    string Twelve(JsonElement names) => "[" + string.Join(", ", Enumerable.Range(1, 12).Select(month => Literal(names.GetProperty(month.ToString()).GetString()!))) + "]";
    string Seven(JsonElement names) => "[" + string.Join(", ", weekdays.Select(day => Literal(names.GetProperty(day).GetString()!))) + "]";
    string Unit(string name) =>
        "[" + string.Join(", ", categories.Select(category => units.GetProperty("short").GetProperty($"duration-{name}").TryGetProperty($"unitPattern-count-{category}", out JsonElement found) ? Literal(found.GetString()!) : "\"\"")) + "]";
    // A unit's relative times in a width, long's where the width has none: what it says before now and
    // after for each plural category, and its words for the last, this and the next.
    string Relative(string unit, string width)
    {
        JsonElement field = fields.TryGetProperty(unit + width, out JsonElement found) ? found : fields.GetProperty(unit);
        string Patterns(string direction) =>
            "[" + string.Join(", ", categories.Select(category =>
                field.TryGetProperty($"relativeTime-type-{direction}", out JsonElement patterns)
                && patterns.TryGetProperty($"relativeTimePattern-count-{category}", out JsonElement pattern)
                    ? Literal(pattern.GetString()!)
                    : "\"\"")) + "]";
        string Word(string offset) => field.TryGetProperty($"relative-type-{offset}", out JsonElement word) ? Literal(word.GetString()!) : "\"\"";
        return $"Relative {{ past: {Patterns("past")}, future: {Patterns("future")}, words: [{Word("-1")}, {Word("0")}, {Word("1")}] }}";
    }

    string RelativeWidth(string width) =>
        "[" + string.Join(", ", new[] { "second", "minute", "hour", "day", "week", "month", "year" }.Select(unit => Relative(unit, width))) + "]";
    JsonElement periods = gregorian.GetProperty("dayPeriods").GetProperty("format").GetProperty("abbreviated");
    JsonElement dates = gregorian.GetProperty("dateFormats");
    JsonElement times = gregorian.GetProperty("timeFormats");

    entries.Append($$"""
        Formats {
            code: {{Literal(code)}},
            latin: {{Symbols(numbers, "latn")}},
            native: {{nativeData}},
            native_default: {{(defaultSystem != "latn").ToString().ToLowerInvariant()}},
            min_grouping: {{numbers.GetProperty("minimumGroupingDigits").GetString()}},
            compact: &[{{string.Join(", ", compact)}}],
            months: {{Twelve(gregorian.GetProperty("months").GetProperty("format").GetProperty("wide"))}},
            months_short: {{Twelve(gregorian.GetProperty("months").GetProperty("format").GetProperty("abbreviated"))}},
            days: {{Seven(gregorian.GetProperty("days").GetProperty("format").GetProperty("wide"))}},
            days_alone: {{Seven(gregorian.GetProperty("days").GetProperty("stand-alone").GetProperty("wide"))}},
            am: {{Literal(periods.GetProperty("am").GetString()!)}},
            pm: {{Literal(periods.GetProperty("pm").GetString()!)}},
            era: {{Literal(gregorian.GetProperty("eras").GetProperty("eraAbbr").GetProperty("1").GetString()!)}},
            dates: [{{string.Join(", ", new[] { "short", "medium", "long", "full" }.Select(length => Literal(Text(dates.GetProperty(length)))))}}],
            times: [{{Literal(Text(times.GetProperty("short")))}}, {{Literal(Text(times.GetProperty("medium")))}}],
            units: [{{Unit("day")}}, {{Unit("hour")}}, {{Unit("minute")}}, {{Unit("second")}}],
            unit_pair: {{Literal(lists.GetProperty("listPattern-type-unit-short").GetProperty("2").GetString()!)}},
            hms: {{Literal(units.GetProperty("durationUnit-type-hms").GetProperty("durationUnitPattern").GetString()!)}},
            ms: {{Literal(units.GetProperty("durationUnit-type-ms").GetProperty("durationUnitPattern").GetString()!)}},
            relative: [{{RelativeWidth("")}}, {{RelativeWidth("-short")}}],
            right_to_left: {{(layout.GetProperty("orientation").GetProperty("characterOrder").GetString() == "right-to-left").ToString().ToLowerInvariant()}},
        },

        """);
}

output.Append($$"""
    //! The number, date, duration and relative time formats of Unicode CLDR {{version}} (Unicode {{unicode}}), `cldr-json`'s
    //! cldr-numbers-full, cldr-dates-full (the Gregorian calendar), cldr-units-full and cldr-misc-full,
    //! with cldr-core's numbering systems, made from them by a script (`tools/cldr-formats.cs`), for each
    //! language the engine knows by name, as CLDR names it.
    //!
    //! The data is Unicode's, under the Unicode License v3 (Copyright © 2015-2024 Unicode, Inc.); see
    //! CREDITS.md, which records it, and the notices a built game carries.

    use super::{Formats, Relative, Symbols};

    /// Each language's formats, sorted by its code as bytes.
    pub(super) static FORMATS: &[Formats] = &[

    """);
output.Append(entries);
output.Append("];\n");

string target = Path.Combine("rust", "crates", "abyss-core", "src", "localization", "format", "cldr.rs");
Directory.CreateDirectory(Path.GetDirectoryName(target)!);
File.WriteAllText(target, output.ToString().Replace("\r\n", "\n"));
Console.WriteLine($"wrote {target}");
return 0;
