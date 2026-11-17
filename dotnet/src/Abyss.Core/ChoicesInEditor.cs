namespace Abyss.Core;

/// <remarks>Names the Inspector offers for a component's field; see <see cref="ChoicesInEditor{T}"/> and <see cref="MaskInEditor{T}"/>.</remarks>
public sealed partial class Schedule
{
    private readonly List<(ComponentId Component, World.OfferedNames Offered)> _choicesInEditor = [];

    /// <summary>
    /// Has the Inspector show <paramref name="field"/> — a whole number — of every
    /// <typeparamref name="T"/> as a list of the names <paramref name="names"/> gives, the field
    /// holding the place of the one picked, from 0: what a component names out of a list the project
    /// keeps, a navmesh surface's agent type out of the Navigation settings'. For an
    /// <see cref="EditorOnlyAttribute"/> plugin's <see cref="IPlugin.Build"/>; let go of with this
    /// schedule.
    /// </summary>
    /// <remarks>
    /// Asked each time the Inspector reads a <typeparamref name="T"/>, so a name added or renamed shows
    /// at once; a number past the last name is shown as the number. One that throws is said in the
    /// logs, and the field shown as a number.
    /// </remarks>
    /// <returns>This schedule, for chaining.</returns>
    public Schedule ChoicesInEditor<T>(string field, Func<World, IReadOnlyList<string>> names)
        where T : unmanaged => Offer<T>(field, names, mask: false);

    /// <summary>
    /// Has the Inspector show <paramref name="field"/> — an <see cref="int"/> — of every
    /// <typeparamref name="T"/> as a mask of the names <paramref name="names"/> gives, a bit each from
    /// the lowest, to tick under Nothing and Everything, as a [Flags] enum is: what a component picks
    /// several of out of a list the project keeps, an agent's areas out of the Navigation settings'.
    /// Everything is -1, every bit, so a name added later is ticked too. For an
    /// <see cref="EditorOnlyAttribute"/> plugin's <see cref="IPlugin.Build"/>; let go of with this
    /// schedule.
    /// </summary>
    /// <remarks>
    /// Asked each time the Inspector reads a <typeparamref name="T"/>, as
    /// <see cref="ChoicesInEditor{T}"/> is; names past the 31st are given no bit.
    /// </remarks>
    /// <returns>This schedule, for chaining.</returns>
    public Schedule MaskInEditor<T>(string field, Func<World, IReadOnlyList<string>> names)
        where T : unmanaged => Offer<T>(field, names, mask: true);

    private Schedule Offer<T>(string field, Func<World, IReadOnlyList<string>> names, bool mask)
        where T : unmanaged
    {
        ArgumentException.ThrowIfNullOrEmpty(field);
        ArgumentNullException.ThrowIfNull(names);
        ComponentType<T> type = World.Component<T>();
        var offered = new World.OfferedNames(field, names, mask);
        _choicesInEditor.Add((type.Id, offered));
        World.ChoicesInEditor(type.Id, offered);
        return this;
    }

    /// <summary>Lets go of the names this schedule had the Inspector offer.</summary>
    private void ForgetChoicesInEditor()
    {
        foreach ((ComponentId component, World.OfferedNames offered) in _choicesInEditor)
        {
            World.ForgetChoicesInEditor(component, offered);
        }

        _choicesInEditor.Clear();
    }
}

/// <remarks>Names plugins have the Inspector offer for a component's field; see <see cref="Schedule.ChoicesInEditor{T}"/>.</remarks>
public sealed partial class World
{
    /// <summary>The most names a mask gives a bit: those of an <see cref="int"/> but its sign's.</summary>
    private const int MaskBits = 31;

    private readonly Dictionary<uint, List<OfferedNames>> _choicesInEditor = [];

    /// <summary>
    /// <paramref name="hints"/>, <paramref name="component"/>'s, with the names plugins have the
    /// Inspector offer for its fields as their choices: each name's place its number
    /// (<see cref="Schedule.ChoicesInEditor{T}"/>), or for a mask its bit, ticked
    /// (<see cref="Schedule.MaskInEditor{T}"/>); the same hints where none do. What the editor asks as
    /// it reads an entity. Engine thread.
    /// </summary>
    public IReadOnlyList<FieldHint> HintsInEditor(ComponentId component, IReadOnlyList<FieldHint> hints)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(hints);
        if (!_choicesInEditor.TryGetValue(component.Value, out List<OfferedNames>? offered))
        {
            return hints;
        }

        List<FieldHint> given = [.. hints];
        foreach (OfferedNames one in offered.ToArray())
        {
            IReadOnlyList<string> named;
            try
            {
                named = one.Names(this);
            }
            catch (Exception failed) when (failed is not OutOfMemoryException)
            {
                Log.Write(LogSeverity.Warning, "editor", $"the names {NameOf(component)}'s {one.Field} is picked from could not be worked out: {failed.Message}");
                continue;
            }

            // A mask's Everything is every bit, beyond the names' own, which is not one to tick.
            FieldChoice[] choices = one.Mask
                ? [.. named.Take(MaskBits).Select((name, place) => new FieldChoice(name, 1L << place)), new FieldChoice("Everything", -1)]
                : [.. named.Select((name, place) => new FieldChoice(name, place))];
            int at = given.FindIndex(hint => hint.Field == one.Field);
            if (at >= 0)
            {
                given[at] = given[at] with { Choices = choices, Flags = given[at].Flags || one.Mask };
            }
            else
            {
                given.Add(new FieldHint(one.Field) { Choices = choices, Flags = one.Mask });
            }
        }

        return given;
    }

    internal void ChoicesInEditor(ComponentId component, OfferedNames offered)
    {
        if (!_choicesInEditor.TryGetValue(component.Value, out List<OfferedNames>? all))
        {
            all = [];
            _choicesInEditor[component.Value] = all;
        }

        all.Add(offered);
    }

    internal void ForgetChoicesInEditor(ComponentId component, OfferedNames offered)
    {
        if (_choicesInEditor.TryGetValue(component.Value, out List<OfferedNames>? all))
        {
            all.Remove(offered);
            if (all.Count == 0)
            {
                _choicesInEditor.Remove(component.Value);
            }
        }
    }

    /// <summary>Names a plugin has the Inspector offer for one field: to pick one of, or to tick as a mask.</summary>
    internal sealed record OfferedNames(string Field, Func<World, IReadOnlyList<string>> Names, bool Mask);
}
