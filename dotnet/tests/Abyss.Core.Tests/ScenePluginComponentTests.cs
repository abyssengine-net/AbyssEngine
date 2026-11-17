using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// A scene keeps Bevy's and a plugin's components, and leaves out what Bevy works out for itself.
/// </summary>
/// <remarks>
/// <para>
/// A load builds entities out of bytes, and bytes are not a value of a component that holds a
/// handle, an enum or a string. So these components travel another way: the file holds the fields
/// the engine can describe and the value of every enum by name, and a load adds the component with
/// its type's own default and writes both into it — the same doors <see cref="World.AddComponent"/>
/// and <see cref="World.SetChoice"/> are for a script.
/// </para>
/// <para>
/// What a scene leaves out is what Bevy works out for itself — visibility, bounds, cascades.
/// Keeping them would make a file change whenever the camera moved, and keeping <c>Aabb</c> would
/// be wrong: Bevy never recomputes bounds it finds already there.
/// </para>
/// </remarks>
public sealed class ScenePluginComponentTests
{
    /// <summary>
    /// A plugin's component is saved with its values and comes back with them, and the file it
    /// comes back as is the same file.
    /// </summary>
    [Fact]
    public void APluginsComponentIsSavedAndComesBack()
    {
        string first;

        using (World source = World.Create())
        {
            ulong[] entities = ReflectProbes.Spawn(source, 2);
            ComponentLayout probe = source.LayoutOf("ReflectProbe");
            source.WriteComponent(entities[1], probe.Id, probe["weight"].Offset, BitConverter.GetBytes(2.5));
            source.WriteComponent(entities[1], probe.Id, probe["offset.x"].Offset, BitConverter.GetBytes(3f));
            source.SetChoice(entities[1], probe.Id, "mode", "\"On\"");
            source.SetChoice(entities[1], probe.Id, "label", "\"the second\"");

            SceneCapture captured = SceneFile.Capture(source, entities);

            SceneComponent saved = Assert.Single(
                captured.Document.Entities[1].Components,
                component => component.Name == "ReflectProbe");
            Assert.Equal(2.5, Assert.Single(saved.Fields, field => field.Name == "weight").Values[0]);
            Assert.Equal("\"On\"", Assert.Single(saved.Fields, field => field.Name == "mode").Choice);

            // Its string and its enum are in the file, each kept whole, so the capture has nothing to say.
            Assert.Equal("\"the second\"", Assert.Single(saved.Fields, field => field.Name == "label").Choice);
            Assert.DoesNotContain(captured.Notes, note => note.Contains("ReflectProbe", StringComparison.Ordinal));

            first = SceneJson.ToJson(captured.Document);
        }

        using World target = World.Create();
        SceneLoad load = SceneFile.Apply(target, SceneJson.Parse(first));
        ComponentLayout layout = target.LayoutOf("ReflectProbe");

        Assert.Equal(2.5, Read<double>(target, load.Entities[1], layout, "weight"));
        Assert.Equal(3f, Read<float>(target, load.Entities[1], layout, "offset.x"));
        Assert.Equal(1.0, Read<double>(target, load.Entities[0], layout, "weight"));
        Assert.Equal("\"On\"", target.ChoicesIn(load.Entities[1], layout.Id)["mode"]);
        Assert.Equal("\"Off\"", target.ChoicesIn(load.Entities[0], layout.Id)["mode"]);
        Assert.Equal("\"the second\"", target.ChoicesIn(load.Entities[1], layout.Id)["label"]);
        Assert.DoesNotContain(load.Notes, note => note.Contains("ReflectProbe", StringComparison.Ordinal));

        Assert.Equal(first, SceneJson.ToJson(SceneFile.Capture(target, [.. load.Entities]).Document));
    }

