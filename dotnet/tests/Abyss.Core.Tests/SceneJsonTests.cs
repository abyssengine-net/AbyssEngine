using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// The file half of a scene, with no world anywhere near it.
/// </summary>
/// <remarks>
/// A document holds no entity, component or asset ids - only names - which is what lets it be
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
                TilingX = 4f,
                TilingY = 2f,
                OffsetX = 0.5f,
                OffsetY = 0.25f,
                Unlit = true,
                DoubleSided = true,
                FlipNormalMapY = true,
                Transparency = AlphaKind.Mask,
                Texture = "textures/checker.png",
                EmissiveTexture = "textures/checker.png",
                MetallicRoughnessTexture = "textures/checker.png",
                NormalMapTexture = "textures/checker.png",
                OcclusionTexture = "textures/checker.png",
                Uv1Textures = StandardTextures.Normal | StandardTextures.Occlusion,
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
        Assert.Equal(SceneDocument.CurrentVersion, actual.Version);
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

    /// <summary>
    /// A component of one field with no name, as Bevy's Text and the engine's UiClasses are, is written as that
    /// field's value - <c>"Text": "Play"</c> - and read back as the field, as is an instance's override of one. A value
    /// written as an object, a color or an entity, keeps its field, as a reader tells a component's fields from its value
    /// by whether it is an object; a named field is written as before.
    /// </summary>
    [Fact]
    public void AComponentOfOneUnnamedFieldIsWrittenAsItsValue()
    {
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Components =
            [
                new SceneComponent { Name = "Text", Fields = [new SceneField("0", [], "\"Play\"")] },
                new SceneComponent { Name = "UiClasses", Fields = [new SceneField("0", [], "\"button primary\"")] },
                new SceneComponent { Name = "SliderValue", Fields = [new SceneField("0", [0.5])] },
                new SceneComponent { Name = "BackgroundColor", Fields = [new SceneField("0", [], """{"Srgba":{"red":1.0,"green":0.5,"blue":0.0,"alpha":1.0}}""")] },
                new SceneComponent { Name = "Owner", Fields = [SceneField.Naming("0", 0)] },
                new SceneComponent { Name = "Spin", Fields = [new SceneField("Speed", [2])] },
            ],
        });

        string json = SceneJson.ToJson(document);
        using (var written = System.Text.Json.JsonDocument.Parse(json))
        {
            System.Text.Json.JsonElement components = written.RootElement.GetProperty("entities")[0].GetProperty("components");
            Assert.Equal(
                ("Play", "button primary", 0.5),
                (components.GetProperty("Text").GetString(), components.GetProperty("UiClasses").GetString(), components.GetProperty("SliderValue").GetDouble()));
            Assert.True(components.GetProperty("BackgroundColor").TryGetProperty("0", out _));
            Assert.True(components.GetProperty("Owner").TryGetProperty("0", out _));
            Assert.Equal(2, components.GetProperty("Spin").GetProperty("Speed").GetInt32());
            Assert.Equal(1, written.RootElement.GetProperty("abyssScene").GetInt32());
        }

        SceneDocument read = SceneJson.Parse(json);
        Assert.Equal(json, SceneJson.ToJson(read));
        SceneField text = read.Entities[0].Components.Single(component => component.Name == "Text").Fields.Single();
        Assert.Equal(("0", "\"Play\""), (text.Name, text.Choice));
        Assert.Equal(0.5, (double)read.Entities[0].Components.Single(component => component.Name == "SliderValue").Fields.Single().Values[0]);

        document.Entities.Add(new SceneEntity
        {
            Id = 9,
            Prefab = "card",
            Overrides = [new SceneOverride { Id = 22, Components = [new SceneComponent { Name = "Text", Fields = [new SceneField("0", [], "\"Shield\"")] }] }],
        });
        Assert.Contains("\"Text\": \"Shield\"", SceneJson.ToJson(document), StringComparison.Ordinal);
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
    /// An enum's value is written as Bevy's reflection writes it - a name, or an object with the
    /// name as its key - beside the numbers, and comes back as it went, fields in their order.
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

    /// <summary>
    /// A list of numbers is written on one line - a field's, a material's and one inside an enum's value -
    /// and a color as Bevy's reflection writes it, in the space it was kept in, read back as it went.
    /// </summary>
    [Fact]
    public void AListOfNumbersIsOneLine_AndAColorKeepsItsSpace()
    {
        const string pink = """{"LinearRgba":{"red":1.0,"green":0.55797195,"blue":0.55797195,"alpha":1.0}}""";
        var document = new SceneDocument();
        document.Assets.Add(new SceneAsset
        {
            Name = "paint",
            Kind = SceneAssetKind.Material,
            Material = new SceneMaterial { Red = 1, Green = 0.5f, Blue = 0.25f, Alpha = 1 },
        });
        document.Entities.Add(new SceneEntity
        {
            Components =
            [
                new SceneComponent
                {
                    Name = "Sprite",
                    Fields =
                    [
                        new SceneField("color", [], pink),
                        new SceneField("image_mode", [], """{"Sliced":{"border":{"min_inset":[16.0,8.0]}}}"""),
                    ],
                },
                new SceneComponent { Name = "SpriteSize", Fields = [new SceneField("size", [14.5, 1.25])] },
                new SceneComponent { Name = "Line", Fields = [new SceneField("points", [], "[[0.0,0.0,0.0],[1.0,0.5,0.0]]")] },
            ],
        });

        string json = SceneJson.ToJson(document);

        Assert.Contains("\"min_inset\": [16.0, 8.0]", json, StringComparison.Ordinal);
        Assert.Contains("\"size\": [14.5, 1.25]", json, StringComparison.Ordinal);
        Assert.Contains("\"color\": [1, 0.5, 0.25, 1]", json, StringComparison.Ordinal);
        Assert.Contains("[0.0, 0.0, 0.0],", json, StringComparison.Ordinal);
        Assert.Contains("[1.0, 0.5, 0.0]", json, StringComparison.Ordinal);
        Assert.Contains("\"LinearRgba\": {", json, StringComparison.Ordinal);

        SceneDocument read = SceneJson.Parse(json);
        Assert.Equal(json, SceneJson.ToJson(read));
        Assert.Equal([14.5, 1.25], read.Entities[0].Components[1].Fields[0].Values.Select(value => value.Number));
        using var went = System.Text.Json.JsonDocument.Parse(pink);
        using var came = System.Text.Json.JsonDocument.Parse(read.Entities[0].Components[0].Fields[0].Choice!);
        Assert.True(System.Text.Json.JsonElement.DeepEquals(went.RootElement, came.RootElement));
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
            { "abyssScene": 1, "assets": [ { "name": "lamp", "kind": "prefab", "path": "p" } ],
              "entities": [ { "prefab": "lamp", "overrides": [ { "name": "Tassel" } ] } ] }
            """));

        Assert.Contains("id", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// An instance added inside another is written with what it is an instance of and what it
    /// changed inside, and read back as it was.
    /// </summary>
    [Fact]
    public void AnInstanceAddedInsideAnotherIsWrittenAndReadBack()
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

        Assert.Equal((8UL, (ulong?)1003UL, "Spare", "lamp"), (added.Id, added.Parent, added.Name, added.Prefab));
        SceneOverride inside = Assert.Single(added.Overrides);
        Assert.Equal((1002UL, (ulong?)null, "Spare bulb"), (inside.Id, inside.Parent, inside.Name));
        Assert.Equal(json, SceneJson.ToJson(SceneJson.Parse(json)));
    }

    /// <summary>
    /// What an instance took off of its prefab's top, and a part of one of an instance it added, is
    /// written and read back; with nothing taken off, nothing is said of it.
    /// </summary>
    [Fact]
    public void WhatWasTakenOffIsWrittenAndReadBack()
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
        SceneEntity read = Assert.Single(SceneJson.Parse(json).Entities);
        Assert.Equal(["Follower"], read.Removed);
        Assert.Equal(["Mesh3d"], read.Overrides[0].Removed);
        Assert.Equal(["MeshMaterial3d"], read.Overrides[1].Removed);
        Assert.Equal(json, SceneJson.ToJson(SceneJson.Parse(json)));

        // Inside an instance added inside another.
        document.Entities[0] = new SceneEntity
        {
            Id = 7,
            Prefab = "lamp",
            Overrides = [new SceneOverride { Id = 8, Parent = 1, Prefab = "lamp", Overrides = [new SceneOverride { Id = 2, Removed = ["Mesh3d"] }] }],
        };
        Assert.Equal(["Mesh3d"], SceneJson.Parse(SceneJson.ToJson(document)).Entities[0].Overrides[0].Overrides[0].Removed);

        document.Entities[0] = new SceneEntity { Id = 7, Prefab = "lamp", Overrides = [new SceneOverride { Id = 2 }] };
        Assert.DoesNotContain("removed", SceneJson.ToJson(document), StringComparison.Ordinal);

        // On an entity that is no instance, neither what it took off nor overrides are written.
        document.Entities[0] = new SceneEntity
        {
            Id = 7,
            Removed = ["Follower"],
            Overrides = [new SceneOverride { Id = 8, Parent = 1, Prefab = "lamp", Removed = ["Mesh3d"] }],
        };
        string plain = SceneJson.ToJson(document);
        Assert.DoesNotContain("removed", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("overrides", plain, StringComparison.Ordinal);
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
            { "abyssScene": 1, "assets": [ { "name": "lamp", "kind": "prefab", "path": "p" } ],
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
            """{ "abyssScene": 1, "entities": [ { "id": 1.5, "components": {} } ] }"""));

        Assert.Contains("whole number", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>A file written before names existed reads as a file with none.</summary>
    /// <remarks>
    /// Every field of this is optional on the way in, so a document a test built by hand - or one
    /// an older tool wrote - is read rather than refused. What it cannot do is be overridden, and
    /// the capture says so in a note rather than guessing.
    /// </remarks>
    [Fact]
    public void AnEntityWithNoNameIsReadWithNone()
    {
        SceneDocument read = SceneJson.Parse(
            """{ "abyssScene": 1, "entities": [ { "name": "Cube", "components": {} } ] }""");

        Assert.Null(Assert.Single(read.Entities).Id);
    }

    /// <summary>A parent that is not in the file is refused rather than dangling.</summary>
    [Fact]
    public void AParentPastTheEndIsRefused()
    {
        Assert.Throws<SceneFormatException>(() => SceneJson.Parse(
            """{ "abyssScene": 1, "entities": [ { "parent": 7, "components": {} } ] }"""));
    }

    /// <summary>
    /// A parent chain that loops is refused, because it is a hang rather than a bad value.
    /// </summary>
    /// <remarks>
    /// Propagation walks from a root downwards and a circle has no root, so a file hand-edited
    /// into one would not be a wrong scene - it would be an editor that stopped responding.
    /// </remarks>
    [Fact]
    public void AParentChainThatLoopsIsRefused()
    {
        SceneFormatException refused = Assert.Throws<SceneFormatException>(() => SceneJson.Parse(
            """
            { "abyssScene": 1, "entities": [
                { "parent": 1, "components": {} },
                { "parent": 2, "components": {} },
                { "parent": 0, "components": {} } ] }
            """));

        Assert.Contains("ancestor", refused.Message, StringComparison.Ordinal);

        Assert.Throws<SceneFormatException>(() => SceneJson.Parse(
            """{ "abyssScene": 1, "entities": [ { "parent": 0, "components": {} } ] }"""));
    }

    /// <summary>A deep chain that does not loop is fine, however long.</summary>
    [Fact]
    public void ADeepChainIsAccepted()
    {
        var text = new System.Text.StringBuilder("""{ "abyssScene": 1, "entities": [""");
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

    /// <summary>And one from an earlier version is refused too: this build reads its own alone.</summary>
    [Fact]
    public void AFileFromAnEarlierVersionIsRefused()
    {
        SceneFormatException refused = Assert.Throws<SceneFormatException>(
            () => SceneJson.Parse("""{ "abyssScene": 13, "entities": [] }"""));

        Assert.Contains("reads version 1 alone", refused.Message, StringComparison.Ordinal);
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
              "abyssScene": 1,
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

    private static string Repository([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", ".."));

    /// <summary>
    /// The scenes this repository ships are written at the version this build reads, and read as the
    /// editor would write them: a file nothing opens is still one a format change must reach.
    /// </summary>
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

        Assert.Equal(SceneDocument.CurrentVersion, document.Version);
        Assert.Equal(entities, document.Entities.Count);
        Assert.All(document.Entities, entity => Assert.Contains(entity.Components, component => component.Name == "Transform"));
        // As the editor would write them, but for the newline a file ends with, which it does not.
        Assert.Equal(json.ReplaceLineEndings("\n").TrimEnd('\n'), SceneJson.ToJson(document));
    }

    /// <summary>
    /// A transform or a visibility listed among an entity's or an override's components is refused, said or not as its
    /// own beside them: each is written as its own alone.
    /// </summary>
    [Theory]
    [InlineData("""{ "transform": { "translation.x": 1 }, "components": { "Transform": { "translation.x": 2 } } }""", "Transform", "'transform'")]
    [InlineData("""{ "components": { "Transform": { "translation.x": 2 } } }""", "Transform", "'transform'")]
    [InlineData("""{ "components": { "Visibility": "Hidden" } }""", "Visibility", "'visibility'")]
    [InlineData("""{ "prefab": "lamp", "overrides": [ { "id": 2, "components": { "Visibility": "Hidden" } } ] }""", "Visibility", "'visibility'")]
    public void ATransformOrVisibilityAmongTheComponentsIsRefused(string entity, string component, string own)
    {
        SceneFormatException refused = Assert.Throws<SceneFormatException>(() => SceneJson.Parse(
            $$"""{ "abyssScene": 1, "assets": [ { "name": "lamp", "kind": "prefab", "path": "p" } ], "entities": [ {{entity}} ] }"""));

        Assert.Contains($"lists {component} among its components", refused.Message, StringComparison.Ordinal);
        Assert.Contains(own, refused.Message, StringComparison.Ordinal);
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
            """{ "abyssScene": 1, "assets": [ { "name": "a", "kind": "image" } ] }"""));
    }

    /// <summary>An asset of a kind this build does not know is refused by name.</summary>
    [Fact]
    public void AnUnknownAssetKindIsRefused()
    {
        SceneFormatException refused = Assert.Throws<SceneFormatException>(() => SceneJson.Parse(
            """{ "abyssScene": 1, "assets": [ { "name": "a", "kind": "sound" } ] }"""));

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
            """{ "abyssScene": 1, "assets": [ { "name": "plain", "kind": "material" } ] }""");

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
            { "abyssScene": 1, "assets": [
                { "name": "odd", "kind": "material", "alphaMode": "dither" } ] }
            """));

        Assert.Contains("dither", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The textures a material lays by the second UV set are a list of their names on one line, in the order
    /// its texture slots are, and nothing where it lays none so.
    /// </summary>
    [Fact]
    public void TheTexturesLaidByTheSecondUvSetAreWrittenByName()
    {
        var document = new SceneDocument();
        document.Assets.Add(new SceneAsset
        {
            Name = "baked",
            Kind = SceneAssetKind.Material,
            Material = new SceneMaterial { Uv1Textures = StandardTextures.Occlusion | StandardTextures.Color },
        });
        document.Assets.Add(new SceneAsset { Name = "plain", Kind = SceneAssetKind.Material, Material = new SceneMaterial() });

        string json = SceneJson.ToJson(document);

        Assert.Contains("\"uv1Textures\": [\"color\", \"occlusion\"]", json, StringComparison.Ordinal);
        Assert.Equal(2, json.Split("uv1Textures").Length);
        SceneDocument read = SceneJson.Parse(json);
        Assert.Equal(StandardTextures.Occlusion | StandardTextures.Color, read.Assets[0].Material!.Uv1Textures);
        Assert.Equal(StandardTextures.None, read.Assets[1].Material!.Uv1Textures);
    }

    /// <summary>A texture this build has no slot for, or a list that is not one, is refused rather than laid by another set.</summary>
    [Theory]
    [InlineData("[\"detail\"]", "\"detail\"")]
    [InlineData("[3]", "3")]
    [InlineData("\"normal\"", "should be array")]
    public void ATextureLaidByTheSecondUvSetThisBuildDoesNotKnowIsRefused(string listed, string said)
    {
        SceneFormatException refused = Assert.Throws<SceneFormatException>(() => SceneJson.Parse(
            $$"""
            { "abyssScene": 1, "assets": [
                { "name": "odd", "kind": "material", "uv1Textures": {{listed}} } ] }
            """));

        Assert.Contains(said, refused.Message, StringComparison.Ordinal);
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
        Assert.DoesNotContain("\"tiling\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"offset\"", json, StringComparison.Ordinal);
    }

    /// <summary>
    /// A material's tiling and offset are written as two numbers on a line, along U and V, each
    /// only where it is not the default; one of another count is refused, naming what it is of.
    /// </summary>
    [Fact]
    public void AMaterialsTilingAndOffsetAreTwoNumbersEach()
    {
        var document = new SceneDocument();
        document.Assets.Add(new SceneAsset
        {
            Name = "tiles",
            Kind = SceneAssetKind.Material,
            Material = new SceneMaterial { TilingX = 4f, TilingY = 2f },
        });

        string json = SceneJson.ToJson(document);
        Assert.Contains("\"tiling\": [4, 2]", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"offset\"", json, StringComparison.Ordinal);
        Assert.Equal(document.Assets[0].Material, SceneJson.Parse(json).Assets[0].Material);

        SceneFormatException refused = Assert.Throws<SceneFormatException>(() => SceneJson.Parse(
            """
            { "abyssScene": 1, "assets": [
                { "name": "tiles", "kind": "material", "color": [1, 1, 1, 1], "offset": [1, 2, 3] } ] }
            """));
        Assert.Contains("offset of 'tiles' has 3 numbers rather than two", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>A material read out of a model is a path and nothing else.</summary>
    [Fact]
    public void AMaterialWithAPathCarriesNoNumbers()
    {
        SceneAsset read = SceneJson.Parse(
            """
            { "abyssScene": 1, "assets": [
                { "name": "stone", "kind": "material", "path": "models/x.gltf#Material0" } ] }
            """).Assets[0];

        Assert.Equal("models/x.gltf#Material0", read.Path);
        Assert.Null(read.Material);
    }
}
