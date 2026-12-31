using System.Numerics;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A mesh an importer makes (<see cref="ImportContext.AddMesh"/>): its corners, the triangles between
/// them, and what else each corner holds - its normal, worked out where none is given, its texture
/// coordinate and its color. Drawn with one material, as a model's mesh is.
/// </summary>
/// <code>
/// var rock = new ImportedMeshData(positions, indices) { Colors = colors };
/// context.AddMesh("Rock", rock);
/// </code>
public sealed class ImportedMeshData
{
    /// <summary>A mesh of <paramref name="positions"/>, its triangles <paramref name="indices"/>.</summary>
    /// <param name="positions">Each corner, in the mesh's own space.</param>
    /// <param name="indices">Each triangle's three corners, as places in <paramref name="positions"/>, counter-clockwise seen from its front.</param>
    /// <exception cref="ArgumentException">No corners, indices that are not whole triangles, or one naming no corner.</exception>
    public ImportedMeshData(Vector3[] positions, uint[] indices)
    {
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(indices);
        if (positions.Length == 0)
        {
            throw new ArgumentException("a mesh has at least one corner", nameof(positions));
        }

        if (indices.Length % 3 != 0)
        {
            throw new ArgumentException($"{indices.Length} indices are not whole triangles, three a triangle", nameof(indices));
        }

        foreach (uint index in indices)
        {
            if (index >= positions.Length)
            {
                throw new ArgumentException($"index {index} names no corner of {positions.Length}", nameof(indices));
            }
        }

        Positions = positions;
        Indices = indices;
    }

    /// <summary>Each corner, as <see cref="ImportedMeshData(Vector3[], uint[])"/> takes them.</summary>
    public Vector3[] Positions { get; }

    /// <summary>Each triangle's three corners.</summary>
    public uint[] Indices { get; }

    /// <summary>Each corner's normal, as many as the corners; null to have them worked out, smoothed across edges flatter than 60 degrees.</summary>
    public Vector3[]? Normals { get; set; }

    /// <summary>Each corner's texture coordinate, as many as the corners; null for none.</summary>
    public Vector2[]? Uvs { get; set; }

    /// <summary>Each corner's color, red, green, blue and alpha from 0 to 1, linear, as many as the corners; null for none. A material with <see cref="ImportedMaterial.VertexColors"/> multiplies its color by it.</summary>
    public Vector4[]? Colors { get; set; }

    /// <summary>How many triangles it has.</summary>
    public int Triangles => Indices.Length / 3;

    /// <summary>Writes it to the mesh file <paramref name="artifact"/> under <paramref name="label"/>.</summary>
    /// <exception cref="ArgumentException">Normals, texture coordinates or colors not as many as the corners.</exception>
    internal unsafe void Write(string label, string artifact)
    {
        foreach ((string name, int count) in (ReadOnlySpan<(string, int)>)[("normals", Normals?.Length ?? Positions.Length), ("texture coordinates", Uvs?.Length ?? Positions.Length), ("colors", Colors?.Length ?? Positions.Length)])
        {
            if (count != Positions.Length)
            {
                throw new ArgumentException($"{label} has {count} {name} for {Positions.Length} corners");
            }
        }

        string? folder = Path.GetDirectoryName(artifact);
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        fixed (Vector3* positions = Positions)
        fixed (Vector3* normals = Normals)
        fixed (Vector2* uvs = Uvs)
        fixed (Vector4* colors = Colors)
        fixed (uint* indices = Indices)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_mesh_file_write(
                label,
                (float*)positions,
                (uint)Positions.Length,
                Normals is null ? null : (float*)normals,
                (uint)(Normals?.Length ?? 0),
                Uvs is null ? null : (float*)uvs,
                (uint)(Uvs?.Length ?? 0),
                Colors is null ? null : (float*)colors,
                (uint)(Colors?.Length ?? 0),
                indices,
                (uint)Indices.Length,
                artifact));
        }
    }
}

