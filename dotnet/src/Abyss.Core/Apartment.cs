using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Abyss.Core;

/// <summary>What COM says of the calling thread's apartment, on Windows.</summary>
internal static partial class Apartment
{
    /// <summary>A multithreaded apartment, as COM numbers one.</summary>
    private const int Multithreaded = 1;

    /// <summary>One the thread was put in itself, and not one COM only says it is in.</summary>
    private const int OfItsOwn = 0;

    /// <summary>
    /// Whether the calling thread was put in a multithreaded apartment — .NET's main thread unless
    /// Main is <c>[STAThread]</c>, or a thread set so before it started — where a window's drag and
    /// drop cannot be set up.
    /// </summary>
    /// <remarks>
    /// Asked of COM rather than of <see cref="Thread.GetApartmentState"/>, which says the same of a
    /// thread put in no apartment while any thread of the process is in a multithreaded one: COM's
    /// implicit one, which a built game's thread, started by its Rust, is in once its sound has
    /// started. That thread is the window library's to put in a single-threaded one, as it does.
    /// </remarks>
    [SupportedOSPlatform("windows")]
    public static bool IsMultithreaded() =>
        CoGetApartmentType(out int type, out int qualifier) == 0 && type == Multithreaded && qualifier == OfItsOwn;

    [LibraryImport("ole32")]
    private static partial int CoGetApartmentType(out int type, out int qualifier);
}
