using System.Text.RegularExpressions;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What Create Localized Asset found using the file it made a localized asset of: the project's files
/// naming it, and how many of the open scenes' entities do, which the editor asks whether to have use
/// the localized asset instead (<see cref="EditorViewModel.UseLocalizedThere"/>).
/// </summary>
/// <param name="From">The file the localized asset was made of, its default.</param>
/// <param name="To">The localized asset.</param>
/// <param name="Files">Each file naming it, but the open scenes', with what it says naming the localized asset instead.</param>
public sealed record LocalizedQuestion(LocalizedFile From, LocalizedFile To, IReadOnlyList<FileText> Files)
{
    private int _inOpen = -1;

    /// <summary>How many of the open scenes' entities name it, once the engine has counted them; -1 until then.</summary>
    public int InOpen
    {
        get => Volatile.Read(ref _inOpen);
        internal set => Volatile.Write(ref _inOpen, value);
    }

    /// <summary>Whether the engine has counted the open scenes' uses.</summary>
    public bool Counted => InOpen >= 0;

    /// <summary>The files it is used in, each by its name.</summary>
    public IReadOnlyList<string> Places { get; init; } = [];

    /// <summary>The scenes open in the editor's world, each by its file's name: where <see cref="InOpen"/> are.</summary>
    public IReadOnlyList<string> Open { get; init; } = [];

    /// <summary>Where it is used, each by its file's name, once counted: the open scenes where their entities use it, then the files.</summary>
    public IReadOnlyList<string> Everywhere => [.. (InOpen > 0 ? Open : []), .. Places];
}

/// <summary>
/// The uses of a file of the project's, and each made a use of a localized asset in its place: in a
/// scene, a prefab, a UI document, a material, a clip, a data asset or a stylesheet on the disk, and
/// in the entities of the scenes open in the editor's world.
/// </summary>
/// <remarks>
/// A file names another by its path and its identity, both written as JSON strings — a scene's asset,
/// a sprite's image, a material's texture — or, a stylesheet, a font by its path in an
/// <c>@font-face</c>'s <c>src</c>; each is written naming the localized asset instead. A localized
/// asset's own file is left as it is, as it names its default.
/// </remarks>
public static partial class LocalizedUses
{
    /// <summary>
    /// Every file under the assets that names <paramref name="from"/>, but those of
    /// <paramref name="open"/>, the scenes the editor's world holds, with what it says naming
    /// <paramref name="to"/> instead, in the order of their paths.
    /// </summary>
    public static List<FileText> InFiles(AssetDatabase database, LocalizedFile from, LocalizedFile to, IReadOnlyCollection<string> open)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(open);
        List<FileText> found = [];
        foreach ((string path, _) in database.Files.OrderBy(file => file.Path, StringComparer.Ordinal))
        {
            if (open.Contains(path, StringComparer.OrdinalIgnoreCase) || !Names(path) || database.FileOf(path) is not { } file)
            {
                continue;
            }

            try
            {
                string text = File.ReadAllText(file);
                if (Rewritten(path, text, from, to) is { } after)
                {
                    found.Add(new FileText(file, text, after));
                }
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                Log.Write(LogSeverity.Warning, "assets", $"{path} could not be read for what it names: {refused.Message}");
            }
        }

