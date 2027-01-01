//! The world wrapper's tests: components registered, found, added and described; entities named,
//! spawned and despawned; hosted and declared systems and Bevy's schedule; and assets - meshes,
//! materials and models - made and loaded.

use super::*;
use bevy_ecs::reflect::{ReflectComponent, ReflectResource};
use bevy_reflect::std_traits::ReflectDefault;

use crate::computed::ReflectComputed;
use crate::surface::SurfaceMaterial;

/// Pins the observation that `World::new()` is not entity-free, so that a Bevy upgrade which
/// changes the number of internal entities is caught here rather than as an off-by-N in a
/// game's entity counter.
#[test]
fn fresh_world_reports_no_user_entities() {
    let world = AbyssWorld::new();
    assert_eq!(world.entity_count(), 0);
    assert_eq!(
        world.bevy_world().entities().count_spawned(),
        world.internal_entities,
        "the only live entities in a fresh world should be Bevy's own",
    );
}

#[test]
fn registers_and_spawns() {
    let mut world = AbyssWorld::new();
    let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
    let velocity = world.register_component(&ComponentSpec::new("Velocity", 12, 4)).unwrap();
    assert_ne!(position, velocity);

    let spawned = world.spawn_batch(&[position, velocity], 100).unwrap();
    assert_eq!(spawned.len(), 100);
    assert_eq!(world.entity_count(), 100);
}

/// What a component brings with it is what Bevy says it requires: a transform brings the
/// world transform and the dirty bit, and a component nobody requires anything of brings
/// nothing.
#[test]
fn a_component_brings_what_bevy_says_it_requires() {
    let mut world = AbyssWorld::new();
    let transform = world.component_by_name("Transform").unwrap();
    let global = world.component_by_name("GlobalTransform").unwrap();
    let dirty = world.component_by_name("TransformTreeChanged").unwrap();
    let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();

    let required = world.required_components(transform).unwrap();
    assert!(required.contains(&global) && required.contains(&dirty), "{required:?}");
    assert!(world.required_components(position).unwrap().is_empty());
    assert!(matches!(
        world.required_components(u32::MAX),
        Err(AbyssError::ComponentNotRegistered(_))
    ));
}

/// What can be added is what the registry can make and what a game declared, and not what Bevy
/// works out for itself or a resource.
#[test]
fn what_can_be_added_is_what_can_be_made() {
    let mut world = AbyssWorld::new();
    world.register_component(&ComponentSpec::new("Velocity", 12, 4)).unwrap();

    let addable = world.addable_components().unwrap();
    let names: Vec<&str> = addable.iter().map(|(name, _)| name.as_str()).collect();

    assert!(names.contains(&"DirectionalLight"), "a light can be added");
    assert!(names.contains(&"Transform"));
    assert!(names.contains(&"Velocity"), "and a component declared from C#");
    assert!(
        addable.iter().any(|(name, module)| name == "DirectionalLight" && module == "bevy_light")
    );
    assert!(!names.contains(&"GlobalTransform"), "worked out by Bevy");
    assert!(!names.contains(&"DisabledByParent"), "kept by the engine");
    assert!(!names.contains(&"ClearColor"), "a resource");
    assert!(names.windows(2).all(|pair| pair[0] <= pair[1]), "sorted");
}

