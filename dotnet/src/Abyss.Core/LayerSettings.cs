using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A project's 32 layers by name: <c>settings/layers.json</c> beside the game's assets, which
/// Project Settings' Layers page lays out. An entity is on one of them
/// (<see cref="World.SetLayer"/>), Default unless it says otherwise, and a camera draws those its
/// culling mask has (<see cref="World.SetCullingMask"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Layer 0 is Default</b>, always and by that name; the other 31 are the project's to name, and
/// one with no name is there all the same, unnamed. Two layers are never called the same, whatever
/// their letters' case.
/// </para>
/// <para>
/// <b>A game's code names a layer by a constant the build writes</b> — <c>Layers.Player</c>, the
/// layer's number — so a layer renamed or taken away is a compile error, not a name looked for and
/// not found as the game plays; <see cref="CodeNames"/> says what each is called.
/// </para>
/// </remarks>
public sealed class LayerSettings
{
    /// <summary>How many layers a project has.</summary>
    public const int Count = 32;

    /// <summary>The layer an entity is on unless it says otherwise, and what it is called.</summary>
    public const int Default = 0;

    /// <summary>What layer 0 is called.</summary>
    public const string DefaultName = "Default";

    /// <summary>The file, under the game's settings folder.</summary>
    public const string FileName = "layers.json";

    /// <summary>What it is called in a game's folder and in its pack: <c>settings/layers.json</c>.</summary>
    public const string PathName = BuildSettings.FolderName + "/" + FileName;

    /// <summary>The version of the file this build writes, and the newest it reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The longest a layer's name may be.</summary>
    public const int LongestName = 64;

    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        NewLine = "\n",
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string?[] _names = new string?[Count];

    /// <summary>A project's layers before it names any: Default, and 31 unnamed.</summary>
    public LayerSettings() => _names[Default] = DefaultName;

    /// <summary>What layer <paramref name="layer"/> is called; null for one not named.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The number is not one of the 32.</exception>
    public string? NameOf(int layer)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(layer);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(layer, Count);
        return _names[layer];
    }

    /// <summary>The number of the layer called <paramref name="name"/>, whatever its letters' case; -1 for none.</summary>
    public int IndexOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Array.FindIndex(_names, named => string.Equals(named, name.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Each named layer's number and name, Default first.</summary>
    public IEnumerable<(int Layer, string Name)> Named()
    {
        for (int layer = 0; layer < Count; layer++)
        {
            if (_names[layer] is { } name)
            {
                yield return (layer, name);
            }
        }
    }

    /// <summary>What a game's code calls each named layer: <c>Default</c>, <c>Player</c>; see <see cref="LayerSettings"/>.</summary>
    public IReadOnlyList<(int Layer, string Code)> CodeNames() => LayerCodeNames.Of(Named());

    /// <summary>
    /// Why layer <paramref name="layer"/> cannot be called <paramref name="name"/>: Default is
    /// Default, a name is no longer than <see cref="LongestName"/> and has a letter or a digit in it,
    /// and two layers are not called the same; null where it can. An empty name leaves the layer
    /// unnamed.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The number is not one of the 32.</exception>
    public string? WhyNot(int layer, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(layer);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(layer, Count);
        ArgumentNullException.ThrowIfNull(name);

        string trimmed = name.Trim();
        if (layer == Default)
        {
            return "Layer 0 is Default, which every entity is on until it is put on another";
        }

        if (trimmed.Length == 0)
        {
            return null;
        }

        if (trimmed.Length > LongestName)
        {
            return $"A layer's name is {LongestName} characters at most";
        }

        if (!trimmed.Any(char.IsLetterOrDigit))
        {
            return "A layer's name has a letter or a digit in it, for the game's code to call it by";
        }

        int other = IndexOf(trimmed);
        return other >= 0 && other != layer ? $"Layer {other} is called {_names[other]} already" : null;
    }

    /// <summary>Calls layer <paramref name="layer"/> <paramref name="name"/>, trimmed; an empty name leaves it unnamed.</summary>
    /// <returns>Whether that changed it.</returns>
    /// <exception cref="ArgumentException">It cannot be called that (<see cref="WhyNot"/>).</exception>
    public bool Rename(int layer, string name)
    {
        if (WhyNot(layer, name) is { } why)
        {
            throw new ArgumentException(why + ".", nameof(name));
        }

        string? given = name.Trim() is { Length: > 0 } trimmed ? trimmed : null;
        if (_names[layer] == given)
        {
            return false;
        }

        _names[layer] = given;
        return true;
    }

    /// <summary>Where a game keeps it: <c>settings/layers.json</c> in its folder.</summary>
    public static string FileIn(string game) => Path.Combine(game, BuildSettings.FolderName, FileName);

    /// <summary>A game's layers; Default alone for one with no <c>layers.json</c>.</summary>
    /// <exception cref="FormatException">The file is not layers this build reads, saying why.</exception>
    /// <exception cref="IOException">The file is there and cannot be read.</exception>
    public static LayerSettings Read(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        return File.Exists(file) ? Parse(File.ReadAllText(file)) : new LayerSettings();
    }

    /// <summary>Layers from their text: <c>{"abyssLayers": 1, "layers": [{"layer": 8, "name": "Player"}]}</c>.</summary>
    /// <exception cref="FormatException">It is not layers this build reads, saying why.</exception>
    public static LayerSettings Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssLayers", out JsonElement version)
                || !version.TryGetInt32(out int number))
            {
                throw new FormatException("it does not say which version of layers it is (\"abyssLayers\")");
            }

            if (number < 1 || number > CurrentVersion)
            {
                throw new FormatException($"it is version {number}, and this build reads up to {CurrentVersion}");
            }

            var settings = new LayerSettings();
            if (root.TryGetProperty("layers", out JsonElement layers))
            {
                foreach (JsonElement written in layers.EnumerateArray())
                {
                    int layer = written.GetProperty("layer").GetInt32();
                    if (layer is <= Default or >= Count)
                    {
                        throw new FormatException($"it names layer {layer}, and a project names layers 1 to {Count - 1}");
                    }

                    string name = written.GetProperty("name").GetString() ?? string.Empty;
                    if (settings.WhyNot(layer, name) is { } why)
                    {
                        throw new FormatException($"layer {layer}: {why}");
                    }

                    settings.Rename(layer, name);
                }
            }

            return settings;
        }
        catch (Exception refused) when (refused is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw new FormatException($"it is not layers: {refused.Message}", refused);
        }
    }

    /// <summary>The layers as their file holds them, the named ones but Default, in order.</summary>
    public string ToJson()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, Options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssLayers", CurrentVersion);
            writer.WriteStartArray("layers");
            foreach ((int layer, string name) in Named().Where(named => named.Layer != Default))
            {
                writer.WriteStartObject();
                writer.WriteNumber("layer", layer);
                writer.WriteString("name", name);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }

    /// <summary>Writes the layers into a game's folder.</summary>
    public void Write(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, ToJson());
    }

    /// <summary>A copy, to change without changing this.</summary>
    public LayerSettings Copy()
    {
        var copy = new LayerSettings();
        Array.Copy(_names, copy._names, Count);
        return copy;
    }
}

