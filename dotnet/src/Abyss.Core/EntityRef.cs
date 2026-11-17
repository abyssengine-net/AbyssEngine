using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// An entity a component names: a joint's Connected Body, a door's switch, what a follower follows.
/// The number the engine knows the entity by, <see cref="Entity"/>, or <see cref="None"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>A slot in the Inspector</b>, which takes an entity dragged from the Hierarchy or picked from a
/// list. <b>Saved by the entity's scene id</b>, not by its number, which names it only in the world it
/// was read from: a load gives the field the entity it named, an instance of a prefab the part of that
/// instance, and an entity outside what was saved is written as none, with a note.
/// </para>
/// <para>
/// <b>Kept naming the same entity</b> as the editor brings entities back with new numbers: Stop
/// putting back what play took away, an undo putting back what was deleted, and a duplicate of several
/// entities, whose copies name each other where the originals did; see <see cref="World.Repoint"/>.
/// </para>
/// </remarks>
/// <param name="Entity">The entity's number, as <see cref="Chunk.Entities"/> gives it; 0 for none.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct EntityRef(ulong Entity)
{
    /// <summary>No entity.</summary>
    public static EntityRef None => default;

    /// <summary>Whether it names no entity.</summary>
    public bool IsNone => Entity == 0;
}

public sealed unsafe partial class World
{
    /// <summary>The engine's components with a field naming an entity, and their hints; see <see cref="EntityHinted"/>.</summary>
    private (uint Component, FieldHint[] Hints)[]? _engineSlots;

    /// <summary>
    /// Points every <see cref="EntityRef"/> naming an entity that came back as another at the one it
    /// is now: what Stop and an undo putting back what was deleted do with what came back, since
    /// a C# component comes back as its bytes, the numbers in it as they were. A Rust component's
    /// field naming an entity (<c>abyss_core::hint::EntitySlot</c>) is pointed as a C# one's is.
    /// </summary>
    /// <param name="back">Each entity that came back, as its old number and its new one.</param>
    /// <param name="within">
    /// Only the fields of these entities, or every entity's for null: the copies a duplicate made,
    /// which name each other where the originals did, while what names an original still does.
    /// </param>
    /// <returns>How many fields it pointed elsewhere.</returns>
    public int Repoint(IReadOnlyList<(ulong Was, ulong Is)> back, IReadOnlyCollection<ulong>? within = null)
    {
        ArgumentNullException.ThrowIfNull(back);
        ThrowIfDisposed();

        if (back.Count == 0)
        {
            return 0;
        }

        var now = new Dictionary<ulong, ulong>(back.Count);
        foreach ((ulong was, ulong @is) in back)
        {
            now[was] = @is;
        }

        HashSet<ulong>? only = within is null ? null : [.. within];
        int pointed = 0;

        foreach ((uint component, FieldHint[] hints) in EntityHinted())
        {
            if (ListLayoutOf(new ComponentId(component)) is ListLayout list)
            {
                pointed += RepointList(list, hints, now, only);
                continue;
            }

            if (LayoutOf(new ComponentId(component)) is not ComponentLayout layout)
            {
                continue;
            }

            ComponentField[] fields =
            [
                .. layout.Fields.Where(field => field is { Kind: FieldKind.U64, Count: 1 } && Array.Exists(hints, hint => hint.Entity && hint.Field == field.Name)),
            ];

            if (fields.Length == 0)
            {
                continue;
            }

            using Query query = CreateQuery(layout.Write());
            using ChunkCollection chunks = query.Resolve();
            foreach (Chunk chunk in chunks)
            {
                ReadOnlySpan<ulong> entities = chunk.Entities;
                foreach (ComponentField field in fields)
                {
                    FieldView<ulong> view = chunk.GetFieldView<ulong>(0, field);
                    for (int row = 0; row < chunk.Count; row++)
                    {
                        if ((only is null || only.Contains(entities[row])) && now.TryGetValue(view[row], out ulong @is))
                        {
                            view[row] = @is;
                            pointed++;
                        }
                    }
                }
            }
        }

        return pointed;
    }

    /// <summary>The fields naming an entity in every item of every entity's list of one list component, pointed as <see cref="Repoint"/> points a component's.</summary>
    private int RepointList(ListLayout list, FieldHint[] hints, Dictionary<ulong, ulong> now, HashSet<ulong>? only)
    {
        int[] offsets =
        [
            .. list.Fields.Where(field => field is { Kind: FieldKind.U64, Count: 1 } && Array.Exists(hints, hint => hint.Entity && hint.Field == field.Name)).Select(field => field.Offset),
        ];

        if (offsets.Length == 0)
        {
            return 0;
        }

        int pointed = 0;
        using Query query = CreateQuery(new QueryTerm(list.Component, ComponentAccess.Write, sizeof(NativeListHeader)));
        using ChunkCollection chunks = query.Resolve();
        foreach (Chunk chunk in chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            NativeListHeader* headers = chunk.ListHeadersOf(0);
            for (int row = 0; row < chunk.Count; row++)
            {
                if (only is not null && !only.Contains(entities[row]))
                {
                    continue;
                }

                NativeListHeader* header = headers + row;
                for (uint item = 0; item < Math.Min(header->Len, header->Capacity); item++)
                {
                    foreach (int offset in offsets)
                    {
                        ulong* named = (ulong*)(header->Data + (item * header->ItemSize) + offset);
                        if (now.TryGetValue(*named, out ulong @is))
                        {
                            *named = @is;
                            pointed++;
                        }
                    }
                }
            }
        }

        return pointed;
    }

    /// <summary>
    /// Every component with a field naming an entity, and its hints: a C# component's as it was
    /// registered, and the engine's, asked once of every component Add Component offers, since only
    /// the engine knows which of its own say so.
    /// </summary>
    private IEnumerable<(uint Component, FieldHint[] Hints)> EntityHinted()
    {
        foreach ((uint component, FieldHint[] hints) in _hints)
        {
            if (Array.Exists(hints, static hint => hint.Entity))
            {
                yield return (component, hints);
            }
        }

        _engineSlots ??= [.. EngineSlots()];
        foreach ((uint Component, FieldHint[] Hints) engine in _engineSlots)
        {
            yield return engine;
        }
    }

    /// <summary>The engine's components Add Component offers whose hints name an entity.</summary>
    private IEnumerable<(uint Component, FieldHint[] Hints)> EngineSlots()
    {
        foreach (AddableComponent addable in AddableComponents())
        {
            if (ComponentByName(addable.Name) is not { } id || _hints.ContainsKey(id.Value))
            {
                continue;
            }

            FieldHint[] hints = [.. HintsOf(id)];
            if (Array.Exists(hints, static hint => hint.Entity))
            {
                yield return (id.Value, hints);
            }
        }
    }
}