/// Bevy's own enums are found and set by name: `Visibility` is one, and a light's color is one
/// over color spaces.
#[test]
fn bevy_s_enums_are_found_and_set_by_name() {
    use bevy_camera::visibility::Visibility;
    use bevy_color::{Color, Srgba};
    use bevy_light::DirectionalLight;

    let mut world = AbyssWorld::new();
    let visibility = world.component_by_name("Visibility").unwrap();
    let light = world.component_by_name("DirectionalLight").unwrap();
    let entity = world.bevy_world_mut().spawn_empty().id();
    let bits = entity.to_bits();
    world.add_component(bits, light).unwrap();

    let shown = world.component_choices(visibility).unwrap();
    assert_eq!(shown.len(), 1);
    assert_eq!(shown[0].path, "");
    let names: Vec<&str> = shown[0].variants.iter().map(|variant| variant.name).collect();
    assert_eq!(names, ["Inherited", "Hidden", "Visible"]);

    let described = world.component_choices_json(light).unwrap();
    assert!(described.contains(r#"{"name":"Srgba","value":{"Srgba":"#), "{described}");

    world.write_choice(bits, visibility, "", r#""Hidden""#).unwrap();
    world
        .write_choice(
            bits,
            light,
            "color",
            r#"{"Srgba":{"red":1.0,"green":0.5,"blue":0.25,"alpha":1.0}}"#,
        )
        .unwrap();

    assert_eq!(world.bevy_world().get::<Visibility>(entity), Some(&Visibility::Hidden));
    assert_eq!(
        world.bevy_world().get::<DirectionalLight>(entity).unwrap().color,
        Color::Srgba(Srgba::new(1.0, 0.5, 0.25, 1.0))
    );

    let read = world.read_choices(bits, light).unwrap();
    assert!(read.contains(&(
        "color".to_string(),
        r#"{"Srgba":{"red":1.0,"green":0.5,"blue":0.25,"alpha":1.0}}"#.to_string()
    )));

    // An asset handle is an enum too - a strong handle or an id - and not one anybody picks,
    // or that can be written down: the driven editor showed a mesh offered two handle kinds.
    let mesh = world.component_by_name("Mesh3d").unwrap();
    assert!(world.component_choices(mesh).unwrap().is_empty());
    assert!(world.component_traits(mesh).unwrap() & crate::inspect::COMPONENT_IS_PARTIAL != 0);
}

/// A light taken off an entity comes back with what it was set to, and can come back again;
/// so does a component declared from C#, from its bytes.
#[test]
fn a_component_taken_off_comes_back_as_it_was() {
    use bevy_light::DirectionalLight;

    let mut world = AbyssWorld::new();
    let velocity = world.register_component(&ComponentSpec::new("Velocity", 12, 4)).unwrap();
    let light = world.component_by_name("DirectionalLight").unwrap();
    let entity = world.spawn_batch(&[velocity], 1).unwrap()[0];
    let bits = entity.to_bits();

    assert!(world.add_component(bits, light).unwrap());
    world.bevy_world_mut().get_mut::<DirectionalLight>(entity).unwrap().illuminance = 1234.0;
    let bytes = [1u8, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
    world.write_component(bits, velocity, 0, &bytes).unwrap();

    assert_eq!(world.take_components(bits, &[light, velocity, 9999], 7).unwrap(), 2);
    assert!(world.bevy_world().get::<DirectionalLight>(entity).is_none());

    for _ in 0..2 {
        assert_eq!(world.restore_components(bits, 7).unwrap(), 2);
        assert_eq!(world.bevy_world().get::<DirectionalLight>(entity).unwrap().illuminance, 1234.0);

        let mut read = [0u8; 12];
        world.read_component(bits, velocity, &mut read).unwrap();
        assert_eq!(read, bytes);

        world.take_components(bits, &[light, velocity], 7).unwrap();
    }

    assert_eq!(world.restore_components(bits, 8).unwrap(), 0, "nothing kept under another number");
}

/// A name finds the component it was registered under, whoever declared it.
///
/// The lookup a file needs: a scene saved yesterday says `Position`, and the id that had in
/// the world which wrote it means nothing here.
#[test]
fn a_component_can_be_found_by_the_name_it_was_registered_under() {
    let mut world = AbyssWorld::new();
    let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();

    assert_eq!(world.component_by_name("Position"), Some(position));
    assert_eq!(world.component_by_name("Nothing"), None, "an absent name is not an error");

    // Engine components answer to the names C# binds them with, through the same call, which
    // is what lets a file say `Transform` and `Position` side by side without knowing that
    // one of them is Bevy's.
    let transform = world.engine_component("Transform").unwrap();
    assert_eq!(world.component_by_name("Transform"), Some(transform.id));
}

/// An engine component wins a name clash, so a game cannot take over `Transform`.
#[test]
fn an_engine_component_is_found_before_a_declared_one() {
    let mut world = AbyssWorld::new();
    let engine = world.engine_component("Transform").unwrap().id;
    let declared = world.register_component(&ComponentSpec::new("Transform", 4, 4)).unwrap();

    assert_ne!(declared, engine, "Bevy gives a declared component an id of its own");
    assert_eq!(
        world.component_by_name("Transform"),
        Some(engine),
        "the component the renderer positions entities by keeps the name",
    );
}

/// An entity can be named, asked its name, and have it taken away again.
///
/// The whole of the second boundary shape in one test: a name is a `String`, so it never
/// crosses as bytes and the engine keeps it.
#[test]
fn an_entity_can_be_named() {
    let mut world = AbyssWorld::new();
    let entity = world.bevy_world_mut().spawn_empty().id().to_bits();

    assert_eq!(world.entity_name(entity).unwrap(), None, "nothing is named until it is");

    assert!(world.set_entity_name(entity, Some("Main Camera")).unwrap());
    assert_eq!(world.entity_name(entity).unwrap(), Some("Main Camera"));

    world.set_entity_name(entity, Some("Sun")).unwrap();
    assert_eq!(world.entity_name(entity).unwrap(), Some("Sun"));

    assert!(world.set_entity_name(entity, None).unwrap());
    assert_eq!(world.entity_name(entity).unwrap(), None);
}

/// Naming is a structural change, so anything holding a chunk has to know.
#[test]
fn naming_an_entity_stamps_the_version() {
    let mut world = AbyssWorld::new();
    let entity = world.bevy_world_mut().spawn_empty().id().to_bits();

    let before = world.version();
    world.set_entity_name(entity, Some("Rig")).unwrap();

    assert_ne!(world.version(), before, "inserting a component moves the entity's row");
}

/// Whether `change` stamped the version.
fn stamps(world: &mut AbyssWorld, change: impl FnOnce(&mut AbyssWorld) -> AbyssResult<()>) -> bool {
    let before = world.version();
    change(world).unwrap();
    world.version() != before
}

/// A camera's effects and a box of fog stamp the version as they come and go, which moves the
/// entity's row, and not as they change in place, so a system that sets one every frame in its
/// chunk loop keeps its chunks.
#[test]
fn a_camera_s_effects_stamp_the_version_only_as_they_come_and_go() {
    use crate::asset::NO_ASSET;
    use crate::post::{BLOOM_ADDITIVE, CameraBloom, CameraDepthOfField, DEPTH_OF_FIELD_BOKEH};

    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let camera = world.bevy_world_mut().spawn(bevy_camera::Camera3d::default()).id().to_bits();
    let held = world.bevy_world_mut().spawn_empty().id().to_bits();
    let each = |world: &mut AbyssWorld, name: &str, set: &dyn Fn(&mut AbyssWorld, f32, bool)| {
        let told = |how: f32, on: bool| {
            move |world: &mut AbyssWorld| {
                set(world, how, on);
                Ok(())
            }
        };
        assert!(stamps(world, told(1.0, true)), "{name} comes");
        assert!(!stamps(world, told(2.0, true)), "{name} changes in place");
        assert!(stamps(world, told(2.0, false)), "{name} goes");
    };

    each(&mut world, "bloom", &|world, how, on| {
        let bloom = CameraBloom {
            intensity: 0.1 * how,
            low_frequency_boost: 0.7,
            low_frequency_boost_curvature: 0.95,
            high_pass_frequency: 1.0,
            threshold: 1.0,
            threshold_softness: 0.5,
            composite: BLOOM_ADDITIVE,
            max_mip_dimension: 512,
            scale: [1.0, 1.0],
        };
        world.set_bloom_of(camera, on.then_some(&bloom)).unwrap();
    });
    each(&mut world, "depth of field", &|world, how, on| {
        let depth = CameraDepthOfField {
            mode: DEPTH_OF_FIELD_BOKEH,
            focal_distance: 4.0 * how,
            sensor_height: 0.01866,
            aperture_f_stops: 2.8,
            max_circle_of_confusion_diameter: 24.0,
            max_depth: 300.0,
        };
        world.set_depth_of_field_of(camera, on.then_some(&depth)).unwrap();
    });
    each(&mut world, "fog", &|world, how, on| {
        let fog = crate::render::CameraFog {
            color: [0.5, 0.5, 0.6, 1.0],
            sun_color: [0.0; 4],
            sun_exponent: 8.0,
            falloff: 0,
            start: 5.0,
            end: 50.0 * how,
            density: 0.1,
        };
        world.set_fog_of(camera, on.then_some(&fog)).unwrap();
    });
    each(&mut world, "ambient light", &|world, how, on| {
        let ambient = crate::lighting::AmbientLighting { color: [1.0; 4], brightness: 80.0 * how };
        world.set_ambient_of(camera, on.then_some(&ambient)).unwrap();
    });
    each(&mut world, "sky", &|world, how, on| {
        let sky = crate::sky::CameraSky {
            top: [0.3, 0.5, 0.9, 1.0],
            horizon: [0.7, 0.8, 0.95, 1.0],
            bottom: [0.2, 0.25, 0.3, 1.0],
            sun_color: [1.0, 0.85, 0.6, 0.4],
            sun_exponent: 12.0,
            horizon_reach: 30.0 * how,
            night: [0.2, 0.25, 0.35, 1.0],
            stars: 1.0,
        };
        world.set_sky_of(camera, on.then_some(&sky)).unwrap();
    });
    each(&mut world, "clouds", &|world, how, on| {
        let clouds = crate::clouds::CameraClouds {
            coverage: 0.2 * how,
            density: 1.0,
            cloud_type: 0.5,
            bottom: 1500.0,
            top: 4000.0,
            wind: [8.0, 3.0],
            shape_size: 9000.0,
            detail_size: 700.0,
            erosion: 0.45,
            weather_size: 40000.0,
            color: [1.0; 4],
            silver_lining: 0.6,
            shadow_strength: 0.6,
            fade_distance: 40000.0,
            quality: 1,
        };
        world.set_clouds_of(camera, on.then_some(&clouds)).unwrap();
    });
    each(&mut world, "volumetric fog", &|world, how, on| {
        let fog = crate::volumetric::CameraVolumetricFog {
            ambient_color: [0.6, 0.7, 0.8, 1.0],
            ambient_intensity: 0.1 * how,
            jitter: 0.5,
            step_count: 96,
        };
        world.set_volumetric_fog_of(camera, on.then_some(&fog)).unwrap();
    });
    each(&mut world, "box of fog", &|world, how, on| {
        let volume = crate::volumetric::FogVolumeSettings {
            color: [0.9, 0.9, 1.0, 1.0],
            density: 0.2 * how,
            absorption: 0.2,
            scattering: 0.6,
            asymmetry: 0.7,
            light_tint: [1.0, 0.9, 0.8, 1.0],
            light_intensity: 2.0,
            density_texture_offset: [0.0; 3],
            density_texture: NO_ASSET,
        };
        world.set_fog_volume_of(held, on.then_some(&volume)).unwrap();
    });

    // A skybox's cubemap is an import's; one put there is taken away as the others are.
    let id = Entity::from_bits(camera);
    world.bevy_world_mut().entity_mut(id).insert(crate::skybox::Skybox::default());
    assert!(stamps(&mut world, |world| world.set_skybox_of(camera, None)), "a skybox goes");
    assert!(!stamps(&mut world, |world| world.set_skybox_of(camera, None)), "none to take");
}

/// Preparing what a game will draw spawns what it draws, which stamps the version.
#[test]
fn preparing_stamps_the_version() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    assert!(stamps(&mut world, |world| world.prepare(&[], &[]).map(|_| ())));
}

/// Naming an entity that has died is skipped, not an error.
#[test]
fn naming_a_dead_entity_is_skipped() {
    let mut world = AbyssWorld::new();
    let entity = world.bevy_world_mut().spawn_empty().id();
    world.bevy_world_mut().entity_mut(entity).despawn();

    assert!(!world.set_entity_name(entity.to_bits(), Some("Ghost")).unwrap());
    assert!(matches!(world.entity_name(entity.to_bits()), Err(AbyssError::EntityNotFound(_)),));
}

/// The tree is readable as a tree, which reading `ChildOf` as bytes could never be.
#[test]
fn an_entity_reports_which_entity_it_is_a_child_of() {
    use bevy_ecs::hierarchy::ChildOf;

    let mut world = AbyssWorld::new();
    let parent = world.bevy_world_mut().spawn_empty().id();
    let child = world.bevy_world_mut().spawn(ChildOf(parent)).id();

    assert_eq!(world.parent_of(child.to_bits()).unwrap(), Some(parent.to_bits()));
    assert_eq!(world.parent_of(parent.to_bits()).unwrap(), None, "a root has no parent");
    assert!(matches!(world.parent_of(0), Err(AbyssError::MalformedEntityId(_))));
}

#[test]
fn spawning_bumps_the_version() {
    let mut world = AbyssWorld::new();
    let marker = world.register_component(&ComponentSpec::new("Marker", 0, 1)).unwrap();

    let before = world.version();
    world.spawn_batch(&[marker], 3).unwrap();
    assert_ne!(world.version(), before);
}

#[test]
fn despawn_bumps_the_version_only_when_it_removes_something() {
    let mut world = AbyssWorld::new();
    let marker = world.register_component(&ComponentSpec::new("Marker", 0, 1)).unwrap();
    let entities = world.spawn_batch(&[marker], 1).unwrap();

    let before = world.version();
    assert!(world.despawn(entities[0]));
    assert_ne!(world.version(), before);

    let after_despawn = world.version();
    assert!(!world.despawn(entities[0]));
    assert_eq!(world.version(), after_despawn);
}

#[test]
fn zero_sized_components_spawn_without_allocating() {
    let mut world = AbyssWorld::new();
    let marker = world.register_component(&ComponentSpec::new("Player", 0, 1)).unwrap();
    world.spawn_batch(&[marker], 5).unwrap();
    assert_eq!(world.entity_count(), 5);
}

#[test]
fn rejects_unregistered_component_on_spawn() {
    let mut world = AbyssWorld::new();
    assert!(matches!(
        world.spawn_batch(&[100_000], 1).unwrap_err(),
        AbyssError::ComponentNotRegistered(100_000),
    ));
}

// ------------------------------------------------------------------------------------------
// Hosted Bevy systems
// ------------------------------------------------------------------------------------------

use bevy_ecs::system::{Query, QueryParamBuilder, SystemParamBuilder};
use bevy_ecs::world::FilteredEntityMut;

use crate::chunk::{QueryFilter, QueryTerm};
use crate::system::{SystemKind, SystemSpec};

/// The whole reason the conflict analysis was built on Bevy's own `FilteredAccess`.
///
/// A hosted Bevy system and a system declared from C# are compared by one rule, with the
/// registry holding no idea that the two kinds exist. Nothing here special-cases either side.
#[test]
fn a_hosted_bevy_system_and_a_declared_one_are_judged_by_one_rule() {
    let mut world = AbyssWorld::new();
    let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
    let health = world.register_component(&ComponentSpec::new("Health", 8, 4)).unwrap();

    // A real Bevy system with a dynamic query over a component C# registered - the shape a
    // plugin would use to reach data it has no Rust type for. Its access is never stated by
    // us; Bevy derives it from the `QueryBuilder` calls.
    let position_id = ComponentId::new(position as usize);
    let native = world.register_bevy_system(
        "NativeMove",
        (QueryParamBuilder::new::<FilteredEntityMut, ()>(move |builder| {
            builder.mut_id(position_id);
        }),)
            .build_system(|_: Query<FilteredEntityMut>| {}),
    );

    let reader = world
        .register_system(&SystemSpec::new("Render", vec![QueryTerm::read(position)], vec![]))
        .unwrap();
    let elsewhere = world
        .register_system(&SystemSpec::new("Damage", vec![QueryTerm::write(health)], vec![]))
        .unwrap();

    assert!(
        !world.systems().are_compatible(native, reader).unwrap(),
        "a native writer of Position must be serialized against a C# reader of it",
    );
    assert!(
        world.systems().are_compatible(native, elsewhere).unwrap(),
        "touching different components, the two must be free to overlap",
    );

    let conflicts = world.systems().conflicts();
    assert_eq!(conflicts.len(), 1);
    assert_eq!(conflicts[0].first, native);
    assert_eq!(conflicts[0].second, reader);
    assert_eq!(conflicts[0].components, vec![position]);
}

/// Filters are honored across the boundary too: a native writer restricted to entities with
/// `Player` does not conflict with a C# writer restricted to entities without it.
#[test]
fn filters_make_a_native_and_a_declared_writer_compatible() {
    let mut world = AbyssWorld::new();
    let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
    let player = world.register_component(&ComponentSpec::new("Player", 1, 1)).unwrap();

    let position_id = ComponentId::new(position as usize);
    let player_id = ComponentId::new(player as usize);

    let native = world.register_bevy_system(
        "NativeMovePlayers",
        (QueryParamBuilder::new::<FilteredEntityMut, ()>(move |builder| {
            builder.mut_id(position_id).with_id(player_id);
        }),)
            .build_system(|_: Query<FilteredEntityMut>| {}),
    );

    let declared = world
        .register_system(&SystemSpec::new(
            "MoveEverythingElse",
            vec![QueryTerm::write(position)],
            vec![QueryFilter::without(player)],
        ))
        .unwrap();

    assert!(
        world.systems().are_compatible(native, declared).unwrap(),
        "provably disjoint entity sets must overlap even when one side is a Bevy system",
    );
}

#[test]
fn a_hosted_bevy_system_runs_and_reports_its_kind() {
    let mut world = AbyssWorld::new();
    let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
    world.spawn_batch(&[position], 3).unwrap();

    let position_id = ComponentId::new(position as usize);
    let seen = std::sync::Arc::new(std::sync::atomic::AtomicUsize::new(0));
    let counter = seen.clone();

    let id = world.register_bevy_system(
        "CountEntities",
        (QueryParamBuilder::new::<FilteredEntityMut, ()>(move |builder| {
            builder.mut_id(position_id);
        }),)
            .build_system(move |query: Query<FilteredEntityMut>| {
                counter.store(query.iter().count(), std::sync::atomic::Ordering::Relaxed);
            }),
    );

    assert!(world.is_bevy_system(id));
    assert_eq!(world.systems().get(id).unwrap().kind(), SystemKind::Bevy);

    world.run_bevy_system(id).unwrap();
    assert_eq!(seen.load(std::sync::atomic::Ordering::Relaxed), 3);

    // It stays registered and runnable afterwards.
    world.run_bevy_system(id).unwrap();
    assert_eq!(seen.load(std::sync::atomic::Ordering::Relaxed), 3);
}

/// Running a hosted system invalidates outstanding chunk pointers, because its `Commands`
/// could have moved anything. Asking what it did would cost more than stamping.
#[test]
fn running_a_hosted_system_invalidates_outstanding_pointers() {
    let mut world = AbyssWorld::new();
    let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
    let position_id = ComponentId::new(position as usize);

    let id = world.register_bevy_system(
        "Noop",
        (QueryParamBuilder::new::<FilteredEntityMut, ()>(move |builder| {
            builder.mut_id(position_id);
        }),)
            .build_system(|_: Query<FilteredEntityMut>| {}),
    );

    let before = world.version();
    world.run_bevy_system(id).unwrap();
    assert_ne!(world.version(), before);
}

// ------------------------------------------------------------------------------------------
// The world is a Bevy app
// ------------------------------------------------------------------------------------------

/// Bevy's schedule runs when the host says so and at no other time.
///
/// The point of holding an `App` was to give Bevy's plugins somewhere to live without giving
/// Bevy the frame loop, and this is where that claim is either true or not: registering
/// components, running the managed schedule and everything else the engine does must leave
/// Bevy's `Update` untouched.
#[test]
fn bevys_schedule_advances_only_when_the_host_asks() {
    use bevy_app::Update;
    use bevy_ecs::resource::Resource;
    use bevy_ecs::system::ResMut;

    #[derive(Resource, Default)]
    struct Frames(u32);

    let mut world = AbyssWorld::new();
    world.app_mut().unwrap().init_resource::<Frames>();
    world.app_mut().unwrap().add_systems(Update, |mut frames: ResMut<Frames>| frames.0 += 1);

    // Ordinary engine work, none of which is a Bevy frame.
    let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
    world.spawn_batch(&[position], 4).unwrap();
    assert_eq!(world.bevy_world().resource::<Frames>().0, 0);

    assert!(world.update_bevy().unwrap());
    assert_eq!(world.bevy_world().resource::<Frames>().0, 1);

    assert!(world.update_bevy().unwrap());
    assert!(world.update_bevy().unwrap());
    assert_eq!(world.bevy_world().resource::<Frames>().0, 3);
}

/// A plugin is finished before its first frame, not merely built.
///
/// Bevy splits installing a plugin from finishing it, and `App::update` does neither - its own
/// runner drives the lifecycle. An engine that called `update` alone would have plugins that
/// look installed and quietly do nothing, which is the failure this pins.
#[test]
fn a_plugin_is_finished_before_its_first_frame() {
    use std::sync::atomic::{AtomicU32, Ordering};

    use bevy_app::{App, Plugin};

    static BUILT: AtomicU32 = AtomicU32::new(0);
    static FINISHED: AtomicU32 = AtomicU32::new(0);

    struct Counting;

    impl Plugin for Counting {
        fn build(&self, _: &mut App) {
            BUILT.fetch_add(1, Ordering::SeqCst);
        }

        fn finish(&self, _: &mut App) {
            FINISHED.fetch_add(1, Ordering::SeqCst);
        }
    }

    let mut world = AbyssWorld::new();
    world.app_mut().unwrap().add_plugins(Counting);

    assert_eq!(BUILT.load(Ordering::SeqCst), 1);
    assert_eq!(FINISHED.load(Ordering::SeqCst), 0, "finish must wait for the first frame");

    world.update_bevy().unwrap();
    assert_eq!(FINISHED.load(Ordering::SeqCst), 1);

    // And only once, however many frames follow.
    world.update_bevy().unwrap();
    world.update_bevy().unwrap();
    assert_eq!(FINISHED.load(Ordering::SeqCst), 1);
}

/// A Bevy frame and the chunk path are two views of one set of columns.
///
/// This is the property that makes the whole arrangement worth anything: a plugin's system
/// writes an engine-owned component in Bevy's schedule, and the span C# would read comes back
/// holding what it wrote. No copy, no synchronization step, no second representation.
#[test]
fn a_bevy_system_and_the_chunk_path_see_the_same_columns() {
    use bevy_app::Update;
    use bevy_ecs::prelude::Query as BevyQuery;

    use crate::engine::Transform;

    let mut world = AbyssWorld::new();
    let transform = world.engine_component("Transform").unwrap().id;

    world.app_mut().unwrap().add_systems(Update, |mut transforms: BevyQuery<&mut Transform>| {
        for mut transform in &mut transforms {
            transform.translation[0] += 1.0;
        }
    });

    world.spawn_batch(&[transform], 3).unwrap();
    world.update_bevy().unwrap();
    world.update_bevy().unwrap();

    let mut query = crate::chunk::Query::new(&world, &[QueryTerm::read(transform)], &[]).unwrap();
    query.resolve(&mut world).unwrap();
    let chunks = query.chunks(&world).unwrap();

    // SAFETY: column 0 holds `Transform`, and the chunk reports its own row count.
    let values = unsafe {
        core::slice::from_raw_parts(
            (*chunks[0].columns).cast::<Transform>(),
            chunks[0].count as usize,
        )
    };

    assert_eq!(values.len(), 3);
    assert!(values.iter().all(|t| t.translation[0] == 2.0), "got {values:?}");
}

/// A Bevy frame can restructure the world, so it invalidates outstanding pointers.
///
/// Stamped unconditionally rather than after asking what the frame did: a plugin's systems are
/// not something this engine can reason about, and guessing wrong here is a read of freed
/// memory.
#[test]
fn a_bevy_frame_invalidates_outstanding_chunks() {
    let mut world = AbyssWorld::new();
    let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
    world.spawn_batch(&[position], 2).unwrap();

    let mut query = crate::chunk::Query::new(&world, &[QueryTerm::read(position)], &[]).unwrap();
    query.resolve(&mut world).unwrap();
    assert!(query.chunks(&world).is_ok());

    let before = world.version();
    world.update_bevy().unwrap();

    assert_ne!(world.version(), before);
    assert!(matches!(query.chunks(&world), Err(AbyssError::StalePointers { .. })));
}

#[test]
fn only_hosted_systems_can_be_run_by_the_engine() {
    let mut world = AbyssWorld::new();
    let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();

    let declared = world
        .register_system(&SystemSpec::new("Managed", vec![QueryTerm::read(position)], vec![]))
        .unwrap();

    assert!(!world.is_bevy_system(declared));
    assert!(matches!(
        world.run_bevy_system(declared),
        Err(AbyssError::NotABevySystem(id)) if id == declared,
    ));
}

// ------------------------------------------------------------------------------------------
// Engine-owned components
// ------------------------------------------------------------------------------------------

#[test]
fn engine_components_are_present_in_every_world_with_a_checkable_layout() {
    let world = AbyssWorld::new();

    // The sizes that cross the boundary are Bevy's, taken from its own `ComponentInfo`, and
    // they are not what reading the struct definitions suggests: a quaternion is a SIMD
    // register, so `Transform` is 48 bytes aligned to 16 rather than ten floats' worth of 40
    // aligned to 4, and `GlobalTransform` is an affine matrix rather than a second transform.
    // See `crate::engine` for what that cost.
    let transform = world.engine_component("Transform").unwrap();
    assert_eq!((transform.size, transform.align), (48, 16));

    let global = world.engine_component("GlobalTransform").unwrap();
    assert_eq!((global.size, global.align), (64, 16));
    assert_ne!(transform.id, global.id);

    // Nothing here wrote those tables down: both are recovered from a real value by
    // `crate::reflect`, which is what made adopting a `#[repr(Rust)]` component possible at
    // all. A table that came back empty would mean C# had nothing to read them with.
    assert!(!transform.fields.is_empty());
    assert!(!global.fields.is_empty());

    // They are ordinary table-stored components, so the chunk path reaches them like any
    // other.
    assert!(world.validate_table_component(transform.id).is_ok());
    assert!(world.validate_table_component(global.id).is_ok());

    assert!(matches!(
        world.engine_component("Nope"),
        Err(AbyssError::EngineComponentNotFound(name)) if name == "Nope",
    ));
}

// ------------------------------------------------------------------------------------------
// Components nobody named: Bevy's own, and a plugin's
// ------------------------------------------------------------------------------------------

/// A plugin's component, standing in for one with no `Default`: the table has to come from a
/// value somebody stored, because there is no other value to measure.
#[derive(bevy_ecs::component::Component, bevy_reflect::Reflect)]
#[reflect(Component)]
struct Undefaulted {
    speed: f32,
    label: String,
}

/// A resource, which Bevy registers as a component too and which no name may find as one.
#[derive(bevy_ecs::resource::Resource, bevy_reflect::Reflect, Default)]
#[reflect(Resource, Default)]
struct Tuning {
    gain: f32,
}

fn field<'a>(
    fields: &'a [crate::layout::FieldDescriptor],
    name: &str,
) -> &'a crate::layout::FieldDescriptor {
    fields.iter().find(|field| field.name.to_str() == Ok(name)).unwrap_or_else(|| {
        panic!(
            "no field {name}; got {:?}",
            fields.iter().map(|field| field.name).collect::<Vec<_>>()
        )
    })
}

/// A component the engine names nowhere is found, sized and described like one it declares.
///
/// `ReflectProbe` is on no list here any more. What it carries is what a plugin author writes -
/// `#[derive(Component, Reflect)]`, `#[reflect(Component, Default)]` - and everything the
/// engine can say about a component comes back for it anyway: an id, a size, an alignment and
/// a table, with the nested struct walked to real offsets and the enum and the `String` left
/// out rather than guessed at.
#[test]
fn a_component_the_engine_never_names_is_found_and_described() {
    let mut world = AbyssWorld::new();

    assert!(world.engine_component("ReflectProbe").is_err(), "it is not the engine's");

    let (id, size, align) = world.component_lookup("ReflectProbe").unwrap();
    assert_eq!(size, size_of::<engine::ReflectProbe>() as u32);
    assert_eq!(align, align_of::<engine::ReflectProbe>() as u32);
    assert!(world.validate_table_component(id).is_ok());

    // Nothing carries one, so this table came from the type's own default.
    let fields = world.component_fields(id).expect("a table");

    assert_eq!(field(fields, "offset.y").offset, field(fields, "offset.x").offset + 4);
    assert_eq!(field(fields, "channels").count, 2);
    assert_eq!(field(fields, "weight").offset % 8, 0);

    let names: Vec<_> = fields.iter().map(|field| field.name.to_str().unwrap()).collect();
    assert!(!names.contains(&"mode") && !names.contains(&"label"), "got {names:?}");

    for field in fields {
        assert!(field.offset + field.size() <= size, "{:?} overruns", field.name);
    }

    assert!(matches!(
        world.component_lookup("NoSuchComponent"),
        Err(AbyssError::ComponentNotFound(name)) if name == "NoSuchComponent",
    ));
}

/// Bevy's own components are described by the same path, and nobody wrote a line for them.
///
/// The light is the case the inspector had been showing as a size and nothing else. Its
/// brightness is a float and whether it casts shadows is a bool, which is what the table says.
#[test]
fn bevys_own_components_describe_themselves() {
    let mut world = AbyssWorld::new();

    let (light, ..) = world.component_lookup("DirectionalLight").unwrap();
    let fields = world.component_fields(light).expect("a table");
    assert_eq!(field(fields, "illuminance").kind, crate::layout::FieldKind::F32);
    assert_eq!(field(fields, "shadow_maps_enabled").kind, crate::layout::FieldKind::Bool);

    let (point, ..) = world.component_lookup("PointLight").unwrap();
    let fields = world.component_fields(point).expect("a table");
    for name in ["intensity", "range", "radius"] {
        assert_eq!(field(fields, name).kind, crate::layout::FieldKind::F32);
    }

    // A Rust type, not plain data, and not the engine's: what decides that writes are
    // published and that no spawn makes one out of zeroes. It has a default to add it with,
    // and its color is an enum, which the table leaves out and the choices keep, so nothing
    // of it is left out.
    assert_eq!(
        world.component_traits(light),
        Some(crate::inspect::COMPONENT_IS_RUST | crate::inspect::COMPONENT_CAN_BE_ADDED)
    );
}

/// A plugin's component that marks itself computed, the Bevy way.
#[derive(bevy_ecs::component::Component, bevy_reflect::Reflect, Default)]
#[reflect(Component, Default, Computed)]
struct ContactCount(u32);

/// A plugin's component made only of numbers, so its table holds all of it.
#[derive(bevy_ecs::component::Component, bevy_reflect::Reflect, Default)]
#[reflect(Component, Default)]
struct Thrust {
    force: f32,
    burning: bool,
}

/// A plugin's marker, which holds nothing and whose presence is everything.
#[derive(bevy_ecs::component::Component, bevy_reflect::Reflect, Default)]
#[reflect(Component, Default)]
struct Boss;

/// What Bevy works out is said to be computed, by Bevy's own word or a plugin's mark.
///
/// Bevy's list is of types it documents as maintained for you; a plugin's is type data on
/// its registration. What a person sets - a light, a transform, a plugin's numbers - is not.
#[test]
fn what_bevy_works_out_for_itself_is_said_to_be_computed() {
    use crate::inspect::COMPONENT_IS_COMPUTED;

    let mut world = AbyssWorld::new();
    let computed = |world: &mut AbyssWorld, name: &str| {
        let (id, ..) = world.component_lookup(name).unwrap();
        world.component_traits(id).unwrap() & COMPONENT_IS_COMPUTED != 0
    };

    for name in ["InheritedVisibility", "ViewVisibility", "Aabb", "GlobalTransform", "ContactCount"]
    {
        assert!(computed(&mut world, name), "{name} is worked out, not set");
    }

    for name in ["DirectionalLight", "Transform", "Thrust", "ReflectProbe"] {
        assert!(!computed(&mut world, name), "{name} is somebody's to set");
    }

    // Not reflected at all, so found by id rather than name: the list is of types for it.
    let previous =
        world.bevy_world_mut().register_component::<bevy_pbr::PreviousGlobalTransform>().index()
            as u32;
    assert!(world.component_traits(previous).unwrap() & COMPONENT_IS_COMPUTED != 0);
    // And which render graph a camera runs, which its kind gives it.
    let graph = world
        .bevy_world_mut()
        .register_component::<bevy_render::camera::CameraRenderGraph>()
        .index() as u32;
    assert!(world.component_traits(graph).unwrap() & COMPONENT_IS_COMPUTED != 0);

    let declared = world.register_component(&ComponentSpec::new("Speed", 4, 4)).unwrap();
    assert_eq!(world.component_traits(declared).unwrap() & COMPONENT_IS_COMPUTED, 0);
}

/// A table that leaves part of the component out says so, and one that does not, does not.
#[test]
fn a_table_that_leaves_something_out_says_so() {
    use crate::inspect::COMPONENT_IS_PARTIAL;

    let mut world = AbyssWorld::new();
    let partial = |world: &mut AbyssWorld, name: &str| {
        let (id, ..) = world.component_lookup(name).unwrap();
        world.component_traits(id).unwrap() & COMPONENT_IS_PARTIAL != 0
    };

    assert!(partial(&mut world, "BoxShadow"), "a list of a shadow's styles, which nothing keeps");
    assert!(!partial(&mut world, "Node"), "its grid tracks kept whole, as its enums are");
    assert!(!partial(&mut world, "TextFont"), "its font, features and variations its stylesheet's");
    assert!(!partial(&mut world, "ReflectProbe"), "a string and an enum, each kept whole");
    assert!(!partial(&mut world, "DirectionalLight"), "a color is an enum, kept whole");
    assert!(!partial(&mut world, "Thrust"), "a float and a bool");
    assert!(!partial(&mut world, "Boss"), "nothing at all, which is all there is");
    assert!(!partial(&mut world, "Transform"), "the engine's own table says what it says");
}

/// What can be added is what has a starting value to be added with.
#[test]
fn what_can_be_added_is_what_has_a_starting_value() {
    use crate::inspect::COMPONENT_CAN_BE_ADDED;

    let mut world = AbyssWorld::new();
    let addable = |world: &mut AbyssWorld, id: u32| {
        world.component_traits(id).unwrap() & COMPONENT_CAN_BE_ADDED != 0
    };

    let (probe, ..) = world.component_lookup("ReflectProbe").unwrap();
    let (undefaulted, ..) = world.component_lookup("Undefaulted").unwrap();
    let declared = world.register_component(&ComponentSpec::new("Speed", 4, 4)).unwrap();
    let probe_layout = world.engine_component("LayoutProbe").unwrap().id;

    assert!(addable(&mut world, probe));
    assert!(!addable(&mut world, undefaulted), "no default, and not plain data");
    assert!(addable(&mut world, declared), "zeroes");
    assert!(addable(&mut world, probe_layout), "the engine's own, zeroes");
}

/// With no default, the table comes from a value somebody stored - and not before.
#[test]
fn a_type_with_no_default_is_described_from_a_value_already_stored() {
    let mut world = AbyssWorld::new();
    let (id, ..) = world.component_lookup("Undefaulted").unwrap();

    assert!(world.component_fields(id).is_none(), "nothing to measure yet");

    world.bevy_world_mut().spawn(Undefaulted { speed: 2.0, label: String::from("x") });

    let fields = world.component_fields(id).expect("a table from the stored value");
    assert_eq!(field(fields, "speed").kind, crate::layout::FieldKind::F32);
    assert_eq!(fields.len(), 1, "the String is not a number at an offset");
}

/// Every name the engine reports finds the same component again.
///
/// Asked of every component type Bevy's registry knows, because the name is what a scene file
/// writes and what a script binds by: a name that came back as something else would restore
/// the wrong component, silently. The one type in this build whose short name is shared -
/// `Sphere` - has to come back as its full path, which is the case the rule exists for.
#[test]
fn every_name_the_engine_reports_finds_its_component_again() {
    use bevy_ecs::reflect::AppTypeRegistry;

    let mut world = AbyssWorld::new();

    let paths: Vec<String> = {
        let registry = world.bevy_world().resource::<AppTypeRegistry>().read();
        registry
            .iter()
            .filter(|registration| {
                registration.data::<ReflectComponent>().is_some()
                    && registration.data::<ReflectResource>().is_none()
            })
            .map(|registration| registration.type_info().type_path().to_string())
            .collect()
    };

    assert!(paths.len() > 50, "only {} component types registered", paths.len());

    let mut full = Vec::new();

    for path in &paths {
        let id = world.component_by_name(path).unwrap_or_else(|| panic!("{path} not found"));
        let name = world.component_name(id).expect("a name");

        assert_eq!(world.component_by_name(&name), Some(id), "{name} found something else");

        if name.contains("::") {
            full.push(name);
        }
    }

    assert!(
        full.iter().any(|name| name.ends_with("::Sphere")),
        "the shared short name was not written in full: {full:?}",
    );
}

/// A game's own component keeps its name, and Bevy's is written in full beside it.
///
/// Declared components are searched before the registry, so a file a game has already written
/// keeps meaning what it meant. Bevy's component of the same name is still reachable - by the
/// full path, which is exactly what its reported name becomes.
#[test]
fn a_game_that_declares_a_bevy_name_keeps_it() {
    let mut world = AbyssWorld::new();
    let (bevys, ..) = world.component_lookup("PointLight").unwrap();

    let ours = world.register_component(&ComponentSpec::new("PointLight", 4, 4)).unwrap();

    assert_eq!(world.component_by_name("PointLight"), Some(ours));
    assert_eq!(world.component_name(ours).as_deref(), Some("PointLight"));

    let written = world.component_name(bevys).unwrap();
    assert!(written.ends_with("::PointLight") && written.contains("::"), "got {written}");
    assert_eq!(world.component_by_name(&written), Some(bevys));
}

/// A resource is not an entity's component, whatever Bevy registers it as.
#[test]
fn a_resource_is_not_found_as_a_component() {
    let mut world = AbyssWorld::new();

    assert!(
        world
            .bevy_world()
            .resource::<bevy_ecs::reflect::AppTypeRegistry>()
            .read()
            .get_with_short_type_path("Tuning")
            .is_some(),
        "the registry knows it",
    );
    assert_eq!(world.component_by_name("Tuning"), None);
}

/// Adding a component gives it what its type says a new one is.
///
/// The probe's default has a weight of one and a label, so it cannot be mistaken for zeroes; a
/// light brings the transform it requires; one declared from C# arrives as zeroes, having no
/// constructor to call; and an entity that already carries one is left as it was.
#[test]
fn adding_a_component_gives_it_its_types_default() {
    let mut world = AbyssWorld::new();
    let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
    let entity = world.spawn_batch(&[position], 1).unwrap()[0];
    let bits = entity.to_bits();

    let (probe, ..) = world.component_lookup("ReflectProbe").unwrap();
    let before = world.version();

    assert!(world.add_component(bits, probe).unwrap());
    assert_ne!(world.version(), before, "the entity changed tables");

    let added = world.bevy_world().get::<engine::ReflectProbe>(entity).unwrap().clone();
    assert_eq!((added.weight, added.label.as_str()), (1.0, "probe"));

    // Again: nothing replaced, and it says so.
    world.bevy_world_mut().get_mut::<engine::ReflectProbe>(entity).unwrap().weight = 7.0;
    assert!(!world.add_component(bits, probe).unwrap());
    assert_eq!(world.bevy_world().get::<engine::ReflectProbe>(entity).unwrap().weight, 7.0);

    let (light, ..) = world.component_lookup("DirectionalLight").unwrap();
    assert!(world.add_component(bits, light).unwrap());
    let transform = world.bevy_world().get::<engine::Transform>(entity).copied();
    assert_eq!(transform, Some(engine::Transform::IDENTITY), "required, and its own default");

    let velocity = world.register_component(&ComponentSpec::new("Velocity", 12, 4)).unwrap();
    assert!(world.add_component(bits, velocity).unwrap());

    let mut bytes = [0xAA_u8; 12];
    world.read_component(bits, velocity, &mut bytes).unwrap();
    assert_eq!(bytes, [0; 12], "a declared component starts at zero");

    // The engine's own: the layout probe has no default to call, and is zero.
    let probe_layout = world.engine_component("LayoutProbe").unwrap().id;
    assert!(world.add_component(bits, probe_layout).unwrap());

    // A type the registry cannot make is refused with the reason.
    let (undefaulted, ..) = world.component_lookup("Undefaulted").unwrap();
    assert!(matches!(
        world.add_component(bits, undefaulted),
        Err(AbyssError::ComponentHasNoDefault(id)) if id == undefaulted,
    ));
}

/// Reset gives a component what adding one gives it, where it is, and keeps what it held for an
/// undo to put back over it, a redo and an undo over.
///
/// The probe owns a string, which no byte pattern can stand in for; one declared from C# is reset
/// from its bytes. The entity stays in its table, and Bevy sees the probe changed, not added. A
/// component the entity lacks is passed over, and one nothing starts is refused before anything
/// is reset.
#[test]
fn a_reset_component_starts_again_and_an_undo_puts_it_back() {
    let mut world = AbyssWorld::new();
    let velocity = world.register_component(&ComponentSpec::new("Velocity", 12, 4)).unwrap();
    let entity = world.spawn_batch(&[velocity], 1).unwrap()[0];
    let bits = entity.to_bits();

    let (probe, ..) = world.component_lookup("ReflectProbe").unwrap();
    let (light, ..) = world.component_lookup("DirectionalLight").unwrap();
    let (undefaulted, ..) = world.component_lookup("Undefaulted").unwrap();
    assert!(world.add_component(bits, probe).unwrap());
    {
        let mut set = world.bevy_world_mut().get_mut::<engine::ReflectProbe>(entity).unwrap();
        set.weight = 7.0;
        set.label = String::from("set");
    }
    let bytes = [1u8, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
    world.write_component(bits, velocity, 0, &bytes).unwrap();

    assert!(matches!(
        world.reset_components(bits, &[probe, undefaulted], 7),
        Err(AbyssError::ComponentHasNoDefault(id)) if id == undefaulted,
    ));
    assert_eq!(world.bevy_world().get::<engine::ReflectProbe>(entity).unwrap().weight, 7.0);

    let archetype = world.bevy_world().entity(entity).archetype().id();
    let added = world.bevy_world().entity(entity).get_change_ticks::<engine::ReflectProbe>();
    world.bevy_world_mut().increment_change_tick();

    for _ in 0..2 {
        assert_eq!(world.reset_components(bits, &[probe, velocity, light], 7).unwrap(), 2);
        let reset = world.bevy_world().get::<engine::ReflectProbe>(entity).unwrap();
        assert_eq!((reset.weight, reset.label.as_str()), (1.0, "probe"));
        let mut read = [0xAA_u8; 12];
        world.read_component(bits, velocity, &mut read).unwrap();
        assert_eq!(read, [0; 12]);
        assert_eq!(world.bevy_world().entity(entity).archetype().id(), archetype);
        let ticks = world.bevy_world().entity(entity).get_change_ticks::<engine::ReflectProbe>();
        assert_eq!(ticks.map(|ticks| ticks.added), added.map(|ticks| ticks.added));
        assert_ne!(ticks.map(|ticks| ticks.changed), added.map(|ticks| ticks.changed));

        assert_eq!(world.undo_reset(bits, 7).unwrap(), 2);
        let back = world.bevy_world().get::<engine::ReflectProbe>(entity).unwrap();
        assert_eq!((back.weight, back.label.as_str()), (7.0, "set"));
        world.read_component(bits, velocity, &mut read).unwrap();
        assert_eq!(read, bytes);
    }

    assert_eq!(world.undo_reset(bits, 8).unwrap(), 0, "nothing kept under another number");
}

/// What a load spawns a plain component with is what adding one gives it: the transform starts
/// as the identity rather than as zeroes, which is what lets a scene leave out a scale of one;
/// one declared from C# starts as zeroes; and one of Bevy's is not made from bytes at all.
#[test]
fn a_plain_component_starts_as_adding_one_would_give_it() {
    let mut world = AbyssWorld::new();
    let transform = world.engine_component("Transform").unwrap();
    let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
    let entity = world.spawn_batch(&[position], 1).unwrap()[0];

    let mut started = vec![0xAA_u8; transform.size as usize];
    world.start_value(transform.id, &mut started).unwrap();

    assert!(world.add_component(entity.to_bits(), transform.id).unwrap());
    let mut added = vec![0_u8; transform.size as usize];
    world.read_component(entity.to_bits(), transform.id, &mut added).unwrap();

    for field in transform.fields {
        let range = field.offset as usize..(field.offset + field.size()) as usize;
        assert_eq!(started[range.clone()], added[range], "{:?}", field.name);
    }

    let identity = engine::Transform::IDENTITY;
    let scale = transform.fields.iter().find(|field| field.name.to_str() == Ok("scale.y")).unwrap();
    let at = scale.offset as usize;
    assert_eq!(f32::from_ne_bytes(started[at..at + 4].try_into().unwrap()), identity.scale.y);

    let mut declared = [0xAA_u8; 12];
    world.start_value(position, &mut declared).unwrap();
    assert_eq!(declared, [0; 12]);

    let (probe, ..) = world.component_lookup("ReflectProbe").unwrap();
    assert!(matches!(
        world.start_value(probe, &mut [0; 64]),
        Err(AbyssError::ComponentNotPlainData(id)) if id == probe,
    ));
    assert!(matches!(
        world.start_value(transform.id, &mut [0; 4]),
        Err(AbyssError::InvalidLayout { .. }),
    ));
}

/// A whole value written onto an entity, as a game's code writes another entity's component: one
/// declared from C# whole, one of the engine's whose fields are all numbers field by field with
/// its padding left as it was, and one of Bevy's the engine cannot vouch for refused. A value
/// written is changed as a system's write is. An entity gone, one without the component, and bits
/// packing no entity are no error, read or written, and nothing is written to them.
#[test]
fn a_whole_component_is_set_where_the_engine_can_vouch_for_it() {
    let mut world = AbyssWorld::new();
    let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
    let probe = world.engine_component("LayoutProbe").unwrap();
    let placed = world.spawn_batch(&[position], 2).unwrap();
    let (entity, other) = (placed[0], placed[1]);
    let bits = entity.to_bits();
    assert!(world.add_component(bits, probe.id).unwrap());

    world.bevy_world_mut().increment_change_tick();
    let value: Vec<u8> = (1..=12).collect();
    assert!(world.set_component(bits, position, &value).unwrap());
    let mut read = [0_u8; 12];
    assert!(world.get_component(bits, position, &mut read).unwrap());
    assert_eq!(read.to_vec(), value);
    let bevy = world.bevy_world();
    let ticks =
        bevy.entity(entity).get_change_ticks_by_id(ComponentId::new(position as usize)).unwrap();
    assert_eq!(ticks.changed, bevy.read_change_tick(), "changed as a system's write is");

    // The probe's fields written, the padding between them as it was: zero.
    let size = probe.size as usize;
    assert!(world.set_component(bits, probe.id, &vec![0x11; size]).unwrap());
    let mut held = vec![0xAA_u8; size];
    assert!(world.get_component(bits, probe.id, &mut held).unwrap());
    let in_field = |at: u32| {
        probe.fields.iter().any(|field| at >= field.offset && at < field.offset + field.size())
    };
    for (at, byte) in held.iter().enumerate() {
        assert_eq!(*byte, if in_field(at as u32) { 0x11 } else { 0 }, "byte {at}");
    }
    assert!(held.contains(&0), "the probe has padding to leave");

    let (reflected, ..) = world.component_lookup("ReflectProbe").unwrap();
    assert!(matches!(
        world.set_component(bits, reflected, &[0; 64]),
        Err(AbyssError::ComponentNotWritable(id)) if id == reflected,
    ));
    assert!(matches!(
        world.set_component(bits, position, &[0; 4]),
        Err(AbyssError::InvalidLayout { .. })
    ));

    // None there: no error, nothing written, `out` as it was.
    assert!(!world.set_component(other.to_bits(), probe.id, &vec![0x22; size]).unwrap());
    assert!(!world.set_component(0, position, &value).unwrap());
    assert!(!world.get_component(0, position, &mut read).unwrap());
    world.bevy_world_mut().despawn(other);
    let mut untouched = [0xAA_u8; 12];
    assert!(!world.get_component(other.to_bits(), position, &mut untouched).unwrap());
    assert_eq!(untouched, [0xAA; 12]);
}

/// A component declared from C# given a start - its field initializers, as bytes - starts as it
/// says wherever a new one is made: asked for, added, and spawned; all zero is a start of zero
/// again. The engine's own components, and bytes that are not one value, are refused.
#[test]
fn a_declared_component_starts_as_its_declaration_says() {
    let mut world = AbyssWorld::new();
    let body = world.register_component(&ComponentSpec::new("Body", 8, 4)).unwrap();
    let start: Vec<u8> = [1.0_f32, 9.81].iter().flat_map(|value| value.to_ne_bytes()).collect();
    world.set_component_start(body, &start).unwrap();

    let mut asked = [0xAA_u8; 8];
    world.start_value(body, &mut asked).unwrap();
    assert_eq!(asked[..], start[..]);

    let spawned = world.spawn_batch(&[body], 2).unwrap();
    for entity in &spawned {
        let mut held = [0_u8; 8];
        world.read_component(entity.to_bits(), body, &mut held).unwrap();
        assert_eq!(held[..], start[..], "spawned as it starts");
    }

    let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
    let bare = world.spawn_batch(&[position], 1).unwrap()[0];
    assert!(world.add_component(bare.to_bits(), body).unwrap());
    let mut added = [0_u8; 8];
    world.read_component(bare.to_bits(), body, &mut added).unwrap();
    assert_eq!(added[..], start[..], "added as it starts");

    world.set_component_start(body, &[0; 8]).unwrap();
    world.start_value(body, &mut asked).unwrap();
    assert_eq!(asked, [0; 8]);

    let transform = world.engine_component("Transform").unwrap();
    assert!(matches!(
        world.set_component_start(transform.id, &vec![0_u8; transform.size as usize]),
        Err(AbyssError::InvalidLayout { .. }),
    ));
    assert!(matches!(
        world.set_component_start(body, &[1; 4]),
        Err(AbyssError::InvalidLayout { .. })
    ));
    assert!(matches!(
        world.set_component_start(9999, &[1; 4]),
        Err(AbyssError::ComponentNotRegistered(9999))
    ));
}

/// A transform a load makes from bytes is compared with the identity it starts as, one field at
/// a time: moved along X, that is all that differs.
#[test]
fn a_transform_is_compared_with_the_identity_a_load_starts_it_as() {
    let mut world = AbyssWorld::new();
    let transform = world.engine_component("Transform").unwrap();
    let entity = world.spawn_batch(&[transform.id], 1).unwrap()[0];
    *world.bevy_world_mut().get_mut::<engine::Transform>(entity).unwrap() =
        engine::Transform::from_xyz(2.0, 0.0, 0.0);

    let answer = world.given(entity.to_bits(), &[transform.id], &[transform.id]).unwrap();

    assert!(answer[0].brought);
    let differ = transform
        .fields
        .iter()
        .zip(&answer[0].fields)
        .filter(|(_, same)| !**same)
        .map(|(field, _)| field.name.to_str().unwrap())
        .collect::<Vec<_>>();
    assert_eq!(differ, ["translation.x"]);
}

/// `#[reflect(SerializeAllFields)]` reaches C# as a trait of the component.
#[test]
fn a_component_marked_to_write_every_field_says_so() {
    use bevy_ecs::reflect::ReflectComponent;
    use bevy_reflect::std_traits::ReflectDefault;

    use crate::implied::ReflectSerializeAllFields;

    #[derive(bevy_ecs::component::Component, bevy_reflect::Reflect, Default)]
    #[reflect(Component, Default, SerializeAllFields)]
    struct Pinned(f32);

    let mut world = AbyssWorld::new();
    world
        .bevy_world()
        .resource::<bevy_ecs::reflect::AppTypeRegistry>()
        .write()
        .register::<Pinned>();
    let pinned = world.bevy_world_mut().register_component::<Pinned>().index() as u32;
    let transform = world.engine_component("Transform").unwrap().id;

    let marked = crate::inspect::COMPONENT_SERIALIZES_ALL_FIELDS;
    assert_ne!(world.component_traits(pinned).unwrap() & marked, 0);
    assert_eq!(world.component_traits(transform).unwrap() & marked, 0);
}

/// Zeroes are a value of plain data and not of a type with a destructor.
#[test]
fn a_spawn_will_not_make_a_rust_component_out_of_zeroes() {
    let mut world = AbyssWorld::new();
    let (probe, ..) = world.component_lookup("ReflectProbe").unwrap();

    assert!(matches!(
        world.spawn_batch(&[probe], 1),
        Err(AbyssError::ComponentNotPlainData(id)) if id == probe,
    ));

    // The engine's own are plain by declaration, and still spawn.
    let transform = world.engine_component("Transform").unwrap().id;
    assert!(world.spawn_batch(&[transform], 1).is_ok());
    assert!(
        world.component_traits(transform).unwrap() & crate::inspect::COMPONENT_IS_PLAIN_DATA != 0
    );
}

// ------------------------------------------------------------------------------------------
// Assets, which are the first thing to cross the boundary that is not plain data
// ------------------------------------------------------------------------------------------

/// A triangle, which is the smallest thing that is a mesh.
fn triangle() -> (Vec<[f32; 3]>, Vec<u32>) {
    (vec![[0.0, 0.0, 0.0], [1.0, 0.0, 0.0], [0.0, 1.0, 0.0]], vec![0, 1, 2])
}

fn mesh_data<'a>(positions: &'a [[f32; 3]], indices: &'a [u32]) -> crate::asset::MeshData<'a> {
    crate::asset::MeshData { positions, normals: None, uvs: None, colors: None, indices }
}

/// What a world was made with is where it starts, like what Bevy's `App` made: none of it is
/// somebody's entities, though the asset server's resources are entities of their own.
#[test]
fn a_world_made_with_assets_starts_with_no_entities_of_anybody_s() {
    let world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    assert!(world.has_assets());
    assert_eq!(world.entity_count(), 0);
}

/// A renderer presents into a window, so one asked for without a window is refused before
/// anything is built.
#[test]
fn a_world_asked_for_with_a_renderer_and_no_window_is_refused() {
    let setup = WorldSetup {
        rendering: Some(crate::render::RenderSpec::default()),
        ..WorldSetup::default()
    };

    assert!(matches!(AbyssWorld::with(&setup), Err(AbyssError::NoWindow)));
}

/// Assets need enabling, and saying so beats a null handle or an id that names nothing.
#[test]
fn creating_an_asset_without_assets_enabled_says_so() {
    let mut world = AbyssWorld::new();
    let (positions, indices) = triangle();

    assert!(!world.has_assets());
    assert!(matches!(
        world.create_mesh(&mesh_data(&positions, &indices)),
        Err(AbyssError::AssetsNotEnabled),
    ));
}

/// The whole asset path, on a world with no GPU and no window.
///
/// That it runs headless is the point. A handle cannot cross the boundary, so the engine holds
/// it and hands back a number - and none of that has anything to do with a renderer, which is
/// why a world can be made with assets and no renderer.
#[test]
fn a_mesh_and_a_material_can_be_created_without_a_renderer() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    let (positions, indices) = triangle();
    let mesh = world.create_mesh(&mesh_data(&positions, &indices)).unwrap();
    let material = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();

    // Ids count up from the first of their kind, which is what makes them a caller's to keep.
    assert_eq!(mesh, crate::asset::AssetKind::Mesh.first());
    assert_eq!(material, crate::asset::AssetKind::Material.first());
    assert_eq!(world.assets().mesh_count(), 1);
    assert_eq!(world.assets().material_count(), 1);

    // The registry holds a real handle, which is what keeps the asset loaded - see
    // `crate::asset`. A number cannot hold a reference count.
    let handle = world.assets().mesh(mesh).unwrap();
    assert!(world.bevy_world().resource::<bevy_asset::Assets<bevy_mesh::Mesh>>().contains(&handle));
}

/// What a material was made of comes back out, which is what a file needs to write it down.
#[test]
fn a_material_remembers_what_it_was_made_of() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    let spec = crate::asset::MaterialSpec {
        base_color: [0.25, 0.5, 0.75, 1.0],
        emissive: [0.1, 0.2, 0.3, 1.0],
        metallic: 0.125,
        perceptual_roughness: 0.875,
        unlit: true,
        double_sided: true,
        alpha_mode: crate::asset::AlphaKind::Mask as u32,
        alpha_cutoff: 0.25,
        ..Default::default()
    };

    let material = world.create_material(&spec).unwrap();

    assert_eq!(world.material_spec(material).unwrap(), spec);
    assert!(matches!(world.material_spec(material + 1), Err(AbyssError::AssetNotFound(_))));
}

