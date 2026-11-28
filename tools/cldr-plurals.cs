// Writes the engine's plural rules from Unicode CLDR's, as Rust: each language's condition for each plural
// category but Other, and CLDR's samples of each category for the tests.
//
//     dotnet run tools/cldr-plurals.cs -- <plurals.json>
//
// <plurals.json> is cldr-json/cldr-core/supplemental/plurals.json of a cldr-json release
// (https://github.com/unicode-org/cldr-json); copy that release's LICENSE over
// rust/crates/abyss-core/src/localization/plural/CLDR-LICENSE.txt with it, and change the version CREDITS.md and
// ThirdPartyNotices.Cldr name. It writes rust/crates/abyss-core/src/localization/plural/cldr.rs and
// plural/tests/samples.rs, from the folder it is run in, the repository's; format the two with
// `rustfmt --edition 2024` after, as the repository keeps them.

using System.Text;
using System.Text.Json;

if (args.Length != 1)
{
    Console.Error.WriteLine("usage: dotnet run tools/cldr-plurals.cs -- <plurals.json>");
    return 1;
}

using JsonDocument document = JsonDocument.Parse(File.ReadAllText(args[0]));
JsonElement supplemental = document.RootElement.GetProperty("supplemental");
string cldr = supplemental.GetProperty("version").GetProperty("_cldrVersion").GetString()!;
string unicode = supplemental.GetProperty("version").GetProperty("_unicodeVersion").GetString()!;
JsonElement cardinal = supplemental.GetProperty("plurals-type-cardinal");
string[] order = ["zero", "one", "two", "few", "many", "other"];
static string Variant(string category) => char.ToUpperInvariant(category[0]) + category[1..];
static string Literal(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

List<string> languages = [.. cardinal.EnumerateObject().Select(language => language.Name).Order(StringComparer.Ordinal)];

var rules = new StringBuilder();
rules.Append($"""
    //! The cardinal plural rules of Unicode CLDR {cldr} (Unicode {unicode}),
    //! `cldr-json/cldr-core/supplemental/plurals.json`, made from it by a script: each language's
    //! condition for each category it has but Other, in CLDR's order, its samples left out. Other is what
    //! no condition matched.
    //!
    //! The data is Unicode's, under the Unicode License v3 (Copyright © 2015-2024 Unicode, Inc.); see
    //! CREDITS.md, which records it, and the notices a built game carries.

    use super::Category;

    /// Each language CLDR gives rules for, sorted by its code as bytes, with its conditions.
    pub(super) static CARDINAL: &[(&str, &[(Category, &str)])] = &[

    """);
foreach (string language in languages)
{
    JsonElement held = cardinal.GetProperty(language);
    IEnumerable<string> conditions = order
        .Where(category => category != "other" && held.TryGetProperty($"pluralRule-count-{category}", out _))
        .Select(category => $"(Category::{Variant(category)}, {Literal(held.GetProperty($"pluralRule-count-{category}").GetString()!.Split('@')[0].Trim())})");
    rules.Append($"    ({Literal(language)}, &[{string.Join(", ", conditions)}]),\n");
}

rules.Append("];\n");

var samples = new StringBuilder();
samples.Append($"""
    //! CLDR {cldr}'s samples of each language's plural categories, from the same
    //! `plurals.json` as `cldr.rs`, for the tests: integers and decimals as CLDR writes them, a range
    //! as `a~b`, a compact exponent as `c`, more left out as `...`. Unicode's data, under the Unicode
    //! License v3.

    use super::super::Category;

    /// Each language's categories, each with its integer and its decimal samples.
    pub(super) static SAMPLES: &[(&str, Category, &str, &str)] = &[

    """);
foreach (string language in languages)
{
    JsonElement held = cardinal.GetProperty(language);
    foreach (string category in order)
    {
        if (!held.TryGetProperty($"pluralRule-count-{category}", out JsonElement rule))
        {
            continue;
        }

        string text = rule.GetString()!;
        string Sampled(string kind)
        {
            int at = text.IndexOf(kind, StringComparison.Ordinal);
            if (at < 0)
            {
                return string.Empty;
            }

            string after = text[(at + kind.Length)..];
            int next = after.IndexOf('@', StringComparison.Ordinal);
            return (next < 0 ? after : after[..next]).Trim();
        }

        samples.Append($"    ({Literal(language)}, Category::{Variant(category)}, {Literal(Sampled("@integer"))}, {Literal(Sampled("@decimal"))}),\n");
    }
}

samples.Append("];\n");

string folder = Path.Combine("rust", "crates", "abyss-core", "src", "localization", "plural");
File.WriteAllText(Path.Combine(folder, "cldr.rs"), rules.ToString().ReplaceLineEndings("\n"));
File.WriteAllText(Path.Combine(folder, "tests", "samples.rs"), samples.ToString().ReplaceLineEndings("\n"));
Console.WriteLine($"{languages.Count} languages, CLDR {cldr}");
return 0;