    /// <summary>
    /// A component holding an entity is saved with its number and without the entity, which names
    /// one only in the world it was read from, and comes back with the entity its default holds.
    /// </summary>
    [Fact]
    public void AnEntityAComponentHoldsIsLeftOutOfAScene()
    {
        string saved;

        using (World source = World.Create())
        {
            ulong entity = ReflectProbes.Spawn(source, 1)[0];
            ComponentLayout aim = source.LayoutOf("AimProbe");
            Assert.Equal(FieldKind.Entity, aim["target"].Kind);
            Assert.True(source.AddComponent(entity, aim.Id));
            source.WriteComponent(entity, aim.Id, aim["weight"].Offset, BitConverter.GetBytes(2f));

            // Every field written, as Force Serialize All Fields does, so a default is no reason to leave one out.
            SceneCapture captured = SceneFile.Capture(source, [entity], AssetDatabase.Empty, PrefabSource.None, new SceneWriting { ForceSerializeAllFields = true });
            SceneComponent kept = Assert.Single(captured.Document.Entities[0].Components, component => component.Name == "AimProbe");
            Assert.Equal(["weight"], kept.Fields.Select(field => field.Name));
            saved = SceneJson.ToJson(captured.Document);
        }

        using World target = World.Create();
        SceneLoad load = SceneFile.Apply(target, SceneJson.Parse(saved));
        Assert.Equal(2f, Read<float>(target, load.Entities[0], target.LayoutOf("AimProbe"), "weight"));
    }

    /// <summary>
    /// A light comes back as bright and as orange as it was saved, and hidden if it was — and what
    /// Bevy works out about it is not in the file at all.
    /// </summary>
    /// <remarks>
    /// A light's color is an enum over color spaces and <c>Visibility</c> is an enum: kept as
    /// anything less, both would come back as their defaults, white and shown.
    /// </remarks>
    [Fact]
    public void ALightComesBackTheWayItWasSavedAndWhatBevyWorksOutStaysOut()
    {
        SceneDocument document;

        using (World source = World.Create())
        {
            ulong entity = Spawned(source);
            ComponentLayout light = source.LayoutOf("DirectionalLight");

            Assert.True(source.AddComponent(entity, light.Id));
            source.WriteComponent(entity, light.Id, light["illuminance"].Offset, BitConverter.GetBytes(1234f));
            source.WriteComponent(entity, light.Id, light["shadow_maps_enabled"].Offset, [1]);
            source.SetChoice(entity, light.Id, "color", Orange);
            source.SetChoice(entity, source.LayoutOf("Visibility").Id, string.Empty, "\"Hidden\"");

            SceneCapture captured = SceneFile.Capture(source, [entity]);
            document = SceneJson.Parse(SceneJson.ToJson(captured.Document));

            List<string> names = [.. captured.Document.Entities[0].Components.Select(component => component.Name)];
            Assert.Contains("DirectionalLight", names);

            // A light brings these with it, and Bevy fills them in; none is anybody's to set, and
            // leaving them out loses nothing, so it is not even mentioned.
            string[] worked = ["Cascades", "CascadesFrusta", "CascadesVisibleEntities", "InheritedVisibility", "ViewVisibility", "VisibilityClass"];
            foreach (string name in worked)
            {
                Assert.DoesNotContain(name, names);
                Assert.DoesNotContain(captured.Notes, note => note.Contains($"'{name}'", StringComparison.Ordinal));
            }

            // And nothing is left out of the light or its visibility, so nothing is said about them.
            // What the light brings with it — its cascades' settings, which hold a list the engine
            // cannot write down — holds what the light gives it, so a load brings it back as it is:
            // it is not in the file, and there is nothing to say about what the file lacks.
            Assert.Contains("Visibility", names);
            Assert.DoesNotContain("CascadeShadowConfig", names);
            Assert.Empty(captured.Notes);
        }

        using World target = World.Create();
        SceneLoad load = SceneFile.Apply(target, document);
        ComponentLayout arrived = target.LayoutOf("DirectionalLight");
        ulong lit = Assert.Single(load.Entities);

        Assert.Equal(1234f, Read<float>(target, lit, arrived, "illuminance"));
        Assert.True(Read<bool>(target, lit, arrived, "shadow_maps_enabled"));
        Assert.Equal(Orange, target.ChoicesIn(lit, arrived.Id)["color"]);
        Assert.Equal("\"Hidden\"", target.ChoicesIn(lit, target.LayoutOf("Visibility").Id)[string.Empty]);
        Assert.Empty(load.Notes);

        // And Bevy's own were brought back by the light that requires them, not by the file.
        Assert.Contains(target.LayoutOf("Cascades").Id, target.ComponentsOf(lit));
    }

