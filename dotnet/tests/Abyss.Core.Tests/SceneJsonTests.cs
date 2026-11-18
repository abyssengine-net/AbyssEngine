using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// The file half of a scene, with no world anywhere near it.
/// </summary>
/// <remarks>
/// A document holds no entity, component or asset ids — only names — which is what lets it be
/// built, written, read and compared without an engine. These check the format itself: that it
/// round-trips, that it refuses what it cannot honestly read, and that the numbers in it come
/// back as the same numbers.
/// </remarks>
public sealed class SceneJsonTests
{
    private static SceneDocument Sample()
    {
        var document = new SceneDocument();

        document.Assets.Add(new SceneAsset
        {
            Name = "textures/checker.png",
            Kind = SceneAssetKind.Image,
            Path = "textures/checker.png",
        });

        document.Assets.Add(new SceneAsset { Name = "cube", Kind = SceneAssetKind.Mesh });

        document.Assets.Add(new SceneAsset
        {
            Name = "material0",
            Kind = SceneAssetKind.Material,
            Material = new SceneMaterial
            {
                Red = 0.85f,
                Green = 0.25f,
                Blue = 0.25f,
                Alpha = 0.5f,
                EmissiveRed = 0.1f,
                EmissiveGreen = 0.2f,
                EmissiveBlue = 0.3f,
                EmissiveAlpha = 1f,
                Metallic = 0.25f,
                Roughness = 0.75f,
                Reflectance = 0.2f,
                AlphaCutoff = 0.125f,
                Unlit = true,
                DoubleSided = true,
                FlipNormalMapY = true,
                Transparency = AlphaKind.Mask,
                Texture = "textures/checker.png",
                EmissiveTexture = "textures/checker.png",
                MetallicRoughnessTexture = "textures/checker.png",
                NormalMapTexture = "textures/checker.png",
                OcclusionTexture = "textures/checker.png",
            },
        });

        // A surface read out of a model, which carries a path and none of the numbers.
        document.Assets.Add(new SceneAsset
        {
            Name = "models/pyramid.gltf#Material0",
            Kind = SceneAssetKind.Material,
            Path = "models/pyramid.gltf#Material0",
        });

        document.Entities.Add(new SceneEntity
        {
            Name = "rig",
            Components =
            [
                new SceneComponent { Name = "GlobalTransform" },
                new SceneComponent
                {
                    Name = "Transform",
                    Fields = [new SceneField("translation.x", [1.5]), new SceneField("scale", [1, 2, 3])],
                },
            ],
        });

        document.Entities.Add(new SceneEntity
        {
            Parent = 0,
            Mesh = "cube",
            Material = "material0",
            Components =
            [
                new SceneComponent
                {
                    Name = "Spin",
                    Fields = [new SceneField("Speed", [0.85]), new SceneField("Phase", [0])],
                },
            ],
        });

        return document;
    }

    private static void AssertSame(SceneDocument expected, SceneDocument actual)
    {
        Assert.Equal(SceneDocument.WrittenAt(expected), actual.Version);
        Assert.Equal(expected.Assets.Count, actual.Assets.Count);

        for (int i = 0; i < expected.Assets.Count; i++)
        {
            Assert.Equal(expected.Assets[i].Name, actual.Assets[i].Name);
            Assert.Equal(expected.Assets[i].Kind, actual.Assets[i].Kind);
            Assert.Equal(expected.Assets[i].Path, actual.Assets[i].Path);
            Assert.Equal(expected.Assets[i].Material, actual.Assets[i].Material);
        }

        Assert.Equal(expected.Entities.Count, actual.Entities.Count);

        for (int i = 0; i < expected.Entities.Count; i++)
        {
            SceneEntity want = expected.Entities[i];
            SceneEntity got = actual.Entities[i];

            Assert.Equal(want.Name, got.Name);
            Assert.Equal(want.Parent, got.Parent);
            Assert.Equal(want.Mesh, got.Mesh);
            Assert.Equal(want.Material, got.Material);
            Assert.Equal(want.Components.Count, got.Components.Count);

            for (int c = 0; c < want.Components.Count; c++)
            {
                Assert.Equal(want.Components[c].Name, got.Components[c].Name);
                Assert.Equal(
                    want.Components[c].Fields.Select(field => (field.Name, string.Join(',', field.Values))),
                    got.Components[c].Fields.Select(field => (field.Name, string.Join(',', field.Values))));
            }
        }
    }

    /// <summary>Everything a document can hold survives being written and read back.</summary>
    [Fact]
    public void ADocumentSurvivesTheRoundTrip()
    {
        SceneDocument document = Sample();

        AssertSame(document, SceneJson.Parse(SceneJson.ToJson(document)));
    }

