using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A game's languages and strings, and the player's language: <c>world.Localization</c>. A game asks
/// for a string by its key (<c>Strings.Menu.Play</c>), which the build writes for each entry of each
/// string table, and gets it in the player's language.
/// </summary>
/// <remarks>
/// <para>
/// The strings are kept by the engine, in Rust, so a string is the same text however it is
/// requested. One missing from the player's language is looked up in the shorter code's language
/// (<c>pt-BR</c> to <c>pt</c>) if the game has it, then in the default; if none has it, its name shows
/// (<c>Menu.Play</c>), so a gap is visible rather than hidden.
/// </para>
/// <para>
/// A game starts in the language the player last chose, else the system's language if the game has
/// it or a variant of it, else its default, as its Localization settings say. Setting
/// <see cref="Language"/> remembers the player's choice for next time.
/// </para>
/// <para>
/// A built game's strings are in its packs. The main pack holds every language's strings of the
/// tables that ship; a string table in an add-on Addressables group is built into one pack per
/// language (<c>dialogs-ru.abypack</c>), each its own add-on (<see cref="AddOnsFor"/>). Its strings
/// appear when the add-on is attached and disappear when detached, raising <see cref="Changed"/> when
/// the current language shows them; until then the language shows its fallback, or the strings'
/// names, as the settings say.
/// </para>
/// <para>
/// Safe from parallel systems (<c>context.Localization</c>): it holds a lock around its engine calls
/// and what it caches.
/// </para>
/// </remarks>
public sealed unsafe class Localization
{
    /// <summary>The engine's own file of each player's language; no class of a game's may be called it.</summary>
    public const string ChoiceName = "language";

    private const string Source = "localization";

    private const string ChoiceFile = ChoiceName + ".json";

    /// <summary>What a language's strings are called in a pack: <c>strings/ru</c>.</summary>
    public static string PackedName(string language) => "strings/" + language;

    private readonly World _world;
    private LocalizationSettings _settings = new();
    private Language[] _languages = [];
    private Language _language;
    private Language _default;
    private bool _pseudoRightToLeft;
    private IReadOnlyList<(AssetGuid Table, StringTable Strings)>? _tables;
    private readonly Lock _lock = new();

    /// <summary>
    /// What the engine wrote lately, by the bytes of what it was asked (<see cref="Kept"/>), so that asking
    /// again for one unchanged - every frame, as a game's code asks - makes nothing. Inside the lock.
    /// </summary>
    private readonly Dictionary<byte[], string> _written = new(AskedBytes.Comparer);

    /// <summary><see cref="_written"/>, looked up by a span, which is copied only where it is kept.</summary>
    private readonly Dictionary<byte[], string>.AlternateLookup<ReadOnlySpan<byte>> _writtenBy;

    /// <summary>The localization's version what is in <see cref="_written"/> was written in.</summary>
    private ulong _writtenIn;

    /// <summary>How many writings are kept before they are let go of and begun again.</summary>
    private const int WrittenKept = 4096;

    /// <summary>What a <see cref="Format(StringKey, ReadOnlySpan{LocalizedArgument})"/> asked begins with: its tag, its table and its entry.</summary>
    private const int FormatAhead = 21;

    /// <summary>What begins the bytes of a format asked.</summary>
    private const byte FormatAsked = 1;

    /// <summary>What begins the bytes of a value asked written (<see cref="Written"/>).</summary>
    private const byte ValueAsked = 2;

    internal Localization(World world)
    {
        _world = world;
        _writtenBy = _written.GetAlternateLookup<ReadOnlySpan<byte>>();
    }

    /// <summary>Whether the game is localized, with a language to be shown in.</summary>
    public bool Enabled => _languages.Length > 0;

    /// <summary>The game's languages, in the order a language menu lists them; none where it is not localized.</summary>
    public IReadOnlyList<Language> Languages => _languages;

