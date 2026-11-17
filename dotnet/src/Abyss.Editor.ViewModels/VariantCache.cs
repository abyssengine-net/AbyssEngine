using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// One variant of a shader the cache holds: the switches drawing asked it for, and, once compiled,
/// what it was compiled from and what it made.
/// </summary>
/// <param name="Switches">Its switches, as the engine writes them; see <see cref="DrawnVariant.Variant"/>.</param>
/// <param name="Stamp">What it was compiled from (<see cref="ShaderCompiler.Stamp"/>), or empty while it has not been.</param>
/// <param name="Made">What compiling it made; nothing while it has not been.</param>
public sealed record CachedVariant(string Switches, string Stamp, CompiledShader Made)
{
    /// <summary>Whether it has been compiled, from whatever the shader said then.</summary>
    public bool Compiled => Stamp.Length > 0;
}

/// <summary>
/// The variants of the game's shaders: each set of switches drawing has asked a shader for, kept
/// with the game's settings as the editor draws (<see cref="ShaderVariantList"/>), and the SPIR-V
/// compiled for each, kept in the project's cache.
/// </summary>
/// <remarks>
/// <para>
/// <b>Which variants there are is the game's</b>, in <c>settings/shader-variants.json</c>, so a
/// build with no cache compiles them all. A game whose file is not there yet has it written from
/// what its cache collected before there was one.
/// </para>
/// <para>
/// <b>What was compiled is the cache's</b> (<see cref="TextureCache"/>), and as disposable: delete it
/// and the variants are compiled again. One file a variant, <c>shaders/9c/9c41….spv</c>, named by a
/// hash of the shader's path and its switches; and <c>shaders.json</c> beside the textures' record,
/// saying what each was compiled from.
/// </para>
/// <para>
/// <b>A file that cannot be read is left as it is</b> — a merge that left it half one side's and
/// half the other's, say — and said; the variants drawn meanwhile are kept until the editor closes,
/// and not written over it.
/// </para>
/// <para>Interface thread.</para>
/// </remarks>
public sealed class VariantCache
{
    /// <summary>The record of what each shader's variants were compiled from, in the cache folder.</summary>
    public const string ManifestName = "shaders.json";

    /// <summary>
    /// The record this build writes: what was compiled, the variants themselves the game's list's.
    /// Version 1 was the only list there was, so a game with no list yet is given one from it.
    /// </summary>
    private const int ManifestVersion = 2;

    private readonly SortedDictionary<string, List<CachedVariant>> _shaders = new(StringComparer.Ordinal);
    private ShaderVariantList _listed = new();
    private bool _listKept;

    /// <summary>The cache folder, its whole path; empty with no project, when nothing is kept.</summary>
    public string Root { get; private set; } = string.Empty;

    /// <summary>The game's folder, whose settings list the variants; empty with no project.</summary>
    public string Game { get; private set; } = string.Empty;

    /// <summary>What went wrong reading or writing it, which is never fatal: variants are collected again.</summary>
    public string? Problem { get; private set; }

    /// <summary>Every shader with a variant, by its path in the <c>shaders</c> folder, in order.</summary>
    public IEnumerable<string> Shaders => _shaders.Keys;

    /// <summary>
    /// Opens the variants of the game in <paramref name="game"/> and the cache in the folder
    /// <paramref name="root"/>, already made, and reads what they hold.
    /// </summary>
    /// <param name="root">The cache folder's whole path, as <see cref="TextureCache.Root"/> has it; empty for none.</param>
    /// <param name="game">The game's folder, whose <c>settings</c> list its variants; empty for none.</param>
    public void Open(string root, string game)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(game);

        _shaders.Clear();
        _listed = new ShaderVariantList();
        _listKept = false;
        Problem = null;
        Root = root;
        Game = root.Length > 0 ? game : string.Empty;

