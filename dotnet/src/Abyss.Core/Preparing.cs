using System.Numerics;
using Abyss.Native;

namespace Abyss.Core;

public sealed unsafe partial class World
{
    /// <summary>
    /// Starts preparing what the game will draw: each mesh with its material, and each of
    /// <paramref name="instances"/>, the top of a prefab's instance, drawn once where nobody sees it
    /// so what the GPU compiles to draw them is compiled before they are first seen. Gives the batch,
    /// which <see cref="IsPrepared"/> asks after. The instances are the engine's from then on, and
    /// despawned with what the meshes were drawn on once the batch is done. What a game awaits is
    /// <see cref="GameCode.Prepare"/>.
    /// </summary>
    /// <param name="draws">Each mesh, with the material it is drawn with.</param>
    /// <param name="instances">The top of each instance.</param>
    /// <exception cref="AbyssException">A mesh or a material is unknown, or an instance is not there; nothing is started then.</exception>
    public ulong Prepare(ReadOnlySpan<(MeshId Mesh, MaterialId Material)> draws, ReadOnlySpan<ulong> instances)
    {
        ThrowIfDisposed();

        var meshes = new ulong[draws.Length];
        var materials = new ulong[draws.Length];
        for (int i = 0; i < draws.Length; i++)
        {
            (meshes[i], materials[i]) = (draws[i].Mesh.Value, draws[i].Material.Value);
        }

        ulong batch;
        fixed (ulong* mesh = meshes)
        fixed (ulong* material = materials)
        fixed (ulong* root = instances)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_prepare(_handle, mesh, material, (uint)draws.Length, root, (uint)instances.Length, &batch),
                nameof(AbyssFfi.abyss_prepare));
        }

        RefreshVersion();
        return batch;
    }

    /// <summary>Whether batch <paramref name="batch"/> of <see cref="Prepare"/> is done; true for one never begun.</summary>
    public bool IsPrepared(ulong batch)
    {
        ThrowIfDisposed();

        uint done;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_prepared(_handle, batch, &done), nameof(AbyssFfi.abyss_prepared));
        return done != 0;
    }
}

public abstract partial class GameCode
{
    /// <summary>
    /// Draws what the game will draw once where nobody sees it (each mesh with its material, an instance
    /// of each prefab, each instance the game set up, their particles sent out) and waits until what the
    /// GPU compiles for them is compiled: what a game does while it loads, so nothing it draws later holds
    /// a frame up the first time it is seen. Each is waited for to load first; one that fails is passed over.
    /// </summary>
    /// <remarks>
    /// <para>
    /// On Windows, Linux and Android the engine compiles off the frame, and what is new shows a frame or
    /// two late. On macOS and in a browser it compiles on the frame, which waits: tens of milliseconds a
    /// pipeline, and in a browser seconds for one of Bevy's lit surface; a browser keeps what it compiled,
    /// so this spares a new player's first visit.
    /// </para>
    /// <para>
    /// What decides a pipeline includes how the camera draws, its fog among it: prepare once the cameras
    /// are set up as the game will draw with them, or what is prepared is compiled for another camera.
    /// </para>
    /// </remarks>
    /// <param name="draws">Each mesh, with the material it will be drawn with.</param>
    /// <param name="prefabs">Each prefab that will be instanced.</param>
    /// <param name="instances">The top of each instance the game made and set up as it will draw one, a material given its emitter say; the engine's from then on, and despawned once done.</param>
    public async Task Prepare(
        IEnumerable<(MeshId Mesh, MaterialId Material)>? draws = null,
        IEnumerable<PrefabId>? prefabs = null,
        IEnumerable<ulong>? instances = null)
    {
        List<(MeshId Mesh, MaterialId Material)> drawn = [];
        foreach ((MeshId mesh, MaterialId material) in draws ?? [])
        {
            // One a game made is not loaded, and is there all the same.
            if (await Loaded(mesh).ConfigureAwait(true) != AssetState.Failed
                && await Loaded(material).ConfigureAwait(true) != AssetState.Failed)
            {
                drawn.Add((mesh, material));
            }
        }

        List<ulong> tops = [.. instances ?? []];
        foreach (PrefabId prefab in prefabs ?? [])
        {
            if (await Loaded(prefab).ConfigureAwait(true) == AssetState.Loaded)
            {
                tops.Add(World.Instantiate(prefab, Vector3.Zero, Quaternion.Identity, scene: SceneId.None));
            }
        }

        ulong batch = World.Prepare([.. drawn], [.. tops]);
        await Until(() => World.IsPrepared(batch)).ConfigureAwait(true);
    }
}