    /// <summary>
    /// A light's visibility, as the light brings it, is left to the light: not in the file, and back
    /// as it was after a load. Hidden, it is written, as the entity's own.
    /// </summary>
    /// <remarks>
    /// Bevy's own words for it: users "only need to explicitly add it if they wish to override the
    /// default value of <c>Visibility::Inherited</c>" (bevy_camera 0.19.1,
    /// <c>src/visibility/mod.rs:25-28</c>). A light requires one, as a mesh does in a world that
    /// draws.
    /// </remarks>
    [Fact]
    public void ALightsVisibilityIsLeftToTheLightUnlessSomebodyChangedIt()
    {
        string json;

        using (World source = World.Create())
        {
            ulong shown = Spawned(source);
            ulong dark = Spawned(source);
            ComponentId light = source.LayoutOf("DirectionalLight").Id;
            ComponentId visibility = source.LayoutOf("Visibility").Id;

            Assert.True(source.AddComponent(shown, light));
            Assert.True(source.AddComponent(dark, light));
            Assert.Contains(visibility, source.ComponentsOf(shown));
            source.SetChoice(dark, visibility, string.Empty, "\"Hidden\"");

            SceneCapture captured = SceneFile.Capture(source, [shown, dark]);
            Assert.DoesNotContain(captured.Document.Entities[0].Components, component => component.Name == "Visibility");
            Assert.Contains(captured.Document.Entities[1].Components, component => component.Name == "Visibility");

            // The transform is written though the light requires one and it is where the light
            // would put it: it is what every entity in a scene is first read for.
            Assert.All(
                captured.Document.Entities,
                entity => Assert.Contains(entity.Components, component => component.Name == "Transform"));

            json = SceneJson.ToJson(captured.Document);
        }

        // Once, and hidden: the light that is shown says nothing about it.
        Assert.Equal(2, json.Split("\"visibility\"").Length);
        Assert.Contains("\"visibility\": \"Hidden\"", json, StringComparison.Ordinal);

        using World target = World.Create();
        SceneLoad load = SceneFile.Apply(target, SceneJson.Parse(json));
        ComponentId arrived = target.LayoutOf("Visibility").Id;

        Assert.Equal("\"Inherited\"", target.ChoicesIn(load.Entities[0], arrived)[string.Empty]);
        Assert.Equal("\"Hidden\"", target.ChoicesIn(load.Entities[1], arrived)[string.Empty]);
        Assert.Equal(json, SceneJson.ToJson(SceneFile.Capture(target, [.. load.Entities]).Document));
    }

    /// <summary>
    /// What a light brings and somebody changed is written, and what it could not wholly write is
    /// said, as before.
    /// </summary>
    [Fact]
    public void WhatALightBringsIsWrittenOnceSomebodyChangesIt()
    {
        using World source = World.Create();
        ulong entity = Spawned(source);
        Assert.True(source.AddComponent(entity, source.LayoutOf("DirectionalLight").Id));

        ComponentLayout cascades = source.LayoutOf("CascadeShadowConfig");
        source.WriteComponent(entity, cascades.Id, cascades["overlap_proportion"].Offset, BitConverter.GetBytes(0.4f));

        SceneCapture captured = SceneFile.Capture(source, [entity]);

        SceneComponent saved = Assert.Single(
            captured.Document.Entities[0].Components,
            component => component.Name == "CascadeShadowConfig");
        Assert.Equal(0.4f, (float)Assert.Single(saved.Fields, field => field.Name == "overlap_proportion").Values[0]);
        Assert.Contains(captured.Notes, note => note.StartsWith("'DirectionalLight' brings CascadeShadowConfig,", StringComparison.Ordinal));
    }

