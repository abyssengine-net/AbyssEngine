namespace Abyss.Core;

/// <summary>Which channel of its image a packed texture's channel reads.</summary>
public enum PackedChannelSource
{
    /// <summary>Its luma: red, green and blue weighed as Rec. 709 weighs them, which a gray image's are each.</summary>
    Gray,

    /// <summary>Its red.</summary>
    Red,

    /// <summary>Its green.</summary>
    Green,

    /// <summary>Its blue.</summary>
    Blue,

    /// <summary>Its alpha, one where it has none.</summary>
    Alpha,
}

/// <summary>
/// One channel of a packed texture as its import reads it: a channel of an image, as it is stored,
/// or a number; see <see cref="TextureImporter.ImportPacked"/>.
/// </summary>
/// <param name="File">The image it reads, its whole path; null where it holds <paramref name="Value"/>.</param>
/// <param name="From">Which of the image's channels it reads.</param>
/// <param name="Invert">Whether what it reads is turned over, one less it: a smoothness map read as roughness.</param>
/// <param name="Value">What it holds where it reads no image, from 0 to 1.</param>
public readonly record struct PackedChannel(string? File, PackedChannelSource From, bool Invert, float Value);
