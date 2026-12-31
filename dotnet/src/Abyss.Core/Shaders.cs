using System.Numerics;
using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>The id of a shader read out of a game's <c>shaders</c> folder. See <see cref="MeshId"/>.</summary>
/// <param name="Value">The engine's id.</param>
[ProcessLocal]
public readonly record struct ShaderId(ulong Value)
{
    /// <summary>The id as a person reads it: <c>shader 3</c>.</summary>
    public override string ToString() => Assets.Describe(Value);
}

/// <summary>What a shader draws: a mesh's surface, a UI element, a sprite or a UI text's letters.</summary>
/// <remarks>
/// Each takes different inputs - Bevy's <c>VertexOutput</c>, its <c>UiVertexOutput</c>, its 2D
/// meshes' <c>VertexOutput</c> and the engine's <c>TextVertexOutput</c> - so a shader of one drawn as
/// another draws magenta. A shader is a UI element's, a sprite's or a text's where it imports what it
/// is given; see <see cref="ShaderKinds.Of"/>.
/// </remarks>
public enum ShaderKind
{
    /// <summary>A mesh's surface.</summary>
    Mesh,

    /// <summary>A UI element.</summary>
    Ui,

    /// <summary>A sprite, its values and textures from binding 20, past the sprite's own.</summary>
    Sprite,

    /// <summary>A UI text's letters, given to the text as its material.</summary>
    Text,
}

/// <summary>What a shader's text says it draws, read as the engine reads it.</summary>
public static class ShaderKinds
{
    /// <summary>What a UI element's shader imports, and a mesh's does not.</summary>
    public const string UiInput = "bevy_ui_render::ui_vertex_output";

    /// <summary>What a sprite's shader imports, and a mesh's does not.</summary>
    public const string SpriteInput = "bevy_sprite_render::mesh2d::vertex_output";

    /// <summary>What a text's shader imports, and no other does.</summary>
    public const string TextInput = "abyss::text";

    /// <summary>
    /// What the shader <paramref name="source"/> draws: a UI element where it imports <see cref="UiInput"/>
    /// outside a comment, a text where it imports <see cref="TextInput"/>, a sprite where it imports
    /// <see cref="SpriteInput"/>, a mesh otherwise.
    /// </summary>
    public static ShaderKind Of(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var bare = new StringBuilder(source.Length);
        int depth = 0;
        for (int at = 0; at < source.Length; at++)
        {
            if (depth == 0 && source[at] == '/' && at + 1 < source.Length && source[at + 1] == '/')
            {
                while (at < source.Length && source[at] != '\n')
                {
                    at++;
                }

                bare.Append('\n');
                continue;
            }

            if (at + 1 < source.Length && source[at] == '/' && source[at + 1] == '*')
            {
                depth++;
                at++;
                continue;
            }

            if (depth > 0 && at + 1 < source.Length && source[at] == '*' && source[at + 1] == '/')
            {
                depth--;
                at++;
                continue;
            }

            if (depth == 0)
            {
                bare.Append(source[at]);
            }
        }

        string read = bare.ToString();
        return read.Contains(UiInput, StringComparison.Ordinal) ? ShaderKind.Ui
            : Names(read, TextInput) ? ShaderKind.Text
            : read.Contains(SpriteInput, StringComparison.Ordinal) ? ShaderKind.Sprite
            : ShaderKind.Mesh;
    }

