namespace Abyss.Editor.ViewModels;

/// <summary>What a piece of a store page's gallery is.</summary>
public enum StoreMediaKind
{
    /// <summary>A picture: PNG, JPEG or WebP.</summary>
    Picture,

    /// <summary>A video: MP4, H.264 with AAC sound.</summary>
    Video,

    /// <summary>A 3D model: glTF's binary file, <c>.glb</c>.</summary>
    Model,

    /// <summary>A sound: MP3, Ogg Vorbis, WAV or FLAC.</summary>
    Sound,
}

/// <summary>A piece of a store page's gallery, at addresses the website signed for an hour.</summary>
/// <param name="Id">Its id, which names it as long as its file is the same.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Url">Its file.</param>
/// <param name="Poster">A video's first frame or a model's picture; null for none.</param>
/// <param name="Caption">What it shows, or a sound's title; null for none.</param>
/// <param name="Width">A picture's or video's width in pixels; null where unknown.</param>
/// <param name="Height">A picture's or video's height in pixels; null where unknown.</param>
/// <param name="Duration">A video's or sound's length in seconds; null where unknown.</param>
/// <param name="Waveform">A sound's loudness from its start to its end, each 0 to 255; empty for none.</param>
/// <param name="Size">Its file's size in bytes.</param>
public sealed record StoreMedia(
    string Id,
    StoreMediaKind Kind,
    Uri Url,
    Uri? Poster,
    string? Caption,
    int? Width,
    int? Height,
    double? Duration,
    IReadOnlyList<byte> Waveform,
    long Size);

/// <summary>An entry of a store page's gallery: a picture, video or model, or every sound, as one playlist.</summary>
/// <param name="Media">The picture, video or model; null for the playlist.</param>
/// <param name="Sounds">The playlist's sounds, in order; empty for the rest.</param>
public sealed record StoreGalleryEntry(StoreMedia? Media, IReadOnlyList<StoreMedia> Sounds);

/// <summary>
/// Where a picture is read from - a web address, a file, or a file in a package's archive - named by a key that stays
/// its own as long as what it reads is the same.
/// </summary>
/// <param name="Key">What names it.</param>
/// <param name="Url">The web address it downloads from; null for one on disk.</param>
/// <param name="File">The file it is, or the archive it is in; null for one on the web.</param>
/// <param name="Entry">Its path in the archive <paramref name="File"/>; null for a file of its own.</param>
public sealed record PictureSource(string Key, Uri? Url = null, string? File = null, string? Entry = null);

/// <summary>A README the Package Manager shows, and where each picture it shows is read from, by its path in the package.</summary>
/// <param name="Document">The README.</param>
/// <param name="Pictures">Its pictures, by their paths, <c>docs/grid.png</c>; one it links that is not here is said in words.</param>
public sealed record ShownReadme(ReadmeDocument Document, IReadOnlyDictionary<string, PictureSource> Pictures);
