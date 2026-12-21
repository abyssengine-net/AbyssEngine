using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What the editor does to a Terrain's file from its Inspector: makes its ground another Resolution,
/// puts another tool's heights in and takes its own out, and takes a layer's weights away with the
/// layer. Each is one step of the undo, the file written as it is done (<see cref="TerrainFileChange"/>).
/// </summary>
/// <remarks>
/// <para>
/// The file is kept beside the Terrain's scene, under its name, and made the first time one of these
/// is done to a Terrain naming none, which comes to name it in the same step; see
/// <see cref="World.WriteTerrain"/>. Not while the game plays: what Stop puts back is the scene, not
/// the file, and the two would differ.
/// </para>
/// <para>
/// A Terrain's Resolution is in its file, not in the scene, so it is read from the world and kept
/// here by the Terrain and the file it names, and read again after anything is written.
/// </para>
/// </remarks>
public sealed class TerrainEditing
{
    /// <summary>The resolutions a terrain may have, samples a side: a power of two and one, so its patches meet.</summary>
    public static IReadOnlyList<int> Resolutions { get; } = [129, 257, 513, 1025, 2049];

    /// <summary>What the log says what it says of Terrains under.</summary>
    private const string LogSource = "terrain";

    private readonly EditorViewModel _editor;
    private readonly IEngineGateway _engine;

    /// <summary>The resolution of each Terrain read, by it and the file it names.</summary>
    private readonly ConcurrentDictionary<(ulong Entity, AssetGuid File), int> _resolutions = new();

    /// <summary>Each Terrain whose resolution has been asked for, by it and the file it names.</summary>
    private readonly ConcurrentDictionary<(ulong Entity, AssetGuid File), bool> _asked = new();

    internal TerrainEditing(EditorViewModel editor, IEngineGateway engine)
    {
        _editor = editor;
        _engine = engine;
    }

    /// <summary>
    /// How many samples a side the Terrain on <paramref name="entity"/>, naming <paramref name="file"/>,
    /// has: null until the world has said, asked the first time, and for one whose file cannot be read.
    /// Interface thread.
    /// </summary>
    public int? ResolutionOf(ulong entity, AssetGuid file)
    {
        if (_resolutions.TryGetValue((entity, file), out int known))
        {
            return known;
        }

        if (entity != 0 && _asked.TryAdd((entity, file), true))
        {
            _engine.Post(world =>
            {
                try
                {
                    _resolutions[(entity, file)] = world.TerrainResolution(entity);
                }
                catch (AbyssException)
                {
                    // Its file cannot be read, which the log said as the world first read it.
                }
            });
        }

        return null;
    }

    /// <summary>Makes the ground of each Terrain of <paramref name="entities"/> <paramref name="resolution"/> samples a side, keeping its shape, as one step of the undo.</summary>
    public void SetResolution(IReadOnlyList<ulong> entities, int resolution)
    {
        ArgumentNullException.ThrowIfNull(entities);
        if (!Resolutions.Contains(resolution))
        {
            throw new ArgumentOutOfRangeException(nameof(resolution), resolution, "A terrain is 129, 257, 513, 1025 or 2049 samples a side.");
        }

        Write(entities, $"Terrain Resolution to {resolution}", (world, entity) =>
            world.TerrainResolution(entity) == resolution ? null : world.TerrainResampled(entity, resolution));
    }

    /// <summary>
    /// Gives each Terrain of <paramref name="entities"/> the heights in <paramref name="file"/>, another
    /// tool's - a 16-bit grayscale PNG, or raw 16-bit heights (<c>.raw</c>, <c>.r16</c>) - as one step of
    /// the undo; a terrain of another resolution is made the file's.
    /// </summary>
    public void ImportHeights(IReadOnlyList<ulong> entities, string file)
    {
        ArgumentNullException.ThrowIfNull(entities);
        ArgumentException.ThrowIfNullOrEmpty(file);
        byte[] bytes;
        try
        {
            bytes = System.IO.File.ReadAllBytes(file);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            _editor.Say($"{Path.GetFileName(file)} could not be read: {refused.Message}");
            return;
        }

        TerrainHeightsFormat format = FormatOf(file);
        Write(entities, $"Terrain heights from {Path.GetFileName(file)}", (world, entity) => world.TerrainWithHeights(entity, bytes, format));
    }

