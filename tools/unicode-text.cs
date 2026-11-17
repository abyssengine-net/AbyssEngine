// Writes what the editor reads to show Arabic and Hebrew, from the Unicode Character Database, as C#:
// each character's bidirectional class, the Arabic joining types, the joined forms Unicode encodes
// for Arabic letters and the lam-alef ligatures, and the characters drawn mirrored right to left.
//
//     dotnet run tools/unicode-text.cs -- <ucd folder>
//
// <ucd folder> holds UnicodeData.txt, ArabicShaping.txt and BidiMirroring.txt of one Unicode
// release (https://www.unicode.org/Public/<version>/ucd/); change the version CREDITS.md names with
// it. It writes dotnet/src/Abyss.Editor.Gui/TextOrder.Data.cs, from the folder it is run in, the
// repository's.

using System.Globalization;
using System.Text;

if (args.Length != 1)
{
    Console.Error.WriteLine("usage: dotnet run tools/unicode-text.cs -- <ucd folder>");
    return 1;
}

string folder = args[0];
string version = File.ReadLines(Path.Combine(folder, "ArabicShaping.txt")).First().Split('-')[1].Replace(".txt", string.Empty);
string[] classNames = ["L", "R", "AL", "EN", "ES", "ET", "AN", "CS", "NSM", "BN", "B", "S", "WS", "ON", "LRE", "LRO", "RLE", "RLO", "PDF", "LRI", "RLI", "FSI", "PDI"];

