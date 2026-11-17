using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// A variant: a prefab whose top is an instance of another, its base, with what it changed. Built of
/// the base with the variant's changes, and an instance's own over those; a base changed reaches it
/// but where the variant changed it; made of an instance, saying only what differs; unpacked, an
/// instance of its base; and an original made of one follows nothing.
/// </summary>
public sealed class PrefabVariantTests : IDisposable
{
    /// <summary>Prefabs a test wrote, found by the identity each was given, and written again.</summary>
    private sealed class Shelf : IPrefabSource
    {
        private readonly Dictionary<AssetGuid, SceneDocument> _held = [];

        public AssetGuid Add(SceneDocument prefab)
        {
            var id = new AssetGuid(Guid.NewGuid());
            _held[id] = prefab;
            return id;
        }

        public void Set(AssetGuid id, SceneDocument prefab) => _held[id] = prefab;

        public SceneDocument? Open(AssetGuid id, string? path, out string why)
        {
            if (_held.TryGetValue(id, out SceneDocument? found))
            {
                why = string.Empty;
                return found;
            }

            why = "nothing on this shelf has that identity";
            return null;
        }
    }

    private readonly Shelf _shelf = new();
    private readonly List<World> _worlds = [];

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }
    }

    /// <summary>
    /// A red chest, a variant of the chest with its lid raised and a gem added, placed in a scene with
    /// its lock moved and a coin put on it: the chest's entities, the variant's changes and the
    /// scene's over them, the variant's name on its top. Written again, the scene says its instance's
    /// own changes and no more, the coin hung from the variant's name for its top.
    /// </summary>
    [Fact]
    public void AVariantIsItsBaseWithItsChanges_AndAnInstanceSaysOnlyItsOwn()
    {
        World world = Ready();
        (AssetGuid chests, AssetGuid reds) = Chests();
        var scene = new SceneDocument();
        scene.Assets.Add(PrefabAsset("red", reds));
        scene.Entities.Add(new SceneEntity
        {
            Id = 77,
            Prefab = "red",
            Components = [Placed(4)],
            Overrides =
            [
                new SceneOverride { Id = 13, Components = [Placed(0.7)] },
                new SceneOverride { Id = 88, Parent = 21, Name = "Coin", Components = [Placed(3)] },
            ],
        });

        SceneLoad load = SceneFile.Apply(world, scene, world.CreateScene(), AssetDatabase.Empty, _shelf);

        Assert.Empty(load.Notes);
        ulong top = Find(world, load.Scene, "Red Chest");
        Assert.Equal(reds, SceneFile.PrefabOf(world, top));
        Assert.Equal((4f, 1.2f, 2f), (world.ReadTransform(top)!.Value.TranslationY, world.ReadTransform(top)!.Value.ScaleX, world.ReadTransform(top)!.Value.ScaleZ));
        Assert.Equal(1.5f, world.ReadTransform(Find(world, load.Scene, "Lid"))!.Value.TranslationY, 3);
        Assert.Equal(0.7f, world.ReadTransform(Find(world, load.Scene, "Lock"))!.Value.TranslationY, 3);
        Assert.Equal(2f, world.ReadTransform(Find(world, load.Scene, "Gem"))!.Value.TranslationY, 3);
        Assert.Equal(top, world.ParentOf(Find(world, load.Scene, "Coin")));
        Assert.Equal(5, SceneFile.EntitiesIn(world, load.Scene).Count());

        SceneDocument saved = SceneFile.Capture(world, SceneFile.EntitiesIn(world, load.Scene), AssetDatabase.Empty, _shelf).Document;
        SceneEntity instance = Assert.Single(saved.Entities);
        Assert.Equal(reds, saved.Assets.Single(asset => asset.Name == instance.Prefab).Guid);
        Assert.Equal(["translation.y"], Fields(instance.Components));
        Assert.Equal([(13ul, (ulong?)null), (88ul, 21ul)], instance.Overrides.Select(over => (over.Id, over.Parent)));
        Assert.Equal(chests, PrefabMaking.BaseOf(_shelf.Open(reds, null, out _)!));
    }

    /// <summary>
    /// The chest given a lower lid and a higher lock: the red chest's instance takes the lock, and
    /// keeps the lid the variant raised. An instance renamed, and drawn with a mesh of its own, is
    /// called and drawn as it says; a variant's file holding an entity of its own under its top
    /// builds it there.
    /// </summary>
    [Fact]
    public void ABaseChangedReachesItsVariant_ButNotWhereTheVariantChangedIt()
    {
        (AssetGuid chests, AssetGuid reds) = Chests();
        var strapped = new SceneDocument();
        strapped.Assets.Add(PrefabAsset("chest", chests));
        strapped.Entities.Add(new SceneEntity { Id = 31, Name = "Strapped Chest", Prefab = "chest" });
        strapped.Entities.Add(new SceneEntity { Id = 32, Name = "Strap", Parent = 0, Components = [Placed(0.5)] });
        AssetGuid straps = _shelf.Add(strapped);
        var scene = new SceneDocument();
        scene.Assets.Add(PrefabAsset("red", reds));
        scene.Assets.Add(PrefabAsset("strapped", straps));
        scene.Assets.Add(new SceneAsset { Name = "gem", Kind = SceneAssetKind.Mesh, Path = "models/gem.glb#Mesh0/Primitive0" });
        scene.Entities.Add(new SceneEntity { Id = 77, Name = "Ruby", Prefab = "red", Mesh = "gem" });
        scene.Entities.Add(new SceneEntity { Id = 78, Prefab = "strapped" });

        _shelf.Set(chests, Chest(lid: 3, lockAt: 0.4));
        SceneExpansion expanded = PrefabExpansion.Expand(scene, _shelf);
        SceneDocument built = expanded.Document;

        Assert.Empty(expanded.Notes);
        int ruby = built.Entities.FindIndex(entity => entity.Name == "Ruby");
        Assert.Equal(1.5, Y(built, "Lid", ruby), 3);
        Assert.Equal(0.4, Y(built, "Lock", ruby), 3);
        Assert.DoesNotContain(built.Entities, entity => entity.Name == "Red Chest");
        Assert.Equal("models/gem.glb#Mesh0/Primitive0", built.Assets.Single(asset => asset.Name == built.Entities[ruby].Mesh).Path);

        int strap = built.Entities.FindIndex(entity => entity.Name == "Strap");
        Assert.Equal("Strapped Chest", built.Entities[built.Entities[strap].Parent!.Value].Name);
        Assert.Equal(0.5, Y(built, "Strap"), 3);
    }

    /// <summary>
    /// A chest placed and its lid moved, made a variant: its top an instance of the chest, at the
    /// origin, with the lid's change and nothing else; its place given back; built, the chest with the
    /// lid moved.
    /// </summary>
    [Fact]
    public void AnInstanceMadeAVariant_SaysOnlyWhatItChanged()
    {
        World world = Ready();
        (AssetGuid chests, _) = Chests();
        var scene = new SceneDocument();
        scene.Assets.Add(PrefabAsset("chest", chests));
        scene.Entities.Add(new SceneEntity { Id = 77, Prefab = "chest", Components = [Placed(4)] });
        SceneId made = SceneFile.Apply(world, scene, world.CreateScene(), AssetDatabase.Empty, _shelf).Scene;
        ulong top = Find(world, made, "Chest");
        ulong lid = Find(world, made, "Lid");
        Transform raised = world.ReadTransform(lid)!.Value;
        raised.TranslationY = 6f;
        world.WriteTransform(lid, raised);

        MadePrefab variant = PrefabMaking.CaptureVariant(world, top, AssetDatabase.Empty, _shelf, SceneWriting.Default);

        SceneEntity root = Assert.Single(variant.Document.Entities);
        Assert.Equal(chests, PrefabMaking.BaseOf(variant.Document));
        Assert.DoesNotContain(Fields(root.Components), field => field.StartsWith("translation.", StringComparison.Ordinal));
        Assert.Equal(12ul, Assert.Single(root.Overrides).Id);
        Assert.Equal(4f, variant.Placed.TranslationY, 3);
        Assert.Empty(variant.Notes);
        Assert.Equal(chests, SceneFile.PrefabOf(world, top));

        AssetGuid saved = _shelf.Add(variant.Document);
        var placing = new SceneDocument();
        placing.Assets.Add(PrefabAsset("mine", saved));
        placing.Entities.Add(new SceneEntity { Id = 5, Prefab = "mine" });
        SceneDocument built = PrefabExpansion.Expand(placing, _shelf).Document;
        Assert.Equal(6, Y(built, "Lid"), 3);
        Assert.Equal(0.2, Y(built, "Lock"), 3);

        Assert.Throws<ArgumentException>(() => PrefabMaking.CaptureVariant(world, lid, AssetDatabase.Empty, _shelf, SceneWriting.Default));
    }

    /// <summary>
    /// A red chest's instance unpacked is an instance of the chest: the chest's parts still its, the
    /// gem the variant added the scene's; packed again, the red chest's; unpacked completely, nothing's.
    /// And an original made of it is the chest, its lid raised and its gem, an instance of nothing.
    /// </summary>
    [Fact]
    public void AVariantsInstanceUnpacked_IsAnInstanceOfItsBase_AndAnOriginalOfItFollowsNothing()
    {
        World world = Ready();
        (AssetGuid chests, AssetGuid reds) = Chests();
        var scene = new SceneDocument();
        scene.Assets.Add(PrefabAsset("red", reds));
        scene.Entities.Add(new SceneEntity { Id = 77, Prefab = "red" });
        SceneId made = SceneFile.Apply(world, scene, world.CreateScene(), AssetDatabase.Empty, _shelf).Scene;
        ulong top = Find(world, made, "Red Chest");
        ulong lid = Find(world, made, "Lid");
        ulong gem = Find(world, made, "Gem");

        Unpacked? unpacked = PrefabUnpack.Unpack(world, top, completely: false, _shelf);
        Assert.NotNull(unpacked);
        Assert.Equal(chests, SceneFile.PrefabOf(world, top));
        Assert.Equal(chests, SceneFile.Parts(world, [lid])[lid]);
        Assert.Empty(SceneFile.Parts(world, [gem]));
        PrefabUnpack.Repack(world, top, unpacked);
        Assert.Equal(reds, SceneFile.PrefabOf(world, top));
        Assert.Equal(reds, SceneFile.Parts(world, [gem])[gem]);

        MadePrefab original = PrefabMaking.Capture(world, top, AssetDatabase.Empty, _shelf, SceneWriting.Default);
        Assert.Null(PrefabMaking.BaseOf(original.Document));
        Assert.All(original.Document.Entities, entity => Assert.Null(entity.Prefab));
        Assert.Equal(["Red Chest", "Lid", "Lock", "Gem"], original.Document.Entities.Select(entity => entity.Name));
        Assert.Equal(reds, SceneFile.PrefabOf(world, top));

        Assert.NotNull(PrefabUnpack.Unpack(world, top, completely: true, _shelf));
        Assert.Null(SceneFile.PrefabOf(world, top));
        Assert.Empty(SceneFile.Parts(world, [lid]));
    }

    /// <summary>
    /// A red chest placed with its lock moved, its prefabs kept as a build read them: the chest written
    /// again with its lid lowered and a higher top brings the instance up to date, the variant's lid
    /// and the scene's lock kept; the red chest written again with its lid higher still, the same.
    /// </summary>
    [Fact]
    public void AVariantsInstanceIsBroughtUpToDateAsItsBaseOrItChanges()
    {
        World world = Ready();
        (AssetGuid chests, AssetGuid reds) = Chests();
        var built = new BuiltPrefabs();
        var scene = new SceneDocument();
        scene.Assets.Add(PrefabAsset("red", reds));
        scene.Entities.Add(new SceneEntity { Id = 77, Prefab = "red", Overrides = [new SceneOverride { Id = 13, Components = [Placed(0.7)] }] });
        SceneLoad load = SceneFile.Apply(world, scene, world.CreateScene(), AssetDatabase.Empty, built.Reading(_shelf));

        _shelf.Set(chests, Chest(lid: 0.1, lockAt: 0.2));
        IReadOnlyList<AssetGuid> changed = built.Changed(_shelf);
        Assert.Equal([chests], changed);
        PrefabRefreshed refreshed = PrefabRefresh.Refresh(world, load.Scene, changed, built.Before(_shelf), built.Reading(_shelf), AssetDatabase.Empty);
        built.Settle(chests, _shelf.Open(chests, null, out _)!);
        Assert.Equal(1, refreshed.Instances);
        Assert.Equal(1.5f, world.ReadTransform(Find(world, load.Scene, "Lid"))!.Value.TranslationY, 3);
        Assert.Equal(0.7f, world.ReadTransform(Find(world, load.Scene, "Lock"))!.Value.TranslationY, 3);

        SceneDocument higher = SceneJson.Parse(SceneJson.ToJson(_shelf.Open(reds, null, out _)!));
        higher.Entities[0].Overrides[0] = new SceneOverride { Id = 12, Components = [Placed(2.5)] };
        _shelf.Set(reds, higher);
        changed = built.Changed(_shelf);
        Assert.Equal([reds], changed);
        Assert.Equal(1, PrefabRefresh.Refresh(world, load.Scene, changed, built.Before(_shelf), built.Reading(_shelf), AssetDatabase.Empty).Instances);
        Assert.Equal(2.5f, world.ReadTransform(Find(world, load.Scene, "Lid"))!.Value.TranslationY, 3);
        Assert.Equal(0.7f, world.ReadTransform(Find(world, load.Scene, "Lock"))!.Value.TranslationY, 3);
        Assert.Equal(reds, SceneFile.PrefabOf(world, Find(world, load.Scene, "Red Chest")));
    }

    /// <summary>A variant of itself is built as an instance of nothing, said; a new variant of the chest is the chest.</summary>
    [Fact]
    public void AVariantOfItselfIsRefused_AndANewVariantIsItsBase()
    {
        var ring = new SceneDocument();
        AssetGuid rings = _shelf.Add(ring);
        ring.Assets.Add(PrefabAsset("ring", rings));
        ring.Entities.Add(new SceneEntity { Id = 1, Name = "Ring", Prefab = "ring" });
        var scene = new SceneDocument();
        scene.Assets.Add(PrefabAsset("ring", rings));
        scene.Entities.Add(new SceneEntity { Id = 2, Prefab = "ring" });

        SceneExpansion expanded = PrefabExpansion.Expand(scene, _shelf);
        Assert.Contains(expanded.Notes, note => note.Contains("contains itself", StringComparison.Ordinal));
        Assert.Single(expanded.Document.Entities);

        (AssetGuid chests, _) = Chests();
        SceneDocument fresh = PrefabMaking.NewVariant(chests, "prefabs/chest.prefab");
        Assert.Equal(chests, PrefabMaking.BaseOf(fresh));
        Assert.Equal("prefabs/chest.prefab", Assert.Single(fresh.Assets).Path);
        AssetGuid freshes = _shelf.Add(fresh);
        var placing = new SceneDocument();
        placing.Assets.Add(PrefabAsset("fresh", freshes));
        placing.Entities.Add(new SceneEntity { Id = 5, Prefab = "fresh" });
        SceneDocument built = PrefabExpansion.Expand(placing, _shelf).Document;
        Assert.Equal(["Chest", "Lid", "Lock"], built.Entities.Select(entity => entity.Name));
        Assert.Null(PrefabMaking.BaseOf(Chest(1, 0.2)));
    }

    /// <summary>The chest, its top deep, and the red chest: a variant of it with its top widened, its lid raised and a gem added.</summary>
    private (AssetGuid Chests, AssetGuid Reds) Chests()
    {
        AssetGuid chests = _shelf.Add(Chest(lid: 1, lockAt: 0.2));
        var red = new SceneDocument();
        red.Assets.Add(PrefabAsset("chest", chests));
        red.Entities.Add(new SceneEntity
        {
            Id = 21,
            Name = "Red Chest",
            Prefab = "chest",
            Components = [new SceneComponent { Name = "Transform", Fields = [new SceneField("scale.x", [1.2])] }],
            Overrides =
            [
                new SceneOverride { Id = 12, Components = [Placed(1.5)] },
                new SceneOverride { Id = 22, Parent = 11, Name = "Gem", Components = [Placed(2)] },
            ],
        });
        return (chests, _shelf.Add(red));
    }

    private static SceneDocument Chest(double lid, double lockAt)
    {
        var chest = new SceneDocument();
        chest.Entities.Add(new SceneEntity
        {
            Id = 11,
            Name = "Chest",
            Components = [new SceneComponent { Name = "Transform", Fields = [new SceneField("translation.y", [0.0]), new SceneField("scale.z", [2.0])] }],
        });
        chest.Entities.Add(new SceneEntity { Id = 12, Name = "Lid", Parent = 0, Components = [Placed(lid)] });
        chest.Entities.Add(new SceneEntity { Id = 13, Name = "Lock", Parent = 0, Components = [Placed(lockAt)] });
        return chest;
    }

    private World Ready()
    {
        World world = World.Create();
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        return world;
    }

    private static SceneComponent Placed(double y) =>
        new() { Name = "Transform", Fields = [new SceneField("translation.y", [y])] };

    private static SceneAsset PrefabAsset(string key, AssetGuid prefab) =>
        new() { Name = key, Kind = SceneAssetKind.Prefab, Path = $"prefabs/{key}.prefab", Guid = prefab };

    private static ulong Find(World world, SceneId scene, string name) =>
        SceneFile.EntitiesIn(world, scene).Single(entity => world.EntityName(entity) == name);

    private static IEnumerable<string> Fields(IEnumerable<SceneComponent> components) =>
        components.SelectMany(component => component.Fields).Select(field => field.Name);

    /// <summary>The height a built document gives the entity called <paramref name="name"/>, the first under <paramref name="under"/> where it is said.</summary>
    private static double Y(SceneDocument built, string name, int? under = null) =>
        built.Entities.First(entity => entity.Name == name && (under is null || entity.Parent == under)).Components
            .Single(component => component.Name == "Transform").Fields
            .Single(field => field.Name == "translation.y").Values[0].Number;
}