    /// <summary>
    /// Writes the heights of the Terrain on <paramref name="entity"/> to <paramref name="file"/>, for
    /// another tool: a 16-bit grayscale PNG for <c>.png</c>, raw 16-bit heights otherwise.
    /// </summary>
    public void ExportHeights(ulong entity, string file)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        TerrainHeightsFormat format = FormatOf(file);
        _engine.Post(world =>
        {
            try
            {
                System.IO.File.WriteAllBytes(file, world.TerrainHeights(_editor.Now(entity), format));
                Log.Write(LogSeverity.Info, LogSource, $"its heights written to {file}");
            }
            catch (Exception refused) when (refused is AbyssException or IOException or UnauthorizedAccessException)
            {
                Log.Write(LogSeverity.Warning, LogSource, $"its heights could not be written to {file}: {refused.Message}");
            }
        });
    }

    /// <summary>
    /// Takes layer <paramref name="layer"/> away from each Terrain of <paramref name="entities"/> that
    /// has it, its weights out of the Terrain's file with it, the rest moving down a place, as one step
    /// of the undo.
    /// </summary>
    public void RemoveLayer(IReadOnlyList<ulong> entities, int layer)
    {
        ArgumentNullException.ThrowIfNull(entities);
        ArgumentOutOfRangeException.ThrowIfNegative(layer);
        string name = $"Layer {layer + 1} taken from its layers";
        if (Refused())
        {
            return;
        }

        ulong[] each = [.. entities];
        _engine.Post(world =>
        {
            List<Change> changes = [];
            foreach (ulong picked in each)
            {
                ulong entity = _editor.Now(picked);
                if (world.TerrainComponent() is not { } component || !world.ComponentsOf(entity).Contains(component)
                    || !world.ChoicesIn(entity, component).TryGetValue(TerrainEditor.Layers, out string? before)
                    || Without(before, layer) is not { } after)
                {
                    continue;
                }

                // The weights first, while the layer is still there to say whose they are.
                if (!world.TerrainFile(entity).IsNone)
                {
                    if (world.WriteTerrain(entity, () => world.TerrainWithoutLayer(entity, layer), out string? why) is not { } written)
                    {
                        Log.Write(LogSeverity.Warning, LogSource, $"{world.EntityName(entity) ?? "A Terrain"} keeps its layer {layer + 1}: {why}");
                        continue;
                    }

                    changes.AddRange(Steps(written, name));
                }

                world.SetChoice(entity, component, TerrainEditor.Layers, after);
                changes.Add(new ChoiceChange(entity, component, TerrainEditor.Layers, before, after, name));
            }

            Done(changes, name);
        });
        _editor.RequestCapture();
    }

    /// <summary>Writes <paramref name="bytes"/>, a terrain's file, to <paramref name="path"/> and hands the world what was written: an undo's or a redo's. Engine thread.</summary>
    internal void Rewrite(World world, string path, byte[] bytes)
    {
        try
        {
            world.RewriteTerrain(path, bytes);
        }
        catch (Exception refused) when (refused is AbyssException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            Log.Write(LogSeverity.Warning, LogSource, $"{path} could not be written: {refused.Message}");
        }

        Forget();
    }

    /// <summary>What a heights file of <paramref name="file"/>'s name holds: a PNG for <c>.png</c>, raw heights otherwise.</summary>
    internal static TerrainHeightsFormat FormatOf(string file) =>
        Path.GetExtension(file).Equals(".png", StringComparison.OrdinalIgnoreCase) ? TerrainHeightsFormat.Png : TerrainHeightsFormat.Raw;

    /// <summary>The layers <paramref name="value"/> lists without the one at <paramref name="layer"/>, written as the engine keeps them; null where it lists none there.</summary>
    internal static string? Without(string value, int layer)
    {
        try
        {
            if (JsonNode.Parse(value) is not JsonArray listed || layer >= listed.Count)
            {
                return null;
            }

            listed.RemoveAt(layer);
            return listed.Count == 0 ? "null" : listed.ToJsonString();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes the file of each Terrain of <paramref name="entities"/> as <paramref name="make"/> makes it,
    /// nothing for one it makes nothing of, as one step of the undo called <paramref name="name"/>.
    /// </summary>
    private void Write(IReadOnlyList<ulong> entities, string name, Func<World, ulong, byte[]?> make)
    {
        if (Refused())
        {
            return;
        }

        ulong[] each = [.. entities];
        _engine.Post(world =>
        {
            List<Change> changes = [];
            foreach (ulong picked in each)
            {
                ulong entity = _editor.Now(picked);
                byte[]? made;
                try
                {
                    made = make(world, entity);
                }
                catch (AbyssException refused)
                {
                    Log.Write(LogSeverity.Warning, LogSource, $"{name} was not done to {world.EntityName(entity) ?? "a Terrain"}: {refused.Message}");
                    continue;
                }

                if (made is null)
                {
                    continue;
                }

                if (world.WriteTerrain(entity, () => made, out string? why) is { } written)
                {
                    changes.AddRange(Steps(written, name));
                }
                else
                {
                    Log.Write(LogSeverity.Warning, LogSource, $"{name} was not done to {world.EntityName(entity) ?? "a Terrain"}: {why}");
                }
            }

            Done(changes, name);
        });
        _editor.RequestCapture();
    }

    /// <summary>
    /// The steps of the undo a write was: the file as it was and is, and the Terrain's naming of it
    /// where it came to name it then.
    /// </summary>
    internal static IEnumerable<Change> Steps(TerrainWrite written, string name)
    {
        yield return new TerrainFileChange(written.Path, written.Before, written.After, name);
        if (written.Was is { } was)
        {
            FieldEdit Half(int at, ulong value) => new(written.Entity, written.Component, written.Data + at, FieldKind.U64, FieldValue.Whole(value));
            yield return new FieldsChange(
                [Half(0, was.Id.Low), Half(8, was.Id.High)],
                [Half(0, written.File.Id.Low), Half(8, written.File.Id.High)],
                name);
        }
    }

    /// <summary>Makes <paramref name="changes"/> one step of the undo, and forgets each resolution read. Engine thread.</summary>
    private void Done(List<Change> changes, string name)
    {
        Forget();
        if (changes.Count > 0)
        {
            _editor.DoneOnEngine(changes.Count == 1 ? changes[0] : new ManyChange(changes, name));
        }
    }

    /// <summary>Forgets each resolution read, to be read again: a file was written.</summary>
    private void Forget()
    {
        _resolutions.Clear();
        _asked.Clear();
    }

    /// <summary>Whether a terrain's file is not to be written now: while the game plays, or nothing may be changed; said in the status line.</summary>
    private bool Refused()
    {
        if (_editor.Play.IsPlaying)
        {
            _editor.Say("Stop the game first: a terrain's file is not changed while it plays");
            return true;
        }

        return _editor.Refused();
    }
}
