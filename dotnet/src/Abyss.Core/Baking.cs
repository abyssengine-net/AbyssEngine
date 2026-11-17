using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// What a package works out of one mesh of a model as the editor imports it — the shapes a Mesh
/// Collider 3D is made of — kept beside the import and packed with the model, so a game has it
/// rather than working it out as it starts. Null for nothing of that mesh.
/// </summary>
/// <remarks>Run on a thread of its own, never the engine's; it must not touch a world.</remarks>
/// <param name="geometry">The mesh's corners and triangles, as the import holds them.</param>
public delegate byte[]? MeshBaker(MeshGeometry geometry);

/// <summary>A baker, as the editor knows it; see <see cref="Schedule.BakeInEditor"/>.</summary>
/// <param name="Name">Its name, what a model's sidecar ticks it by: <c>abyss.physics3d</c>.</param>
/// <param name="Title">What its tick is called in a model's import settings: <c>Physics 3D</c>.</param>
/// <param name="Version">What it bakes as: a change bakes every model ticked for it again.</param>
public sealed record BakerInfo(string Name, string Title, string Version);

/// <summary>A model a plugin asked to be baked as the editor added something made of it: the model's path and the baker's name.</summary>
public sealed record BakeWanted(string Model, string Baker);

/// <summary>What one baker made of a model.</summary>
/// <param name="Baker">The baker's name.</param>
/// <param name="Version">The version it baked as.</param>
/// <param name="Meshes">How many of the model's meshes it baked.</param>
/// <param name="Problem">What went wrong, or null.</param>
public sealed record BakedBy(string Baker, string Version, int Meshes, string? Problem);

/// <summary>What baking a model made: its import, and what each baker made of it.</summary>
public sealed record BakeLanded(string Artifact, IReadOnlyList<BakedBy> Bakers);

/// <summary>
/// What a baker made of a model's meshes, as a file of the cache and an entry of a pack keep it:
/// each mesh's bytes by its label, as the baker gave them.
/// </summary>
/// <remarks>
/// Little-endian: <c>ABKD</c>, the version, how many meshes, then each mesh's label — its length
/// in bytes and its UTF-8 — and its bytes, their length first.
/// </remarks>
public static class BakedModel
{
    /// <summary>The version this build writes and reads.</summary>
    public const uint Version = 1;

    private static ReadOnlySpan<byte> Magic => "ABKD"u8;

    /// <summary>The file or entry of <paramref name="meshes"/>, each a label and its bytes.</summary>
    public static byte[] Write(IReadOnlyList<(string Label, byte[] Bytes)> meshes)
    {
        ArgumentNullException.ThrowIfNull(meshes);

        using var written = new MemoryStream();
        written.Write(Magic);
        Put(written, Version);
        Put(written, (uint)meshes.Count);
        foreach ((string label, byte[] bytes) in meshes)
        {
            byte[] named = Encoding.UTF8.GetBytes(label);
            Put(written, (uint)named.Length);
            written.Write(named);
            Put(written, (uint)bytes.Length);
            written.Write(bytes);
        }

        return written.ToArray();
    }

    private static void Put(MemoryStream written, uint value)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(number, value);
        written.Write(number);
    }

    /// <summary>Each mesh's bytes by its label; null for bytes that are not one this build reads.</summary>
    public static IReadOnlyDictionary<string, byte[]>? Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 12 || !bytes[..4].SequenceEqual(Magic) || BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]) != Version)
        {
            return null;
        }

        uint count = BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]);
        var meshes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        int at = 12;
        for (uint read = 0; read < count; read++)
        {
            if (!Take(bytes, ref at, out ReadOnlySpan<byte> label) || !Take(bytes, ref at, out ReadOnlySpan<byte> baked))
            {
                return null;
            }

            meshes[Encoding.UTF8.GetString(label)] = baked.ToArray();
        }

        return meshes;
    }

    /// <summary>The next run of bytes, its length first; false where the bytes end before it does.</summary>
    private static bool Take(ReadOnlySpan<byte> bytes, ref int at, out ReadOnlySpan<byte> taken)
    {
        taken = default;
        if (bytes.Length - at < 4)
        {
            return false;
        }

        uint length = BinaryPrimitives.ReadUInt32LittleEndian(bytes[at..]);
        at += 4;
        if (length > (uint)(bytes.Length - at))
        {
            return false;
        }

        taken = bytes.Slice(at, (int)length);
        at += (int)length;
        return true;
    }
}

