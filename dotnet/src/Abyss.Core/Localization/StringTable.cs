using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Abyss.Core;

/// <summary>
/// One of a game's strings, as code names it: its table's identity, its entry's, and its name,
/// <c>Menu.Play</c>, which shows where no language has it. The build writes one for each entry of
/// each string table, <c>Strings.Menu.Play</c>.
/// </summary>
/// <param name="Table">Its table's asset identity.</param>
/// <param name="Entry">Its entry's identity in the table, given when it was made and never another's.</param>
/// <param name="Name">Its table's name and its own, apart by a point.</param>
public readonly record struct StringKey(AssetGuid Table, uint Entry, string Name)
{
    /// <summary>Its name.</summary>
    public override string ToString() => Name;
}

/// <summary>What kind of value a string's argument holds, which says how it is written.</summary>
public enum ArgumentKind : byte
{
    /// <summary>Text, written as it is: a name, a year, a player's ID.</summary>
    Text = 0,

    /// <summary>A number, written as the language writes numbers: grouped, its point the language's, its digits the game's.</summary>
    Number = 1,

    /// <summary>A date and time of day, the player's own, written in the language's date or time pattern.</summary>
    Date = 2,

    /// <summary>A length of time, written in the language's units or as a timer.</summary>
    Duration = 3,
}

