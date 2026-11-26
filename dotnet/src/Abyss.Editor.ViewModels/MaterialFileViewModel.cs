using System.Text.Json.Nodes;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A material file picked in the Project panel: the shader it runs, picked from a list, and what
/// its material holds, edited where it is shown.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is edited is the material the world has</b>, read from the file the way anything else
/// asking for it would read it — one file, one material — so a value changed here changes
/// everything drawn with it at once, and is saved to the file as it is changed; see
/// <see cref="MaterialFileSaver"/>. Its rows are <see cref="Material"/>'s, filled in by the captures
/// the inspector takes while it is picked.
/// </para>
/// <para>
/// <b>Picking a shader rewrites the file and reads it again</b> (<see cref="MaterialFileChange"/>):
/// Bevy's own surface and a game's shader are two kinds of material, and only a file read again
/// can be one instead of the other. What it said that the new shader does not take is kept in it,
/// so picking the old shader again brings it back.
/// </para>
/// </remarks>
public sealed class MaterialFileViewModel : InspectedFileViewModel
{
    /// <summary>What the Shader list calls Bevy's own surface.</summary>
    public const string StandardName = "Standard";

    private readonly Func<IReadOnlyList<string>> _shaders;
    private readonly Func<string, string> _packageName;
    private readonly Func<string, string?> _read;
    private readonly Func<string, AssetGuid> _identify;
    private InspectorViewModel? _inspector;
    private MaterialViewModel? _material;
    private string? _problem;

    /// <param name="path">The file, as the Project panel names it.</param>
    /// <param name="assetPath">The file, by its path under the asset root.</param>
    /// <param name="shaders">The game's shaders, by their paths in its <c>shaders</c> folder.</param>
    /// <param name="read">What the file says on disk now, by its path under the asset root; null where it cannot be read.</param>
    /// <param name="identify">
    /// The identity of a file as the file names it — an image by its path under the asset root, a
    /// shader under <c>shaders/</c> — written beside the path it picks; null where none is known.
    /// </param>
    /// <param name="packageName">A package's name, by its id, which its shaders are listed under; its id where it is not given.</param>
    internal MaterialFileViewModel(string path, string assetPath, Func<IReadOnlyList<string>> shaders, Func<string, string?> read, Func<string, AssetGuid>? identify = null, Func<string, string>? packageName = null)
    {
        Path = path;
        AssetPath = assetPath;
        _shaders = shaders;
        _read = read;
        _identify = identify ?? (_ => AssetGuid.None);
        _packageName = packageName ?? (id => id);
    }

    /// <inheritdoc/>
    public override string Path { get; }

    /// <summary>The file, by its path under the asset root, which is what the engine and a scene call it.</summary>
    public string AssetPath { get; }

    /// <inheritdoc/>
    public override string Kind => "material";

    /// <summary>
    /// What the Shader list offers: Bevy's own surface first, as <see cref="StandardName"/>, then
    /// each of the game's shaders by its path in the <c>shaders</c> folder.
    /// </summary>
    public IReadOnlyList<string> Shaders => [StandardName, .. _shaders()];

    /// <summary>What the Shader list draws: Bevy's own surface, the game's shaders in their folders, then each package's under its name.</summary>
    public ShaderTree ShaderMenu => ShaderChoices.TreeOf(_shaders(), _packageName);

    /// <summary>The shaders the Shader list's search finds for <paramref name="search"/>, best first; see <see cref="ShaderChoices.Matching"/>.</summary>
    public IReadOnlyList<ShaderChoice> ShadersMatching(string search) =>
        ShaderChoices.Matching(ShaderChoices.Of(_shaders(), _packageName), search);

    /// <summary>
    /// What the file's material runs, as the Shader list's box says it — <c>Effects / Glow</c> — or
    /// as <see cref="Shader"/> names it where the list offers no such shader; empty until a capture
    /// has read it.
    /// </summary>
    public string ShaderTitle => Shader.Length == 0
        ? string.Empty
        : ShaderChoices.Of(_shaders(), _packageName).FirstOrDefault(choice => choice.Shader == Shader)?.Title ?? Shader;

    /// <summary>
    /// What the file's material runs, as <see cref="Shaders"/> names it; empty until a capture has
    /// read it.
    /// </summary>
    public string Shader => _material is null ? string.Empty : _material.Shader ?? StandardName;

    /// <summary>What its material holds, as rows; null until a capture has read it, or where it could not be.</summary>
    public MaterialViewModel? Material
    {
        get => _material;
        private set
        {
            if (Set(ref _material, value))
            {
                Notify(nameof(Shader));
            }
        }
    }

    /// <summary>Why the file could not be read, in the engine's words; null for one that was.</summary>
    public string? Problem
    {
        get => _problem;
        private set => Set(ref _problem, value);
    }

    /// <summary>
    /// Has the file's material run a shader from <see cref="Shaders"/>, or be Bevy's own surface:
    /// the file rewritten, read again, and remembered. Interface thread.
    /// </summary>
    /// <returns>Whether anything was asked for: false for the shader it runs already, or a file that cannot be read.</returns>
    public bool PickShader(string shader)
    {
        ArgumentException.ThrowIfNullOrEmpty(shader);

        if (shader == Shader)
        {
            return false;
        }

        return Rewrite(
            file =>
            {
                // A package's beside its package's assets, acme.demo://shaders/glow.wesl, as the engine reads it.
                string? named = shader == StandardName ? null : PackagePath.ShaderNamed(shader);
                file["shader"] = named ?? MaterialFiles.Standard;
                Identify(file, "shader", named);
            },
            $"{Name} shader");
    }