        return found;
    }

    /// <summary>Whether a file of <paramref name="path"/>'s kind can name an image, a sound or a font.</summary>
    public static bool Names(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return !LocalizedAsset.Is(path)
            && (path.EndsWith(SceneFile.SceneExtension, StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(SceneFile.PrefabExtension, StringComparison.OrdinalIgnoreCase)
                || UiDocumentFiles.Is(path)
                || MaterialFiles.Is(path)
                || AnimationClipFiles.Is(path)
                || DataAssetFile.Is(path)
                || StyleSheetFiles.Is(path));
    }

    /// <summary>What a file of <paramref name="path"/>'s kind says naming <paramref name="to"/> where it named <paramref name="from"/>; null where it names it nowhere.</summary>
    public static string? Rewritten(string path, string text, LocalizedFile from, LocalizedFile to)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(text);
        string after = StyleSheetFiles.Is(path) ? InSheet(path, text, from.Path, to.Path) : InJson(text, from, to);
        return after == text ? null : after;
    }

    /// <summary>JSON naming <paramref name="to"/> where it named <paramref name="from"/>, by its path or its identity, each a whole string.</summary>
    public static string InJson(string text, LocalizedFile from, LocalizedFile to)
    {
        ArgumentNullException.ThrowIfNull(text);
        string after = text.Replace($"\"{from.Path}\"", $"\"{to.Path}\"", StringComparison.Ordinal);
        if (from.Id.Known && to.Id.Known)
        {
            after = after.Replace($"\"{from.Id}\"", $"\"{to.Id}\"", StringComparison.OrdinalIgnoreCase);
        }

        return after;
    }

    /// <summary>
    /// A stylesheet at <paramref name="sheet"/> naming <paramref name="to"/> where it named
    /// <paramref name="from"/>, by a <c>url()</c>, with any quotes or none, or a string: a font an
    /// <c>@font-face</c>'s <c>src</c> names, and an image a rule names, which the engine reads
    /// localized too. Each is found by the file it names, from the sheet's folder or from the root
    /// after a slash, and written as it was (<see cref="StyleSheetFiles.Written"/>).
    /// </summary>
    public static string InSheet(string sheet, string css, string from, string to)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(css);
        bool Names(string written) => string.Equals(StyleSheetFiles.Resolved(sheet, written), from, StringComparison.Ordinal);
        string after = Regex.Replace(
            css,
            """(url\(\s*)(["']?)([^"')\s]+)\2(\s*\))""",
            match => Names(match.Groups[3].Value)
                ? $"{match.Groups[1].Value}{match.Groups[2].Value}{StyleSheetFiles.Written(sheet, to, match.Groups[3].Value)}{match.Groups[2].Value}{match.Groups[4].Value}"
                : match.Value);
        return Regex.Replace(
            after,
            """(["'])([^"']+)\1""",
            match => Names(match.Groups[2].Value)
                ? $"{match.Groups[1].Value}{StyleSheetFiles.Written(sheet, to, match.Groups[2].Value)}{match.Groups[1].Value}"
                : match.Value);
    }

    /// <summary>How many of the entities in <paramref name="world"/> — the open scenes', as the editor holds them — name <paramref name="from"/>. Engine thread.</summary>
    public static int CountInWorld(World world, LocalizedFile from, LocalizedFile to) => Find(world, from, to, apply: false).Count;

    /// <summary>
    /// Has every entity in <paramref name="world"/> — the open scenes', as the editor holds them — that names <paramref name="from"/> name
    /// <paramref name="to"/> instead, and gives the changes that did it, named <paramref name="name"/>,
    /// to undo. Engine thread.
    /// </summary>
    public static List<Change> UseInWorld(World world, LocalizedFile from, LocalizedFile to, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        List<Change> changes = [];
        List<FieldEdit> before = [];
        List<FieldEdit> after = [];
        foreach (Use use in Find(world, from, to, apply: true))
        {
            if (use.Choice is { } choice)
            {
                changes.Add(new ChoiceChange(use.Entity, use.Component, choice.Path, choice.Before, choice.After, name));
            }
            else
            {
                before.AddRange(Halves(use, from.Id));
                after.AddRange(Halves(use, to.Id));
            }
        }

        if (before.Count > 0)
        {
            changes.Add(new FieldsChange(before, after, name));
        }

        return changes;
    }

    /// <summary>A use of a file by an entity's component: an enum of Bevy's naming it, or a reference by its identity at an offset.</summary>
    private sealed record Use(ulong Entity, ComponentId Component, (string Path, string Before, string After)? Choice, int Offset);

    /// <summary>The two numbers a reference holds an identity as, each a write.</summary>
    private static FieldEdit[] Halves(Use use, AssetGuid id) =>
    [
        new FieldEdit(use.Entity, use.Component, use.Offset, FieldKind.U64, FieldValue.Whole(id.Low)),
        new FieldEdit(use.Entity, use.Component, use.Offset + 8, FieldKind.U64, FieldValue.Whole(id.High)),
    ];

    /// <summary>Each use of <paramref name="from"/> by the world's entities, written naming <paramref name="to"/> as it is found where <paramref name="apply"/>.</summary>
    private static List<Use> Find(World world, LocalizedFile from, LocalizedFile to, bool apply)
    {
        ArgumentNullException.ThrowIfNull(world);
        List<Use> uses = [];
        world.Entities(0, [], out int total);
        var rows = new EntityRow[total];
        int read = world.Entities(0, rows, out _);
        Span<byte> bytes = stackalloc byte[16];
        foreach (EntityRow row in rows.AsSpan(0, read))
        {
            ComponentId[] components;
            try
            {
                components = world.ComponentsOf(row.Id);
            }
            catch (Abyss.Native.AbyssException)
            {
                continue;
            }

            foreach (ComponentId component in components)
            {
                IReadOnlyDictionary<string, string> choices;
                try
                {
                    choices = world.ChoicesIn(row.Id, component);
                }
                catch (Abyss.Native.AbyssException)
                {
                    choices = new Dictionary<string, string>();
                }

                foreach ((string path, string json) in choices)
                {
                    string rewritten = InJson(json, from, to);
                    if (rewritten != json)
                    {
                        uses.Add(new Use(row.Id, component, (path, json, rewritten), 0));
                        if (apply)
                        {
                            world.SetChoice(row.Id, component, path, rewritten);
                        }
                    }
                }

                if (!from.Id.Known || world.LayoutOf(component) is not { } layout)
                {
                    continue;
                }

                foreach (FieldHint hint in world.HintsOf(component).Where(hint => hint.Asset != FieldAsset.None))
                {
                    ComponentField? field = layout.Fields
                        .Where(each => each.Kind == FieldKind.U64 && (each.Name == hint.Field || each.Name.StartsWith(hint.Field + ".", StringComparison.Ordinal)))
                        .Select(each => (ComponentField?)each)
                        .FirstOrDefault();
                    if (field is not { } named)
                    {
                        continue;
                    }

                    Span<byte> whole = new byte[layout.Size];
                    world.ReadComponent(row.Id, component, whole);
                    if (named.Offset + 16 > whole.Length)
                    {
                        continue;
                    }

                    var held = AssetGuid.FromHalves(
                        System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(whole[named.Offset..]),
                        System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(whole[(named.Offset + 8)..]));
                    if (held != from.Id)
                    {
                        continue;
                    }

                    uses.Add(new Use(row.Id, component, null, named.Offset));
                    if (apply)
                    {
                        System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(bytes, to.Id.Low);
                        System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(bytes[8..], to.Id.High);
                        world.WriteComponent(row.Id, component, named.Offset, bytes);
                    }
                }
            }
        }

        return uses;
    }
}
