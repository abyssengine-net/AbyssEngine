namespace Abyss.Core.Scenes;

/// <summary>What an expansion produced: a document with no instances left in it.</summary>
/// <param name="Document">The same scene with every instance replaced by the entities it stands for.</param>
/// <param name="Instances">
/// Which entities of <paramref name="Document"/> are an instance's root, and of what: the load marks each with a
/// <see cref="PrefabInstance"/>, so a capture writes a reference back instead of a subtree.
/// </param>
/// <param name="Notes">What could not be expanded, in words.</param>
/// <param name="Supplied">
/// Which entities a prefab supplied inside an instance, and which prefab's file holds each: the load marks
/// each with a <see cref="PrefabPart"/>, which tells an editor what it may move.
/// </param>
/// <param name="Templates">
/// Which entities are the top of a UI document's instance a prefab's own file placed, not among
/// <paramref name="Instances"/>, and of which: the load marks each with a <see cref="UiTemplate"/>.
/// </param>
public sealed record SceneExpansion(
    SceneDocument Document,
    IReadOnlyDictionary<int, AssetGuid> Instances,
    IReadOnlyList<string> Notes,
    IReadOnlyDictionary<int, AssetGuid> Supplied,
    IReadOnlyDictionary<int, AssetGuid> Templates)
{
    /// <summary>Where an id a field names is looked for, from each entity of <see cref="Document"/>; see <see cref="SceneScopes"/>.</summary>
    internal SceneScopes Scopes { get; init; } = new(Document);

    /// <summary>
    /// What the expanded document calls each entity an instance it holds supplied, where that is not
    /// the entity's own id: that instance's id and the part's, through <see cref="PrefabExpansion.Through"/>;
    /// see <see cref="AddressOf"/>.
    /// </summary>
    internal IReadOnlyDictionary<int, ulong> Addresses { get; init; } = new Dictionary<int, ulong>();

    /// <summary>
    /// What the expanded document calls the entity at <paramref name="at"/> in what it says of it: its
    /// own id, or, for one an instance it holds supplied, that instance's and the part's together, as an
    /// instance of this document changes it; null for an entity with no id.
    /// </summary>
    internal ulong? AddressOf(int at) => Addresses.TryGetValue(at, out ulong address) ? address : Document.Entities[at].Id;

    /// <summary>
    /// Which of <see cref="Instances"/> stand in for an instance whose prefab could not be built, and what
    /// the document said of each; see <see cref="UnbuiltInstance"/>.
    /// </summary>
    internal IReadOnlyDictionary<int, UnbuiltInstance> Unbuilt { get; init; } = new Dictionary<int, UnbuiltInstance>();
}

/// <summary>
/// What a scene's file said of an instance whose prefab could not be built when it was loaded, beyond
/// what the entity standing in for it carries: what it changed and added below the prefab's root and
/// what it took off it, and the file's assets those name by their keys. A capture writes it back as it
/// was, since without the prefab nothing else could say it; see <see cref="World.UnbuiltInstances"/>.
/// </summary>
/// <param name="Prefab">The prefab it is an instance of.</param>
/// <param name="Path">Where the file said the prefab was, which a capture names where the project no longer knows it.</param>
/// <param name="Overrides">What it changed and added below the prefab's root.</param>
/// <param name="Removed">What it took off the prefab's root.</param>
/// <param name="Assets">The file's assets, which the overrides name by their keys.</param>
internal sealed record UnbuiltInstance(
    AssetGuid Prefab,
    string? Path,
    IReadOnlyList<SceneOverride> Overrides,
    IReadOnlyList<string> Removed,
    IReadOnlyList<SceneAsset> Assets);

/// <summary>
/// Where an id a field names is looked for in an expanded document: in the prefab instance holding the
/// field's entity, then each instance around it, then the whole document. Nearest first, so a wheel in each
/// of two cars names its own car's body by the prefab's id; an instance added inside another looks there next.
/// </summary>
/// <param name="document">The expanded document, whose entities are the last place looked.</param>
internal sealed class SceneScopes(SceneDocument document)
{
    private readonly SceneDocument _document = document;
    private readonly List<(Dictionary<ulong, int> Map, HashSet<ulong> Twice, int Within)> _scopes = [];
    private readonly List<int> _of = [];
    private Dictionary<ulong, int>? _whole;
    private HashSet<ulong>? _twice;

    /// <summary>
    /// The entity of <paramref name="id"/> as the one at <paramref name="from"/> finds it, and
    /// whether the place it was found holds two of that id, the first of which it is; null for none.
    /// </summary>
    public int? Find(int from, ulong id, out bool twice)
    {
        for (int scope = from >= 0 && from < _of.Count ? _of[from] : -1; scope >= 0; scope = _scopes[scope].Within)
        {
            if (_scopes[scope].Map.TryGetValue(id, out int at))
            {
                twice = _scopes[scope].Twice.Contains(id);
                return at;
            }
        }

        if (_whole is null)
        {
            _whole = [];
            _twice = [];
            for (int at = 0; at < _document.Entities.Count; at++)
            {
                if (_document.Entities[at].Id is ulong named && !_whole.TryAdd(named, at))
                {
                    _twice.Add(named);
                }
            }
        }

        twice = _twice!.Contains(id);
        return _whole.TryGetValue(id, out int found) ? found : null;
    }

