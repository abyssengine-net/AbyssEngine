using System.Runtime.InteropServices;
using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>What one variant of a shader compiled to.</summary>
/// <remarks>Laid out to match the engine's own <c>CompiledShader</c>, twelve bytes.</remarks>
/// <param name="Bytes">How long its SPIR-V is.</param>
/// <param name="Packed">How long it is packed with LZ4, as a built game's pack will hold it.</param>
/// <param name="Milliseconds">How long composing, checking and writing it took.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct CompiledShader(uint Bytes, uint Packed, float Milliseconds);

/// <summary>One variant drawing asked a shader for.</summary>
/// <param name="Shader">The shader, by its path in the <c>shaders</c> folder.</param>
/// <param name="Variant">Its switches, as the engine writes them: <c>MULTISAMPLED VERTEX_UVS MATERIAL_BIND_GROUP=3u</c>.</param>
public sealed record DrawnVariant(string Shader, string Variant);

/// <summary>What a game's shaders are compiled for.</summary>
public enum ShaderTarget : uint
{
    /// <summary>A desktop's GPU, as a game built for Windows, macOS or Linux is drawn, and as the editor draws.</summary>
    Native = 0,

    /// <summary>WebGL2, in a browser, as a game built for the web is drawn where the browser has no WebGPU.</summary>
    WebGl2 = 1,

    /// <summary>WebGPU, in a browser, as a game built for the web is drawn where the browser has it.</summary>
    WebGpu = 2,

    /// <summary>A phone's GPU, as a game built for Android is drawn.</summary>
    Mobile = 3,
}

/// <summary>One compiled variant of a shader, as the world is given it.</summary>
/// <param name="Variant">Its switches, as the engine writes them.</param>
/// <param name="Artifact">Its SPIR-V file, its whole path.</param>
public sealed record CompiledVariant(string Variant, string Artifact);

/// <summary>
/// A game's shaders and Bevy's shader library as they were when it was made, ready to compile
/// variants of the game's shaders to SPIR-V from.
/// </summary>
/// <remarks>
/// <b>Made where the world is, used anywhere</b> — on a thread of its own, say, while the editor
/// draws — but by one thread at a time. See <see cref="World.ShaderCompiler"/>.
/// </remarks>
public sealed unsafe class ShaderCompiler : IDisposable
{
    private nint _handle;

    internal ShaderCompiler(nint handle) => _handle = handle;

    /// <summary>
    /// The variants <paramref name="target"/> asks a shader for where the GPU a variant was
    /// collected on asked for <paramref name="variant"/>, worked out by rule rather than collected,
    /// as the editor draws on no phone and no browser: for a desktop, itself and what a GPU with no
    /// binding arrays asks for instead; for a phone, those and each without MSAA, as a phone's
    /// cameras draw unless the game says; for WebGL2 and WebGPU, what a browser asks for.
    /// </summary>
    /// <param name="target">What it is compiled for.</param>
    /// <param name="variant">Its switches, as <see cref="DrawnVariant.Variant"/> has them.</param>
    /// <exception cref="AbyssException">A word of it is not a switch.</exception>
    public static IReadOnlyList<string> VariantsFor(ShaderTarget target, string variant)
    {
        ArgumentNullException.ThrowIfNull(variant);

        string lines = World.CallForText(
            (output, capacity, written) => AbyssFfi.abyss_shader_variants_for((uint)target, variant, output, capacity, written),
            nameof(AbyssFfi.abyss_shader_variants_for));
        return lines.Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>
    /// What a shader's variants are compiled from, as one hash: this compiler, the GPU, Bevy's
    /// library, the shader's file and every file of the game's it imports. A variant compiled under
    /// another stamp is out of date.
    /// </summary>
    /// <param name="path">The shader, relative to the <c>shaders</c> folder.</param>
    /// <exception cref="AbyssException">No file in the folder has that path.</exception>
    public string Stamp(string path)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        ArgumentException.ThrowIfNullOrEmpty(path);

        nint handle = _handle;
        return World.CallForText(
            (output, capacity, written) => AbyssFfi.abyss_shader_compiler_stamp(handle, path, output, capacity, written),
            nameof(AbyssFfi.abyss_shader_compiler_stamp));
    }

    /// <summary>Compiles one variant of a shader into a SPIR-V file, and says how big it is.</summary>
    /// <param name="path">The shader, relative to the <c>shaders</c> folder.</param>
    /// <param name="variant">Its switches, as <see cref="DrawnVariant.Variant"/> has them.</param>
    /// <param name="artifact">Where to write it, its whole path; its folder is made.</param>
    /// <exception cref="AbyssException">
    /// The shader is not in the folder, has a mistake — said with its file, line and column — or the
    /// file cannot be written.
    /// </exception>
    public CompiledShader Compile(string path, string variant, string artifact)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(variant);
        ArgumentException.ThrowIfNullOrEmpty(artifact);

        CompiledShader made;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_shader_compile(_handle, path, variant, artifact, &made),
            nameof(AbyssFfi.abyss_shader_compile));
        return made;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        AbyssFfi.abyss_shader_compiler_destroy(_handle);
        _handle = 0;
        GC.SuppressFinalize(this);
    }

    /// <summary>Frees one nobody disposed.</summary>
    ~ShaderCompiler() => AbyssFfi.abyss_shader_compiler_destroy(_handle);
}

