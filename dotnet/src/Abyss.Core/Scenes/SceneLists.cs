using System.Globalization;

namespace Abyss.Core.Scenes;

/// <summary>
/// A list component in a scene: <c>Count</c>, how many items it holds, and each item's fields
/// under its place in the list, <c>[0].Position.X</c> - the names a fixed list's slots have in a
/// component, so a prefab's overrides, a scene's differences and a component kept while no code
/// declares it name a list's items as they name any field.
/// </summary>
public static partial class SceneFile
{
    /// <summary>The field a list's scene holds how many items it has in.</summary>
    public const string ListCount = "Count";

    /// <summary>The name a list's item's field has in a scene: <c>[2].Wait</c> for the third's <c>Wait</c>.</summary>
    public static string ListItemField(int index, string field) =>
        $"[{index.ToString(CultureInfo.InvariantCulture)}].{field}";

    /// <summary>
    /// The item and the field of the item a list's field in a scene names - 2 and <c>Wait</c> for
    /// <c>[2].Wait</c> - or false for a name that is no item's.
    /// </summary>
    public static bool TryListItemField(string name, out int index, out string field)
    {
        index = -1;
        field = string.Empty;
        int close = name.IndexOf("].", StringComparison.Ordinal);
        if (name.Length < 4 || name[0] != '[' || close < 2
            || !int.TryParse(name.AsSpan(1, close - 1), NumberStyles.None, CultureInfo.InvariantCulture, out index))
        {
            index = -1;
            return false;
        }

        field = name[(close + 2)..];
        return field.Length > 0;
    }

    /// <summary>
    /// The field of a list's item a scene's <c>[i].Field</c> names, <paramref name="named"/>: the
    /// item's field of that name, or the one that says it was called that where the scene holds
    /// nothing under its name now; null for none.
    /// </summary>
    internal static ComponentField? ItemField(ListLayout layout, IReadOnlyList<FieldHint> hints, SceneComponent component, int index, string named)
    {
        if (Of(named) is { } found)
        {
            return found;
        }

        return FieldHint.Renamed(hints, named) is string now && !component.Fields.Exists(other => other.Name == ListItemField(index, now))
            ? Of(now)
            : null;

        ComponentField? Of(string name)
        {
            foreach (ComponentField field in layout.Fields)
            {
                if (field.Name == name)
                {
                    return field;
                }
            }

            return null;
        }
    }

    /// <summary>How many items a list's scene says it holds, never fewer than none nor more than a list is.</summary>
    internal static int ListCountOf(SceneComponent component) =>
        component.Fields.Find(field => field.Name == ListCount) is { Values.Length: > 0 } counted
            ? (int)counted.Values[0].ToInt64(0, MaximumListItems)
            : 0;

    /// <summary>The most items a scene gives a list: more is a file written wrong, not a list.</summary>
    public const long MaximumListItems = 1 << 20;

    /// <summary>
    /// An entity's list as a scene describes it: how many items, and each field of each item, a
    /// reference as the file it names, an entity as the id the document gives it and a text as its
    /// text, as a component's fields are; and in <paramref name="started"/> those that hold what a new
    /// item starts with, which a load gives them, and a scene leaves out as it leaves out what a
    /// load gives a component.
    /// </summary>
    private static List<SceneField> ListFields(World world, ulong entity, ComponentId id, string name, AssetDatabase database, EntityNames naming, out HashSet<string> started)
    {
        started = new HashSet<string>(StringComparer.Ordinal);
        ListLayout layout = world.ListLayoutOf(id)!;
        byte[] items = world.ReadList(entity, id);
        byte[] start = world.StartOf(id);
        IReadOnlyList<FieldHint> hints = world.HintsOf(id);
        int count = layout.ItemSize == 0 ? 0 : items.Length / layout.ItemSize;

        var fields = new List<SceneField> { new(ListCount, [FieldValue.Whole((long)count)]) };
        for (int index = 0; index < count; index++)
        {
            ReadOnlySpan<byte> item = items.AsSpan(index * layout.ItemSize, layout.ItemSize);
            foreach (ComponentField field in layout.Fields)
            {
                int width = field.Kind.SizeOf();
                ReadOnlySpan<byte> held = item.Slice(field.Offset, width * field.Count);
                string named = ListItemField(index, field.Name);
                if (held.SequenceEqual(start.AsSpan(field.Offset, width * field.Count)))
                {
                    started.Add(named);
                }

                var values = new FieldValue[field.Count];
                for (int i = 0; i < field.Count; i++)
                {
                    values[i] = field.Kind.Decode(held.Slice(i * width, width));
                }

                if (field is { Kind: FieldKind.U64, Count: 2 }
                    && hints.FirstOrDefault(hint => hint.Field == field.Name && hint.Asset != FieldAsset.None) is { } asset
                    && new PrefabRef(values[0].ToUInt64(), values[1].ToUInt64()) is { IsNone: false } referred)
                {
                    fields.Add(SceneField.Referring(named, asset.Asset, referred.Id, database.PathOf(referred.Id)));
                    continue;
                }

                if (field is { Kind: FieldKind.U64, Count: 3 } && hints.Any(hint => hint.Field == field.Name && hint.Localized))
                {
                    var said = new LocalizedString(values[0].ToUInt64(), values[1].ToUInt64(), values[2].ToUInt64());
                    fields.Add(SceneField.Localizing(named, said.Table, said.Entry, said.IsNone ? null : StringNames.Of(database, said.Table, said.Entry)));
                    continue;
                }

                if (field is { Kind: FieldKind.U64, Count: 1 } && hints.Any(hint => hint.Field == field.Name && hint.Entity))
                {
                    fields.Add(SceneField.Naming(named, naming.Of(entity, values[0].ToUInt64(), $"{name}.{named}")));
                    continue;
                }

                if (field.Kind == FieldKind.U8 && hints.Any(hint => hint.Field == field.Name && hint.Text))
                {
                    fields.Add(SceneField.Texted(named, values));
                    continue;
                }

                if (field.Kind == FieldKind.Text)
                {
                    fields.Add(SceneField.Texted(named, world.TryTextOf(new SharedText(values[0].ToUInt64())) ?? string.Empty));
                    continue;
                }

                fields.Add(SceneField.Numbered(named, field.Kind, values, EnumNames.EnumOf(hints, field.Name)));
            }
        }

        return fields;
    }
}
