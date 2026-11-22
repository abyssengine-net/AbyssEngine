using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// Turning a scene with instances in it into a scene with none.
/// </summary>
/// <remarks>
/// <b>Every one of these runs without a world, a window or a file.</b> Expanding an instance is a
/// document-to-document transformation, so a prefab is four lines in a test rather than something
/// written to a temporary folder — which is the same reason the panels are tested against
/// snapshots. What is left for the tests that do have a world is that the result gets built, not
/// what the result is.
/// </remarks>
public sealed class PrefabExpansionTests
{
    /// <summary>Prefabs a test wrote, found by the identity it was given.</summary>
    private sealed class Shelf : IPrefabSource
    {
        private readonly Dictionary<AssetGuid, SceneDocument> _held = [];

        public int Reads { get; private set; }

        public AssetGuid Add(SceneDocument prefab)
        {
            var id = new AssetGuid(Guid.NewGuid());
            _held[id] = prefab;
            return id;
        }

        public SceneDocument? Open(AssetGuid id, string? path, out string why)
        {
            Reads++;

            if (_held.TryGetValue(id, out SceneDocument? found))
            {
                why = string.Empty;
                return found;
            }

            why = "nothing on this shelf has that identity";
            return null;
        }
    }

    private static SceneComponent Transform(double x, double y, double z) =>
        new()
        {
            Name = "Transform",
            Fields =
            [
                new SceneField("translation.x", [x]),
                new SceneField("translation.y", [y]),
                new SceneField("translation.z", [z]),
            ],
        };

    private static SceneDocument Document(params SceneEntity[] entities)
    {
        var document = new SceneDocument();
        document.Entities.AddRange(entities);
        return document;
    }

    private static SceneDocument WithPrefab(AssetGuid prefab, string key, params SceneEntity[] entities)
    {
        SceneDocument document = Document(entities);

        document.Assets.Add(new SceneAsset
        {
            Name = key,
            Kind = SceneAssetKind.Prefab,
            Path = "prefabs/lamp.prefab",
            Guid = prefab,
        });

        return document;
    }

    private static double Value(SceneEntity entity, string component, string field)
    {
        foreach (SceneComponent held in entity.Components)
        {
            if (held.Name != component)
            {
                continue;
            }

            foreach (SceneField value in held.Fields)
            {
                if (value.Name == field)
                {
                    return value.Values[0].Number;
                }
            }
        }

        return double.NaN;
    }

    // ---------------------------------------------------------------------------------------
    // Below the root, which is what a document-local name is for
    // ---------------------------------------------------------------------------------------

    /// <summary>What the lamp's entities are called inside its own file.</summary>
    private const ulong Root = 1001;
    private const ulong Bulb = 1002;
    private const ulong Shade = 1003;

    /// <summary>A lamp: a root with a bulb and a shade under it, each with a name of its own.</summary>
    private static SceneDocument Lamp() =>
        Document(
            new SceneEntity { Id = Root, Name = "Lamp", Components = [Transform(0, 0, 0)] },
            new SceneEntity { Id = Bulb, Name = "Bulb", Parent = 0, Components = [Transform(0, 2, 0)] },
            new SceneEntity { Id = Shade, Name = "Shade", Parent = 0, Components = [Transform(0, 3, 0)] });

    /// <summary>The entity a name ended up as, or null.</summary>
    private static SceneEntity? Named(SceneDocument document, string name)
    {
        foreach (SceneEntity entity in document.Entities)
        {
            if (entity.Name == name)
            {
                return entity;
            }
        }

        return null;
    }