/// <summary>
/// An argument a string is filled in with: <c>{count}</c> in it gives way to the argument named
/// <c>count</c>, written as the language writes its kind of value, and <c>{price:0.00}</c> in a style
/// of its kind. Made from a name and a number, a date, a length of time or a text:
/// <c>("count", coins)</c>, <c>("day", DateTime.Now)</c>, <c>("left", TimeSpan.FromMinutes(5))</c>.
/// </summary>
/// <remarks>
/// A number, a date or a length of time is held as it is and written straight into what the engine
/// reads as a string is filled in, so filling one in every frame makes no text of it; <see cref="Value"/>
/// makes that text only when asked.
/// </remarks>
public readonly struct LocalizedArgument
{
    /// <summary>The most bytes a value held as other than text is written in: a decimal's 30 or so, a date's 19.</summary>
    internal const int MostValueBytes = 64;

    /// <summary>How a date is written for the engine: the player's time, to the second.</summary>
    private const string DateFormat = "yyyy-MM-dd'T'HH:mm:ss";

    /// <summary>The value given as text; null for one held as a number, a date or a length of time.</summary>
    private readonly string? _text;

    /// <summary>A whole number.</summary>
    private readonly long _whole;

    /// <summary>A number with a fraction, a float's as it was, or a length of time's seconds.</summary>
    private readonly double _real;

    /// <summary>A decimal number.</summary>
    private readonly decimal _exact;

    /// <summary>A date and time of day, in the player's time.</summary>
    private readonly DateTime _date;

    /// <summary>Which of them it holds.</summary>
    private readonly Held _held;

    /// <summary>An argument of a name and the text it gives, as it is.</summary>
    public LocalizedArgument(string name, string value)
        : this(name, value, ArgumentKind.Text)
    {
    }

    /// <summary>An argument of a name, a value as text and the kind of value it is.</summary>
    /// <param name="name">The name a string writes it as.</param>
    /// <param name="value">A number as C# writes one with no culture's, <c>1234.5</c>; a date as <c>2026-12-31T15:45:30</c>; a length of time as its seconds; or a text.</param>
    /// <param name="kind">What kind of value it is.</param>
    public LocalizedArgument(string name, string value, ArgumentKind kind)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        Name = name;
        _text = value;
        Kind = kind;
    }

    private LocalizedArgument(string name, ArgumentKind kind, Held held, long whole = 0, double real = 0, decimal exact = 0, DateTime date = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        Name = name;
        Kind = kind;
        _held = held;
        _whole = whole;
        _real = real;
        _exact = exact;
        _date = date;
    }

    /// <summary>What an argument holds, where it is not text.</summary>
    private enum Held : byte
    {
        Text,
        Whole,
        Single,
        Double,
        Decimal,
        Date,
        Seconds,
    }

    /// <summary>The name a string writes it as, in braces.</summary>
    public string Name { get; }

    /// <summary>What it gives, as text: a number as C# writes it with no culture's, which also picks a plural form.</summary>
    public string Value => _text ?? Written();

    /// <summary>What kind of value it is.</summary>
    public ArgumentKind Kind { get; }

    /// <summary>The most bytes <see cref="WriteValue"/> writes.</summary>
    internal int ValueBytes => _text is { } text ? Encoding.UTF8.GetByteCount(text) : MostValueBytes;

    /// <summary>A whole number, written as the language writes numbers.</summary>
    public static implicit operator LocalizedArgument((string Name, int Value) argument) =>
        new(argument.Name, ArgumentKind.Number, Held.Whole, whole: argument.Value);

    /// <summary>A whole number, written as the language writes numbers.</summary>
    public static implicit operator LocalizedArgument((string Name, long Value) argument) =>
        new(argument.Name, ArgumentKind.Number, Held.Whole, whole: argument.Value);

    /// <summary>A number with a fraction, as short as writes it exactly, written as the language writes numbers.</summary>
    public static implicit operator LocalizedArgument((string Name, float Value) argument) =>
        new(argument.Name, ArgumentKind.Number, Held.Single, real: argument.Value);

    /// <summary>A number with a fraction, as short as writes it exactly, written as the language writes numbers.</summary>
    public static implicit operator LocalizedArgument((string Name, double Value) argument) =>
        new(argument.Name, ArgumentKind.Number, Held.Double, real: argument.Value);

    /// <summary>A decimal number, its places as it has them, written as the language writes numbers.</summary>
    public static implicit operator LocalizedArgument((string Name, decimal Value) argument) =>
        new(argument.Name, ArgumentKind.Number, Held.Decimal, exact: argument.Value);

    /// <summary>A date and time of day, in the player's time: one in UTC is turned into theirs.</summary>
    public static implicit operator LocalizedArgument((string Name, DateTime Value) argument) =>
        new(argument.Name, ArgumentKind.Date, Held.Date, date: Local(argument.Value));

    /// <summary>A moment, in the player's time.</summary>
    public static implicit operator LocalizedArgument((string Name, DateTimeOffset Value) argument) =>
        new(argument.Name, ArgumentKind.Date, Held.Date, date: argument.Value.LocalDateTime);

    /// <summary>A length of time.</summary>
    public static implicit operator LocalizedArgument((string Name, TimeSpan Value) argument) =>
        new(argument.Name, ArgumentKind.Duration, Held.Seconds, real: argument.Value.TotalSeconds);

    /// <summary>A text, written as it is.</summary>
    public static implicit operator LocalizedArgument((string Name, string Value) argument) =>
        new(argument.Name, argument.Value);

    /// <summary>A date as the engine reads one: the player's time, to the second.</summary>
    internal static string DateText(DateTime value) => Local(value).ToString(DateFormat, CultureInfo.InvariantCulture);

    /// <summary>A length of time as the engine reads one: its seconds.</summary>
    internal static string DurationText(TimeSpan value) => value.TotalSeconds.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Writes what it gives into <paramref name="into"/> as UTF-8, at least <see cref="ValueBytes"/> long, as
    /// <see cref="Value"/> says it: how many bytes.
    /// </summary>
    internal int WriteValue(Span<byte> into)
    {
        CultureInfo invariant = CultureInfo.InvariantCulture;
        int written = 0;
        bool fits = _held switch
        {
            Held.Text => (written = Encoding.UTF8.GetBytes(_text ?? string.Empty, into)) >= 0,
            Held.Whole => _whole.TryFormat(into, out written, default, invariant),
            Held.Single => ((float)_real).TryFormat(into, out written, default, invariant),
            Held.Double or Held.Seconds => _real.TryFormat(into, out written, default, invariant),
            Held.Decimal => _exact.TryFormat(into, out written, default, invariant),
            _ => _date.TryFormat(into, out written, DateFormat, invariant),
        };
        return fits ? written : throw new InvalidOperationException("An argument's value is longer than any number is written.");
    }

    /// <summary>A date in the player's time: one in UTC turned into theirs.</summary>
    private static DateTime Local(DateTime value) => value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;

    /// <summary>What it gives, as text, made now.</summary>
    private string Written()
    {
        Span<byte> written = stackalloc byte[MostValueBytes];
        return Encoding.UTF8.GetString(written[..WriteValue(written)]);
    }
}

