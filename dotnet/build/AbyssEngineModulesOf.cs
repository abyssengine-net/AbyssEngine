#nullable enable

// What Abyss.Game.targets runs before the engine is linked into a game's executable: which of the
// engine's modules the game uses, so the executable is built with those alone. A module is used where
// the editor found it in what the game packs (Found: a sound clip for audio), or where the game's
// compiled C# - NativeAOT's static library, which holds only what the game can reach - names one of
// the module's entry points, or writes a string the table quotes, a component's name it adds by name
// (engine-modules.txt beside this file). The library's undefined symbols are read as the NUL-ended
// names its object files keep, the same in COFF, ELF and Mach-O (where a leading underscore stands
// before each); its strings as NativeAOT lays a literal out, its length, its UTF-16 units and a zero.
// Where the library cannot be read, every module is used: a module left out of a game that needs it
// fails, one kept that it does not costs only size.
// Compiled by MSBuild's RoslynCodeTaskFactory as the build starts, against .NET Standard.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

public sealed class AbyssEngineModulesOf : Task
{
    /// <summary>What every entry point is named with first.</summary>
    private static readonly byte[] Prefix = Encoding.ASCII.GetBytes("abyss_");

    /// <summary>The game's C# as NativeAOT compiled it: its static library.</summary>
    [Required]
    public string Library { get; set; } = "";

    /// <summary>The table of each module's entry points: engine-modules.txt.</summary>
    [Required]
    public string Table { get; set; } = "";

    /// <summary>Every module, in the order the build lists them: <c>audio;gamepads</c>.</summary>
    [Required]
    public string All { get; set; } = "";

    /// <summary>The modules the editor found the game uses in what it packs; <c>none</c> for none.</summary>
    public string Found { get; set; } = "";

    /// <summary>
    /// The modules the game uses, in <see cref="All"/>'s order, an item each: as items rather than a list in
    /// one string, which MSBuild keeps escaped as it puts it into a property, its semicolons a module's name.
    /// </summary>
    [Output]
    public ITaskItem[] Modules { get; set; } = Array.Empty<ITaskItem>();

    public override bool Execute()
    {
        string[] all = Split(All);
        if (!File.Exists(Library) || !File.Exists(Table))
        {
            Log.LogWarning($"abyss: {(File.Exists(Table) ? Library : Table)} could not be read, so the game is built with every module of the engine");
            Modules = Items(all);
            return true;
        }

        var used = new HashSet<string>(Split(Found).Where(module => module != "none"), StringComparer.Ordinal);
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        var strings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in File.ReadAllLines(Table))
        {
            string text = line.Trim();
            int space = text.IndexOf(' ');
            if (text.Length > 0 && text[0] != '#' && space > 0)
            {
                string named = text.Substring(space + 1).Trim();
                if (named.Length > 2 && named[0] == '"' && named[named.Length - 1] == '"')
                {
                    strings[named.Substring(1, named.Length - 2)] = text.Substring(0, space);
                }
                else
                {
                    entries[named] = text.Substring(0, space);
                }
            }
        }

        byte[] library = File.ReadAllBytes(Library);
        foreach (string named in Named(library))
        {
            if (entries.TryGetValue(named, out string? module) && used.Add(module))
            {
                Log.LogMessage(MessageImportance.High, $"abyss: the game uses the engine's {module}, as its C# calls {named}");
            }
        }

        foreach (KeyValuePair<string, string> written in strings)
        {
            if (!used.Contains(written.Value) && Writes(library, written.Key))
            {
                used.Add(written.Value);
                Log.LogMessage(MessageImportance.High, $"abyss: the game uses the engine's {written.Value}, as its C# names \"{written.Key}\"");
            }
        }

        // A video's sound tracks are heard through the engine's audio.
        if (used.Contains("video") && used.Add("audio"))
        {
            Log.LogMessage(MessageImportance.High, "abyss: the game uses the engine's audio, as its videos are heard through it");
        }

        // Clouds are drawn by a 3D camera.
        if (used.Contains("clouds") && used.Add("3d"))
        {
            Log.LogMessage(MessageImportance.High, "abyss: the game uses the engine's 3d, as its clouds are drawn by a 3D camera");
        }

        Modules = Items(all.Where(used.Contains));
        return true;
    }

    /// <summary>Each NUL-ended name in <paramref name="bytes"/> that is an entry point's: <c>abyss_</c> and a C identifier.</summary>
    private static HashSet<string> Named(byte[] bytes)
    {
        var named = new HashSet<string>(StringComparer.Ordinal);
        for (int at = 0; at + Prefix.Length < bytes.Length; at++)
        {
            if (bytes[at] != Prefix[0] || !StartsHere(bytes, at))
            {
                continue;
            }

            int end = at + Prefix.Length;
            while (end < bytes.Length && IsNamePart(bytes[end]))
            {
                end++;
            }

            if (end < bytes.Length && bytes[end] == 0)
            {
                named.Add(Encoding.ASCII.GetString(bytes, at, end - at));
            }

            at = end;
        }

        return named;
    }

    /// <summary>
    /// Whether <paramref name="bytes"/> hold <paramref name="text"/> as a string the game's C# writes:
    /// as NativeAOT lays a literal out, its length in UTF-16 units first, then those units, then a zero.
    /// So the word is the whole string, not part of a longer one.
    /// </summary>
    private static bool Writes(byte[] bytes, string text)
    {
        byte[] units = Encoding.Unicode.GetBytes(text);
        for (int at = 4; at + units.Length + 2 <= bytes.Length; at++)
        {
            if (bytes[at] != units[0] || BitConverter.ToInt32(bytes, at - 4) != text.Length)
            {
                continue;
            }

            int i = 1;
            while (i < units.Length && bytes[at + i] == units[i])
            {
                i++;
            }

            if (i == units.Length && bytes[at + i] == 0 && bytes[at + i + 1] == 0)
            {
                return true;
            }
        }

        return false;
    }

    private static ITaskItem[] Items(IEnumerable<string> modules) => modules.Select(module => (ITaskItem)new TaskItem(module)).ToArray();

    private static bool StartsHere(byte[] bytes, int at)
    {
        for (int i = 1; i < Prefix.Length; i++)
        {
            if (bytes[at + i] != Prefix[i])
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsNamePart(byte b) => b == (byte)'_' || (b >= (byte)'a' && b <= (byte)'z') || (b >= (byte)'A' && b <= (byte)'Z') || (b >= (byte)'0' && b <= (byte)'9');

    private static string[] Split(string list) => list.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(each => each.Trim()).Where(each => each.Length > 0).ToArray();
}
