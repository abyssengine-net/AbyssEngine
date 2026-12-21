using System.Numerics;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Terrains, as a game reads their ground from its code: the height of an entity's <c>Terrain</c>'s
/// ground under a point, which way is up from it there, and which of its layers is most there, all in
/// the world.
/// </summary>
/// <remarks>
/// A terrain spreads along its entity's X and Z and rises along its Y, so a point is read along the
/// terrain's own Y, straight onto its ground below or above it; a point past its edge reads its edge.
/// Its heights are read from its file once and kept: the first read of a terrain may read its file,
/// and every read after it reads what is kept.
/// </remarks>
/// <param name="world">The world they are in.</param>
public readonly unsafe struct WorldTerrains(World world)
{
    /// <summary>
    /// The height in the world of the ground of the Terrain on an entity under
    /// <paramref name="point"/>: where a line along the terrain's own Y through the point meets it.
    /// </summary>
    /// <exception cref="AbyssException">
    /// The id packs no entity, the entity is gone, it carries no Terrain, or its file cannot be read
    /// (<see cref="AbyssStatus.InvalidTerrain"/>).
    /// </exception>
    public float HeightAt(ulong entity, Vector3 point)
    {
        float height;
        lock (world.TerrainsLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_terrains_height_at(world.CheckedHandle, entity, point.X, point.Y, point.Z, &height));
        }

        return height;
    }

    /// <summary>Which way is up from the ground of the Terrain on an entity under <paramref name="point"/>, in the world, a unit long.</summary>
    /// <exception cref="AbyssException">As <see cref="HeightAt"/> says.</exception>
    public Vector3 NormalAt(ulong entity, Vector3 point)
    {
        Vector3 normal;
        lock (world.TerrainsLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_terrains_normal_at(world.CheckedHandle, entity, point.X, point.Y, point.Z, (float*)&normal));
        }

        return normal;
    }

    /// <summary>
    /// Which of the Terrain on an entity's layers is most there under <paramref name="point"/>, the
    /// first 0: what a footstep or a wheel reads to sound or spray as the ground it is on.
    /// </summary>
    /// <exception cref="AbyssException">As <see cref="HeightAt"/> says.</exception>
    public int LayerAt(ulong entity, Vector3 point)
    {
        uint layer;
        lock (world.TerrainsLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_terrains_layer_at(world.CheckedHandle, entity, point.X, point.Y, point.Z, &layer));
        }

        return (int)layer;
    }
}

/// <summary>A file of heights other tools read and write, as the editor puts a terrain's heights in and takes them out.</summary>
internal enum TerrainHeightsFormat : uint
{
    /// <summary>A grayscale PNG, 16 bits a pixel; one of 8 bits, or in color, is read by its red.</summary>
    Png = 0,

    /// <summary>Raw 16-bit heights, little-endian, row by row: a square of them, no header.</summary>
    Raw = 1,
}

public sealed unsafe partial class World
{
    /// <summary>The extension of a terrain's file.</summary>
    internal const string TerrainExtension = ".abyterrain";

    /// <summary>What calls about Terrains take turns on: the assets', as reading a terrain may read its file among them.</summary>
    internal Lock TerrainsLock => _assets;

    /// <summary>Terrains, as a game reads their ground from its code; see <see cref="WorldTerrains"/>.</summary>
    public WorldTerrains Terrains => new(this);

    /// <summary>How many samples a side the Terrain on <paramref name="entity"/> has.</summary>
    /// <exception cref="AbyssException">As <see cref="WorldTerrains.HeightAt"/> says.</exception>
    internal int TerrainResolution(ulong entity)
    {
        uint resolution;
        lock (TerrainsLock)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_terrains_resolution(CheckedHandle, entity, &resolution));
        }

        return (int)resolution;
    }

    /// <summary>The file of the Terrain on <paramref name="entity"/> made <paramref name="resolution"/> samples a side, its ground keeping its shape.</summary>
    /// <exception cref="AbyssException">
    /// A resolution a terrain may not have (<see cref="AbyssStatus.InvalidTerrain"/>), or as
    /// <see cref="WorldTerrains.HeightAt"/> says.
    /// </exception>
    internal byte[] TerrainResampled(ulong entity, int resolution)
    {
        lock (TerrainsLock)
        {
            byte* made;
            ulong length;
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_terrains_resampled(CheckedHandle, entity, (uint)resolution, &made, &length));
            return new ReadOnlySpan<byte>(made, checked((int)length)).ToArray();
        }
    }

    /// <summary>The file of the Terrain on <paramref name="entity"/> with the heights <paramref name="file"/> holds in <paramref name="format"/> in place of its own.</summary>
    /// <exception cref="AbyssException">
    /// Bytes that are no heights in that format (<see cref="AbyssStatus.InvalidTerrain"/>), or as
    /// <see cref="WorldTerrains.HeightAt"/> says.
    /// </exception>
    internal byte[] TerrainWithHeights(ulong entity, ReadOnlySpan<byte> file, TerrainHeightsFormat format)
    {
        lock (TerrainsLock)
        {
            byte* made;
            ulong length;
            fixed (byte* bytes = file)
            {
                AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_terrains_with_heights(
                    CheckedHandle, entity, bytes, (ulong)file.Length, (uint)format, &made, &length));
            }

            return new ReadOnlySpan<byte>(made, checked((int)length)).ToArray();
        }
    }

    /// <summary>The heights of the Terrain on <paramref name="entity"/> as a file of <paramref name="format"/>, for another tool.</summary>
    /// <exception cref="AbyssException">As <see cref="WorldTerrains.HeightAt"/> says.</exception>
    internal byte[] TerrainHeights(ulong entity, TerrainHeightsFormat format)
    {
        lock (TerrainsLock)
        {
            byte* made;
            ulong length;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_terrains_heights(CheckedHandle, entity, (uint)format, &made, &length));
            return new ReadOnlySpan<byte>(made, checked((int)length)).ToArray();
        }
    }

    /// <summary>The file of the Terrain on <paramref name="entity"/> with layer <paramref name="layer"/> taken away, its weight given to the rest.</summary>
    /// <exception cref="AbyssException">
    /// A layer past the most a terrain blends (<see cref="AbyssStatus.InvalidTerrain"/>), or as
    /// <see cref="WorldTerrains.HeightAt"/> says.
    /// </exception>
    internal byte[] TerrainWithoutLayer(ulong entity, int layer)
    {
        lock (TerrainsLock)
        {
            byte* made;
            ulong length;
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_terrains_without_layer(CheckedHandle, entity, (uint)layer, &made, &length));
            return new ReadOnlySpan<byte>(made, checked((int)length)).ToArray();
        }
    }

    /// <summary>
    /// Hands the world <paramref name="bytes"/>, a terrain's file, as what <paramref name="file"/> holds,
    /// so every Terrain naming it is drawn and read as written, without reading it back: what the editor
    /// does as it writes the file.
    /// </summary>
    /// <exception cref="AbyssException">Bytes that are no terrain's file, or no file (<see cref="AbyssStatus.InvalidTerrain"/>).</exception>
    internal void HoldTerrain(FileRef file, ReadOnlySpan<byte> bytes)
    {
        lock (TerrainsLock)
        {
            fixed (byte* first = bytes)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_terrains_hold(CheckedHandle, file.Id.Low, file.Id.High, first, (ulong)bytes.Length));
            }
        }
    }
}
