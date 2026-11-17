using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The variants of the game's shaders that drawing has asked for: <c>settings/shader-variants.json</c>,
/// beside the game's other settings and kept with them, so a build anywhere — another computer, a
/// build machine with no GPU, a folder with no <c>cache</c> — compiles the variants the game draws
/// with. The editor adds each new one as it draws it; see <see cref="VariantCache"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>One for every platform.</b> A variant is the switches a draw asked a shader for in the
/// editor; what a phone or a browser asks for instead follows from it by rule, as the build
/// compiles it (<see cref="ShaderCompiler.VariantsFor"/>).
/// </para>
/// <para>
/// <b>Written to be read as it changes</b>: each shader by its path in the game's folder — a
/// package's after its id, <c>acme.demo://noise.wesl</c> — in order, and each of its variants on a
/// line of its own, its switches in name order, as the engine writes them, so a variant drawn for
/// the first time is a line added.
/// </para>
/// </remarks>
public sealed class ShaderVariantList
{
    /// <summary>The file, under the game's settings folder.</summary>
    public const string FileName = "shader-variants.json";

    /// <summary>What it is called in a game's folder: <c>settings/shader-variants.json</c>.</summary>
    public const string PathName = BuildSettings.FolderName + "/" + FileName;

    /// <summary>The version of the file this build writes, and the newest it reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The game's own shaders folder, which a shader of the game's is named after in the file.</summary>
    private const string ShadersFolder = "shaders/";

    private readonly SortedDictionary<string, List<string>> _shaders = new(StringComparer.Ordinal);

    /// <summary>Every shader with a variant, by its path in its <c>shaders</c> folder, in order.</summary>
    public IEnumerable<string> Shaders => _shaders.Keys;

    /// <summary>Whether there is no variant of any shader.</summary>
    public bool IsEmpty => _shaders.Count == 0;

    /// <summary>A shader's variants, each its switches as the engine writes them, in the order they were added.</summary>
    /// <param name="shader">The shader, by its path in its <c>shaders</c> folder.</param>
    public IReadOnlyList<string> Of(string shader) =>
        _shaders.TryGetValue(shader, out List<string>? variants) ? variants : [];

    /// <summary>Adds a variant of a shader; says whether it was not there already.</summary>
    /// <param name="shader">The shader, by its path in its <c>shaders</c> folder.</param>
    /// <param name="switches">Its switches, as the engine writes them.</param>
    public bool Add(string shader, string switches)
    {
        ArgumentException.ThrowIfNullOrEmpty(shader);
        ArgumentNullException.ThrowIfNull(switches);

        if (!_shaders.TryGetValue(shader, out List<string>? variants))
        {
            variants = [];
            _shaders[shader] = variants;
        }

        if (variants.Contains(switches, StringComparer.Ordinal))
        {
            return false;
        }

        variants.Add(switches);
        return true;
    }

    /// <summary>Takes away every variant of a shader; says whether it had any.</summary>
    /// <param name="shader">The shader, by its path in its <c>shaders</c> folder.</param>
    public bool Remove(string shader) => _shaders.Remove(shader);

    /// <summary>Takes away one variant of a shader; says whether it was there.</summary>
    /// <param name="shader">The shader, by its path in its <c>shaders</c> folder.</param>
    /// <param name="switches">Its switches, as the engine writes them.</param>
    public bool Remove(string shader, string switches)
    {
        if (!_shaders.TryGetValue(shader, out List<string>? variants) || !variants.Remove(switches))
        {
            return false;
        }

        if (variants.Count == 0)
        {
            _shaders.Remove(shader);
        }

        return true;
    }

    /// <summary>Takes away every variant of every shader; says whether there were any.</summary>
    public bool Clear()
    {
        bool had = _shaders.Count > 0;
        _shaders.Clear();
        return had;
    }

    /// <summary>Where a game keeps it: <c>settings/shader-variants.json</c> in its folder.</summary>
    public static string FileIn(string game) => Path.Combine(game, BuildSettings.FolderName, FileName);

