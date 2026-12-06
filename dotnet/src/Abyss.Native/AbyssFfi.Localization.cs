using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

public static unsafe partial class AbyssFfi
{
    /// <summary>Uses a game's languages, a code a line, its default among them, and whether a string missing from the language in use is looked for in those it falls back to; none turns localization off.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_configure(nint world, string languages, string defaultLanguage, uint fallsBack);

    /// <summary>Puts a language's strings in, in the form the engine reads them, in place of what it had.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_set_strings(nint world, string language, byte* bytes, ulong length);

    /// <summary>Uses one of the game's languages.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_set_language(nint world, string code);

    /// <summary>The language in use as null-terminated UTF-8 where <paramref name="capacity"/> holds it, the bytes it needs, and how many times the language or any strings have changed.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_language(nint world, byte* outText, uint capacity, uint* outWritten, ulong* outVersion);

    /// <summary>A string of a table, by its identity's 16 bytes and its entry, filled in with its arguments, as the player is shown it; its UTF-8 where <paramref name="capacity"/> holds it, its length, and whether any language it is looked for in has it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_format(nint world, byte* table, uint entry, byte* arguments, ulong argumentsLength, byte* outText, uint capacity, uint* outWritten, uint* outFound);

    /// <summary>The languages the engine knows by name, a line each, code, English name and own name apart by tabs, as null-terminated UTF-8 where <paramref name="capacity"/> holds it, and the bytes it needs.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_known(byte* outText, uint capacity, uint* outWritten);

    /// <summary>The language the system is set to, as null-terminated UTF-8 where <paramref name="capacity"/> holds it, empty where it does not say, and the bytes it needs.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_system(byte* outText, uint capacity, uint* outWritten);

    /// <summary>Which of the languages, a code a line, a wanted one is best given, by its place in them; -1 for none of the same language.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_best_match(string wanted, string languages, int* outIndex);

    /// <summary>A language's code as BCP 47 writes it, as null-terminated UTF-8 where <paramref name="capacity"/> holds it, the bytes it needs, and whether it is a code at all.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_canonical(string code, byte* outText, uint capacity, uint* outWritten, uint* outValid);

    /// <summary>Has numbers written in <paramref name="digits"/> (0 each language's, 1 Latin, 2 each language's own), and the game shown right to left whatever its language where <paramref name="pseudoRightToLeft"/> is not 0.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_set_options(nint world, uint digits, uint pseudoRightToLeft);

    /// <summary>Whether a language is written right to left.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_right_to_left(string code, uint* outRightToLeft);

    /// <summary>A value of a kind, null-terminated UTF-8, written as the language in use writes it in a style, null-terminated UTF-8 too: as null-terminated UTF-8, and whether the style is one of its kind's.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_value(nint world, uint kind, byte* value, byte* style, byte* outText, uint capacity, uint* outWritten, uint* outFound);

    /// <summary>The localization's version: another number each time the languages, the language in use, the strings or how numbers are written change; zero in a world with none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_localization_version(nint world, ulong* outVersion);

    /// <summary>The plural categories a language has, a bit for each by its number.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_categories(string code, uint* outCategories);

    /// <summary>The plural category a number as written takes in a language, by its number.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_select(string code, string number, uint* outCategory);
}