    /// <summary>
    /// Whether <paramref name="text"/> names the module <paramref name="path"/>, not merely one whose
    /// name starts so (<c>abyss::texture</c>).
    /// </summary>
    private static bool Names(string text, string path)
    {
        for (int at = text.IndexOf(path, StringComparison.Ordinal); at >= 0; at = text.IndexOf(path, at + 1, StringComparison.Ordinal))
        {
            int after = at + path.Length;
            if (after == text.Length || !(char.IsLetterOrDigit(text[after]) || text[after] == '_'))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The kind the engine and a pack call <paramref name="name"/>: <c>mesh</c>, <c>ui</c>,
    /// <c>sprite</c> or <c>text</c>; a mesh's for another word, or none.
    /// </summary>
    internal static ShaderKind Named(string? name) => name switch
    {
        "ui" => ShaderKind.Ui,
        "sprite" => ShaderKind.Sprite,
        "text" => ShaderKind.Text,
        _ => ShaderKind.Mesh,
    };
}

/// <summary>
/// A game's shader file, by its extension: <c>.wesl</c>, as Bevy 0.20's own shaders are written and a
/// new one is made, or <c>.wgsl</c>, which is composed as WESL too, being WESL with no imports or switches.
/// </summary>
public static class ShaderFiles
{
    /// <summary>The extension a shader is made with.</summary>
    public const string Extension = ".wesl";

    /// <summary>The extensions a shader file has: <see cref="Extension"/>, then plain WGSL's.</summary>
    public static IReadOnlyList<string> Extensions { get; } = [Extension, ".wgsl"];

    /// <summary>Whether a path names a shader, by its extension.</summary>
    public static bool Is(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Extensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>One value a shader takes, as its WGSL declares it.</summary>
/// <param name="Name">What the shader calls it, and what a script sets it by.</param>
/// <param name="Offset">Bytes from the start of the shader's values.</param>
/// <param name="Kind">What each of its numbers is: a 32-bit float or integer.</param>
/// <param name="Count">How many numbers: one, a vector's two to four, or a 4x4 matrix's sixteen.</param>
/// <param name="IsColor">
/// Whether it is a color, a vector of three or four floats the shader marks <c>@color</c> or
/// <c>@hdr_color</c>, which starts white, not black, and which an editor shows as a swatch.
/// </param>
/// <param name="IsHdr">Whether it is a color marked <c>@hdr_color</c>, picked with an intensity that takes its light past 1.</param>
/// <param name="Range">The two ends a single number marked <c>@range(min, max)</c> goes between, as a slider; null for none.</param>
public sealed record ShaderValue(string Name, int Offset, FieldKind Kind, int Count, bool IsColor, bool IsHdr = false, FieldRange? Range = null);

/// <summary>What a shader takes: its values, and the names of its textures.</summary>
/// <remarks>
/// Read out of the shader's own file - the struct at its material binding 0, and the textures at
/// bindings 1, 3, 5 and 7; in a sprite's shader 20, and 21, 23, 25 and 27 - so a script sets a
/// value by the name the shader gave it, and nothing declares the shader's values twice. See
/// <see cref="World.LoadShader(string)"/>.
/// </remarks>
/// <param name="Values">Its values, in the order its struct declares them.</param>
/// <param name="Textures">The texture at each of the four slots, or null where it has none.</param>
/// <param name="Size">How many bytes its values take, at most 256.</param>
/// <param name="Draws">What it draws: a mesh's surface, a UI element or a sprite.</param>
public sealed record ShaderLayout(IReadOnlyList<ShaderValue> Values, IReadOnlyList<string?> Textures, int Size, ShaderKind Draws = ShaderKind.Mesh)
{
    /// <summary>The value called <paramref name="name"/>, or null if the shader takes none.</summary>
    public ShaderValue? Value(string name) => Values.FirstOrDefault(value => value.Name == name);

    internal static ShaderLayout Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;

        var values = new List<ShaderValue>();
        foreach (JsonElement value in root.GetProperty("params").EnumerateArray())
        {
            FieldRange? range = value.TryGetProperty("range", out JsonElement ends) && ends.ValueKind == JsonValueKind.Array
                ? new FieldRange(ends[0].GetDouble(), ends[1].GetDouble())
                : null;
            values.Add(new ShaderValue(
                value.GetProperty("name").GetString()!,
                value.GetProperty("offset").GetInt32(),
                (FieldKind)value.GetProperty("kind").GetUInt32(),
                value.GetProperty("count").GetInt32(),
                value.GetProperty("color").GetBoolean(),
                value.TryGetProperty("hdr", out JsonElement hdr) && hdr.GetBoolean(),
                range));
        }

        var textures = new List<string?>();
        foreach (JsonElement texture in root.GetProperty("textures").EnumerateArray())
        {
            textures.Add(texture.ValueKind == JsonValueKind.Null ? null : texture.GetString());
        }

        ShaderKind draws = ShaderKinds.Named(root.TryGetProperty("draws", out JsonElement kind) ? kind.GetString() : null);
        return new ShaderLayout(values, textures, root.GetProperty("size").GetInt32(), draws);
    }
}

/// <summary>A game's shaders, and the materials that run them.</summary>
public sealed unsafe partial class World
{
    /// <summary>What each shader takes, kept since it was asked, until a shader is read again.</summary>
    private readonly Dictionary<ulong, ShaderLayout> _layouts = [];

    /// <summary>Where each shader is, by its identity, as the world was last told: in the shaders folder, a package's after its id.</summary>
    private volatile Dictionary<AssetGuid, string> _shaderPaths = [];

    /// <summary>Reads a shader out of the game's <c>shaders</c> folder, beside its assets.</summary>
    /// <remarks>
    /// <para>
    /// A WESL fragment shader whose entry point is <c>fragment</c>, taking Bevy's <c>VertexOutput</c>. Its
    /// values are the struct at <c>@group(constants::MATERIAL_BIND_GROUP) @binding(0)</c>: up to 256 bytes of
    /// 32-bit numbers, vectors of them and 4x4 matrices. Its textures are <c>texture_2d&lt;f32&gt;</c> at
    /// bindings 1, 3, 5 and 7, each followed by its sampler. A value starts at what <c>@default</c> before it
    /// says (<c>@default(0.5) roughness: f32,</c>), else at zero, or white for a color, marked <c>@color</c>
    /// or <c>@hdr_color</c>; <c>@range(min, max)</c> gives a number a slider. It may <c>import</c> Bevy's
    /// shader library (<c>bevy_pbr::render::pbr_functions</c> lights as Bevy does) and the game's other
    /// shader files by path (<c>import package::noise::noise;</c> for <c>noise.wesl</c>).
    /// </para>
    /// <para>
    /// It is read immediately, not when the asset server gets to it, so its values are known on the next
    /// line. The renderer compiles it when it is first drawn with, and logs any error then. Loading one
    /// file twice gives one id.
    /// </para>
    /// <code>
    /// ShaderId water = world.LoadShader(Shaders.Water);   // shaders/water.wesl, by the key the build writes
    /// MaterialId sea = world.CreateMaterial(water);
    /// world.SetFloat(sea, "speed", 2f);
    /// commands.SetMaterial(entity, sea);
    /// </code>
    /// </remarks>
    /// <param name="path">Relative to the <c>shaders</c> folder.</param>
    /// <exception cref="AbyssException">
    /// The path leaves the folder, the file cannot be read, or what it takes cannot be: a binding 0
    /// that is not a uniform struct, a value that is not a number, a vector or a matrix, or more than
    /// 256 bytes of them.
    /// </exception>
    public ShaderId LoadShader(string path)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        path = Reachable(path);

        ulong shader;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_shader_load(_handle, path, &shader));
        }

        return new ShaderId(shader);
    }