/// <summary>
/// One entry of a string table: its name, its identity, and what it says in each language, a text,
/// or for a string with a count, a text for each plural form of the language.
/// </summary>
public sealed class StringEntry
{
    internal StringEntry(string key, uint id)
    {
        Key = key;
        Id = id;
    }

    /// <summary>Its name, which code names it by: <c>Play</c> in <c>Strings.Menu.Play</c>.</summary>
    public string Key { get; set; }

    /// <summary>Its identity in the table, given when it was made, kept through a rename, and never another entry's.</summary>
    public uint Id { get; }

    /// <summary>The argument its plural forms are picked by, <c>count</c> unless it says another; null for an entry with one text a language.</summary>
    public string? Plural { get; set; }

    /// <summary>
    /// What a translator is told of it - "Main menu button, 12 letters at most" - kept in the table
    /// and its spreadsheets, never in a build; null for none.
    /// </summary>
    public string? Note { get; set; }

    /// <summary>Each language's text, by its code, for an entry with one text a language.</summary>
    public Dictionary<string, string> Texts { get; } = new(StringComparer.Ordinal);

    /// <summary>Each language's text for each plural form, by its code, for an entry with plural forms.</summary>
    public Dictionary<string, SortedDictionary<PluralCategory, string>> Forms { get; } = new(StringComparer.Ordinal);

    /// <summary>Whether it says anything in a language: a text, or a form.</summary>
    public bool Has(string language) =>
        Plural is null ? Texts.ContainsKey(language) : Forms.TryGetValue(language, out SortedDictionary<PluralCategory, string>? forms) && forms.Count > 0;
}

/// <summary>
/// A string table: a <c>.strings</c> file of a game's assets, its entries' strings in every language
/// the game has, each entry with an identity it keeps. A built game carries each language's strings
/// apart; see <see cref="Pack"/>.
/// </summary>
/// <remarks>
/// <para>
/// The file is JSON: <c>abyssStrings</c>, its version; <c>nextId</c>, the identity the next entry
/// made is given, so none is given twice; and <c>entries</c>, each by its name, with its <c>id</c>,
/// its <c>text</c> in each language by its code, and for a string with a count, <c>plural</c>, the
/// argument its forms are picked by, each language's text then being its forms by name:
/// </para>
/// <code>
/// "Coins": { "id": 4, "plural": "count", "text": { "en": { "one": "{count} coin", "other": "{count} coins" } } }
/// </code>
/// </remarks>
public sealed class StringTable
{
    /// <summary>A string table's file extension.</summary>
    public const string Extension = ".strings";

    /// <summary>The version of the file this build writes and reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The argument an entry's plural forms are picked by where it names none.</summary>
    public const string Count = "count";

    /// <summary>The identity the next entry made is given.</summary>
    public uint NextId { get; private set; } = 1;

    /// <summary>Its entries, in the order the table lists them.</summary>
    public List<StringEntry> Entries { get; } = [];