    /// <summary>A scene can move something below the root of an instance.</summary>
    /// <remarks>
    /// <b>The whole point of a document-local name.</b> Before this, an instance could say where
    /// its root was and nothing else — so a lamp whose shade needed turning by five degrees in one
    /// room had to stop being an instance, and the twenty other lamps stopped following it too.
    /// </remarks>
    [Fact]
    public void AnOverrideReachesBelowTheRoot()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Lamp());

        SceneDocument scene = WithPrefab(
            lamp,
            "lamp",
            new SceneEntity
            {
                Prefab = "lamp",
                Overrides =
                [
                    new SceneOverride { Id = Shade, Components = [Transform(9, 9, 9)] },
                ],
            });

        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);

        Assert.Empty(expanded.Notes);
        Assert.Equal(9d, Value(Named(expanded.Document, "Shade")!, "Transform", "translation.x"));

        // And only that one. The bulb is still the prefab's.
        Assert.Equal(2d, Value(Named(expanded.Document, "Bulb")!, "Transform", "translation.y"));
    }

    /// <summary>An override says only what differs, and the rest keeps following the prefab.</summary>
    /// <remarks>
    /// Field by field, the same rule the root has had all along: an instance that says where a
    /// shade is should not also have to say how big it is.
    /// </remarks>
    [Fact]
    public void AnOverrideLeavesTheFieldsItDoesNotMention()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Lamp());

        SceneDocument scene = WithPrefab(
            lamp,
            "lamp",
            new SceneEntity
            {
                Prefab = "lamp",
                Overrides =
                [
                    new SceneOverride
                    {
                        Id = Bulb,
                        Components =
                        [
                            new SceneComponent
                            {
                                Name = "Transform",
                                Fields = [new SceneField("translation.x", [4])],
                            },
                        ],
                    },
                ],
            });

        SceneEntity bulb = Named(PrefabExpansion.Expand(scene, shelf).Document, "Bulb")!;

        Assert.Equal(4d, Value(bulb, "Transform", "translation.x"));
        Assert.Equal(2d, Value(bulb, "Transform", "translation.y"));
    }

    /// <summary>A scene can add an entity inside an instance.</summary>
    [Fact]
    public void AnAdditionHangsFromTheEntityItNames()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Lamp());

        SceneDocument scene = WithPrefab(
            lamp,
            "lamp",
            new SceneEntity
            {
                Prefab = "lamp",
                Overrides =
                [
                    new SceneOverride
                    {
                        Id = 5001,
                        Parent = Shade,
                        Name = "Tassel",
                        Components = [Transform(0, 0, 1)],
                    },
                ],
            });

        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);

        Assert.Empty(expanded.Notes);

        SceneEntity tassel = Named(expanded.Document, "Tassel")!;
        Assert.Equal(
            expanded.Document.Entities.IndexOf(Named(expanded.Document, "Shade")!),
            tassel.Parent);
    }

    /// <summary>
    /// An addition can hang from the instance's root, which the scene names by the prefab's id for
    /// it, as a save writes it.
    /// </summary>
    [Fact]
    public void AnAdditionCanHangFromTheInstancesRoot()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Lamp());

        SceneDocument scene = WithPrefab(
            lamp,
            "lamp",
            new SceneEntity
            {
                Id = 77,
                Prefab = "lamp",
                Overrides = [new SceneOverride { Id = 5001, Parent = Root, Name = "Plinth" }],
            });

        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);

        Assert.Empty(expanded.Notes);
        Assert.Equal(
            expanded.Document.Entities.IndexOf(Named(expanded.Document, "Lamp")!),
            Named(expanded.Document, "Plinth")!.Parent);
    }

    /// <summary>An addition can hang from another addition, in either order in the file.</summary>
    /// <remarks>
    /// The file is written parent-first by a capture and is under no such obligation when somebody
    /// has edited it, so the resolution is two passes rather than one.
    /// </remarks>
    [Fact]
    public void AnAdditionCanHangFromAnotherAddition()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Lamp());

        SceneDocument scene = WithPrefab(
            lamp,
            "lamp",
            new SceneEntity
            {
                Prefab = "lamp",
                Overrides =
                [
                    new SceneOverride { Id = 5002, Parent = 5001, Name = "Flame" },
                    new SceneOverride { Id = 5001, Parent = Bulb, Name = "Wick" },
                ],
            });

        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);

        Assert.Empty(expanded.Notes);

        SceneEntity flame = Named(expanded.Document, "Flame")!;
        Assert.Equal(
            expanded.Document.Entities.IndexOf(Named(expanded.Document, "Wick")!),
            flame.Parent);
    }

    /// <summary>
    /// A change to something the prefab no longer has is a note, and the scene still opens.
    /// </summary>
    /// <remarks>
    /// <b>The failure a reference is signing up for.</b> A prefab is edited by somebody else on
    /// their own schedule, so an entity a scene was leaning on can simply stop existing — and a
    /// scene that refused to open because of it would be a scene held hostage by another file.
    /// </remarks>
    [Fact]
    public void AChangeToSomethingThatIsGoneIsANote()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Lamp());

        SceneDocument scene = WithPrefab(
            lamp,
            "lamp",
            new SceneEntity
            {
                Prefab = "lamp",
                Overrides = [new SceneOverride { Id = 4242, Components = [Transform(9, 9, 9)] }],
            });

        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);

        Assert.Equal(3, expanded.Document.Entities.Count);
        Assert.Contains(expanded.Notes, note => note.Contains("4242"));
    }

    /// <summary>An addition whose parent is gone is kept, at the instance's root.</summary>
    /// <remarks>
    /// Kept rather than dropped: a scene that loses an entity because somebody else moved one is
    /// worse than a scene with an entity in the wrong place, and only one of the two is visible.
    /// </remarks>
    [Fact]
    public void AnAdditionWhoseParentIsGoneGoesToTheRoot()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Lamp());

        SceneDocument scene = WithPrefab(
            lamp,
            "lamp",
            new SceneEntity
            {
                Prefab = "lamp",
                Overrides = [new SceneOverride { Id = 5001, Parent = 4242, Name = "Tassel" }],
            });

        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);

        SceneEntity tassel = Named(expanded.Document, "Tassel")!;
        Assert.Equal(
            expanded.Document.Entities.IndexOf(Named(expanded.Document, "Lamp")!),
            tassel.Parent);

        Assert.Contains(expanded.Notes, note => note.Contains("4242"));
    }

    /// <summary>Two instances of one prefab are changed independently.</summary>
    /// <remarks>
    /// <b>The case a map over the whole result would get wrong.</b> Both subtrees carry the same
    /// names, because they came out of the same file — so an override has to be resolved against
    /// the instance it belongs to and not against everything that has been placed so far.
    /// </remarks>
    [Fact]
    public void TwoInstancesAreOverriddenIndependently()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Lamp());

        SceneDocument scene = WithPrefab(
            lamp,
            "lamp",
            new SceneEntity
            {
                Name = "Left",
                Prefab = "lamp",
                Overrides = [new SceneOverride { Id = Shade, Components = [Transform(1, 0, 0)] }],
            },
            new SceneEntity
            {
                Name = "Right",
                Prefab = "lamp",
                Overrides = [new SceneOverride { Id = Shade, Components = [Transform(2, 0, 0)] }],
            });

        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);

        Assert.Empty(expanded.Notes);

        var shades = new List<double>();
        foreach (SceneEntity entity in expanded.Document.Entities)
        {
            if (entity.Name == "Shade")
            {
                shades.Add(Value(entity, "Transform", "translation.x"));
            }
        }

        Assert.Equal([1d, 2d], shades);
    }

    /// <summary>A scene with no instances is handed back unchanged, and not rebuilt.</summary>
    /// <remarks>
    /// The same object, deliberately: every scene in this project has no instances in it, and a
    /// feature nobody is using should not make every load copy the document it was given.
    /// </remarks>
    [Fact]
    public void ASceneWithNoInstancesIsItself()
    {
        SceneDocument scene = Document(new SceneEntity { Name = "Cube" });
        var shelf = new Shelf();

        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);

        Assert.Same(scene, expanded.Document);
        Assert.Empty(expanded.Notes);
        Assert.Empty(expanded.Instances);
        Assert.Equal(0, shelf.Reads);
    }

    /// <summary>An instance becomes the prefab's entities, hung off the instance's own place.</summary>
    [Fact]
    public void AnInstanceBecomesThePrefabsEntities()
    {
        var shelf = new Shelf();

        AssetGuid lamp = shelf.Add(Document(
            new SceneEntity { Name = "Lamp", Components = [Transform(0, 0, 0)] },
            new SceneEntity { Name = "Bulb", Parent = 0 },
            new SceneEntity { Name = "Shade", Parent = 0 }));

        SceneDocument scene = WithPrefab(
            lamp,
            "lamp",
            new SceneEntity { Name = "Room" },
            new SceneEntity { Parent = 0, Prefab = "lamp", Components = [Transform(3, 0, 5)] });

        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);
        List<SceneEntity> entities = expanded.Document.Entities;

        Assert.Empty(expanded.Notes);
        Assert.Equal(4, entities.Count);

        // The room, the lamp in the room, and the lamp's own two pieces under it.
        Assert.Equal("Room", entities[0].Name);
        Assert.Equal("Lamp", entities[1].Name);
        Assert.Equal(0, entities[1].Parent);
        Assert.Equal(1, entities[2].Parent);
        Assert.Equal(1, entities[3].Parent);
        Assert.Equal("Bulb", entities[2].Name);
        Assert.Equal("Shade", entities[3].Name);

        // And the root is recorded as an instance, which is what the load marks.
        Assert.Equal(lamp, Assert.Contains(1, expanded.Instances));
    }

    /// <summary>What the instance says overrides the prefab, field by field.</summary>
    /// <remarks>
    /// <b>The field-by-field part is the point.</b> An instance that says where it is should not
    /// also have to say how big it is — a whole-component override would reset every field it did
    /// not mention, which is how a row of lamps ends up all the same size as the first one.
    /// </remarks>
    [Fact]
    public void AnInstanceOverridesFieldByField()
    {
        var shelf = new Shelf();

        AssetGuid lamp = shelf.Add(Document(new SceneEntity
        {
            Name = "Lamp",
            Components =
            [
                Transform(1, 2, 3),
                new SceneComponent { Name = "Spin", Fields = [new SceneField("Speed", [4])] },
            ],
        }));

        SceneDocument scene = WithPrefab(lamp, "lamp", new SceneEntity
        {
            Prefab = "lamp",
            Components =
            [
                new SceneComponent
                {
                    Name = "Transform",
                    Fields = [new SceneField("translation.x", [99])],
                },
            ],
        });

        SceneEntity root = PrefabExpansion.Expand(scene, shelf).Document.Entities[0];

        Assert.Equal(99, Value(root, "Transform", "translation.x"));
        Assert.Equal(2, Value(root, "Transform", "translation.y"));
        Assert.Equal(3, Value(root, "Transform", "translation.z"));

        // And a component the instance said nothing about is the prefab's, untouched.
        Assert.Equal(4, Value(root, "Spin", "Speed"));
    }

    /// <summary>A component the instance carries and the prefab does not is added.</summary>
    [Fact]
    public void AnInstanceCanAddAComponent()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Document(new SceneEntity { Components = [Transform(0, 0, 0)] }));

        SceneDocument scene = WithPrefab(lamp, "lamp", new SceneEntity
        {
            Prefab = "lamp",
            Components = [new SceneComponent { Name = "Spin", Fields = [new SceneField("Speed", [2])] }],
        });

        SceneEntity root = PrefabExpansion.Expand(scene, shelf).Document.Entities[0];

        Assert.Equal(2, Value(root, "Spin", "Speed"));
        Assert.Equal(0, Value(root, "Transform", "translation.x"));
    }

    /// <summary>The instance's name and what it is drawn with win where it says anything.</summary>
    [Fact]
    public void AnInstanceCanRenameAndRedrawItsRoot()
    {
        var shelf = new Shelf();

        SceneDocument prefab = Document(new SceneEntity { Name = "Lamp", Mesh = "bulb", Material = "glass" });
        prefab.Assets.Add(new SceneAsset { Name = "bulb", Kind = SceneAssetKind.Mesh, Path = "m/bulb.gltf#Mesh0" });
        prefab.Assets.Add(new SceneAsset { Name = "glass", Kind = SceneAssetKind.Material, Path = "m/bulb.gltf#Material0" });

        AssetGuid lamp = shelf.Add(prefab);

        SceneDocument scene = WithPrefab(lamp, "lamp", new SceneEntity { Name = "Standing lamp", Prefab = "lamp" });
        SceneEntity root = PrefabExpansion.Expand(scene, shelf).Document.Entities[0];

        Assert.Equal("Standing lamp", root.Name);
        Assert.Equal("bulb", root.Mesh);
        Assert.Equal("glass", root.Material);
    }

    /// <summary>Two instances of one prefab share its assets rather than each bringing a copy.</summary>
    /// <remarks>
    /// <b>Sharing is most of the point of an instance.</b> Twenty lamps naming one mesh should be
    /// one entry, one load and one handle; a key each would make the scene twenty times longer and
    /// the world twenty times heavier for no difference anybody could see.
    /// </remarks>
    [Fact]
    public void TwoInstancesShareOnePrefabsAssets()
    {
        var shelf = new Shelf();

        SceneDocument prefab = Document(new SceneEntity { Name = "Lamp", Mesh = "bulb" });
        prefab.Assets.Add(new SceneAsset { Name = "bulb", Kind = SceneAssetKind.Mesh, Path = "m/bulb.gltf#Mesh0" });

        AssetGuid lamp = shelf.Add(prefab);

        SceneDocument scene = WithPrefab(
            lamp,
            "lamp",
            new SceneEntity { Prefab = "lamp", Components = [Transform(0, 0, 0)] },
            new SceneEntity { Prefab = "lamp", Components = [Transform(5, 0, 0)] });

        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);

        Assert.Equal(2, expanded.Document.Entities.Count);
        Assert.Equal("bulb", expanded.Document.Entities[0].Mesh);
        Assert.Equal("bulb", expanded.Document.Entities[1].Mesh);
        Assert.Single(expanded.Document.Assets, asset => asset.Kind == SceneAssetKind.Mesh);
        Assert.Equal(2, expanded.Instances.Count);
    }

    /// <summary>A prefab key that clashes with the scene's own gets a name of its own.</summary>
    [Fact]
    public void ClashingAssetKeysAreKeptApart()
    {
        var shelf = new Shelf();

        SceneDocument prefab = Document(new SceneEntity { Mesh = "mesh0" });
        prefab.Assets.Add(new SceneAsset { Name = "mesh0", Kind = SceneAssetKind.Mesh, Path = "m/bulb.gltf#Mesh0" });

        AssetGuid lamp = shelf.Add(prefab);

        SceneDocument scene = WithPrefab(
            lamp,
            "lamp",
            new SceneEntity { Mesh = "mesh0" },
            new SceneEntity { Prefab = "lamp" });

        scene.Assets.Add(new SceneAsset
        {
            Name = "mesh0",
            Kind = SceneAssetKind.Mesh,
            Path = "m/crate.gltf#Mesh0",
        });

        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);

        Assert.Equal("mesh0", expanded.Document.Entities[0].Mesh);
        Assert.NotEqual("mesh0", expanded.Document.Entities[1].Mesh);
        Assert.Equal(2, expanded.Document.Assets.Count(asset => asset.Kind == SceneAssetKind.Mesh));
    }

    /// <summary>A prefab that instances another prefab is expanded one level down.</summary>
    /// <remarks>
    /// <b>Nesting is not a feature here, it is the absence of one.</b> A prefab is a scene, so a
    /// prefab containing an instance is a document containing an instance, and the same call
    /// handles it. Worth a test precisely because there is no code that does it.
    /// </remarks>
    [Fact]
    public void APrefabCanInstanceAnotherPrefab()
    {
        var shelf = new Shelf();

        AssetGuid bulb = shelf.Add(Document(new SceneEntity { Name = "Bulb" }));

        SceneDocument lamp = Document(
            new SceneEntity { Name = "Lamp" },
            new SceneEntity { Parent = 0, Prefab = "bulb" });

        lamp.Assets.Add(new SceneAsset
        {
            Name = "bulb",
            Kind = SceneAssetKind.Prefab,
            Path = "prefabs/bulb.prefab",
            Guid = bulb,
        });

        AssetGuid outer = shelf.Add(lamp);
        SceneDocument scene = WithPrefab(outer, "lamp", new SceneEntity { Prefab = "lamp" });

        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);
        List<SceneEntity> entities = expanded.Document.Entities;

        Assert.Empty(expanded.Notes);
        Assert.Equal(2, entities.Count);
        Assert.Equal("Lamp", entities[0].Name);
        Assert.Equal("Bulb", entities[1].Name);
        Assert.Equal(0, entities[1].Parent);

        // Only the outermost is marked. The bulb belongs to the lamp, not to this scene, and
        // marking it would invite a capture to write it as though the scene owned it.
        Assert.Single(expanded.Instances);
        Assert.Equal(outer, Assert.Contains(0, expanded.Instances));
    }

    /// <summary>An instance's root keeps the instance's own id.</summary>
    /// <remarks>
    /// <b>The id is what the world holds and what a capture writes back</b>, so a root that came
    /// out of the expansion without one was given a new one by every save, and a scene opened and
    /// saved with nothing changed was a different file.
    /// </remarks>
    [Fact]
    public void AnInstancesRootKeepsTheInstancesId()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Lamp());

        SceneExpansion expanded = PrefabExpansion.Expand(
            WithPrefab(lamp, "lamp", new SceneEntity { Id = 77, Prefab = "lamp" }),
            shelf);

        Assert.Equal(77ul, Named(expanded.Document, "Lamp")!.Id);

        // Its parts keep the prefab's ids, which are what an override names them by.
        Assert.Equal(Bulb, Named(expanded.Document, "Bulb")!.Id);
    }

    /// <summary>What the room's entities are called inside its own file.</summary>
    private const ulong RoomRoot = 2001;
    private const ulong RoomLamp = 2002;

    /// <summary>A room: a root with a lamp instanced under it, changed as the room says.</summary>
    private static SceneDocument Room(AssetGuid lamp, params SceneOverride[] changes) =>
        WithPrefab(
            lamp,
            "lamp",
            new SceneEntity { Id = RoomRoot, Name = "Room" },
            new SceneEntity { Id = RoomLamp, Parent = 0, Prefab = "lamp", Overrides = [.. changes] });

    /// <summary>A scene with one room in it, changed as the scene says.</summary>
    private static SceneDocument Rooms(AssetGuid room, params SceneOverride[] changes)
    {
        SceneDocument scene = Document(new SceneEntity { Prefab = "room", Overrides = [.. changes] });

        scene.Assets.Add(new SceneAsset
        {
            Name = "room",
            Kind = SceneAssetKind.Prefab,
            Path = "prefabs/room.prefab",
            Guid = room,
        });

        return scene;
    }

    /// <summary>What a prefab changed inside an instance it holds is kept wherever it is placed.</summary>
    /// <remarks>
    /// <b>Not only in the prefab's own file.</b> Read from the outermost instance alone, a room that
    /// turned its lamp's shade would have it turned when the room is opened by itself and straight
    /// again in every scene the room is placed in.
    /// </remarks>
    [Fact]
    public void APrefabsChangeInsideAnInstanceItHoldsIsKept()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Lamp());
        AssetGuid room = shelf.Add(
            Room(lamp, new SceneOverride { Id = Shade, Components = [Transform(9, 9, 9)] }));

        SceneExpansion expanded = PrefabExpansion.Expand(Rooms(room), shelf);

        Assert.Empty(expanded.Notes);
        Assert.Equal(9d, Value(Named(expanded.Document, "Shade")!, "Transform", "translation.x"));
        Assert.Equal(2d, Value(Named(expanded.Document, "Bulb")!, "Transform", "translation.y"));
    }

    /// <summary>
    /// A scene reaches into an instance inside a prefab: its root by the id the prefab gave the
    /// instance, its parts through it (<see cref="PrefabExpansion.Through"/>), over what the prefab said.
    /// </summary>
    [Fact]
    public void ASceneReachesIntoAnInstanceInsideAPrefab()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Lamp());
        AssetGuid room = shelf.Add(
            Room(lamp, new SceneOverride { Id = Shade, Components = [Transform(9, 9, 9)] }));

        SceneExpansion expanded = PrefabExpansion.Expand(
            Rooms(
                room,
                new SceneOverride { Id = RoomLamp, Components = [Transform(5, 0, 0)] },
                new SceneOverride { Id = PrefabExpansion.Through(RoomLamp, Shade), Components = [Transform(1, 1, 1)] }),
            shelf);

        Assert.Empty(expanded.Notes);

        SceneEntity held = Named(expanded.Document, "Lamp")!;
        Assert.Equal(RoomLamp, held.Id);
        Assert.Equal(5d, Value(held, "Transform", "translation.x"));
        Assert.Equal(1d, Value(Named(expanded.Document, "Shade")!, "Transform", "translation.x"));
    }

    /// <summary>
    /// One prefab placed twice inside another names its parts alike in each, and nothing is said of
    /// it: a change names a part through the instance holding it, and is made to that one alone; one
    /// naming the part by its own id names neither, and is dropped and noted.
    /// </summary>
    [Fact]
    public void AChangeNamesAPartOfOneOfTwoInstancesThroughIt()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Lamp());
        AssetGuid room = shelf.Add(WithPrefab(
            lamp,
            "lamp",
            new SceneEntity { Id = RoomRoot, Name = "Room" },
            new SceneEntity { Id = RoomLamp, Parent = 0, Prefab = "lamp" },
            new SceneEntity { Id = RoomLamp + 1, Parent = 0, Prefab = "lamp" }));

        Assert.Empty(PrefabExpansion.Expand(Rooms(room), shelf).Notes);

        SceneExpansion changed = PrefabExpansion.Expand(
            Rooms(room, new SceneOverride { Id = PrefabExpansion.Through(RoomLamp + 1, Shade), Components = [Transform(9, 9, 9)] }),
            shelf);
        Assert.Empty(changed.Notes);
        double[] Shades(SceneExpansion expansion) =>
            [.. expansion.Document.Entities.Where(entity => entity.Name == "Shade").Select(shade => Value(shade, "Transform", "translation.x"))];
        Assert.Equal([0d, 9d], Shades(changed));

        SceneExpansion bare = PrefabExpansion.Expand(
            Rooms(room, new SceneOverride { Id = Shade, Components = [Transform(9, 9, 9)] }),
            shelf);
        Assert.Contains($"changed entity {Shade} of an instance and the prefab no longer has it", Assert.Single(bare.Notes), StringComparison.Ordinal);
        Assert.Equal([0d, 0d], Shades(bare));
    }

    /// <summary>
    /// A UI document a prefab's own file placed — a card in a menu — is marked as a template of it,
    /// by its path or by the class its file names; one the scene placed is the scene's instance, as
    /// any is, and a prefab that is no document is no template.
    /// </summary>
    [Fact]
    public void ADocumentPlacedInAPrefabsFileIsATemplate()
    {
        var shelf = new Shelf();
        AssetGuid card = shelf.Add(Lamp());
        SceneDocument tagged = Lamp();
        tagged.UiClass = "Tag";
        AssetGuid tag = shelf.Add(tagged);
        AssetGuid lamp = shelf.Add(Lamp());
        SceneDocument menu = Document(
            new SceneEntity { Id = 1, Name = "Menu" },
            new SceneEntity { Id = 2, Name = "Left", Parent = 0, Prefab = "card" },
            new SceneEntity { Id = 3, Name = "Right", Parent = 0, Prefab = "card" },
            new SceneEntity { Id = 4, Name = "New", Parent = 0, Prefab = "tag" },
            new SceneEntity { Id = 5, Name = "Light", Parent = 0, Prefab = "lamp" });
        menu.Assets.Add(new SceneAsset { Name = "card", Kind = SceneAssetKind.Prefab, Path = "ui/card.ui", Guid = card });
        menu.Assets.Add(new SceneAsset { Name = "tag", Kind = SceneAssetKind.Prefab, Guid = tag });
        menu.Assets.Add(new SceneAsset { Name = "lamp", Kind = SceneAssetKind.Prefab, Path = "prefabs/lamp.prefab", Guid = lamp });
        AssetGuid shown = shelf.Add(menu);
        SceneDocument scene = Document(new SceneEntity { Prefab = "menu" }, new SceneEntity { Name = "Alone", Prefab = "card" });
        scene.Assets.Add(new SceneAsset { Name = "menu", Kind = SceneAssetKind.Prefab, Path = "ui/menu.ui", Guid = shown });
        scene.Assets.Add(new SceneAsset { Name = "card", Kind = SceneAssetKind.Prefab, Path = "ui/card.ui", Guid = card });

        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);
        int At(string name) => expanded.Document.Entities.FindIndex(entity => entity.Name == name);

        Assert.Empty(expanded.Notes);
        Assert.Equal(
            new Dictionary<int, AssetGuid> { [At("Left")] = card, [At("Right")] = card, [At("New")] = tag },
            expanded.Templates);
        Assert.Equal(
            new Dictionary<int, AssetGuid> { [At("Menu")] = shown, [At("Alone")] = card },
            expanded.Instances);
    }

    /// <summary>A prefab that contains itself is stopped, with a note naming the ring.</summary>
    [Fact]
    public void APrefabThatContainsItselfIsRefused()
    {
        var shelf = new Shelf();
        var lamp = new SceneDocument();

        AssetGuid id = shelf.Add(lamp);

        lamp.Entities.Add(new SceneEntity { Name = "Lamp" });
        lamp.Entities.Add(new SceneEntity { Parent = 0, Prefab = "self" });
        lamp.Assets.Add(new SceneAsset
        {
            Name = "self",
            Kind = SceneAssetKind.Prefab,
            Path = "prefabs/lamp.prefab",
            Guid = id,
        });

        SceneDocument scene = WithPrefab(id, "lamp", new SceneEntity { Prefab = "lamp" });
        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);

        Assert.Contains(expanded.Notes, note => note.Contains("contains itself", StringComparison.Ordinal));

        // The outer instance still built; it is the one inside it that was left empty.
        Assert.Equal("Lamp", expanded.Document.Entities[0].Name);
        Assert.Equal(2, expanded.Document.Entities.Count);
    }

    /// <summary>
    /// A prefab that cannot be read leaves the instance in place, carrying its overrides, and still an
    /// instance of its prefab, what its file said of it kept for a save to write back.
    /// </summary>
    /// <remarks>
    /// <b>The shape of the scene does not also collapse.</b> Anything the scene parented to the
    /// instance stays where it was put; the note says what is missing.
    /// </remarks>
    [Fact]
    public void AMissingPrefabLeavesAnEntityBehind()
    {
        var shelf = new Shelf();
        AssetGuid absent = new(Guid.NewGuid());

        SceneDocument scene = WithPrefab(
            absent,
            "lamp",
            new SceneEntity { Name = "Lamp", Prefab = "lamp", Components = [Transform(7, 0, 0)] },
            new SceneEntity { Name = "Handle", Parent = 0 });

        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);

        Assert.Contains(expanded.Notes, note => note.Contains("could not be built", StringComparison.Ordinal));
        Assert.Equal(2, expanded.Document.Entities.Count);
        Assert.Equal(7, Value(expanded.Document.Entities[0], "Transform", "translation.x"));
        Assert.Equal(0, expanded.Document.Entities[1].Parent);
        Assert.Equal(absent, Assert.Single(expanded.Instances, instance => instance.Key == 0).Value);
        Assert.Equal(absent, expanded.Unbuilt[0].Prefab);
    }

    /// <summary>A prefab with more than one root is refused rather than guessed at.</summary>
    [Fact]
    public void APrefabNeedsExactlyOneRoot()
    {
        var shelf = new Shelf();

        AssetGuid two = shelf.Add(Document(
            new SceneEntity { Name = "One" },
            new SceneEntity { Name = "Two" }));

        SceneDocument scene = WithPrefab(two, "lamp", new SceneEntity { Prefab = "lamp" });
        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);

        Assert.Contains(expanded.Notes, note => note.Contains("2 roots", StringComparison.Ordinal));
        Assert.Single(expanded.Document.Entities);
    }

    /// <summary>A key that is not a prefab is a note rather than a load of something else.</summary>
    [Fact]
    public void AReferenceToSomethingThatIsNotAPrefabIsRefused()
    {
        SceneDocument scene = Document(new SceneEntity { Prefab = "bulb" });
        scene.Assets.Add(new SceneAsset { Name = "bulb", Kind = SceneAssetKind.Mesh, Path = "m/bulb.gltf#Mesh0" });

        SceneExpansion expanded = PrefabExpansion.Expand(scene, new Shelf());

        Assert.Contains(expanded.Notes, note => note.Contains("is not a prefab", StringComparison.Ordinal));
        Assert.Single(expanded.Document.Entities);
    }

    /// <summary>A chain of prefabs deeper than the build follows is stopped.</summary>
    [Fact]
    public void AChainDeeperThanTheLimitIsStopped()
    {
        var shelf = new Shelf();
        AssetGuid inner = shelf.Add(Document(new SceneEntity { Name = "Bottom" }));

        // One more link than the build follows, each instancing the one below it.
        for (int depth = 0; depth < PrefabExpansion.MaximumDepth + 1; depth++)
        {
            SceneDocument link = Document(
                new SceneEntity { Name = $"Link{depth}" },
                new SceneEntity { Parent = 0, Prefab = "below" });

            link.Assets.Add(new SceneAsset
            {
                Name = "below",
                Kind = SceneAssetKind.Prefab,
                Path = $"prefabs/link{depth}.prefab",
                Guid = inner,
            });

            inner = shelf.Add(link);
        }

        SceneDocument scene = WithPrefab(inner, "top", new SceneEntity { Prefab = "top" });
        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);

        Assert.Contains(expanded.Notes, note => note.Contains("nested more than", StringComparison.Ordinal));
    }

    /// <summary>A child listed before its parent still comes out a child.</summary>
    /// <remarks>
    /// A capture writes entities in the order the world reported them and refers to parents by
    /// index either way, so the file has never promised that a parent comes first.
    /// </remarks>
    [Fact]
    public void AChildListedFirstIsStillAChild()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Document(new SceneEntity { Name = "Lamp" }));

        SceneDocument scene = WithPrefab(
            lamp,
            "lamp",
            new SceneEntity { Name = "Child", Parent = 1 },
            new SceneEntity { Prefab = "lamp" });

        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);

        Assert.Empty(expanded.Notes);
        Assert.Equal(1, expanded.Document.Entities[0].Parent);
        Assert.Null(expanded.Document.Entities[1].Parent);
    }

    /// <summary>One prefab used twenty times is read once.</summary>
    [Fact]
    public void APrefabIsReadOncePerSourceRatherThanPerInstance()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Document(new SceneEntity { Name = "Lamp" }));

        var scene = new SceneDocument();
        scene.Assets.Add(new SceneAsset
        {
            Name = "lamp",
            Kind = SceneAssetKind.Prefab,
            Path = "prefabs/lamp.prefab",
            Guid = lamp,
        });

        for (int i = 0; i < 20; i++)
        {
            scene.Entities.Add(new SceneEntity { Prefab = "lamp" });
        }

        SceneExpansion expanded = PrefabExpansion.Expand(scene, shelf);

        Assert.Equal(20, expanded.Document.Entities.Count);

        // The shelf is asked twenty times; a folder answers the first and caches the rest, which
        // is the behavior the folder's own test pins down.
        Assert.Equal(20, shelf.Reads);
    }

    // ---------------------------------------------------------------------------------------
    // Whose each entity is, and an instance added inside another
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// What a prefab's file holds is told as that prefab's — an instance it holds, and what it adds
    /// inside one, included — and what that instance's own file holds as its; the scene's instance's
    /// root and what the scene added inside it are nobody's.
    /// </summary>
    [Fact]
    public void WhatEachPrefabSuppliedIsToldAsItsAndWhatTheSceneAddedIsNot()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Lamp());
        AssetGuid room = shelf.Add(Room(lamp, new SceneOverride { Id = 5001, Parent = Shade, Name = "Tassel" }));

        SceneExpansion expanded = PrefabExpansion.Expand(
            Rooms(room, new SceneOverride { Id = 6001, Parent = RoomRoot, Name = "Rug" }),
            shelf);

        Assert.Empty(expanded.Notes);
        AssetGuid?[] whose = [null, room, lamp, lamp, room, null];
        Assert.Equal(whose, new[] { "Room", "Lamp", "Bulb", "Shade", "Tassel", "Rug" }.Select(Whose));
        Assert.Equal([expanded.Document.Entities.FindIndex(entity => entity.Name == "Room")], expanded.Instances.Keys);

        AssetGuid? Whose(string name) =>
            expanded.Supplied.TryGetValue(expanded.Document.Entities.FindIndex(entity => entity.Name == name), out AssetGuid by)
                ? by
                : null;
    }

    /// <summary>
    /// An instance a scene added inside another is built where it hangs, an instance of its own
    /// the scene's, changed as it says against its own prefab's names — a lamp inside a lamp too,
    /// whose parts are named as the outer one's are, with nothing said twice.
    /// </summary>
    [Fact]
    public void AnInstanceAddedInsideAnotherIsBuiltWhereItHangs()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Lamp());

        SceneExpansion expanded = PrefabExpansion.Expand(
            WithPrefab(
                lamp,
                "lamp",
                new SceneEntity
                {
                    Id = 77,
                    Prefab = "lamp",
                    Overrides =
                    [
                        new SceneOverride
                        {
                            Id = 78,
                            Parent = Shade,
                            Name = "Spare",
                            Prefab = "lamp",
                            Overrides = [new SceneOverride { Id = Bulb, Name = "Spare bulb" }],
                        },
                    ],
                }),
            shelf);

        Assert.Empty(expanded.Notes);
        List<SceneEntity> entities = expanded.Document.Entities;
        int outer = entities.FindIndex(entity => entity.Id == 77);
        int spare = entities.FindIndex(entity => entity.Name == "Spare");

        Assert.Equal(78ul, entities[spare].Id);
        Assert.Equal(entities.FindIndex(entity => entity.Name == "Shade" && entity.Parent == outer), entities[spare].Parent);
        Assert.Equal(spare, Named(expanded.Document, "Spare bulb")!.Parent);
        Assert.Equal(outer, Assert.Single(entities, entity => entity.Name == "Bulb").Parent);
        Assert.Equal([outer, spare], expanded.Instances.Keys.Order());
        Assert.Equal(4, expanded.Supplied.Count);
        Assert.All(expanded.Supplied.Values, by => Assert.Equal(lamp, by));
        Assert.DoesNotContain(spare, expanded.Supplied.Keys);
    }

    /// <summary>
    /// A prefab that adds itself inside an instance it holds contains itself, and is stopped as one
    /// that does — though an instance added inside another is built apart from the one it is in.
    /// </summary>
    [Fact]
    public void APrefabAddingItselfInsideAnInstanceItHoldsIsRefused()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Lamp());
        SceneDocument document = Room(lamp, new SceneOverride { Id = 5002, Parent = Shade, Prefab = "room" });
        AssetGuid room = shelf.Add(document);
        document.Assets.Add(new SceneAsset { Name = "room", Kind = SceneAssetKind.Prefab, Path = "prefabs/room.prefab", Guid = room });

        SceneExpansion expanded = PrefabExpansion.Expand(Rooms(room), shelf);

        Assert.Contains(expanded.Notes, note => note.Contains("contains itself", StringComparison.Ordinal));
        Assert.Contains(expanded.Document.Entities, entity => entity.Id == 5002);
    }

    /// <summary>
    /// An instance added inside another, hung from something that prefab no longer has, goes to
    /// that one's root with a note, as an entity added there does.
    /// </summary>
    [Fact]
    public void AnInstanceAddedWhereNothingIsGoesToTheRoot()
    {
        var shelf = new Shelf();
        AssetGuid lamp = shelf.Add(Lamp());

        SceneExpansion expanded = PrefabExpansion.Expand(
            WithPrefab(
                lamp,
                "lamp",
                new SceneEntity
                {
                    Id = 77,
                    Prefab = "lamp",
                    Overrides = [new SceneOverride { Id = 78, Parent = 9999, Name = "Spare", Prefab = "lamp" }],
                }),
            shelf);

        Assert.Contains("no longer has", Assert.Single(expanded.Notes), StringComparison.Ordinal);
        Assert.Equal(expanded.Document.Entities.FindIndex(entity => entity.Id == 77), Named(expanded.Document, "Spare")!.Parent);
    }
}
