using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

/// <summary>
/// Which native library the bindings load: the engine's own, or a game's with the engine in it.
/// </summary>
/// <remarks>
/// <para>
/// <b>A game with Rust plugins builds a library of its own</b> — a Rust crate that depends on
/// <c>abyss-ffi</c> and names its plugins, so every <c>abyss_*</c> entry point is in it as it is in
/// the engine's (see <c>abyss_core::game</c> for why it is one library and not two). The game's C#
/// loads that library instead, and the way it says so is a runtime option,
/// <see cref="Option"/>, holding the library's name as <c>DllImport</c> would take it: no prefix,
/// no extension, found beside the application the way the engine's is.
/// <c>dotnet/build/Abyss.Native.targets</c> builds the crate and sets the option from two
/// properties in the game's project file; a host that decides at run time — an editor opening a
/// game — says so with <see cref="Use"/> before the first call.
/// </para>
/// <para>
/// <b>A library that is named and missing is an error, not a fallback.</b> The engine's own library
/// is usually beside the game's too, and loading it instead would start a world with none of the
/// game's plugins in it — components missing by name, systems that never run — which is a much
/// worse thing to find out about than a message saying which file was not there.
/// </para>
/// </remarks>
public static class AbyssLibrary
{
    /// <summary>The runtime option that names a game's library in place of the engine's.</summary>
    public const string Option = "Abyss.NativeLibrary";

    /// <summary>The name of the library the bindings load, as it would be given to <c>DllImport</c>.</summary>
    public static string Name => Game ?? AbyssFfi.Library;

    /// <summary>Whether the bindings have loaded their library, after which it cannot change.</summary>
    public static bool Loaded => Volatile.Read(ref _loaded);

    private static bool _loaded;

    private static string? Game => AppContext.GetData(Option) is string { Length: > 0 } game ? game : null;

    /// <summary>Loads a game's library in place of the engine's, from the next call on.</summary>
    /// <param name="library">A name as <c>DllImport</c> takes it, or a full path to the file.</param>
    /// <remarks>
    /// For a host that decides at run time — an editor opening a game. It has to be before the
    /// first call to the engine, because a process loads a library once and keeps it: two engines
    /// in one process would be two sets of worlds that know nothing of each other.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The bindings have already loaded a library.</exception>
    public static void Use(string library)
    {
        ArgumentException.ThrowIfNullOrEmpty(library);

        if (Loaded)
        {
            throw new InvalidOperationException(
                $"The engine's library is already loaded as '{Name}', so '{library}' cannot be used in its place; " +
                "a game's library has to be chosen before the first call.");
        }

        AppContext.SetData(Option, library);
    }

    /// <summary>Puts the choice in front of every call the bindings make.</summary>
    /// <remarks>
    /// A module initializer because it has to run before the first call of all, and the first call
    /// could be any of them: this assembly is the bindings and nothing else, so there is no one
    /// type to hang it on.
    /// </remarks>
    [ModuleInitializer]
    [SuppressMessage(
        "Usage",
        "CA2255:The 'ModuleInitializer' attribute should not be used in libraries",
        Justification = "A resolver has to be in place before any P/Invoke in the assembly runs, which is what a module initializer is for.")]
    internal static void Install() => NativeLibrary.SetDllImportResolver(typeof(AbyssLibrary).Assembly, Resolve);

    private static nint Resolve(string library, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (library != AbyssFfi.Library)
        {
            return 0;
        }

        Volatile.Write(ref _loaded, true);

        // Zero is "search the usual way", which is how the engine's own library is found.
        if (Game is not { } game)
        {
            return 0;
        }

        if (NativeLibrary.TryLoad(game, assembly, searchPath, out nint handle))
        {
            return handle;
        }

        string where = Path.IsPathRooted(game) ? "there" : $"beside {AppContext.BaseDirectory}";

        throw new DllNotFoundException(
            $"The game's native library '{game}' was not found {where}. " +
            $"It is named by the runtime option '{Option}' and is loaded in place of the engine's " +
            $"'{AbyssFfi.Library}', which has none of the game's plugins in it.");
    }
}