        if (root.Length > 0)
        {
            Read();
        }
    }

    /// <summary>A shader's variants: in the order the game's list holds them, which is their switches', then each drawn since in the order it was.</summary>
    /// <param name="shader">The shader, by its path in the <c>shaders</c> folder.</param>
    public IReadOnlyList<CachedVariant> Of(string shader) =>
        _shaders.TryGetValue(shader, out List<CachedVariant>? variants) ? variants : [];

    /// <summary>Where the editor's own compile of a variant is kept, its whole path, whether or not it is there yet.</summary>
    /// <param name="shader">The shader, by its path in the <c>shaders</c> folder.</param>
    /// <param name="switches">The variant's switches.</param>
    public string ArtifactOf(string shader, string switches)
    {
        string hex = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(shader + "\n" + switches)))[..32];
        return Path.Combine(Root, "shaders", hex[..2], hex + ".spv");
    }

    /// <summary>
    /// Where a variant a build compiles for <paramref name="target"/> is kept: apart from the
    /// editor's own (<see cref="ArtifactOf(string, string)"/>), its target in its name, as a phone or
    /// a browser can ask for the very switches a desktop did; a browser's WGSL, the others' SPIR-V.
    /// </summary>
    public string ArtifactOf(string shader, string switches, ShaderTarget target)
    {
        string hex = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(shader + "\n" + switches + "\n" + target)))[..32];
        bool web = target is ShaderTarget.WebGl2 or ShaderTarget.WebGpu;
        return Path.Combine(Root, "shaders", hex[..2], hex + (web ? ".wgsl" : ".spv"));
    }

    /// <summary>Keeps a variant drawing asked a shader for, not yet compiled; and says whether it was new.</summary>
    /// <param name="shader">The shader, by its path in the <c>shaders</c> folder.</param>
    /// <param name="switches">The variant's switches.</param>
    public bool Collect(string shader, string switches)
    {
        ArgumentException.ThrowIfNullOrEmpty(shader);
        ArgumentNullException.ThrowIfNull(switches);

        if (Root.Length == 0)
        {
            return false;
        }

        if (!_shaders.TryGetValue(shader, out List<CachedVariant>? variants))
        {
            variants = [];
            _shaders[shader] = variants;
        }

        if (variants.Any(variant => variant.Switches == switches))
        {
            return false;
        }

        variants.Add(new CachedVariant(switches, string.Empty, default));
        _listed.Add(shader, switches);
        WriteList();
        Write();
        return true;
    }

    /// <summary>Keeps what compiling a variant made, and what it was made from.</summary>
    /// <param name="shader">The shader, by its path in the <c>shaders</c> folder.</param>
    /// <param name="switches">The variant's switches.</param>
    /// <param name="stamp">What it was compiled from.</param>
    /// <param name="made">What it made.</param>
    public void Record(string shader, string switches, string stamp, CompiledShader made)
    {
        ArgumentException.ThrowIfNullOrEmpty(shader);
        ArgumentNullException.ThrowIfNull(switches);
        ArgumentException.ThrowIfNullOrEmpty(stamp);

        if (Root.Length == 0 || !_shaders.TryGetValue(shader, out List<CachedVariant>? variants))
        {
            return;
        }

        int at = variants.FindIndex(variant => variant.Switches == switches);
        if (at < 0)
        {
            return;
        }

        variants[at] = new CachedVariant(switches, stamp, made);
        Write();
    }

    /// <summary>Forgets a shader's variants, takes them out of the game's list, and deletes their SPIR-V.</summary>
    /// <param name="shader">The shader, by its path in the <c>shaders</c> folder.</param>
    public void Forget(string shader)
    {
        ArgumentException.ThrowIfNullOrEmpty(shader);

        if (!_shaders.Remove(shader, out List<CachedVariant>? variants))
        {
            return;
        }

        Delete(shader, variants);
        _listed.Remove(shader);
        WriteList();
        Write();
    }

    /// <summary>Forgets one variant of a shader, takes it out of the game's list, and deletes its SPIR-V; says whether it was there.</summary>
    /// <param name="shader">The shader, by its path in the <c>shaders</c> folder.</param>
    /// <param name="switches">The variant's switches.</param>
    public bool Remove(string shader, string switches)
    {
        ArgumentException.ThrowIfNullOrEmpty(shader);
        ArgumentNullException.ThrowIfNull(switches);

        if (!_shaders.TryGetValue(shader, out List<CachedVariant>? variants))
        {
            return false;
        }

        int at = variants.FindIndex(variant => variant.Switches == switches);
        if (at < 0)
        {
            return false;
        }

        Delete(shader, [variants[at]]);
        variants.RemoveAt(at);
        if (variants.Count == 0)
        {
            _shaders.Remove(shader);
        }

        _listed.Remove(shader, switches);
        WriteList();
        Write();
        return true;
    }

    /// <summary>Forgets every shader's variants, empties the game's list, and deletes their SPIR-V.</summary>
    /// <returns>The shaders that had any.</returns>
    public IReadOnlyList<string> ForgetAll()
    {
        List<string> had = [.. _shaders.Keys];
        if (had.Count == 0)
        {
            return had;
        }

        foreach ((string shader, List<CachedVariant> variants) in _shaders)
        {
            Delete(shader, variants);
        }

        _shaders.Clear();
        _listed.Clear();
        WriteList();
        Write();
        return had;
    }

    private void Delete(string shader, List<CachedVariant> variants)
    {
        foreach (CachedVariant variant in variants)
        {
            try
            {
                File.Delete(ArtifactOf(shader, variant.Switches));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Left behind, it is only a file nothing names.
            }
        }
    }

    private string Manifest => Path.Combine(Root, ManifestName);

    /// <summary>
    /// The game's list, and what the cache says of each variant in it; with no list yet, the
    /// variants the cache collected before there was one, written into a list.
    /// </summary>
    private void Read()
    {
        Dictionary<string, List<CachedVariant>> recorded = ReadManifest(out bool listing);

        if (Game.Length == 0)
        {
            foreach ((string shader, List<CachedVariant> variants) in recorded)
            {
                _shaders[shader] = variants;
            }

            return;
        }

        bool listed = File.Exists(ShaderVariantList.FileIn(Game));
        try
        {
            _listed = ShaderVariantList.Read(Game);
            _listKept = true;
        }
        catch (Exception refused) when (refused is FormatException or IOException or UnauthorizedAccessException)
        {
            Problem = $"{ShaderVariantList.PathName} could not be read, so it is left as it is and the variants drawn are not written into it: {refused.Message}";
            return;
        }

        if (!listed && listing)
        {
            foreach ((string shader, List<CachedVariant> variants) in recorded)
            {
                foreach (CachedVariant variant in variants)
                {
                    _listed.Add(shader, variant.Switches);
                }
            }

            if (!_listed.IsEmpty)
            {
                WriteList();
            }
        }

        foreach (string shader in _listed.Shaders)
        {
            Dictionary<string, CachedVariant> made = recorded.TryGetValue(shader, out List<CachedVariant>? known)
                ? known.ToDictionary(variant => variant.Switches, StringComparer.Ordinal)
                : [];
            _shaders[shader] = [.. _listed.Of(shader).Select(switches => made.GetValueOrDefault(switches) ?? new CachedVariant(switches, string.Empty, default))];
        }

        // The record of the version that was the only list, written again as this build's, so a
        // list deleted from now on is not given back from it.
        if (listing)
        {
            Write();
        }
    }

    /// <summary>
    /// What the cache's record says was compiled, by shader; nothing for a record of another build's
    /// or none. <paramref name="listing"/> says it is of the version that was the variants' only list.
    /// </summary>
    private Dictionary<string, List<CachedVariant>> ReadManifest(out bool listing)
    {
        var recorded = new Dictionary<string, List<CachedVariant>>(StringComparer.Ordinal);
        listing = false;
        if (!File.Exists(Manifest))
        {
            return recorded;
        }

        try
        {
            using JsonDocument read = JsonDocument.Parse(File.ReadAllBytes(Manifest));
            JsonElement root = read.RootElement;

            if (!root.TryGetProperty("version", out JsonElement version) || version.GetInt32() is not (1 or ManifestVersion)
                || !root.TryGetProperty("shaders", out JsonElement shaders))
            {
                // Another build's record: the variants are compiled again, which is what a cache is for.
                return recorded;
            }

            listing = version.GetInt32() == 1;

            foreach (JsonProperty shader in shaders.EnumerateObject())
            {
                recorded[shader.Name] = [.. shader.Value.EnumerateArray().Select(variant => new CachedVariant(
                    variant.GetProperty("switches").GetString() ?? string.Empty,
                    variant.GetProperty("stamp").GetString() ?? string.Empty,
                    new CompiledShader(
                        variant.GetProperty("bytes").GetUInt32(),
                        variant.GetProperty("packed").GetUInt32(),
                        variant.GetProperty("milliseconds").GetSingle())))];
            }
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            recorded.Clear();
            Problem = $"{ManifestName} could not be read, so the shaders' variants are compiled again: {error.Message}";
        }

        return recorded;
    }

    /// <summary>Writes the game's list, unless it could not be read, which is left as it was.</summary>
    private void WriteList()
    {
        if (Game.Length == 0 || (!_listKept && File.Exists(ShaderVariantList.FileIn(Game))))
        {
            return;
        }

        try
        {
            _listed.Write(Game);
            _listKept = true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Problem = $"{ShaderVariantList.PathName} could not be written: {error.Message}";
        }
    }

    private void Write()
    {
        try
        {
            Directory.CreateDirectory(Root);
            string partial = Manifest + ".partial";
            using (var stream = new FileStream(partial, FileMode.Create, FileAccess.Write))
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                writer.WriteNumber("version", ManifestVersion);
                writer.WriteStartObject("shaders");

                foreach ((string shader, List<CachedVariant> variants) in _shaders)
                {
                    writer.WriteStartArray(shader);
                    foreach (CachedVariant variant in variants)
                    {
                        writer.WriteStartObject();
                        writer.WriteString("switches", variant.Switches);
                        writer.WriteString("stamp", variant.Stamp);
                        writer.WriteNumber("bytes", variant.Made.Bytes);
                        writer.WriteNumber("packed", variant.Made.Packed);
                        writer.WriteNumber("milliseconds", variant.Made.Milliseconds);
                        writer.WriteEndObject();
                    }

                    writer.WriteEndArray();
                }

                writer.WriteEndObject();
                writer.WriteEndObject();
            }

            File.Move(partial, Manifest, overwrite: true);
            if (Problem is { } said && said.StartsWith(ManifestName, StringComparison.Ordinal))
            {
                Problem = null;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Problem = $"{ManifestName} could not be written: {error.Message}";
        }
    }
}