/// <remarks>The bakers a schedule's plugins registered; see <see cref="BakeInEditor"/>.</remarks>
public sealed partial class Schedule
{
    private readonly List<string> _bakers = [];

    /// <summary>
    /// Has the editor bake each mesh of every model ticked for <paramref name="name"/> as the model is
    /// imported: <paramref name="bake"/> run on the mesh's corners and triangles, in the background,
    /// and what it gives kept beside the import and packed with the model, which a game reads with
    /// <see cref="World.Baked"/>. The model's import settings have a tick, <paramref name="title"/>,
    /// and <see cref="World.WantBaked"/> ticks it. For an <see cref="EditorOnlyAttribute"/> plugin's
    /// <see cref="IPlugin.Build"/>; let go of with this schedule.
    /// </summary>
    /// <param name="name">What the tick is kept as in a model's sidecar, and what the bake is found by: lowercase letters, digits, dots, dashes and underscores, as a package's id is.</param>
    /// <param name="title">What the tick is called in a model's import settings.</param>
    /// <param name="version">What it bakes as: a change bakes every ticked model again, as Jolt's version does a Mesh Collider 3D's.</param>
    /// <param name="bake">What it makes of one mesh, on a thread of its own.</param>
    /// <returns>This schedule, for chaining.</returns>
    /// <exception cref="ArgumentException">The name is not one a file can be called by.</exception>
    public Schedule BakeInEditor(string name, string title, string version, MeshBaker bake)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(title);
        ArgumentException.ThrowIfNullOrEmpty(version);
        ArgumentNullException.ThrowIfNull(bake);
        if (!World.IsBakerName(name))
        {
            throw new ArgumentException($"'{name}' is no baker's name: lowercase letters, digits, dots, dashes and underscores, as a package's id", nameof(name));
        }

        World.Bakes(new World.Baker(new BakerInfo(name, title, version), bake, this));
        _bakers.Add(name);
        return this;
    }

    /// <summary>Lets go of the bakers this schedule registered.</summary>
    private void ForgetBakers()
    {
        foreach (string name in _bakers)
        {
            World.ForgetBaker(name, this);
        }

        _bakers.Clear();
    }
}

/// <remarks>
/// What packages bake of models as the editor imports them, and what a game reads of it; see
/// <see cref="Schedule.BakeInEditor"/>.
/// </remarks>
public sealed partial class World
{
    private readonly Lock _baking = new();
    private readonly List<Baker> _bakerList = [];
    private readonly List<BakeWanted> _bakesWanted = [];
    private int _bakersVersion;

