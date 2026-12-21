using System.Buffers.Binary;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A terrain's file as the editor wrote it: the Terrain's entity, the file by its path under the
/// assets, what it held before and holds now, and the Terrain as it was and is where it came to name
/// the file then.
/// </summary>
/// <param name="Entity">The Terrain's entity.</param>
/// <param name="Path">The file, under the assets, with forward slashes.</param>
/// <param name="File">The file.</param>
/// <param name="Before">What the file held while the Terrain named it, or null where it named none, or another.</param>
/// <param name="After">What it holds now.</param>
/// <param name="Component">The engine's Terrain.</param>
/// <param name="Data">Where in the Terrain the file it names is: its identity's low half, then its high.</param>
/// <param name="Was">What the Terrain named before it came to name the file; null where it named it already.</param>
internal sealed record TerrainWrite(ulong Entity, string Path, FileRef File, byte[]? Before, byte[] After, ComponentId Component, int Data, FileRef? Was);

/// <remarks>
/// <para>
/// A terrain's file, as the editor writes it: kept beside the terrain's scene, in a folder named after
/// the scene, under the terrain's name (<c>scenes/Level1/Ground.abyterrain</c>), as a baked navmesh is;
/// rewritten in place after, so it keeps its identity, unless another Terrain names it too, when this
/// one is given a file of its own. Each write hands the world what was written, so every Terrain naming
/// it is drawn and read as written at once.
/// </para>
/// </remarks>
public sealed partial class World
{
    /// <summary>The engine's Terrain, once looked for.</summary>
    private ComponentId? _terrain;

    /// <summary>Whether the engine's Terrain has been looked for.</summary>
    private bool _terrainSought;

    /// <summary>The engine's Terrain: none in a world with no Terrains, one built without 3D.</summary>
    internal ComponentId? TerrainComponent()
    {
        if (!_terrainSought)
        {
            _terrain = ComponentByName("Terrain");
            _terrainSought = true;
        }

        return _terrain;
    }

    /// <summary>The file the Terrain on <paramref name="entity"/> names, <see cref="FileRef.None"/> for none.</summary>
    /// <exception cref="InvalidOperationException">The world has no Terrains, or the entity carries none.</exception>
    internal FileRef TerrainFile(ulong entity)
    {
        (ComponentId component, ComponentLayout layout, ComponentField data) = TerrainLayout();
        if (!ComponentsOf(entity).Contains(component))
        {
            throw new InvalidOperationException("It carries no Terrain.");
        }

        var held = new byte[layout.Size];
        ReadComponent(entity, component, held);
        return FileIn(held, data);
    }

    /// <summary>
    /// Writes the file of the Terrain on <paramref name="entity"/> as <paramref name="make"/> makes it
    /// from the terrain as it is, hands the world what it wrote, and has the Terrain name it where it
    /// named another or none; see the type's notes. Engine thread.
    /// </summary>
    /// <returns>What was written; null, with <paramref name="why"/>, where nothing could be.</returns>
    internal TerrainWrite? WriteTerrain(ulong entity, Func<byte[]> make, out string? why)
    {
        ArgumentNullException.ThrowIfNull(make);
        why = null;
        (ComponentId component, ComponentLayout layout, ComponentField data) = TerrainLayout();
        if (!ComponentsOf(entity).Contains(component))
        {
            why = "it carries no Terrain.";
            return null;
        }

        var before = new byte[layout.Size];
        ReadComponent(entity, component, before);
        FileRef named = FileIn(before, data);
        if (TerrainPathFor(entity, named, out why) is not { } path)
        {
            return null;
        }

        byte[] after;
        try
        {
            after = make();
        }
        catch (AbyssException refused)
        {
            why = refused.Message;
            return null;
        }

        AssetDatabase assets = SceneLoader.Database;
        string full = System.IO.Path.Combine(assets.Root, path);
        byte[]? held = !named.IsNone && assets.PathOf(named.Id) == path && System.IO.File.Exists(full) ? System.IO.File.ReadAllBytes(full) : null;
        FileRef file = SaveAssetFile(path, after);
        HoldTerrain(file, after);

        if (file != named)
        {
            NameTerrainFile(entity, component, data.Offset, file);
        }

        return new TerrainWrite(entity, path, file, held, after, component, data.Offset, file != named ? named : null);
    }

    /// <summary>
    /// Gives the Terrain on <paramref name="entity"/> a file of its own for a brush to change in place,
    /// where it names none or one another Terrain names too: its terrain as it is, written as
    /// <see cref="WriteTerrain"/> writes one. Engine thread.
    /// </summary>
    /// <param name="entity">The Terrain's entity.</param>
    /// <param name="written">What was written; null where it named a file of its own already.</param>
    /// <param name="why">Why it can have none, where it cannot.</param>
    /// <returns>The file it names now, under the assets; null where it can have none.</returns>
    internal string? OwnTerrainFile(ulong entity, out TerrainWrite? written, out string? why)
    {
        written = null;
        if (TerrainComponent() is not { } component || !ComponentsOf(entity).Contains(component))
        {
            why = "it carries no Terrain.";
            return null;
        }

        FileRef named = TerrainFile(entity);
        if (TerrainPathFor(entity, named, out why) is not { } path)
        {
            return null;
        }

        if (!named.IsNone && SceneLoader.Database.PathOf(named.Id) == path)
        {
            return path;
        }

        written = WriteTerrain(entity, () => TerrainResampled(entity, TerrainResolution(entity)), out why);
        return written?.Path;
    }