    /// <summary>
    /// The visibility an entity's transform brings is written only where it is not Inherited, as a
    /// load gives every entity with a transform one — so an empty with something drawn under it
    /// comes back with one, as it would not have before (warning B0004) — and a hidden one is written.
    /// </summary>
    [Fact]
    public void AVisibilityATransformBringsIsWrittenWhereItIsSet()
    {
        using World source = World.Create();
        ulong parent = Spawned(source);
        Assert.Equal(EntityVisibility.Inherited, source.VisibilityOf(parent));

        string plain = SceneJson.ToJson(SceneFile.Capture(source, [parent]).Document);
        Assert.DoesNotContain("\"visibility\"", plain, StringComparison.Ordinal);

        source.SetVisibility(parent, EntityVisibility.Hidden);
        string json = SceneJson.ToJson(SceneFile.Capture(source, [parent]).Document);
        Assert.Contains("\"visibility\": \"Hidden\"", json, StringComparison.Ordinal);

        using World target = World.Create();
        ulong back = Assert.Single(SceneFile.Apply(target, SceneJson.Parse(plain)).Entities);
        Assert.Equal(EntityVisibility.Inherited, target.VisibilityOf(back));
    }

    /// <summary>
    /// A hidden parent comes back hidden, and a child that followed it comes back following it.
    /// </summary>
    /// <remarks>
    /// <c>Visibility</c> is an enum, kept by its value's name. A parent without the component has
    /// Bevy warn once for each child under it (warning B0004).
    /// </remarks>
    [Fact]
    public void AHiddenEntityComesBackHidden()
    {
        SceneDocument document;

        using (World source = World.Create())
        {
            ulong parent = Spawned(source);
            ulong child = Spawned(source);
            ComponentId visibility = source.LayoutOf("Visibility").Id;
            source.SetChoice(parent, visibility, string.Empty, "\"Hidden\"");

            CommandBuffer commands = source.CreateCommandBuffer();
            commands.SetParent(child, parent);
            source.Apply(commands);

            SceneCapture captured = SceneFile.Capture(source, [parent, child]);
            Assert.DoesNotContain(captured.Notes, note => note.Contains("'Visibility'", StringComparison.Ordinal));

            document = SceneJson.Parse(SceneJson.ToJson(captured.Document));
        }

        using World target = World.Create();
        SceneLoad load = SceneFile.Apply(target, document);

        ComponentId arrived = target.LayoutOf("Visibility").Id;
        Assert.Equal("\"Hidden\"", target.ChoicesIn(load.Entities[0], arrived)[string.Empty]);
        Assert.Equal("\"Inherited\"", target.ChoicesIn(load.Entities[1], arrived)[string.Empty]);
    }