/// <summary>What the editor keeps of a mesh an importer made, beside it in the cache: what its Inspector row says.</summary>
/// <param name="Vertices">How many corners it has, its normals worked out.</param>
/// <param name="Triangles">How many triangles.</param>
public sealed record ImportedMeshInfo(int Vertices, int Triangles)
{
    /// <summary>It as JSON, as <see cref="Read"/> reads it.</summary>
    public string ToJson() => JsonFiles.Text(writer =>
    {
        writer.WriteStartObject();
        writer.WriteNumber("vertices", Vertices);
        writer.WriteNumber("triangles", Triangles);
        writer.WriteEndObject();
    });

    /// <summary>What <see cref="ToJson"/> wrote, or null where <paramref name="json"/> is not that.</summary>
    public static ImportedMeshInfo? Read(string json)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(json);
            return new ImportedMeshInfo(read.RootElement.GetProperty("vertices").GetInt32(), read.RootElement.GetProperty("triangles").GetInt32());
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}

/// <summary>A texture slot of Bevy's own surface, the standard material, which an <see cref="ImportedMaterial"/> of it fills.</summary>
public enum StandardTexture
{
    /// <summary>The surface's color, which its color multiplies.</summary>
    Color,

    /// <summary>What it gives off, which its emissive color multiplies.</summary>
    Emissive,

    /// <summary>How metal (blue) and how rough (green) it is at each point.</summary>
    MetallicRoughness,

    /// <summary>Its normal map.</summary>
    Normal,

    /// <summary>How much ambient light reaches each point (red).</summary>
    Occlusion,
}

/// <summary>Texture slots of Bevy's own surface, the standard material, any of them together: those a <see cref="MaterialSpec"/> lays by a mesh's second UV set.</summary>
[Flags]
public enum StandardTextures : uint
{
    /// <summary>None of them.</summary>
    None = 0,

    /// <summary>Its color texture.</summary>
    Color = 1,

    /// <summary>Its emissive texture.</summary>
    Emissive = 2,

    /// <summary>Its metallic-roughness texture.</summary>
    MetallicRoughness = 4,

    /// <summary>Its normal map.</summary>
    Normal = 8,

    /// <summary>Its occlusion texture.</summary>
    Occlusion = 16,
}

/// <summary>
/// A material an importer makes (<see cref="ImportContext.AddMaterial"/>): what a material file can
/// be - Bevy's own surface, the standard material, or one running a game's or a package's shader -
/// with its values set by their keys and its textures by the images' paths, an image the same import
/// made among them.
/// </summary>
/// <code>
/// var stone = new ImportedMaterial();
/// stone.Set(Shaders.Standard.Color, new Vector4(0.6f, 0.6f, 0.6f, 1f));
/// stone.SetTexture(StandardTexture.Color, context.Path + "#Atlas");
/// context.AddMaterial("Stone", stone);
/// </code>
public sealed class ImportedMaterial
{
    private readonly SortedDictionary<string, double[]> _values = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, string> _textures = new(StringComparer.Ordinal);
    private readonly AssetGuid _shaderId;

    /// <summary>A material of Bevy's own surface, the standard material, white as it starts.</summary>
    public ImportedMaterial() => Shader = MaterialFiles.Standard;

    /// <summary>A material running <paramref name="shader"/>, a game's or a package's, its values as the shader starts them.</summary>
    /// <param name="shader">The shader's key: <c>Shaders.Voxel</c>.</param>
    public ImportedMaterial(ShaderAddress shader)
    {
        ArgumentNullException.ThrowIfNull(shader);
        Shader = PackagePath.ShaderNamed(shader.Address);
        _shaderId = shader.Id;
    }

    /// <summary>The shader it runs, as a material file names it: <c>standard</c>, or <c>shaders/voxel.wesl</c>.</summary>
    public string Shader { get; }

    /// <summary>
    /// Whether the standard material's color is multiplied by the vertex colors of a mesh drawn with it - an
    /// <see cref="ImportedMeshData"/>'s <see cref="ImportedMeshData.Colors"/>. False as it starts.
    /// </summary>
    /// <exception cref="InvalidOperationException">Set on one running a shader of its own, which reads a mesh's colors as its shader says.</exception>
    public bool VertexColors
    {
        get;
        set
        {
            if (Shader != MaterialFiles.Standard)
            {
                throw new InvalidOperationException($"a material running {Shader} reads a mesh's colors as its shader says");
            }

            field = value;
        }
    }