    /// <summary>The language the game is written in, which every other falls back to.</summary>
    /// <exception cref="InvalidOperationException">The game is not localized.</exception>
    public Language Default
    {
        get
        {
            lock (_lock)
            {
                return Enabled ? _default : throw NotLocalized();
            }
        }
    }

    /// <summary>
    /// The language the player uses. Setting it to one of <see cref="Languages"/> shows every string
    /// in it from then on, keeps the choice for the next time the game starts, and raises
    /// <see cref="Changed"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The game is not localized.</exception>
    /// <exception cref="ArgumentException">Set to a language that is not one of the game's.</exception>
    public Language Language
    {
        get
        {
            lock (_lock)
            {
                return Enabled ? _language : throw NotLocalized();
            }
        }

        set
        {
            if (!Enabled)
            {
                throw NotLocalized();
            }

            Language found = Array.Find(_languages, language => string.Equals(language.Code, value.Code, StringComparison.Ordinal));
            if (found.Code is null)
            {
                throw new ArgumentException($"The game has no language {value.Code}.", nameof(value));
            }

            Use(found);
            Remember(found);
        }
    }

    /// <summary>
    /// Shows every string in a language of the game's from now on, as <see cref="Language"/> does,
    /// but keeps no choice of the player's: what the editor shows a language in, and a test.
    /// </summary>
    /// <exception cref="InvalidOperationException">The game is not localized.</exception>
    /// <exception cref="ArgumentException">A language that is not one of the game's.</exception>
    public void Preview(Language language)
    {
        if (!Enabled)
        {
            throw NotLocalized();
        }

        Language found = Array.Find(_languages, known => string.Equals(known.Code, language.Code, StringComparison.Ordinal));
        if (found.Code is null)
        {
            throw new ArgumentException($"The game has no language {language.Code}.", nameof(language));
        }

        Use(found);
    }

    /// <summary>
    /// Raised as what the strings say changes, with the language in use: as it changes, and as
    /// strings it is shown in arrive or go - an add-on of them attached or detached, a table edited
    /// as the editor plays the game. On the engine thread, or on a system's where a system set
    /// <see cref="Language"/>.
    /// </summary>
    public event Action<Language>? Changed;

    /// <summary>
    /// The add-ons holding a language's strings that the game's list names but are not attached: what
    /// to download to show the language completely, sized by <see cref="PackAccess.SizeToDownload"/>.
    /// For a group that also has its own pack, its strings are listed once that pack is attached, since
    /// they download with it. Empty when everything is there.
    /// </summary>
    /// <example>
    /// <code>
    /// IReadOnlyList&lt;AddOn&gt; needed = flow.Localization.AddOnsFor(russian);
    /// long size = flow.Packs.SizeToDownload(needed);      // "Download 5 MB?"
    /// foreach (AddOn addOn in needed)
    /// {
    ///     await flow.Packs.Download(addOn);
    /// }
    /// </code>
    /// </example>
    public IReadOnlyList<AddOn> AddOnsFor(Language language)
    {
        IReadOnlyList<AddOn> listed = _world.AddOns.AddOns;
        return [.. listed.Where(addOn =>
            string.Equals(addOn.Language, language.Code, StringComparison.OrdinalIgnoreCase)
            && !_world.IsCurrent(addOn)
            && (listed.FirstOrDefault(pack => pack.Language is null && pack.Name == addOn.Group) is not { } group || _world.IsAttached(group)))];
    }