    /// <summary>
    /// A camera comes back as it was set — its order, whether it draws — and nothing Bevy works out
    /// about it is in the file: not its projection matrix, not where it draws.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A camera is what a scene brings so a game is seen from where it chose. An <c>Option</c>
    /// holding nothing is written as <c>null</c>, which a load must not read as a number; and the
    /// projection matrix beside <c>is_active</c> is Bevy's, not somebody's to save.
    /// </para>
    /// <para>
    /// Where it draws is decided by whatever shows the world, a window or an editor's Game view,
    /// so it is neither kept nor mentioned.
    /// </para>
    /// </remarks>
    [Fact]
    public void ACameraComesBackAsItWasSetAndWhatBevyWorksOutStaysOut()
    {
        string json;

        using (World source = World.Create())
        {
            ulong entity = Spawned(source);
            ComponentLayout camera3d = source.LayoutOf("Camera3d");
            Assert.True(source.AddComponent(entity, camera3d.Id));

            ComponentLayout camera = source.LayoutOf("Camera");
            source.WriteComponent(entity, camera.Id, camera["order"].Offset, BitConverter.GetBytes(2L));
            source.WriteComponent(entity, camera.Id, camera["is_active"].Offset, [0]);

            Assert.True(source.IsComputedField(camera.Id, "computed.clip_from_view.x_axis.x"));
            Assert.True(source.IsComputedField(camera.Id, "computed.target_info"));
            Assert.False(source.IsComputedField(camera.Id, "order"));
            Assert.Empty(source.ComputedFieldsOf(source.Transform().Id));

            SceneCapture captured = SceneFile.Capture(source, [entity]);
            SceneComponent saved = Assert.Single(
                captured.Document.Entities[0].Components,
                component => component.Name == "Camera");

            // What somebody set, and nothing a load starts as it is.
            Assert.Equal(["order", "is_active"], saved.Fields.Select(field => field.Name));
            Assert.DoesNotContain(captured.Document.Entities[0].Components, component => component.Name == "RenderTarget");

            // Written whole, nothing Bevy works out is in it either, and an `Option` holding nothing
            // is written as `null`, which a load once read as a number.
            SceneComponent whole = Assert.Single(
                SceneFile.Capture(source, [entity], AssetDatabase.Empty, PrefabSource.None, new SceneWriting { ForceSerializeAllFields = true })
                    .Document.Entities[0].Components,
                component => component.Name == "Camera");
            Assert.DoesNotContain(whole.Fields, field => field.Name.StartsWith("computed", StringComparison.Ordinal));
            Assert.Contains(whole.Fields, field => field.Name == "sub_camera_view" && field.Choice == "null");
            Assert.DoesNotContain(captured.Notes, note => note.Contains("'RenderTarget'", StringComparison.Ordinal));

            // What Camera3d brought and the engine cannot wholly write down is said once, as what
            // it brings: a camera's viewport is a range the engine cannot write. Its texture usages
            // are opaque to reflection, so nothing of them could be written, and a load gives them
            // what Camera3d gives: they are left to it, and not mentioned.
            Assert.Equal(
                "'Camera3d' brings Camera, which the engine cannot wholly write down: a load gives " +
                "what it could not what 'Camera3d' gives it",
                Assert.Single(captured.Notes));
            Assert.DoesNotContain(
                captured.Document.Entities[0].Components,
                component => component.Name == "CameraMainTextureUsages");

            json = SceneJson.ToJson(captured.Document);
        }

        using World target = World.Create();
        SceneLoad load = SceneFile.Apply(target, SceneJson.Parse(json));
        ulong arrived = Assert.Single(load.Entities);
        ComponentLayout layout = target.LayoutOf("Camera");

        Assert.Equal(2L, Read<long>(target, arrived, layout, "order"));
        Assert.False(Read<bool>(target, arrived, layout, "is_active"));
        Assert.Contains(target.LayoutOf("RenderTarget").Id, target.ComponentsOf(arrived));
        Assert.Empty(load.Notes);

        Assert.Equal(json, SceneJson.ToJson(SceneFile.Capture(target, [arrived]).Document));
    }