/// A mesh can be named, found by that name, and asked what it is called.
///
/// The name is the only handle anything outside this process has on a mesh: an id is an index
/// into a list this world built, and vertex data somebody generated is not in any file.
#[test]
fn a_mesh_can_be_named_and_found_again() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    let (positions, indices) = triangle();
    let mesh = world.create_mesh(&mesh_data(&positions, &indices)).unwrap();

    assert_eq!(world.mesh_name(mesh), None, "nothing is named until something names it");
    assert_eq!(world.mesh_by_name("triangle"), None);

    world.name_mesh("triangle", mesh).unwrap();

    assert_eq!(world.mesh_by_name("triangle"), Some(mesh));
    assert_eq!(world.mesh_name(mesh), Some("triangle"));
}

/// The engine's primitives are found by their names in a world with assets, made the first
/// time and the same one after that, each its own; their names are the engine's, which nothing
/// else is given; and a world with no assets has none.
#[test]
fn the_engine_s_primitives_are_found_by_name() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let made: Vec<u64> = crate::primitive::Primitive::ALL
        .iter()
        .map(|primitive| world.mesh_by_name(primitive.name()).unwrap())
        .collect();

    assert_eq!(world.mesh_by_name("Cube"), Some(made[0]), "made once");
    assert_eq!(world.mesh_name(made[4]), Some("Plane"));
    assert!(world.assets().mesh(made[5]).is_ok());
    let mut distinct = made.clone();
    distinct.sort_unstable();
    distinct.dedup();
    assert_eq!(distinct.len(), 6);

    let (positions, indices) = triangle();
    let mesh = world.create_mesh(&mesh_data(&positions, &indices)).unwrap();
    assert!(matches!(world.name_mesh("Sphere", mesh), Err(AbyssError::InvalidAssetName(_))));
    assert_eq!(world.mesh_by_name("Sphere"), Some(made[1]));
    assert_eq!(world.mesh_by_name("Cone"), None);

    let mut bare = AbyssWorld::new();
    assert_eq!(bare.mesh_by_name("Cube"), None, "no assets, no mesh");
}