    /// <summary>A place to look, an instance's map of ids, inside <paramref name="within"/> (-1 for the whole document); its index.</summary>
    internal int Open(Dictionary<ulong, int> map, HashSet<ulong> twice, int within)
    {
        _scopes.Add((map, twice, within));
        return _scopes.Count - 1;
    }

    /// <summary>Says the entity at <paramref name="at"/> looks in <paramref name="scope"/> first.</summary>
    internal void Place(int at, int scope)
    {
        while (_of.Count <= at)
        {
            _of.Add(-1);
        }

        _of[at] = scope;
    }
}

/// <summary>Replacing every prefab instance in a document with the entities it stands for.</summary>
/// <remarks>
/// Document to document: nothing here touches a world. Nesting is the same call one level down, since a
/// prefab is a scene; what is guarded against is a prefab holding itself, directly or round a ring, and a
/// chain past <see cref="MaximumDepth"/>.
/// </remarks>
public static class PrefabExpansion
{
    /// <summary>
    /// How deep instances may nest before it is treated as a mistake: not the ring guard, which the stack of
    /// what is being expanded is, but one against an absurd chain; a real one is two or three deep.
    /// </summary>
    public const int MaximumDepth = 16;

    /// <summary>What a file says it took off, when the mesh is: the component a mesh is drawn by; see <see cref="SceneOverride.Removed"/>.</summary>
    public const string MeshName = "Mesh3d";

    /// <summary>What a file says it took off, when the material is: what the name of the component a material is drawn by starts with.</summary>
    public const string MaterialName = "MeshMaterial3d";

    /// <summary>Expands every instance in a document, recursively.</summary>
    /// <param name="document">The scene to expand.</param>
    /// <param name="prefabs">Where the documents instances refer to come from.</param>
    /// <returns>The flattened scene, which of its entities are instance roots, and any notes.</returns>
    public static SceneExpansion Expand(SceneDocument document, IPrefabSource prefabs)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(prefabs);

        // Nothing to do is the common case and is worth being exactly free: a scene with no
        // instances comes back as itself rather than as a rebuilt copy of itself.
        if (!HasInstances(document))
        {
            return new SceneExpansion(document, new Dictionary<int, AssetGuid>(), [], new Dictionary<int, AssetGuid>(), new Dictionary<int, AssetGuid>());
        }