    /// <summary>
    /// A camera nobody changed is left to the <c>Camera3d</c> that brings it, though Bevy has filled
    /// in its matrices since: what Bevy works out is not what makes a camera somebody's.
    /// </summary>
    /// <remarks>
    /// A world with no renderer never draws, so the matrix is written here as drawing would write
    /// it. The first drive of the editor found this: a camera it had drawn with wrote itself out.
    /// </remarks>
    [Fact]
    public void ACameraBevyHasDrawnWithIsStillLeftToWhatBringsIt()
    {
        using World world = World.Create();
        ulong entity = Spawned(world);
        Assert.True(world.AddComponent(entity, world.LayoutOf("Camera3d").Id));

        ComponentLayout camera = world.LayoutOf("Camera");
        Assert.True(world.IsComputedField(camera.Id, "computed.clip_from_view.x_axis.x"));
        world.WriteComponent(entity, camera.Id, camera["computed.clip_from_view.x_axis.x"].Offset, BitConverter.GetBytes(2f));

        SceneCapture captured = SceneFile.Capture(world, [entity]);

        Assert.DoesNotContain(captured.Document.Entities[0].Components, component => component.Name == "Camera");
        Assert.DoesNotContain(captured.Notes, note => note.Contains("brings Camera", StringComparison.Ordinal));
    }

    /// <summary>A marker holds nothing but its presence, so the file names it and that is all of it.</summary>
    [Fact]
    public void AMarkerIsNamedAndComesBack()
    {
        SceneDocument document;

        using (World source = World.Create())
        {
            ulong entity = Spawned(source);
            Assert.True(source.AddComponent(entity, source.LayoutOf("NotShadowCaster").Id));

            SceneComponent marker = Assert.Single(
                SceneFile.Capture(source, [entity]).Document.Entities[0].Components,
                component => component.Name == "NotShadowCaster");
            Assert.Empty(marker.Fields);

            document = SceneJson.Parse(SceneJson.ToJson(SceneFile.Capture(source, [entity]).Document));
        }

        using World target = World.Create();
        SceneLoad load = SceneFile.Apply(target, document);

        Assert.Contains(target.LayoutOf("NotShadowCaster").Id, target.ComponentsOf(Assert.Single(load.Entities)));
    }

    /// <summary>
    /// A file that names something Bevy works out — or something with no default to rebuild it
    /// from — loads everything else and says what it left.
    /// </summary>
    /// <remarks>
    /// Such a file was written by hand or by something other than this engine. Restoring bounds
    /// from one would be worse than leaving them: Bevy would never recompute them.
    /// </remarks>
    [Fact]
    public void AFileNamingWhatCannotBeRestoredLoadsTheRestAndSaysWhy()
    {
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Components =
            [
                new SceneComponent { Name = "Aabb" },
                new SceneComponent { Name = "ChildOf" },
                new SceneComponent { Name = "NotShadowCaster" },
            ],
        });

        using World world = World.Create();
        SceneLoad load = SceneFile.Apply(world, document);
        ulong entity = Assert.Single(load.Entities);

        Assert.Contains(load.Notes, note => note.Contains("'Aabb' is worked out rather than kept", StringComparison.Ordinal));
        Assert.Contains(load.Notes, note => note.Contains("'ChildOf' has no default", StringComparison.Ordinal));
        Assert.Contains(world.LayoutOf("NotShadowCaster").Id, world.ComponentsOf(entity));
        Assert.DoesNotContain(world.LayoutOf("Aabb").Id, world.ComponentsOf(entity));
    }

    /// <summary>A color as Bevy's reflection writes one: sRGB orange.</summary>
    private const string Orange = "{\"Srgba\":{\"red\":1.0,\"green\":0.5,\"blue\":0.0,\"alpha\":1.0}}";

    /// <summary>One entity carrying a transform, spawned the way a scene's entities are.</summary>
    private static ulong Spawned(World world)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    private static T Read<T>(World world, ulong entity, ComponentLayout layout, string field)
        where T : unmanaged
    {
        var bytes = new byte[layout.Size];
        world.ReadComponent(entity, layout.Id, bytes);
        return System.Runtime.InteropServices.MemoryMarshal.Read<T>(bytes.AsSpan(layout[field].Offset));
    }
}