    /// <summary>The add-on holding a group add-on's strings in the language in use; null where it has none, or the game is not localized.</summary>
    internal AddOn? StringsOf(AddOn addOn)
    {
        if (addOn.Language is not null || !Enabled)
        {
            return null;
        }

        string language = Language.Code;
        return _world.AddOns.AddOns.FirstOrDefault(each => each.Group == addOn.Name && string.Equals(each.Language, language, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A string in the player's language, its arguments' places left as written; its name where no language it is looked for in has it.</summary>
    public string Text(StringKey key) => Format(key, []);

    /// <summary>
    /// A string in the player's language filled in with its arguments, as the build writes it with
    /// them: <c>world.Localization.Text(Strings.Hud.Coins(coins))</c>. Asked every frame, it makes
    /// nothing while what it writes stays the same; see <see cref="Format(StringKey, ReadOnlySpan{LocalizedArgument})"/>.
    /// </summary>
    public string Text(in LocalizedText text) => Format(text.Key, text.Arguments);

    /// <summary>The string a component names in the player's language, its arguments' places left as written; empty for none, or where no language it is looked for in has it.</summary>
    public string Text(LocalizedString text) => text.IsNone ? string.Empty : Text(new StringKey(text.Table, text.Entry, string.Empty));

    /// <summary>The string a component names in the player's language, filled in with its arguments; see <see cref="Format(StringKey, ReadOnlySpan{LocalizedArgument})"/>. Empty for none.</summary>
    public string Format(LocalizedString text, params ReadOnlySpan<LocalizedArgument> arguments) =>
        text.IsNone ? string.Empty : Format(new StringKey(text.Table, text.Entry, string.Empty), arguments);

    /// <summary>
    /// A string in the player's language filled in with its arguments: <c>{count}</c> in it gives way
    /// to the argument named <c>count</c>, and a string with plural forms is given the form the
    /// language takes for the number its argument holds. Its name where no language it is looked for
    /// in has it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Asked every frame, it makes nothing while what it writes stays the same: the string written last
    /// for the same key and arguments is given again, until the language, the strings or how numbers are
    /// written change. So a game's code fills a label in every frame with nothing kept of its own.
    /// </para>
    /// <para>
    /// The build writes each string with arguments as a method taking them by name, shown with
    /// <see cref="Text(in LocalizedText)"/>: <c>Text(Strings.Hud.Coins(coins))</c>. Format is for a
    /// string the game picks as it runs, such as one a component names, its arguments named here.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// Caption.Text = world.Localization.Format(sign.Caption, ("count", coins));   // picked in the Inspector
    /// </code>
    /// </example>
    public string Format(StringKey key, params ReadOnlySpan<LocalizedArgument> arguments)
    {
        if (!Enabled)
        {
            return key.Name ?? string.Empty;
        }

        _world.ThrowIfDisposed();
        using var packed = new PackedArguments(arguments, stackalloc byte[PackedArguments.Room], FormatAhead);
        Span<byte> asked = packed.Whole;
        asked[0] = FormatAsked;
        key.Table.Value.TryWriteBytes(asked[1..17]);
        BinaryPrimitives.WriteUInt32LittleEndian(asked[17..FormatAhead], key.Entry);
        lock (_lock)
        {
            if (Kept(asked) is { } kept)
            {
                return kept;
            }

            if (Formatted(asked[1..17], key.Entry, packed.Bytes) is not { } text)
            {
                return key.Name ?? string.Empty;
            }

            Keep(asked, text);
            return text;
        }
    }

    /// <summary>
    /// What the engine wrote when asked <paramref name="asked"/>, where it still says what it would now: none
    /// kept from before the localization's version moved, the language, the strings or how numbers are
    /// written having changed since. Inside the lock.
    /// </summary>
    private string? Kept(ReadOnlySpan<byte> asked)
    {
        ulong version;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_localization_version(_world.CheckedHandle, &version));
        if (version != _writtenIn)
        {
            _written.Clear();
            _writtenIn = version;
            return null;
        }

        return _writtenBy.TryGetValue(asked, out string? text) ? text : null;
    }

    /// <summary>Keeps what the engine wrote when asked <paramref name="asked"/>. Inside the lock.</summary>
    private void Keep(ReadOnlySpan<byte> asked, string text)
    {
        if (_written.Count >= WrittenKept)
        {
            _written.Clear();
        }

        _writtenBy[asked] = text;
    }

    /// <summary>A string filled in with arguments packed as the engine reads them; null where no language it is looked for in has it.</summary>
    private string? Formatted(ReadOnlySpan<byte> table, uint entry, ReadOnlySpan<byte> packed)
    {
        byte[]? rented = null;
        try
        {
            Span<byte> room = stackalloc byte[512];
            uint written;
            uint found;
            fixed (byte* identity = table)
            fixed (byte* given = packed)
            fixed (byte* buffer = room)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_localization_format(_world.CheckedHandle, identity, entry, given, (ulong)packed.Length, buffer, (uint)room.Length, &written, &found));
            }

            if (found == 0)
            {
                return null;
            }

            if (written <= room.Length)
            {
                return Encoding.UTF8.GetString(room[..(int)written]);
            }

            rented = ArrayPool<byte>.Shared.Rent((int)written);
            fixed (byte* identity = table)
            fixed (byte* given = packed)
            fixed (byte* buffer = rented)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_localization_format(_world.CheckedHandle, identity, entry, given, (ulong)packed.Length, buffer, (uint)rented.Length, &written, &found));
            }