/// Renaming leaves no trace of the old name, in either direction.
#[test]
fn renaming_a_mesh_retires_the_name_it_had() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    let (positions, indices) = triangle();
    let first = world.create_mesh(&mesh_data(&positions, &indices)).unwrap();
    let second = world.create_mesh(&mesh_data(&positions, &indices)).unwrap();

    world.name_mesh("shape", first).unwrap();
    world.name_mesh("triangle", first).unwrap();

    assert_eq!(world.mesh_by_name("shape"), None, "the old name stops meaning anything");
    assert_eq!(world.mesh_by_name("triangle"), Some(first));

    // And taking a name off one mesh and putting it on another leaves the first unnamed
    // rather than pointing at a name that now means somebody else.
    world.name_mesh("triangle", second).unwrap();

    assert_eq!(world.mesh_by_name("triangle"), Some(second));
    assert_eq!(world.mesh_name(first), None);
    assert_eq!(world.mesh_name(second), Some("triangle"));
}

/// A name for a mesh that does not exist is refused, and so is an empty one.
#[test]
fn a_mesh_name_has_to_name_a_mesh() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    let (positions, indices) = triangle();
    let mesh = world.create_mesh(&mesh_data(&positions, &indices)).unwrap();

    assert!(matches!(world.name_mesh("gone", mesh + 1), Err(AbyssError::AssetNotFound(_))));
    assert!(matches!(world.name_mesh("", mesh), Err(AbyssError::InvalidAssetName(_))));
}

/// A checkerboard, kept as bytes so a test can put one on disk without shipping a fixture.
const CHECKER: &[u8] = include_bytes!("../../../../../assets/textures/checker.png");

/// A glTF model, kept the same way and for the same reason as the checkerboard.
///
/// Generated by `tools/make-pyramid.ps1` rather than taken from anywhere, so there is nothing
/// to attribute and every byte of it belongs to this repository.
const PYRAMID: &[u8] = include_bytes!("../../../../../assets/models/pyramid.gltf");

/// Writes the fixtures into a directory of its own and answers where that is.
fn asset_root(name: &str) -> std::path::PathBuf {
    let root = std::env::temp_dir().join(format!("abyss-assets-{name}"));
    std::fs::create_dir_all(root.join("textures")).expect("a temp directory");
    std::fs::create_dir_all(root.join("models")).expect("a temp directory");
    std::fs::write(root.join("textures").join("checker.png"), CHECKER).expect("the fixture");
    std::fs::write(root.join("models").join("pyramid.gltf"), PYRAMID).expect("the fixture");
    root
}

/// A world made with assets read from `root`.
fn with_assets_at(root: &std::path::Path) -> AbyssWorld {
    AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap()
}

/// Runs frames, each with its tick, until an asset reaches `want`, or long enough that it
/// never will.
///
/// Frames rather than a sleep, because frames are what makes a load progress: the asset
/// server reads on a task pool and hands the result back through a system, and a tick lands
/// what has been read of an import. The small sleep is for the disk, which is the one part of
/// this that is not the engine.
fn wait_for(world: &mut AbyssWorld, asset: u64, want: crate::asset::AssetState) {
    let deadline = std::time::Instant::now() + std::time::Duration::from_secs(10);

    while std::time::Instant::now() < deadline {
        world.update_bevy().unwrap();
        world.tick();

        if world.asset_state(asset).unwrap() == want {
            return;
        }

        std::thread::sleep(std::time::Duration::from_millis(2));
    }
}

/// A mesh loads out of a glTF file's import and becomes an ordinary mesh.
///
/// **The point is how little of this is new.** It is the same call shape as an image, the id
/// lands in the same list as a mesh built from vertex data, and everything downstream - the
/// registry, `SetMesh`, the renderer - is untouched. What glTF added is a second way for a
/// mesh to come into existence, not a second kind of mesh.
#[test]
fn a_mesh_loads_out_of_a_gltf_file() {
    const PRIMITIVE: &str = "models/pyramid.gltf#Meshes/Pyramid";

    let root = asset_root("gltf");
    let mut world = with_assets_at(&root);
    crate::model::import_for_test(&mut world, &root, "models/pyramid.gltf", &Default::default());

    let mesh = world.load_mesh(PRIMITIVE).unwrap();

    // Numbered alongside the meshes a caller builds, because it is one of them.
    assert_eq!(mesh, crate::asset::AssetKind::Mesh.first());
    assert_eq!(world.asset_path(mesh).unwrap(), PRIMITIVE);
    assert_eq!(world.assets().mesh_count(), 1);

    wait_for(&mut world, mesh, crate::asset::AssetState::Loaded);
    assert_eq!(world.asset_state(mesh).unwrap(), crate::asset::AssetState::Loaded);

    // And what arrived is the geometry in the file: six flat-shaded faces, eighteen vertices.
    let handle = world.assets().mesh(mesh).unwrap();
    let meshes = world.bevy_world().resource::<bevy_asset::Assets<bevy_mesh::Mesh>>();
    let loaded = meshes.get(&handle).expect("the mesh the loader produced");

    assert_eq!(loaded.count_vertices(), 18);
    assert!(loaded.attribute(bevy_mesh::Mesh::ATTRIBUTE_NORMAL).is_some());
    assert!(loaded.attribute(bevy_mesh::Mesh::ATTRIBUTE_UV_0).is_some());
}

/// The positions of a primitive, once its file has arrived.
fn positions_of(world: &mut AbyssWorld, path: &str) -> Vec<[f32; 3]> {
    let mesh = world.load_mesh(path).unwrap();
    wait_for(world, mesh, crate::asset::AssetState::Loaded);

    let handle = world.assets().mesh(mesh).unwrap();
    let meshes = world.bevy_world().resource::<bevy_asset::Assets<bevy_mesh::Mesh>>();
    let loaded = meshes.get(&handle).expect("the mesh the loader produced");

    loaded
        .attribute(bevy_mesh::Mesh::ATTRIBUTE_POSITION)
        .expect("a mesh has positions")
        .as_float3()
        .expect("positions are three floats")
        .to_vec()
}

/// Converting a model's axes turns the geometry that comes out of the file.
///
/// glTF is +Z forward and this engine is -Z forward, and the conversion is a negation of x
/// and z, as Bevy's loader makes it (bevy_gltf 0.20.1, `src/convert_coordinates.rs:15`). So
/// the test imports the same file twice, for two worlds, and the only difference between them
/// is one setting.
#[test]
fn converting_a_models_axes_turns_the_geometry_it_loads() {
    const PRIMITIVE: &str = "models/pyramid.gltf#Meshes/Pyramid";

    let root = asset_root("gltf-axes");
    let mut left = with_assets_at(&root);
    crate::model::import_for_test(&mut left, &root, "models/pyramid.gltf", &Default::default());
    let as_authored = positions_of(&mut left, PRIMITIVE);

    let turned = asset_root("gltf-axes-turned");
    let mut right = with_assets_at(&turned);

    let converting = crate::import::ImportSettings {
        axes: crate::import::ImportAxes::Convert as u32,
        ..Default::default()
    };
    crate::model::import_for_test(&mut right, &turned, "models/pyramid.gltf", &converting);

    let mesh = right.load_mesh(PRIMITIVE).unwrap();
    wait_for(&mut right, mesh, crate::asset::AssetState::Loaded);

    let handle = right.assets().mesh(mesh).unwrap();
    let meshes = right.bevy_world().resource::<bevy_asset::Assets<bevy_mesh::Mesh>>();
    let loaded = meshes.get(&handle).expect("the mesh the loader produced");
    let converted = loaded
        .attribute(bevy_mesh::Mesh::ATTRIBUTE_POSITION)
        .expect("a mesh has positions")
        .as_float3()
        .expect("positions are three floats");

    assert_eq!(converted.len(), as_authored.len(), "the same geometry, turned");
    assert!(as_authored.iter().any(|p| p[0] != 0.0 || p[2] != 0.0), "something to turn");

    for (turned, authored) in converted.iter().zip(&as_authored) {
        assert_eq!(turned[0], -authored[0], "x is negated");
        assert_eq!(turned[1], authored[1], "up is up in both");
        assert_eq!(turned[2], -authored[2], "z is negated");
    }
}