public sealed unsafe partial class World
{
    private LayerSettings _layers = new();
    private ComponentId? _entityLayer;
    private ComponentId? _cullingMask;

    /// <summary>The project's layers by name, as the game or the editor last told them (<see cref="UseLayers"/>).</summary>
    public LayerSettings Layers => _layers;

    /// <summary>
    /// The project's layers by name: what <see cref="Layers"/> says from now on. What the editor tells
    /// the world as Project Settings changes them, and a game as it starts.
    /// </summary>
    public void UseLayers(LayerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ThrowIfDisposed();
        _layers = settings.Copy();
    }

    /// <summary>The layer an entity is on: Default, 0, for one that says none.</summary>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public int LayerOf(ulong entity)
    {
        ComponentId component = EntityLayer;
        if (!ComponentsOf(entity).Contains(component))
        {
            return LayerSettings.Default;
        }

        Span<byte> held = stackalloc byte[Math.Max(1, SizeOf(component) ?? 1)];
        ReadComponent(entity, component, held);
        return held[LayoutOf(component)!["layer"].Offset];
    }

    /// <summary>
    /// Puts an entity on layer <paramref name="layer"/>, of the project's 32: what it is drawn on, as
    /// a camera's culling mask draws it. Default, 0, is where an entity is until it says otherwise,
    /// and one put back on it says nothing again, so a scene does not keep it.
    /// </summary>
    /// <returns>Whether that changed anything: false when it was on it already.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The number is not one of the 32.</exception>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public bool SetLayer(ulong entity, int layer)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(layer);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(layer, LayerSettings.Count);
        if (LayerOf(entity) == layer)
        {
            return false;
        }

        ComponentId component = EntityLayer;
        if (layer == LayerSettings.Default)
        {
            return RemoveComponent(entity, component);
        }

        AddComponent(entity, component);
        WriteComponent(entity, component, LayoutOf(component)!["layer"].Offset, [(byte)layer]);
        return true;
    }

    /// <summary>The layers a camera draws: every one unless it says otherwise.</summary>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public LayerMask CullingMaskOf(ulong camera)
    {
        ComponentId component = CullingMask;
        if (!ComponentsOf(camera).Contains(component))
        {
            return LayerMask.Everything;
        }

        Span<byte> held = stackalloc byte[Math.Max(4, SizeOf(component) ?? 4)];
        ReadComponent(camera, component, held);
        return new LayerMask(BitConverter.ToUInt32(held[LayoutOf(component)!["mask"].Offset..]));
    }

    /// <summary>Has a camera draw the layers of <paramref name="mask"/>, and no other.</summary>
    /// <returns>Whether that changed anything.</returns>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public bool SetCullingMask(ulong camera, LayerMask mask)
    {
        if (CullingMaskOf(camera) == mask)
        {
            return false;
        }

        ComponentId component = CullingMask;
        AddComponent(camera, component);
        WriteComponent(camera, component, LayoutOf(component)!["mask"].Offset, BitConverter.GetBytes(mask.Bits));
        return true;
    }

    /// <summary>The engine's <c>EntityLayer</c>, which every world registers as it is made.</summary>
    private ComponentId EntityLayer => _entityLayer ??= ComponentByName("EntityLayer")
        ?? throw new InvalidOperationException("The engine did not register EntityLayer.");

    /// <summary>The engine's <c>CullingMask</c>, which every world registers as it is made.</summary>
    private ComponentId CullingMask => _cullingMask ??= ComponentByName("CullingMask")
        ?? throw new InvalidOperationException("The engine did not register CullingMask.");
}