        var state = new Expansion(prefabs);
        SceneDocument result = state.Run(document);
        return new SceneExpansion(result, state.Instances, state.Notes, state.Supplied, state.Templates) { Scopes = state.Scopes, Addresses = state.Addresses, Unbuilt = state.Unbuilt };
    }

    /// <summary>
    /// What a document calls an entity of an instance it holds: <paramref name="part"/>, its id in the instance's
    /// prefab, through <paramref name="instance"/>, the instance's id in the document. Forty-eight bits, never zero.
    /// </summary>
    /// <remarks>
    /// Two instances of one prefab hold the same ids, so a change to the second chair's cushion is named
    /// through the second chair, each instance on the way outermost first, mixed into one number: two rounds
    /// of SplitMix64's finalizer (Steele, Lea and Flood, <i>Fast Splittable Pseudorandom Number Generators</i>,
    /// 2014, with David Stafford's Mix13 constants), the instance's id first. Fixed as the format is: files name
    /// parts by it.
    /// </remarks>
    /// <param name="instance">The instance's id in the document that holds it.</param>
    /// <param name="part">The entity's id in the instance's prefab, or what it is called through an instance that holds it.</param>
    internal static ulong Through(ulong instance, ulong part)
    {
        ulong mixed = Finish(Finish(instance ^ 0x9E3779B97F4A7C15UL) ^ part) & ((1UL << 48) - 1);
        return mixed == 0 ? 1 : mixed;

        static ulong Finish(ulong value)
        {
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
            return value ^ (value >> 31);
        }
    }

    /// <summary>Whether a document refers to any prefab at all.</summary>
    /// <param name="document">The scene to look at.</param>
    public static bool HasInstances(SceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        foreach (SceneEntity entity in document.Entities)
        {
            if (entity.Prefab is not null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether two asset entries name the same thing.</summary>
    /// <remarks>
    /// A file is its identity and its piece (<c>#Mesh0/Primitive0</c>), so two paths that have converged share it;
    /// a mesh with neither is supplied by name, so the name is it; a described material is its numbers, texture
    /// keys translated first. Where only one has an identity, as for a file deleted since, the paths are
    /// compared, or a scene would keep a phantom change.
    /// </remarks>
    /// <param name="left">One entry.</param>
    /// <param name="right">The other.</param>
    internal static bool SameAsset(SceneAsset left, SceneAsset right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        if (left.Kind != right.Kind)
        {
            return false;
        }

        if (left.Guid.Known && right.Guid.Known)
        {
            return left.Guid == right.Guid
                && string.Equals(
                    AssetDatabase.Label(left.Path),
                    AssetDatabase.Label(right.Path),
                    StringComparison.Ordinal);
        }

        if (left.Path is not null || right.Path is not null)
        {
            return string.Equals(left.Path, right.Path, StringComparison.Ordinal);
        }

        return left.Material is null && right.Material is null
            ? string.Equals(left.Name, right.Name, StringComparison.Ordinal)
            : left.Material == right.Material;
    }

    /// <summary>One run of the expansion, and everything it accumulates.</summary>
    private sealed class Expansion
    {
        private static readonly Dictionary<string, string> Unchanged =
            new(StringComparer.Ordinal);

        private readonly IPrefabSource _prefabs;
        private readonly SceneDocument _result = new();
        private readonly HashSet<string> _keys = new(StringComparer.Ordinal);
        private readonly List<AssetGuid> _stack = [];
        private readonly List<string> _paths = [];

        /// <summary>
        /// Where each entity of every instance being expanded ended up, by the id its own document gave it,
        /// innermost instance last; empty while nothing a scene can override is being expanded.
        /// </summary>
        /// <remarks>
        /// One map an instance, so each of two instances of one prefab resolves its overrides against its own parts;
        /// a nested one too, as a prefab overrides what it instances. Every entity lands in each map open then.
        /// </remarks>
        private readonly List<Dictionary<ulong, int>> _addressable = [];

        /// <summary>
        /// Beside each of <see cref="_addressable"/>, the ids two of its entities have: one prefab
        /// placed twice inside another names its parts alike in each. Said only as a change names one,
        /// since a document placing a card twice is no mistake, and nothing changing either is none.
        /// </summary>
        private readonly List<HashSet<ulong>> _twice = [];

        /// <summary>Beside each of <see cref="_addressable"/>, its place among <see cref="Scopes"/>.</summary>
        private readonly List<int> _open = [];

        /// <summary>
        /// Beside each of <see cref="_addressable"/>, the same entities by what that instance's prefab calls each, parts
        /// of instances it holds through their instance (<see cref="PrefabExpansion.Through"/>): looked in first, the
        /// other after, for a file from before parts were named so.
        /// </summary>
        private readonly List<Dictionary<ulong, int>> _addressed = [];

        /// <summary>
        /// Beside each of <see cref="_addressable"/>, the instance's id in the document that holds it,
        /// which what it supplied is named through outside it; null for a variant's top, which is its
        /// base's instance and named as the variant names it, and for an instance at the top of the
        /// document expanded.
        /// </summary>
        private readonly List<ulong?> _through = [];

        public Expansion(IPrefabSource prefabs)
        {
            _prefabs = prefabs;
            Scopes = new SceneScopes(_result);
        }

        /// <summary>Where each entity of the result looks for an id a field of it names.</summary>
        public SceneScopes Scopes { get; }

        public Dictionary<int, AssetGuid> Instances { get; } = [];

        /// <summary>Which of <see cref="Instances"/> stand in for one whose prefab was not built; see <see cref="UnbuiltInstance"/>.</summary>
        public Dictionary<int, UnbuiltInstance> Unbuilt { get; } = [];

        public List<string> Notes { get; } = [];

        public Dictionary<int, AssetGuid> Supplied { get; } = [];

        public Dictionary<int, AssetGuid> Templates { get; } = [];

        /// <summary>What the document expanded calls each entity an instance it holds supplied, where not its own id; see <see cref="SceneExpansion.Addresses"/>.</summary>
        public Dictionary<int, ulong> Addresses { get; } = [];

        public SceneDocument Run(SceneDocument document)
        {
            Emit(document, null, Adopt(document), null);
            return _result;
        }

        /// <summary>Copies one document's entities into the result, expanding any instances among them.</summary>
        /// <remarks>
        /// Placed first and joined second, as the format never promised a parent comes before its child.
        /// </remarks>
        /// <param name="document">The document to copy from.</param>
        /// <param name="root">The result index to hang this document's roots off, or null for the top-level scene.</param>
        /// <param name="keys">This document's asset keys, translated into the result's.</param>
        /// <param name="of">The prefab whose file this document is, or null for the scene itself.</param>
        private void Emit(
            SceneDocument document,
            int? root,
            Dictionary<string, string> keys,
            AssetGuid? of)
        {
            var placed = new int[document.Entities.Count];

            for (int i = 0; i < document.Entities.Count; i++)
            {
                SceneEntity entity = document.Entities[i];

                // An instance at the top of what is expanded names its parts as its prefab does: a
                // variant's top, which is its base's instance, or one a scene places, whose parts the
                // scene's file names in that instance's own overrides.
                bool top = root is null && of is null && (entity.Parent is not int above || above < 0 || above >= document.Entities.Count || above == i);
                placed[i] = entity.Prefab is string reference
                    ? Instance(document, entity, reference, keys, of, through: top ? null : entity.Id)
                    : Copy(entity, null, keys);

                Remember(entity.Id, placed[i]);

                // Everything a prefab's file holds is that prefab's, an instance it holds included,
                // and what it adds inside one; see Apply.
                if (of is AssetGuid prefab)
                {
                    Supplied[placed[i]] = prefab;
                }
            }

            for (int i = 0; i < document.Entities.Count; i++)
            {
                // A parent inside this document is wherever that entity ended up; one that is not
                // in it is the entity this document was hung off, which is how a prefab's roots
                // become children of the instance.
                int? parent = document.Entities[i].Parent is int at && at >= 0 && at < placed.Length && at != i
                    ? placed[at]
                    : root;

                Reparent(placed[i], parent);
            }
        }

        /// <summary>Puts one ordinary entity into the result, with its asset keys translated.</summary>
        private int Copy(SceneEntity entity, int? parent, Dictionary<string, string> keys)
        {
            _result.Entities.Add(new SceneEntity
            {
                // Carried rather than reissued: this is what the world will hold and what a later
                // capture will write back, so an entity that arrives here from a prefab keeps the
                // prefab's name for it.
                Id = entity.Id,
                Name = entity.Name,
                Parent = parent,
                Mesh = Translate(entity.Mesh, keys),
                Material = Translate(entity.Material, keys),
                Components = entity.Components,
            });

            int at = _result.Entities.Count - 1;
            Scopes.Place(at, Innermost);
            return at;
        }

        /// <summary>The place the instance being expanded looks first, or -1 outside every instance.</summary>
        private int Innermost => _open.Count > 0 ? _open[^1] : -1;

        /// <summary>Points an entity that is already in the result at its parent.</summary>
        private void Reparent(int at, int? parent)
        {
            SceneEntity entity = _result.Entities[at];

            if (entity.Parent == parent)
            {
                return;
            }

            _result.Entities[at] = new SceneEntity
            {
                Id = entity.Id,
                Name = entity.Name,
                Parent = parent,
                Mesh = entity.Mesh,
                Material = entity.Material,
                Components = entity.Components,
            };
        }

        /// <summary>
        /// Puts one instance into the result, as the prefab's entities. One refused still takes its place, as an
        /// entity with its overrides alone, so what the scene parented to it stays put; the note says what is missing.
        /// </summary>
        /// <param name="document">The document that places it.</param>
        /// <param name="entity">The instance, as that document has it.</param>
        /// <param name="reference">The key of the prefab among that document's assets.</param>
        /// <param name="keys">That document's asset keys, translated into the result's.</param>
        /// <param name="of">The prefab whose file that document is, or null for the scene itself.</param>
        /// <param name="through">
        /// What the instance's parts are named through outside it, its id in the document that places
        /// it; null where they are named as its prefab names them; see <see cref="_through"/>.
        /// </param>
        /// <param name="within">
        /// Where the instance's entities look after its own, as <see cref="SceneScopes"/> says: the
        /// instance it was added inside, or by default whatever is being expanded around it.
        /// </param>
        private int Instance(
            SceneDocument document,
            SceneEntity entity,
            string reference,
            Dictionary<string, string> keys,
            AssetGuid? of,
            ulong? through,
            int? within = null)
        {
            SceneAsset? asset = Find(document, reference);

            if (asset is null || asset.Kind != SceneAssetKind.Prefab)
            {
                Notes.Add($"'{reference}' is not a prefab in this scene, so nothing was built for it");
                return Copy(entity, null, keys);
            }

            string where = asset.Path ?? asset.Guid.ToString();

            if (asset.Guid.Known && _stack.Contains(asset.Guid))
            {
                Notes.Add(
                    $"'{where}' contains itself, through {string.Join(" -> ", _paths)}, so the " +
                    "instance inside it was left empty");
                return StandIn(document, entity, keys, of, asset);
            }

            if (_stack.Count >= MaximumDepth)
            {
                Notes.Add(
                    $"prefabs are nested more than {MaximumDepth} deep at '{where}', which is " +
                    "further than this build follows");
                return StandIn(document, entity, keys, of, asset);
            }

            SceneDocument? prefab = _prefabs.Open(asset.Guid, asset.Path, out string why);

            if (prefab is null)
            {
                Notes.Add($"'{where}' could not be built: {why}");
                return StandIn(document, entity, keys, of, asset);
            }

            if (!SceneDocument.Reads(prefab.Version))
            {
                Notes.Add(
                    $"'{where}' is version {prefab.Version} and this build reads versions " +
                    $"{SceneDocument.OldestReadable} to {SceneDocument.CurrentVersion}, so " +
                    "nothing was built for it");
                return StandIn(document, entity, keys, of, asset);
            }

            foreach (string note in prefab.RepeatedIds(where))
            {
                Notes.Add(note);
            }

            int[] roots = Roots(prefab);

            if (roots.Length != 1)
            {
                Notes.Add(
                    $"'{where}' has {roots.Length} roots and a prefab has exactly one, so nothing " +
                    "was built for it");
                return StandIn(document, entity, keys, of, asset);
            }

            // The prefab's own keys, translated once into the result's. Two instances of one
            // prefab therefore share its mesh and its material rather than loading each twice.
            Dictionary<string, string> inner = Adopt(prefab);
            SceneEntity source = prefab.Entities[roots[0]];

            if (source.Prefab is string baseKey)
            {
                return Variant(document, entity, keys, of, through, within, asset, where, prefab, roots[0], inner, baseKey);
            }

            // The instance takes the prefab root's place, the instance's components merged over the root's and
            // its name and drawing where it says any; both sides' keys translated here against their own documents.
            int placed = Copy(
                new SceneEntity
                {
                    // The instance's own id, which is what the world holds and a capture writes
                    // back, so an instance opened and saved is not given a new one each time.
                    Id = entity.Id,
                    Name = entity.Name ?? source.Name,
                    Mesh = Said(entity.Mesh, keys) is string mesh
                        ? mesh
                        : Takes(entity.Removed, MeshName) ? null : Translate(source.Mesh, inner),
                    Material = Said(entity.Material, keys) is string material
                        ? material
                        : Takes(entity.Removed, MaterialName) ? null : Translate(source.Material, inner),
                    Components = Override(Taken(source.Components, entity.Removed), entity.Components),
                },
                null,
                Unchanged);

            // Only an instance the scene says is recorded: one nested inside a prefab is the prefab's, and
            // marking it would have a capture write it as the scene's.
            if (of is null && asset.Guid.Known)
            {
                Instances[placed] = asset.Guid;
            }
            else if (asset.Guid.Known && IsUiDocument(asset, prefab))
            {
                Templates[placed] = asset.Guid;
            }

            // A map for this instance alone, to the end of its subtree, its root in it under the prefab's name
            // for it, which its overrides use; the maps outside learn the root by the instance's id on return.
            var own = new Dictionary<ulong, int>();
            var addressed = new Dictionary<ulong, int>();
            if (source.Id is ulong prefabRoot)
            {
                own[prefabRoot] = placed;
                addressed[prefabRoot] = placed;
            }

            // The same map is where the instance's entities look for an entity a field names, the root
            // among them, which the prefab's file names by the prefab's id for it.
            HashSet<ulong> twice = [];
            int scope = Scopes.Open(own, twice, within ?? Innermost);
            Scopes.Place(placed, scope);

            Open(own, addressed, twice, scope, through, asset.Guid, where);
            try
            {
                Emit(Without(prefab, roots[0]), placed, inner, asset.Guid);
                Apply(entity.Overrides, placed, document, keys, of);
            }
            finally
            {
                Close();
            }

            return placed;
        }

        /// <summary>
        /// An instance whose prefab was not built, in its place as an entity with its overrides alone. One the
        /// scene itself places is still marked an instance of its prefab, and keeps what its file said below
        /// the prefab's root and took off it, which a capture writes back as it was: saved, it is still an
        /// instance with all it changed, there for when the prefab can be built again. One inside a prefab is
        /// the prefab's, which a scene never writes.
        /// </summary>
        private int StandIn(SceneDocument document, SceneEntity entity, Dictionary<string, string> keys, AssetGuid? of, SceneAsset asset)
        {
            int placed = Copy(entity, null, keys);

            if (of is null && asset.Guid.Known)
            {
                Instances[placed] = asset.Guid;
                Unbuilt[placed] = new UnbuiltInstance(asset.Guid, asset.Path, entity.Overrides, entity.Removed, document.Assets);
            }

            return placed;
        }

        /// <summary>Starts the maps of an instance being expanded, and puts its prefab on the stack.</summary>
        private void Open(Dictionary<ulong, int> own, Dictionary<ulong, int> addressed, HashSet<ulong> twice, int scope, ulong? through, AssetGuid prefab, string where)
        {
            _addressable.Add(own);
            _addressed.Add(addressed);
            _twice.Add(twice);
            _open.Add(scope);
            _through.Add(through);
            _stack.Add(prefab);
            _paths.Add(where);
        }

        /// <summary>Ends what <see cref="Open"/> started.</summary>
        private void Close()
        {
            _stack.RemoveAt(_stack.Count - 1);
            _paths.RemoveAt(_paths.Count - 1);
            _addressable.RemoveAt(_addressable.Count - 1);
            _addressed.RemoveAt(_addressed.Count - 1);
            _twice.RemoveAt(_twice.Count - 1);
            _open.RemoveAt(_open.Count - 1);
            _through.RemoveAt(_through.Count - 1);
        }

        /// <summary>
        /// Puts one instance of a variant into the result: its base's entities, what the variant changed and added,
        /// and what this instance did over that.
        /// </summary>
        /// <remarks>
        /// A variant's root is an instance of its base in the variant's file, so it is built by <see cref="Instance"/>
        /// one level down, after this instance's map is opened to learn every entity by its document's name. The
        /// variant is on the stack while its base is built, so a variant of itself is refused as any ring is.
        /// </remarks>
        /// <param name="document">The document that places it.</param>
        /// <param name="entity">The instance, as that document has it.</param>
        /// <param name="keys">That document's asset keys, translated into the result's.</param>
        /// <param name="of">The prefab whose file that document is, or null for the scene itself.</param>
        /// <param name="through">What the instance's parts are named through outside it; see <see cref="Instance"/>.</param>
        /// <param name="within">Where the instance's entities look after its own; see <see cref="Instance"/>.</param>
        /// <param name="asset">The variant, as that document names it.</param>
        /// <param name="where">The variant's path, or its identity, for a note.</param>
        /// <param name="variant">The variant's file.</param>
        /// <param name="rootAt">Where the variant's root is in its file.</param>
        /// <param name="inner">The variant's asset keys, translated into the result's.</param>
        /// <param name="baseKey">The key of its base among the variant's assets.</param>
        private int Variant(
            SceneDocument document,
            SceneEntity entity,
            Dictionary<string, string> keys,
            AssetGuid? of,
            ulong? through,
            int? within,
            SceneAsset asset,
            string where,
            SceneDocument variant,
            int rootAt,
            Dictionary<string, string> inner,
            string baseKey)
        {
            SceneEntity source = variant.Entities[rootAt];
            var own = new Dictionary<ulong, int>();
            var addressed = new Dictionary<ulong, int>();
            HashSet<ulong> twice = [];
            int scope = Scopes.Open(own, twice, within ?? Innermost);
            Open(own, addressed, twice, scope, through, asset.Guid, where);

            int placed;
            try
            {
                // Its base's parts are named in it as the base names them: the variant holds the one
                // instance of its base, at its top, so nothing of the base's is named twice there.
                placed = Instance(
                    variant,
                    new SceneEntity
                    {
                        Id = entity.Id,
                        Name = source.Name,
                        Mesh = source.Mesh,
                        Material = source.Material,
                        Prefab = baseKey,
                        Overrides = source.Overrides,
                        Components = source.Components,
                        Removed = source.Removed,
                    },
                    baseKey,
                    inner,
                    asset.Guid,
                    through: null);

                if (source.Id is ulong variantRoot)
                {
                    own[variantRoot] = placed;
                    addressed[variantRoot] = placed;
                }

                // What this instance said of its root, over the variant's: its name and drawing
                // wherever it said anything, and its components merged field by field.
                SceneEntity built = _result.Entities[placed];
                _result.Entities[placed] = new SceneEntity
                {
                    Id = built.Id,
                    Parent = built.Parent,
                    Name = entity.Name ?? built.Name,
                    Mesh = Said(entity.Mesh, keys) ?? (Takes(entity.Removed, MeshName) ? null : built.Mesh),
                    Material = Said(entity.Material, keys) ?? (Takes(entity.Removed, MaterialName) ? null : built.Material),
                    Components = Override(Taken(built.Components, entity.Removed), entity.Components),
                };

                Emit(Without(variant, rootAt), placed, inner, asset.Guid);
                Apply(entity.Overrides, placed, document, keys, of);
            }
            finally
            {
                Close();
            }

            if (of is null && asset.Guid.Known)
            {
                Instances[placed] = asset.Guid;
            }

            return placed;
        }

        /// <summary>
        /// Notes where an entity of the instances being expanded ended up: each instance learns it by what its
        /// prefab calls it, named through every instance between, and so does the document expanded.
        /// </summary>
        /// <param name="id">The entity's id in the document it came from.</param>
        /// <param name="at">Where it landed in the result.</param>
        /// <param name="added">Whether the innermost instance's overrides added it.</param>
        private void Remember(ulong? id, int at, bool added = false)
        {
            if (id is not ulong named)
            {
                return;
            }

            for (int map = 0; map < _addressable.Count; map++)
            {
                if (!_addressable[map].TryAdd(named, at))
                {
                    _twice[map].Add(named);
                }
            }

            int last = _through.Count - (added ? 2 : 1);
            for (int map = -1; map < _addressed.Count; map++)
            {
                ulong? address = null;
                for (int along = map + 1; along <= last; along++)
                {
                    if (_through[along] is ulong instance)
                    {
                        address = address is ulong outer ? PrefabExpansion.Through(outer, instance) : instance;
                    }
                }

                ulong called = address is ulong path ? PrefabExpansion.Through(path, named) : named;
                if (map < 0)
                {
                    if (called != named)
                    {
                        Addresses[at] = called;
                    }
                }
                else
                {
                    _addressed[map].TryAdd(called, at);
                }
            }
        }

        /// <summary>Whether a prefab is a UI document: one whose file says its class, or that is read from a <c>.ui</c> file.</summary>
        private static bool IsUiDocument(SceneAsset asset, SceneDocument prefab) =>
            prefab.UiClass is not null
            || (asset.Path is { } path && path.EndsWith(".ui", StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Applies what the scene changed and added below the instance's root, placed first and joined second, as
        /// an addition may hang off another listed after it.
        /// </summary>
        /// <param name="overrides">What the instance said.</param>
        /// <param name="root">Where the instance's own root landed in the result.</param>
        /// <param name="document">The document that said it, which names the prefab of an instance it added.</param>
        /// <param name="keys">That document's asset keys, translated into the result's.</param>
        /// <param name="of">The prefab whose file that document is, or null for the scene itself.</param>
        private void Apply(
            List<SceneOverride> overrides,
            int root,
            SceneDocument document,
            Dictionary<string, string> keys,
            AssetGuid? of)
        {
            if (overrides.Count == 0)
            {
                return;
            }

            foreach (SceneOverride over in overrides)
            {
                if (over.Parent is null)
                {
                    Change(over, keys);
                    continue;
                }

                // Under the root to start with, so that an addition whose parent turns out to name
                // nothing is somewhere visible rather than nowhere at all.
                int at = over.Prefab is string reference
                    ? Added(over, reference, root, document, keys, of)
                    : Copy(
                        new SceneEntity
                        {
                            Id = over.Id,
                            Name = over.Name,
                            Mesh = over.Mesh,
                            Material = over.Material,
                            Components = over.Components,
                        },
                        root,
                        keys);

                Remember(over.Id, at, added: true);

                // What a prefab's file adds inside an instance is the prefab's, as the rest of the
                // file is; what a scene adds is its own.
                if (of is AssetGuid prefab)
                {
                    Supplied[at] = prefab;
                }
            }

            Dictionary<ulong, int> own = _addressed[^1];

            foreach (SceneOverride over in overrides)
            {
                if (over.Parent is not ulong parent || !own.TryGetValue(over.Id, out int at))
                {
                    continue;
                }

                if (Named(parent, out _) is int under)
                {
                    Reparent(at, under);
                    continue;
                }

                Notes.Add(
                    $"an entity this scene added inside an instance hangs from {parent}, which " +
                    "the prefab no longer has, so it was put at the instance's root");
            }
        }

        /// <summary>Puts an instance added inside another into the result, under that one's root.</summary>
        /// <remarks>
        /// Built as the document that added it builds its own, the instance around it put aside, so a lamp put inside
        /// a lamp is no ring; and out of sight of that instance's map, as its insides are said in its own overrides.
        /// The maps further out still learn it.
        /// </remarks>
        private int Added(
            SceneOverride over,
            string reference,
            int root,
            SceneDocument document,
            Dictionary<string, string> keys,
            AssetGuid? of)
        {
            Dictionary<ulong, int> around = _addressable[^1];
            Dictionary<ulong, int> addressed = _addressed[^1];
            HashSet<ulong> twice = _twice[^1];
            int scope = _open[^1];
            ulong? through = _through[^1];
            AssetGuid holder = _stack[^1];
            string path = _paths[^1];
            Close();
            int at;

            try
            {
                at = Instance(
                    document,
                    new SceneEntity
                    {
                        Id = over.Id,
                        Name = over.Name,
                        Mesh = over.Mesh,
                        Material = over.Material,
                        Prefab = reference,
                        Overrides = over.Overrides,
                        Components = over.Components,
                        Removed = over.Removed,
                    },
                    reference,
                    keys,
                    of,
                    through: over.Id,
                    within: scope);
            }
            finally
            {
                Open(around, addressed, twice, scope, through, holder, path);
            }

            Reparent(at, root);
            return at;
        }

        /// <summary>Applies one change to an entity the prefab supplied.</summary>
        private void Change(SceneOverride over, Dictionary<string, string> keys)
        {
            if (Named(over.Id, out bool twice) is not int at)
            {
                Notes.Add(
                    $"this scene changed entity {over.Id} of an instance and the prefab no longer " +
                    "has it, so the change was dropped");
                return;
            }

            if (twice)
            {
                Notes.Add(
                    $"this scene changed entity {over.Id} of an instance, which holds two entities " +
                    "called that — one prefab instanced twice inside another does this — so the " +
                    "first was changed");
            }

            SceneEntity current = _result.Entities[at];

            _result.Entities[at] = new SceneEntity
            {
                Id = current.Id,
                Parent = current.Parent,
                Name = over.Name ?? current.Name,
                Mesh = Said(over.Mesh, keys) ?? (Takes(over.Removed, MeshName) ? null : current.Mesh),
                Material = Said(over.Material, keys) ?? (Takes(over.Removed, MaterialName) ? null : current.Material),

                // The same merge the root gets, field by field, for the same reason: an instance
                // that says where a headlight is should not also have to say how big it is. What
                // it took off goes first, so what it put on again is its own.
                Components = Override(Taken(current.Components, over.Removed), over.Components),
            };
        }

        /// <summary>Whether <paramref name="removed"/> takes off <paramref name="name"/>.</summary>
        private static bool Takes(List<string> removed, string name) => removed.Contains(name, StringComparer.Ordinal);

        /// <summary>The components with those <paramref name="removed"/> names taken off.</summary>
        private static List<SceneComponent> Taken(List<SceneComponent> components, List<string> removed) =>
            removed.Count == 0 ? components : [.. components.Where(component => !removed.Contains(component.Name, StringComparer.Ordinal))];

        /// <summary>
        /// The entity of the instance being expanded an override names: by what its prefab calls it,
        /// or, for a file written before a part was named through the instance holding it, by the part's
        /// own id, the first of two that have it, which <paramref name="twice"/> says.
        /// </summary>
        private int? Named(ulong id, out bool twice)
        {
            twice = false;
            if (_addressed[^1].TryGetValue(id, out int at))
            {
                return at;
            }

            twice = _twice[^1].Contains(id);
            return _addressable[^1].TryGetValue(id, out at) ? at : null;
        }

        /// <summary>The prefab without its root, with every parent index moved down past it.</summary>
        private static SceneDocument Without(SceneDocument prefab, int root)
        {
            var rest = new SceneDocument();
            rest.Assets.AddRange(prefab.Assets);

            for (int i = 0; i < prefab.Entities.Count; i++)
            {
                if (i == root)
                {
                    continue;
                }

                SceneEntity entity = prefab.Entities[i];

                // A parent that was the root becomes "outside this document", which is what hangs
                // the prefab's own children off the instance.
                int? parent = entity.Parent is int at && at != root
                    ? at > root ? at - 1 : at
                    : null;

                rest.Entities.Add(new SceneEntity
                {
                    Id = entity.Id,
                    Name = entity.Name,
                    Parent = parent,
                    Mesh = entity.Mesh,
                    Material = entity.Material,
                    Prefab = entity.Prefab,
                    Overrides = entity.Overrides,
                    Components = entity.Components,
                    Removed = entity.Removed,
                });
            }

            return rest;
        }

        /// <summary>Which entities of a document have no parent inside it.</summary>
        private static int[] Roots(SceneDocument document)
        {
            var roots = new List<int>();

            for (int i = 0; i < document.Entities.Count; i++)
            {
                int? parent = document.Entities[i].Parent;

                if (parent is not int at || at < 0 || at >= document.Entities.Count || at == i)
                {
                    roots.Add(i);
                }
            }

            return [.. roots];
        }

        /// <summary>
        /// The prefab's components with the instance's merged over them, field by field, so an instance moving one
        /// need not restate its scale.
        /// </summary>
        private static List<SceneComponent> Override(
            List<SceneComponent> prefab,
            List<SceneComponent> instance)
        {
            if (instance.Count == 0)
            {
                return prefab;
            }

            var merged = new List<SceneComponent>(prefab.Count + instance.Count);
            var taken = new HashSet<string>(StringComparer.Ordinal);

            foreach (SceneComponent component in prefab)
            {
                SceneComponent? over = Named(instance, component.Name);

                if (over is null)
                {
                    merged.Add(component);
                    continue;
                }

                taken.Add(component.Name);
                merged.Add(new SceneComponent
                {
                    Name = component.Name,
                    Fields = Fields(component.Fields, over.Fields),
                });
            }

            // A component the instance carries and the prefab does not is added, because that is
            // what it means for the scene to have put one on.
            foreach (SceneComponent component in instance)
            {
                if (!taken.Contains(component.Name))
                {
                    merged.Add(component);
                }
            }

            return merged;
        }

        private static SceneComponent? Named(List<SceneComponent> components, string name)
        {
            foreach (SceneComponent component in components)
            {
                if (string.Equals(component.Name, name, StringComparison.Ordinal))
                {
                    return component;
                }
            }

            return null;
        }

        private static List<SceneField> Fields(List<SceneField> prefab, List<SceneField> instance)
        {
            if (instance.Count == 0)
            {
                return prefab;
            }

            var merged = new List<SceneField>(prefab.Count + instance.Count);
            var taken = new HashSet<string>(StringComparer.Ordinal);

            foreach (SceneField field in prefab)
            {
                SceneField? over = null;

                foreach (SceneField candidate in instance)
                {
                    if (string.Equals(candidate.Name, field.Name, StringComparison.Ordinal))
                    {
                        over = candidate;
                        break;
                    }
                }

                merged.Add(over ?? field);

                if (over is not null)
                {
                    taken.Add(field.Name);
                }
            }

            foreach (SceneField field in instance)
            {
                if (!taken.Contains(field.Name))
                {
                    merged.Add(field);
                }
            }

            return merged;
        }

        /// <summary>The asset a key names in a document, or null.</summary>
        private static SceneAsset? Find(SceneDocument document, string key)
        {
            foreach (SceneAsset asset in document.Assets)
            {
                if (string.Equals(asset.Name, key, StringComparison.Ordinal))
                {
                    return asset;
                }
            }

            return null;
        }

        private static string? Translate(string? key, Dictionary<string, string> keys) =>
            key is not null && keys.TryGetValue(key, out string? found) ? found : key;

        /// <summary>
        /// What a scene's change inside an instance draws with, in the result's keys; null where it
        /// says nothing, or names an asset its file does not have, which is said, so the prefab's
        /// is kept rather than nothing drawn.
        /// </summary>
        private string? Said(string? key, Dictionary<string, string> keys)
        {
            if (key is null)
            {
                return null;
            }

            if (keys.TryGetValue(key, out string? found))
            {
                return found;
            }

            Notes.Add(
                $"a change inside an instance draws with '{key}', which the scene does not have, " +
                "so the prefab's is kept");
            return null;
        }

        /// <summary>
        /// Brings a document's assets into the result, reusing what is there: twenty lamps naming one mesh share one
        /// entry, one load and one handle.
        /// </summary>
        private Dictionary<string, string> Adopt(SceneDocument document)
        {
            var keys = new Dictionary<string, string>(StringComparer.Ordinal);

            // Images and meshes first, materials last: a material names its textures by key, so
            // the images have to have landed before one can be compared against what is here.
            foreach (SceneAsset asset in document.Assets)
            {
                if (asset.Kind != SceneAssetKind.Material)
                {
                    keys[asset.Name] = Adopt(asset, asset.Material);
                }
            }

            foreach (SceneAsset asset in document.Assets)
            {
                if (asset.Kind == SceneAssetKind.Material)
                {
                    keys[asset.Name] = Adopt(
                        asset,
                        asset.Material is SceneMaterial material
                            ? Retexture(material, keys)
                            : null);
                }
            }

            return keys;
        }

        /// <summary>The key an asset has in the result, adding it if it is new.</summary>
        private string Adopt(SceneAsset asset, SceneMaterial? described)
        {
            var wanted = new SceneAsset
            {
                Name = asset.Name,
                Kind = asset.Kind,
                Path = asset.Path,
                Guid = asset.Guid,
                Material = described,
            };

            foreach (SceneAsset present in _result.Assets)
            {
                if (SameAsset(present, wanted))
                {
                    return present.Name;
                }
            }

            string name = asset.Name;

            for (int suffix = 2; _keys.Contains(name); suffix++)
            {
                name = $"{asset.Name}#{suffix}";
            }

            _result.Assets.Add(new SceneAsset
            {
                Name = name,
                Kind = wanted.Kind,
                Path = wanted.Path,
                Guid = wanted.Guid,
                Material = wanted.Material,
            });

            _keys.Add(name);
            return name;
        }

        /// <summary>A material with its texture slots pointing at the result's image keys.</summary>
        private static SceneMaterial Retexture(
            SceneMaterial material,
            Dictionary<string, string> keys) =>
            material with
            {
                Texture = Translate(material.Texture, keys),
                EmissiveTexture = Translate(material.EmissiveTexture, keys),
                MetallicRoughnessTexture = Translate(material.MetallicRoughnessTexture, keys),
                NormalMapTexture = Translate(material.NormalMapTexture, keys),
                OcclusionTexture = Translate(material.OcclusionTexture, keys),
            };
    }
}