/// <summary>A game's shaders compiled ahead, a variant at a time, and drawn from.</summary>
public sealed unsafe partial class World
{
    /// <summary>Where <see cref="DrawnVariants"/> reads what was drawn into, kept between calls.</summary>
    private byte[] _drawnText = new byte[4096];

    /// <summary>
    /// The variants drawing has asked the game's shaders for since this was last asked, each once.
    /// </summary>
    /// <remarks>
    /// Bevy composes a shader for each set of switches — shader defs — a draw asks for: the mesh's
    /// attributes, the camera's settings, the lights, the pass. A built game draws its shaders from
    /// SPIR-V compiled ahead for exactly those, so the editor takes them as they are drawn and
    /// compiles them (<see cref="ShaderCompiler"/>).
    /// </remarks>
    public IReadOnlyList<DrawnVariant> DrawnVariants()
    {
        ThrowIfDisposed();

        uint needed;
        string text;
        lock (_assets)
        {
            // More may be drawn between asking and reading, so read until what there is fits; the
            // engine marks them read only when it does. The editor asks every frame, so the buffer
            // is kept, and almost always nothing was drawn.
            while (true)
            {
                fixed (byte* buffer = _drawnText)
                {
                    AbyssFfi.ThrowIfFailed(
                        AbyssFfi.abyss_shader_variants_drawn(_handle, buffer, (uint)_drawnText.Length, &needed),
                        nameof(AbyssFfi.abyss_shader_variants_drawn));
                }

                if (needed <= _drawnText.Length)
                {
                    break;
                }

                _drawnText = new byte[Math.Max(needed, (uint)_drawnText.Length * 2)];
            }

            if (needed <= 1)
            {
                return [];
            }

            text = Encoding.UTF8.GetString(_drawnText, 0, (int)needed - 1);
        }

        List<DrawnVariant> drawn = [];
        foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            int tab = line.IndexOf('\t');
            if (tab > 0)
            {
                drawn.Add(new DrawnVariant(line[..tab], line[(tab + 1)..]));
            }
        }

        return drawn;
    }

    /// <summary>
    /// Forgets which variants of a shader drawing has asked for, so <see cref="DrawnVariants"/> tells
    /// each again the next time it is drawn: what the editor does when its variants are cleared.
    /// </summary>
    /// <param name="path">The shader, relative to the <c>shaders</c> folder.</param>
    public void ForgetVariants(string path)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_shader_variants_forget(_handle, path),
                nameof(AbyssFfi.abyss_shader_variants_forget));
        }
    }

    /// <summary>Draws every game shader from its compiled variants, as a built game does, or from its text again.</summary>
    /// <remarks>
    /// While on, a shader is drawn from the variants <see cref="UseCompiledVariants"/> gave it —
    /// none until then — and a variant nobody compiled draws magenta and is said in the log, as
    /// <c>shader</c>, with how it differs from the nearest compiled one.
    /// </remarks>
    /// <param name="on">Whether to draw from compiled variants.</param>
    public void UseCompiledShaders(bool on)
    {
        ThrowIfDisposed();

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_shader_use_compiled(_handle, on ? 1u : 0u),
                nameof(AbyssFfi.abyss_shader_use_compiled));
        }
    }

    /// <summary>
    /// Gives a shader the compiled variants it is drawn from while <see cref="UseCompiledShaders"/>
    /// is on, in place of any it had; and says whether it is — while off, the files are not read.
    /// </summary>
    /// <param name="path">The shader, relative to the <c>shaders</c> folder.</param>
    /// <param name="variants">Each variant's switches and SPIR-V file.</param>
    /// <exception cref="AbyssException">A file cannot be read.</exception>
    public bool UseCompiledVariants(string path, IReadOnlyList<CompiledVariant> variants)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(variants);

        var lines = new StringBuilder();
        foreach (CompiledVariant variant in variants)
        {
            lines.Append(variant.Variant).Append('\t').Append(variant.Artifact).Append('\n');
        }

        uint used;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_shader_compiled_variants(_handle, path, lines.ToString(), &used),
                nameof(AbyssFfi.abyss_shader_compiled_variants));
        }

        return used != 0;
    }

    /// <summary>
    /// A compiler of the game's shaders as their files are now, against Bevy's shader library as
    /// this world holds it, for <paramref name="target"/>: a desktop's GPU or a phone's, the same on
    /// whatever computer compiles, or a browser's for a game built for the web. Dispose of it when done.
    /// </summary>
    /// <param name="target">What the variants it compiles are for.</param>
    /// <exception cref="AbyssException">The world has no assets, or a file in the <c>shaders</c> folder cannot be read.</exception>
    public ShaderCompiler ShaderCompiler(ShaderTarget target = ShaderTarget.Native)
    {
        ThrowIfDisposed();

        nint compiler;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_shader_compiler_create_for(_handle, (uint)target, &compiler),
                nameof(AbyssFfi.abyss_shader_compiler_create_for));
        }

        return new ShaderCompiler(compiler);
    }
}
