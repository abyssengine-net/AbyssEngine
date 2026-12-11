using Abyss.Core.Scenes;

namespace Abyss.Core;

/// <summary>
/// A part of a model's mesh - what is drawn with one of its materials - as the model's sidecar keeps
/// it for the key the build writes of it: <c>Addresses.Models.Door.Meshes.Frame</c>.
/// </summary>
/// <param name="Label"><c>Mesh0/Primitive0</c>, what a load names it by after the model's path.</param>
/// <param name="Mesh">What the model calls the mesh it is a part of; empty for one it names nothing.</param>
/// <param name="Material">What the model calls the material it is drawn with, or that material's label where it names it nothing; null for the default.</param>
public sealed record MeshPartName(string Label, string Mesh, string? Material)
{
    /// <summary>Every part of every mesh of a model, in its order, as its import describes them.</summary>
    public static IReadOnlyList<MeshPartName> Of(ModelDescription described)
    {
        ArgumentNullException.ThrowIfNull(described);

        var parts = new List<MeshPartName>();
        foreach (ModelMesh mesh in described.Meshes)
        {
            foreach (ModelPrimitive part in mesh.Primitives)
            {
                string? material = part.Material is int at && at >= 0 && at < described.Materials.Count
                    ? described.Materials[at].Name ?? described.Materials[at].Label
                    : null;
                parts.Add(new MeshPartName(part.Label, mesh.Name ?? string.Empty, material));
            }
        }

        return parts;
    }
}

/// <summary>
/// One of a model's materials, as the model's sidecar keeps it for the key the build writes of it:
/// <c>Addresses.Models.Door.Materials.Stone</c>.
/// </summary>
/// <param name="Label"><c>Material0</c>, what a load names it by after the model's path.</param>
/// <param name="Name">What the model calls it; null for one it names nothing, which its Materials section calls by its label.</param>
public sealed record MaterialSlotName(string Label, string? Name)
{
    /// <summary>Every material of a model, in its order, as its import describes them.</summary>
    public static IReadOnlyList<MaterialSlotName> Of(ModelDescription described)
    {
        ArgumentNullException.ThrowIfNull(described);
        return [.. described.Materials.Select(material => new MaterialSlotName(material.Label, material.Name))];
    }
}

/// <summary>
/// One of a model's blend shapes, as the model's sidecar keeps it for the key the build writes of it:
/// <c>Addresses.Face.BlendShapes.Smile</c>.
/// </summary>
/// <param name="Name">What the model calls it.</param>
/// <param name="Index">Its place among its mesh's shapes, the same in every mesh of the model that has it; -1 where two meshes have it in different places, and a weight is set by its name.</param>
public sealed record BlendShapeName(string Name, int Index)
{
    /// <summary>Every blend shape of a model's meshes, each once, in the order they come.</summary>
    public static IReadOnlyList<BlendShapeName> Of(ModelDescription described)
    {
        ArgumentNullException.ThrowIfNull(described);

        var places = new Dictionary<string, int>(StringComparer.Ordinal);
        var order = new List<string>();
        foreach (ModelMesh mesh in described.Meshes)
        {
            for (int at = 0; at < mesh.Shapes.Count; at++)
            {
                string name = mesh.Shapes[at].Name;
                if (!places.TryGetValue(name, out int place))
                {
                    places[name] = at;
                    order.Add(name);
                }
                else if (place != at)
                {
                    places[name] = -1;
                }
            }
        }

        return [.. order.Select(name => new BlendShapeName(name, places[name]))];
    }
}

/// <summary>
/// One of a video's sound tracks, as the video's sidecar keeps it for the key the build writes of it:
/// <c>Addresses.Cutscenes.Intro.Tracks.Music</c>.
/// </summary>
/// <param name="Name">What the video calls it; empty for nothing.</param>
/// <param name="Language">Its language as the video says it, <c>eng</c>; <c>und</c> or empty for none.</param>
/// <param name="ByDefault">Whether it plays by default; the others start muted.</param>
public sealed record VideoTrackName(string Name, string Language, bool ByDefault)
{
    /// <summary>Every sound track of a video, in its order, as <see cref="VideoFiles.Describe"/> reads them.</summary>
    public static IReadOnlyList<VideoTrackName> Of(VideoDescription described)
    {
        ArgumentNullException.ThrowIfNull(described);
        return [.. described.Tracks.Select(track => new VideoTrackName(track.Name, track.Language, track.PlaysByDefault))];
    }
}

/// <summary>
/// What a model's sidecar keeps of its import: its clips, its meshes' parts, its materials and its
/// blend shapes, by their names, for the build's keys; and what packages bake of its meshes as it is
/// imported. A video's keeps its sound tracks the same way.
/// </summary>
/// <param name="Clips">Its clips' names, in the order its import found them.</param>
/// <param name="Meshes">Its meshes' parts, in the order its import found them.</param>
/// <param name="Materials">Its materials, in the order its import found them.</param>
internal sealed record ModelNames(IReadOnlyList<string> Clips, IReadOnlyList<MeshPartName> Meshes, IReadOnlyList<MaterialSlotName> Materials)
{
    /// <summary>Nothing kept: a file that is no model, or one not imported since.</summary>
    internal static readonly ModelNames None = new([], [], []);

    /// <summary>The bakers its meshes are baked by as it is imported, by their names, in order: <see cref="Schedule.BakeInEditor"/>.</summary>
    internal IReadOnlyList<string> Bakes { get; init; } = [];

    /// <summary>Its meshes' blend shapes, each once, in the order its import found them.</summary>
    internal IReadOnlyList<BlendShapeName> Shapes { get; init; } = [];

    /// <summary>A video's sound tracks, in its order.</summary>
    internal IReadOnlyList<VideoTrackName> Tracks { get; init; } = [];

    /// <summary>What a package's importer of the file is set to, its settings' fields as a JSON object (<see cref="FileImporter{TSettings}"/>); null where nothing is set.</summary>
    internal string? Importer { get; init; }

    /// <summary>What a package's or the game's importer made of the file, by label and kind, in order: what its key is the kind of.</summary>
    internal IReadOnlyList<(string Label, ImportedKind Kind)> Made { get; init; } = [];

    /// <summary>Whether it keeps nothing, which a sidecar then leaves out.</summary>
    internal bool SaysNothing => Clips.Count == 0 && Meshes.Count == 0 && Materials.Count == 0 && Bakes.Count == 0 && Shapes.Count == 0 && Tracks.Count == 0 && Importer is null && Made.Count == 0;

    /// <summary>Whether it keeps what <paramref name="other"/> does.</summary>
    internal bool Same(ModelNames other) =>
        Clips.SequenceEqual(other.Clips, StringComparer.Ordinal) && Meshes.SequenceEqual(other.Meshes) && Materials.SequenceEqual(other.Materials)
        && Bakes.SequenceEqual(other.Bakes, StringComparer.Ordinal) && Shapes.SequenceEqual(other.Shapes) && Tracks.SequenceEqual(other.Tracks)
        && string.Equals(Importer, other.Importer, StringComparison.Ordinal) && Made.SequenceEqual(other.Made);
}
