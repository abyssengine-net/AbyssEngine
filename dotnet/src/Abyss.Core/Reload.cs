using System.Reflection;
using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A field of a component no code declares, as a scene holds it; see
/// <see cref="World.KeepMissing(string, IReadOnlyList{MissingField})"/>.
/// </summary>
/// <param name="Name">The field's name.</param>
/// <param name="Count">How many values it holds.</param>
public sealed record MissingField(string Name, int Count)
{
    /// <summary>Whether it is a text, kept as a <see cref="SharedText"/>.</summary>
    public bool Text { get; init; }

    /// <summary>
    /// What it names, where the scene wrote it as a file (<see cref="FieldHint.Asset"/>), a string of
    /// the game's (<see cref="FieldHint.Localized"/>) or an entity (<see cref="FieldHint.Entity"/>): kept
    /// as whole numbers, every bit, and written as it was read. Null for a number or a text.
    /// </summary>
    public FieldHint? Hint { get; init; }
}

/// <summary>What moving a component's values onto another did; see <see cref="World.MoveComponent"/>.</summary>
/// <remarks>
/// Where each value went is kept too, as an editor's undo history holds writes by component and
/// offset, and <see cref="Find"/> moves those across.
/// </remarks>
public sealed class ComponentMove
{
    /// <summary>Offsets into one item, for two lists; into the whole value otherwise.</summary>
    private readonly Dictionary<int, (int Offset, FieldKind Kind)> _offsets;

    /// <summary>How big an item of each is, in bytes, when both are lists; null otherwise.</summary>
    private readonly (int From, int To)? _items;

    internal ComponentMove(
        ComponentId from,
        ComponentId to,
        string fromName,
        string toName,
        int entities,
        Dictionary<int, (int Offset, FieldKind Kind)> offsets,
        IReadOnlyList<string> dropped,
        IReadOnlyList<string> converted,
        IReadOnlyList<(string Was, string Now)> renamed,
        (int From, int To)? items)
    {
        From = from;
        To = to;
        FromName = fromName;
        ToName = toName;
        Entities = entities;
        _offsets = offsets;
        Dropped = dropped;
        Converted = converted;
        Renamed = renamed;
        _items = items;
    }

    /// <summary>The component the values were on.</summary>
    public ComponentId From { get; }

    /// <summary>The component they are on now.</summary>
    public ComponentId To { get; }

    /// <summary>What <see cref="From"/> was called.</summary>
    public string FromName { get; }

    /// <summary>
    /// What <see cref="To"/> is called: <see cref="FromName"/> for a component built again, and
    /// another name for one renamed, which says it was called that (<see cref="FormerlySerializedAsAttribute"/>).
    /// </summary>
    public string ToName { get; }

    /// <summary>How many entities carried it.</summary>
    public int Entities { get; }

    /// <summary>The fields the first had and the second has not, by name: what the move lost.</summary>
    public IReadOnlyList<string> Dropped { get; }

    /// <summary>The fields both have, of another kind now, by name: what the move converted.</summary>
    public IReadOnlyList<string> Converted { get; }

    /// <summary>
    /// The fields the second has under another name, by what they were called and what they are now:
    /// what the move found by a <see cref="FormerlySerializedAsAttribute"/>.
    /// </summary>
    public IReadOnlyList<(string Was, string Now)> Renamed { get; }

    /// <summary>Whether both are lists, every item of which the move carried, in order.</summary>
    public bool Lists => _items is not null;

    /// <summary>Where the value at an offset in the first component went in the second, and what kind it is there.</summary>
    /// <remarks>
    /// Between two lists an offset is into the items, as <see cref="World.WriteList"/> takes it, and
    /// finds the same field of the same item.
    /// </remarks>
    /// <returns>Null for an offset no value moved from: a field that was dropped, or no field's start.</returns>
    public (int Offset, FieldKind Kind)? Find(int offset)
    {
        if (_items is not (int from, int to))
        {
            return _offsets.TryGetValue(offset, out (int Offset, FieldKind Kind) found) ? found : null;
        }

        // No item has no size: a list's registration refuses one.
        if (offset < 0 || !_offsets.TryGetValue(offset % from, out (int Offset, FieldKind Kind) inItem))
        {
            return null;
        }

        return ((offset / from * to) + inItem.Offset, inItem.Kind);
    }
}