    /// <summary>
    /// Reads the shader a key names (<see cref="LoadShader(string)"/>): its file by its identity, where
    /// the world has been told where that is (<see cref="UseAssetIndex(AssetDatabase, AssetDatabase?)"/>),
    /// and otherwise by its address, its path in the shaders folder.
    /// </summary>
    /// <param name="shader">The key the build wrote for one of the game's shaders, or a package's.</param>
    /// <exception cref="AbyssException">As for <see cref="LoadShader(string)"/>.</exception>
    public ShaderId LoadShader(ShaderAddress shader)
    {
        ArgumentNullException.ThrowIfNull(shader);
        return LoadShader(shader.Id.Known && _shaderPaths.TryGetValue(shader.Id, out string? path) ? path : shader.Address);
    }

    /// <summary>Reads a shader file again, if it has been read, and says whether it had.</summary>
    /// <remarks>
    /// What the editor does when a shader is saved. Replaced in place: every material running it keeps
    /// each value whose name, kind and size are unchanged, and a new value starts as the file says. A file
    /// whose values cannot be read leaves the shader as it was.
    /// </remarks>
    /// <param name="path">Relative to the <c>shaders</c> folder.</param>
    /// <exception cref="AbyssException">The file cannot be read, or what it takes cannot be.</exception>
    public bool ReloadShader(string path)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);

        uint reloaded;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_shader_reload(_handle, path, &reloaded));
            _layouts.Clear();
        }

        return reloaded != 0;
    }

    /// <summary>What a shader takes.</summary>
    /// <exception cref="AbyssException">No shader has that id, or it was released and has gone.</exception>
    public ShaderLayout LayoutOf(ShaderId shader) => Layout(shader.Value);

    /// <summary>What a material's shader takes.</summary>
    /// <exception cref="InvalidOperationException">The material is Bevy's own surface, which runs no shader.</exception>
    /// <exception cref="AbyssException">No material has that id.</exception>
    public ShaderLayout LayoutOf(MaterialId material) =>
        ShaderOf(material) is { } shader
            ? Layout(shader.Value)
            : throw new InvalidOperationException(
                $"{material} is Bevy's own surface, described by a MaterialSpec rather than run by a shader.");

    private ShaderLayout Layout(ulong id)
    {
        ThrowIfDisposed();

        lock (_assets)
        {
            if (_layouts.TryGetValue(id, out ShaderLayout? known))
            {
                return known;
            }

            ShaderLayout layout = ShaderLayout.Parse(World.CallForText(
                (output, capacity, written) => AbyssFfi.abyss_shader_layout(_handle, id, output, capacity, written),
                nameof(AbyssFfi.abyss_shader_layout)));
            _layouts[id] = layout;
            return layout;
        }
    }

    /// <summary>Makes a material that runs a shader, its values what the shader says they start as.</summary>
    /// <remarks>
    /// An ordinary <see cref="MaterialId"/>: given to an entity by
    /// <see cref="CommandBuffer.SetMaterial(ulong, MaterialId)"/> or
    /// <see cref="CommandBuffer.SetMesh(ulong, MeshId, MaterialId)"/>, copied by
    /// <see cref="CopyMaterial"/> and let go of by <see cref="Release(MaterialId)"/>. Its values are
    /// set by the keys the build writes from the shader - <see cref="Set{T}"/> and
    /// <see cref="SetTexture(MaterialId, ShaderTexture, ImageId?)"/> with <c>Shaders.Glow.Speed</c> - or by the
    /// names it gives them, <see cref="SetFloat"/>, <see cref="SetVector(MaterialId, string, Vector4)"/>,
    /// <see cref="SetColor"/> and <see cref="SetTexture(MaterialId, string, ImageId?)"/>, rather than by a
    /// <see cref="MaterialSpec"/>, which only Bevy's own surface has.
    /// </remarks>
    /// <exception cref="AbyssException">No shader has that id, or it was released and has gone.</exception>
    public MaterialId CreateMaterial(ShaderId shader)
    {
        ThrowIfDisposed();

        ulong material;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_material_create_shaded(_handle, shader.Value, &material));
        }

        return new MaterialId(material);
    }

    /// <summary>What file a shader was read from, relative to the <c>shaders</c> folder.</summary>
    public string PathOf(ShaderId shader) => PathOf(shader.Value);

    /// <summary>How far along a shader is: <see cref="AssetState.Loaded"/> from the moment it is read.</summary>
    public AssetState StateOf(ShaderId shader) => StateOf(shader.Value);

    /// <summary>Lets go of a shader: it stays while a material runs it. See <see cref="Release(MeshId)"/>.</summary>
    /// <exception cref="AbyssException">It was let go of already, or the world never gave out that id.</exception>
    public void Release(ShaderId shader) => Release(shader.Value);

    /// <summary>The shader a material runs, or null for one that is Bevy's own surface.</summary>
    /// <exception cref="AbyssException">No material has that id.</exception>
    public ShaderId? ShaderOf(MaterialId material)
    {
        ThrowIfDisposed();

        ulong shader;
        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_material_shader(_handle, material.Value, &shader, &found));
        }

        return found == 0 ? null : new ShaderId(shader);
    }

    /// <summary>Sets a material's value of one float, by the name its shader gives it.</summary>
    /// <remarks>For everything drawn with the material, as <see cref="UpdateMaterial"/> is.</remarks>
    /// <exception cref="AbyssException">
    /// The material runs no shader, its shader takes no value of that name, or the value is not one
    /// number.
    /// </exception>
    public void SetFloat(MaterialId material, string name, float value) =>
        SetWords(material, name, [BitConverter.SingleToUInt32Bits(value)]);

    /// <summary>Sets a material's value of one 32-bit integer, signed or not, by name.</summary>
    /// <exception cref="AbyssException">As <see cref="SetFloat"/>.</exception>
    public void SetInt(MaterialId material, string name, int value) => SetWords(material, name, [unchecked((uint)value)]);

    /// <summary>Sets a material's vector value, by name: as many of the vector's numbers as the value holds.</summary>
    /// <remarks>A <c>vec2</c> takes X and Y, a <c>vec3</c> X, Y and Z, a <c>vec4</c> all four.</remarks>
    /// <exception cref="AbyssException">As <see cref="SetFloat"/>, or a value that is not a vector of floats.</exception>
    public void SetVector(MaterialId material, string name, Vector4 value) =>
        SetLanes(material, name, [value.X, value.Y, value.Z, value.W]);

    /// <summary>Sets a material's <c>vec2</c> value, by name.</summary>
    /// <exception cref="AbyssException">As <see cref="SetVector(MaterialId, string, Vector4)"/>.</exception>
    public void SetVector(MaterialId material, string name, Vector2 value) =>
        SetWords(material, name, [BitConverter.SingleToUInt32Bits(value.X), BitConverter.SingleToUInt32Bits(value.Y)]);

    /// <summary>Sets a material's <c>vec3</c> value, by name.</summary>
    /// <exception cref="AbyssException">As <see cref="SetVector(MaterialId, string, Vector4)"/>.</exception>
    public void SetVector(MaterialId material, string name, Vector3 value) =>
        SetWords(material, name, [.. new[] { value.X, value.Y, value.Z }.Select(BitConverter.SingleToUInt32Bits)]);

    /// <summary>Sets a material's color, by name: red, green, blue, and alpha where it has one.</summary>
    /// <remarks>
    /// A material holds its colors linear, as its shader reads them, so this converts: what
    /// <see cref="SetVector(MaterialId, string, Vector4)"/> sets is given linear.
    /// </remarks>
    /// <exception cref="AbyssException">As <see cref="SetVector(MaterialId, string, Vector4)"/>.</exception>
    public void SetColor(MaterialId material, string name, Color color) => SetVector(material, name, color.ToLinear());

    /// <summary>Sets a material's 4x4 matrix value, by name, row by row as .NET writes a matrix.</summary>
    /// <remarks>
    /// WGSL's matrices are columns, so this crosses the transpose: what a shader multiplies a
    /// column vector by is what <see cref="Vector4.Transform(Vector4, Matrix4x4)"/> does here.
    /// </remarks>
    /// <exception cref="AbyssException">As <see cref="SetFloat"/>, or a value that is not a 4x4 matrix.</exception>
    public void SetMatrix(MaterialId material, string name, Matrix4x4 value)
    {
        Matrix4x4 columns = value;
        ReadOnlySpan<float> numbers = System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpan(ref columns.M11, 16);
        SetWords(material, name, [.. numbers.ToArray().Select(BitConverter.SingleToUInt32Bits)]);
    }

    /// <summary>What a material's float value holds, by name.</summary>
    /// <exception cref="AbyssException">As <see cref="SetFloat"/>.</exception>
    public float GetFloat(MaterialId material, string name) => BitConverter.UInt32BitsToSingle(Words(material, name, 1)[0]);

    /// <summary>What a material's integer value holds, by name.</summary>
    /// <exception cref="AbyssException">As <see cref="SetFloat"/>.</exception>
    public int GetInt(MaterialId material, string name) => unchecked((int)Words(material, name, 1)[0]);

    /// <summary>What a material's vector value holds, by name, its numbers past the value's zero.</summary>
    /// <exception cref="AbyssException">As <see cref="SetVector(MaterialId, string, Vector4)"/>.</exception>
    public Vector4 GetVector(MaterialId material, string name)
    {
        uint[] words = Words(material, name, 4);
        float Lane(int lane) => lane < words.Length ? BitConverter.UInt32BitsToSingle(words[lane]) : 0f;
        return new Vector4(Lane(0), Lane(1), Lane(2), Lane(3));
    }

    /// <summary>What a material's color holds, by name: opaque where the color has no alpha.</summary>
    /// <exception cref="AbyssException">As <see cref="SetVector(MaterialId, string, Vector4)"/>.</exception>
    public Color GetColor(MaterialId material, string name)
    {
        uint[] words = Words(material, name, 4);
        float Lane(int lane) => lane < words.Length ? BitConverter.UInt32BitsToSingle(words[lane]) : 1f;
        return Color.FromLinear(new Vector4(Lane(0), Lane(1), Lane(2), Lane(3)));
    }

    /// <summary>
    /// Says how a material running a shader is drawn over what is behind it, as
    /// <see cref="MaterialSpec.Transparency"/> does for Bevy's own surface: opaque, as it starts; cut out
    /// (<see cref="AlphaKind.Mask"/>), where its shader <c>discard</c>s a pixel; or blended, premultiplied,
    /// added or multiplied, drawn after everything opaque.
    /// </summary>
    /// <remarks>
    /// <b>A cut-out material casts the shadow of what it keeps:</b> its depth and shadows are drawn with its
    /// own shader, Bevy's <c>PREPASS_PIPELINE</c> defined, discarding as its main pass does (the Lit Shader
    /// template shows how); every other material's with Bevy's own. A UI material is always blended.
    /// </remarks>
    /// <exception cref="AbyssException">The material runs no shader, or the mode is none there is.</exception>
    public void SetAlphaMode(MaterialId material, AlphaKind alpha)
    {
        ThrowIfDisposed();

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_material_set_alpha_mode(_handle, material.Value, (uint)alpha));
        }
    }

    /// <summary>How a material running a shader is drawn over what is behind it; see <see cref="SetAlphaMode"/>.</summary>
    /// <exception cref="AbyssException">The material runs no shader.</exception>
    public AlphaKind AlphaModeOf(MaterialId material)
    {
        ThrowIfDisposed();

        uint alpha;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_material_alpha_mode(_handle, material.Value, &alpha));
        }

        return (AlphaKind)alpha;
    }

    /// <summary>
    /// Says whether a material running a shader is drawn from both sides, as Bevy's own surface's
    /// <see cref="MaterialSpec.DoubleSided"/> does: its back faces drawn too, in its shadows as well,
    /// where one drawn from one side, as it starts, has them culled.
    /// </summary>
    /// <remarks>
    /// A back face takes the normal of its front: a shader lighting one turns it round, as the Lit
    /// Shader template does with <c>pbr_functions::prepare_world_normal</c>.
    /// </remarks>
    /// <exception cref="AbyssException">The material runs no shader.</exception>
    public void SetDoubleSided(MaterialId material, bool on)
    {
        ThrowIfDisposed();

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_material_set_double_sided(_handle, material.Value, on ? 1u : 0u));
        }
    }

    /// <summary>Whether a material running a shader is drawn from both sides; see <see cref="SetDoubleSided"/>.</summary>
    /// <exception cref="AbyssException">The material runs no shader.</exception>
    public bool IsDoubleSided(MaterialId material)
    {
        ThrowIfDisposed();

        uint on;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_material_double_sided(_handle, material.Value, &on));
        }

        return on != 0;
    }

    /// <summary>Gives a material's texture an image, by the name its shader binds it by; null takes it away.</summary>
    /// <remarks>A slot with no image samples white.</remarks>
    /// <exception cref="AbyssException">
    /// The material runs no shader, its shader binds no texture of that name, or no image has that id.
    /// </exception>
    public void SetTexture(MaterialId material, string name, ImageId? image)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_material_set_texture(_handle, material.Value, name, image?.Value ?? Assets.None));
        }
    }

    /// <summary>Writes as many of <paramref name="lanes"/> as the value holds.</summary>
    private void SetLanes(MaterialId material, string name, ReadOnlySpan<float> lanes)
    {
        int count = LayoutOf(material).Value(name)?.Count ?? lanes.Length;
        if (count > lanes.Length)
        {
            throw new ArgumentException(
                $"`{name}` holds {count} numbers, which is not a vector; set a matrix with SetMatrix.",
                nameof(name));
        }

        uint[] words = new uint[count];
        for (int lane = 0; lane < count; lane++)
        {
            words[lane] = BitConverter.SingleToUInt32Bits(lanes[lane]);
        }

        SetWords(material, name, words);
    }

    /// <summary>
    /// Sets a material's value by name as the 32-bit words its shader reads: a float's bits, or an
    /// integer's, one for each of its numbers.
    /// </summary>
    /// <remarks>What the typed setters come to, for a caller that has the value's kind from its <see cref="ShaderLayout"/>.</remarks>
    /// <exception cref="AbyssException">As <see cref="SetFloat"/>, or a count the value does not hold.</exception>
    public void SetWords(MaterialId material, string name, ReadOnlySpan<uint> words)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);

        fixed (uint* buffer = words)
        {
            lock (_assets)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_material_set_value(_handle, material.Value, name, buffer, (uint)words.Length));
            }
        }
    }

    /// <summary>What a material's value holds, by name, as the 32-bit words its shader reads.</summary>
    /// <exception cref="AbyssException">As <see cref="SetFloat"/>.</exception>
    public uint[] WordsOf(MaterialId material, string name) => Words(material, name, 0);

    private uint[] Words(MaterialId material, string name, int most)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);

        Span<uint> words = stackalloc uint[16];
        uint count;
        fixed (uint* buffer = words)
        {
            lock (_assets)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_material_value(_handle, material.Value, name, buffer, (uint)words.Length, &count));
            }
        }

        return words[..Math.Min((int)count, Math.Max(most, (int)count))].ToArray();
    }
}