    /// <summary>A game's variants; none for a game with no <c>shader-variants.json</c>.</summary>
    /// <exception cref="FormatException">The file is not variants this build reads, saying why.</exception>
    /// <exception cref="IOException">The file is there and cannot be read.</exception>
    public static ShaderVariantList Read(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        return File.Exists(file) ? Parse(File.ReadAllText(file)) : new ShaderVariantList();
    }

    /// <summary>
    /// Variants from their text:
    /// <c>{"abyssShaderVariants": 1, "shaders": {"shaders/glow.wgsl": [["MULTISAMPLED", "VERTEX_UVS"]]}}</c>.
    /// </summary>
    /// <exception cref="FormatException">It is not variants this build reads, saying why.</exception>
    public static ShaderVariantList Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssShaderVariants", out JsonElement version)
                || !version.TryGetInt32(out int number))
            {
                throw new FormatException("it does not say which version of shader variants it is (\"abyssShaderVariants\")");
            }

            if (number < 1 || number > CurrentVersion)
            {
                throw new FormatException($"it is version {number}, and this build reads up to {CurrentVersion}");
            }

            var list = new ShaderVariantList();
            if (!root.TryGetProperty("shaders", out JsonElement shaders))
            {
                return list;
            }

            foreach (JsonProperty shader in shaders.EnumerateObject())
            {
                string named = InShaders(shader.Name);
                foreach (JsonElement variant in shader.Value.EnumerateArray())
                {
                    string[] switches = [.. variant.EnumerateArray().Select(word => word.GetString() ?? string.Empty)];
                    if (switches.FirstOrDefault(word => word.Length == 0 || word.Any(char.IsWhiteSpace)) is { } odd)
                    {
                        throw new FormatException($"{shader.Name} has a switch \"{odd}\", and a switch is one word");
                    }

                    list.Add(named, string.Join(' ', switches));
                }
            }

            return list;
        }
        catch (Exception refused) when (refused is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw new FormatException($"it is not shader variants: {refused.Message}", refused);
        }
    }

    /// <summary>The variants as their file holds them; see <see cref="ShaderVariantList"/>.</summary>
    public string ToJson()
    {
        var text = new StringBuilder();
        text.Append("{\n");
        text.Append("  \"abyssShaderVariants\": ").Append(CurrentVersion).Append(",\n");

        List<KeyValuePair<string, List<string>>> written = [.. _shaders.Where(shader => shader.Value.Count > 0)];
        if (written.Count == 0)
        {
            text.Append("  \"shaders\": {}\n}\n");
            return text.ToString();
        }

        text.Append("  \"shaders\": {\n");
        for (int at = 0; at < written.Count; at++)
        {
            (string shader, List<string> variants) = written[at];
            text.Append("    ").Append(Quoted(InFile(shader))).Append(": [\n");

            List<string> ordered = [.. variants.Order(StringComparer.Ordinal)];
            for (int each = 0; each < ordered.Count; each++)
            {
                string[] switches = ordered[each].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                text.Append("      [").AppendJoin(", ", switches.Select(Quoted)).Append(']');
                text.Append(each + 1 < ordered.Count ? ",\n" : "\n");
            }

            text.Append("    ]").Append(at + 1 < written.Count ? ",\n" : "\n");
        }

        text.Append("  }\n}\n");
        return text.ToString();
    }

    /// <summary>Writes the variants into a game's folder.</summary>
    public void Write(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, ToJson());
    }

    /// <summary>What a shader is called in the file: the game's own by its path in the game's folder, a package's as the engine names it.</summary>
    private static string InFile(string shader) => shader.Contains("://", StringComparison.Ordinal) ? shader : ShadersFolder + shader;

    /// <summary>What a shader the file names is called by the engine: <see cref="InFile"/> undone.</summary>
    private static string InShaders(string named)
    {
        if (named.Contains("://", StringComparison.Ordinal))
        {
            return named;
        }

        if (!named.StartsWith(ShadersFolder, StringComparison.Ordinal) || named.Length == ShadersFolder.Length)
        {
            throw new FormatException($"it names {named}, and a game's shader is in its {ShadersFolder} folder");
        }

        return named[ShadersFolder.Length..];
    }

    private static string Quoted(string text) => "\"" + JsonEncodedText.Encode(text, JavaScriptEncoder.UnsafeRelaxedJsonEscaping) + "\"";
}