    /// <summary>Writing the same document twice gives the same bytes.</summary>
    /// <remarks>
    /// A scene lives in a repository, so a file that changes without the scene changing is a file
    /// nobody can review. Nothing in the writer is ordered by a hash or a dictionary.
    /// </remarks>
    [Fact]
    public void TheSameSceneWritesTheSameFile()
    {
        Assert.Equal(SceneJson.ToJson(Sample()), SceneJson.ToJson(Sample()));
        Assert.DoesNotContain("\r", SceneJson.ToJson(Sample()), StringComparison.Ordinal);
    }

    /// <summary>
    /// A value that came out of a 32-bit field is written as a 32-bit number.
    /// </summary>
    /// <remarks>
    /// 0.85f decodes to the double 0.85000002384185791, which is exact and unreadable. Writing
    /// the float back parses to that same double, so nothing is lost and a person can read the
    /// file.
    /// </remarks>
    [Fact]
    public void AFloatIsWrittenAsShortlyAsItCanBeWithoutChanging()
    {
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Components =
            [
                new SceneComponent
                {
                    Name = "Spin",
                    Fields = [new SceneField("Speed", [0.85f]), new SceneField("Tiny", [0.1d])],
                },
            ],
        });

        string json = SceneJson.ToJson(document);

        Assert.Contains("\"Speed\": 0.85", json, StringComparison.Ordinal);
        Assert.Contains("\"Tiny\": 0.1", json, StringComparison.Ordinal);

        SceneComponent read = SceneJson.Parse(json).Entities[0].Components[0];
        Assert.Equal(0.85f, (float)read.Fields[0].Values[0]);
        Assert.Equal(0.1d, read.Fields[1].Values[0]);
    }

    /// <summary>JSON has no NaN, and a float field can hold one.</summary>
    [Fact]
    public void NotANumberCrossesByName()
    {
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Components =
            [
                new SceneComponent
                {
                    Name = "Odd",
                    Fields =
                    [
                        new SceneField("Broken", [double.NaN]),
                        new SceneField("Far", [double.PositiveInfinity, double.NegativeInfinity]),
                    ],
                },
            ],
        });

        SceneComponent read = SceneJson.Parse(SceneJson.ToJson(document)).Entities[0].Components[0];

        Assert.True(double.IsNaN(read.Fields[0].Values[0].Number));
        Assert.Equal(double.PositiveInfinity, read.Fields[1].Values[0]);
        Assert.Equal(double.NegativeInfinity, read.Fields[1].Values[1]);
    }

    /// <summary>
    /// An enum's value is written as Bevy's reflection writes it — a name, or an object with the
    /// name as its key — beside the numbers, and comes back as it went, fields in their order.
    /// </summary>
    [Fact]
    public void AnEnumsValueSurvivesTheText()
    {
        const string orange = "{\"Srgba\":{\"red\":1.0,\"green\":0.5,\"blue\":0.0,\"alpha\":1.0}}";
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Components =
            [
                new SceneComponent
                {
                    Name = "PointLight",
                    Fields = [new SceneField("intensity", [1000]), new SceneField("color", [], orange)],
                },
                new SceneComponent { Name = "Tonemapping", Fields = [new SceneField(string.Empty, [], "\"AcesFitted\"")] },
            ],
        });

        string json = SceneJson.ToJson(document);
        List<SceneComponent> read = SceneJson.Parse(json).Entities[0].Components;

        Assert.Contains("\"\": \"AcesFitted\"", json);
        Assert.Equal(1000, read[0].Fields[0].Values[0]);
        Assert.Null(read[0].Fields[0].Choice);
        Assert.Equal("\"AcesFitted\"", Assert.Single(read[1].Fields).Choice);

        using var went = System.Text.Json.JsonDocument.Parse(orange);
        using var came = System.Text.Json.JsonDocument.Parse(read[0].Fields[1].Choice!);
        Assert.True(System.Text.Json.JsonElement.DeepEquals(went.RootElement, came.RootElement));
        Assert.Equal(
            ["red", "green", "blue", "alpha"],
            came.RootElement.GetProperty("Srgba").EnumerateObject().Select(field => field.Name));

        // And what is read writes the same file again.
        Assert.Equal(json, SceneJson.ToJson(SceneJson.Parse(json)));
    }

    // ---------------------------------------------------------------------------------------
    // Names, and what points at them
    // ---------------------------------------------------------------------------------------

    /// <summary>A name and the overrides that use it survive being written down.</summary>
    /// <remarks>
    /// <b>Through the text, which is the only version that matters.</b> An override that only
    /// works in memory is a feature of one process rather than of a format, and the thing a scene
    /// file exists to survive is being closed.
    /// </remarks>
    [Fact]
    public void NamesAndOverridesSurviveTheText()
    {
        var document = new SceneDocument();

        document.Assets.Add(new SceneAsset
        {
            Name = "lamp",
            Kind = SceneAssetKind.Prefab,
            Path = "prefabs/lamp.prefab",
        });

        document.Entities.Add(new SceneEntity
        {
            Id = 281474976710655,
            Name = "Left",
            Prefab = "lamp",
            Overrides =
            [
                new SceneOverride
                {
                    Id = 1002,
                    Components =
                    [
                        new SceneComponent
                        {
                            Name = "Transform",
                            Fields = [new SceneField("translation.x", [4])],
                        },
                    ],
                },
                new SceneOverride { Id = 5001, Parent = 1002, Name = "Tassel" },
            ],
        });

        SceneDocument read = SceneJson.Parse(SceneJson.ToJson(document));
        SceneEntity entity = Assert.Single(read.Entities);

        // The largest name the format mints, which is the one a reader that used doubles would
        // round.
        Assert.Equal(281474976710655ul, entity.Id);
        Assert.Equal(2, entity.Overrides.Count);

        Assert.Equal(1002ul, entity.Overrides[0].Id);
        Assert.Null(entity.Overrides[0].Parent);
        Assert.Equal(4d, entity.Overrides[0].Components[0].Fields[0].Values[0]);

        Assert.Equal(5001ul, entity.Overrides[1].Id);
        Assert.Equal(1002ul, entity.Overrides[1].Parent);
        Assert.Equal("Tassel", entity.Overrides[1].Name);
    }

    /// <summary>Overrides are not written for an entity that is not an instance.</summary>
    /// <remarks>
    /// They would mean nothing, and a file that says something the reader ignores is a file that
    /// will eventually be read by something that does not ignore it.
    /// </remarks>
    [Fact]
    public void OverridesOnSomethingThatIsNotAnInstanceAreNotWritten()
    {
        var document = new SceneDocument();

        document.Entities.Add(new SceneEntity
        {
            Id = 7,
            Name = "Cube",
            Overrides = [new SceneOverride { Id = 8, Name = "Nothing" }],
        });

        Assert.DoesNotContain("overrides", SceneJson.ToJson(document), StringComparison.Ordinal);
    }

    /// <summary>An override with no name says so rather than being applied to something.</summary>
    [Fact]
    public void AnOverrideWithNoIdIsRefused()
    {
        SceneFormatException refused = Assert.Throws<SceneFormatException>(() => SceneJson.Parse(
            """
            { "abyssScene": 6, "assets": [ { "name": "lamp", "kind": "prefab", "path": "p" } ],
              "entities": [ { "prefab": "lamp", "overrides": [ { "name": "Tassel" } ] } ] }
            """));

        Assert.Contains("id", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// An instance added inside another is written with what it is an instance of and what it
    /// changed inside, at version 10, and read back as it was; a file with only an entity added
    /// inside is still written at 9.
    /// </summary>
    [Fact]
    public void AnInstanceAddedInsideAnotherIsWrittenAtVersionTenAndReadBack()
    {
        var document = new SceneDocument();
        document.Assets.Add(new SceneAsset { Name = "lamp", Kind = SceneAssetKind.Prefab, Path = "prefabs/lamp.prefab" });
        document.Entities.Add(new SceneEntity
        {
            Id = 7,
            Prefab = "lamp",
            Overrides =
            [
                new SceneOverride
                {
                    Id = 8,
                    Parent = 1003,
                    Name = "Spare",
                    Prefab = "lamp",
                    Overrides = [new SceneOverride { Id = 1002, Name = "Spare bulb" }],
                },
            ],
        });

        string json = SceneJson.ToJson(document);
        SceneOverride added = Assert.Single(SceneJson.Parse(json).Entities[0].Overrides);

        Assert.Contains("\"abyssScene\": 10", json, StringComparison.Ordinal);
        Assert.Equal((8UL, (ulong?)1003UL, "Spare", "lamp"), (added.Id, added.Parent, added.Name, added.Prefab));
        SceneOverride inside = Assert.Single(added.Overrides);
        Assert.Equal((1002UL, (ulong?)null, "Spare bulb"), (inside.Id, inside.Parent, inside.Name));
        Assert.Equal(json, SceneJson.ToJson(SceneJson.Parse(json)));

        document.Entities[0].Overrides[0] = new SceneOverride { Id = 8, Parent = 1003, Name = "Tassel" };
        Assert.Contains("\"abyssScene\": 9", SceneJson.ToJson(document), StringComparison.Ordinal);
    }

    /// <summary>
    /// A file naming a part through the instance holding it is written at 11, and so again once read;
    /// one that does not, at what it holds otherwise.
    /// </summary>
    [Fact]
    public void AFileNamingAPartThroughItsInstanceIsWrittenAtVersionElevenAndReadBack()
    {
        var document = new SceneDocument { NamesThrough = true };
        document.Assets.Add(new SceneAsset { Name = "street", Kind = SceneAssetKind.Prefab, Path = "prefabs/street.prefab" });
        document.Entities.Add(new SceneEntity { Id = 7, Prefab = "street", Overrides = [new SceneOverride { Id = PrefabExpansion.Through(63, 42) }] });

        string json = SceneJson.ToJson(document);
        Assert.Contains("\"abyssScene\": 11", json, StringComparison.Ordinal);
        Assert.Equal(json, SceneJson.ToJson(SceneJson.Parse(json)));
        Assert.True(SceneJson.Parse(json).NamesThrough);

        document.NamesThrough = false;
        Assert.Contains("\"abyssScene\": 9", SceneJson.ToJson(document), StringComparison.Ordinal);
    }

    /// <summary>
    /// What an instance took off of its prefab's top, and a part of one of an instance it added, is
    /// written at 12 and read back; with nothing taken off, at what the file holds otherwise.
    /// </summary>
    [Fact]
    public void WhatWasTakenOffIsWrittenAtVersionTwelveAndReadBack()
    {
        var document = new SceneDocument();
        document.Assets.Add(new SceneAsset { Name = "lamp", Kind = SceneAssetKind.Prefab, Path = "prefabs/lamp.prefab" });
        document.Entities.Add(new SceneEntity
        {
            Id = 7,
            Prefab = "lamp",
            Removed = ["Follower"],
            Overrides =
            [
                new SceneOverride { Id = 2, Removed = ["Mesh3d"] },
                new SceneOverride { Id = 8, Parent = 1, Prefab = "lamp", Removed = ["MeshMaterial3d"] },
            ],
        });

        string json = SceneJson.ToJson(document);
        Assert.Contains("\"abyssScene\": 12", json, StringComparison.Ordinal);
        SceneEntity read = Assert.Single(SceneJson.Parse(json).Entities);
        Assert.Equal(["Follower"], read.Removed);
        Assert.Equal(["Mesh3d"], read.Overrides[0].Removed);
        Assert.Equal(["MeshMaterial3d"], read.Overrides[1].Removed);
        Assert.Equal(json, SceneJson.ToJson(SceneJson.Parse(json)));

        // Said only inside an instance added inside another: 12 still.
        document.Entities[0] = new SceneEntity
        {
            Id = 7,
            Prefab = "lamp",
            Overrides = [new SceneOverride { Id = 8, Parent = 1, Prefab = "lamp", Overrides = [new SceneOverride { Id = 2, Removed = ["Mesh3d"] }] }],
        };
        Assert.Contains("\"abyssScene\": 12", SceneJson.ToJson(document), StringComparison.Ordinal);

        document.Entities[0] = new SceneEntity { Id = 7, Prefab = "lamp", Overrides = [new SceneOverride { Id = 2 }] };
        Assert.Contains("\"abyssScene\": 9", SceneJson.ToJson(document), StringComparison.Ordinal);
        Assert.DoesNotContain("removed", SceneJson.ToJson(document), StringComparison.Ordinal);

        // On an entity that is no instance, neither what it took off nor overrides are written, so
        // they ask for no version: the file is the 9 it holds.
        document.Entities[0] = new SceneEntity
        {
            Id = 7,
            Removed = ["Follower"],
            Overrides = [new SceneOverride { Id = 8, Parent = 1, Prefab = "lamp", Removed = ["Mesh3d"] }],
        };
        string plain = SceneJson.ToJson(document);
        Assert.Contains("\"abyssScene\": 9", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("removed", plain, StringComparison.Ordinal);
        Assert.Equal(9, SceneDocument.WrittenAt(document));
    }

    /// <summary>
    /// A file from before version 13, holding a UI element's corner and a text's generic font family
    /// as Bevy 0.19 held them, is read as Bevy 0.20 holds them — a corner's one length as its radius
    /// across and Auto down, round as it was, and the family as its font's Generic — in an entity's
    /// components and an instance's overrides alike, and is written at 13; what holds neither is
    /// written at what it held before, and what is no corner or no family is read as it is.
    /// </summary>
    [Fact]
    public void ACornerAndAFontFamilyOfBevyNineteenAreReadAsBevyTwentyHoldsThem()
    {
        SceneDocument read = SceneJson.Parse("""
            {
              "abyssScene": 9,
              "assets": [ { "name": "card", "kind": "prefab", "path": "ui/card.ui" } ],
              "entities": [
                { "id": 1, "name": "Panel", "components": {
                  "Node": { "width": { "Px": 40.0 }, "border_radius.top_left": { "Px": 10.0 }, "border_radius.bottom_right": { "Percent": 50.0 } },
                  "TextFont": { "font": "SansSerif" },
                  "Marker": { "border_radius.top_left": { "Px": 3.0 } } } },
                { "id": 2, "name": "Card", "prefab": "card", "overrides": [
                  { "id": 3, "components": { "Node": { "border_radius.top_right": "Auto" }, "TextFont": { "font": "Monospace" } } },
                  { "id": 4, "components": { "TextFont": { "font": "Fancy" } } } ] }
              ]
            }
            """);

        SceneComponent node = read.Entities[0].Components.Single(component => component.Name == "Node");
        Assert.Equal(
            [("width", "{ \"Px\": 40.0 }"), ("border_radius.top_left.x", "{ \"Px\": 10.0 }"), ("border_radius.top_left.y", "\"Auto\""), ("border_radius.bottom_right.x", "{ \"Percent\": 50.0 }"), ("border_radius.bottom_right.y", "\"Auto\"")],
            node.Fields.Select(field => (field.Name, field.Choice)));
        Assert.Equal("{\"Generic\":\"SansSerif\"}", read.Entities[0].Components.Single(component => component.Name == "TextFont").Fields.Single().Choice);
        Assert.Equal("border_radius.top_left", read.Entities[0].Components.Single(component => component.Name == "Marker").Fields.Single().Name);
        SceneOverride over = read.Entities[1].Overrides[0];
        Assert.Equal(
            [("border_radius.top_right.x", "\"Auto\""), ("border_radius.top_right.y", "\"Auto\"")],
            over.Components.Single(component => component.Name == "Node").Fields.Select(field => (field.Name, field.Choice)));
        Assert.Equal("{\"Generic\":\"Monospace\"}", over.Components.Single(component => component.Name == "TextFont").Fields.Single().Choice);
        Assert.Equal("\"Fancy\"", read.Entities[1].Overrides[1].Components.Single().Fields.Single().Choice);

        string json = SceneJson.ToJson(read);
        Assert.Contains("\"abyssScene\": 13", json, StringComparison.Ordinal);
        Assert.Equal(json, SceneJson.ToJson(SceneJson.Parse(json)));

        // An override's alone says 13, and a document holding neither is written as before.
        read.Entities.RemoveAt(0);
        Assert.Contains("\"abyssScene\": 13", SceneJson.ToJson(read), StringComparison.Ordinal);
        read.Entities[0].Overrides.RemoveAt(0);
        Assert.Contains("\"abyssScene\": 9", SceneJson.ToJson(read), StringComparison.Ordinal);
    }

    /// <summary>A part named through an instance is forty-eight bits and not zero, and is what files written so far say it is.</summary>
    [Fact]
    public void APartNamedThroughAnInstanceIsWhatFilesSayItIs()
    {
        Assert.Equal(195629230235288ul, PrefabExpansion.Through(63, 42));
        Assert.NotEqual(PrefabExpansion.Through(63, 42), PrefabExpansion.Through(42, 63));
        Assert.NotEqual(PrefabExpansion.Through(62, 42), PrefabExpansion.Through(63, 42));
        for (ulong instance = 1; instance < 200; instance++)
        {
            ulong named = PrefabExpansion.Through(instance, 1UL << 47);
            Assert.InRange(named, 1ul, (1ul << 48) - 1);
        }
    }

    /// <summary>A change to what a prefab has, which hangs from nothing, is no instance of its own, and is refused as one.</summary>
    [Fact]
    public void AnOverrideNamingAPrefabAndNothingItHangsFromIsRefused()
    {
        SceneFormatException refused = Assert.Throws<SceneFormatException>(() => SceneJson.Parse(
            """
            { "abyssScene": 10, "assets": [ { "name": "lamp", "kind": "prefab", "path": "p" } ],
              "entities": [ { "prefab": "lamp", "overrides": [ { "id": 5, "prefab": "lamp" } ] } ] }
            """));

        Assert.Contains("hangs from", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A name that is not a whole number is refused rather than rounded.
    /// </summary>
    /// <remarks>
    /// <b>Rounding would point the override at a different entity rather than at none.</b> A name
    /// is a name: there is no nearest one.
    /// </remarks>
    [Fact]
    public void ANameThatIsNotWholeIsRefused()
    {
        SceneFormatException refused = Assert.Throws<SceneFormatException>(() => SceneJson.Parse(
            """{ "abyssScene": 6, "entities": [ { "id": 1.5, "components": {} } ] }"""));

        Assert.Contains("whole number", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>A file written before names existed reads as a file with none.</summary>
    /// <remarks>
    /// Every field of this is optional on the way in, so a document a test built by hand — or one
    /// an older tool wrote — is read rather than refused. What it cannot do is be overridden, and
    /// the capture says so in a note rather than guessing.
    /// </remarks>
    [Fact]
    public void AnEntityWithNoNameIsReadWithNone()
    {
        SceneDocument read = SceneJson.Parse(
            """{ "abyssScene": 6, "entities": [ { "name": "Cube", "components": {} } ] }""");

        Assert.Null(Assert.Single(read.Entities).Id);
    }

    /// <summary>A parent that is not in the file is refused rather than dangling.</summary>
    [Fact]
    public void AParentPastTheEndIsRefused()
    {
        Assert.Throws<SceneFormatException>(() => SceneJson.Parse(
            """{ "abyssScene": 6, "entities": [ { "parent": 7, "components": {} } ] }"""));
    }

    /// <summary>
    /// A parent chain that loops is refused, because it is a hang rather than a bad value.
    /// </summary>
    /// <remarks>
    /// Propagation walks from a root downwards and a circle has no root, so a file hand-edited
    /// into one would not be a wrong scene — it would be an editor that stopped responding.
    /// </remarks>
    [Fact]
    public void AParentChainThatLoopsIsRefused()
    {
        SceneFormatException refused = Assert.Throws<SceneFormatException>(() => SceneJson.Parse(
            """
            { "abyssScene": 6, "entities": [
                { "parent": 1, "components": {} },
                { "parent": 2, "components": {} },
                { "parent": 0, "components": {} } ] }
            """));

        Assert.Contains("ancestor", refused.Message, StringComparison.Ordinal);

        Assert.Throws<SceneFormatException>(() => SceneJson.Parse(
            """{ "abyssScene": 6, "entities": [ { "parent": 0, "components": {} } ] }"""));
    }

    /// <summary>A deep chain that does not loop is fine, however long.</summary>
    [Fact]
    public void ADeepChainIsAccepted()
    {
        var text = new System.Text.StringBuilder("""{ "abyssScene": 6, "entities": [""");
        for (int i = 0; i < 2000; i++)
        {
            text.Append(i == 0 ? "{ \"components\": {} }" : $", {{ \"parent\": {i - 1}, \"components\": {{}} }}");
        }

        text.Append("] }");

        Assert.Equal(2000, SceneJson.Parse(text.ToString()).Entities.Count);
    }

    /// <summary>A scene from a later build is refused rather than half-understood.</summary>
    [Fact]
    public void AFileFromALaterVersionIsRefused()
    {
        SceneFormatException refused = Assert.Throws<SceneFormatException>(
            () => SceneJson.Parse("""{ "abyssScene": 99, "entities": [] }"""));

        Assert.Contains("99", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>And one from before the oldest this build reads is refused too.</summary>
    [Fact]
    public void AFileFromBeforeTheOldestReadableIsRefused()
    {
        SceneFormatException refused = Assert.Throws<SceneFormatException>(
            () => SceneJson.Parse("""{ "abyssScene": 5, "entities": [] }"""));

        Assert.Contains("versions 6 to 13", refused.Message, StringComparison.Ordinal);
    }

    private static SceneComponent Moved(double x) =>
        new()
        {
            Name = "Transform",
            Fields = [new SceneField("translation.x", [x]), new SceneField("scale.x", [1])],
        };

    private static SceneComponent Shown(string visibility) =>
        new() { Name = "Visibility", Fields = [new SceneField(string.Empty, [], $"\"{visibility}\"")] };

    /// <summary>
    /// The transform and the visibility are written as the entity's own, beside its mesh, and the
    /// rest under <c>components</c>; they come back among the components, in name order.
    /// </summary>
    [Fact]
    public void TheTransformAndTheVisibilityAreTheEntitysOwn()
    {
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Name = "Lamp",
            Mesh = "cube",
            Components =
            [
                new SceneComponent { Name = "Spin", Fields = [new SceneField("Speed", [0.5])] },
                Moved(-0.9),
                Shown("Hidden"),
            ],
        });

        string json = SceneJson.ToJson(document);

        Assert.Equal(
            """
            {
              "abyssScene": 9,
              "assets": [],
              "entities": [
                {
                  "name": "Lamp",
                  "mesh": "cube",
                  "visibility": "Hidden",
                  "transform": {
                    "translation.x": -0.9,
                    "scale.x": 1
                  },
                  "components": {
                    "Spin": {
                      "Speed": 0.5
                    }
                  }
                }
              ]
            }
            """.ReplaceLineEndings("\n"),
            json);

        List<SceneComponent> read = SceneJson.Parse(json).Entities[0].Components;
        Assert.Equal(["Spin", "Transform", "Visibility"], read.Select(component => component.Name));
        Assert.Equal(-0.9, read[1].Fields[0].Values[0]);
        Assert.Equal("\"Hidden\"", Assert.Single(read[2].Fields).Choice);
    }

    /// <summary>An entity with nothing but a transform writes no <c>components</c> at all.</summary>
    [Fact]
    public void AnEntityWithOnlyATransformWritesNoComponents()
    {
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity { Name = "Empty", Components = [Moved(2)] });

        string json = SceneJson.ToJson(document);

        Assert.DoesNotContain("\"components\"", json, StringComparison.Ordinal);
        Assert.Equal("Transform", Assert.Single(SceneJson.Parse(json).Entities[0].Components).Name);
    }

    /// <summary>An instance's overrides lift theirs the same way.</summary>
    [Fact]
    public void AnOverridesTransformAndVisibilityAreItsOwnToo()
    {
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Prefab = "lamp",
            Overrides = [new SceneOverride { Id = 1002, Components = [Moved(5), Shown("Visible")] }],
        });

        string json = SceneJson.ToJson(document);
        SceneOverride over = Assert.Single(SceneJson.Parse(json).Entities[0].Overrides);

        Assert.Contains("\"visibility\": \"Visible\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"components\"", json, StringComparison.Ordinal);
        Assert.Equal(["Transform", "Visibility"], over.Components.Select(component => component.Name));
    }

    /// <summary>
    /// A version 6 file, with its transform, its visibility and a <c>GlobalTransform</c> among the
    /// components, reads as it always did, and is written again at the version this build writes.
    /// </summary>
    [Fact]
    public void AVersionSixFileIsReadAndWrittenAsTheCurrentVersion()
    {
        const string six = """
            {
              "abyssScene": 6,
              "entities": [
                {
                  "name": "Middle",
                  "components": {
                    "GlobalTransform": {},
                    "Transform": { "translation.x": 1 },
                    "Visibility": { "": "Inherited" }
                  }
                }
              ]
            }
            """;

        SceneDocument read = SceneJson.Parse(six);
        string again = SceneJson.ToJson(read);

        Assert.Equal(6, read.Version);
        Assert.Equal(
            ["GlobalTransform", "Transform", "Visibility"],
            read.Entities[0].Components.Select(component => component.Name));
        Assert.Contains("\"abyssScene\": 9", again, StringComparison.Ordinal);
        Assert.Contains("\"transform\": {", again, StringComparison.Ordinal);
        Assert.Contains("\"visibility\": \"Inherited\"", again, StringComparison.Ordinal);
        Assert.Contains("\"GlobalTransform\": {}", again, StringComparison.Ordinal);
    }

    private static string Repository([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", ".."));

    /// <summary>
    /// The scenes this repository ships are written at the version this build writes them at, and
    /// read.
    /// </summary>
    /// <remarks>
    /// The editor's pylon prefab was left at version 5 when the format went to 6, and nothing opened
    /// it after that; this is what would have said so.
    /// </remarks>
    [Theory]
    [InlineData("assets/prefabs/pylon.prefab", 3)]
    [InlineData("dotnet/samples/Abyss.Orbit/assets/scenes/orbit.scene", 13)]
    [InlineData("dotnet/samples/Abyss.Orbit/assets/scenes/fox.scene", 5)]
    [InlineData("dotnet/samples/Abyss.Orbit/assets/scenes/swarm-test.scene", 2)]
    [InlineData("dotnet/samples/Abyss.Orbit/assets/scenes/physicsTest2d.scene", 15)]
    [InlineData("dotnet/samples/Abyss.Orbit/assets/scenes/physicsTest3d.scene", 12)]
    public void TheScenesThisRepositoryShipsAreCurrent(string path, int entities)
    {
        string json = File.ReadAllText(Path.Combine(Repository(), path));
        SceneDocument document = SceneJson.Parse(json);

        Assert.Equal(SceneDocument.WrittenAt(document), document.Version);
        Assert.Equal(entities, document.Entities.Count);
        Assert.All(document.Entities, entity => Assert.Contains(entity.Components, component => component.Name == "Transform"));
        // As the editor would write them, but for the newline a file ends with, which it does not.
        Assert.Equal(json.ReplaceLineEndings("\n").TrimEnd('\n'), SceneJson.ToJson(document));
    }

    /// <summary>A file that says a transform twice is refused, since there is no telling which it means.</summary>
    [Fact]
    public void ATransformSaidTwiceIsRefused()
    {
        SceneFormatException refused = Assert.Throws<SceneFormatException>(() => SceneJson.Parse("""
            {
              "abyssScene": 8,
              "entities": [
                {
                  "transform": { "translation.x": 1 },
                  "components": { "Transform": { "translation.x": 2 } }
                }
              ]
            }
            """));

        Assert.Contains("Transform twice", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>Something that is not a scene at all says so.</summary>
    [Fact]
    public void SomethingThatIsNotASceneIsRefused()
    {
        Assert.Throws<SceneFormatException>(() => SceneJson.Parse("""{ "hello": 1 }"""));
        Assert.Throws<SceneFormatException>(() => SceneJson.Parse("not json at all"));
        Assert.Throws<SceneFormatException>(() => SceneJson.Parse("[]"));
    }

    /// <summary>An image with no path names nothing, which is not an image.</summary>
    [Fact]
    public void AnImageWithNoPathIsRefused()
    {
        Assert.Throws<SceneFormatException>(() => SceneJson.Parse(
            """{ "abyssScene": 6, "assets": [ { "name": "a", "kind": "image" } ] }"""));
    }

    /// <summary>An asset of a kind this build does not know is refused by name.</summary>
    [Fact]
    public void AnUnknownAssetKindIsRefused()
    {
        SceneFormatException refused = Assert.Throws<SceneFormatException>(() => SceneJson.Parse(
            """{ "abyssScene": 6, "assets": [ { "name": "a", "kind": "sound" } ] }"""));

        Assert.Contains("sound", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>A material's defaults are Bevy's, not zero, for a file that leaves them out.</summary>
    /// <remarks>
    /// A zeroed material is black and fully transparent, which is a thing somebody would spend an
    /// afternoon on.
    /// </remarks>
    [Fact]
    public void AMaterialWithNothingSaidAboutItIsWhiteRatherThanBlack()
    {
        SceneDocument document = SceneJson.Parse(
            """{ "abyssScene": 6, "assets": [ { "name": "plain", "kind": "material" } ] }""");

        SceneMaterial material = document.Assets[0].Material!;

        Assert.Equal(1f, material.Red);
        Assert.Equal(1f, material.Alpha);
        Assert.Equal(0.5f, material.Roughness);
        Assert.False(material.Unlit);
        Assert.Null(material.Texture);
    }

    /// <summary>A transparency rule crosses as a name, not as the engine's number.</summary>
    /// <remarks>
    /// The format's own rule, applied to an enum: a discriminant is a number that means something
    /// only in the build that wrote it, and a file that said <c>5</c> would silently become a
    /// different rule the day somebody inserted one.
    /// </remarks>
    [Fact]
    public void ATransparencyRuleIsWrittenByName()
    {
        var document = new SceneDocument();
        document.Assets.Add(new SceneAsset
        {
            Name = "glass",
            Kind = SceneAssetKind.Material,
            Material = new SceneMaterial { Transparency = AlphaKind.Premultiplied },
        });

        string json = SceneJson.ToJson(document);

        Assert.Contains("\"alphaMode\": \"premultiplied\"", json, StringComparison.Ordinal);
        Assert.Equal(
            AlphaKind.Premultiplied,
            SceneJson.Parse(json).Assets[0].Material!.Transparency);
    }

    /// <summary>A rule this build does not know is refused rather than drawn as something else.</summary>
    [Fact]
    public void ATransparencyRuleThisBuildDoesNotKnowIsRefused()
    {
        SceneFormatException refused = Assert.Throws<SceneFormatException>(() => SceneJson.Parse(
            """
            { "abyssScene": 6, "assets": [
                { "name": "odd", "kind": "material", "alphaMode": "dither" } ] }
            """));

        Assert.Contains("dither", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>A plain material writes the three properties somebody chose and nothing else.</summary>
    /// <remarks>
    /// A material has sixteen properties and a scene has hundreds of materials. Writing all of
    /// them would bury the two or three that were actually decided, and a file nobody can read in
    /// a review is a file nobody reviews.
    /// </remarks>
    [Fact]
    public void AMaterialWritesOnlyWhatDiffersFromTheDefault()
    {
        var document = new SceneDocument();
        document.Assets.Add(new SceneAsset
        {
            Name = "plain",
            Kind = SceneAssetKind.Material,
            Material = new SceneMaterial { Red = 0.5f },
        });

        string json = SceneJson.ToJson(document);

        Assert.Contains("\"color\"", json, StringComparison.Ordinal);
        Assert.Contains("\"metallic\"", json, StringComparison.Ordinal);
        Assert.Contains("\"roughness\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"emissive\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"reflectance\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"unlit\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"doubleSided\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"alphaMode\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"alphaCutoff\"", json, StringComparison.Ordinal);
    }

    /// <summary>A material read out of a model is a path and nothing else.</summary>
    [Fact]
    public void AMaterialWithAPathCarriesNoNumbers()
    {
        SceneAsset read = SceneJson.Parse(
            """
            { "abyssScene": 6, "assets": [
                { "name": "stone", "kind": "material", "path": "models/x.gltf#Material0" } ] }
            """).Assets[0];

        Assert.Equal("models/x.gltf#Material0", read.Path);
        Assert.Null(read.Material);
    }
}