    /// <summary>
    /// Has the Terrain <paramref name="written"/> was written for name what it named before it came to
    /// name that file, where it did: a stroke given up on. The file is left as it is. Engine thread.
    /// </summary>
    internal void UnnameTerrainFile(TerrainWrite written)
    {
        ArgumentNullException.ThrowIfNull(written);
        if (written.Was is { } was)
        {
            NameTerrainFile(written.Entity, written.Component, written.Data, was);
        }
    }

    /// <summary>Has the Terrain on <paramref name="entity"/> name <paramref name="file"/>: the field alone, as a Terrain holds its layers too, which no write of its bytes reaches.</summary>
    private void NameTerrainFile(ulong entity, ComponentId component, int data, FileRef file)
    {
        Span<byte> naming = stackalloc byte[16];
        BinaryPrimitives.WriteUInt64LittleEndian(naming, file.Id.Low);
        BinaryPrimitives.WriteUInt64LittleEndian(naming[8..], file.Id.High);
        WriteComponent(entity, component, data, naming);
    }

    /// <summary>
    /// Writes <paramref name="bytes"/>, a terrain's file, to <paramref name="path"/> under the assets and
    /// hands the world what it wrote: what an undo of the editor's does. Engine thread.
    /// </summary>
    /// <exception cref="AbyssException">Bytes that are no terrain's file (<see cref="AbyssStatus.InvalidTerrain"/>).</exception>
    internal void RewriteTerrain(string path, ReadOnlySpan<byte> bytes) => HoldTerrain(SaveAssetFile(path, bytes), bytes);

    /// <summary>
    /// Where the file of the Terrain on <paramref name="entity"/>, naming <paramref name="named"/> now,
    /// is written, under the assets; null, and why, where it cannot be.
    /// </summary>
    internal string? TerrainPathFor(ulong entity, FileRef named, out string? why)
    {
        why = null;
        AssetDatabase assets = SceneLoader.Database;
        if (assets.Root.Length == 0)
        {
            why = "no project is open, whose assets its file would be among.";
            return null;
        }

        // The file it names already, where no other Terrain names it too, so it keeps its identity.
        List<(ulong Entity, FileRef File)> others = [.. TerrainsNamed().Where(other => other.Entity != entity)];
        if (!named.IsNone && assets.PathOf(named.Id) is { } kept
            && kept.EndsWith(TerrainExtension, StringComparison.OrdinalIgnoreCase)
            && !others.Any(other => other.File == named))
        {
            return kept;
        }

        string scene = ScenePath(SceneOf(entity));
        if (scene.Length == 0)
        {
            why = "its scene was never saved, and its file is kept beside it: save the scene first.";
            return null;
        }

        string relative = System.IO.Path.IsPathRooted(scene) ? System.IO.Path.GetRelativePath(assets.Root, scene) : scene;
        relative = relative.Replace('\\', '/');
        if (relative.StartsWith("../", StringComparison.Ordinal) || System.IO.Path.IsPathRooted(relative))
        {
            why = "its scene is not among the project's assets, and its file is kept beside it.";
            return null;
        }

        HashSet<string> taken = new(
            others.Where(other => !other.File.IsNone).Select(other => assets.PathOf(other.File.Id)).OfType<string>(),
            StringComparer.OrdinalIgnoreCase);
        string folder = relative[..^System.IO.Path.GetExtension(relative).Length];
        string name = TerrainFileName(EntityName(entity));
        string path = $"{folder}/{name}{TerrainExtension}";
        for (int count = 2; taken.Contains(path); count++)
        {
            path = $"{folder}/{name} {count}{TerrainExtension}";
        }

        return path;
    }

    /// <summary>Every Terrain of the world, with the file it names.</summary>
    private List<(ulong Entity, FileRef File)> TerrainsNamed()
    {
        (ComponentId component, ComponentLayout layout, ComponentField data) = TerrainLayout();
        List<(ulong, FileRef)> found = [];
        var held = new byte[layout.Size];
        using Query query = CreateQuery(layout.Read());
        foreach (Chunk chunk in query.Resolve())
        {
            foreach (ulong entity in chunk.Entities)
            {
                ReadComponent(entity, component, held);
                found.Add((entity, FileIn(held, data)));
            }
        }

        return found;
    }

    /// <summary>The engine's Terrain, its layout, and the field naming its file.</summary>
    /// <exception cref="InvalidOperationException">The world has no Terrains.</exception>
    private (ComponentId Component, ComponentLayout Layout, ComponentField Data) TerrainLayout()
    {
        if (TerrainComponent() is not { } component || LayoutOf(component) is not { } layout)
        {
            throw new InvalidOperationException("This world has no Terrains: the engine was built without 3D.");
        }

        foreach (ComponentField field in layout.Fields)
        {
            if (field.Name == "data" && field.Kind == FieldKind.U64 && field.Count == 2)
            {
                return (component, layout, field);
            }
        }

        throw new InvalidOperationException("The engine's Terrain names no file.");
    }

    /// <summary>The file a Terrain's bytes name: its identity's low half, then its high, as the engine keeps it.</summary>
    private static FileRef FileIn(ReadOnlySpan<byte> terrain, ComponentField data) =>
        new(AssetGuid.FromHalves(
            BinaryPrimitives.ReadUInt64LittleEndian(terrain[data.Offset..]),
            BinaryPrimitives.ReadUInt64LittleEndian(terrain[(data.Offset + 8)..])));

    /// <summary>A terrain's name as a file's: what a file's name may not hold made <c>_</c>, and Terrain for nothing.</summary>
    private static string TerrainFileName(string? name)
    {
        char[] refused = System.IO.Path.GetInvalidFileNameChars();
        string file = new([.. (name ?? string.Empty).Select(letter => Array.IndexOf(refused, letter) >= 0 ? '_' : letter)]);
        return file.Trim().Length > 0 ? file.Trim() : "Terrain";
    }
}