// UnicodeData.txt: a line a character, or a range's First and Last; fields are separated by semicolons,
// the bidirectional class the fifth and the decomposition the sixth.
var classes = new byte[0x10000];
var forms = new SortedDictionary<int, int[]>();
var lamAlef = new SortedDictionary<int, int[]>();
string[] formTags = ["<isolated>", "<final>", "<initial>", "<medial>"];
int? first = null;
foreach (string line in File.ReadLines(Path.Combine(folder, "UnicodeData.txt")))
{
    string[] fields = line.Split(';');
    int code = int.Parse(fields[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    if (code > 0xFFFF)
    {
        break;
    }

    byte bidi = (byte)Array.IndexOf(classNames, fields[4]);
    if (fields[1].EndsWith(", First>", StringComparison.Ordinal))
    {
        first = code;
        continue;
    }

    for (int each = first ?? code; each <= code; each++)
    {
        classes[each] = bidi;
    }

    first = null;
    string[] decomposition = fields[5].Split(' ', StringSplitOptions.RemoveEmptyEntries);
    int form = decomposition.Length > 1 ? Array.IndexOf(formTags, decomposition[0]) : -1;
    if (form < 0)
    {
        continue;
    }

    int[] parts = [.. decomposition.Skip(1).Select(part => int.Parse(part, NumberStyles.HexNumber, CultureInfo.InvariantCulture))];
    if (parts.Length == 1 && parts[0] is >= 0x0600 and < 0x0800)
    {
        int[] row = forms.TryGetValue(parts[0], out int[]? had) ? had : forms[parts[0]] = new int[4];
        row[form] = row[form] == 0 ? code : row[form];
    }
    else if (parts is [0x0644, int alef] && form < 2 && code is >= 0xFEF5 and <= 0xFEFC)
    {
        int[] row = lamAlef.TryGetValue(alef, out int[]? had) ? had : lamAlef[alef] = new int[2];
        row[form] = code;
    }
}

// Unassigned characters take their block's class (DerivedBidiClass.txt's @missing lines): right to
// left in Hebrew's and Arabic's blocks and their presentation forms.
(int From, int To, string Class)[] missing =
[
    (0x0590, 0x05FF, "R"), (0x07C0, 0x085F, "R"), (0xFB1D, 0xFB4F, "R"),
    (0x0600, 0x07BF, "AL"), (0x0860, 0x08FF, "AL"), (0xFB50, 0xFDCF, "AL"), (0xFDF0, 0xFDFF, "AL"), (0xFE70, 0xFEFF, "AL"),
];
var assigned = new bool[0x10000];
foreach (string line in File.ReadLines(Path.Combine(folder, "UnicodeData.txt")))
{
    int code = int.Parse(line[..line.IndexOf(';')], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    if (code <= 0xFFFF)
    {
        assigned[code] = true;
    }
}

foreach ((int from, int to, string name) in missing)
{
    for (int code = from; code <= to; code++)
    {
        if (!assigned[code])
        {
            classes[code] = (byte)Array.IndexOf(classNames, name);
        }
    }
}

// Each run of one class, by its first character.
var runs = new List<(int Start, byte Class)>();
for (int code = 0; code <= 0xFFFF; code++)
{
    if (runs.Count == 0 || runs[^1].Class != classes[code])
    {
        runs.Add((code, classes[code]));
    }
}

// ArabicShaping.txt: code; name; joining type; joining group. A character not listed joins as its
// general category says, which the editor reads from .NET.
var joining = new SortedDictionary<int, char>();
foreach (string line in File.ReadLines(Path.Combine(folder, "ArabicShaping.txt")))
{
    if (line.Length == 0 || line[0] == '#')
    {
        continue;
    }

    string[] fields = line.Split(';');
    int code = int.Parse(fields[0].Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    if (code <= 0xFFFF)
    {
        joining[code] = fields[2].Trim()[0];
    }
}

// BidiMirroring.txt: code; its mirror.
var mirrors = new SortedDictionary<int, int>();
foreach (string line in File.ReadLines(Path.Combine(folder, "BidiMirroring.txt")))
{
    string entry = line.Split('#')[0].Trim();
    if (entry.Length == 0)
    {
        continue;
    }

    string[] fields = entry.Split(';');
    int code = int.Parse(fields[0].Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    int mirror = int.Parse(fields[1].Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    if (code <= 0xFFFF && mirror <= 0xFFFF)
    {
        mirrors[code] = mirror;
    }
}

static string Hex(int code) => $"0x{code:X4}";
static string Rows(IEnumerable<string> items, int perLine)
{
    var text = new StringBuilder();
    int at = 0;
    foreach (string item in items)
    {
        text.Append(at % perLine == 0 ? "\n        " : " ").Append(item).Append(',');
        at++;
    }

    return text.ToString();
}

string joiningTypes = "UTRLDC";
string data = $$"""
    // <auto-generated>
    // Made by tools/unicode-text.cs from the Unicode Character Database {{version}}: UnicodeData.txt,
    // ArabicShaping.txt and BidiMirroring.txt. The data is Unicode's, under the Unicode License v3
    // (Copyright © 1991-2025 Unicode, Inc.); see CREDITS.md. Run the script again rather than editing this.
    // </auto-generated>

    namespace Abyss.Editor.Gui;

    public static partial class TextOrder
    {
        /// <summary>The release of the Unicode Character Database this file was made from.</summary>
        public const string UnicodeVersion = "{{version}}";

        /// <summary>The first character of each run of one bidirectional class, the run going on to the next's first.</summary>
        private static ReadOnlySpan<ushort> ClassRuns => [{{Rows(runs.Select(run => Hex(run.Start)), 12)}}
        ];

        /// <summary>Each run's class, a <see cref="BidiClass"/>.</summary>
        private static ReadOnlySpan<byte> ClassOfRuns => [{{Rows(runs.Select(run => run.Class.ToString(CultureInfo.InvariantCulture)), 24)}}
        ];

        /// <summary>The characters ArabicShaping.txt gives a joining type, in order.</summary>
        private static ReadOnlySpan<ushort> Joiners => [{{Rows(joining.Keys.Select(Hex), 12)}}
        ];

        /// <summary>Each one's type, a <see cref="Joining"/>: U, T, R, L, D or C.</summary>
        private static ReadOnlySpan<byte> JoinerTypes => [{{Rows(joining.Values.Select(type => joiningTypes.IndexOf(type).ToString(CultureInfo.InvariantCulture)), 24)}}
        ];

        /// <summary>Each Arabic letter Unicode encodes joined forms of, then its isolated, final, initial and medial form, zero where there is none.</summary>
        private static ReadOnlySpan<ushort> Forms => [{{Rows(forms.SelectMany(form => new[] { form.Key }.Concat(form.Value)).Select(Hex), 10)}}
        ];

        /// <summary>Each alef lam joins with into one letter, then the ligature alone and joined to the letter before.</summary>
        private static ReadOnlySpan<ushort> LamAlefs => [{{Rows(lamAlef.SelectMany(form => new[] { form.Key }.Concat(form.Value)).Select(Hex), 12)}}
        ];

        /// <summary>Each character drawn mirrored right to left, then its mirror, in order.</summary>
        private static ReadOnlySpan<ushort> Mirrors => [{{Rows(mirrors.SelectMany(pair => new[] { pair.Key, pair.Value }).Select(Hex), 12)}}
        ];
    }

    """;

string output = Path.Combine("dotnet", "src", "Abyss.Editor.Gui", "TextOrder.Data.cs");
File.WriteAllText(output, data.Replace("\r\n", "\n"));
Console.WriteLine($"{output}: Unicode {version}, {runs.Count} class runs, {joining.Count} joining types, {forms.Count} letters' forms, {lamAlef.Count} lam-alefs, {mirrors.Count} mirrors");
return 0;
