using System.Globalization;
using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>One sorting layer of a game's, as <c>settings/sorting.json</c> holds it.</summary>
/// <param name="Id">Its identity, which a sprite keeps and which stays with it as it is renamed and moved: <see cref="SortingLayers.Default"/> for Default.</param>
/// <param name="Name">What it is called, which a game's code finds it by.</param>
public sealed record SortingLayer(uint Id, string Name);

/// <summary>What decides between two sprites of one sorting layer and one order.</summary>
public enum SortAxis
{
    /// <summary>The one further along +Z is drawn over the other, as Bevy draws sprites by themselves.</summary>
    Z,

    /// <summary>The one lower in the world is drawn over the other, as in a game seen from above.</summary>
    Y,
}

/// <summary>
/// A game's sorting layers, in the order they are drawn, and what decides between two sprites of one
/// layer and one order: <c>settings/sorting.json</c> beside the game's assets, which Project
/// Settings' Layers page lays out.
/// </summary>
/// <remarks>
/// <para>
/// <b>Default first</b>, always there and always called Default. Every sprite on a layer further down
/// the list is drawn over every sprite on one above it, and on one layer, a sprite of a higher Order
/// in Layer over one of a lower. A sprite keeps its layer by an identity, which stays with the layer as
/// it is renamed and moved; code finds a layer by name (<see cref="World.SortingLayerNamed"/>).
/// </para>
/// <para>
/// A game with no <c>sorting.json</c> has Default alone, sorted on Z. The engine checks a list as
/// this does, so one this reads is one it sorts by (<c>abyss_core::sprite::SortingLayers</c>).
/// </para>
/// <para>
/// <b>An identity is never given twice</b>: the file keeps the next one, so a layer added after one was
/// removed is not the one an old sprite names. That sprite is drawn on Default, and the log says so.
/// </para>
/// </remarks>
public sealed class SortingLayers
{
    /// <summary>The file, under the game's settings folder.</summary>
    public const string FileName = "sorting.json";

    /// <summary>What it is called in a game's folder and in its pack: <c>settings/sorting.json</c>.</summary>
    public const string PathName = BuildSettings.FolderName + "/" + FileName;

    /// <summary>The version of the file this build writes, and the newest it reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>Default's identity.</summary>
    public const uint Default = 0;

    /// <summary>Default's name.</summary>
    public const string DefaultName = "Default";

    /// <summary>What a layer added is called, a number after it where that is taken.</summary>
    public const string NewLayerName = "New Layer";

    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        NewLine = "\n",
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly List<SortingLayer> _layers;
    private uint _next;

    /// <summary>Default alone, sorted on Z: the layers of a game that has said nothing of them.</summary>
    public SortingLayers()
        : this([new SortingLayer(Default, DefaultName)], 1, SortAxis.Z)
    {
    }

    private SortingLayers(List<SortingLayer> layers, uint next, SortAxis axis)
    {
        _layers = layers;
        _next = Math.Max(next, layers.Max(layer => layer.Id) + 1);
        Axis = axis;
    }

    /// <summary>Its layers, in the order they are drawn, Default first.</summary>
    public IReadOnlyList<SortingLayer> Layers => _layers;

    /// <summary>What decides between two sprites of one layer and one order.</summary>
    public SortAxis Axis { get; set; }

    /// <summary>Where a game keeps it: <c>settings/sorting.json</c> in its folder.</summary>
    public static string FileIn(string game) => Path.Combine(game, BuildSettings.FolderName, FileName);

    /// <summary>A game's sorting layers; Default alone for one with no <c>sorting.json</c>.</summary>
    /// <exception cref="FormatException">The file is not a list this build reads, saying why.</exception>
    /// <exception cref="IOException">The file is there and cannot be read.</exception>
    public static SortingLayers Read(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        return File.Exists(file) ? Parse(File.ReadAllText(file)) : new SortingLayers();
    }