// Reloading a game's scripts. A C# component has no Rust type, so registering it again (loading a
// rebuilt assembly) makes a second component of the same name. MoveComponent moves the values across
// by field name; KeepMissing keeps one the new build no longer declares, with its values, until one
// does again; ForgetTypesFrom lets go of the old build's types so its assembly can unload. See
// `abyss_core::reload`.
public sealed unsafe partial class World
{
    /// <summary>The components no code declares any more, kept where they are; see <see cref="KeepMissing(ComponentId)"/>.</summary>
    private readonly List<ComponentId> _missing = [];

    /// <summary>
    /// Moves every entity's <paramref name="from"/> onto <paramref name="to"/>, field by field by name, and
    /// removes <paramref name="from"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// What happens to a game's component when its C# is rebuilt with the editor open. A field of the same
    /// kind is copied; one of another kind is converted, as typing its number in the Inspector would; one
    /// the new component lacks is dropped and listed in <see cref="ComponentMove.Dropped"/>; and one only
    /// the new component has starts at its initializer (<see cref="StartOf"/>), else zero. So a component
    /// kept from a scene while undeclared gets what the file left out, as a load would give it.
    /// </para>
    /// <para>
    /// A field's former name is used when its own is gone: <paramref name="to"/>'s
    /// <see cref="FormerlySerializedAsAttribute"/> names are passed to the engine, and a value under an old
    /// name goes to the field that has it now (<see cref="ComponentMove.Renamed"/>); a name still present
    /// wins.
    /// </para>
    /// <para>
    /// An enum declared in C# moves by the name of its member, as a file keeps it: a member renumbered, or
    /// put above the others, still holds itself, and so does one renamed with its old name in
    /// <see cref="FieldChoice.FormerNames"/>. A name a scene gave it while no code declared the component,
    /// kept as a text (<see cref="KeepMissing(string, IReadOnlyList{MissingField})"/>), becomes the member of
    /// that name. A name no member answers to keeps the number.
    /// </para>
    /// <para>
    /// It covers every entity with the component, disabled or not. Structural: chunks resolved before it
    /// are stale.
    /// </para>
    /// </remarks>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.ComponentNotPlainData"/> unless both were declared from C#.
    /// </exception>
    public ComponentMove MoveComponent(ComponentId from, ComponentId to)
    {
        ThrowIfDisposed();

        string? renamed = RenamesBetween(from, to);
        string fromName = NameOf(from);
        string toName = NameOf(to);
        (int, int)? items = (ListLayoutOf(from), ListLayoutOf(to)) is (ListLayout was, ListLayout now) ? (was.ItemSize, now.ItemSize) : null;

        string mapping = CallForText(
            (output, capacity, written) =>
                AbyssFfi.abyss_component_mapping(_handle, from.Value, to.Value, renamed, output, capacity, written),
            nameof(AbyssFfi.abyss_component_mapping));

        List<(ulong Entity, ComponentField Field, FieldHint Members, string Said)> named = EnumsByName(from, to);

        uint moved;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_move(_handle, from.Value, to.Value, renamed, &moved));

        Span<byte> number = stackalloc byte[sizeof(ulong)];
        foreach ((ulong entity, ComponentField field, FieldHint members, string said) in named)
        {
            if (EnumNames.TryValue(members, field.Kind, said, out FieldValue value))
            {
                Span<byte> bytes = number[..field.Kind.SizeOf()];
                field.Kind.Encode(value, bytes);
                WriteComponent(entity, to, field.Offset, bytes);
            }
        }

        // What was kept for it is on what it moved onto now.
        _missing.Remove(from);
        DeclaredVersion++;

        RefreshVersion();

        using JsonDocument json = JsonDocument.Parse(mapping);
        JsonElement root = json.RootElement;