/// Asking for the same primitive twice is one load and one id.
#[test]
fn a_mesh_asked_for_twice_is_loaded_once() {
    let root = asset_root("gltf-twice");
    let mut world = with_assets_at(&root);

    let first = world.load_mesh("models/pyramid.gltf#Meshes/Pyramid").unwrap();
    let second = world.load_mesh("models/pyramid.gltf#Meshes/Pyramid").unwrap();

    assert_eq!(first, second);
    assert_eq!(world.assets().mesh_count(), 1);
}

/// A mesh of a package's model waits for its model's import as one of the game's does, the model
/// found in its package; one whose model is in a package the world has not has failed.
#[test]
fn a_mesh_of_a_packages_model_waits_for_its_import() {
    let root = asset_root("package-mesh");
    let package = root.join("acme.demo");
    std::fs::create_dir_all(package.join("assets").join("models")).expect("a temp directory");
    std::fs::write(package.join("assets").join("models").join("rock.gltf"), PYRAMID)
        .expect("the fixture");
    let mut world = with_assets_at(&root);
    world.put_package("acme.demo", &package).unwrap();

    let waiting = world.load_mesh("acme.demo://models/rock.gltf#Meshes/Pyramid").unwrap();
    let failed = world.load_mesh("acme.other://models/rock.gltf#Meshes/Pyramid").unwrap();
    assert_ne!(world.asset_state(waiting).unwrap(), crate::asset::AssetState::Failed);
    assert_eq!(world.asset_state(failed).unwrap(), crate::asset::AssetState::Failed);
}

/// A mesh built rather than loaded came from no file, and says so.
///
/// The empty path is what a scene file uses to decide between writing a path, which anything
/// can resolve, and writing a name, which only the program that supplied the geometry can.
#[test]
fn a_mesh_that_came_from_no_file_has_no_path() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    let (positions, indices) = triangle();
    let mesh = world.create_mesh(&mesh_data(&positions, &indices)).unwrap();

    assert_eq!(world.asset_path(mesh).unwrap(), "");
    assert!(matches!(world.asset_path(mesh + 1), Err(AbyssError::AssetNotFound(_))));
}

/// A mesh made by code is replaced whole under its id, as many corners as it now has: what the
/// world holds and reads back is the new data, and its revision counts up; data that cannot be a
/// mesh, or an id naming none, is refused, the mesh left as it was.
#[test]
fn a_mesh_made_by_code_is_replaced_whole_under_its_id() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let (positions, indices) = triangle();
    let mesh = world.create_mesh(&mesh_data(&positions, &indices)).unwrap();
    assert_eq!(world.mesh_revision(mesh), 0);

    let square = [[0.0, 0.0, 0.0], [1.0, 0.0, 0.0], [1.0, 1.0, 0.0], [0.0, 1.0, 0.0]];
    world.update_mesh(mesh, &mesh_data(&square, &[0, 1, 2, 0, 2, 3])).unwrap();

    assert_eq!(world.mesh_revision(mesh), 1);
    let handle = world.assets().mesh(mesh).unwrap();
    let meshes = world.bevy_world().resource::<bevy_asset::Assets<bevy_mesh::Mesh>>();
    assert_eq!(meshes.get(&handle).unwrap().count_vertices(), 4);
    let geometry = world.mesh_geometry(mesh).unwrap().unwrap();
    assert_eq!((geometry.positions.len(), geometry.indices.len()), (4, 6));

    assert!(matches!(
        world.update_mesh(mesh, &mesh_data(&square, &[0, 1, 9])),
        Err(AbyssError::InvalidMesh(_))
    ));
    assert!(world.update_mesh(mesh + 100, &mesh_data(&square, &[0, 1, 2])).is_err());
    assert_eq!((world.mesh_revision(mesh), world.mesh_revision(mesh + 100)), (1, 0));
    assert_eq!(world.mesh_geometry(mesh).unwrap().unwrap().indices.len(), 6);
}

/// One of the engine's own shapes, which every one of them draws, and a mesh read from a file,
/// which the file says, are not replaced: each refused, saying what it is.
#[test]
fn the_engines_own_meshes_and_a_files_are_not_replaced() {
    let root = asset_root("update-refused");
    let mut world = with_assets_at(&root);
    let (positions, indices) = triangle();

    let cube = world.mesh_by_name(crate::primitive::Primitive::Cube.name()).unwrap();
    let Err(AbyssError::InvalidMesh(said)) =
        world.update_mesh(cube, &mesh_data(&positions, &indices))
    else {
        panic!("the engine's cube must not be replaced");
    };
    assert!(said.contains("engine's own"), "{said}");

    let file = world.load_mesh("models/pyramid.gltf#Meshes/Pyramid").unwrap();
    let Err(AbyssError::InvalidMesh(said)) =
        world.update_mesh(file, &mesh_data(&positions, &indices))
    else {
        panic!("a file's mesh must not be replaced");
    };
    assert!(said.contains("models/pyramid.gltf"), "{said}");
    assert_eq!((world.mesh_revision(cube), world.mesh_revision(file)), (0, 0));
}

/// A mesh that is not there fails, rather than loading for ever.
#[test]
fn a_missing_model_ends_up_failed() {
    let root = asset_root("gltf-missing");
    let mut world = with_assets_at(&root);

    let mesh = world.load_mesh("models/absent.gltf#Meshes/Pyramid").unwrap();
    wait_for(&mut world, mesh, crate::asset::AssetState::Failed);

    assert_eq!(world.asset_state(mesh).unwrap(), crate::asset::AssetState::Failed);
}

/// A material was built here and is never in flight, whatever its id looks like.
#[test]
fn a_material_is_never_loading() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    let material = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();

    assert_eq!(world.asset_state(material).unwrap(), crate::asset::AssetState::NotLoaded);
    assert!(matches!(world.asset_state(material + 1), Err(AbyssError::AssetNotFound(_))));
}

/// A material loads out of a glTF file's import and the engine can say what it is.
///
/// **The claim is that a loaded material is an ordinary material.** Its id comes out of the
/// same range as a created one, it is attached by the same command, and asking it what it is
/// gives back a [`crate::asset::MaterialSpec`] - the same answer a created material gives,
/// produced from what the file said rather than from what a caller said.
#[test]
fn a_material_loads_out_of_a_gltf_file() {
    const SURFACE: &str = "models/pyramid.gltf#Materials/Stone";

    let root = asset_root("gltf-material");
    let mut world = with_assets_at(&root);
    crate::model::import_for_test(&mut world, &root, "models/pyramid.gltf", &Default::default());

    let material = world.load_material(SURFACE).unwrap();

    // Numbered alongside the materials a caller creates, because it is one of them.
    assert_eq!(material, crate::asset::AssetKind::Material.first());
    assert_eq!(world.asset_path(material).unwrap(), SURFACE);
    assert_eq!(world.assets().material_count(), 1);

    wait_for(&mut world, material, crate::asset::AssetState::Loaded);

    // What `tools/make-pyramid.ps1` wrote into the file, read back through the description.
    let spec = world.material_spec(material).unwrap();

    // Linear in the file, sRGB in a spec.
    let said = srgb([0.82, 0.80, 0.76, 1.0]);
    for at in 0..3 {
        assert!((spec.base_color[at] - said[at]).abs() < 1e-5, "base color: {:?}", spec.base_color);
    }
    assert_eq!(spec.base_color[3], 1.0);
    assert_eq!(spec.metallic, 0.0);
    assert!((spec.perceptual_roughness - 0.75).abs() < 1e-5);
    assert!(!spec.unlit);
    assert_eq!(spec.alpha_mode, crate::asset::AlphaKind::Opaque as u32);
}

/// And the material anything is actually drawn with becomes what the file says.
///
/// The half of the previous test that is not about describing: nothing asked this material a
/// question, and it still stopped being the placeholder - because it is filled in as its
/// model's import lands, at the tick after, rather than by a curious caller.
#[test]
fn a_loaded_material_stops_being_the_placeholder() {
    let root = asset_root("gltf-material-drawn");
    let mut world = with_assets_at(&root);

    let material = world.load_material("models/pyramid.gltf#Materials/Stone").unwrap();
    let handle = world.assets().material(material).unwrap();

    // Before the import lands it is Bevy's default, which is white: a surface nobody has
    // described yet rather than one that failed to be described.
    for _ in 0..20 {
        world.update_bevy().unwrap();
        world.tick();
    }
    assert_eq!(world.asset_state(material).unwrap(), crate::asset::AssetState::Loading);
    let built = world.bevy_world().resource::<bevy_asset::Assets<SurfaceMaterial>>();
    assert_eq!(built.get(&handle).unwrap().base.base_color, bevy_color::Color::WHITE);

    crate::model::import_for_test(&mut world, &root, "models/pyramid.gltf", &Default::default());
    wait_for(&mut world, material, crate::asset::AssetState::Loaded);

    let built = world.bevy_world().resource::<bevy_asset::Assets<SurfaceMaterial>>();
    let drawn = built.get(&handle).expect("the material the entity is drawn with");

    near_linear(drawn.base.base_color, [0.82, 0.80, 0.76, 1.0]);
    assert!((drawn.base.perceptual_roughness - 0.75).abs() < 1e-5);
}

/// A loaded material's texture is an image id, named as the model's prefab names it, which is
/// what lets a file refer to it.
#[test]
fn a_loaded_materials_texture_is_an_image_named_by_its_model() {
    let root = asset_root("gltf-material-texture");
    let mut world = with_assets_at(&root);
    crate::model::import_for_test(&mut world, &root, "models/pyramid.gltf", &Default::default());

    let material = world.load_material("models/pyramid.gltf#Materials/Stone").unwrap();
    wait_for(&mut world, material, crate::asset::AssetState::Loaded);

    let spec = world.material_spec(material).unwrap();
    assert_ne!(spec.base_color_texture, crate::asset::NO_ASSET, "the model is textured");

    // The model's path and the texture's label, which is a name that still means the same
    // thing tomorrow - so a scene can write it down and anything can load it again.
    let path = world.asset_path(spec.base_color_texture).unwrap().to_owned();
    assert_eq!(path, "models/pyramid.gltf#Textures/StoneTiles");

    // Asking twice is one image. Two materials sharing a normal map is the ordinary case, and
    // two ids for one image would be two of everything downstream.
    let again = world.material_spec(material).unwrap();
    assert_eq!(again.base_color_texture, spec.base_color_texture);
    assert_eq!(world.assets().image_count(), 1);

    // And the id resolves the way any other image id does.
    assert_eq!(
        world.asset_state(spec.base_color_texture).unwrap(),
        crate::asset::AssetState::Loaded
    );
}

/// A material can be changed after it is made, and the change is in the material itself.
///
/// **The claim is about the handle, not about the numbers.** Anything could produce a new
/// material with a new color; what an editor needs is for the material every entity is
/// already drawn with to become something else, without those entities being touched or even
/// found. So the test asks the asset collection for the handle the id named *before* the edit
/// and reads the new color out of it.
#[test]
fn a_material_can_be_changed_after_it_is_made() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    let material = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();
    let handle = world.assets().material(material).unwrap();

    let wanted = crate::asset::MaterialSpec {
        base_color: [0.0, 0.5, 1.0, 1.0],
        metallic: 1.0,
        perceptual_roughness: 0.125,
        ..Default::default()
    };

    world.update_material(material, &wanted).unwrap();

    // The same handle, which is the whole point: nothing re-attached anything.
    assert_eq!(world.assets().material(material).unwrap(), handle);

    let built = world.bevy_world().resource::<bevy_asset::Assets<SurfaceMaterial>>();
    let drawn = built.get(&handle).expect("the material entities are drawn with");

    assert_eq!(drawn.base.base_color, drawn_as(0.0, 0.5, 1.0, 1.0));
    assert_eq!(drawn.base.metallic, 1.0);

    // And the description follows, so a scene written afterwards records what it is now.
    assert_eq!(world.material_spec(material).unwrap(), wanted);
}

/// Everything drawn with a material changes at once, because they share the handle.
///
/// The first write in this engine that reaches more than one entity, and it reaches them
/// without finding them: two entities are attached to one material, one call changes it, and
/// both are drawn with the new surface because neither ever held a copy of it.
#[test]
fn changing_a_material_reaches_every_entity_drawn_with_it() {
    use crate::command::{CommandHeader, apply};

    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    let (positions, indices) = triangle();
    let mesh = world.create_mesh(&mesh_data(&positions, &indices)).unwrap();
    let material = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();

    let transform = world.engine_component("Transform").unwrap().id;
    let entities = world.spawn_batch(&[transform], 2).unwrap();

    let mut data = Vec::new();
    for entity in &entities {
        data.extend_from_slice(&entity.to_bits().to_ne_bytes());
    }
    data.extend_from_slice(&mesh.to_ne_bytes());
    data.extend_from_slice(&mesh.to_ne_bytes());
    data.extend_from_slice(&material.to_ne_bytes());
    data.extend_from_slice(&material.to_ne_bytes());

    let headers = [CommandHeader { kind: 6, archetype: 0, count: 2, data_offset: 0 }];
    // SAFETY: the payload holds two entity ids, then two mesh ids and two material ids.
    unsafe { apply(&mut world, &headers, data.as_ptr(), data.len()) }.unwrap();

    world
        .update_material(
            material,
            &crate::asset::MaterialSpec { base_color: [1.0, 0.0, 0.0, 1.0], ..Default::default() },
        )
        .unwrap();

    // Neither entity was named by the edit and neither was touched by it. What they carry is
    // a `MeshMaterial3d` holding the handle, and the handle now names a red surface.
    for entity in &entities {
        let stored =
            world.bevy_world().get::<bevy_pbr::MeshMaterial3d<SurfaceMaterial>>(*entity).unwrap();
        let built = world.bevy_world().resource::<bevy_asset::Assets<SurfaceMaterial>>();
        let drawn = built.get(&stored.0).expect("its material");
        assert_eq!(drawn.base.base_color, drawn_as(1.0, 0.0, 0.0, 1.0));
    }
}

/// A spec the engine cannot build leaves the material exactly as it was.
///
/// Both fallible steps happen before anything is written, so a refused edit is a refusal
/// rather than a half-rebuilt surface - which matters more here than it does for a create,
/// because there is something to damage.
#[test]
fn a_refused_change_leaves_the_material_alone() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    let spec =
        crate::asset::MaterialSpec { base_color: [0.25, 0.25, 0.25, 1.0], ..Default::default() };

    let material = world.create_material(&spec).unwrap();

    // An alpha mode this build does not name, and a texture id naming nothing: the two ways a
    // caller can describe a surface the engine cannot make.
    let nonsense = crate::asset::MaterialSpec { alpha_mode: 99, ..spec };
    assert!(matches!(
        world.update_material(material, &nonsense),
        Err(AbyssError::InvalidMaterial(_))
    ));

    let missing = crate::asset::MaterialSpec { base_color_texture: 7, ..spec };
    assert!(matches!(world.update_material(material, &missing), Err(AbyssError::AssetNotFound(_))));

    assert!(matches!(
        world.update_material(material + 1, &spec),
        Err(AbyssError::AssetNotFound(_))
    ));

    assert_eq!(world.material_spec(material).unwrap(), spec);
}

/// Changing a material read out of a file makes it stop being that file's.
///
/// **Three things follow together and none is optional.** The description becomes the
/// caller's, because it is now the only record of what the surface is; the path is dropped,
/// so a scene writes the numbers rather than a path that would discard the edit on the next
/// open; and asking to load that file again gives a new id rather than the edited material.
#[test]
fn changing_a_loaded_material_takes_it_away_from_the_file() {
    const SURFACE: &str = "models/pyramid.gltf#Materials/Stone";

    let root = asset_root("gltf-material-edited");
    let mut world = with_assets_at(&root);
    crate::model::import_for_test(&mut world, &root, "models/pyramid.gltf", &Default::default());

    let material = world.load_material(SURFACE).unwrap();
    wait_for(&mut world, material, crate::asset::AssetState::Loaded);

    let mut spec = world.material_spec(material).unwrap();
    assert_eq!(world.asset_path(material).unwrap(), SURFACE);

    spec.metallic = 1.0;
    world.update_material(material, &spec).unwrap();

    // No longer the file's: no path, nothing in flight, and the description is the one just
    // given rather than the one the import says.
    assert_eq!(world.asset_path(material).unwrap(), "");
    assert_eq!(world.asset_state(material).unwrap(), crate::asset::AssetState::NotLoaded);
    assert_eq!(world.material_spec(material).unwrap(), spec);

    // And the path is free again, so loading it gives a second surface rather than this one.
    let reloaded = world.load_material(SURFACE).unwrap();
    assert_ne!(reloaded, material);
    assert_eq!(world.asset_path(reloaded).unwrap(), SURFACE);
}

