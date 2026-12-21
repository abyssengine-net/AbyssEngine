using System.Collections.Concurrent;
using System.Text;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A name from code written as words, as the Inspector shows a field: <c>shadow_depth_bias</c> and
/// <c>shadowDepthBias</c> are both <i>Shadow Depth Bias</i>.
/// </summary>
/// <remarks>
/// <para>
/// A C# name gets a space before each capital, and loses a leading <c>m_</c>, <c>_</c> or a <c>k</c>
/// before a capital: <c>m_TheOtherVariable</c> is <i>The Other Variable</i> and <c>kSomeConstant</c>
/// <i>Some Constant</i>. A Rust name is split at underscores and each piece capitalized, with known
/// abbreviations kept (<c>fov</c> is <i>FOV</i>). One rule covers both, so C# and Rust fields read
/// alike.
/// </para>
/// <para>
/// A run of capitals is one word (<c>HDRColor</c> is <i>HDR Color</i>) until its last capital starts
/// a new word, and its plural stays whole (<c>playerIDs</c> is <i>Player IDs</i>). A number is a word
/// (<c>item1</c> is <i>Item 1</i>) and keeps a capital it carries (<c>size2D</c> is <i>Size 2D</i>).
/// An abbreviation in .NET casing (<c>HdrColor</c>) is known as well. Every word is capitalized, small
/// ones too (<i>Fade In Time</i>), and a dot is a word break, for rows inside a struct (<c>area.min</c>
/// is <i>Area Min</i>). A name with no letters or digits stays as it is.
/// </para>
/// <para>
/// Each name is computed once and cached, since panels ask every frame.
/// </para>
/// </remarks>
public static class Words
{
    /// <summary>
    /// Abbreviations, and how each is written: those Bevy's components and a game's commonly hold.
    /// </summary>
    private static readonly Dictionary<string, string> Abbreviations = new(StringComparer.Ordinal)
    {
        ["2d"] = "2D",
        ["3d"] = "3D",
        ["aabb"] = "AABB",
        ["aces"] = "ACES",
        ["ao"] = "AO",
        ["api"] = "API",
        ["cpu"] = "CPU",
        ["dlc"] = "DLC",
        ["fov"] = "FOV",
        ["fps"] = "FPS",
        ["fxaa"] = "FXAA",
        ["gi"] = "GI",
        ["gpu"] = "GPU",
        ["hdr"] = "HDR",
        ["id"] = "ID",
        ["ids"] = "IDs",
        ["ior"] = "IOR",
        ["ios"] = "iOS",
        ["lod"] = "LOD",
        ["msaa"] = "MSAA",
        ["rgb"] = "RGB",
        ["rgba"] = "RGBA",
        ["smaa"] = "SMAA",
        ["srgb"] = "sRGB",
        ["srgba"] = "sRGBA",
        ["ssao"] = "SSAO",
        ["ssr"] = "SSR",
        ["taa"] = "TAA",
        ["ui"] = "UI",
        ["url"] = "URL",
        ["uv"] = "UV",
        ["xr"] = "XR",
    };

    private static readonly ConcurrentDictionary<string, string> Written = new(StringComparer.Ordinal);

    /// <summary><paramref name="name"/> written as words.</summary>
    /// <param name="name">A field's name, or a variant's, as its code writes it.</param>
    public static string Of(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Written.GetOrAdd(name, Write);
    }

    private static string Write(string name)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        string rest = Unprefixed(name);

        for (int at = 0; at < rest.Length; at++)
        {
            char c = rest[at];

            if (c is '_' or '.')
            {
                Flush(words, word);
                continue;
            }

            if (word.Length > 0 && Starts(rest, at))
            {
                Flush(words, word);
            }

            word.Append(c);
        }

        Flush(words, word);
        return words.Count == 0 ? name : string.Join(' ', words);
    }

    /// <summary>
    /// What is left of a name without an <c>m_</c> or a <c>k</c> before a capital, either of which
    /// is left off the front of one; an <c>_</c> goes as every underscore does.
    /// </summary>
    private static string Unprefixed(string name)
    {
        if (name.StartsWith("m_", StringComparison.Ordinal))
        {
            return name[2..];
        }

        return name.Length > 1 && name[0] == 'k' && char.IsUpper(name[1]) ? name[1..] : name;
    }

    /// <summary>Whether the letter at <paramref name="at"/> starts a word, the one before it being in one.</summary>
    private static bool Starts(string name, int at)
    {
        char before = name[at - 1];
        char c = name[at];

        if (char.IsLower(before) && char.IsUpper(c))
        {
            // shadowDepth
            return true;
        }

        if (char.IsLetter(before) && char.IsDigit(c))
        {
            // item1
            return true;
        }

        if ((char.IsUpper(before) || char.IsDigit(before)) && char.IsUpper(c))
        {
            // HDRColor and Vector3Int, where the capital starts a word in lower case; not the D of
            // size2D, nor the D of IDs, whose s is a plural.
            return Lower(name, at + 1) && !(name[at + 1] == 's' && !Lower(name, at + 2));
        }

        return false;
    }

    private static bool Lower(string name, int at) => at < name.Length && char.IsLower(name[at]);

    private static void Flush(List<string> words, StringBuilder word)
    {
        if (word.Length == 0)
        {
            return;
        }

        string each = word.ToString();
        word.Clear();

        if (Abbreviations.TryGetValue(each.ToLowerInvariant(), out string? known))
        {
            words.Add(known);
            return;
        }

        words.Add(char.ToUpperInvariant(each[0]) + each[1..]);
    }
}
