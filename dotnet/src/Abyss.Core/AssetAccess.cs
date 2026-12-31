namespace Abyss.Core;

/// <summary>
/// What a running system can do with the world's assets: load, create, copy, change and release them,
/// through <see cref="SystemContext.Assets"/>. A file is loaded by its key, which the build writes for
/// each addressable asset and shader (<c>Addresses.Pyramid</c>), or by its identity.
/// </summary>
/// <remarks>
/// It is only the asset half of a world. A system body never gets the world, since spawning mid-frame
/// would move the tables its chunks point into; an asset is in no table, so this is safe while systems
/// run, each call taking the world's asset lock. Giving an asset to an entity changes the entity, so
/// it is a command: <see cref="CommandBuffer.SetMesh(ulong, MeshId, MaterialId)"/> or
/// <see cref="CommandBuffer.SetMaterial(ulong, MaterialId)"/>.
/// </remarks>
public readonly struct AssetAccess
{
    private readonly World _world;

    internal AssetAccess(World world) => _world = world;

    /// <summary>Starts loading an image by its key - <c>Addresses.Icons.Coin</c> - found by its identity wherever it is, then by its address.</summary>
    /// <param name="image">The key the build wrote for an addressable image.</param>
    public ImageId LoadImage(ImageAddress image) => _world.LoadImage(image);

    /// <inheritdoc cref="World.LoadCubemap(ImageAddress)"/>
    public ImageId LoadCubemap(ImageAddress image) => _world.LoadCubemap(image);

    /// <inheritdoc cref="World.LoadVolume(ImageAddress)"/>
    public ImageId LoadVolume(ImageAddress image) => _world.LoadVolume(image);

    /// <summary>Starts loading a part of a model's mesh by its key - <c>Addresses.Models.Door.Meshes.Frame</c> - its model found by its identity wherever it is, then by its address.</summary>
    /// <param name="mesh">The key the build wrote for a mesh of an addressable model.</param>
    public MeshId LoadMesh(MeshAddress mesh) => _world.LoadMesh(mesh);

    /// <summary>Starts loading a material by its key - <c>Addresses.Materials.Test</c> - found by its identity wherever it is, then by its address.</summary>
    /// <param name="material">The key the build wrote for an addressable material.</param>
    public MaterialId LoadMaterial(MaterialAddress material) => _world.LoadMaterial(material);

    /// <inheritdoc cref="World.StateOf(ImageId)"/>
    public AssetState StateOf(ImageId image) => _world.StateOf(image);

    /// <inheritdoc cref="World.StateOf(MeshId)"/>
    public AssetState StateOf(MeshId mesh) => _world.StateOf(mesh);

    /// <inheritdoc cref="World.StateOf(MaterialId)"/>
    public AssetState StateOf(MaterialId material) => _world.StateOf(material);

    /// <inheritdoc cref="World.CreateMesh"/>
    public MeshId CreateMesh(in MeshData data) => _world.CreateMesh(in data);

    /// <inheritdoc cref="World.UpdateMesh"/>
    public void UpdateMesh(MeshId mesh, in MeshData data) => _world.UpdateMesh(mesh, in data);

    /// <inheritdoc cref="World.MeshRevision"/>
    public uint MeshRevision(MeshId mesh) => _world.MeshRevision(mesh);

    /// <inheritdoc cref="World.MeshByName"/>
    public MeshId? MeshByName(string name) => _world.MeshByName(name);

    /// <inheritdoc cref="World.MeshCarried"/>
    public MeshId? MeshCarried(ulong entity) => _world.MeshCarried(entity);

    /// <inheritdoc cref="World.MeshGeometry"/>
    public MeshGeometry? MeshGeometry(MeshId mesh) => _world.MeshGeometry(mesh);

    /// <inheritdoc cref="World.Baked"/>
    public byte[]? Baked(MeshId mesh, string baker) => _world.Baked(mesh, baker);

    /// <inheritdoc cref="World.CreateMaterial(MaterialSpec)"/>
    public MaterialId CreateMaterial(MaterialSpec spec) => _world.CreateMaterial(spec);

    /// <summary>Reads a shader by its key - <c>Shaders.Glow</c> - found by its identity wherever it is, then by its path in the shaders folder; see <see cref="World.LoadShader(string)"/>.</summary>
    /// <param name="shader">The key the build wrote for one of the game's shaders, or a package's.</param>
    public ShaderId LoadShader(ShaderAddress shader) => _world.LoadShader(shader);

    /// <inheritdoc cref="World.CreateMaterial(ShaderId)"/>
    public MaterialId CreateMaterial(ShaderId shader) => _world.CreateMaterial(shader);

    /// <inheritdoc cref="World.ShaderOf"/>
    public ShaderId? ShaderOf(MaterialId material) => _world.ShaderOf(material);

    /// <inheritdoc cref="World.LayoutOf(ShaderId)"/>
    public ShaderLayout LayoutOf(ShaderId shader) => _world.LayoutOf(shader);

    /// <inheritdoc cref="World.Set{T}"/>
    public void Set<T>(MaterialId material, ShaderParameter<T> parameter, T value)
        where T : unmanaged => _world.Set(material, parameter, value);

    /// <inheritdoc cref="World.Get{T}"/>
    public T Get<T>(MaterialId material, ShaderParameter<T> parameter)
        where T : unmanaged => _world.Get(material, parameter);

    /// <inheritdoc cref="World.SetTexture(MaterialId, ShaderTexture, ImageId?)"/>
    public void SetTexture(MaterialId material, ShaderTexture texture, ImageId? image) => _world.SetTexture(material, texture, image);

    /// <inheritdoc cref="World.SetFloat"/>
    public void SetFloat(MaterialId material, string name, float value) => _world.SetFloat(material, name, value);

    /// <inheritdoc cref="World.SetInt"/>
    public void SetInt(MaterialId material, string name, int value) => _world.SetInt(material, name, value);

    /// <inheritdoc cref="World.SetVector(MaterialId, string, System.Numerics.Vector4)"/>
    public void SetVector(MaterialId material, string name, System.Numerics.Vector4 value) => _world.SetVector(material, name, value);

    /// <inheritdoc cref="World.SetColor"/>
    public void SetColor(MaterialId material, string name, Color color) => _world.SetColor(material, name, color);

    /// <inheritdoc cref="World.SetMatrix"/>
    public void SetMatrix(MaterialId material, string name, System.Numerics.Matrix4x4 value) => _world.SetMatrix(material, name, value);

    /// <inheritdoc cref="World.GetFloat"/>
    public float GetFloat(MaterialId material, string name) => _world.GetFloat(material, name);

    /// <inheritdoc cref="World.GetVector"/>
    public System.Numerics.Vector4 GetVector(MaterialId material, string name) => _world.GetVector(material, name);

    /// <inheritdoc cref="World.GetColor"/>
    public Color GetColor(MaterialId material, string name) => _world.GetColor(material, name);

    /// <inheritdoc cref="World.SetTexture(MaterialId, string, ImageId?)"/>
    public void SetTexture(MaterialId material, string name, ImageId? image) => _world.SetTexture(material, name, image);

    /// <inheritdoc cref="World.SetAlphaMode"/>
    public void SetAlphaMode(MaterialId material, AlphaMode alpha) => _world.SetAlphaMode(material, alpha);

    /// <inheritdoc cref="World.AlphaModeOf"/>
    public AlphaMode AlphaModeOf(MaterialId material) => _world.AlphaModeOf(material);

    /// <inheritdoc cref="World.SetDoubleSided"/>
    public void SetDoubleSided(MaterialId material, bool on) => _world.SetDoubleSided(material, on);

    /// <inheritdoc cref="World.IsDoubleSided"/>
    public bool IsDoubleSided(MaterialId material) => _world.IsDoubleSided(material);

    /// <inheritdoc cref="World.CopyMaterial"/>
    public MaterialId CopyMaterial(MaterialId material) => _world.CopyMaterial(material);

    /// <inheritdoc cref="World.SpecOf"/>
    public MaterialSpec SpecOf(MaterialId material) => _world.SpecOf(material);

    /// <inheritdoc cref="World.UpdateMaterial"/>
    public void UpdateMaterial(MaterialId material, MaterialSpec spec) => _world.UpdateMaterial(material, spec);

    /// <inheritdoc cref="World.MeshOf"/>
    public (MeshId Mesh, MaterialId Material)? MeshOf(ulong entity) => _world.MeshOf(entity);

    /// <inheritdoc cref="World.MaterialOf"/>
    public MaterialId? MaterialOf(ulong entity) => _world.MaterialOf(entity);

    /// <inheritdoc cref="World.CreateImage"/>
    public ImageId CreateImage(int width, int height, ReadOnlySpan<byte> rgba, ImageColor color = ImageColor.Srgb) =>
        _world.CreateImage(width, height, rgba, color);

    /// <inheritdoc cref="World.CreateRenderTexture"/>
    public ImageId CreateRenderTexture(int width, int height, bool hdr = false, bool mipmaps = false) =>
        _world.CreateRenderTexture(width, height, hdr, mipmaps);

    /// <inheritdoc cref="World.UpdateImage"/>
    public void UpdateImage(ImageId image, int width, int height, ReadOnlySpan<byte> rgba) =>
        _world.UpdateImage(image, width, height, rgba);

    /// <inheritdoc cref="World.SetImageSampling"/>
    public void SetImageSampling(ImageId image, ImageSampling sampling) => _world.SetImageSampling(image, sampling);

    /// <inheritdoc cref="World.PixelsOf"/>
    public ImagePixels PixelsOf(ImageId image) => _world.PixelsOf(image);

    /// <inheritdoc cref="World.Release(MeshId)"/>
    public void Release(MeshId mesh) => _world.Release(mesh);

    /// <inheritdoc cref="World.Release(MaterialId)"/>
    public void Release(MaterialId material) => _world.Release(material);

    /// <inheritdoc cref="World.Release(ImageId)"/>
    public void Release(ImageId image) => _world.Release(image);

    /// <inheritdoc cref="World.Release(ShaderId)"/>
    public void Release(ShaderId shader) => _world.Release(shader);

    /// <summary>Starts loading a prefab or a model by its key - <c>Addresses.Pyramid</c> - found by its identity wherever it is, then by its address.</summary>
    /// <param name="prefab">The key the build wrote for an addressable prefab or model.</param>
    public PrefabId LoadPrefab(PrefabAddress prefab) => _world.LoadPrefab(prefab);

    /// <inheritdoc cref="World.LoadPrefab(PrefabRef)"/>
    public PrefabId LoadPrefab(PrefabRef prefab) => _world.LoadPrefab(prefab);

    /// <inheritdoc cref="World.Data{T}(AssetRef{T})"/>
    public T Data<T>(AssetRef<T> asset)
        where T : unmanaged => _world.Data(asset);

    /// <inheritdoc cref="World.TryData{T}(AssetRef{T}, out T)"/>
    public bool TryData<T>(AssetRef<T> asset, out T value)
        where T : unmanaged => _world.TryData(asset, out value);

    /// <inheritdoc cref="World.Data{T}(DataAddress{T})"/>
    public T Data<T>(DataAddress<T> key)
        where T : unmanaged => _world.Data(key);

    /// <inheritdoc cref="World.TryData{T}(DataAddress{T}, out T)"/>
    public bool TryData<T>(DataAddress<T> key, out T value)
        where T : unmanaged => _world.TryData(key, out value);

    /// <summary>Starts loading every addressable prefab and model carrying a label, by the label's name the build wrote - <c>Labels.Animals</c>; see <see cref="World.LoadPrefabs(LabelName)"/>.</summary>
    /// <param name="label">The label.</param>
    public IReadOnlyList<PrefabId> LoadPrefabs(LabelName label) => _world.LoadPrefabs(label);

    /// <inheritdoc cref="World.LoadPrefab(AssetGuid)"/>
    public PrefabId LoadPrefab(AssetGuid prefab) => _world.LoadPrefab(prefab);

    /// <inheritdoc cref="World.StateOf(PrefabId)"/>
    public AssetState StateOf(PrefabId prefab) => _world.StateOf(prefab);

    /// <inheritdoc cref="World.Release(PrefabId)"/>
    public void Release(PrefabId prefab) => _world.Release(prefab);

    /// <summary>Starts loading a clip by its key - a model's, <c>Addresses.Fox.Walk</c>, or a clip file's - found by its identity wherever it is, then by its address.</summary>
    /// <param name="clip">The key the build wrote for a clip of an addressable model, or an addressable clip file.</param>
    public ClipId LoadClip(ClipAddress clip) => _world.LoadClip(clip);

    /// <inheritdoc cref="World.StateOf(ClipId)"/>
    public AssetState StateOf(ClipId clip) => _world.StateOf(clip);

    /// <inheritdoc cref="World.Release(ClipId)"/>
    public void Release(ClipId clip) => _world.Release(clip);

    /// <summary>Starts loading a sound clip by its key - <c>Addresses.Audio.Hit</c> - found by its identity wherever it is, then by its address.</summary>
    /// <param name="clip">The key the build wrote for an addressable sound.</param>
    public AudioClipId LoadAudioClip(AudioAddress clip) => _world.LoadAudioClip(clip);

    /// <inheritdoc cref="World.LoadAudioClip(AudioClipRef)"/>
    public AudioClipId LoadAudioClip(AudioClipRef clip) => _world.LoadAudioClip(clip);

    /// <inheritdoc cref="World.StateOf(AudioClipId)"/>
    public AssetState StateOf(AudioClipId clip) => _world.StateOf(clip);

    /// <inheritdoc cref="World.Release(AudioClipId)"/>
    public void Release(AudioClipId clip) => _world.Release(clip);
}