/// An edit made before the model's import lands wins, rather than being overwritten a frame
/// later.
///
/// The case that decides whether this call is usable at all. A material loaded on the first
/// frame is filled in as its model's import lands, so an edit made in between would be
/// silently undone - and *whether* it was undone would depend on how fast the disk is, which
/// is the worst kind of bug to be told about. Editing takes it away from the import instead.
#[test]
fn an_edit_beats_a_file_that_has_not_landed_yet() {
    let root = asset_root("gltf-material-raced");
    let mut world = with_assets_at(&root);

    let material = world.load_material("models/pyramid.gltf#Materials/Stone").unwrap();
    let handle = world.assets().material(material).unwrap();

    // Before anything has arrived, which is why `material_spec` would refuse to describe it.
    let wanted =
        crate::asset::MaterialSpec { base_color: [0.0, 1.0, 0.0, 1.0], ..Default::default() };

    world.update_material(material, &wanted).unwrap();

    // The import landing, and long enough for anything it would fill in to have been.
    crate::model::import_for_test(&mut world, &root, "models/pyramid.gltf", &Default::default());
    for _ in 0..20 {
        world.update_bevy().unwrap();
        world.tick();
    }

    let built = world.bevy_world().resource::<bevy_asset::Assets<SurfaceMaterial>>();
    let drawn = built.get(&handle).expect("the material the entity is drawn with");

    assert_eq!(drawn.base.base_color, drawn_as(0.0, 1.0, 0.0, 1.0));
    assert_eq!(world.material_spec(material).unwrap(), wanted);
}

/// A material whose file has not arrived is not describable, and says so rather than guessing.
///
/// The placeholder is a real material and an entity is already drawn with it, so describing it
/// would answer with white - which is a plausible-looking lie about what is in the file.
#[test]
fn a_material_that_has_not_arrived_cannot_be_described() {
    let root = asset_root("gltf-material-early");
    let mut world = with_assets_at(&root);

    let material = world.load_material("models/pyramid.gltf#Materials/Stone").unwrap();

    assert!(matches!(world.material_spec(material), Err(AbyssError::AssetNotReady(_))));
}

/// Asking for the same material twice is one load and one id.
#[test]
fn a_material_asked_for_twice_is_loaded_once() {
    let root = asset_root("gltf-material-twice");
    let mut world = with_assets_at(&root);

    let first = world.load_material("models/pyramid.gltf#Materials/Stone").unwrap();
    let second = world.load_material("models/pyramid.gltf#Materials/Stone").unwrap();

    assert_eq!(first, second);
    assert_eq!(world.assets().material_count(), 1);
}

/// A material that is not there fails, rather than loading for ever.
#[test]
fn a_missing_material_ends_up_failed() {
    let root = asset_root("gltf-material-missing");
    let mut world = with_assets_at(&root);

    let material = world.load_material("models/absent.gltf#Materials/Stone").unwrap();
    wait_for(&mut world, material, crate::asset::AssetState::Failed);

    assert_eq!(world.asset_state(material).unwrap(), crate::asset::AssetState::Failed);
    assert!(matches!(world.material_spec(material), Err(AbyssError::AssetNotReady(_))));
}

/// A model's material is what its import says at once when the import has landed already,
/// and again whenever the model is imported again - in place, under the id and handle it had -
/// unless somebody has changed it; another model's is left as it was.
#[test]
fn a_models_material_follows_each_import_of_it() {
    use crate::asset::{AssetState, MaterialSpec};

    let root = asset_root("gltf-material-again");
    std::fs::write(root.join("models/other.gltf"), PYRAMID).unwrap();
    let mut world = with_assets_at(&root);
    crate::model::import_for_test(&mut world, &root, "models/pyramid.gltf", &Default::default());
    crate::model::import_for_test(&mut world, &root, "models/other.gltf", &Default::default());

    let material = world.load_material("models/pyramid.gltf#Materials/Stone").unwrap();
    assert_eq!(world.asset_state(material).unwrap(), AssetState::Loaded, "at once");
    let handle = world.assets().material(material).unwrap();
    let changed = world.copy_material(material).unwrap();
    world.update_material(changed, &MaterialSpec::default()).unwrap();
    let other = world.load_material("models/other.gltf#Materials/Stone").unwrap();

    // The file exported again, another color, and imported again.
    let again = String::from_utf8_lossy(PYRAMID).replacen("0.82", "0.25", 1);
    std::fs::write(root.join("models/pyramid.gltf"), again).unwrap();
    crate::model::import_for_test(&mut world, &root, "models/pyramid.gltf", &Default::default());
    world.tick();

    let red = world.material_spec(material).unwrap().base_color[0];
    assert!((red - srgb([0.25, 0.0, 0.0, 1.0])[0]).abs() < 1e-6, "{red}");
    assert_eq!(world.assets().material(material).unwrap(), handle, "the same handle");
    let built = world.bevy_world().resource::<bevy_asset::Assets<SurfaceMaterial>>();
    near_linear(built.get(&handle).unwrap().base.base_color, [0.25, 0.8, 0.76, 1.0]);
    assert_eq!(world.material_spec(changed).unwrap(), MaterialSpec::default(), "the caller's");
    let red = world.material_spec(other).unwrap().base_color[0];
    assert!((red - srgb([0.82, 0.0, 0.0, 1.0])[0]).abs() < 1e-6, "{red}");
}

/// A model's material is what its file says, as the import describes it: its color, its
/// roughness and metalness, the light it gives off, how it lets through what is behind it and
/// below what alpha, both faces, and its texture - and no other texture than the file names.
#[test]
fn a_models_material_is_what_its_file_says() {
    use crate::asset::{AlphaKind, NO_ASSET};

    let root = asset_root("gltf-material-said");
    let said = String::from_utf8_lossy(PYRAMID).replacen(
        "\"name\":  \"Stone\",",
        "\"name\": \"Stone\", \"alphaMode\": \"MASK\", \"alphaCutoff\": 0.3, \
             \"doubleSided\": true, \"emissiveFactor\": [0.5, 0.25, 0],",
        1,
    );
    std::fs::write(root.join("models/pyramid.gltf"), said).unwrap();
    let mut world = with_assets_at(&root);
    crate::model::import_for_test(&mut world, &root, "models/pyramid.gltf", &Default::default());

    let material = world.load_material("models/pyramid.gltf#Materials/Stone").unwrap();
    let spec = world.material_spec(material).unwrap();

    // The file says its colors linear, as Bevy's material holds them, and a spec says them in sRGB.
    assert_eq!(spec.base_color, srgb([0.82, 0.8, 0.76, 1.0]));
    assert_eq!((spec.metallic, spec.perceptual_roughness), (0.0, 0.75));
    assert_eq!(spec.emissive, srgb([0.5, 0.25, 0.0, 1.0]));
    assert_eq!((spec.alpha_mode, spec.alpha_cutoff), (AlphaKind::Mask as u32, 0.3));
    assert_eq!((spec.double_sided, spec.unlit), (true, false));
    assert_ne!(spec.base_color_texture, NO_ASSET);
    assert_eq!(
        [
            spec.emissive_texture,
            spec.metallic_roughness_texture,
            spec.normal_map_texture,
            spec.occlusion_texture
        ],
        [NO_ASSET; 4]
    );
}

/// A material its model's import does not have has failed, and is drawn white; the one a
/// primitive the file gives none is drawn with is Bevy's own default surface, as the model's
/// prefab draws it; and a model is not a material.
#[test]
fn a_material_its_import_does_not_have_fails() {
    use crate::asset::{AssetState, MaterialSpec};

    let root = asset_root("gltf-material-labels");
    let mut world = with_assets_at(&root);
    crate::model::import_for_test(&mut world, &root, "models/pyramid.gltf", &Default::default());

    let absent = world.load_material("models/pyramid.gltf#Materials/Nothing").unwrap();
    assert_eq!(world.asset_state(absent).unwrap(), AssetState::Failed);
    assert!(matches!(world.material_spec(absent), Err(AbyssError::AssetNotReady(_))));

    let default = world.load_material("models/pyramid.gltf#DefaultMaterial").unwrap();
    assert_eq!(world.asset_state(default).unwrap(), AssetState::Loaded);
    assert_eq!(world.material_spec(default).unwrap(), MaterialSpec::default());

    assert!(matches!(
        world.load_material("models/pyramid.gltf"),
        Err(AbyssError::InvalidAssetPath(_))
    ));
}

/// A model's texture in a file of its own is that file, by its path under the asset root, as
/// the model's prefab names it.
#[test]
fn a_models_texture_beside_it_is_that_file() {
    let root = asset_root("gltf-material-beside");
    let text = String::from_utf8_lossy(PYRAMID).into_owned();
    let start = text.find("data:image/png").unwrap();
    let end = start + text[start..].find('"').unwrap();
    let beside = format!("{}../textures/checker.png{}", &text[..start], &text[end..]);
    std::fs::write(root.join("models/pyramid.gltf"), beside).unwrap();

    let mut world = with_assets_at(&root);
    crate::model::import_for_test(&mut world, &root, "models/pyramid.gltf", &Default::default());

    let material = world.load_material("models/pyramid.gltf#Materials/Stone").unwrap();
    let texture = world.material_spec(material).unwrap().base_color_texture;
    assert_eq!(world.asset_path(texture).unwrap(), "textures/checker.png");
    assert_eq!(world.load_image("textures/checker.png").unwrap(), texture, "the same image");
}

/// An image loads from a file, and the id means something before it has.
///
/// **This is the asynchronous half, which is the whole of what a file adds.** `load_image`
/// returns an id immediately and the bytes arrive on a task pool some frames later, so what a
/// caller holds is a promise with a state attached rather than a value. Nothing here waits on
/// a disk; the loop is frames, exactly as a game's would be.
#[test]
fn an_image_loads_from_a_file_over_several_frames() {
    let root = asset_root("load");
    let mut world = with_assets_at(&root);

    let image = world.load_image("textures/checker.png").unwrap();

    // Usable at once: an id that meant nothing until the file arrived would force every
    // caller to wait, which is the design this exists to avoid.
    assert_eq!(world.image_count(), 1);
    assert_eq!(world.asset_path(image).unwrap(), "textures/checker.png");
    assert!(matches!(
        world.asset_state(image).unwrap(),
        crate::asset::AssetState::Loading | crate::asset::AssetState::Loaded
    ));

    wait_for(&mut world, image, crate::asset::AssetState::Loaded);

    assert_eq!(world.asset_state(image).unwrap(), crate::asset::AssetState::Loaded);

    let handle = world.assets().image(image).unwrap();
    let images = world.bevy_world().resource::<bevy_asset::Assets<bevy_image::Image>>();
    let loaded = images.get(&handle).expect("the image is in the world");

    assert_eq!(loaded.width(), 64);
    assert_eq!(loaded.height(), 64);

    // And nothing was said about how to read it, so it is read as every texture nobody has
    // configured is: bilinear and tiling. This is the assertion that makes
    // every settings test below mean something.
    let bevy_image::ImageSampler::Descriptor(sampler) = &loaded.sampler else {
        panic!("the defaults are a sampler written");
    };
    assert_eq!(*sampler, crate::import::ImportSettings::default().image().unwrap().sampler());
    assert_eq!(sampler.address_mode_u, bevy_image::ImageAddressMode::Repeat);
    assert!(loaded.texture_descriptor.format.is_srgb(), "a PNG is color unless told");
}

/// An image in a package loads as one of the game's does, by its path in the package, read
/// through the one source of Bevy's every package is read through; one in a package the world
/// has not fails as a file that is not there does.
#[test]
fn an_image_in_a_package_loads_through_its_package() {
    let root = asset_root("package-image");
    let package = std::env::temp_dir().join("abyss-assets-package-image-acme");
    std::fs::create_dir_all(package.join("assets").join("textures")).expect("a temp directory");
    std::fs::write(package.join("assets").join("textures").join("checker.png"), CHECKER)
        .expect("the fixture");
    let mut world = with_assets_at(&root);
    world.put_package("acme.demo", &package).unwrap();

    let image = world.load_image("acme.demo://textures/checker.png").unwrap();
    assert_eq!(world.asset_path(image).unwrap(), "acme.demo://textures/checker.png");
    assert_ne!(world.load_image("textures/checker.png").unwrap(), image, "the game's own");
    wait_for(&mut world, image, crate::asset::AssetState::Loaded);
    assert_eq!(world.asset_state(image).unwrap(), crate::asset::AssetState::Loaded);
    let handle = world.assets().image(image).unwrap();
    let images = world.bevy_world().resource::<bevy_asset::Assets<bevy_image::Image>>();
    assert_eq!(images.get(&handle).expect("the image is in the world").width(), 64);

    let missing = world.load_image("acme.other://textures/checker.png").unwrap();
    wait_for(&mut world, missing, crate::asset::AssetState::Failed);
    assert_eq!(world.asset_state(missing).unwrap(), crate::asset::AssetState::Failed);
}

/// An image can be read as numbers rather than as color, which is what a normal map is.
///
/// **The setting reaches the texture rather than a record of the setting.** What is asserted
/// is the format the decoded image ended up in, which is what a shader samples - so this
/// fails if the value is carried faithfully all the way to the loader and then ignored.
#[test]
fn an_image_can_be_read_as_data_rather_than_color() {
    let root = asset_root("import-linear");
    let mut world = with_assets_at(&root);

    let settings = crate::import::ImportSettings {
        color: crate::import::ImportColor::Linear as u32,
        ..Default::default()
    };

    let image = world.load_image_with("textures/checker.png", settings).unwrap();
    wait_for(&mut world, image, crate::asset::AssetState::Loaded);

    let handle = world.assets().image(image).unwrap();
    let images = world.bevy_world().resource::<bevy_asset::Assets<bevy_image::Image>>();
    let loaded = images.get(&handle).expect("the image is in the world");

    assert!(!loaded.texture_descriptor.format.is_srgb(), "the bytes are the values");
    let bevy_image::ImageSampler::Descriptor(sampler) = &loaded.sampler else {
        panic!("the defaults are a sampler written");
    };
    assert_eq!(*sampler, settings.image().unwrap().sampler(), "and nothing else changed");
}

/// An image can be told to sample in blocks, which is what pixel art wants.
#[test]
fn an_image_can_be_told_to_sample_in_blocks() {
    let root = asset_root("import-nearest");
    let mut world = with_assets_at(&root);

    let settings = crate::import::ImportSettings {
        filter: crate::import::ImportFilter::Point as u32,
        ..Default::default()
    };

    let image = world.load_image_with("textures/checker.png", settings).unwrap();
    wait_for(&mut world, image, crate::asset::AssetState::Loaded);

    let handle = world.assets().image(image).unwrap();
    let images = world.bevy_world().resource::<bevy_asset::Assets<bevy_image::Image>>();
    let loaded = images.get(&handle).expect("the image is in the world");

    let bevy_image::ImageSampler::Descriptor(sampler) = &loaded.sampler else {
        panic!("a filter asked for is a sampler written");
    };

    assert_eq!(sampler.mag_filter, bevy_image::ImageFilterMode::Nearest);
    assert_eq!(sampler.min_filter, bevy_image::ImageFilterMode::Nearest);

    // Untouched, and this is the half that is easy to get wrong: the wrap mode was not asked
    // about, so it is the default every texture has, not `ImageSamplerDescriptor::default()`'s.
    assert_eq!(sampler.address_mode_u, bevy_image::ImageAddressMode::Repeat);
    assert!(loaded.texture_descriptor.format.is_srgb(), "and it is still color");
}

/// An image the project says is drawn in blocks and clamped is read so from its source by
/// whoever asks for it, saying nothing - a sprite a scene names - and by a caller asking for
/// numbers, which it is read as; once told nothing, it is read as the caller says again.
#[test]
fn an_image_is_read_from_its_source_as_the_project_says() {
    let blocks = crate::import::ImportSettings {
        filter: crate::import::ImportFilter::Point as u32,
        wrap: crate::import::ImportWrap::Clamp as u32,
        ..Default::default()
    };
    let read = |world: &mut AbyssWorld, image: u64| {
        wait_for(world, image, crate::asset::AssetState::Loaded);
        let handle = world.assets().image(image).unwrap();
        let images = world.bevy_world().resource::<bevy_asset::Assets<bevy_image::Image>>();
        let loaded = images.get(&handle).expect("the image is in the world");
        let bevy_image::ImageSampler::Descriptor(sampler) = &loaded.sampler else {
            panic!("an image's settings are a sampler written");
        };
        (sampler.mag_filter, sampler.address_mode_u, loaded.texture_descriptor.format.is_srgb())
    };

    let mut world = with_assets_at(&asset_root("import-told"));
    world.use_image_settings("textures/checker.png", blocks).unwrap();
    let image = world.load_image("textures/checker.png").unwrap();
    assert_eq!(
        read(&mut world, image),
        (bevy_image::ImageFilterMode::Nearest, bevy_image::ImageAddressMode::ClampToEdge, true),
    );

    let mut world = with_assets_at(&asset_root("import-told-numbers"));
    world.use_image_settings("textures/checker.png", blocks).unwrap();
    let numbers = crate::import::ImportSettings {
        color: crate::import::ImportColor::Linear as u32,
        ..Default::default()
    };
    let image = world.load_image_with("textures/checker.png", numbers).unwrap();
    assert_eq!(
        read(&mut world, image),
        (bevy_image::ImageFilterMode::Nearest, bevy_image::ImageAddressMode::ClampToEdge, false),
    );

    let mut world = with_assets_at(&asset_root("import-told-nothing"));
    world.use_image_settings("textures/checker.png", blocks).unwrap();
    world
        .use_image_settings("textures/checker.png", crate::import::ImportSettings::NOTHING_SAID)
        .unwrap();
    let image = world.load_image("textures/checker.png").unwrap();
    assert_eq!(
        read(&mut world, image),
        (bevy_image::ImageFilterMode::Linear, bevy_image::ImageAddressMode::Repeat, true),
    );

    let refused = world.use_image_settings(
        "textures/checker.png",
        crate::import::ImportSettings { filter: 7, ..Default::default() },
    );
    assert!(matches!(refused, Err(crate::AbyssError::InvalidImportSettings(_))));
}

