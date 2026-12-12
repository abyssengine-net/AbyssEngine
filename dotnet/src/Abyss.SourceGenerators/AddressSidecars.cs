using System;
using System.Collections.Generic;
using System.Linq;
using Abyss.Core;

namespace Abyss.SourceGenerators;

/// <summary>What a game's assets' sidecars say of their addresses, as the generator and the analyzer both read them.</summary>
/// <param name="Entries">The addressable files a key loads.</param>
/// <param name="Labels">Every label an addressable file carries, as often as each does.</param>
/// <param name="Paths">Every asset's path under the assets, addressable or not.</param>
/// <param name="Addresses">Every address a file is loaded by, of a kind a key loads or not.</param>
internal sealed record AddressProject(List<AddressEntry> Entries, List<string> Labels, HashSet<string> Paths, HashSet<string> Addresses);

/// <summary>
/// Reads a game's assets' sidecars for their addresses: a file's own, or, inside a folder ticked
/// Addressable, the folder's and its path inside it, with the folder's labels - the outermost such
/// folder, as the editor has it.
/// </summary>
internal static class AddressSidecars
{
    /// <summary>A sidecar's extension.</summary>
    internal const string Extension = ".abyss";

    /// <summary>What a sidecar says that a key is made of.</summary>
    private sealed record Held(string Path, string? Id, string? Address, List<string> Labels, List<string> Clips, List<AddressMesh> Meshes, List<AddressMaterial> Materials, List<AddressShape> Shapes)
    {
        /// <summary>A video's sound tracks.</summary>
        internal List<AddressTrack> Tracks { get; init; } = [];

        /// <summary>The kind of the first thing an importer made of the file, <c>Font</c>; null for none.</summary>
        internal string? Made { get; init; }

        /// <summary>The kind of the first thing an importer made of the file where it is a data asset, as its key's type names it; null for none.</summary>
        internal string? MadeType { get; init; }

        /// <summary>A sliced image file's slices' names, in order.</summary>
        internal List<string> Slices { get; init; } = [];

        /// <summary>The images an importer made of the file, in order.</summary>
        internal List<AddressImage> Images { get; init; } = [];

        /// <summary>The data assets an importer made of the file, in order.</summary>
        internal List<AddressData> Data { get; init; } = [];

        /// <summary>The sounds an importer made of the file, by their labels in order.</summary>
        internal List<string> Sounds { get; init; } = [];

        /// <summary>The meshes an importer made of the file, by their labels in order.</summary>
        internal List<string> MadeMeshes { get; init; } = [];

        /// <summary>The materials an importer made of the file, by their labels in order.</summary>
        internal List<string> MadeMaterials { get; init; } = [];

        /// <summary>The clips an importer made of the file, by their labels in order.</summary>
        internal List<string> MadeClips { get; init; } = [];

        /// <summary>The prefabs an importer made of the file, by their labels in order.</summary>
        internal List<string> MadePrefabs { get; init; } = [];
    }

    /// <summary>A data asset's file's extension, whose text says its kind.</summary>
    private const string DataAsset = ".asset";