    /// <summary>
    /// Gives one of the material's texture slots an image, by its path under the asset root, or
    /// empties it with null: the file rewritten, read again, and remembered. Interface thread.
    /// </summary>
    /// <param name="slot">
    /// The slot as the material names it: a game's shader's own name for it, or one of Bevy's own
    /// surface's — <c>base_color_texture</c> and the rest, as <see cref="TextureViewModel.Name"/> reads.
    /// </param>
    /// <param name="image">The image, or null to empty the slot.</param>
    /// <returns>Whether anything was asked for.</returns>
    public bool PickTexture(string slot, string? image)
    {
        ArgumentException.ThrowIfNullOrEmpty(slot);

        // Bevy's own surface's slots are named by its spec's fields, which the file names without
        // the word every one of them ends with.
        string key = Shader == StandardName && slot.EndsWith("_texture", StringComparison.Ordinal)
            ? slot[..^"_texture".Length]
            : slot;

        return Rewrite(
            file =>
            {
                if (file["textures"] is not JsonObject textures)
                {
                    textures = [];
                    file["textures"] = textures;
                }

                if (image is null)
                {
                    textures.Remove(key);
                }
                else
                {
                    textures[key] = image;
                }

                Identify(file, key, image);
            },
            $"{Name} {slot}");
    }

    /// <summary>Takes what a capture read of the file's material. Interface thread.</summary>
    internal void Push(InspectorViewModel inspector, MaterialSnapshot material)
    {
        _inspector = inspector;
        Problem = material.Problem;

        if (material.Problem is not null)
        {
            Material = null;
            return;
        }

        // Another id is another material: the file was switched between Bevy's own surface and a
        // game's shader, and the rows are built again for what it is now.
        if (_material is { } existing && existing.Id == material.Id)
        {
            existing.Push(material);
            Notify(nameof(Shader));
            return;
        }

        Material = new MaterialViewModel(inspector, material);
    }

    /// <summary>Stops holding what was asked for; see <see cref="MaterialViewModel.Release"/>.</summary>
    internal void Release() => _material?.Release();

    /// <summary>
    /// Writes the identity of the file a slot now names beside its path, under <c>ids</c>, or takes
    /// the slot's away where it names nothing or a file with no identity: an identity left from the
    /// file it named before would be found instead of the one picked.
    /// </summary>
    private void Identify(JsonObject file, string slot, string? named)
    {
        file["abyssMaterial"] = MaterialFiles.Version;

        JsonObject ids = file["ids"] as JsonObject ?? [];
        ids.Remove(slot);
        if (named is not null && _identify(named) is { Known: true } id)
        {
            ids[slot] = id.ToString();
        }

        if (ids.Count == 0)
        {
            file.Remove("ids");
        }
        else if (ids.Parent is null)
        {
            file["ids"] = ids;
        }
    }

    /// <summary>Changes the file's text and asks for it to be written and read again, remembered.</summary>
    private bool Rewrite(Action<JsonObject> change, string what)
    {
        if (_inspector is not { } inspector || _read(AssetPath) is not { } before)
        {
            return false;
        }

        JsonObject file;
        try
        {
            if (JsonNode.Parse(before) is not JsonObject parsed)
            {
                return false;
            }

            file = parsed;
        }
        catch (System.Text.Json.JsonException)
        {
            // Somebody is part of the way through typing it elsewhere; picking waits for it to be whole.
            return false;
        }

        change(file);
        string after = Text(file);
        if (after == before)
        {
            return false;
        }

        inspector.Release();
        inspector.Raise(new MaterialFileChange(AssetPath, before, after, what));
        return true;
    }

    /// <summary>A file's text written as the engine writes one: keys in order, two spaces a level, a value's numbers on one line.</summary>
    internal static string Text(JsonObject file)
    {
        var text = new System.Text.StringBuilder();
        Write(text, file, 0);
        text.Append('\n');
        return text.ToString();
    }

    /// <summary>Strings as they are, a name in any script included, as the engine writes them.</summary>
    private static readonly System.Text.Json.JsonSerializerOptions Plain = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static void Write(System.Text.StringBuilder text, JsonNode? node, int depth)
    {
        switch (node)
        {
            case JsonObject { Count: 0 }:
                text.Append("{}");
                break;

            case JsonObject map:
                text.Append("{\n");
                string[] keys = [.. map.Select(pair => pair.Key).Order(StringComparer.Ordinal)];
                for (int at = 0; at < keys.Length; at++)
                {
                    text.Append(' ', (depth + 1) * 2)
                        .Append(JsonValue.Create(keys[at]).ToJsonString(Plain))
                        .Append(": ");
                    Write(text, map[keys[at]], depth + 1);
                    text.Append(at + 1 < keys.Length ? ",\n" : "\n");
                }

                text.Append(' ', depth * 2).Append('}');
                break;

            case JsonArray lanes:
                text.Append('[');
                for (int at = 0; at < lanes.Count; at++)
                {
                    text.Append(at > 0 ? ", " : string.Empty).Append(lanes[at]?.ToJsonString(Plain) ?? "null");
                }

                text.Append(']');
                break;

            default:
                text.Append(node?.ToJsonString(Plain) ?? "null");
                break;
        }
    }
}