        var offsets = new Dictionary<int, (int Offset, FieldKind Kind)>();
        foreach (JsonElement triple in root.GetProperty("offsets").EnumerateArray())
        {
            offsets[triple[0].GetInt32()] = (triple[1].GetInt32(), (FieldKind)triple[2].GetInt32());
        }

        return new ComponentMove(
            from,
            to,
            fromName,
            toName,
            (int)moved,
            offsets,
            Names(root.GetProperty("dropped")),
            Names(root.GetProperty("converted")),
            [.. root.GetProperty("renamed").EnumerateArray().Select(pair => (pair[0].GetString() ?? string.Empty, pair[1].GetString() ?? string.Empty))],
            items);

        static string[] Names(JsonElement names) => [.. names.EnumerateArray().Select(name => name.GetString() ?? string.Empty)];
    }

    /// <summary>
    /// Every entity's value of each enum declared in C# that <paramref name="to"/> holds, by the name of the
    /// member <paramref name="from"/> holds, where its number would not say the same of <paramref name="to"/>'s
    /// enum: its members numbered otherwise, or a text a scene gave it while no code declared the component.
    /// Read before the move, which takes <paramref name="from"/> away; empty for a list, whose items keep their
    /// numbers.
    /// </summary>
    private List<(ulong Entity, ComponentField Field, FieldHint Members, string Said)> EnumsByName(ComponentId from, ComponentId to)
    {
        var named = new List<(ulong Entity, ComponentField Field, FieldHint Members, string Said)>();
        if (IsList(from) || LayoutOf(from) is not { } was || LayoutOf(to) is not { } now)
        {
            return named;
        }

        IReadOnlyList<FieldHint> wasHints = HintsOf(from);
        IReadOnlyList<FieldHint> nowHints = HintsOf(to);
        var pairs = new List<(ComponentField From, ComponentField To, FieldHint? Was, FieldHint Members)>();
        foreach (ComponentField field in was.Fields)
        {
            // Where the engine moves it: its own name, else the one it has now, a name still present winning.
            string? into = now.Has(field.Name) ? field.Name
                : FieldHint.Renamed(nowHints, field.Name) is string renamed && now.Has(renamed) && !was.Has(renamed) ? renamed
                : null;
            if (into is null || now[into] is not { Count: 1 } target || field.Count != 1 || EnumNames.EnumOf(nowHints, target.Name) is not { } members)
            {
                continue;
            }

            FieldHint? had = EnumNames.EnumOf(wasHints, field.Name);
            if (field.Kind == FieldKind.Text || (had is not null && !had.Choices.SequenceEqual(members.Choices)))
            {
                pairs.Add((field, target, had, members));
            }
        }

        if (pairs.Count == 0)
        {
            return named;
        }

        var bytes = new byte[was.Size];
        foreach (ulong entity in EveryEntityWith(from, was.Size))
        {
            ReadComponent(entity, from, bytes);
            foreach ((ComponentField field, ComponentField target, FieldHint? had, FieldHint members) in pairs)
            {
                FieldValue value = field.Kind.Decode(bytes.AsSpan(field.Offset, field.Kind.SizeOf()));
                string? said = field.Kind == FieldKind.Text
                    ? TryTextOf(new SharedText(value.ToUInt64()))
                    : had is null ? null : EnumNames.Of(had, field.Kind, value);
                if (said is not null)
                {
                    named.Add((entity, target, members, said));
                }
            }
        }

        return named;
    }

    /// <summary>Every entity carrying <paramref name="component"/>, disabled or not, which a query alone skips.</summary>
    private List<ulong> EveryEntityWith(ComponentId component, int size)
    {
        var entities = new List<ulong>();
        QueryTerm term = new(component, ComponentAccess.Read, size);
        foreach (QueryFilter[] filters in (QueryFilter[][])[[], [new QueryFilter(Disabled, FilterKind.With)], [new QueryFilter(DisabledByParent, FilterKind.With), new QueryFilter(Disabled, FilterKind.Without)]])
        {
            using Query query = CreateQuery([term], filters);
            using ChunkCollection chunks = query.Resolve();
            foreach (Chunk chunk in chunks)
            {
                entities.AddRange(chunk.Entities);
            }
        }

        return entities;
    }

    /// <summary>
    /// Which of <paramref name="from"/>'s fields <paramref name="to"/> has under another name, as the
    /// engine takes them: a line each, the old name, a tab and the new one. Null for none.
    /// </summary>
    /// <remarks>
    /// Every field of the old component, whether or not the new one still has its name: which comes
    /// first is the engine's to decide, with both tables in front of it. A list's fields are its
    /// item's, which its hints name too.
    /// </remarks>
    private string? RenamesBetween(ComponentId from, ComponentId to)
    {
        IReadOnlyList<FieldHint> hints = HintsOf(to);
        if (!hints.Any(hint => hint.FormerNames.Count > 0)
            || (ListLayoutOf(from)?.Fields ?? LayoutOf(from)?.Fields) is not { } fields)
        {
            return null;
        }

        var lines = new System.Text.StringBuilder();
        foreach (ComponentField field in fields)
        {
            if (FieldHint.Renamed(hints, field.Name) is string now)
            {
                lines.Append(field.Name).Append('\t').Append(now).Append('\n');
            }
        }

        return lines.Length > 0 ? lines.ToString() : null;
    }

    /// <summary>Takes a component declared from C# off every entity that carries it, switched off or not.</summary>
    /// <remarks>
    /// Its values go with it, and its name finds nothing afterwards; see <see cref="KeepMissing(ComponentId)"/>
    /// to keep them. A structural change when it took anything, so chunks resolved before it are stale.
    /// </remarks>
    /// <returns>How many entities carried it.</returns>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.ComponentNotPlainData"/> unless it was declared from C#.
    /// </exception>
    public int StripComponent(ComponentId component)
    {
        ThrowIfDisposed();

        uint stripped;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_strip(_handle, component.Value, &stripped));

        _missing.Remove(component);
        DeclaredVersion++;

        RefreshVersion();
        return (int)stripped;
    }

    /// <summary>
    /// Keeps a C#-declared component, with its values, on every entity that has it, once no code declares
    /// it.
    /// </summary>
    /// <remarks>
    /// Afterward its name finds nothing (<see cref="ComponentByName"/>) and Add Component omits it. It
    /// keeps its name (<see cref="NameOf"/>), scenes write it with its values, and a scene opened
    /// meanwhile puts what it says into it (<see cref="MissingNamed"/>). Once a component with that name,
    /// or claiming it as a former name, is declared again, <see cref="MoveComponent"/> moves its values
    /// over.
    /// </remarks>
    /// <returns>How many entities have it.</returns>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.ComponentNotPlainData"/> unless it was declared from C#.
    /// </exception>
    public int KeepMissing(ComponentId component)
    {
        ThrowIfDisposed();

        uint carrying;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_undeclare(_handle, component.Value, &carrying));

        if (!_missing.Contains(component))
        {
            _missing.Add(component);
        }

        DeclaredVersion++;

        RefreshVersion();
        return (int)carrying;
    }

    /// <summary>
    /// Makes a component to hold what a scene says about one no code declares, and keeps it missing, as
    /// <see cref="KeepMissing(ComponentId)"/> keeps one a rebuild left behind.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each field is made of doubles, as many as the scene holds, exact for any value except a 64-bit
    /// integer past 2^53; a text field is a <see cref="SharedText"/>; and a field naming a file, a game
    /// string or an entity is integers with its <see cref="MissingField.Hint"/>, so the identity is kept
    /// to the last bit and a scene writes it back as the file, string or entity. Once a component with
    /// the name is declared, <see cref="MoveComponent"/> carries each field across by name, converted,
    /// and fields the scene did not name start at zero, as when it was written.
    /// </para>
    /// <para>
    /// Numbers and text only: a component holding an enum is not made; see
    /// <see cref="Scenes.SceneField.Choice"/>.
    /// </para>
    /// </remarks>
    /// <param name="name">The component's name in the scene.</param>
    /// <param name="fields">Each field the scene gives it.</param>
    /// <returns>The component, on no entity yet.</returns>
    public ComponentId KeepMissing(string name, IReadOnlyList<MissingField> fields)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(fields);

        // A text, a double and a whole number are each eight bytes, so every field stays where the last ended.
        var specs = new ComponentFieldSpec[fields.Count];
        var hints = new List<FieldHint>();
        int offset = 0;
        for (int i = 0; i < fields.Count; i++)
        {
            MissingField field = fields[i];
            ArgumentNullException.ThrowIfNull(field, nameof(fields));
            FieldKind kind = field.Text ? FieldKind.Text : field.Hint is null ? FieldKind.F64 : FieldKind.U64;
            int values = field.Text ? 1 : Math.Max(1, field.Count);
            specs[i] = new ComponentFieldSpec(field.Name, offset, kind, values);
            offset += values * sizeof(double);
            if (kind == FieldKind.U64)
            {
                hints.Add(field.Hint! with { Field = field.Name });
            }
        }

        // Every name in one buffer, as RegisterComponent passes them: the engine copies what it keeps.
        byte[] names = new byte[specs.Length == 0 ? 1 : NamesLength(specs)];
        var table = new NativeFieldDescriptor[specs.Length];
        uint registered;
        fixed (byte* held = names)
        fixed (NativeFieldDescriptor* descriptors = table)
        {
            FillTable(specs, held, descriptors);
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_component_register_described(
                    _handle,
                    name,
                    (uint)offset,
                    sizeof(double),
                    descriptors,
                    (uint)table.Length,
                    &registered));
        }

        var id = new ComponentId(registered);
        if (hints.Count > 0)
        {
            _hints[registered] = [.. hints];
        }

        KeepMissing(id);
        return id;
    }

    /// <summary>The component kept for a name no code declares any more, or null if there is none.</summary>
    /// <remarks>The latest, where more than one is kept by one name.</remarks>
    /// <param name="name">What it was called.</param>
    public ComponentId? MissingNamed(string name)
    {
        ThrowIfDisposed();

        for (int at = _missing.Count - 1; at >= 0; at--)
        {
            if (string.Equals(NameOf(_missing[at]), name, StringComparison.Ordinal))
            {
                return _missing[at];
            }
        }

        return null;
    }

    /// <summary>Whether a component is one no code declares any more; see <see cref="KeepMissing(ComponentId)"/>.</summary>
    public bool IsMissing(ComponentId component) => _missing.Contains(component);

    /// <summary>Every component kept that no code declares any more, by name, in the order they went missing.</summary>
    public IReadOnlyList<(string Name, ComponentId Id)> Missing
    {
        get
        {
            ThrowIfDisposed();
            return [.. _missing.Select(id => (NameOf(id), id))];
        }
    }

    /// <summary>
    /// Lets go of every type from <paramref name="assembly"/> that registered a component here, so
    /// that the assembly can be unloaded: what loading a rebuilt game does to the one it replaces.
    /// </summary>
    /// <remarks>
    /// The components stay registered, as a world cannot take a registration back, but
    /// <see cref="Component{T}"/> no longer finds them by those types. The project settings it declared
    /// and its plugins' resources are let go of, the resources' values with the entities holding them.
    /// </remarks>
    /// <returns>How many types it let go of.</returns>
    public int ForgetTypesFrom(Assembly assembly)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(assembly);

        Type[] gone = [.. _registered.Keys.Where(type => Mentions(type, assembly))];
        foreach (Type type in gone)
        {
            _registered.Remove(type);
        }

        // What they said they were called goes with them.
        _formerlyDeclared = null;
        DeclaredVersion++;
        ForgetSettingsFrom(assembly);
        ForgetDataAssetsFrom(assembly);
        ForgetWindowStatesFrom(assembly);

        // Its plugins' resources, its animation events no build declares now, and its services, any of
        // which would keep it loaded. A resource's entity goes too, as nothing will give it a value again.
        foreach (((Type Type, string Name) key, uint resource) in _resources.Where(pair => Mentions(pair.Key.Type, assembly)).ToList())
        {
            ForgetResource(resource);
            _resources.Remove(key);
        }

        foreach (string name in _animationEvents.Where(pair => Mentions(pair.Value.Type, assembly)).Select(pair => pair.Key).ToList())
        {
            _animationEvents.Remove(name);
            AnimationEventsVersion++;
        }

        ForgetSceneDrawings();
        Services.ForgetTypesFrom(assembly);
        RefreshVersion();

        return gone.Length;
    }

    /// <summary>
    /// Hands everything <paramref name="old"/>'s types registered here to their twins, as
    /// <paramref name="twinOf"/> names them: the same build's types loaded again. Each component, resource,
    /// animation event, project setting and data asset kind is found by its twin from then on, under its
    /// existing registration; <paramref name="old"/>'s services are removed and disposed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The editor does this at every Play: it reloads the game's scripts so static fields start as in a
    /// standalone game. Registering the fresh types again would add a component of each kind at every
    /// Play, which a world never removes; handing them across registers and moves nothing.
    /// </para>
    /// <para>
    /// Only for the same build: two loads of one <see cref="Module.ModuleVersionId"/>, whose types have the
    /// same layout, which the caller ensures. A rebuilt game's types are registered afresh and their
    /// values moved; see <see cref="MoveComponent"/> and <see cref="ForgetTypesFrom"/>.
    /// </para>
    /// </remarks>
    /// <param name="old">The load whose types registered what is handed across.</param>
    /// <param name="twinOf">
    /// A type's twin in the new load (same full name, and for a generic built from <paramref name="old"/>'s
    /// types, one built from their twins), or null when the new load has none. Called for every type that
    /// registered something here and belongs to <paramref name="old"/> or is built from its types.
    /// </param>
    /// <returns>How many types were handed across.</returns>
    /// <exception cref="ArgumentException">A type has no twin; nothing is handed across then.</exception>
    public int AdoptTypes(Assembly old, Func<Type, Type?> twinOf)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(old);
        ArgumentNullException.ThrowIfNull(twinOf);

        // Every twin found before anything is handed across, so one missing changes nothing.
        IEnumerable<Type> registered = _registered.Keys
            .Concat(_resources.Keys.Select(key => key.Type))
            .Concat(_animationEvents.Values.Select(held => held.Type))
            .Concat(SettingsDeclaredBy(old))
            .Concat(DataAssetsDeclaredBy(old))
            .Concat(WindowStatesDeclaredBy(old));

        var twins = new Dictionary<Type, Type>();
        foreach (Type type in registered.Where(type => Mentions(type, old)).Distinct())
        {
            twins[type] = twinOf(type) ?? throw new ArgumentException($"{type.FullName} has no twin to hand what it registered to.", nameof(twinOf));
        }

        foreach ((Type type, Type twin) in twins)
        {
            if (_registered.Remove(type, out uint component))
            {
                _registered[twin] = component;
            }
        }

        foreach (((Type Type, string Name) key, uint resource) in _resources.Where(pair => twins.ContainsKey(pair.Key.Type)).ToList())
        {
            _resources.Remove(key);
            _resources[(twins[key.Type], key.Name)] = resource;
        }

        foreach ((string name, (Type Type, ComponentId Component) held) in _animationEvents.Where(pair => twins.ContainsKey(pair.Value.Type)).ToList())
        {
            _animationEvents[name] = (twins[held.Type], held.Component);
        }

        AdoptSettings(twins);
        AdoptDataAssets(twins);
        AdoptWindowStates(twins);
        ForgetSceneDrawings();
        Services.ForgetTypesFrom(old);
        _formerlyDeclared = null;
        DeclaredVersion++;

        return twins.Count;
    }

    // Whether a type is one of the assembly's, or made of one: a generic of the engine's over a
    // game's struct holds the game's assembly as surely.
    private static bool Mentions(Type type, Assembly assembly) =>
        type.Assembly == assembly || (type.IsGenericType && type.GetGenericArguments().Any(argument => Mentions(argument, assembly)));
}