    // Under the assets' lock: each imported model's import, by its path, and what has been read of
    // each model's bakes, by its path and the baker, null for none.
    private readonly Dictionary<string, string> _imports = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Model, string Baker), IReadOnlyDictionary<string, byte[]>?> _baked = [];

    /// <summary>A number that changes as bakers are registered and let go of, for the editor to see they have.</summary>
    public int BakersVersion
    {
        get
        {
            lock (_baking)
            {
                return _bakersVersion;
            }
        }
    }

    /// <summary>How many models plugins have asked to be baked since the world was made; see <see cref="BakesWanted"/>.</summary>
    public int BakesWantedCount
    {
        get
        {
            lock (_baking)
            {
                return _bakesWanted.Count;
            }
        }
    }

    /// <summary>The bakers the plugins registered, as the editor knows them, in the order they were.</summary>
    public IReadOnlyList<BakerInfo> Bakers()
    {
        lock (_baking)
        {
            return [.. _bakerList.Select(baker => baker.Info)];
        }
    }

    /// <summary>
    /// Asks the editor to tick the model <paramref name="mesh"/> is a part of for
    /// <paramref name="baker"/>, which bakes it as it is imported: what a plugin does as a collider of
    /// the mesh is added. Nothing for a mesh of no model's — made by code, or a primitive — or one
    /// asked for already. Engine thread.
    /// </summary>
    public void WantBaked(MeshId mesh, string baker)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(baker);

        string path = PathOf(mesh);
        int hash = path.IndexOf('#', StringComparison.Ordinal);
        if (hash <= 0)
        {
            return;
        }

        var wanted = new BakeWanted(path[..hash], baker);
        lock (_baking)
        {
            if (!_bakesWanted.Contains(wanted))
            {
                _bakesWanted.Add(wanted);
            }
        }
    }

    /// <summary>The models plugins asked to be baked (<see cref="WantBaked"/>), from the <paramref name="from"/>th on: what the editor takes and ticks.</summary>
    public IReadOnlyList<BakeWanted> BakesWanted(int from)
    {
        lock (_baking)
        {
            return from >= _bakesWanted.Count ? [] : [.. _bakesWanted.Skip(Math.Max(0, from))];
        }
    }

    /// <summary>
    /// Bakes the imported model <paramref name="artifact"/> by each baker named, in the background:
    /// each of its meshes of triangles read out of the import and handed to the baker, and what it
    /// made written beside the import (<see cref="ModelImporter.BakedOf"/>); then
    /// <paramref name="done"/> told what each made, on that thread. A baker no plugin registered is
    /// left out. Engine thread.
    /// </summary>
    /// <param name="artifact">The model's import, its whole path.</param>
    /// <param name="bakers">The bakers' names.</param>
    /// <param name="done">Told what was baked, on the thread that baked it.</param>
    /// <returns>The bake, under way.</returns>
    public Task BakeModel(string artifact, IReadOnlyList<string> bakers, Action<BakeLanded> done)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(artifact);
        ArgumentNullException.ThrowIfNull(bakers);
        ArgumentNullException.ThrowIfNull(done);

        Baker[] chosen;
        lock (_baking)
        {
            chosen = [.. bakers.Select(name => _bakerList.Find(baker => baker.Info.Name == name)).OfType<Baker>()];
        }

        return Browser.OffFrame(() => done(Bake(artifact, chosen)));
    }

    /// <summary>
    /// What <paramref name="baker"/> baked of <paramref name="mesh"/> as the editor imported its model
    /// — from the packs mounted, in a built game, or from beside the model's import — as the baker
    /// gave it; null for a mesh of no model's, or one not baked.
    /// </summary>
    public byte[]? Baked(MeshId mesh, string baker)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(baker);

        lock (_assets)
        {
            string path = PathOf(mesh);
            int hash = path.IndexOf('#', StringComparison.Ordinal);
            if (hash <= 0)
            {
                return null;
            }

            (string Model, string Baker) key = (path[..hash], baker);
            if (!_baked.TryGetValue(key, out IReadOnlyDictionary<string, byte[]>? meshes))
            {
                meshes = ReadBaked(key.Model, baker);
                _baked[key] = meshes;
            }

            return meshes?.GetValueOrDefault(path[(hash + 1)..]);
        }
    }

    /// <summary>Lets go of what has been read of a model's bakes, which the editor has just baked again.</summary>
    /// <param name="model">The model, by its path under the asset root.</param>
    public void ForgetBaked(string model)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(model);

        lock (_assets)
        {
            ForgetBakedOf(model);
        }
    }

    /// <summary>Whether a baker can be called <paramref name="name"/>: a name a file and a pack's entry can carry.</summary>
    internal static bool IsBakerName(string name) => BakerName().IsMatch(name);

    /// <summary>Registers a baker, in place of one of the same name.</summary>
    internal void Bakes(Baker baker)
    {
        lock (_baking)
        {
            _bakerList.RemoveAll(held => held.Info.Name == baker.Info.Name);
            _bakerList.Add(baker);
            _bakersVersion++;
        }
    }

    /// <summary>Lets go of a baker <paramref name="by"/> registered, unless another has since.</summary>
    internal void ForgetBaker(string name, Schedule by)
    {
        lock (_baking)
        {
            if (_bakerList.RemoveAll(held => held.Info.Name == name && ReferenceEquals(held.By, by)) > 0)
            {
                _bakersVersion++;
            }
        }
    }

    /// <summary>Notes the model <paramref name="path"/>'s import, its bakes found beside it, what was read of them before let go of. Under the assets' lock.</summary>
    private void Imported(string path, string artifact)
    {
        _imports[path] = artifact;
        ForgetBakedOf(path);
    }

    private void ForgetBakedOf(string model)
    {
        foreach ((string Model, string Baker) key in _baked.Keys.Where(key => string.Equals(key.Model, model, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            _baked.Remove(key);
        }
    }

    /// <summary>A model's bakes by <paramref name="baker"/>: a pack's entry of them, or the file beside its import; null for none, or none this build reads.</summary>
    private IReadOnlyDictionary<string, byte[]>? ReadBaked(string model, string baker)
    {
        string name = model + Pack.ModelBakedLabel + baker;
        if (Packed(name) is ({ } pack, PackEntryKind.Baked))
        {
            return pack.Read(name) is { } packed ? BakedModel.Read(packed) : null;
        }

        if (!_imports.TryGetValue(model, out string? artifact))
        {
            return null;
        }

        try
        {
            string file = ModelImporter.BakedOf(artifact, baker);
            return File.Exists(file) ? BakedModel.Read(File.ReadAllBytes(file)) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, "assets", $"what {baker} baked of {model} could not be read, so it is worked out as the game plays: {error.Message}");
            return null;
        }
    }

    /// <summary>Each baker run on each of an import's meshes of triangles, and what it made written beside the import, whole.</summary>
    private static BakeLanded Bake(string artifact, IReadOnlyList<Baker> bakers)
    {
        List<(string Label, MeshGeometry Geometry)> meshes = [];
        try
        {
            foreach (ImportedMesh mesh in ModelImporter.Contents(artifact))
            {
                if (ModelImporter.GeometryOf(artifact, mesh.Label) is { } geometry)
                {
                    meshes.Add((mesh.Label, geometry));
                }
            }
        }
        catch (Exception error) when (error is AbyssException or IOException or UnauthorizedAccessException)
        {
            return new BakeLanded(artifact, [.. bakers.Select(baker => new BakedBy(baker.Info.Name, baker.Info.Version, 0, $"its import could not be read: {error.Message}"))]);
        }

        var made = new List<BakedBy>();
        foreach (Baker baker in bakers)
        {
            try
            {
                var baked = new List<(string Label, byte[] Bytes)>();
                foreach ((string label, MeshGeometry geometry) in meshes)
                {
                    if (baker.Bake(geometry) is { Length: > 0 } bytes)
                    {
                        baked.Add((label, bytes));
                    }
                }

                string file = ModelImporter.BakedOf(artifact, baker.Info.Name);
                string partial = file + ".partial";
                File.WriteAllBytes(partial, BakedModel.Write(baked));
                File.Move(partial, file, overwrite: true);
                made.Add(new BakedBy(baker.Info.Name, baker.Info.Version, baked.Count, null));
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                made.Add(new BakedBy(baker.Info.Name, baker.Info.Version, 0, error.Message));
            }
        }

        return new BakeLanded(artifact, made);
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]*$")]
    private static partial Regex BakerName();

    /// <summary>A baker a schedule's plugin registered: what the editor knows of it, what it makes of a mesh, and the schedule.</summary>
    internal sealed record Baker(BakerInfo Info, MeshBaker Bake, Schedule By);
}
