using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>The forms a string can have for a number, as Unicode CLDR names them; <see cref="Other"/> is every language's.</summary>
public enum PluralCategory
{
    /// <summary>Arabic's and Welsh's form for none, Latvian's for 0, 10 and 11 to 19.</summary>
    Zero,

    /// <summary>The form for one, and in some languages for what ends in one: Russian 21.</summary>
    One,

    /// <summary>A form for two, as Arabic, Hebrew and Welsh have.</summary>
    Two,

    /// <summary>A form for a few, as Russian's 2 to 4, Polish's and Czech's.</summary>
    Few,

    /// <summary>A form for many, as Russian's 5 to 20 and Arabic's 11 to 99.</summary>
    Many,

    /// <summary>Every language's form for what no other matched; Japanese's only one.</summary>
    Other,
}

/// <summary>
/// A language a game can be shown in: its code as BCP 47 writes it (<c>ru</c>, <c>pt-BR</c>,
/// <c>zh-Hans</c>), its name in English, and its name in itself, which a language menu shows.
/// </summary>
/// <param name="Code">Its code, as BCP 47 writes it.</param>
/// <param name="EnglishName">Its name in English.</param>
/// <param name="NativeName">Its name in itself: Русский, Español (España).</param>
public readonly record struct Language(string Code, string EnglishName, string NativeName)
{
    private static Language[]? s_known;

    /// <summary>Every language the engine knows by name, by its English name. A game can have others, known by their codes.</summary>
    public static IReadOnlyList<Language> Known => s_known ??= ReadKnown();

    /// <summary>The language of a code: the engine's names for it where it knows them, its code for both otherwise.</summary>
    /// <exception cref="ArgumentException">It is no language's code.</exception>
    public static Language Of(string code)
    {
        string written = Canonical(code) ?? throw new ArgumentException($"\"{code}\" is no language's code.", nameof(code));
        foreach (Language known in Known)
        {
            if (string.Equals(known.Code, written, StringComparison.Ordinal))
            {
                return known;
            }
        }

        return new Language(written, written, written);
    }

    /// <summary>
    /// A code as BCP 47 writes it, whichever way it came: <c>pt_br</c> and <c>PT-BR</c> are
    /// <c>pt-BR</c>, <c>zh-hans</c> is <c>zh-Hans</c>; null for what no code is.
    /// </summary>
    public static unsafe string? Canonical(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (code.Contains('\0', StringComparison.Ordinal))
        {
            return null;
        }

        // A code is short: what is longer is none, and its room is never too small for one.
        Span<byte> room = stackalloc byte[64];
        uint needed;
        uint valid;
        fixed (byte* buffer = room)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_localization_canonical(code, buffer, (uint)room.Length, &needed, &valid),
                nameof(AbyssFfi.abyss_localization_canonical));
        }

        return valid != 0 && needed <= room.Length ? Encoding.UTF8.GetString(room[..(int)(needed - 1)]) : null;
    }

    /// <summary>Whether the language is written right to left: Arabic, Hebrew, Persian, Urdu. A game shown in one mirrors its UI documents.</summary>
    public unsafe bool RightToLeft
    {
        get
        {
            uint rightToLeft;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_localization_right_to_left(Code ?? string.Empty, &rightToLeft), nameof(AbyssFfi.abyss_localization_right_to_left));
            return rightToLeft != 0;
        }
    }

    /// <summary>The plural categories the language has, <see cref="PluralCategory.Other"/> last: the forms a string with a count is written in for it.</summary>
    public unsafe IReadOnlyList<PluralCategory> Plurals
    {
        get
        {
            uint bits;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_localization_categories(Code, &bits), nameof(AbyssFfi.abyss_localization_categories));
            uint has = bits;
            return Enum.GetValues<PluralCategory>().Where(category => (has & (1u << (int)category)) != 0).ToArray();
        }
    }

    /// <summary>The plural category a number takes in the language, as it is written (<c>1</c>, <c>1.0</c>, <c>21</c>); <see cref="PluralCategory.Other"/> for what is no number.</summary>
    public unsafe PluralCategory PluralOf(string number)
    {
        ArgumentNullException.ThrowIfNull(number);
        uint category;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_localization_select(Code, number, &category), nameof(AbyssFfi.abyss_localization_select));
        return (PluralCategory)category;
    }

    /// <summary>Its code.</summary>
    public override string ToString() => Code;

    private static unsafe Language[] ReadKnown()
    {
        string listed = NativeText.Read((byte* buffer, uint capacity, uint* needed) =>
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_localization_known(buffer, capacity, needed), nameof(AbyssFfi.abyss_localization_known)));
        return listed
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('\t'))
            .Select(parts => new Language(parts[0], parts[1], parts[2]))
            .ToArray();
    }
}

/// <summary>Text the engine hands out in its two-call shape: asked for with room for it, and asked again with more where it needs more.</summary>
internal static unsafe class NativeText
{
    /// <summary>What is read into a buffer, given its room and where to say how much it needs.</summary>
    internal delegate void Reader(byte* buffer, uint capacity, uint* needed);

    /// <summary>The text <paramref name="read"/> writes, null-terminated UTF-8.</summary>
    internal static string Read(Reader read)
    {
        Span<byte> first = stackalloc byte[256];
        uint needed;
        fixed (byte* buffer = first)
        {
            read(buffer, (uint)first.Length, &needed);
            if (needed <= first.Length)
            {
                return Encoding.UTF8.GetString(first[..(int)Math.Max(0, needed - 1)]);
            }
        }

        byte[] larger = new byte[needed];
        fixed (byte* buffer = larger)
        {
            read(buffer, needed, &needed);
        }

        return Encoding.UTF8.GetString(larger, 0, (int)Math.Max(0, needed - 1));
    }
}