/// A setting this build does not name costs an error rather than an id.
///
/// **Refused before anything is written down.** An id is a position in a list that can never
/// be reused, so handing one out and then failing would leave a hole naming a load nobody
/// asked for - which is why the numbers are read before the registry is touched.
#[test]
fn an_import_setting_this_build_does_not_name_is_refused() {
    let root = asset_root("import-unknown");
    let mut world = with_assets_at(&root);

    let settings = crate::import::ImportSettings { filter: 7, ..Default::default() };
    let refused = world.load_image_with("textures/checker.png", settings);

    assert!(matches!(refused, Err(AbyssError::InvalidImportSettings(_))), "{refused:?}");
    assert_eq!(world.image_count(), 0, "and no id was spent on it");

    // The same file, with nothing said, still loads: the refusal was about the settings.
    assert!(world.load_image("textures/checker.png").is_ok());
    assert_eq!(world.image_count(), 1);
}

/// A file that is not there fails rather than hanging, and says so through the state.
///
/// The distinction matters: a caller polling for `Loaded` needs `Failed` to exist, or a
/// missing texture is indistinguishable from a slow disk and the poll never ends.
#[test]
fn a_missing_file_ends_up_failed() {
    let root = asset_root("missing");
    let mut world = with_assets_at(&root);

    let image = world.load_image("textures/absent.png").unwrap();

    wait_for(&mut world, image, crate::asset::AssetState::Failed);

    assert_eq!(world.asset_state(image).unwrap(), crate::asset::AssetState::Failed);
}

/// The same path asked for twice is one load and one id.
///
/// Two ids for one file would be two of everything downstream - two rows in a panel, two
/// textures on the GPU, and an equality test that says a thing is not itself.
#[test]
fn asking_for_the_same_file_twice_gives_the_same_id() {
    let root = asset_root("twice");
    let mut world = with_assets_at(&root);

    let first = world.load_image("textures/checker.png").unwrap();
    let second = world.load_image("textures/checker.png").unwrap();

    assert_eq!(first, second);
    assert_eq!(world.image_count(), 1);
}

/// A material can be given a texture that has not arrived yet.
///
/// Refusing until the file landed would mean a scene could not be built on the first frame,
/// which is when scenes are built. Bevy draws its fallback until the bytes are there.
#[test]
fn a_material_can_reference_an_image_that_is_still_loading() {
    let root = asset_root("material");
    let mut world = with_assets_at(&root);

    let image = world.load_image("textures/checker.png").unwrap();
    let spec = crate::asset::MaterialSpec { base_color_texture: image, ..Default::default() };

    let material = world.create_material(&spec).unwrap();
    assert_eq!(material, crate::asset::AssetKind::Material.first());
}

/// A material given an id that names nothing is refused rather than quietly untextured.
#[test]
fn a_material_with_an_unknown_texture_is_refused() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    let spec = crate::asset::MaterialSpec { base_color_texture: 9_999_999, ..Default::default() };

    assert!(matches!(world.create_material(&spec), Err(AbyssError::AssetNotFound(_))));
}

/// A path that would leave the asset root is refused at the boundary.
#[test]
fn a_load_cannot_escape_the_asset_root() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    assert!(matches!(
        world.load_image("../../../etc/passwd"),
        Err(AbyssError::InvalidAssetPath(_))
    ));
}

/// Ids are per kind and per world, and they are dense.
#[test]
fn asset_ids_count_up_from_zero_within_their_own_kind() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    let (positions, indices) = triangle();
    let first = world.create_mesh(&mesh_data(&positions, &indices)).unwrap();
    let second = world.create_mesh(&mesh_data(&positions, &indices)).unwrap();
    let material = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();

    let meshes = crate::asset::AssetKind::Mesh.first();
    assert_eq!((first, second), (meshes, meshes + 1));
    assert_eq!(
        material,
        crate::asset::AssetKind::Material.first(),
        "meshes and materials number themselves separately",
    );

    // And the kinds are what keeps the two apart: a material id must not resolve as a mesh,
    // or a caller could pass one where the other goes and have it quietly work.
    assert!(world.assets().mesh(material).is_err());
    assert!(world.assets().material(first).is_err());
}

/// Vertex data that could not describe a mesh is refused at the boundary rather than by wgpu.
#[test]
fn mesh_data_is_checked_before_it_reaches_the_gpu() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    let (positions, _) = triangle();
    let past_the_end = [0u32, 1, 9];

    assert!(matches!(
        world.create_mesh(&mesh_data(&positions, &past_the_end)),
        Err(AbyssError::InvalidMesh(_)),
    ));
    assert_eq!(world.assets().mesh_count(), 0, "a rejected mesh must not take an id");
}

/// The end-to-end claim: a number crosses, and an entity ends up carrying a real handle.
#[test]
fn a_command_gives_an_entity_a_mesh_by_id() {
    use crate::command::{CommandHeader, apply};

    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    let (positions, indices) = triangle();
    let mesh = world.create_mesh(&mesh_data(&positions, &indices)).unwrap();
    let material = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();

    let transform = world.engine_component("Transform").unwrap().id;
    let entities = world.spawn_batch(&[transform], 2).unwrap();

    let mut data = Vec::new();
    for entity in &entities {
        data.extend_from_slice(&entity.to_bits().to_ne_bytes());
    }
    data.extend_from_slice(&mesh.to_ne_bytes());
    data.extend_from_slice(&mesh.to_ne_bytes());
    data.extend_from_slice(&material.to_ne_bytes());
    data.extend_from_slice(&material.to_ne_bytes());

    let headers = [CommandHeader { kind: 6, archetype: 0, count: 2, data_offset: 0 }];
    // SAFETY: the payload holds two entity ids, then two mesh ids and two material ids.
    let outcome = unsafe { apply(&mut world, &headers, data.as_ptr(), data.len()) }.unwrap();

    assert_eq!(outcome.added, 2);
    assert_eq!(world.mesh_of(entities[0]), Some((mesh, material)));
    assert_eq!(world.mesh_of(entities[1]), Some((mesh, material)));

    // The component really is Bevy's own, carrying a real handle rather than a number the
    // engine reinterpreted. That is the thing the whole mechanism exists to arrange.
    let stored = world.bevy_world().get::<bevy_mesh::Mesh3d>(entities[0]).unwrap();
    assert_eq!(stored.0, world.assets().mesh(mesh).unwrap());
}

/// An asset id naming nothing is the caller's mistake, so it fails rather than being skipped.
///
/// Deliberately unlike a dead entity, which is skipped: the caller did not choose when an
/// entity died, and did choose which id to pass.
#[test]
fn an_unknown_asset_id_is_an_error_rather_than_a_skip() {
    use crate::command::{CommandHeader, apply};

    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    let entity = world.spawn_batch(&[world.engine_component("Transform").unwrap().id], 1);
    let entity = entity.unwrap()[0];

    let mut data = entity.to_bits().to_ne_bytes().to_vec();
    data.extend_from_slice(&7u64.to_ne_bytes());
    data.extend_from_slice(&0u64.to_ne_bytes());

    let headers = [CommandHeader { kind: 6, archetype: 0, count: 1, data_offset: 0 }];
    // SAFETY: the payload holds one entity id, one mesh id and one material id.
    let result = unsafe { apply(&mut world, &headers, data.as_ptr(), data.len()) };

    assert!(matches!(result, Err(AbyssError::AssetNotFound(7))));

    // The registry survived the failure, which is what the take-and-restore is for.
    assert_eq!(world.assets().mesh_count(), 0);
}

/// Giving an entity a mesh gives it a transform too, because Bevy's `Mesh3d` requires one.
///
/// Worth a test rather than a comment: it means an entity spawned with nothing but a marker
/// component is still positioned and still propagated once something draws it, and nothing in
/// this repository arranges that.
#[test]
fn attaching_a_mesh_brings_a_transform_with_it() {
    use crate::command::{CommandHeader, apply};

    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    let (positions, indices) = triangle();
    let mesh = world.create_mesh(&mesh_data(&positions, &indices)).unwrap();
    let material = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();

    let marker = world.register_component(&ComponentSpec::new("Marker", 4, 4)).unwrap();
    let entity = world.spawn_batch(&[marker], 1).unwrap()[0];
    assert!(world.bevy_world().get::<crate::engine::Transform>(entity).is_none());

    let mut data = entity.to_bits().to_ne_bytes().to_vec();
    data.extend_from_slice(&mesh.to_ne_bytes());
    data.extend_from_slice(&material.to_ne_bytes());

    let headers = [CommandHeader { kind: 6, archetype: 0, count: 1, data_offset: 0 }];
    // SAFETY: the payload holds one entity id, one mesh id and one material id.
    unsafe { apply(&mut world, &headers, data.as_ptr(), data.len()) }.unwrap();

    assert!(world.bevy_world().get::<crate::engine::Transform>(entity).is_some());
    assert!(world.bevy_world().get::<crate::engine::GlobalTransform>(entity).is_some());
}

/// An entity that died earlier in the same buffer is skipped, like every other command.
#[test]
fn giving_a_mesh_to_a_dead_entity_is_skipped() {
    use crate::command::{CommandHeader, apply};

    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    let (positions, indices) = triangle();
    let mesh = world.create_mesh(&mesh_data(&positions, &indices)).unwrap();
    let material = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();

    let transform = world.engine_component("Transform").unwrap().id;
    let entity = world.spawn_batch(&[transform], 1).unwrap()[0];
    world.bevy_world_mut().despawn(entity);

    let mut data = entity.to_bits().to_ne_bytes().to_vec();
    data.extend_from_slice(&mesh.to_ne_bytes());
    data.extend_from_slice(&material.to_ne_bytes());

    let headers = [CommandHeader { kind: 6, archetype: 0, count: 1, data_offset: 0 }];
    // SAFETY: the payload holds one entity id, one mesh id and one material id.
    let outcome = unsafe { apply(&mut world, &headers, data.as_ptr(), data.len()) }.unwrap();

    assert_eq!(outcome.added, 0);
}

/// Gives `entities` the meshes and materials beside them, as one `SetMesh` command.
fn give_meshes(
    world: &mut AbyssWorld,
    entities: &[Entity],
    meshes: &[u64],
    materials: &[u64],
) -> AbyssResult<u32> {
    use crate::command::{CommandHeader, apply};

    let mut data = Vec::new();
    for entity in entities {
        data.extend_from_slice(&entity.to_bits().to_ne_bytes());
    }

    for id in meshes.iter().chain(materials) {
        data.extend_from_slice(&id.to_ne_bytes());
    }

    let count = u32::try_from(entities.len()).unwrap();
    let headers = [CommandHeader { kind: 6, archetype: 0, count, data_offset: 0 }];
    // SAFETY: the payload holds `count` entity ids, then as many mesh ids and material ids.
    unsafe { apply(world, &headers, data.as_ptr(), data.len()) }.map(|outcome| outcome.added)
}

/// An entity given a mesh keeps a visibility it has - a scene that saved it hidden set that
/// before its mesh came - and one with none is given the one that draws it.
#[test]
fn a_mesh_given_to_a_hidden_entity_leaves_it_hidden() {
    use bevy_camera::visibility::Visibility;

    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let (positions, indices) = triangle();
    let mesh = world.create_mesh(&mesh_data(&positions, &indices)).unwrap();
    let material = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();

    let transform = world.engine_component("Transform").unwrap().id;
    let entities = world.spawn_batch(&[transform], 2).unwrap();
    world.bevy_world_mut().entity_mut(entities[0]).insert(Visibility::Hidden);

    let given = give_meshes(&mut world, &entities, &[mesh, mesh], &[material, material]);

    assert_eq!(given.unwrap(), 2);
    assert_eq!(world.bevy_world().get::<Visibility>(entities[0]), Some(&Visibility::Hidden));
    assert_eq!(world.bevy_world().get::<Visibility>(entities[1]), Some(&Visibility::Inherited));
    assert_eq!(world.mesh_of(entities[0]), Some((mesh, material)));
}

/// Entities given different meshes in one command are each given their own, and one named
/// twice is given what it is named with last, as one at a time would leave it.
#[test]
fn entities_given_different_meshes_are_each_given_their_own() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let (positions, indices) = triangle();
    let first = world.create_mesh(&mesh_data(&positions, &indices)).unwrap();
    let second = world.create_mesh(&mesh_data(&positions, &indices)).unwrap();
    let red = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();
    let blue = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();

    let transform = world.engine_component("Transform").unwrap().id;
    let entities = world.spawn_batch(&[transform], 3).unwrap();
    // The first named last with what the second was named with before it, whose batch comes first.
    let named = [entities[1], entities[0], entities[2], entities[0]];

    let given =
        give_meshes(&mut world, &named, &[second, first, first, second], &[blue, red, red, blue]);

    assert_eq!(given.unwrap(), 3);
    assert_eq!(world.mesh_of(entities[0]), Some((second, blue)));
    assert_eq!(world.mesh_of(entities[1]), Some((second, blue)));
    assert_eq!(world.mesh_of(entities[2]), Some((first, red)));
}

/// One id naming nothing gives nothing, to any entity of the command.
#[test]
fn one_unknown_asset_id_gives_no_entity_a_mesh() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let (positions, indices) = triangle();
    let mesh = world.create_mesh(&mesh_data(&positions, &indices)).unwrap();
    let material = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();

    let transform = world.engine_component("Transform").unwrap().id;
    let entities = world.spawn_batch(&[transform], 2).unwrap();

    let given = give_meshes(&mut world, &entities, &[mesh, 7], &[material, material]);

    assert!(matches!(given, Err(AbyssError::AssetNotFound(7))));
    assert_eq!(world.mesh_of(entities[0]), None);
}

/// A payload that does not hold what its header claims is rejected before anything applies.
#[test]
fn a_truncated_set_mesh_payload_is_rejected() {
    use crate::command::{CommandHeader, apply};

    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();

    // One entity id and nothing else: the two asset ids are missing.
    let data = 0u64.to_ne_bytes().to_vec();
    let headers = [CommandHeader { kind: 6, archetype: 0, count: 1, data_offset: 0 }];
    // SAFETY: `data` is readable for its own length, which is what `apply` is told.
    let result = unsafe { apply(&mut world, &headers, data.as_ptr(), data.len()) };

    assert!(matches!(result, Err(AbyssError::CommandOutOfBounds { .. })));
}
/// The end-to-end claim: a hierarchy built through commands, propagated by Bevy's own systems
/// inside a Bevy frame, read back through the same world C# reads.
///
/// The frame is the part worth noticing: propagation is Bevy's `PostUpdate`, so what runs it is
/// [`AbyssWorld::update_bevy`] rather than anything in the managed schedule.
#[test]
fn propagation_composes_a_hierarchy_inside_a_bevy_frame() {
    use crate::command::{CommandHeader, apply};
    use crate::engine::{GlobalTransform, Transform};
    use bevy_math::Vec3;

    let mut world = AbyssWorld::new();
    let transform = world.engine_component("Transform").unwrap().id;
    let global = world.engine_component("GlobalTransform").unwrap().id;

    let entities = world.spawn_batch(&[transform, global], 2).unwrap();
    let (parent, child) = (entities[0], entities[1]);

    // Spawned zeroed, which for a transform is degenerate rather than neutral - the sharp
    // edge the engine module documents. Both get real values here.
    *world.bevy_world_mut().get_mut::<Transform>(parent).unwrap() =
        Transform::from_xyz(10.0, 0.0, 0.0).with_scale(Vec3::splat(2.0));
    *world.bevy_world_mut().get_mut::<Transform>(child).unwrap() =
        Transform::from_xyz(1.0, 0.0, 0.0);

    let mut data = child.to_bits().to_ne_bytes().to_vec();
    data.extend_from_slice(&parent.to_bits().to_ne_bytes());
    let headers = [CommandHeader { kind: 4, archetype: 0, count: 1, data_offset: 0 }];
    // SAFETY: the payload holds one child id followed by one parent id.
    unsafe { apply(&mut world, &headers, data.as_ptr(), data.len()) }.unwrap();

    assert!(world.update_bevy().unwrap());

    let parent_global = *world.bevy_world().get::<GlobalTransform>(parent).unwrap();
    assert_eq!(parent_global.translation(), Vec3::new(10.0, 0.0, 0.0));
    assert_eq!(parent_global.scale(), Vec3::splat(2.0));

    // The child's one-unit offset is scaled by the parent's two and added to its position.
    let child_global = *world.bevy_world().get::<GlobalTransform>(child).unwrap();
    assert_eq!(child_global.translation(), Vec3::new(12.0, 0.0, 0.0));
    assert_eq!(child_global.scale(), Vec3::splat(2.0));
}

