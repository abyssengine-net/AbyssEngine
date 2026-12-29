using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Abyss.Physics2D.Tests;

/// <summary>
/// The libraries a Windows library loads with it, read from its import table: what the packages' tests check
/// their native libraries by, as a player has Windows' own libraries and nothing else.
/// </summary>
internal static class WindowsImports
{
    /// <summary>
    /// The Visual C++ runtime's libraries, which only its redistributable or Visual Studio installs: vcruntime140.dll,
    /// msvcp140.dll and their kin, and ucrtbased.dll, the debug C library. Windows' own C library, ucrtbase.dll and
    /// the api-ms-win-crt sets, is part of Windows from Windows 10.
    /// </summary>
    private static readonly string[] VisualCppRuntime = ["vcruntime", "msvcp", "concrt", "vccorlib", "vcomp", "ucrtbased"];

    /// <summary>What <paramref name="library"/> loads from the Visual C++ runtime, which a player may not have.</summary>
    internal static IEnumerable<string> FromVisualCppRuntime(string library) =>
        Of(library).Where(name => VisualCppRuntime.Any(runtime => name.StartsWith(runtime, StringComparison.OrdinalIgnoreCase)));

    /// <summary>The names of the libraries <paramref name="library"/> imports from.</summary>
    internal static List<string> Of(string library)
    {
        using FileStream file = File.OpenRead(library);
        using PEReader reader = new(file);
        DirectoryEntry imports = reader.PEHeaders.PEHeader!.ImportTableDirectory;
        List<string> names = [];
        if (imports.Size == 0)
        {
            return names;
        }

        // IMAGE_IMPORT_DESCRIPTORs of 20 bytes, each naming its library at byte 12, the last all zeros (winnt.h).
        for (int at = imports.RelativeVirtualAddress; ; at += 20)
        {
            int name = reader.GetSectionData(at + 12).GetReader().ReadInt32();
            if (name == 0)
            {
                return names;
            }

            BlobReader text = reader.GetSectionData(name).GetReader();
            names.Add(text.ReadUTF8(text.IndexOf(0)));
        }
    }
}