    /// <summary>Whether a path is a string table's.</summary>
    public static bool Is(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>A new table's text: no entries.</summary>
    public static string New() => new StringTable().ToJson();

    /// <summary>
    /// Whether a name is an entry's: a letter or <c>_</c>, then letters, digits and <c>_</c>, so code
    /// can name it as it is.
    /// </summary>
    public static bool IsKey(string key) => StringCodeNames.IsKey(key);

    /// <summary>
    /// The class each table's keys are in, by its path under the assets, as the build names them: its
    /// file's name as a word, <c>main menu</c> as <c>MainMenu</c>, a number after it where two tables
    /// have one name.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ClassNames(IEnumerable<string> paths) => StringCodeNames.Tables(paths);

    /// <summary>How code names an entry of a table's class: <c>Strings.Menu.Play</c>.</summary>
    public static string CodeOf(string tableClass, string key) => StringCodeNames.Code(tableClass, key);

    /// <summary>The entry of a name, or null.</summary>
    public StringEntry? Find(string key) => Entries.Find(entry => string.Equals(entry.Key, key, StringComparison.Ordinal));

    /// <summary>The entry of an identity, or null.</summary>
    public StringEntry? FindId(uint id) => Entries.Find(entry => entry.Id == id);

    /// <summary>Makes an entry of a name at the table's end, given the next identity.</summary>
    /// <exception cref="ArgumentException">The name is no entry's, or another entry has it.</exception>
    public StringEntry Add(string key)
    {
        if (!IsKey(key))
        {
            throw new ArgumentException($"\"{key}\" is no entry's name: a letter or _, then letters, digits and _.", nameof(key));
        }

        if (Find(key) is not null)
        {
            throw new ArgumentException($"The table has an entry {key} already.", nameof(key));
        }

        var entry = new StringEntry(key, NextId++);
        Entries.Add(entry);
        return entry;
    }

    /// <summary>A table from its file's text.</summary>
    /// <exception cref="FormatException">It is not a string table this build reads, saying why.</exception>
    public static StringTable Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            int number = JsonFiles.VersionOf(root, "abyssStrings", "a string table", CurrentVersion);

            var table = new StringTable();
            uint highest = 0;
            if (root.TryGetProperty("entries", out JsonElement entries))
            {
                foreach (JsonProperty named in entries.EnumerateObject())
                {
                    table.Entries.Add(Entry(named, table));
                    highest = Math.Max(highest, table.Entries[^1].Id);
                }
            }

            uint next = root.TryGetProperty("nextId", out JsonElement written) ? written.GetUInt32() : 1;
            table.NextId = Math.Max(next, highest + 1);
            return table;
        }
        catch (Exception refused) when (refused is JsonException or InvalidOperationException or FormatException or ArgumentException)
        {
            throw new FormatException($"it is not a string table: {refused.Message}", refused);
        }
    }

    private static StringEntry Entry(JsonProperty named, StringTable table)
    {
        string key = named.Name;
        if (!IsKey(key))
        {
            throw new FormatException($"\"{key}\" is no entry's name");
        }

        if (table.Find(key) is not null)
        {
            throw new FormatException($"it has {key} twice");
        }

        JsonElement value = named.Value;
        if (!value.TryGetProperty("id", out JsonElement id) || !id.TryGetUInt32(out uint number) || number == 0)
        {
            throw new FormatException($"{key} has no identity (\"id\"), a whole number from 1");
        }

        if (table.FindId(number) is { } other)
        {
            throw new FormatException($"{key} and {other.Key} have the one identity {number}");
        }

        var entry = new StringEntry(key, number);
        if (value.TryGetProperty("plural", out JsonElement plural))
        {
            entry.Plural = plural.GetString() is { Length: > 0 } by ? by : Count;
        }

        if (value.TryGetProperty("note", out JsonElement note))
        {
            entry.Note = note.ValueKind == JsonValueKind.String && note.GetString() is { Length: > 0 } told
                ? told
                : throw new FormatException($"{key}'s note is not words");
        }

        if (!value.TryGetProperty("text", out JsonElement texts))
        {
            return entry;
        }

        foreach (JsonProperty language in texts.EnumerateObject())
        {
            if (language.Value.ValueKind == JsonValueKind.String)
            {
                string text = language.Value.GetString()!;
                if (entry.Plural is null)
                {
                    entry.Texts[language.Name] = text;
                }
                else
                {
                    entry.Forms[language.Name] = new() { [PluralCategory.Other] = text };
                }

                continue;
            }

            entry.Plural ??= Count;
            var forms = new SortedDictionary<PluralCategory, string>();
            foreach (JsonProperty form in language.Value.EnumerateObject())
            {
                PluralCategory category = Enum.TryParse(form.Name, ignoreCase: true, out PluralCategory parsed)
                    && string.Equals(parsed.ToString().ToLowerInvariant(), form.Name, StringComparison.Ordinal)
                    ? parsed
                    : throw new FormatException($"{key} has a form \"{form.Name}\" in {language.Name}, which is no plural category");
                forms[category] = form.Value.GetString() ?? string.Empty;
            }

            entry.Forms[language.Name] = forms;
        }

        // Plain texts read before the entry was known to have forms are its Other forms.
        if (entry.Plural is not null)
        {
            foreach ((string language, string text) in entry.Texts)
            {
                entry.Forms.TryAdd(language, new() { [PluralCategory.Other] = text });
            }

            entry.Texts.Clear();
        }

        return entry;
    }

    /// <summary>The table as its file holds it: its entries in order, each language's text by its code in code order.</summary>
    public string ToJson()
    {
        return JsonFiles.FileText(writer =>
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssStrings", CurrentVersion);
            writer.WriteNumber("nextId", NextId);
            writer.WriteStartObject("entries");
            foreach (StringEntry entry in Entries)
            {
                writer.WriteStartObject(entry.Key);
                writer.WriteNumber("id", entry.Id);
                if (entry.Plural is not null)
                {
                    writer.WriteString("plural", entry.Plural);
                }

                if (entry.Note is { Length: > 0 } note)
                {
                    writer.WriteString("note", note);
                }

                writer.WriteStartObject("text");
                if (entry.Plural is null)
                {
                    foreach ((string language, string text) in entry.Texts.OrderBy(text => text.Key, StringComparer.Ordinal))
                    {
                        writer.WriteString(language, text);
                    }
                }
                else
                {
                    foreach ((string language, SortedDictionary<PluralCategory, string> forms) in entry.Forms.OrderBy(forms => forms.Key, StringComparer.Ordinal))
                    {
                        writer.WriteStartObject(language);
                        foreach ((PluralCategory category, string text) in forms)
                        {
                            writer.WriteString(category.ToString().ToLowerInvariant(), text);
                        }

                        writer.WriteEndObject();
                    }
                }

                writer.WriteEndObject();
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }, JsonFiles.Options);
    }

    /// <summary>
    /// One language's strings of every table given, in the form the engine reads them: what a
    /// language's strings are handed to the engine as, and what a built game carries of each language.
    /// </summary>
    public static byte[] Pack(string language, IEnumerable<(AssetGuid Table, StringTable Strings)> tables)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(tables);

        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer, Encoding.UTF8, leaveOpen: true);
        byte[] identity = new byte[16];
        void Number(uint value) => writer.Write(value);

        void Text(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            Number((uint)bytes.Length);
            writer.Write(bytes);
        }

        Number(0);
        uint count = 0;
        foreach ((AssetGuid table, StringTable strings) in tables)
        {
            table.Value.TryWriteBytes(identity);
            foreach (StringEntry entry in strings.Entries)
            {
                if (!entry.Has(language))
                {
                    continue;
                }

                writer.Write(identity);
                Number(entry.Id);
                if (entry.Plural is null)
                {
                    writer.Write((byte)0);
                    Text(entry.Texts[language]);
                }
                else
                {
                    writer.Write((byte)1);
                    Text(entry.Plural);
                    SortedDictionary<PluralCategory, string> forms = entry.Forms[language];
                    foreach (PluralCategory category in Enum.GetValues<PluralCategory>())
                    {
                        if (forms.TryGetValue(category, out string? form))
                        {
                            Text(form);
                        }
                        else
                        {
                            Number(uint.MaxValue);
                        }
                    }
                }

                count++;
            }
        }

        writer.Flush();
        byte[] packed = buffer.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(packed, count);
        return packed;
    }

    /// <summary>
    /// One language's strings packed apart - the main pack's and an add-on's - as one: their entries
    /// together, as <see cref="Pack"/> would have packed their tables together.
    /// </summary>
    /// <exception cref="FormatException">One is too short to be packed strings.</exception>
    internal static byte[] Join(IReadOnlyList<byte[]> packed)
    {
        ArgumentNullException.ThrowIfNull(packed);
        if (packed.Count == 1)
        {
            return packed[0];
        }

        uint count = 0;
        int length = 4;
        foreach (byte[] each in packed)
        {
            if (each.Length < 4)
            {
                throw new FormatException("packed strings are shorter than their count");
            }

            count += BinaryPrimitives.ReadUInt32LittleEndian(each);
            length += each.Length - 4;
        }

        byte[] joined = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(joined, count);
        int at = 4;
        foreach (byte[] each in packed)
        {
            each.AsSpan(4).CopyTo(joined.AsSpan(at));
            at += each.Length - 4;
        }

        return joined;
    }
}