    /// <summary>Sets one of its values: <c>Shaders.Standard.Color</c> of the standard material, or one of its shader's, <c>Shaders.Voxel.Tint</c>.</summary>
    /// <typeparam name="T">What it holds: a <see cref="float"/>, <see cref="int"/>, <see cref="uint"/>, a <see cref="Vector2"/>, <see cref="Vector3"/> or <see cref="Vector4"/> of floats, or a <see cref="Color"/>.</typeparam>
    /// <param name="value">Its key.</param>
    /// <param name="to">What it is.</param>
    /// <exception cref="NotSupportedException"><typeparamref name="T"/> is none of those.</exception>
    public void Set<T>(ShaderParameter<T> value, T to)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(value);
        double[] written = to switch
        {
            float number => [number],
            int number => [number],
            uint number => [number],
            Vector2 vector => [vector.X, vector.Y],
            Vector3 vector => [vector.X, vector.Y, vector.Z],
            Vector4 vector => [vector.X, vector.Y, vector.Z, vector.W],
            Color color => [color.R, color.G, color.B, color.A],
            _ => throw new NotSupportedException($"a material file holds no {typeof(T).Name}"),
        };
        _values[Shader == MaterialFiles.Standard ? StandardName(value.Name) : value.Name] = written;
    }

    /// <summary>Fills a texture slot of the standard material with the image at <paramref name="image"/>.</summary>
    /// <param name="texture">The slot.</param>
    /// <param name="image">The image, by its path under the assets - <c>textures/stone.png</c> - or one an import made, <c>rocks.vox#Atlas</c>.</param>
    /// <exception cref="InvalidOperationException">It runs a shader of its own, whose textures are its shader's.</exception>
    public void SetTexture(StandardTexture texture, string image)
    {
        ArgumentException.ThrowIfNullOrEmpty(image);
        if (Shader != MaterialFiles.Standard)
        {
            throw new InvalidOperationException($"a material running {Shader} takes the shader's own textures, not the standard material's");
        }

        _textures[texture switch
        {
            StandardTexture.Color => "base_color",
            StandardTexture.Emissive => "emissive",
            StandardTexture.MetallicRoughness => "metallic_roughness",
            StandardTexture.Normal => "normal_map",
            _ => "occlusion",
        }] = image;
    }

    /// <summary>Fills one of its shader's textures, <c>Shaders.Voxel.Palette</c>, with the image at <paramref name="image"/>.</summary>
    /// <param name="texture">The texture's key.</param>
    /// <param name="image">The image, by its path under the assets, or one an import made, <c>rocks.vox#Atlas</c>.</param>
    public void SetTexture(ShaderTexture texture, string image)
    {
        ArgumentNullException.ThrowIfNull(texture);
        ArgumentException.ThrowIfNullOrEmpty(image);
        _textures[texture.Name] = image;
    }

    /// <summary>It as a material file says it.</summary>
    internal string ToJson() => JsonFiles.Text(writer =>
    {
        writer.WriteStartObject();
        writer.WriteNumber("abyssMaterial", MaterialFiles.Version);
        if (_shaderId.Known)
        {
            writer.WriteStartObject("ids");
            writer.WriteString("shader", _shaderId.ToString());
            writer.WriteEndObject();
        }

        writer.WriteString("shader", Shader);
        if (_textures.Count > 0)
        {
            writer.WriteStartObject("textures");
            foreach ((string name, string image) in _textures)
            {
                writer.WriteString(name, image);
            }

            writer.WriteEndObject();
        }

        if (_values.Count > 0 || VertexColors)
        {
            writer.WriteStartObject("values");
            if (VertexColors)
            {
                writer.WriteBoolean("vertex_colors", true);
            }

            foreach ((string name, double[] value) in _values)
            {
                // One number as a number, several as an array, as a material file keeps them.
                if (value.Length == 1)
                {
                    writer.WriteNumber(name, value[0]);
                    continue;
                }

                writer.WriteStartArray(name);
                foreach (double part in value)
                {
                    writer.WriteNumberValue(part);
                }

                writer.WriteEndArray();
            }

            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    });

    /// <summary>What a material file calls a value of the standard material that its key calls <paramref name="name"/>.</summary>
    private static string StandardName(string name) => name switch
    {
        "color" => "base_color",
        "roughness" => "perceptual_roughness",
        _ => name,
    };
}