/// Change detection: an untouched subtree is not recomputed, and a moved ancestor still moves
/// everything below it even though those entities did not change themselves.
///
/// This is upstream's behavior now rather than this repository's, and it is tested anyway.
/// The engine's documented numbers depend on it, and a Bevy upgrade that changed it would be
/// a performance regression nothing else here would notice.
#[test]
fn propagation_recomputes_only_what_moved() {
    use crate::command::{CommandHeader, apply};
    use crate::engine::{GlobalTransform, Transform};
    use bevy_math::Vec3;

    let mut world = AbyssWorld::new();
    let transform = world.engine_component("Transform").unwrap().id;
    let global = world.engine_component("GlobalTransform").unwrap().id;

    let entities = world.spawn_batch(&[transform, global], 3).unwrap();
    let (parent, child, loner) = (entities[0], entities[1], entities[2]);

    for entity in entities.iter() {
        *world.bevy_world_mut().get_mut::<Transform>(*entity).unwrap() = Transform::IDENTITY;
    }

    let mut data = child.to_bits().to_ne_bytes().to_vec();
    data.extend_from_slice(&parent.to_bits().to_ne_bytes());
    let headers = [CommandHeader { kind: 4, archetype: 0, count: 1, data_offset: 0 }];
    // SAFETY: the payload holds one child id followed by one parent id.
    unsafe { apply(&mut world, &headers, data.as_ptr(), data.len()) }.unwrap();

    assert!(world.update_bevy().unwrap());

    // Poisoning the outputs is what makes "was it recomputed" observable: a run that skips an
    // entity leaves the poison in place, and one that recomputes overwrites it. Writing
    // `GlobalTransform` says nothing about whether `Transform` changed, so it does not
    // disturb what propagation is deciding on.
    let poison = GlobalTransform::from_translation(Vec3::splat(-99.0));
    let poison_all = |world: &mut AbyssWorld| {
        for entity in [parent, child, loner] {
            *world.bevy_world_mut().get_mut::<GlobalTransform>(entity).unwrap() = poison;
        }
    };
    let translation_of = |world: &AbyssWorld, entity| {
        world.bevy_world().get::<GlobalTransform>(entity).unwrap().translation()
    };

    // Everything settles on the first frame, so a second changes nothing.
    poison_all(&mut world);
    assert!(world.update_bevy().unwrap());

    assert_eq!(translation_of(&world, parent), poison.translation(), "a still scene is skipped");
    assert_eq!(translation_of(&world, child), poison.translation());
    assert_eq!(translation_of(&world, loner), poison.translation());

    // Move the parent. Nothing touched the child's own transform, but its world position
    // depends on one that moved, so it has to be recomputed and the bystander must not be.
    poison_all(&mut world);
    world.bevy_world_mut().get_mut::<Transform>(parent).unwrap().translation =
        Vec3::new(5.0, 0.0, 0.0);
    assert!(world.update_bevy().unwrap());

    assert_eq!(translation_of(&world, parent), Vec3::new(5.0, 0.0, 0.0));
    assert_eq!(
        translation_of(&world, child),
        Vec3::new(5.0, 0.0, 0.0),
        "dirtiness has to flow down the tree",
    );
    assert_eq!(
        translation_of(&world, loner),
        poison.translation(),
        "an unrelated entity must be left alone",
    );
}

/// Re-parenting moves an entity without touching its local transform, so nothing propagation
/// reads from the transform itself would say anything happened.
///
/// Bevy's `mark_dirty_trees` watches `Changed<ChildOf>` and `RemovedComponents<ChildOf>`, and the
/// engine's parenting goes through `ChildOf`, so nothing marks the child by hand.
#[test]
fn re_parenting_recomputes_the_subtree() {
    use crate::command::{CommandHeader, apply};
    use crate::engine::{GlobalTransform, Transform};
    use bevy_math::Vec3;

    let mut world = AbyssWorld::new();
    let transform = world.engine_component("Transform").unwrap().id;
    let global = world.engine_component("GlobalTransform").unwrap().id;

    let entities = world.spawn_batch(&[transform, global], 3).unwrap();
    let (first, second, child) = (entities[0], entities[1], entities[2]);

    *world.bevy_world_mut().get_mut::<Transform>(first).unwrap() =
        Transform::from_xyz(10.0, 0.0, 0.0);
    *world.bevy_world_mut().get_mut::<Transform>(second).unwrap() =
        Transform::from_xyz(-10.0, 0.0, 0.0);
    *world.bevy_world_mut().get_mut::<Transform>(child).unwrap() = Transform::IDENTITY;

    let attach = |world: &mut AbyssWorld, parent: Entity| {
        let mut data = child.to_bits().to_ne_bytes().to_vec();
        data.extend_from_slice(&parent.to_bits().to_ne_bytes());
        let headers = [CommandHeader { kind: 4, archetype: 0, count: 1, data_offset: 0 }];
        // SAFETY: the payload holds one child id followed by one parent id.
        unsafe { apply(world, &headers, data.as_ptr(), data.len()) }.unwrap();
    };

    attach(&mut world, first);
    assert!(world.update_bevy().unwrap());
    assert_eq!(
        world.bevy_world().get::<GlobalTransform>(child).unwrap().translation(),
        Vec3::new(10.0, 0.0, 0.0),
    );

    // Nothing about the child's own transform changes here - only which tree it is in.
    attach(&mut world, second);
    assert!(world.update_bevy().unwrap());

    assert_eq!(
        world.bevy_world().get::<GlobalTransform>(child).unwrap().translation(),
        Vec3::new(-10.0, 0.0, 0.0),
        "a re-parented entity must be recomputed even though its local transform is the same",
    );
}

/// Detaching is the other direction, and the one that needs `RemovedComponents`.
#[test]
fn detaching_recomputes_the_entity() {
    use crate::command::{CommandHeader, apply};
    use crate::engine::{GlobalTransform, Transform};
    use bevy_math::Vec3;

    let mut world = AbyssWorld::new();
    let transform = world.engine_component("Transform").unwrap().id;
    let global = world.engine_component("GlobalTransform").unwrap().id;

    let entities = world.spawn_batch(&[transform, global], 2).unwrap();
    let (parent, child) = (entities[0], entities[1]);

    *world.bevy_world_mut().get_mut::<Transform>(parent).unwrap() =
        Transform::from_xyz(100.0, 0.0, 0.0);
    *world.bevy_world_mut().get_mut::<Transform>(child).unwrap() =
        Transform::from_xyz(1.0, 0.0, 0.0);

    let mut data = child.to_bits().to_ne_bytes().to_vec();
    data.extend_from_slice(&parent.to_bits().to_ne_bytes());
    let set = [CommandHeader { kind: 4, archetype: 0, count: 1, data_offset: 0 }];
    // SAFETY: the payload holds one child id followed by one parent id.
    unsafe { apply(&mut world, &set, data.as_ptr(), data.len()) }.unwrap();

    assert!(world.update_bevy().unwrap());
    assert_eq!(
        world.bevy_world().get::<GlobalTransform>(child).unwrap().translation(),
        Vec3::new(101.0, 0.0, 0.0),
    );

    let detach = child.to_bits().to_ne_bytes().to_vec();
    let clear = [CommandHeader { kind: 5, archetype: 0, count: 1, data_offset: 0 }];
    // SAFETY: the payload holds one packed entity id.
    unsafe { apply(&mut world, &clear, detach.as_ptr(), detach.len()) }.unwrap();
    assert!(world.update_bevy().unwrap());

    assert_eq!(
        world.bevy_world().get::<GlobalTransform>(child).unwrap().translation(),
        Vec3::new(1.0, 0.0, 0.0),
        "a detached entity is its own root again",
    );
}

/// The optional in-schedule resolve answers the question a `PostUpdate` pass cannot: what is
/// this entity's world position *now*, part way through my own frame.
///
/// It is the difference between a C# system reading a world transform its neighbor just
/// caused and reading last frame's. Nothing else in the engine can produce that answer,
/// because the guaranteed pass happens after the managed schedule by construction.
#[test]
fn the_in_schedule_resolve_answers_before_a_bevy_frame_would() {
    use crate::command::{CommandHeader, apply};
    use crate::engine::{GlobalTransform, Transform};
    use bevy_math::Vec3;

    let mut world = AbyssWorld::new();
    let transform = world.engine_component("Transform").unwrap().id;
    let global = world.engine_component("GlobalTransform").unwrap().id;

    let entities = world.spawn_batch(&[transform, global], 2).unwrap();
    let (parent, child) = (entities[0], entities[1]);

    *world.bevy_world_mut().get_mut::<Transform>(parent).unwrap() =
        Transform::from_xyz(7.0, 0.0, 0.0);
    *world.bevy_world_mut().get_mut::<Transform>(child).unwrap() =
        Transform::from_xyz(1.0, 0.0, 0.0);

    let mut data = child.to_bits().to_ne_bytes().to_vec();
    data.extend_from_slice(&parent.to_bits().to_ne_bytes());
    let headers = [CommandHeader { kind: 4, archetype: 0, count: 1, data_offset: 0 }];
    // SAFETY: the payload holds one child id followed by one parent id.
    unsafe { apply(&mut world, &headers, data.as_ptr(), data.len()) }.unwrap();

    // No Bevy frame has run, so nothing has propagated anything yet.
    assert_eq!(world.bevy_world().get::<GlobalTransform>(child).unwrap().translation(), Vec3::ZERO,);

    let id = world.system_by_name(engine::RESOLVE_TRANSFORMS).unwrap();
    world.run_bevy_system(id).unwrap();

    assert_eq!(
        world.bevy_world().get::<GlobalTransform>(child).unwrap().translation(),
        Vec3::new(8.0, 0.0, 0.0),
        "the resolve has to compose the hierarchy, not merely copy the local transform",
    );
}

/// Its access is precise rather than "the whole world", which is what keeps a schedule that
/// uses it from serializing against systems that have nothing to do with transforms.
///
/// That is not automatic: the obvious way to run three chained upstream systems from one
/// hosted entry is an exclusive system, and an exclusive system declares that it touches
/// everything. Picking the single-system form is what bought this.
#[test]
fn the_in_schedule_resolve_declares_what_it_touches() {
    let mut world = AbyssWorld::new();
    let transform = world.engine_component("Transform").unwrap().id;
    let health = world.register_component(&ComponentSpec::new("Health", 8, 4)).unwrap();

    let resolve = world.system_by_name(engine::RESOLVE_TRANSFORMS).unwrap();

    let animator = world
        .register_system(&SystemSpec::new("Animate", vec![QueryTerm::write(transform)], vec![]))
        .unwrap();
    let regen = world
        .register_system(&SystemSpec::new("Regen", vec![QueryTerm::write(health)], vec![]))
        .unwrap();

    assert!(
        !world.systems().are_compatible(resolve, animator).unwrap(),
        "a script writing Transform must not overlap a system that reads it",
    );
    assert!(
        world.systems().are_compatible(resolve, regen).unwrap(),
        "a script touching neither transform must be free to overlap",
    );
}

/// A hosted Bevy system's declared access is Bevy's own, so a C# system is judged against it
/// by the ordinary rule.
///
/// The system hosted here is upstream's `sync_simple_transforms`, which reads `Transform` and
/// writes `GlobalTransform`. Nothing in the engine schedules it - propagation is `PostUpdate`
/// now - and that is exactly what makes it a good subject: a real Bevy system with real
/// parameters that this repository did not write, which is the case the hosted path exists
/// for.
#[test]
fn a_hosted_bevy_system_conflicts_with_c_sharp_systems_by_the_same_rule() {
    let mut world = AbyssWorld::new();
    let transform = world.engine_component("Transform").unwrap().id;
    let health = world.register_component(&ComponentSpec::new("Health", 8, 4)).unwrap();

    let sync =
        world.register_bevy_system("SyncSimple", bevy_transform::systems::sync_simple_transforms);

    let animator = world
        .register_system(&SystemSpec::new("Animate", vec![QueryTerm::write(transform)], vec![]))
        .unwrap();
    let regen = world
        .register_system(&SystemSpec::new("Regen", vec![QueryTerm::write(health)], vec![]))
        .unwrap();

    assert!(
        !world.systems().are_compatible(sync, animator).unwrap(),
        "a script writing Transform must not overlap a system that reads it",
    );
    assert!(
        world.systems().are_compatible(sync, regen).unwrap(),
        "a script touching neither transform must be free to overlap",
    );
}

/// Ids come from one space, so a schedule mixing both kinds can address them uniformly.
#[test]
fn both_kinds_share_one_id_space() {
    let mut world = AbyssWorld::new();
    let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
    let position_id = ComponentId::new(position as usize);

    let first = world
        .register_system(&SystemSpec::new("A", vec![QueryTerm::read(position)], vec![]))
        .unwrap();
    let second = world.register_bevy_system(
        "B",
        (QueryParamBuilder::new::<FilteredEntityMut, ()>(move |builder| {
            builder.ref_id(position_id);
        }),)
            .build_system(|_: Query<FilteredEntityMut>| {}),
    );
    let third = world
        .register_system(&SystemSpec::new("C", vec![QueryTerm::read(position)], vec![]))
        .unwrap();

    // Consecutive, whichever kind each one is. The absolute values depend on how many systems
    // the engine registered first, which is not something a caller should have to know.
    assert_eq!(second, first + 1);
    assert_eq!(third, second + 1);
    assert_eq!(world.systems().get(second).unwrap().name(), "B");

    world.clear_systems();

    assert!(
        world.system_by_name(engine::RESOLVE_TRANSFORMS).is_ok(),
        "a hot reload must not take the engine's own systems with it",
    );
    assert!(!world.is_bevy_system(second), "the caller's systems are gone");
    assert_eq!(
        world
            .register_system(&SystemSpec::new("D", vec![QueryTerm::read(position)], vec![]))
            .unwrap(),
        first,
        "ids restart where the caller's first one was, because the engine re-registers first",
    );
}
/// What an editor does at Stop: the systems from before Play keep their ids, and the game's go.
#[test]
fn clearing_after_a_count_keeps_the_systems_before_it() {
    let mut world = AbyssWorld::new();
    let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
    let spec = |name: &str| SystemSpec::new(name, vec![QueryTerm::read(position)], vec![]);

    let always = world.register_system(&spec("Always")).unwrap();
    let mark = world.systems().len() as u32;
    let hosted = world.register_bevy_system("Playing", |_: Query<Entity>| {});
    world.register_system(&spec("Also playing")).unwrap();

    world.clear_systems_after(mark);

    assert_eq!(world.systems().len() as u32, mark);
    assert_eq!(world.systems().get(always).unwrap().name(), "Always");
    assert!(!world.is_bevy_system(hosted), "a hosted system goes with its id");
    assert_eq!(
        world.register_system(&spec("Next")).unwrap(),
        mark,
        "the next id is the first one that went",
    );

    world.clear_systems_after(0);

    assert!(world.system_by_name(engine::RESOLVE_TRANSFORMS).is_ok(), "the engine's stay");
    assert!(world.system_by_name("Always").is_err());
}

/// What is typed while an editor's Game panel does not have the keyboard reaches the editor's own
/// fields and not the game, and is let go of rather than kept for the game; typed while the panel
/// has it, it reaches both, each reading every character once. Keys the same.
#[test]
fn a_game_is_typed_nothing_while_its_editor_has_the_keyboard() {
    use bevy_input::ButtonState;
    use bevy_input::keyboard::{KeyCode, KeyboardInput};

    let mut world = AbyssWorld::new();
    let typed = |world: &mut AbyssWorld, text: &str, code: KeyCode| {
        let bevy = world.bevy_world_mut();
        if !bevy.contains_resource::<bevy_ecs::message::Messages<KeyboardInput>>() {
            bevy.insert_resource(bevy_ecs::message::Messages::<KeyboardInput>::default());
        }
        let window = bevy.spawn_empty().id();
        bevy.resource_mut::<bevy_ecs::message::Messages<KeyboardInput>>().write(KeyboardInput {
            key_code: code,
            logical_key: bevy_input::keyboard::Key::Character(text.into()),
            state: ButtonState::Pressed,
            text: Some(text.into()),
            repeat: false,
            window,
        });
    };

    world.set_input_gate(false, true, false, None).unwrap();
    typed(&mut world, "a", KeyCode::KeyA);
    assert!(world.read_text().is_empty(), "the game is typed nothing");
    assert!(world.read_keys().is_empty());
    assert_eq!(world.read_window_text(), [u32::from('a')]);
    assert_eq!(world.read_window_keys().len(), 1);

    world.set_input_gate(true, true, false, None).unwrap();
    typed(&mut world, "b", KeyCode::KeyB);
    assert_eq!(world.read_text(), [u32::from('b')], "and what it was not typed is not kept for it");
    assert_eq!(world.read_keys().len(), 1);
    assert_eq!(world.read_window_text(), [u32::from('b')]);
    assert_eq!(world.read_window_keys().len(), 1);
}

/// A linear color as a spec says it: in sRGB.
fn srgb([red, green, blue, alpha]: [f32; 4]) -> [f32; 4] {
    use crate::material_values::linear_to_srgb;
    [linear_to_srgb(red), linear_to_srgb(green), linear_to_srgb(blue), alpha]
}

/// A spec's sRGB color as Bevy's material holds it: linear.
fn drawn_as(red: f32, green: f32, blue: f32, alpha: f32) -> bevy_color::Color {
    use crate::material_values::srgb_to_linear;
    bevy_color::Color::linear_rgba(
        srgb_to_linear(red),
        srgb_to_linear(green),
        srgb_to_linear(blue),
        alpha,
    )
}

/// Asserts that Bevy draws `color` as `linear`, to within what a trip through sRGB leaves.
fn near_linear(color: bevy_color::Color, linear: [f32; 4]) {
    use bevy_color::ColorToComponents;
    let drawn = color.to_linear().to_f32_array();
    assert!(
        drawn.iter().zip(linear).all(|(drawn, want)| (drawn - want).abs() < 1e-5),
        "{drawn:?} is not {linear:?}"
    );
}
