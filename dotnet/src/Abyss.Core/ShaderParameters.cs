using System.ComponentModel;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A value a game's shader takes, named by the build from the struct the shader's values are and typed by what it
/// holds: <c>Shaders.Glow.Speed</c> is a <see cref="float"/>, <c>Shaders.Glow.GlowColor</c> a <see cref="Color"/>.
/// Set on a material running the shader with <see cref="World.Set{T}"/>, so a value the shader does not take, or one
/// of another type, is a build error.
/// </summary>
/// <typeparam name="T">
/// What it holds: a <see cref="float"/>, <see cref="int"/> or <see cref="uint"/>, a <see cref="Vector2"/>,
/// <see cref="Vector3"/> or <see cref="Vector4"/> of floats, a <see cref="Color"/>, or a <see cref="Matrix4x4"/>.
/// </typeparam>
public sealed class ShaderParameter<T>
    where T : unmanaged
{
    private ShaderParameter(string name) => Name = name;

    /// <summary>What the shader calls it.</summary>
    public string Name { get; }

    /// <summary>A key for the shader's value <paramref name="name"/>; for the keys a game's build writes.</summary>
    /// <exception cref="NotSupportedException"><typeparamref name="T"/> is no value a shader takes.</exception>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static ShaderParameter<T> Of(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        _ = ShaderParameters.WordsOf<T>();
        return new ShaderParameter<T>(name);
    }

    /// <inheritdoc/>
    public override string ToString() => Name;
}

/// <summary>
/// A texture a game's shader takes, named by the build from the shader: <c>Shaders.Water.Ripples</c>, set on a
/// material running it with <see cref="World.SetTexture(MaterialId, ShaderTexture, ImageId?)"/>.
/// </summary>
public sealed class ShaderTexture
{
    private ShaderTexture(string name) => Name = name;

    /// <summary>What the shader calls it.</summary>
    public string Name { get; }

    /// <summary>A key for the shader's texture <paramref name="name"/>; for the keys a game's build writes.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static ShaderTexture Of(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        return new ShaderTexture(name);
    }

    /// <inheritdoc/>
    public override string ToString() => Name;
}

/// <summary>What the values a shader takes are, as words.</summary>
internal static class ShaderParameters
{
    /// <summary>How many 32-bit words a value of <typeparamref name="T"/> is: what the shader reads of it.</summary>
    /// <exception cref="NotSupportedException"><typeparamref name="T"/> is no value a shader takes.</exception>
    public static int WordsOf<T>()
        where T : unmanaged =>
        typeof(T) == typeof(float) || typeof(T) == typeof(int) || typeof(T) == typeof(uint) ? 1
        : typeof(T) == typeof(Vector2) ? 2
        : typeof(T) == typeof(Vector3) ? 3
        : typeof(T) == typeof(Vector4) || typeof(T) == typeof(Color) ? 4
        : typeof(T) == typeof(Matrix4x4) ? 16
        : throw new NotSupportedException($"A shader takes no {typeof(T).Name}: its values are 32-bit numbers, vectors of floats, colors and 4x4 matrices.");
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Sets a material's value by its key, which the build writes from the shader: <c>world.Set(material,
    /// Shaders.Glow.Speed, 2f)</c>. A vector is all of it, a matrix row by row as <see cref="SetMatrix"/> takes one.
    /// </summary>
    /// <remarks>
    /// For everything drawn with the material, as <see cref="UpdateMaterial"/> is: to change one entity's alone,
    /// give it a copy first (<see cref="CopyMaterial"/>). Makes no garbage, so a system may set it every frame.
    /// A <see cref="Color"/> is converted to the linear numbers the shader reads, and a color of three leaves
    /// out its alpha.
    /// </remarks>
    /// <exception cref="AbyssException">
    /// The material runs no shader, or one that does not take this value: a key of another shader's.
    /// </exception>
    public void Set<T>(MaterialId material, ShaderParameter<T> parameter, T value)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(parameter);
        if (typeof(T) == typeof(Color))
        {
            Vector4 linear = Unsafe.As<T, Color>(ref value).ToLinear();
            SetWords(material, parameter.Name, MemoryMarshal.Cast<Vector4, uint>(MemoryMarshal.CreateReadOnlySpan(ref linear, 1)));
            return;
        }

        SetWords(material, parameter.Name, MemoryMarshal.Cast<T, uint>(MemoryMarshal.CreateReadOnlySpan(ref value, 1)));
    }

    /// <summary>What a material's value holds, by its key: <c>world.Get(material, Shaders.Glow.Speed)</c>.</summary>
    /// <exception cref="AbyssException">As <see cref="Set{T}"/>.</exception>
    /// <exception cref="InvalidOperationException">The material's shader holds the value as another type.</exception>
    public T Get<T>(MaterialId material, ShaderParameter<T> parameter)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(parameter);
        ThrowIfDisposed();

        T value = default;
        Span<uint> words = MemoryMarshal.Cast<T, uint>(MemoryMarshal.CreateSpan(ref value, 1));
        uint count;
        fixed (uint* buffer = words)
        {
            lock (_assets)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_material_value(_handle, material.Value, parameter.Name, buffer, (uint)words.Length, &count));
            }
        }

        if (typeof(T) == typeof(Color) && count is 3 or 4)
        {
            Vector4 linear = Unsafe.As<T, Vector4>(ref value);
            Color color = Color.FromLinear(count == 3 ? linear with { W = 1f } : linear);
            return Unsafe.As<Color, T>(ref color);
        }

        return count == words.Length
            ? value
            : throw new InvalidOperationException($"The material's '{parameter.Name}' holds {count} numbers, and a {typeof(T).Name} is {words.Length}.");
    }

    /// <summary>Sets a material's texture by its key, or clears it to none: <c>world.SetTexture(material, Shaders.Water.Ripples, image)</c>.</summary>
    /// <exception cref="AbyssException">As <see cref="SetTexture(MaterialId, string, ImageId?)"/>.</exception>
    public void SetTexture(MaterialId material, ShaderTexture texture, ImageId? image)
    {
        ArgumentNullException.ThrowIfNull(texture);
        SetTexture(material, texture.Name, image);
    }
}