            return Encoding.UTF8.GetString(rented, 0, (int)written);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>
    /// Uses a game's Localization settings: its languages, its default and what a missing string shows,
    /// keeping the language in use where the game still has it. Not localized, the game has no
    /// languages and every string shows its name.
    /// </summary>
    /// <exception cref="ArgumentException">The settings name languages no game can have (<see cref="LocalizationSettings.WhyNot"/>).</exception>
    public void Use(LocalizationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.WhyNot() is { } why)
        {
            throw new ArgumentException($"The localization settings cannot be used: {why}.", nameof(settings));
        }

        _world.ThrowIfDisposed();
        Language was;
        Language now;
        lock (_lock)
        {
            _settings = settings.Copy();
            List<string> codes = settings.Localized ? settings.Languages : [];
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_localization_configure(_world.CheckedHandle, string.Join('\n', codes), settings.Localized ? settings.Default : string.Empty, settings.Missing == MissingStrings.FallBack ? 1u : 0u));
            _languages = codes.Select(Core.Language.Of).ToArray();
            _default = settings.Localized ? Core.Language.Of(settings.Default) : default;
            was = _language;
            _language = now = Enabled ? Core.Language.Of(Current()) : default;
            _written.Clear();
            Tell();
        }

        // Outside the lock, so what is told can ask for strings from any thread.
        _world.Relocalize();
        if (was != now && Enabled)
        {
            Changed?.Invoke(now);
        }
    }

    /// <summary>
    /// Puts one language's strings in, packed as <see cref="StringTable.Pack"/> packs them, in place of
    /// what it had; raises <see cref="Changed"/> where the language in use shows them.
    /// </summary>
    /// <exception cref="AbyssException">The game has no such language, or the bytes are not strings.</exception>
    public void UseStrings(string language, ReadOnlySpan<byte> packed)
    {
        ArgumentNullException.ThrowIfNull(language);
        _world.ThrowIfDisposed();
        if (Put(language, packed))
        {
            Changed?.Invoke(Language);
        }
    }

    /// <summary>
    /// Puts every language's strings in from string tables, each with its asset identity: what the
    /// editor does as a game plays. As the editor plays the game as a new player, a table's strings
    /// in a language whose add-on is not attached are left out until it is.
    /// </summary>
    /// <exception cref="AbyssException">As <see cref="UseStrings"/>.</exception>
    public void UseTables(IReadOnlyList<(AssetGuid Table, StringTable Strings)> tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        _world.ThrowIfDisposed();
        _tables = tables;
        bool shown = false;
        foreach (Language language in _languages)
        {
            shown |= Put(language.Code, StringTable.Pack(language.Code, tables.Where(table => !_world.HidesStrings(table.Table, language.Code))));
        }

        if (shown)
        {
            Changed?.Invoke(Language);
        }
    }

    /// <summary>Puts the tables last given in again: what the editor's add-ons, attached or not, change.</summary>
    internal void Retable()
    {
        if (_tables is { } tables && Enabled)
        {
            UseTables(tables);
        }
    }

    /// <summary>
    /// Puts in, of <paramref name="languages"/> - every language where none are given - the strings
    /// the packs mounted hold, the main pack's and each add-on's together: what a built game does as
    /// it starts, and as a pack of strings is attached or detached.
    /// </summary>
    internal void Restring(IEnumerable<string>? languages = null)
    {
        if (!Enabled)
        {
            return;
        }

        bool shown = false;
        foreach (Language language in _languages.Where(language => languages is null || languages.Contains(language.Code, StringComparer.OrdinalIgnoreCase)))
        {
            string name = PackedName(language.Code);
            List<byte[]> packed = [.. _world.Packs.Where(pack => pack.Find(name).Kind == PackEntryKind.Strings).Select(pack => pack.Read(name)).OfType<byte[]>()];
            try
            {
                shown |= Put(language.Code, packed.Count == 0 ? new byte[4] : StringTable.Join(packed));
            }
            catch (FormatException refused)
            {
                Log.Write(LogSeverity.Warning, Source, $"the {language.EnglishName} strings could not be read from the game's packs: {refused.Message}");
            }
        }

        if (shown)
        {
            Changed?.Invoke(Language);
        }
    }

    /// <summary>The languages a pack holds strings of, of the game's: what its mounting or its unmounting changes.</summary>
    internal string[] Strung(Pack pack) =>
        [.. _languages.Select(language => language.Code).Where(code => pack.Find(PackedName(code)).Kind == PackEntryKind.Strings)];

    /// <summary>Puts a language's strings in, and says whether the language in use shows them: itself, the shorter code's, or the default's.</summary>
    private bool Put(string language, ReadOnlySpan<byte> packed)
    {
        lock (_lock)
        {
            fixed (byte* bytes = packed)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_localization_set_strings(_world.CheckedHandle, language, bytes, (ulong)packed.Length));
            }

            _written.Clear();
            string? shown = _language.Code;
            return Enabled && shown is not null
                && (string.Equals(language, shown, StringComparison.OrdinalIgnoreCase)
                    || shown.StartsWith(language + "-", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(language, _default.Code, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// Picks the language the game starts in, as its settings say: the player's last choice, else the
    /// system's language or one of the same language the game has, else the default. What a game does
    /// as it starts, once the player's folder is known.
    /// </summary>
    public void Start()
    {
        if (!Enabled)
        {
            return;
        }

        string? chosen = _settings.SavedChoiceFirst ? Matching(Remembered()) : null;
        chosen ??= _settings.SystemLanguage ? Matching(System()) : null;
        Use(Core.Language.Of(chosen ?? _default.Code));
    }

    /// <summary>
    /// Shows the game in the language a store says the player plays it in, such as the one picked in
    /// Steam for the game, or one of the same language the game has: what a store's package does as the
    /// game starts. The player's own choice in the game comes first where the settings keep it, and a
    /// store's language is never kept as the player's choice, so a change in the store reaches the game.
    /// Nothing where the game is not localized or has no such language.
    /// </summary>
    /// <param name="language">The store's language, as BCP 47 writes it: <c>pt-BR</c>.</param>
    public void StartIn(string language)
    {
        ArgumentNullException.ThrowIfNull(language);
        if (!Enabled || (_settings.SavedChoiceFirst && Matching(Remembered()) is not null))
        {
            return;
        }

        if (Matching(language) is { } found)
        {
            Use(Core.Language.Of(found));
        }
    }

    /// <summary>The language the system is set to, as BCP 47 writes it; null where it does not say.</summary>
    public static string? System()
    {
        string system = NativeText.Read((byte* buffer, uint capacity, uint* needed) =>
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_localization_system(buffer, capacity, needed)));
        return system.Length == 0 ? null : system;
    }

    /// <summary>
    /// Whether the game is shown right to left: its language in use is written so - Arabic, Hebrew,
    /// Persian, Urdu - or <see cref="PseudoRightToLeft"/> is on. Every UI document is mirrored while
    /// it is, its top given the class <c>rtl</c>.
    /// </summary>
    public bool RightToLeft
    {
        get
        {
            lock (_lock)
            {
                return _pseudoRightToLeft || (Enabled && _language.RightToLeft);
            }
        }
    }

    /// <summary>
    /// Shows the game right to left whatever its language, its UI documents mirrored, as the editor's
    /// Pseudo RTL does to try a layout before there is a translation; off as a game starts.
    /// </summary>
    public bool PseudoRightToLeft
    {
        get
        {
            lock (_lock)
            {
                return _pseudoRightToLeft;
            }
        }

        set
        {
            _world.ThrowIfDisposed();
            lock (_lock)
            {
                _pseudoRightToLeft = value;
                _written.Clear();
                Tell();
            }
        }
    }

    /// <summary>A number as the language in use writes it, in the game's digits: grouped, as many places as it has, or as <paramref name="style"/> says - <c>0.00</c>, <c>percent</c>, <c>compact</c>.</summary>
    /// <exception cref="ArgumentException">A style a number has not.</exception>
    public string FormatNumber(double value, string? style = null) =>
        Written(value, style ?? string.Empty);

    /// <summary>A number as the language in use writes it; see <see cref="FormatNumber(double, string?)"/>.</summary>
    /// <exception cref="ArgumentException">A style a number has not.</exception>
    public string FormatNumber(long value, string? style = null) =>
        Written(value, style ?? string.Empty);

    /// <summary>A number as the language in use writes it, its places as it has them; see <see cref="FormatNumber(double, string?)"/>.</summary>
    /// <exception cref="ArgumentException">A style a number has not.</exception>
    public string FormatNumber(decimal value, string? style = null) =>
        Written(value, style ?? string.Empty);

    /// <summary>A date as the language in use writes it, in the player's time, at <paramref name="length"/>: <c>12/31/26</c>, <c>Dec 31, 2026</c>, <c>December 31, 2026</c>, <c>Thursday, December 31, 2026</c>.</summary>
    public string FormatDate(DateTime value, DateLength length = DateLength.Medium) =>
        Written(value, length switch
        {
            DateLength.Short => "date short",
            DateLength.Long => "date long",
            DateLength.Full => "date full",
            _ => "date medium",
        });

    /// <summary>A time of day as the language in use writes it, in the player's time: <c>3:45 PM</c>, <c>15:45</c>, with its seconds where <paramref name="seconds"/>.</summary>
    public string FormatTime(DateTime value, bool seconds = false) =>
        Written(value, seconds ? "time medium" : "time short");

    /// <summary>A length of time as the language in use writes it: its two largest units, <c>2 hr, 5 min</c>, or a timer, <c>2:05:30</c>.</summary>
    public string FormatDuration(TimeSpan value, DurationStyle style = DurationStyle.Units) =>
        Written(value, style == DurationStyle.Timer ? "timer" : "duration");

    /// <summary>
    /// A length of time from now as the language in use writes it, a negative one before now: in the
    /// largest unit it is one or more of, rounded, <c>5 minutes ago</c>, <c>in 3 hours</c>; and where
    /// it is the last, this or the next of its unit, the word the language has for it,
    /// <c>yesterday</c>, <c>now</c>, <c>next month</c>. Written once: it says what it said until it is
    /// written again.
    /// </summary>
    public string FormatRelative(TimeSpan fromNow, RelativeStyle style = RelativeStyle.Long) =>
        Written(fromNow, style == RelativeStyle.Short ? "relative-short" : "relative");

    /// <summary>
    /// A moment as far from now as the language in use writes it, <c>5 minutes ago</c>; see
    /// <see cref="FormatRelative(TimeSpan, RelativeStyle)"/>. A moment in UTC is measured from now in
    /// UTC, any other from the player's.
    /// </summary>
    public string FormatRelative(DateTime moment, RelativeStyle style = RelativeStyle.Long) =>
        FormatRelative(moment - (moment.Kind == DateTimeKind.Utc ? DateTime.UtcNow : DateTime.Now), style);

    /// <summary>
    /// A value as the language in use writes it, by its kind and style: the one written last for the same
    /// kind, style and value given again (<see cref="Kept"/>), so a timer written every frame makes a string
    /// only as it changes.
    /// </summary>
    private string Written(in LocalizedValue value, string style)
    {
        _world.ThrowIfDisposed();
        ArgumentKind kind = value.Kind;

        // What is asked, as the engine reads it: its tag and kind, then its style and its value, each
        // null-terminated.
        int most = 4 + Encoding.UTF8.GetMaxByteCount(style.Length) + LocalizedValue.MostBytes;
        Span<byte> asked = most <= 256 ? stackalloc byte[256] : new byte[most];
        asked[0] = ValueAsked;
        asked[1] = (byte)kind;
        int at = 2 + Encoding.UTF8.GetBytes(style, asked[2..]);
        asked[at++] = 0;
        int valueAt = at;
        at += value.Write(asked[at..]);
        asked[at++] = 0;
        asked = asked[..at];

        lock (_lock)
        {
            if (Kept(asked) is { } kept)
            {
                return kept;
            }

            string written = ValueWritten(kind, asked[2..], asked[valueAt..])
                ?? throw new ArgumentException($"A {kind.ToString().ToLowerInvariant()} has no style \"{style}\".", nameof(style));
            Keep(asked, written);
            return written;
        }
    }

    /// <summary>A value as the engine writes it, its style and itself null-terminated UTF-8; null for a style its kind has not.</summary>
    private string? ValueWritten(ArgumentKind kind, ReadOnlySpan<byte> style, ReadOnlySpan<byte> value)
    {
        Span<byte> room = stackalloc byte[256];
        uint needed;
        uint found;
        fixed (byte* styled = style)
        fixed (byte* given = value)
        {
            fixed (byte* buffer = room)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_localization_value(_world.CheckedHandle, (uint)kind, given, styled, buffer, (uint)room.Length, &needed, &found));
            }

            if (found == 0)
            {
                return null;
            }

            if (needed <= room.Length)
            {
                return Encoding.UTF8.GetString(room[..((int)needed - 1)]);
            }

            byte[] rented = ArrayPool<byte>.Shared.Rent((int)needed);
            try
            {
                fixed (byte* buffer = rented)
                {
                    AbyssFfi.ThrowIfFailed(
                        AbyssFfi.abyss_localization_value(_world.CheckedHandle, (uint)kind, given, styled, buffer, (uint)rented.Length, &needed, &found));
                }

                return Encoding.UTF8.GetString(rented, 0, (int)needed - 1);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Tells the engine the digits numbers are written in and whether Pseudo RTL is on. Inside the lock.</summary>
    private void Tell()
    {
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_localization_set_options(_world.CheckedHandle, (uint)_settings.Digits, _pseudoRightToLeft ? 1u : 0u));
    }

    /// <summary>Uses a language of the game's from now on.</summary>
    private void Use(Language language)
    {
        lock (_lock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_localization_set_language(_world.CheckedHandle, language.Code));
            _written.Clear();
            if (language == _language)
            {
                return;
            }

            _language = language;
        }

        // Each localized asset in the file of the language, before what is told of it asks.
        _world.Relocalize();
        Changed?.Invoke(language);
    }

    /// <summary>The language the engine uses now, as it says.</summary>
    private string Current()
    {
        // A code is short: what is longer is none, and its room is never too small for one.
        Span<byte> room = stackalloc byte[64];
        uint needed;
        ulong version;
        fixed (byte* buffer = room)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_localization_language(_world.CheckedHandle, buffer, (uint)room.Length, &needed, &version));
        }

        return needed <= room.Length ? Encoding.UTF8.GetString(room[..(int)(needed - 1)]) : string.Empty;
    }

    /// <summary>Keeps the player's choice in their folder, where there is one.</summary>
    private void Remember(Language language)
    {
        if (_world.Preferences.Folder is null)
        {
            return;
        }

        try
        {
            using var buffer = new MemoryStream();
            using (var writer = new Utf8JsonWriter(buffer))
            {
                writer.WriteStartObject();
                writer.WriteString(ChoiceName, language.Code);
                writer.WriteEndObject();
            }

            _world.Preferences.Write(ChoiceFile, buffer.ToArray());
        }
        catch (AbyssException refused)
        {
            Log.Write(LogSeverity.Warning, Source, $"The player's language could not be kept: {refused.Message}");
        }
    }

    /// <summary>The game's language <paramref name="wanted"/> is best shown in: itself, or one of the same language; null where none is.</summary>
    private string? Matching(string? wanted)
    {
        if (string.IsNullOrEmpty(wanted) || wanted.Contains('\0', StringComparison.Ordinal))
        {
            return null;
        }

        int index;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_localization_best_match(wanted, string.Join('\n', _languages.Select(language => language.Code)), &index));
        return index >= 0 ? _languages[index].Code : null;
    }

    /// <summary>The player's last choice, or null where they made none, or it cannot be read.</summary>
    private string? Remembered()
    {
        if (_world.Preferences.Folder is null)
        {
            return null;
        }

        try
        {
            return _world.Preferences.Read(ChoiceFile) is { } bytes
                && JsonDocument.Parse(bytes).RootElement is { ValueKind: JsonValueKind.Object } root
                && root.TryGetProperty(ChoiceName, out JsonElement code)
                ? code.GetString()
                : null;
        }
        catch (Exception refused) when (refused is AbyssException or JsonException or InvalidOperationException)
        {
            Log.Write(LogSeverity.Warning, Source, $"The player's language could not be read: {refused.Message}");
            return null;
        }
    }

    /// <summary>The most bytes <paramref name="arguments"/> take packed as the engine reads them (<see cref="Pack"/>).</summary>
    internal static int PackedLength(ReadOnlySpan<LocalizedArgument> arguments)
    {
        int length = 4;
        foreach (LocalizedArgument argument in arguments)
        {
            length += 9 + Encoding.UTF8.GetByteCount(argument.Name ?? string.Empty) + argument.ValueBytes;
        }

        return length;
    }

    /// <summary>
    /// The arguments as the engine reads them, written into <paramref name="into"/>, as long as
    /// <see cref="PackedLength"/> says: how many, then each one's kind as a byte, its name and its value,
    /// lengths before UTF-8. How many bytes.
    /// </summary>
    internal static int Pack(ReadOnlySpan<LocalizedArgument> arguments, Span<byte> into)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(into, (uint)arguments.Length);
        int at = 4;
        foreach (LocalizedArgument argument in arguments)
        {
            into[at++] = (byte)argument.Kind;
            int named = Encoding.UTF8.GetBytes(argument.Name ?? string.Empty, into[(at + 4)..]);
            BinaryPrimitives.WriteUInt32LittleEndian(into[at..], (uint)named);
            at += 4 + named;

            int given = argument.WriteValue(into[(at + 4)..]);
            BinaryPrimitives.WriteUInt32LittleEndian(into[at..], (uint)given);
            at += 4 + given;
        }

        return at;
    }

    private static InvalidOperationException NotLocalized() =>
        new("The game is not localized: its Localization settings have no languages, or are off.");
}

public sealed partial class World
{
    private Localization? _localization;

    /// <summary>The game's languages and strings, and the language the player uses; see <see cref="Abyss.Core.Localization"/>.</summary>
    public Localization Localization => _localization ??= new Localization(this);
}
