using System.Runtime.InteropServices;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A scene's instances brought up to date with a prefab that changed since they were built, what
/// the scene changed in each kept, and each entity still there told as the one it was.
/// </summary>
public sealed class PrefabRefreshTests : IDisposable
{
    /// <summary>Prefabs a test wrote and may write again, found by the identity each was given.</summary>
    private sealed class Shelf : IPrefabSource
    {
        private readonly Dictionary<AssetGuid, SceneDocument> _held = [];

        public AssetGuid Add(SceneDocument prefab)
        {
            var id = new AssetGuid(Guid.NewGuid());
            _held[id] = prefab;
            return id;
        }

        public void Replace(AssetGuid id, SceneDocument prefab) => _held[id] = prefab;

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

    private const ulong LampRoot = 1001;
    private const ulong Bulb = 1002;
    private const ulong Shade = 1003;
    private const ulong Chain = 1004;

    private readonly Shelf _shelf = new();
    private readonly BuiltPrefabs _built = new();
    private readonly List<World> _worlds = [];

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }
    }

    private World Ready()
    {
        World world = World.Create();
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        return world;
    }

    private static SceneComponent Placed(double x, double y, double z) =>
        new()
        {
            Name = "Transform",
            Fields =
            [
                new SceneField("translation.x", [x]),
                new SceneField("translation.y", [y]),
                new SceneField("translation.z", [z]),
                new SceneField("rotation.x", [0]),
                new SceneField("rotation.y", [0]),
                new SceneField("rotation.z", [0]),
                new SceneField("rotation.w", [1]),
                new SceneField("scale.x", [1]),
                new SceneField("scale.y", [1]),
                new SceneField("scale.z", [1]),
            ],
        };

    /// <summary>A lamp: a root with a bulb and a shade under it, and, if asked, a chain.</summary>
    private static SceneDocument Lamp(double shade = 3, bool chain = false, bool withShade = true)
    {
        var prefab = new SceneDocument();
        prefab.Entities.Add(new SceneEntity { Id = LampRoot, Name = "Lamp", Components = [Placed(0, 1, 0)] });
        prefab.Entities.Add(new SceneEntity { Id = Bulb, Name = "Bulb", Parent = 0, Components = [Placed(0, 2, 0)] });
        if (withShade)
        {
            prefab.Entities.Add(new SceneEntity { Id = Shade, Name = "Shade", Parent = 0, Components = [Placed(0, shade, 0)] });
        }

        if (chain)
        {
            prefab.Entities.Add(new SceneEntity { Id = Chain, Name = "Chain", Parent = 0, Components = [Placed(0, 4, 0)] });
        }

        return prefab;
    }

    private static SceneAsset PrefabAsset(string key, AssetGuid prefab) =>
        new() { Name = key, Kind = SceneAssetKind.Prefab, Path = $"prefabs/{key}.prefab", Guid = prefab };

    /// <summary>Builds a scene through what keeps the prefabs it reads, as the editor builds one.</summary>
    private SceneLoad Build(World world, SceneDocument scene) =>
        SceneFile.Apply(world, scene, world.CreateScene(), AssetDatabase.Empty, _built.Reading(_shelf));

    private PrefabRefreshed Refresh(World world, SceneId scene)
    {
        IReadOnlyList<AssetGuid> changed = _built.Changed(_shelf);
        PrefabRefreshed refreshed = PrefabRefresh.Refresh(world, scene, changed, _built.Before(_shelf), _built.Reading(_shelf), AssetDatabase.Empty);
        foreach (AssetGuid id in changed)
        {
            _built.Settle(id, _shelf.Open(id, null, out _)!);
        }

        return refreshed;
    }

    private static ulong Find(World world, SceneId scene, string name) =>
        SceneFile.EntitiesIn(world, scene).SingleOrDefault(entity => world.EntityName(entity) == name);

    /// <summary>The entity called <paramref name="name"/> directly under <paramref name="parent"/>.</summary>
    private static ulong Under(World world, SceneId scene, ulong parent, string name) =>
        SceneFile.EntitiesIn(world, scene).Single(entity => world.ParentOf(entity) == parent && world.EntityName(entity) == name);

    private static Transform Local(World world, ulong entity)
    {
        Span<byte> bytes = stackalloc byte[ComponentType<Transform>.Size];
        world.ReadComponent(entity, world.Transform().Id, bytes);
        return MemoryMarshal.Read<Transform>(bytes);
    }

    private static void Move(World world, ulong entity, float y)
    {
        Transform moved = Local(world, entity);
        moved.TranslationY = y;
        world.WriteTransform(entity, moved);
    }

    private static uint Order(World world, ulong entity)
    {
        var rows = new EntityRow[256];
        world.Entities(0, rows, out _);
        return rows.Single(row => row.Id == entity).Order;
    }

    private static ulong IdOf(World world, ulong entity) =>
        SceneFile.Named(world, [entity]).GetValueOrDefault(entity);

    /// <summary>
    /// An instance of a prefab that changed is built again of it: what the prefab gained is there,
    /// what it moved is moved, what the scene moved stays where the scene put it, and the instance
    /// is where it was among its siblings, under its id, each entity of it told as the one it was.
    /// </summary>
    [Fact]
    public void AnInstanceOfAChangedPrefabIsBuiltAgainKeepingWhatTheSceneChanged()
    {
        World world = Ready();
        AssetGuid lamp = _shelf.Add(Lamp());

        var document = new SceneDocument();
        document.Assets.Add(PrefabAsset("lamp", lamp));
        document.Entities.Add(new SceneEntity { Id = 1, Name = "Room", Components = [Placed(0, 0, 0)] });
        document.Entities.Add(new SceneEntity { Id = 77, Parent = 0, Prefab = "lamp" });
        document.Entities.Add(new SceneEntity { Id = 2, Name = "Chair", Parent = 0, Components = [Placed(1, 0, 0)] });

        SceneLoad loaded = Build(world, document);
        SceneId scene = loaded.Scene;
        ulong room = Find(world, scene, "Room");
        ulong oldBulb = Find(world, scene, "Bulb");
        ulong oldLamp = Find(world, scene, "Lamp");
        Move(world, oldBulb, 8f);
        uint order = Order(world, oldLamp);

        _shelf.Replace(lamp, Lamp(shade: 5, chain: true));
        PrefabRefreshed refreshed = Refresh(world, scene);

        Assert.Equal(1, refreshed.Instances);
        Assert.True(refreshed.Notes.Count == 0, string.Join(" | ", refreshed.Notes));

        ulong newLamp = Find(world, scene, "Lamp");
        Assert.NotEqual(oldLamp, newLamp);
        Assert.Equal(77ul, IdOf(world, newLamp));
        Assert.Equal(room, world.ParentOf(newLamp));
        Assert.Equal(order, Order(world, newLamp));

        Assert.Equal(8f, Local(world, Find(world, scene, "Bulb")).TranslationY, 3);
        Assert.Equal(5f, Local(world, Find(world, scene, "Shade")).TranslationY, 3);
        Assert.Equal(newLamp, world.ParentOf(Find(world, scene, "Chain")));

        Assert.Contains((oldLamp, newLamp), refreshed.Remade);
        Assert.Contains((oldBulb, Find(world, scene, "Bulb")), refreshed.Remade);
        Assert.Equal(3, refreshed.Remade.Count);

        // Settled: nothing more to do until it changes again.
        Assert.Empty(_built.Changed(_shelf));
    }

    /// <summary>
    /// A copy of an instance, made as the hierarchy duplicates one, is an instance like it: built
    /// again of the prefab with it, and still one after.
    /// </summary>
    [Fact]
    public void ACopyOfAnInstanceIsBuiltAgainWithIt()
    {
        World world = Ready();
        AssetGuid lamp = _shelf.Add(Lamp());

        var document = new SceneDocument();
        document.Assets.Add(PrefabAsset("lamp", lamp));
        document.Entities.Add(new SceneEntity { Id = 77, Prefab = "lamp" });
        SceneId scene = Build(world, document).Scene;

        ulong original = Find(world, scene, "Lamp");

        // As the hierarchy's Duplicate does: kept, put back as a copy, the copy named afresh.
        for (int copy = 0; copy < 2; copy++)
        {
            ulong token = SceneFile.NewId();
            world.KeepEntities(original, token);
            IReadOnlyList<(ulong Was, ulong Is)> copies = world.PutBackEntities(token);
            world.ForgetEntities(token);
            SceneFile.Copied(world, [.. copies.Select(pair => pair.Is)]);
            SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _built.Before(_shelf));
        }

        Assert.Equal(3, SceneFile.Instanced(world, SceneFile.EntitiesIn(world, scene)).Count);

        _shelf.Replace(lamp, Lamp(chain: true));
        PrefabRefreshed refreshed = Refresh(world, scene);

        Assert.Equal(3, refreshed.Instances);
        Assert.Empty(refreshed.Notes);
        Assert.Equal(3, SceneFile.Instanced(world, SceneFile.EntitiesIn(world, scene)).Count);
        Assert.Equal(3, SceneFile.EntitiesIn(world, scene).Count(entity => world.EntityName(entity) == "Chain"));
    }

    /// <summary>
    /// What the prefab no longer has goes, with what the scene changed in it, which is said; and
    /// an instance whose prefab did not change is left as it was, its entities the same entities.
    /// </summary>
    [Fact]
    public void WhatThePrefabLostGoesAndAnotherPrefabsInstanceIsLeftAlone()
    {
        World world = Ready();
        AssetGuid lamp = _shelf.Add(Lamp());

        var post = new SceneDocument();
        post.Entities.Add(new SceneEntity { Id = 3001, Name = "Post", Components = [Placed(0, 0, 0)] });
        AssetGuid pylon = _shelf.Add(post);

        var document = new SceneDocument();
        document.Assets.Add(PrefabAsset("lamp", lamp));
        document.Assets.Add(PrefabAsset("pylon", pylon));
        document.Entities.Add(new SceneEntity { Id = 77, Prefab = "lamp" });
        document.Entities.Add(new SceneEntity { Id = 78, Prefab = "pylon" });

        SceneId scene = Build(world, document).Scene;
        ulong standing = Find(world, scene, "Post");
        Move(world, Find(world, scene, "Shade"), 9f);

        _shelf.Replace(lamp, Lamp(withShade: false));
        PrefabRefreshed refreshed = Refresh(world, scene);

        Assert.Equal(1, refreshed.Instances);
        Assert.Equal(0ul, Find(world, scene, "Shade"));
        Assert.Contains(refreshed.Notes, note => note.Contains("no longer has", StringComparison.Ordinal));
        Assert.Equal(2, refreshed.Remade.Count);
        Assert.Equal(standing, Find(world, scene, "Post"));
    }

    /// <summary>An instance of a prefab that holds the one that changed is built again too.</summary>
    [Fact]
    public void AnInstanceOfAPrefabHoldingTheChangedOneIsBuiltAgain()
    {
        World world = Ready();
        AssetGuid lamp = _shelf.Add(Lamp());

        var room = new SceneDocument();
        room.Assets.Add(PrefabAsset("lamp", lamp));
        room.Entities.Add(new SceneEntity { Id = 2001, Name = "Room", Components = [Placed(0, 0, 0)] });
        room.Entities.Add(new SceneEntity { Id = 2002, Parent = 0, Prefab = "lamp" });
        AssetGuid rooms = _shelf.Add(room);

        var document = new SceneDocument();
        document.Assets.Add(PrefabAsset("room", rooms));
        document.Entities.Add(new SceneEntity { Id = 77, Prefab = "room" });

        SceneId scene = Build(world, document).Scene;
        Assert.Equal(0ul, Find(world, scene, "Chain"));

        _shelf.Replace(lamp, Lamp(chain: true));
        PrefabRefreshed refreshed = Refresh(world, scene);

        Assert.Equal(1, refreshed.Instances);
        Assert.Equal(Find(world, scene, "Lamp"), world.ParentOf(Find(world, scene, "Chain")));
        Assert.Equal(77ul, IdOf(world, Find(world, scene, "Room")));
    }

    /// <summary>
    /// An instance put inside another's, both of prefabs that changed, is built again with the one
    /// it is inside, once — as an instance the scene added to it, of its own prefab as that is now.
    /// </summary>
    [Fact]
    public void AnInstanceInsideAnotherIsBuiltWithIt()
    {
        World world = Ready();
        AssetGuid lamp = _shelf.Add(Lamp());

        var post = new SceneDocument();
        post.Entities.Add(new SceneEntity { Id = 3001, Name = "Post", Components = [Placed(0, 0, 0)] });
        AssetGuid pylon = _shelf.Add(post);

        var document = new SceneDocument();
        document.Assets.Add(PrefabAsset("lamp", lamp));
        document.Assets.Add(PrefabAsset("pylon", pylon));
        document.Entities.Add(new SceneEntity { Id = 77, Prefab = "lamp" });
        document.Entities.Add(new SceneEntity { Id = 78, Prefab = "pylon" });

        SceneId scene = Build(world, document).Scene;
        world.Place(Find(world, scene, "Post"), Find(world, scene, "Bulb"), 0, keepWorld: false);

        var taller = new SceneDocument();
        taller.Entities.Add(new SceneEntity { Id = 3001, Name = "Post", Components = [Placed(0, 7, 0)] });
        _shelf.Replace(lamp, Lamp(chain: true));
        _shelf.Replace(pylon, taller);

        PrefabRefreshed refreshed = Refresh(world, scene);

        Assert.Equal(1, refreshed.Instances);
        Assert.NotEqual(0ul, Find(world, scene, "Chain"));
        Assert.Equal(Find(world, scene, "Bulb"), world.ParentOf(Find(world, scene, "Post")));
        Assert.Equal(7f, Local(world, Find(world, scene, "Post")).TranslationY, 3);
        Assert.Equal(
            pylon,
            SceneFile.Instanced(world, [Find(world, scene, "Post")]).GetValueOrDefault(Find(world, scene, "Post")));
    }

    /// <summary>
    /// A lamp put inside another lamp is built again with it when the lamp changes, and each of
    /// their parts is told as the one it was, though the lamp names both alike: the inner one's
    /// bulb, moved by the scene, keeps where it was put, and the outer one's where the lamp says.
    /// </summary>
    [Fact]
    public void ALampInsideALampIsBuiltAgainTellingTheirPartsApart()
    {
        World world = Ready();
        AssetGuid lamp = _shelf.Add(Lamp());

        var document = new SceneDocument();
        document.Assets.Add(PrefabAsset("lamp", lamp));
        document.Entities.Add(new SceneEntity { Id = 77, Name = "Outer", Prefab = "lamp" });
        document.Entities.Add(new SceneEntity { Id = 78, Name = "Inner", Prefab = "lamp" });

        SceneId scene = Build(world, document).Scene;
        ulong outer = Find(world, scene, "Outer");
        ulong inner = Find(world, scene, "Inner");
        world.Place(inner, Under(world, scene, outer, "Shade"), 0, keepWorld: false);
        ulong outerBulb = Under(world, scene, outer, "Bulb");
        ulong innerBulb = Under(world, scene, inner, "Bulb");
        Move(world, innerBulb, 9f);

        _shelf.Replace(lamp, Lamp(chain: true));
        PrefabRefreshed refreshed = Refresh(world, scene);

        Assert.Empty(refreshed.Notes);
        Assert.Equal(1, refreshed.Instances);
        Dictionary<ulong, ulong> remade = refreshed.Remade.ToDictionary(pair => pair.Was, pair => pair.Is);
        ulong outerNow = Find(world, scene, "Outer");
        ulong innerNow = Find(world, scene, "Inner");
        Assert.Equal((outerNow, innerNow), (remade[outer], remade[inner]));
        Assert.Equal(Under(world, scene, outerNow, "Bulb"), remade[outerBulb]);
        Assert.Equal(Under(world, scene, innerNow, "Bulb"), remade[innerBulb]);
        Assert.Equal(2f, Local(world, remade[outerBulb]).TranslationY, 3);
        Assert.Equal(9f, Local(world, remade[innerBulb]).TranslationY, 3);
        Assert.Equal(Under(world, scene, outerNow, "Shade"), world.ParentOf(innerNow));
        Assert.Equal(2, SceneFile.EntitiesIn(world, scene).Count(entity => world.EntityName(entity) == "Chain"));
    }

    /// <summary>The lamp with its bulb hung from its shade, and, if asked, a second entity it names as the bulb.</summary>
    private static SceneDocument Rehung(bool twice = false)
    {
        var prefab = new SceneDocument();
        prefab.Entities.Add(new SceneEntity { Id = LampRoot, Name = "Lamp", Components = [Placed(0, 1, 0)] });
        prefab.Entities.Add(new SceneEntity { Id = Shade, Name = "Shade", Parent = 0, Components = [Placed(0, 3, 0)] });
        prefab.Entities.Add(new SceneEntity { Id = Bulb, Name = "Bulb", Parent = 1, Components = [Placed(0, 2, 0)] });
        if (twice)
        {
            prefab.Entities.Add(new SceneEntity { Id = Bulb, Name = "Spare bulb", Parent = 1, Components = [Placed(0, 2, 0)] });
        }

        return prefab;
    }

    /// <summary>
    /// A part the prefab hung somewhere else is told as the one it was, by its own name, where one
    /// entity has it before and after — and where two have it after, neither is guessed at.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APartThePrefabMovedIsToldAsItWasWhereItIsOne(bool twice)
    {
        World world = Ready();
        AssetGuid lamp = _shelf.Add(Lamp());

        var document = new SceneDocument();
        document.Assets.Add(PrefabAsset("lamp", lamp));
        document.Entities.Add(new SceneEntity { Id = 77, Prefab = "lamp" });

        SceneId scene = Build(world, document).Scene;
        ulong bulb = Find(world, scene, "Bulb");

        _shelf.Replace(lamp, Rehung(twice));
        PrefabRefreshed refreshed = Refresh(world, scene);

        Dictionary<ulong, ulong> remade = refreshed.Remade.ToDictionary(pair => pair.Was, pair => pair.Is);
        Assert.Equal(Find(world, scene, "Shade"), world.ParentOf(Find(world, scene, "Bulb")));
        if (twice)
        {
            Assert.False(remade.ContainsKey(bulb));
        }
        else
        {
            Assert.Equal(Find(world, scene, "Bulb"), remade[bulb]);
        }
    }

    /// <summary>
    /// A model's prefab given a root of its own — Preserve Hierarchy turned on — is built again
    /// with it: the instance's root keeps where the scene put it, and the node it was is a child.
    /// </summary>
    [Fact]
    public void ARootOfItsOwnIsBuiltUnderAnInstanceWhereTheScenePutIt()
    {
        World world = Ready();

        var collapsed = new SceneDocument();
        collapsed.Entities.Add(new SceneEntity { Id = 501, Name = "pyramid", Components = [Placed(0, 0, 0)] });
        AssetGuid model = _shelf.Add(collapsed);

        var document = new SceneDocument();
        document.Assets.Add(PrefabAsset("pyramid", model));
        document.Entities.Add(new SceneEntity { Id = 77, Prefab = "pyramid", Components = [Placed(3, 0, 0)] });
        SceneId scene = Build(world, document).Scene;

        var kept = new SceneDocument();
        kept.Entities.Add(new SceneEntity { Id = 500, Name = "pyramid", Components = [Placed(0, 0, 0)] });
        kept.Entities.Add(new SceneEntity { Id = 501, Name = "Pyramid", Parent = 0, Components = [Placed(0, 0, 0)] });
        _shelf.Replace(model, kept);

        PrefabRefreshed refreshed = Refresh(world, scene);

        ulong root = Find(world, scene, "pyramid");
        Assert.Equal(77ul, IdOf(world, root));
        Assert.Equal(3f, Local(world, root).TranslationX, 3);
        Assert.Equal(root, world.ParentOf(Find(world, scene, "Pyramid")));
        Assert.Single(refreshed.Remade);
    }

    /// <summary>
    /// What keeps the prefabs a build read keeps each the first time, says which changed since, gives
    /// the kept one to a capture, and keeps another once its instances are brought up to date.
    /// </summary>
    [Fact]
    public void BuiltPrefabsKeepWhatTheWorldWasBuiltOf()
    {
        AssetGuid lamp = _shelf.Add(Lamp());
        SceneDocument first = _built.Reading(_shelf).Open(lamp, null, out _)!;

        SceneDocument changed = Lamp(chain: true);
        _shelf.Replace(lamp, changed);
        Assert.Same(changed, _built.Reading(_shelf).Open(lamp, null, out _));

        Assert.Equal([lamp], _built.Changed(_shelf));
        Assert.Same(first, _built.Before(_shelf).Open(lamp, null, out _));

        _built.Settle(lamp, changed);
        Assert.Empty(_built.Changed(_shelf));
        Assert.Same(changed, _built.Before(_shelf).Open(lamp, null, out _));

        _built.Clear();
        Assert.Equal(0, _built.Count);
    }

    /// <summary>
    /// A kept prefab that cannot be read now is not among the changed, as its instances keep what they
    /// were built of, and is told with why; read again, it is neither.
    /// </summary>
    [Fact]
    public void AKeptPrefabThatCannotBeReadIsToldWithWhy()
    {
        AssetGuid lamp = _shelf.Add(Lamp());
        _ = _built.Reading(_shelf).Open(lamp, null, out _);

        List<(AssetGuid Prefab, string Why)> unread = [];
        Assert.Empty(_built.Changed(new Shelf(), unread));
        Assert.Equal([(lamp, "nothing on this shelf has that identity")], unread);

        unread.Clear();
        Assert.Empty(_built.Changed(_shelf, unread));
        Assert.Empty(unread);
    }
}