    /// <summary>A list from its text.</summary>
    /// <exception cref="FormatException">It is not a list this build reads, saying why.</exception>
    public static SortingLayers Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssSorting", out JsonElement version)
                || !version.TryGetInt32(out int number))
            {
                throw new FormatException("it does not say which version of sorting layers it is (\"abyssSorting\")");
            }

            if (number < 1 || number > CurrentVersion)
            {
                throw new FormatException($"it is version {number}, and this build reads up to {CurrentVersion}");
            }

            if (!root.TryGetProperty("layers", out JsonElement written) || written.ValueKind != JsonValueKind.Array)
            {
                throw new FormatException("it has no layers");
            }

            var layers = new List<SortingLayer>();
            foreach (JsonElement layer in written.EnumerateArray())
            {
                layers.Add(new SortingLayer(layer.GetProperty("id").GetUInt32(), layer.GetProperty("name").GetString() ?? string.Empty));
            }

            if (Problem(layers) is { } problem)
            {
                throw new FormatException(problem);
            }

            SortAxis axis = SortAxis.Z;
            if (root.TryGetProperty("axis", out JsonElement said))
            {
                axis = said.GetString() switch
                {
                    "Z" => SortAxis.Z,
                    "Y" => SortAxis.Y,
                    string other => throw new FormatException($"{other} is no axis to sort on: Z or Y"),
                    null => throw new FormatException("its axis is no text"),
                };
            }

            uint next = root.TryGetProperty("next", out JsonElement given) ? given.GetUInt32() : 0;
            return new SortingLayers(layers, next, axis);
        }
        catch (Exception refused) when (refused is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw new FormatException($"it is not a list of sorting layers: {refused.Message}", refused);
        }
    }

    /// <summary>
    /// What is wrong with <paramref name="layers"/> as a list, as the engine says it: Default not
    /// first, two layers of one identity or one name, or one with no name; null for nothing.
    /// </summary>
    private static string? Problem(List<SortingLayer> layers)
    {
        if (layers.Count == 0 || layers[0].Id != Default)
        {
            return "the first is not Default, of identity zero";
        }

        for (int at = 0; at < layers.Count; at++)
        {
            SortingLayer layer = layers[at];
            List<SortingLayer> before = layers[..at];
            if (layer.Name.Trim().Length == 0)
            {
                return $"layer {layer.Id} has no name";
            }

            if (before.Exists(other => other.Id == layer.Id))
            {
                return $"two layers are {layer.Id}";
            }

            if (before.Exists(other => other.Name == layer.Name))
            {
                return $"two layers are called {layer.Name}";
            }
        }

        return null;
    }

    /// <summary>The list as its file holds it, which the engine reads as it is.</summary>
    public string ToJson()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, Options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssSorting", CurrentVersion);
            writer.WriteNumber("next", _next);
            writer.WriteString("axis", Axis == SortAxis.Y ? "Y" : "Z");
            writer.WriteStartArray("layers");
            foreach (SortingLayer layer in _layers)
            {
                writer.WriteStartObject();
                writer.WriteNumber("id", layer.Id);
                writer.WriteString("name", layer.Name);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }

    /// <summary>Writes the list into a game's folder.</summary>
    public void Write(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, ToJson());
    }

    /// <summary>A copy, to change without changing this.</summary>
    public SortingLayers Copy() => new([.. _layers], _next, Axis);

    /// <summary>The layer of identity <paramref name="id"/>, or null.</summary>
    public SortingLayer? Find(uint id) => _layers.Find(layer => layer.Id == id);

    /// <summary>The layer called <paramref name="name"/>, or null; names are matched as they are written.</summary>
    public SortingLayer? Named(string name) => _layers.Find(layer => layer.Name == name);

    /// <summary>
    /// Adds a layer after the others, drawn over them: <see cref="NewLayerName"/>, or that and the
    /// first number after it no layer is called, under an identity no layer of the list has had.
    /// </summary>
    /// <returns>The layer added.</returns>
    public SortingLayer Add()
    {
        var added = new SortingLayer(_next++, Free(NewLayerName, null));
        _layers.Add(added);
        return added;
    }

    /// <summary>Takes a layer away — never Default; a sprite on it is drawn on Default.</summary>
    /// <returns>Whether there was such a layer to take away.</returns>
    public bool Remove(uint id)
    {
        int at = _layers.FindIndex(layer => layer.Id == id);
        if (at <= 0)
        {
            return false;
        }

        _layers.RemoveAt(at);
        return true;
    }

    /// <summary>
    /// Calls a layer <paramref name="name"/>, trimmed, and the first number after it no other layer
    /// is called where one is called that; a name of nothing but spaces leaves it as it was, and so
    /// does Default's, which is always Default.
    /// </summary>
    /// <returns>What it is called now, or null for a layer there is not.</returns>
    public string? Rename(uint id, string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        string trimmed = name.Trim();
        int at = _layers.FindIndex(layer => layer.Id == id);
        if (at < 0)
        {
            return null;
        }

        if (at > 0 && trimmed.Length > 0 && trimmed != _layers[at].Name)
        {
            _layers[at] = _layers[at] with { Name = Free(trimmed, id) };
        }

        return _layers[at].Name;
    }

    /// <summary>
    /// Moves a layer to <paramref name="to"/> in the list, drawn over those before it there; never
    /// Default, and never above it, which stays first.
    /// </summary>
    /// <returns>Whether it moved.</returns>
    public bool Move(uint id, int to)
    {
        int at = _layers.FindIndex(layer => layer.Id == id);
        if (at <= 0 || to < 1 || to >= _layers.Count || to == at)
        {
            return false;
        }

        SortingLayer moved = _layers[at];
        _layers.RemoveAt(at);
        _layers.Insert(to, moved);
        return true;
    }

    private string Free(string name, uint? except)
    {
        string attempt = name;
        for (int number = 2; _layers.Exists(layer => layer.Id != except && layer.Name == attempt); number++)
        {
            attempt = string.Create(CultureInfo.InvariantCulture, $"{name} {number}");
        }

        return attempt;
    }
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Sorts sprites by the game's sorting layers from the next frame drawn: what the editor tells
    /// the world as Project Settings changes them, and a game as it starts.
    /// </summary>
    /// <exception cref="AbyssException">The engine cannot use the list, saying why; it keeps the one it had.</exception>
    public void UseSortingLayers(SortingLayers layers)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(layers);

        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_sprite_use_sorting_layers(_handle, layers.ToJson()), nameof(AbyssFfi.abyss_sprite_use_sorting_layers));
    }

    /// <summary>
    /// The identity of the game's sorting layer called <paramref name="name"/>, which a sprite's
    /// <c>SortingOrder</c> keeps in its <c>layer</c>; null where the list has none so called.
    /// </summary>
    public uint? SortingLayerNamed(string name)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(name);

        uint layer;
        byte found;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_sprite_sorting_layer_named(_handle, name, &layer, &found), nameof(AbyssFfi.abyss_sprite_sorting_layer_named));
        return found != 0 ? layer : null;
    }
}