    /// <summary>What the sidecars under <paramref name="assets"/> say; nothing where the assets are not named.</summary>
    internal static AddressProject Read(IEnumerable<(string Path, string? Text)> found, string? assets)
    {
        var read = new AddressProject([], [], new HashSet<string>(StringComparer.OrdinalIgnoreCase), new HashSet<string>(StringComparer.Ordinal));
        if (assets is null)
        {
            return read;
        }

        string root = Normal(assets).TrimEnd('/') + "/";
        var held = new Dictionary<string, Held>(StringComparer.OrdinalIgnoreCase);

        // What each localized asset shows by default, which its key is the kind of, and the kind of
        // each data asset's file, which its key is typed by.
        var defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var kinds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string path, string? text) in found)
        {
            string normal = Normal(path);
            if (text is not null && normal.EndsWith(AddressCodeNames.Localized, StringComparison.OrdinalIgnoreCase) && normal.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                && DefaultOf(text) is { } shown)
            {
                defaults[normal.Substring(root.Length)] = shown;
            }

            if (text is not null && normal.EndsWith(DataAsset, StringComparison.OrdinalIgnoreCase) && normal.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                && AddressCodeNames.DataTypeName(KindOfData(text)) is { } typed)
            {
                kinds[normal.Substring(root.Length)] = typed;
            }
        }

        foreach ((string path, string? text) in found)
        {
            string normal = Normal(path);
            if (text is null || normal.Length <= root.Length + Extension.Length || !normal.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !normal.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string relative = normal.Substring(root.Length, normal.Length - root.Length - Extension.Length);
            if (ReadSidecar(relative, text) is { } sidecar)
            {
                held[relative] = sidecar;
            }
        }

        // A sidecar is a folder's where another lies under it: what is read is files, not folders.
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in held.Keys)
        {
            for (int slash = path.IndexOf('/'); slash > 0; slash = path.IndexOf('/', slash + 1))
            {
                folders.Add(path.Substring(0, slash));
            }
        }

        foreach (Held item in held.Values.OrderBy(item => item.Path, StringComparer.OrdinalIgnoreCase))
        {
            if (folders.Contains(item.Path) || item.Id is null)
            {
                continue;
            }

            read.Paths.Add(item.Path);

            // Through the outermost addressable folder it is in, or its own.
            string? address = item.Address;
            List<string> carried = item.Labels;
            for (int slash = item.Path.IndexOf('/'); slash > 0; slash = item.Path.IndexOf('/', slash + 1))
            {
                if (held.TryGetValue(item.Path.Substring(0, slash), out Held? folder) && folder.Address is not null)
                {
                    address = folder.Address + "/" + item.Path.Substring(slash + 1);
                    carried = folder.Labels;
                    break;
                }
            }

            if (address is null || address.IndexOf('#') >= 0)
            {
                continue;
            }

            read.Addresses.Add(address);
            read.Labels.AddRange(carried);
            // A file of a kind the engine reads by its extension, or one an importer of a package's or
            // the game's made something of, which its address loads.
            if ((AddressCodeNames.KindOf(item.Path, defaults.TryGetValue(item.Path, out string? localizes) ? localizes : null) ?? AddressCodeNames.KindOfMade(item.Made)) is { } kind)
            {
                // A model's clips, or those an importer made of the file, on its own key as a model's are.
                IReadOnlyList<string> clips = kind.Word == "Model" ? item.Clips
                    : item.Made is not null ? item.MadeClips
                    : Array.Empty<string>();
                // A model's meshes and materials, or those an importer made of the file, each named by its label.
                IReadOnlyList<AddressMesh> meshes = kind.Word == "Model" ? item.Meshes
                    : item.Made is not null ? [.. item.MadeMeshes.Select(label => new AddressMesh(label, label, null))]
                    : Array.Empty<AddressMesh>();
                IReadOnlyList<AddressMaterial> materials = kind.Word == "Model" ? item.Materials
                    : item.Made is not null ? [.. item.MadeMaterials.Select(label => new AddressMaterial(label, label))]
                    : Array.Empty<AddressMaterial>();
                // An imported file's own key is the first thing its import made, its slices with it,
                // and the images, data assets, sounds and prefabs it made are on it; a data asset's is typed by
                // its kind, and one of no kind a type can name has none.
                bool imported = item.Made is not null;
                IReadOnlyList<AddressImage> images = imported ? item.Images : Array.Empty<AddressImage>();
                IReadOnlyList<AddressData> data = imported ? item.Data : Array.Empty<AddressData>();
                IReadOnlyList<string> sounds = imported ? item.Sounds : Array.Empty<string>();
                IReadOnlyList<string> slices = kind.Kind != AddressKind.Image ? Array.Empty<string>()
                    : item.Made == "Image" ? (images.Count > 0 ? images[0].Slices : Array.Empty<string>())
                    : item.Slices;
                string? typed = kind.Kind != AddressKind.Data ? null
                    : item.Made == "Data" ? item.MadeType
                    : kinds.TryGetValue(item.Path, out string? named) ? named : null;
                if (kind.Kind == AddressKind.Data && typed is null)
                {
                    continue;
                }

                read.Entries.Add(new AddressEntry(address, item.Path, item.Id, kind.Kind, kind.Word, clips, meshes, materials)
                {
                    Shapes = kind.Word == "Model" ? item.Shapes : Array.Empty<AddressShape>(),
                    Tracks = kind.Kind == AddressKind.Video ? item.Tracks : Array.Empty<AddressTrack>(),
                    Slices = slices,
                    Images = images,
                    Data = data,
                    DataType = typed,
                    Sounds = sounds,
                    Prefabs = imported ? item.MadePrefabs : Array.Empty<string>(),
                });
            }
        }

        return read;
    }

    /// <summary>
    /// Every shader under <paramref name="shaders"/> that has an identity, a key each, addressable or
    /// not, since every one is packed: a game's by its path in its shaders folder, <c>glow.wesl</c>, a
    /// package's after the package's id, <c>acme.demo://noise.wesl</c>, as the engine names them.
    /// WESL's and plain WGSL's alike, each with the values and textures its own text, among
    /// <paramref name="found"/>, says it takes (<see cref="ShaderSource"/>).
    /// </summary>
    internal static List<AddressEntry> ReadShaders(IEnumerable<(string Path, string? Text)> found, string? shaders, string? package)
    {
        var entries = new List<AddressEntry>();
        if (shaders is null)
        {
            return entries;
        }

        string root = Normal(shaders).TrimEnd('/') + "/";

        // The shaders' own text beside their sidecars, for the values and textures each takes.
        var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string path, string? text) in found)
        {
            if (text is not null && IsShader(path))
            {
                sources[Normal(path)] = text;
            }
        }

        foreach ((string path, string? text) in found)
        {
            string normal = Normal(path);
            if (text is null || !normal.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) || !IsShader(normal.Substring(0, normal.Length - Extension.Length)) || !normal.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string relative = normal.Substring(root.Length, normal.Length - root.Length - Extension.Length);
            if (ReadSidecar(relative, text) is { Id: { } id })
            {
                (List<AddressShaderValue> values, List<string> textures) = sources.TryGetValue(normal.Substring(0, normal.Length - Extension.Length), out string? source)
                    ? ShaderSource.Read(source)
                    : ([], []);
                entries.Add(new AddressEntry(package is null ? relative : package + "://" + relative, relative, id, AddressKind.Shader, "Shader", Array.Empty<string>(), Array.Empty<AddressMesh>(), Array.Empty<AddressMaterial>())
                {
                    Values = values,
                    Textures = textures,
                });
            }
        }

        return [.. entries.OrderBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>What a sidecar says that a key is made of, or null for one that cannot be read.</summary>
    private static Held? ReadSidecar(string relative, string text)
    {
        try
        {
            if (MiniJson.Read(text) is not Dictionary<string, object?> sidecar)
            {
                return null;
            }

            string? id = sidecar.TryGetValue("guid", out object? guid) && guid is string written && Guid.TryParse(written, out Guid parsed)
                ? parsed.ToString("N")
                : null;
            string? address = sidecar.TryGetValue("address", out object? said) && said is string given && given.Length > 0 ? given : null;
            return new Held(relative, id, address, Strings(sidecar, "labels"), Strings(sidecar, "clips"), Meshes(sidecar), Materials(sidecar), Shapes(sidecar))
            {
                Tracks = Tracks(sidecar),
                Made = FirstMade(sidecar),
                MadeType = AddressCodeNames.DataTypeName(FirstMade(sidecar, "type")),
                Slices = SlicesOf(sidecar),
                Images = MadeImages(sidecar),
                Data = MadeData(sidecar),
                Sounds = MadeLabels(sidecar, "Sound"),
                MadeMeshes = MadeLabels(sidecar, "Mesh"),
                MadeMaterials = MadeLabels(sidecar, "Material"),
                MadeClips = MadeLabels(sidecar, "Clip"),
                MadePrefabs = MadeLabels(sidecar, "Prefab"),
            };
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>A model's meshes' parts, as its sidecar keeps them: each by its label, its mesh's name and its material's.</summary>
    private static List<AddressMesh> Meshes(Dictionary<string, object?> sidecar)
    {
        var parts = new List<AddressMesh>();
        if (sidecar.TryGetValue("meshes", out object? value) && value is List<object?> listed)
        {
            foreach (Dictionary<string, object?> part in listed.OfType<Dictionary<string, object?>>())
            {
                if (part.TryGetValue("label", out object? label) && label is string { Length: > 0 } labeled)
                {
                    parts.Add(new AddressMesh(
                        labeled,
                        part.TryGetValue("mesh", out object? mesh) && mesh is string named ? named : string.Empty,
                        part.TryGetValue("material", out object? material) && material is string drawn ? drawn : null));
                }
            }
        }

        return parts;
    }

    /// <summary>A model's blend shapes, as its sidecar keeps them: each by its name and its place, -1 where its meshes differ in it.</summary>
    private static List<AddressShape> Shapes(Dictionary<string, object?> sidecar)
    {
        var shapes = new List<AddressShape>();
        if (sidecar.TryGetValue("blendShapes", out object? value) && value is List<object?> listed)
        {
            foreach (Dictionary<string, object?> shape in listed.OfType<Dictionary<string, object?>>())
            {
                if (shape.TryGetValue("name", out object? name) && name is string { Length: > 0 } named)
                {
                    int index = shape.TryGetValue("index", out object? place) && place is double at ? (int)at : -1;
                    shapes.Add(new AddressShape(named, index));
                }
            }
        }

        return shapes;
    }

    /// <summary>A video's sound tracks, as its sidecar keeps them: each by its name, its language and whether it plays by default.</summary>
    private static List<AddressTrack> Tracks(Dictionary<string, object?> sidecar)
    {
        var tracks = new List<AddressTrack>();
        if (sidecar.TryGetValue("tracks", out object? value) && value is List<object?> listed)
        {
            foreach (Dictionary<string, object?> track in listed.OfType<Dictionary<string, object?>>())
            {
                tracks.Add(new AddressTrack(
                    track.TryGetValue("name", out object? name) && name is string named ? named : string.Empty,
                    track.TryGetValue("language", out object? language) && language is string spoken ? spoken : string.Empty,
                    track.TryGetValue("default", out object? plays) && plays is true));
            }
        }

        return tracks;
    }

    /// <summary>
    /// An image file's slices' names, in order, as its sidecar's import block keeps them: an image of the
    /// Sprite type cut Multiple; none for any other.
    /// </summary>
    private static List<string> SlicesOf(Dictionary<string, object?> sidecar)
    {
        var names = new List<string>();
        if (sidecar.TryGetValue("import", out object? value) && value is Dictionary<string, object?> import
            && import.TryGetValue("type", out object? type) && type is "sprite"
            && import.TryGetValue("spriteMode", out object? mode) && mode is "multiple"
            && import.TryGetValue("slices", out object? listed) && listed is List<object?> slices)
        {
            foreach (Dictionary<string, object?> slice in slices.OfType<Dictionary<string, object?>>())
            {
                if (slice.TryGetValue("name", out object? name) && name is string { Length: > 0 } named)
                {
                    names.Add(named);
                }
            }
        }

        return names;
    }

    /// <summary>The images an importer made of a file, in order, as its sidecar keeps what it made: each by its label and its slices' names.</summary>
    private static List<AddressImage> MadeImages(Dictionary<string, object?> sidecar)
    {
        var images = new List<AddressImage>();
        if (sidecar.TryGetValue("made", out object? value) && value is List<object?> listed)
        {
            foreach (Dictionary<string, object?> made in listed.OfType<Dictionary<string, object?>>())
            {
                if (made.TryGetValue("kind", out object? kind) && kind is "Image" && made.TryGetValue("label", out object? label) && label is string { Length: > 0 } labeled)
                {
                    List<string> slices = made.TryGetValue("slices", out object? cut) && cut is List<object?> names
                        ? [.. names.OfType<string>().Where(name => name.Length > 0)]
                        : [];
                    images.Add(new AddressImage(labeled, slices));
                }
            }
        }

        return images;
    }

    /// <summary>The data assets an importer made of a file, in order, as its sidecar keeps what it made: each by its label and its kind, one of no kind a type can name left out.</summary>
    private static List<AddressData> MadeData(Dictionary<string, object?> sidecar)
    {
        var data = new List<AddressData>();
        if (sidecar.TryGetValue("made", out object? value) && value is List<object?> listed)
        {
            foreach (Dictionary<string, object?> made in listed.OfType<Dictionary<string, object?>>())
            {
                if (made.TryGetValue("kind", out object? kind) && kind is "Data" && made.TryGetValue("label", out object? label) && label is string { Length: > 0 } labeled
                    && made.TryGetValue("type", out object? type) && AddressCodeNames.DataTypeName(type as string) is { } typed)
                {
                    data.Add(new AddressData(labeled, typed));
                }
            }
        }

        return data;
    }

    /// <summary>The labels of what an importer made of a file of <paramref name="kind"/>, in order, as its sidecar keeps what it made.</summary>
    private static List<string> MadeLabels(Dictionary<string, object?> sidecar, string kind)
    {
        var labels = new List<string>();
        if (sidecar.TryGetValue("made", out object? value) && value is List<object?> listed)
        {
            foreach (Dictionary<string, object?> made in listed.OfType<Dictionary<string, object?>>())
            {
                if (made.TryGetValue("kind", out object? said) && said as string == kind && made.TryGetValue("label", out object? label) && label is string { Length: > 0 } labeled)
                {
                    labels.Add(labeled);
                }
            }
        }

        return labels;
    }

    /// <summary>The kind a data asset's file says it is, by its struct's full name; null for one that says none, or cannot be read.</summary>
    private static string? KindOfData(string text)
    {
        try
        {
            return MiniJson.Read(text) is Dictionary<string, object?> file && file.TryGetValue("type", out object? type) && type is string { Length: > 0 } named ? named : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>The kind of the first thing an importer made of a file, as its sidecar keeps what it made; null for nothing.</summary>
    /// <param name="sidecar">The sidecar, read.</param>
    /// <param name="what">What of it: its <c>kind</c>, or a data asset's <c>type</c>.</param>
    private static string? FirstMade(Dictionary<string, object?> sidecar, string what = "kind") =>
        sidecar.TryGetValue("made", out object? value) && value is List<object?> listed
            && listed.OfType<Dictionary<string, object?>>().FirstOrDefault() is { } first
            && first.TryGetValue(what, out object? kind) && kind is string named
            ? named
            : null;

    /// <summary>A model's materials, as its sidecar keeps them: each by its label and its name.</summary>
    private static List<AddressMaterial> Materials(Dictionary<string, object?> sidecar)
    {
        var slots = new List<AddressMaterial>();
        if (sidecar.TryGetValue("materials", out object? value) && value is List<object?> listed)
        {
            foreach (Dictionary<string, object?> slot in listed.OfType<Dictionary<string, object?>>())
            {
                if (slot.TryGetValue("label", out object? label) && label is string { Length: > 0 } labeled)
                {
                    slots.Add(new AddressMaterial(labeled, slot.TryGetValue("name", out object? name) && name is string named ? named : null));
                }
            }
        }

        return slots;
    }

    /// <summary>What a localized asset's file names as its default; null for one that names none, or cannot be read.</summary>
    private static string? DefaultOf(string text)
    {
        try
        {
            return MiniJson.Read(text) is Dictionary<string, object?> file && file.TryGetValue("default", out object? shown) && shown is string { Length: > 0 } path ? path : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static List<string> Strings(Dictionary<string, object?> sidecar, string name) =>
        sidecar.TryGetValue(name, out object? value) && value is List<object?> listed
            ? listed.OfType<string>().Where(text => text.Length > 0).ToList()
            : new List<string>();

    private static string Normal(string path) => path.Replace('\\', '/');

    /// <summary>Whether the keys are made of the file at <paramref name="path"/>: a sidecar, a localized asset, a data asset or a shader.</summary>
    internal static bool Reads(string path) =>
        path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) || path.EndsWith(AddressCodeNames.Localized, StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(DataAsset, StringComparison.OrdinalIgnoreCase) || IsShader(path);

    /// <summary>Whether <paramref name="path"/> is a shader's own file: WESL or plain WGSL.</summary>
    internal static bool IsShader(string path) =>
        path.EndsWith(".wesl", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".wgsl", StringComparison.OrdinalIgnoreCase);
}
