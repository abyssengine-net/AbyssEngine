//! Written against the library the editor loads, which every entry point does what it says in.

use super::*;

/// A world's setup with assets, from `root` or Bevy's default when it is null, and nothing
/// else.
fn assets_at(root: *const c_char) -> AbyssWorldSetup {
    AbyssWorldSetup {
        title: ptr::null(),
        asset_root: root,
        clear_color: [0.0; 4],
        parts: ABYSS_SETUP_ASSETS,
        width: 0,
        height: 0,
        x: 0,
        y: 0,
        camera_msaa: 0,
    }
}

/// A move in the hierarchy crosses the boundary: where the entity was comes back, the rows say
/// each entity's place among its siblings, a load's entities are put after the rest, a set of
/// entities sorts as a hierarchy lists them, and a place one cannot go is refused by its code.
#[test]
fn a_move_in_the_hierarchy_crosses_the_abi() {
    use abyss_core::engine::Transform;
    use bevy_ecs::entity::Entity;
    use bevy_ecs::hierarchy::ChildOf;

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);

        let bevy = (*world).world.bevy_world_mut();
        let a = bevy.spawn(Transform::from_xyz(1.0, 0.0, 0.0)).id();
        let b = bevy.spawn(Transform::IDENTITY).id();
        let c = bevy.spawn((Transform::IDENTITY, ChildOf(a))).id();
        let [a, b, c] = [a, b, c].map(bevy_ecs::entity::Entity::to_bits);

        let (mut parent, mut before) = (u64::MAX, u64::MAX);
        assert_eq!(abyss_entity_place(world, c, 0, a, 1, &mut parent, &mut before), ABYSS_OK);
        assert_eq!((parent, before), (a, 0), "under a, and last there");
        let moved = (*world).world.bevy_world().get::<Transform>(Entity::from_bits(c)).copied();
        assert_eq!(moved.map(|moved| moved.translation.x), Some(1.0), "where it was in the world");

        let order = |world: *mut AbyssWorldHandle| {
            let (mut written, mut total) = (0, 0);
            abyss_world_entities(world, 0, ptr::null_mut(), 0, &mut written, &mut total);
            let mut page = vec![abyss_core::inspect::EntityRow::default(); total as usize];
            abyss_world_entities(world, 0, page.as_mut_ptr(), total, &mut written, &mut total);
            [a, b, c].map(|entity| page.iter().find(|row| row.bits == entity).unwrap().order)
        };
        assert_eq!(order(world), [1, 2, 0]);

        assert_eq!(abyss_entities_order_roots(world, [a, c].as_ptr(), 2), ABYSS_OK);
        assert_eq!(order(world), [1, 0, 2]);

        let mut listed = [c, b, a];
        assert_eq!(abyss_entities_sort_as_hierarchy(world, listed.as_mut_ptr(), 3), ABYSS_OK);
        assert_eq!(listed, [b, a, c]);

        assert_eq!(abyss_entity_place(world, a, a, 0, 1, &mut parent, &mut before), -62);
        assert_eq!(
            abyss_entity_place(world, a, 0, 0, 1, ptr::null_mut(), &mut before),
            AbyssError::NullArgument("").code()
        );

        abyss_world_destroy(world);
    }
}

/// A terrain's file crosses the boundary: handed to the world, its heights put in from another
/// tool's file and taken out again, made another size and a layer taken away, each made file
/// kept until the next; and the ground read where the terrain stands. A file not held, a format no
/// number names, a layer past the last and no file at all are refused.
#[test]
fn a_terrain_s_file_crosses_the_abi() {
    use abyss_core::terrain::{Terrain, TerrainData};
    use bevy_math::Vec3;

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);
        let terrain =
            Terrain { size: Vec3::new(128.0, 20.0, 128.0), data: [4, 2], ..Terrain::default() };
        let entity = (*world).world.bevy_world_mut().spawn(terrain).id().to_bits();
        let refused = AbyssError::InvalidTerrain(String::new()).code();
        let mut height = 0.0;
        assert_eq!(abyss_terrains_height_at(world, entity, 0.0, 0.0, 0.0, &mut height), refused);

        let flat = TerrainData::flat(257).unwrap().written();
        assert_eq!(abyss_terrains_hold(world, 4, 2, flat.as_ptr(), flat.len() as u64), ABYSS_OK);
        let mut resolution = 0;
        assert_eq!(abyss_terrains_resolution(world, entity, &mut resolution), ABYSS_OK);
        assert_eq!(resolution, 257);

        // Raw heights 129 a side, all half way up.
        let raw: Vec<u8> = (0..129 * 129).flat_map(|_| 32768u16.to_le_bytes()).collect();
        let (mut made, mut length) = (ptr::null(), 0u64);
        let code = abyss_terrains_with_heights(
            world,
            entity,
            raw.as_ptr(),
            raw.len() as u64,
            1,
            &mut made,
            &mut length,
        );
        assert_eq!(code, ABYSS_OK);
        let written = slice::from_raw_parts(made, length as usize).to_vec();
        let read = TerrainData::read(&written).unwrap();
        assert_eq!(read.resolution(), 129);
        assert!(read.heights().iter().all(|&height| height == 32768));
        assert_eq!(abyss_terrains_hold(world, 4, 2, made, length), ABYSS_OK);

        assert_eq!(abyss_terrains_height_at(world, entity, 3.0, 50.0, -7.0, &mut height), ABYSS_OK);
        assert!((height - 10.0).abs() < 0.01, "{height}");
        let mut normal = [0.0; 3];
        assert_eq!(abyss_terrains_normal_at(world, entity, 0.0, 0.0, 0.0, &mut normal), ABYSS_OK);
        assert_eq!(normal, [0.0, 1.0, 0.0]);
        let mut layer = 9;
        assert_eq!(abyss_terrains_layer_at(world, entity, 0.0, 0.0, 0.0, &mut layer), ABYSS_OK);
        assert_eq!(layer, 0);

        assert_eq!(abyss_terrains_heights(world, entity, 1, &mut made, &mut length), ABYSS_OK);
        assert_eq!(slice::from_raw_parts(made, length as usize), raw.as_slice());
        assert_eq!(abyss_terrains_resampled(world, entity, 513, &mut made, &mut length), ABYSS_OK);
        let larger = TerrainData::read(slice::from_raw_parts(made, length as usize)).unwrap();
        assert_eq!(larger.resolution(), 513);
        assert_eq!(
            abyss_terrains_without_layer(world, entity, 0, &mut made, &mut length),
            ABYSS_OK
        );
        assert!(TerrainData::read(slice::from_raw_parts(made, length as usize)).is_ok());

        assert_eq!(abyss_terrains_heights(world, entity, 7, &mut made, &mut length), refused);
        assert_eq!(abyss_terrains_without_layer(world, entity, 8, &mut made, &mut length), refused);
        assert_eq!(abyss_terrains_resampled(world, entity, 300, &mut made, &mut length), refused);
        assert_eq!(abyss_terrains_hold(world, 0, 0, flat.as_ptr(), flat.len() as u64), refused);

        abyss_world_destroy(world);
    }
}

/// A terrain's ground crosses the boundary: its version, kept while nothing changes and newer as
/// its file is held anew, its samples a side, its size and its heights, row by row from its corner
/// toward -X and -Z. A file not held, and nowhere to write, are refused.
#[test]
fn a_terrain_s_ground_crosses_the_abi() {
    use abyss_core::terrain::{Terrain, TerrainData};
    use bevy_math::Vec3;

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);
        let terrain =
            Terrain { size: Vec3::new(64.0, 20.0, 32.0), data: [4, 2], ..Terrain::default() };
        let entity = (*world).world.bevy_world_mut().spawn(terrain).id().to_bits();
        let refused = AbyssError::InvalidTerrain(String::new()).code();
        let mut version = 0;
        assert_eq!(abyss_terrains_ground_version(world, entity, &mut version), refused);

        // One sample raised, 5 along X and 3 along Z.
        let mut heights = vec![0u16; 129 * 129];
        heights[129 * 3 + 5] = 40000;
        let mut first_layer = [0; 8];
        first_layer[0] = 255;
        let data = TerrainData::new(129, heights.clone(), vec![first_layer; 129 * 129]).unwrap();
        let written = data.written();
        let hold = || abyss_terrains_hold(world, 4, 2, written.as_ptr(), written.len() as u64);
        assert_eq!(hold(), ABYSS_OK);
        assert_eq!(abyss_terrains_ground_version(world, entity, &mut version), ABYSS_OK);
        assert_ne!(version, 0);

        let (mut read, mut resolution, mut size, mut first) = (0, 0, [0.0; 3], ptr::null());
        let code =
            abyss_terrains_ground(world, entity, &mut read, &mut resolution, &mut size, &mut first);
        assert_eq!(code, ABYSS_OK);
        assert_eq!((read, resolution, size), (version, 129, [64.0, 20.0, 32.0]));
        assert_eq!(slice::from_raw_parts(first, 129 * 129), heights.as_slice());

        let mut again = 0;
        assert_eq!(abyss_terrains_ground_version(world, entity, &mut again), ABYSS_OK);
        assert_eq!(again, version, "nothing changed");
        assert_eq!(hold(), ABYSS_OK);
        assert_eq!(abyss_terrains_ground_version(world, entity, &mut again), ABYSS_OK);
        assert!(again > version, "held anew");

        let code = abyss_terrains_ground(
            world,
            entity,
            ptr::null_mut(),
            &mut resolution,
            &mut size,
            &mut first,
        );
        assert_eq!(code, AbyssError::NullArgument("").code());

        abyss_world_destroy(world);
    }
}

/// A brush's stroke crosses the boundary, its step by pointer laid out as the C# mirror is: begun,
/// moved and ended as the rectangle it changed, before and after, and the whole file, which put
/// back undo and redo it; one cancelled, and one ended with no step, change nothing; a ray meets
/// the ground it left. A tool no number names, a stroke with none begun, no step and a change
/// that is none are refused.
#[test]
fn a_terrain_s_stroke_crosses_the_abi() {
    use abyss_core::terrain::{Terrain, TerrainData};
    use bevy_math::Vec3;

    assert_eq!(core::mem::size_of::<AbyssTerrainBrush>(), 48);
    assert_eq!(core::mem::offset_of!(AbyssTerrainBrush, to), 12);
    assert_eq!(core::mem::offset_of!(AbyssTerrainBrush, radius), 24);
    assert_eq!(core::mem::offset_of!(AbyssTerrainBrush, layer), 40);
    assert_eq!(core::mem::offset_of!(AbyssTerrainBrush, seconds), 44);

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);
        let terrain =
            Terrain { size: Vec3::new(128.0, 10.0, 128.0), data: [4, 2], ..Terrain::default() };
        let entity = (*world).world.bevy_world_mut().spawn(terrain).id().to_bits();
        // A terrain naming no file is met before anything has read or drawn its flat ground.
        let unnamed = (*world).world.bevy_world_mut().spawn(Terrain::default()).id().to_bits();
        let (mut point, mut hit) = ([1.0; 3], 0);
        let code = abyss_terrains_ray_hit(
            world, unnamed, 0.0, 50.0, 0.0, 0.0, -1.0, 0.0, &mut point, &mut hit,
        );
        assert_eq!((code, hit, point), (ABYSS_OK, 1, [0.0; 3]));
        let flat = TerrainData::flat(129).unwrap();
        let written = flat.written();
        assert_eq!(
            abyss_terrains_hold(world, 4, 2, written.as_ptr(), written.len() as u64),
            ABYSS_OK
        );
        let refused = AbyssError::InvalidTerrain(String::new()).code();
        let brush = AbyssTerrainBrush {
            from: [0.0; 3],
            to: [0.0; 3],
            radius: 16.0,
            strength: 1.0,
            falloff: 0.5,
            height: 0.0,
            layer: 0,
            seconds: 1.0,
        };
        assert_eq!(abyss_terrains_stroke_begin(world, entity, 6), refused);
        assert_eq!(abyss_terrains_stroke(world, entity, &brush), refused, "none begun");

        assert_eq!(abyss_terrains_stroke_begin(world, entity, 0), ABYSS_OK);
        assert_eq!(
            abyss_terrains_stroke(world, entity, ptr::null()),
            AbyssError::NullArgument("").code()
        );
        assert_eq!(abyss_terrains_stroke(world, entity, &brush), ABYSS_OK);
        let (mut made, mut length) = (ptr::null(), 0u64);
        assert_eq!(abyss_terrains_stroke_end(world, entity, &mut made, &mut length), ABYSS_OK);
        let packed = slice::from_raw_parts(made, length as usize).to_vec();
        let part = |at: usize| {
            let size = u64::from_le_bytes(packed[at..at + 8].try_into().unwrap()) as usize;
            (packed[at + 8..at + 8 + size].to_vec(), at + 8 + size)
        };
        let (before, next) = part(0);
        let (after, next) = part(next);
        let raised = TerrainData::read(&packed[next..]).unwrap();
        assert_eq!(raised.height(64, 64), 16384);

        let mut height = 0.0;
        assert_eq!(abyss_terrains_height_at(world, entity, 0.0, 50.0, 0.0, &mut height), ABYSS_OK);
        assert!((height - 2.5).abs() < 0.01, "{height}");
        let (mut point, mut hit) = ([0.0; 3], 9);
        let code = abyss_terrains_ray_hit(
            world, entity, 0.0, 50.0, 0.0, 0.0, -1.0, 0.0, &mut point, &mut hit,
        );
        assert_eq!(code, ABYSS_OK);
        assert_eq!(hit, 1);
        assert!((point[1] - 2.5).abs() < 0.01, "{point:?}");
        let code = abyss_terrains_ray_hit(
            world, entity, 500.0, 50.0, 0.0, 0.0, -1.0, 0.0, &mut point, &mut hit,
        );
        assert_eq!((code, hit), (ABYSS_OK, 0));

        for (given, expected) in [(&before, &flat), (&after, &raised)] {
            let code = abyss_terrains_with_region(
                world,
                4,
                2,
                given.as_ptr(),
                given.len() as u64,
                &mut made,
                &mut length,
            );
            assert_eq!(code, ABYSS_OK);
            let file = slice::from_raw_parts(made, length as usize);
            assert_eq!(&TerrainData::read(file).unwrap(), expected);
        }
        let code = abyss_terrains_with_region(
            world,
            4,
            2,
            c"no".as_ptr().cast(),
            2,
            &mut made,
            &mut length,
        );
        assert_eq!(code, refused);

        assert_eq!(abyss_terrains_stroke_begin(world, entity, 5), ABYSS_OK);
        assert_eq!(
            abyss_terrains_stroke(world, entity, &AbyssTerrainBrush { layer: 3, ..brush }),
            ABYSS_OK
        );
        assert_eq!(abyss_terrains_stroke_cancel(world, entity), ABYSS_OK);
        let mut layer = 9;
        assert_eq!(abyss_terrains_layer_at(world, entity, 0.0, 0.0, 0.0, &mut layer), ABYSS_OK);
        assert_eq!(layer, 0, "the paint cancelled");
        assert_eq!(abyss_terrains_stroke_begin(world, entity, 1), ABYSS_OK);
        assert_eq!(abyss_terrains_stroke_end(world, entity, &mut made, &mut length), ABYSS_OK);
        assert_eq!(length, 0, "no step");

        abyss_world_destroy(world);
    }
}

/// A scene crosses the boundary: made with a name and a path, listed, told apart from an
/// entity in it, read back, renamed as it is saved elsewhere, and unloaded with what is in it.
/// An entity that is not a scene is refused as one.
#[test]
fn a_scene_crosses_the_abi() {
    use abyss_core::engine::Transform;

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);

        let (mut orbit, mut moons) = (0, 0);
        assert_eq!(
            abyss_scene_create(
                world,
                c"orbit".as_ptr(),
                c"scenes/orbit.scene".as_ptr(),
                &mut orbit
            ),
            ABYSS_OK
        );
        assert_eq!(
            abyss_scene_create(world, c"Untitled".as_ptr(), c"".as_ptr(), &mut moons),
            ABYSS_OK
        );
        assert_eq!(
            abyss_scene_create(world, ptr::null(), c"".as_ptr(), &mut moons),
            AbyssError::NullArgument("name").code()
        );

        let bevy = (*world).world.bevy_world_mut();
        let thing = bevy.spawn(Transform::IDENTITY).id();
        let into = bevy_ecs::entity::Entity::from_bits(orbit);
        abyss_core::scene::move_to(bevy, thing, Some(into)).unwrap();
        let thing = thing.to_bits();

        let (mut written, mut total) = (0, 0);
        let mut found = [0_u64; 4];
        assert_eq!(abyss_scenes(world, found.as_mut_ptr(), 4, &mut written, &mut total), ABYSS_OK);
        assert_eq!((written, total, &found[..2]), (2, 2, &[orbit, moons][..]));

        assert_eq!(
            abyss_scene_entities(world, orbit, found.as_mut_ptr(), 4, &mut written, &mut total),
            ABYSS_OK
        );
        assert_eq!((written, found[0]), (1, thing));
        assert_eq!(
            abyss_scene_entities(world, thing, found.as_mut_ptr(), 4, &mut written, &mut total),
            AbyssError::NotAScene(0).code()
        );

        let mut scene = u64::MAX;
        assert_eq!(abyss_scene_of(world, thing, &mut scene), ABYSS_OK);
        assert_eq!(scene, orbit);
        assert_eq!(abyss_scene_of(world, orbit, &mut scene), ABYSS_OK);
        assert_eq!(scene, 0, "a scene is in none");

        let mut text = [0 as c_char; 64];
        assert_eq!(abyss_scene_path(world, orbit, text.as_mut_ptr(), 64, &mut written), ABYSS_OK);
        assert_eq!(CStr::from_ptr(text.as_ptr()).to_str().unwrap(), "scenes/orbit.scene");

        assert_eq!(
            abyss_scene_saved_as(world, moons, c"moons".as_ptr(), c"scenes/moons.scene".as_ptr()),
            ABYSS_OK
        );
        assert_eq!(abyss_scene_path(world, moons, text.as_mut_ptr(), 64, &mut written), ABYSS_OK);
        assert_eq!(CStr::from_ptr(text.as_ptr()).to_str().unwrap(), "scenes/moons.scene");
        assert_eq!((*world).world.entity_name(moons).unwrap(), Some("moons"));
        assert_eq!(
            abyss_scene_saved_as(world, thing, c"x".as_ptr(), c"y".as_ptr()),
            AbyssError::NotAScene(0).code()
        );

        let mut count = u32::MAX;
        assert_eq!(abyss_scene_unload(world, orbit, &mut count), ABYSS_OK);
        assert_eq!(count, 1);
        assert!(
            (*world)
                .world
                .bevy_world()
                .get_entity(bevy_ecs::entity::Entity::from_bits(thing))
                .is_err()
        );
        assert_eq!(abyss_scene_unload(world, orbit, &mut count), AbyssError::NotAScene(0).code());

        // A scene made loading at an id reserved for it, and shown.
        let mut level = 0u64;
        assert_eq!(abyss_entities_reserve(world, 1, &mut level), ABYSS_OK);
        assert_eq!(
            abyss_scene_create_at(world, level, c"level".as_ptr(), c"".as_ptr(), 1),
            ABYSS_OK
        );
        assert_eq!(
            abyss_scene_create_at(world, level, c"again".as_ptr(), c"".as_ptr(), 0),
            AbyssError::EntityAlreadyExists(0).code()
        );

        let mut loading = u32::MAX;
        assert_eq!(abyss_scene_is_loading(world, level, &mut loading), ABYSS_OK);
        assert_eq!(loading, 1);
        assert_eq!(abyss_scene_set_loading(world, level, 0, &mut count), ABYSS_OK);
        assert_eq!(count, 0);
        assert_eq!(abyss_scene_is_loading(world, level, &mut loading), ABYSS_OK);
        assert_eq!(loading, 0);
        assert_eq!(
            abyss_scene_set_loading(world, moons, 2, &mut count),
            ABYSS_OK,
            "any number but zero is loading"
        );
        assert_eq!(abyss_scene_is_loading(world, moons, &mut loading), ABYSS_OK);
        assert_eq!(loading, 1);
        assert_eq!(
            abyss_scene_is_loading(world, thing, &mut loading),
            AbyssError::NotAScene(0).code()
        );

        // The moons' list put in tree order, a child spawned into it before its parent; the
        // child shown ahead of the scene, and its parent with it; what is not a scene, refused.
        let bevy = (*world).world.bevy_world_mut();
        let into = bevy_ecs::entity::Entity::from_bits(moons);
        let [child, parent] = [(); 2].map(|()| {
            let entity = bevy.spawn(Transform::IDENTITY).id();
            abyss_core::scene::move_to(bevy, entity, Some(into)).unwrap();
            entity
        });
        bevy.entity_mut(child).insert(bevy_ecs::hierarchy::ChildOf(parent));
        let [child, parent] = [child.to_bits(), parent.to_bits()];

        assert_eq!(abyss_scene_sort_by_tree(world, moons), ABYSS_OK);
        assert_eq!(
            abyss_scene_entities(world, moons, found.as_mut_ptr(), 4, &mut written, &mut total),
            ABYSS_OK
        );
        assert_eq!(&found[..2], [parent, child]);
        assert_eq!(abyss_scene_sort_by_tree(world, thing), AbyssError::NotAScene(0).code());

        assert_eq!(abyss_scene_show(world, &raw const child, 1, &mut count), ABYSS_OK);
        assert_eq!(count, 2);
        assert_eq!(abyss_scene_show(world, &raw const child, 1, &mut count), ABYSS_OK);
        assert_eq!(count, 0, "shown already");

        abyss_world_destroy(world);
    }
}

/// A delete crosses the boundary: where the entity was and how many went come back, a call
/// with no room learns how many a put back gives and puts nothing back, and one with room
/// gives each as its old id and its new one.
#[test]
fn a_delete_crosses_the_abi() {
    use abyss_core::engine::Transform;
    use bevy_ecs::hierarchy::ChildOf;

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);

        let bevy = (*world).world.bevy_world_mut();
        let a = bevy.spawn(Transform::IDENTITY).id();
        let b = bevy.spawn((Transform::IDENTITY, ChildOf(a))).id();
        let c = bevy.spawn((Transform::IDENTITY, ChildOf(b))).id();
        let d = bevy.spawn((Transform::IDENTITY, ChildOf(a))).id();
        let [a, b, c, d] = [a, b, c, d].map(bevy_ecs::entity::Entity::to_bits);

        let (mut parent, mut before, mut count) = (u64::MAX, u64::MAX, u32::MAX);
        assert_eq!(
            abyss_entities_take(world, b, 9, &mut parent, &mut before, &mut count),
            ABYSS_OK
        );
        assert_eq!((parent, before, count), (a, d, 2));

        let mut pairs = [0_u64; 4];
        count = u32::MAX;
        assert_eq!(abyss_entities_put_back(world, 9, pairs.as_mut_ptr(), 1, &mut count), ABYSS_OK);
        assert_eq!((count, pairs), (2, [0; 4]), "no room, so only how many");

        assert_eq!(abyss_entities_put_back(world, 9, pairs.as_mut_ptr(), 2, &mut count), ABYSS_OK);
        assert_eq!([pairs[0], pairs[2]], [b, c]);
        assert!(pairs[1] != b && pairs[3] != c && pairs[1] != 0 && pairs[3] != 0);

        let (mut written, mut text) = (0, [0 as c_char; 512]);
        assert_eq!(
            abyss_entities_taken_report(world, 9, text.as_mut_ptr(), 512, &mut written),
            ABYSS_OK
        );
        let report = CStr::from_ptr(text.as_ptr()).to_str().unwrap();
        assert!(report.contains(r#""components":["#), "{report}");
        assert!(report.contains(r#""unkept":[]"#), "nothing that could not be kept: {report}");

        assert_eq!(abyss_entities_put_back(world, 4, ptr::null_mut(), 0, &mut count), ABYSS_OK);
        assert_eq!(count, 0, "nothing under a token never used");
        assert_eq!(
            abyss_entities_take(world, b, 9, &mut parent, &mut before, &mut count),
            AbyssError::EntityNotFound(0).code()
        );

        abyss_world_destroy(world);
    }
}

/// A duplicate crosses the boundary: kept where it is, how many and where it is coming back,
/// put back as a copy beside what is still there, and let go of, once.
#[test]
fn a_duplicate_crosses_the_abi() {
    use abyss_core::engine::Transform;
    use bevy_ecs::hierarchy::ChildOf;

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);

        let bevy = (*world).world.bevy_world_mut();
        let a = bevy.spawn(Transform::IDENTITY).id();
        let b = bevy.spawn((Transform::IDENTITY, ChildOf(a))).id();
        let c = bevy.spawn((Transform::IDENTITY, ChildOf(b))).id();
        let d = bevy.spawn((Transform::IDENTITY, ChildOf(a))).id();
        let [a, b, c, d] = [a, b, c, d].map(bevy_ecs::entity::Entity::to_bits);

        let (mut parent, mut before, mut count) = (u64::MAX, u64::MAX, u32::MAX);
        assert_eq!(
            abyss_entities_keep(world, b, 5, &mut parent, &mut before, &mut count),
            ABYSS_OK
        );
        assert_eq!((parent, before, count), (a, d, 2));

        let mut pairs = [0_u64; 4];
        assert_eq!(abyss_entities_put_back(world, 5, pairs.as_mut_ptr(), 2, &mut count), ABYSS_OK);
        assert_eq!([pairs[0], pairs[2]], [b, c]);
        let bevy = (*world).world.bevy_world();
        let is = |at: usize| bevy_ecs::entity::Entity::from_bits(pairs[at]);
        assert!(bevy.get_entity(is(1)).is_ok() && bevy.get_entity(is(3)).is_ok());
        assert!(
            [b, c]
                .map(bevy_ecs::entity::Entity::from_bits)
                .iter()
                .all(|&was| bevy.get_entity(was).is_ok()),
            "what was copied is still there"
        );

        let mut forgotten = u32::MAX;
        assert_eq!(abyss_entities_forget(world, 5, &mut forgotten), ABYSS_OK);
        assert_eq!(forgotten, 1);
        assert_eq!(abyss_entities_forget(world, 5, &mut forgotten), ABYSS_OK);
        assert_eq!(forgotten, 0, "nothing left under it");

        abyss_world_destroy(world);
    }
}

/// What a load gives crosses as bytes - one for whether it brings the component, then one for
/// each field - and what a plain component starts as crosses as its value.
///
/// A spawn from zeroes against the transform's identity: the fields the identity holds zero in
/// are given, and the scale and the rotation's `w` are not.
#[test]
fn what_a_load_gives_crosses_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);

        let engine = &mut (*world).world;
        let transform = engine.engine_component("Transform").unwrap();
        let entity = engine.spawn_batch(&[transform.id], 1).unwrap()[0].to_bits();

        let mut start = vec![0xAA_u8; transform.size as usize];
        assert_eq!(
            abyss_component_start(world, transform.id, start.as_mut_ptr(), transform.size),
            ABYSS_OK
        );

        let ids = [transform.id];
        let mut given = vec![0xFF_u8; 1 + transform.fields.len()];
        let mut total = 0;
        let mut differences = [0xFF_u8; 16];
        let mut needed = 0;
        assert_eq!(
            abyss_entity_given(
                world,
                entity,
                ids.as_ptr(),
                1,
                ids.as_ptr(),
                1,
                given.as_mut_ptr(),
                given.len() as u32,
                &mut total,
                differences.as_mut_ptr().cast(),
                differences.len() as u32,
                &mut needed
            ),
            ABYSS_OK
        );
        assert_eq!(total as usize, given.len());
        assert_eq!(given[0], 1, "the load brings it");
        assert_eq!(CStr::from_bytes_until_nul(&differences).unwrap().to_str(), Ok("[{}]"));
        assert_eq!(needed, 5, "and it holds no enum");

        let mut differ = Vec::new();
        for (field, &same) in transform.fields.iter().zip(&given[1..]) {
            let range = field.offset as usize..(field.offset + field.size()) as usize;
            assert_eq!(same == 1, start[range].iter().all(|&byte| byte == 0));
            if same == 0 {
                differ.push(field.name.to_str().unwrap());
            }
        }
        assert!(differ.contains(&"scale.x"), "{differ:?}");
        assert!(!differ.contains(&"translation.x"), "{differ:?}");

        // Asked about nothing, it writes nothing and says so.
        assert_eq!(
            abyss_entity_given(
                world,
                entity,
                ids.as_ptr(),
                1,
                ptr::null(),
                0,
                ptr::null_mut(),
                0,
                &mut total,
                ptr::null_mut(),
                0,
                &mut needed
            ),
            ABYSS_OK
        );
        assert_eq!(total, 0);
        assert_eq!(needed, 3, "an empty list");

        abyss_world_destroy(world);
    }
}

/// A game's component, as a plugin would write one, whose fields say how they are shown and
/// what one of them was called.
mod game {
    use bevy_ecs::component::Component;
    use bevy_ecs::reflect::ReflectComponent;
    use bevy_reflect::Reflect;
    use bevy_reflect::std_traits::ReflectDefault;

    use crate::{FormerlySerializedAs, HideInInspector, Range, Tooltip};

    #[derive(Component, Reflect, Default)]
    #[reflect(Component, Default)]
    pub struct Swing {
        #[reflect(@FormerlySerializedAs("reach"))]
        #[reflect(@Range(0.5, 4.0))]
        length: f32,
        #[reflect(@Tooltip("Where it is."))]
        #[reflect(@HideInInspector)]
        phase: f32,
    }

    /// A component holding an enum whose variant has fields, as a camera's projection is.
    #[derive(Component, Reflect, Default)]
    #[reflect(Component, Default)]
    pub struct Lens {
        pub shape: Shape,
    }

    #[derive(Reflect, Clone, Copy)]
    #[reflect(Default)]
    pub enum Shape {
        Round { radius: f32, depth: f32 },
        Flat,
    }

    impl Default for Shape {
        fn default() -> Self {
            Self::Round { radius: 1.0, depth: 0.5 }
        }
    }
}

/// What differs of an enum crosses as JSON beside the bytes: its variant, with only the field
/// the load would not give. A buffer too small for it is written nothing, and told what it
/// needs.
#[test]
fn what_differs_of_an_enum_crosses_the_abi() {
    use bevy_ecs::reflect::AppTypeRegistry;
    use game::{Lens, Shape};

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);

        let bevy = (*world).world.bevy_world_mut();
        bevy.resource::<AppTypeRegistry>().write().register::<Lens>();
        let lens = bevy.register_component::<Lens>().index() as u32;
        let entity =
            bevy.spawn(Lens { shape: Shape::Round { radius: 2.0, depth: 0.5 } }).id().to_bits();

        let ask = |differences: &mut [u8]| {
            let ids = [lens];
            let (mut given, mut total, mut needed) = ([0xFF_u8; 8], 0, 0);
            let status = abyss_entity_given(
                world,
                entity,
                ids.as_ptr(),
                1,
                ids.as_ptr(),
                1,
                given.as_mut_ptr(),
                given.len() as u32,
                &mut total,
                differences.as_mut_ptr().cast(),
                differences.len() as u32,
                &mut needed,
            );
            (status, given[..total as usize].to_vec(), needed)
        };

        let expected = r#"[{"shape":{"Round":{"radius":2.0}}}]"#;

        let mut small = [0xFF_u8; 8];
        assert_eq!(ask(&mut small), (ABYSS_OK, vec![1, 0], expected.len() as u32 + 1));
        assert_eq!(small, [0xFF_u8; 8], "nothing written where it does not fit");

        let mut room = [0xFF_u8; 64];
        assert_eq!(ask(&mut room).0, ABYSS_OK);
        assert_eq!(CStr::from_bytes_until_nul(&room).unwrap().to_str(), Ok(expected));

        abyss_world_destroy(world);
    }
}

#[test]
fn what_a_field_says_about_itself_crosses_the_abi() {
    use bevy_ecs::reflect::AppTypeRegistry;
    use game::Swing;

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);

        let bevy = (*world).world.bevy_world_mut();
        bevy.resource::<AppTypeRegistry>().write().register::<Swing>();
        let swing = bevy.register_component::<Swing>().index() as u32;
        let transform = (*world).world.engine_component("Transform").unwrap().id;

        let read = |component: u32| {
            let mut buffer = [0u8; 256];
            let mut written = 0;
            let status = abyss_component_hints(
                world,
                component,
                buffer.as_mut_ptr().cast(),
                buffer.len() as u32,
                &mut written,
            );
            let text = CStr::from_bytes_until_nul(&buffer).map(|text| text.to_owned());
            (status, text.map(|text| text.into_string().unwrap()).unwrap_or_default())
        };

        assert_eq!(
            read(swing),
            (
                ABYSS_OK,
                concat!(
                    r#"[{"field":"length","range":[0.5,4.0],"was":"reach"},"#,
                    r#"{"field":"phase","hidden":true,"tooltip":"Where it is."}]"#
                )
                .into()
            )
        );
        assert_eq!(read(transform), (ABYSS_OK, "[]".into()));
        assert_eq!(read(u32::MAX).0, AbyssError::ComponentNotRegistered(u32::MAX).code());

        abyss_world_destroy(world);
    }
}

/// A game's component renamed, as a plugin would write one: it was called `Swing`.
mod renamed {
    use bevy_ecs::component::Component;
    use bevy_ecs::reflect::ReflectComponent;
    use bevy_reflect::Reflect;
    use bevy_reflect::std_traits::ReflectDefault;

    use crate::FormerlySerializedAs;

    #[derive(Component, Reflect, Default)]
    #[reflect(Component, Default, @FormerlySerializedAs("Swing"))]
    pub struct Pendulum {
        length: f32,
    }
}

/// The components a name was, asked with no buffer first and then with one; a type the world
/// had not stored is given its id by the asking, and none is not an error.
/// A file dragged onto the world and let go of crosses as an entry and a path, both in the
/// world's memory; asked again, nothing; and on a headless world, nothing and no error.
#[test]
fn a_file_dropped_on_the_window_crosses_the_abi() {
    use abyss_core::input::{FileDrop, FileDropKind};
    use bevy_window::FileDragAndDrop;

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);

        let read = |world| {
            let (mut drops, mut count) = (ptr::null::<FileDrop>(), u32::MAX);
            let (mut paths, mut length) = (ptr::null::<u8>(), u32::MAX);
            assert_eq!(
                abyss_input_file_drops(world, &mut drops, &mut count, &mut paths, &mut length),
                ABYSS_OK
            );
            let entries = slice::from_raw_parts(drops, count as usize).to_vec();
            let text = slice::from_raw_parts(paths, length as usize).to_vec();
            (entries, text)
        };

        assert_eq!(read(world), (vec![], vec![]), "a headless world has no window to drop on");

        let bevy = (*world).world.bevy_world_mut();
        bevy.insert_resource(bevy_ecs::message::Messages::<FileDragAndDrop>::default());
        let window = bevy.spawn_empty().id();
        let mut messages = bevy.resource_mut::<bevy_ecs::message::Messages<FileDragAndDrop>>();
        messages.write(FileDragAndDrop::HoveredFile { window, path_buf: "C:/art/tile.png".into() });
        messages.write(FileDragAndDrop::DroppedFile { window, path_buf: "C:/art/tile.png".into() });

        let (entries, text) = read(world);
        assert_eq!(
            entries,
            vec![
                FileDrop {
                    kind: FileDropKind::Hovered as u32,
                    path_start: 0,
                    path_len: 15,
                    reserved: 0
                },
                FileDrop {
                    kind: FileDropKind::Dropped as u32,
                    path_start: 15,
                    path_len: 15,
                    reserved: 0
                },
            ]
        );
        assert_eq!(text, b"C:/art/tile.pngC:/art/tile.png");
        assert_eq!(read(world), (vec![], vec![]), "and once each");

        let (mut drops, mut count) = (ptr::null(), 0);
        let mut length = 0;
        assert_ne!(
            abyss_input_file_drops(world, &mut drops, &mut count, ptr::null_mut(), &mut length),
            ABYSS_OK,
            "an out pointer that is null is refused"
        );

        abyss_world_destroy(world);
    }
}

/// A file crosses the boundary into the platform's trash, and is found there; what is not
/// there comes back refused with its own code and says why, and a path that is not UTF-8 is
/// refused before anything is asked.
#[test]
#[cfg(any(windows, all(unix, not(target_os = "macos"))))]
fn a_file_put_in_the_trash_crosses_the_abi() {
    let folder = std::env::temp_dir().join(format!("abyss-ffi-trash-{}", std::process::id()));
    std::fs::create_dir_all(&folder).unwrap();
    let name = format!(
        "crossed-{}-{}.png",
        std::process::id(),
        std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).unwrap().as_nanos()
    );
    let file = folder.join(&name);
    std::fs::write(&file, b"x").unwrap();
    let text = file.to_str().unwrap().as_bytes();

    unsafe {
        assert_eq!(abyss_trash_put(text.as_ptr(), text.len() as u32), ABYSS_OK);
        assert!(!file.exists());

        let found: Vec<_> = trash::os_limited::list()
            .unwrap()
            .into_iter()
            .filter(|item| item.name == name.as_str())
            .collect();
        assert_eq!(found.len(), 1);
        trash::os_limited::purge_all(found).unwrap();

        assert_eq!(abyss_trash_put(text.as_ptr(), text.len() as u32), -61);
        assert!(said().contains("is not there"), "{}", said());

        let broken = [0xC3u8, 0x28];
        assert_eq!(
            abyss_trash_put(broken.as_ptr(), broken.len() as u32),
            AbyssError::InvalidUtf8.code()
        );
        assert_eq!(abyss_trash_put(ptr::null(), 4), AbyssError::NullArgument("").code());
    }

    let _ = std::fs::remove_dir_all(&folder);
}

/// The clipboard is read in two calls, as a name is, and a text that is not UTF-8 is refused
/// before the clipboard is asked anything. Nothing here writes to it: a test that did would
/// overwrite whatever the person running it had copied, so the driven editor is what copies
/// and pastes through it.
#[test]
fn the_clipboard_crosses_the_abi() {
    unsafe {
        let (mut written, mut found) = (0u32, 0u32);
        let status = abyss_clipboard_text(ptr::null_mut(), 0, &mut written, &mut found);

        // Refused only where there is no clipboard to reach, as on a machine with no X server.
        if status == ABYSS_OK {
            assert!(written >= 1, "the terminator is always needed");
            assert!(found == 1 || written == 1, "no text is an empty one: {written}");

            // Asked for nothing but the length, so nothing is copied into a buffer too small.
            let mut small = [0x55u8; 1];
            let status =
                abyss_clipboard_text(small.as_mut_ptr().cast(), 0, &mut written, &mut found);
            assert!(status == ABYSS_OK || status == -63, "{status}");
            assert_eq!(small[0], 0x55);

            assert_eq!(
                abyss_clipboard_text(ptr::null_mut(), 0, ptr::null_mut(), &mut found),
                AbyssError::NullArgument("").code()
            );
        } else {
            assert_eq!(status, -63);
            assert!(said().starts_with("the clipboard refused: "), "{}", said());
        }

        let broken = [0xC3u8, 0x28];
        assert_eq!(
            abyss_clipboard_set_text(broken.as_ptr(), broken.len() as u32),
            AbyssError::InvalidUtf8.code()
        );
        assert_eq!(abyss_clipboard_set_text(ptr::null(), 4), AbyssError::NullArgument("").code());
        assert_eq!(abyss_clipboard_release(), ABYSS_OK);
    }
}

#[test]
fn what_a_component_was_called_crosses_the_abi() {
    use bevy_ecs::reflect::AppTypeRegistry;
    use renamed::Pendulum;

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);

        let bevy = (*world).world.bevy_world_mut();
        bevy.resource::<AppTypeRegistry>().write().register::<Pendulum>();
        assert!(bevy.components().get_id(core::any::TypeId::of::<Pendulum>()).is_none());

        let (mut written, mut total) = (u32::MAX, 0);
        assert_eq!(
            abyss_component_formerly_named(
                world,
                c"Swing".as_ptr(),
                ptr::null_mut(),
                0,
                &mut written,
                &mut total
            ),
            ABYSS_OK
        );
        assert_eq!((written, total), (0, 1));

        let mut ids = [u32::MAX; 2];
        assert_eq!(
            abyss_component_formerly_named(
                world,
                c"Swing".as_ptr(),
                ids.as_mut_ptr(),
                ids.len() as u32,
                &mut written,
                &mut total
            ),
            ABYSS_OK
        );
        let pendulum = (*world)
            .world
            .bevy_world()
            .components()
            .get_id(core::any::TypeId::of::<Pendulum>())
            .expect("the asking gave it an id")
            .index() as u32;
        assert_eq!((written, total, ids[0]), (1, 1, pendulum));

        assert_eq!(
            abyss_component_formerly_named(
                world,
                c"Pendulum".as_ptr(),
                ids.as_mut_ptr(),
                ids.len() as u32,
                &mut written,
                &mut total
            ),
            ABYSS_OK
        );
        assert_eq!((written, total), (0, 0));

        assert_eq!(
            abyss_component_formerly_named(
                world,
                ptr::null(),
                ptr::null_mut(),
                0,
                &mut written,
                &mut total
            ),
            AbyssError::NullArgument("name").code()
        );

        abyss_world_destroy(world);
    }
}

/// A world's setup crosses by pointer, so its layout is the ABI's; the C# mirror is checked
/// against the same numbers.
#[test]
fn a_world_s_setup_crosses_the_abi() {
    #[cfg(target_pointer_width = "64")]
    {
        assert_eq!(core::mem::size_of::<AbyssWorldSetup>(), 56);
        assert_eq!(core::mem::offset_of!(AbyssWorldSetup, camera_msaa), 52);
        assert_eq!(core::mem::offset_of!(AbyssWorldSetup, asset_root), 8);
        assert_eq!(core::mem::offset_of!(AbyssWorldSetup, clear_color), 16);
        assert_eq!(core::mem::offset_of!(AbyssWorldSetup, parts), 32);
        assert_eq!(core::mem::offset_of!(AbyssWorldSetup, width), 36);
        assert_eq!(core::mem::offset_of!(AbyssWorldSetup, height), 40);
        assert_eq!(core::mem::offset_of!(AbyssWorldSetup, x), 44);
        assert_eq!(core::mem::offset_of!(AbyssWorldSetup, y), 48);
    }

    let image = c"textures/checker.png";

    unsafe {
        // Null is a world with none of it.
        let mut bare = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut bare), ABYSS_OK);
        let mut id = 0;
        assert_eq!(
            abyss_asset_load_image(bare, image.as_ptr(), ptr::null(), &mut id),
            AbyssError::AssetsNotEnabled.code()
        );
        abyss_world_destroy(bare);

        // And so is a setup that names none of it: a part is its bit, not its field.
        let unnamed = AbyssWorldSetup { parts: 0, ..assets_at(image.as_ptr()) };
        let mut without = ptr::null_mut();
        assert_eq!(abyss_world_create(&unnamed, &mut without), ABYSS_OK);
        assert_eq!(
            abyss_asset_load_image(without, image.as_ptr(), ptr::null(), &mut id),
            AbyssError::AssetsNotEnabled.code()
        );
        abyss_world_destroy(without);

        let mut with = ptr::null_mut();
        assert_eq!(abyss_world_create(&assets_at(ptr::null()), &mut with), ABYSS_OK);
        assert_eq!(abyss_asset_load_image(with, image.as_ptr(), ptr::null(), &mut id), ABYSS_OK);
        abyss_world_destroy(with);

        // A renderer with no window is refused, and no world is written out.
        let setup = AbyssWorldSetup { parts: ABYSS_SETUP_RENDERING, ..assets_at(ptr::null()) };
        let mut refused = ptr::null_mut();
        assert_eq!(abyss_world_create(&setup, &mut refused), AbyssError::NoWindow.code());
        assert!(refused.is_null());

        // A root that is not UTF-8 is refused as any string crossing is.
        let broken = [0xFF_u8, 0];
        let mut unread = ptr::null_mut();
        assert_eq!(
            abyss_world_create(&assets_at(broken.as_ptr().cast()), &mut unread),
            AbyssError::InvalidUtf8.code()
        );
        assert!(unread.is_null());
    }
}

/// A window's parts are read by their bits - its title and size, vsync, borderless across the
/// screen, fixed in size - and with no title given it is the engine's.
#[test]
fn a_window_s_parts_are_read_by_their_bits() {
    let title = c"Orbit";
    let setup = AbyssWorldSetup {
        title: title.as_ptr(),
        parts: ABYSS_SETUP_WINDOW | ABYSS_SETUP_BORDERLESS | ABYSS_SETUP_FIXED_SIZE,
        width: 800,
        height: 600,
        ..assets_at(ptr::null())
    };

    // SAFETY: a setup of this test's own, its title a live C string.
    let read = unsafe { setup_from(&setup) }.unwrap();
    let window = read.window.unwrap();
    assert_eq!((window.title.as_str(), window.width, window.height), ("Orbit", 800, 600));
    assert!(window.borderless && !window.resizable && !window.vsync && !window.embedded);
    assert!(read.assets.is_none() && read.rendering.is_none());

    let plain = AbyssWorldSetup {
        title: ptr::null(),
        parts: ABYSS_SETUP_WINDOW | ABYSS_SETUP_VSYNC,
        ..setup
    };
    // SAFETY: as above, with no title.
    let window = unsafe { setup_from(&plain) }.unwrap().window.unwrap();
    assert!(!window.borderless && window.resizable && window.vsync);
    assert_eq!(window.title, abyss_core::window::WindowSpec::default().title);
    assert!(window.position.is_none() && !window.maximized, "where the platform puts it");

    // Where it was, maximized: its place read only with its bit.
    let placed = AbyssWorldSetup {
        parts: ABYSS_SETUP_WINDOW | ABYSS_SETUP_PLACED | ABYSS_SETUP_MAXIMIZED,
        x: 2326,
        y: -40,
        ..plain
    };
    // SAFETY: as above.
    let window = unsafe { setup_from(&placed) }.unwrap().window.unwrap();
    assert_eq!((window.position, window.maximized), (Some((2326, -40)), true));
    let unplaced = AbyssWorldSetup { parts: ABYSS_SETUP_WINDOW, ..placed };
    // SAFETY: as above.
    let window = unsafe { setup_from(&unplaced) }.unwrap().window.unwrap();
    assert_eq!((window.position, window.maximized), (None, false));
}

/// The cameras' MSAA is read with its bit, as a number of samples: 1 none, 2, 4 or 8; any other
/// number refused. Without its bit, Bevy's.
#[test]
fn the_cameras_msaa_is_read_by_its_bit() {
    use abyss_core::render::Msaa;

    let rendering =
        AbyssWorldSetup { parts: ABYSS_SETUP_RENDERING, camera_msaa: 1, ..assets_at(ptr::null()) };
    // SAFETY: a setup of this test's own, with no strings.
    let read = unsafe { setup_from(&rendering) }.unwrap();
    assert_eq!(read.rendering.unwrap().camera_msaa, None, "no bit, Bevy's");

    for (samples, msaa) in
        [(1, Msaa::Off), (2, Msaa::Sample2), (4, Msaa::Sample4), (8, Msaa::Sample8)]
    {
        let given = AbyssWorldSetup {
            parts: ABYSS_SETUP_RENDERING | ABYSS_SETUP_CAMERA_MSAA,
            camera_msaa: samples,
            ..rendering
        };
        // SAFETY: as above.
        let read = unsafe { setup_from(&given) }.unwrap();
        assert_eq!(read.rendering.unwrap().camera_msaa, Some(msaa));
    }

    let odd = AbyssWorldSetup {
        parts: ABYSS_SETUP_RENDERING | ABYSS_SETUP_CAMERA_MSAA,
        camera_msaa: 3,
        ..rendering
    };
    // SAFETY: as above.
    assert!(matches!(unsafe { setup_from(&odd) }, Err(AbyssError::InvalidChoice(_))));
}

/// A renderer has a GPU unless its bit says none; and with none it needs no window, so the world
/// is made, its shader library in it.
#[test]
fn a_renderer_with_no_gpu_is_read_by_its_bit_and_needs_no_window() {
    let rendering = AbyssWorldSetup { parts: ABYSS_SETUP_RENDERING, ..assets_at(ptr::null()) };
    // SAFETY: a setup of this test's own, with no strings.
    assert!(unsafe { setup_from(&rendering) }.unwrap().rendering.unwrap().gpu);

    let none = AbyssWorldSetup { parts: ABYSS_SETUP_RENDERING | ABYSS_SETUP_NO_GPU, ..rendering };
    // SAFETY: as above.
    assert!(!unsafe { setup_from(&none) }.unwrap().rendering.unwrap().gpu);

    let mut world = ptr::null_mut();
    // SAFETY: as above; `world` is valid for writing a pointer.
    unsafe {
        assert_eq!(
            abyss_world_create(&rendering, &mut world),
            AbyssError::NoWindow.code(),
            "a GPU needs a window"
        );
        assert_eq!(abyss_world_create(&none, &mut world), ABYSS_OK);
        abyss_world_destroy(world);
    }
}

/// Drives the exported functions the way the C# bindings will, to prove the ABI is usable
/// without a .NET host in the loop.
#[test]
fn full_round_trip_through_the_abi() {
    #[repr(C)]
    #[derive(Clone, Copy, PartialEq, Debug)]
    struct Vec3 {
        x: f32,
        y: f32,
        z: f32,
    }

    unsafe {
        assert_eq!(abyss_abi_version(), ABYSS_ABI_VERSION);

        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(core::ptr::null(), &mut world), ABYSS_OK);

        let mut position = 0;
        let mut velocity = 0;
        assert_eq!(
            abyss_component_register(world, c"Position".as_ptr(), 12, 4, &mut position),
            ABYSS_OK
        );
        assert_eq!(
            abyss_component_register(world, c"Velocity".as_ptr(), 12, 4, &mut velocity),
            ABYSS_OK
        );

        let ids = [position, velocity];
        assert_eq!(abyss_entity_spawn_batch(world, ids.as_ptr(), 2, 1000), ABYSS_OK);

        let mut count = 0;
        assert_eq!(abyss_world_entity_count(world, &mut count), ABYSS_OK);
        assert_eq!(count, 1000);

        let terms = [QueryTerm::write(position), QueryTerm::read(velocity)];
        let mut query = ptr::null_mut();
        assert_eq!(
            abyss_query_create(world, terms.as_ptr(), 2, ptr::null(), 0, &mut query),
            ABYSS_OK
        );

        let mut chunks = ptr::null();
        let mut chunk_count = 0;
        let mut version = 0;
        assert_eq!(
            abyss_query_resolve(world, query, &mut chunks, &mut chunk_count, &mut version),
            ABYSS_OK
        );
        assert_eq!(chunk_count, 1);

        let chunk = *chunks;
        assert_eq!(chunk.count, 1000);

        let positions =
            slice::from_raw_parts_mut((*chunk.columns).cast::<Vec3>(), chunk.count as usize);
        let velocities =
            slice::from_raw_parts((*chunk.columns.add(1)).cast::<Vec3>(), chunk.count as usize);

        for (i, v) in positions.iter_mut().enumerate() {
            *v = Vec3 { x: i as f32, y: 0.0, z: 0.0 };
        }
        assert!(velocities.iter().all(|v| v.x == 0.0));

        assert_eq!(abyss_query_mark_changed(world, query), ABYSS_OK);

        // Re-resolving must produce the same storage, with the writes still in place.
        assert_eq!(
            abyss_query_resolve(world, query, &mut chunks, &mut chunk_count, &mut version),
            ABYSS_OK
        );
        let reread = slice::from_raw_parts((*(*chunks).columns).cast::<Vec3>(), 1000);
        assert_eq!(reread[999].x, 999.0);

        abyss_query_destroy(query);
        abyss_world_destroy(world);
    }
}

/// Native bodies cross the boundary without a world handle, which is the property worth
/// pinning: it is what lets a body run on a worker thread while other systems are resolving
/// queries against the same world.
#[test]
fn native_bodies_run_over_chunks_with_no_world_handle() {
    unsafe {
        let mut body = u32::MAX;
        assert_eq!(abyss_native_body_lookup(c"integrate".as_ptr(), &mut body), ABYSS_OK);

        let mut count = 0;
        assert_eq!(
            abyss_native_body_columns(body, ptr::null_mut(), 0, &mut count),
            ABYSS_OK,
            "a null buffer with zero capacity asks for the count",
        );
        assert_eq!(count, 2);

        let mut columns = [NativeColumn { size: 0, write: 0 }; 2];
        assert_eq!(abyss_native_body_columns(body, columns.as_mut_ptr(), 2, &mut count), ABYSS_OK);
        assert_eq!(columns, [NativeColumn::write(12), NativeColumn::read(12)]);

        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(core::ptr::null(), &mut world), ABYSS_OK);

        let mut position = 0;
        let mut velocity = 0;
        assert_eq!(
            abyss_component_register(world, c"Position".as_ptr(), 12, 4, &mut position),
            ABYSS_OK
        );
        assert_eq!(
            abyss_component_register(world, c"Velocity".as_ptr(), 12, 4, &mut velocity),
            ABYSS_OK
        );

        let ids = [position, velocity];
        assert_eq!(abyss_entity_spawn_batch(world, ids.as_ptr(), 2, 8), ABYSS_OK);

        let terms = [QueryTerm::write(position), QueryTerm::read(velocity)];
        let mut query = ptr::null_mut();
        assert_eq!(
            abyss_query_create(world, terms.as_ptr(), 2, ptr::null(), 0, &mut query),
            ABYSS_OK
        );

        let mut chunks = ptr::null();
        let mut chunk_count = 0;
        let mut version = 0;
        assert_eq!(
            abyss_query_resolve(world, query, &mut chunks, &mut chunk_count, &mut version),
            ABYSS_OK
        );

        let lanes = (*chunks).count as usize * 3;
        slice::from_raw_parts_mut((*(*chunks).columns.add(1)).cast::<f32>(), lanes).fill(3.0);

        assert_eq!(
            abyss_native_body_run(body, chunks, chunk_count, 2.0, 0),
            ABYSS_OK,
            "no world handle is passed, and none is needed",
        );

        let positions = slice::from_raw_parts((*(*chunks).columns).cast::<f32>(), lanes);
        assert!(positions.iter().all(|&p| p == 6.0));

        abyss_query_destroy(query);
        abyss_world_destroy(world);
    }
}

#[test]
fn unknown_native_bodies_are_rejected() {
    let mut body = 0;
    let code = unsafe { abyss_native_body_lookup(c"nope".as_ptr(), &mut body) };
    assert_eq!(code, AbyssError::NativeBodyNotFound(String::new()).code());

    let mut count = 0;
    let code = unsafe { abyss_native_body_columns(9999, ptr::null_mut(), 0, &mut count) };
    assert_eq!(code, AbyssError::NativeBodyNotRegistered(9999).code());

    let code = unsafe { abyss_native_body_run(9999, ptr::null(), 0, 0.0, 0) };
    assert_eq!(code, AbyssError::NativeBodyNotRegistered(9999).code());
}

#[test]
fn rejects_nulls_and_reports_a_message() {
    let code = unsafe { abyss_world_create(core::ptr::null(), ptr::null_mut()) };
    assert_eq!(code, AbyssError::NullArgument("out_world").code());

    let len = unsafe { abyss_last_error_message(ptr::null_mut(), 0) };
    assert!(len > 0);

    let mut buffer = vec![0u8; len as usize];
    let written = unsafe { abyss_last_error_message(buffer.as_mut_ptr(), len as u32) };
    assert_eq!(written, len);
    assert!(String::from_utf8_lossy(&buffer).contains("out_world"));
}

/// Where it was raised is written down by a hook that making a world puts in place, which is
/// the first thing the editor does.
#[test]
fn a_panic_at_the_boundary_says_where_it_was_raised() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(core::ptr::null(), &mut world), ABYSS_OK);
        abyss_world_destroy(world);
    }

    let line = line!() + 1;
    let code = guard(|| panic!("raised under the boundary, {}", 3));
    assert_eq!(code, AbyssError::Panic.code());

    let len = unsafe { abyss_last_error_message(ptr::null_mut(), 0) };
    let mut buffer = vec![0u8; len as usize];
    unsafe { abyss_last_error_message(buffer.as_mut_ptr(), len as u32) };
    let message = String::from_utf8(buffer).unwrap();

    let raised = format!("panic caught at the FFI boundary, raised at {}:{line}:", file!());
    assert!(message.starts_with(&raised), "{message}");
    assert!(message.ends_with(": raised under the boundary, 3"), "{message}");
}

/// The last error message on this thread.
fn said() -> String {
    let len = unsafe { abyss_last_error_message(ptr::null_mut(), 0) };
    let mut buffer = vec![0u8; len as usize];
    unsafe { abyss_last_error_message(buffer.as_mut_ptr(), len as u32) };
    String::from_utf8(buffer).unwrap()
}

/// A call on `world` that reaches it and then panics, as a call whose engine code broke would.
fn panicking_on(world: *mut AbyssWorldHandle, message: &'static str) -> i32 {
    guard(|| {
        // SAFETY: the tests pass live handles.
        let _handle = unsafe { world_mut(world) }?;
        panic!("{message}")
    })
}

/// Whether a world still answers: its entity count, read across the boundary.
fn answers(world: *mut AbyssWorldHandle) -> i32 {
    let mut count = 0;
    unsafe { abyss_world_entity_count(world, &mut count) }
}

/// A panic poisons the world the call had reached: every later call on it is refused, saying
/// what the panic was, and it can still be destroyed.
#[test]
fn a_panic_poisons_the_world_the_call_had_reached() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(core::ptr::null(), &mut world), ABYSS_OK);
        assert_eq!(answers(world), ABYSS_OK);

        assert_eq!(panicking_on(world, "an invariant broke"), AbyssError::Panic.code());

        assert_eq!(answers(world), AbyssError::Poisoned(String::new()).code());
        let message = said();
        assert!(message.starts_with("this world was poisoned by a panic in an earlier call"));
        assert!(message.contains(&format!("raised at {}:", file!())), "{message}");
        assert!(message.ends_with(": an invariant broke"), "{message}");

        // And again, since nothing about being refused clears it.
        assert_eq!(answers(world), AbyssError::Poisoned(String::new()).code());
        abyss_world_destroy(world);
    }
}

/// A call that panicked before reaching a world poisons nothing.
#[test]
fn a_panic_before_a_world_is_reached_poisons_nothing() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(core::ptr::null(), &mut world), ABYSS_OK);
        assert_eq!(answers(world), ABYSS_OK, "the last call on this thread reached it");

        assert_eq!(guard(|| panic!("before any world")), AbyssError::Panic.code());
        assert_eq!(answers(world), ABYSS_OK);

        abyss_world_destroy(world);
    }
}

/// A panic in one world leaves another alone.
#[test]
fn a_panic_in_one_world_leaves_another_alone() {
    unsafe {
        let (mut broken, mut other) = (ptr::null_mut(), ptr::null_mut());
        assert_eq!(abyss_world_create(core::ptr::null(), &mut broken), ABYSS_OK);
        assert_eq!(abyss_world_create(core::ptr::null(), &mut other), ABYSS_OK);

        assert_eq!(panicking_on(broken, "one world"), AbyssError::Panic.code());

        assert_eq!(answers(other), ABYSS_OK);
        assert_eq!(answers(broken), AbyssError::Poisoned(String::new()).code());

        abyss_world_destroy(broken);
        abyss_world_destroy(other);
    }
}

/// Calls nest, as the frame callback's do inside the loop: a call inside another poisons the
/// world it reached, not the outer call's, and once it is done a panic in the outer call
/// poisons the outer call's world.
#[test]
fn a_call_inside_another_poisons_its_own_world_and_gives_the_outer_one_back() {
    unsafe {
        let (mut outer, mut inner) = (ptr::null_mut(), ptr::null_mut());
        assert_eq!(abyss_world_create(core::ptr::null(), &mut outer), ABYSS_OK);
        assert_eq!(abyss_world_create(core::ptr::null(), &mut inner), ABYSS_OK);

        // One that reaches nothing, then one that reaches the other world; both panic, and the
        // outer call goes on as a host's loop does.
        let code = guard(|| {
            let _handle = world_mut(outer)?;
            assert_eq!(guard(|| panic!("reached nothing")), AbyssError::Panic.code());
            assert_eq!(panicking_on(inner, "the inner world"), AbyssError::Panic.code());
            Ok(())
        });
        assert_eq!(code, ABYSS_OK);
        assert_eq!(answers(outer), ABYSS_OK, "neither inner panic was the outer world's");
        assert_eq!(answers(inner), AbyssError::Poisoned(String::new()).code());

        // After an inner call is done, the outer call's world is the one a panic poisons.
        let code = guard(|| {
            let _handle = world_mut(outer)?;
            assert_eq!(guard(|| panic!("reached nothing")), AbyssError::Panic.code());
            panic!("the outer world")
        });
        assert_eq!(code, AbyssError::Panic.code());
        assert_eq!(answers(outer), AbyssError::Poisoned(String::new()).code());
        assert!(said().ends_with(": the outer world"), "{}", said());

        abyss_world_destroy(outer);
        abyss_world_destroy(inner);
    }
}

/// A call from the frame callback that poisons the world ends the loop after that frame,
/// though the callback asked for more, and the loop says why.
#[test]
fn a_poisoned_world_ends_the_loop_after_that_frame() {
    use std::sync::atomic::{AtomicU32, Ordering};

    use std::sync::atomic::AtomicI32;

    static FRAMES: AtomicU32 = AtomicU32::new(0);
    static BROKE: AtomicI32 = AtomicI32::new(0);

    // Nothing here may panic: this is called from across an `extern "C"` boundary.
    extern "C" fn frame(user_data: *mut c_void, _time: *const abyss_core::time::FrameTime) -> i32 {
        let world = user_data.cast::<AbyssWorldHandle>();
        let frame = FRAMES.fetch_add(1, Ordering::SeqCst) + 1;

        if frame == 2 {
            BROKE.store(panicking_on(world, "in the second frame"), Ordering::SeqCst);
        }

        // Asks for ten frames, which it would get from a world nothing broke.
        i32::from(frame == 10)
    }

    unsafe {
        let mut world = ptr::null_mut();
        abyss_world_create(core::ptr::null(), &mut world);
        (*world)
            .world
            .app_mut()
            .unwrap()
            .add_plugins(bevy_app::ScheduleRunnerPlugin::run_loop(core::time::Duration::ZERO));

        let mut exit = -1;
        assert_eq!(
            abyss_app_run(world, Some(frame), None, world.cast::<c_void>(), &mut exit),
            AbyssError::Poisoned(String::new()).code()
        );

        assert_eq!(BROKE.load(Ordering::SeqCst), AbyssError::Panic.code());
        assert_eq!(FRAMES.load(Ordering::SeqCst), 2, "no frame after the one that broke it");
        assert!(said().ends_with(": in the second frame"), "{}", said());
        assert_eq!(exit, -1, "an exit code is written only when the loop ended well");

        abyss_world_destroy(world);
    }
}

/// The engine ends the loop for a reason of its own, from outside the host's frame as the
/// renderer's handler does: the host's next frame is told so through the same handle, and the loop
/// ends after it with the engine's exit code, though the host asked for more.
#[test]
fn the_engine_ends_the_loop_after_telling_the_host_s_next_frame() {
    use std::sync::atomic::{AtomicU32, Ordering};

    use bevy_ecs::system::Local;
    use bevy_ecs::world::World;

    static FRAMES: AtomicU32 = AtomicU32::new(0);
    static TOLD: AtomicU32 = AtomicU32::new(0);
    static FAILURES: AtomicU32 = AtomicU32::new(0);

    // Nothing here may panic: this is called from across an `extern "C"` boundary.
    extern "C" fn frame(user_data: *mut c_void, _time: *const abyss_core::time::FrameTime) -> i32 {
        let world = user_data.cast::<AbyssWorldHandle>();
        let frame = FRAMES.fetch_add(1, Ordering::SeqCst) + 1;

        let mut ending = 0;
        // SAFETY: the handle the loop runs, lent for the call, and a `u32` to write.
        if unsafe { abyss_app_ending(world, &mut ending) } != ABYSS_OK {
            FAILURES.fetch_add(1, Ordering::SeqCst);
        } else if ending == 1 {
            TOLD.fetch_or(1 << frame, Ordering::SeqCst);
        }

        // Asks for ten frames, which it would get from a loop the engine did not end.
        i32::from(frame == 10)
    }

    unsafe {
        let mut world = ptr::null_mut();
        abyss_world_create(core::ptr::null(), &mut world);
        (*world)
            .world
            .app_mut()
            .unwrap()
            .add_plugins(bevy_app::ScheduleRunnerPlugin::run_loop(core::time::Duration::ZERO))
            .add_systems(bevy_app::Last, |world: &mut World, mut runs: Local<u32>| {
                *runs += 1;
                if *runs == 2 {
                    abyss_core::app::end(world, bevy_app::AppExit::error());
                }
            });

        let mut exit = -1;
        assert_eq!(
            abyss_app_run(world, Some(frame), None, world.cast::<c_void>(), &mut exit),
            ABYSS_OK
        );

        assert_eq!(FAILURES.load(Ordering::SeqCst), 0, "asking whether it ends failed");
        assert_eq!(FRAMES.load(Ordering::SeqCst), 3, "one frame after the engine's reason");
        assert_eq!(TOLD.load(Ordering::SeqCst), 1 << 3, "only the last frame is told");
        assert_eq!(exit, 1, "the engine's exit code");

        abyss_world_destroy(world);
    }
}

/// A panic in Bevy's own frames, not under any call of the host's, poisons the world the loop
/// was running: after it, the handle says what broke rather than only that the loop is over.
#[test]
fn a_panic_in_bevy_s_frames_poisons_the_world() {
    extern "C" fn frame(_user_data: *mut c_void, _time: *const abyss_core::time::FrameTime) -> i32 {
        0
    }

    fn breaks_on_the_second_frame() {
        use std::sync::atomic::{AtomicU32, Ordering};

        static FRAMES: AtomicU32 = AtomicU32::new(0);
        assert!(FRAMES.fetch_add(1, Ordering::SeqCst) < 1, "Bevy's second frame");
    }

    unsafe {
        let mut world = ptr::null_mut();
        abyss_world_create(core::ptr::null(), &mut world);
        (*world)
            .world
            .app_mut()
            .unwrap()
            .add_plugins(bevy_app::ScheduleRunnerPlugin::run_loop(core::time::Duration::ZERO))
            .add_systems(bevy_app::Update, breaks_on_the_second_frame);

        let mut exit = -1;
        assert_eq!(
            abyss_app_run(world, Some(frame), None, world.cast::<c_void>(), &mut exit),
            AbyssError::Panic.code()
        );

        assert_eq!(answers(world), AbyssError::Poisoned(String::new()).code());
        assert!(said().ends_with(": Bevy's second frame"), "{}", said());

        abyss_world_destroy(world);
    }
}

/// A poisoned world is not run at all.
#[test]
fn a_poisoned_world_is_not_run() {
    use std::sync::atomic::{AtomicU32, Ordering};

    static FRAMES: AtomicU32 = AtomicU32::new(0);

    extern "C" fn frame(_user_data: *mut c_void, _time: *const abyss_core::time::FrameTime) -> i32 {
        FRAMES.fetch_add(1, Ordering::SeqCst);
        1
    }

    unsafe {
        let mut world = ptr::null_mut();
        abyss_world_create(core::ptr::null(), &mut world);
        assert_eq!(panicking_on(world, "before the loop"), AbyssError::Panic.code());

        let mut exit = -1;
        assert_eq!(
            abyss_app_run(world, Some(frame), None, world.cast::<c_void>(), &mut exit),
            AbyssError::Poisoned(String::new()).code()
        );
        assert!(said().ends_with(": before the loop"), "{}", said());
        assert_eq!(FRAMES.load(Ordering::SeqCst), 0);

        abyss_world_destroy(world);
    }
}

#[test]
fn a_game_mode_goes_across_as_a_number_and_an_unknown_one_is_refused() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(core::ptr::null(), &mut world), ABYSS_OK);

        let mut mode = u32::MAX;
        assert_eq!(abyss_game_mode(world, &mut mode), ABYSS_OK);
        assert_eq!(mode, 1, "a world plays until it is told otherwise");

        assert_eq!(abyss_game_set_mode(world, 0), ABYSS_OK);
        assert_eq!(abyss_game_mode(world, &mut mode), ABYSS_OK);
        assert_eq!(mode, 0);

        assert_eq!(abyss_game_set_mode(world, 3), AbyssError::UnknownGameMode(3).code());
        assert_eq!(abyss_game_mode(world, &mut mode), ABYSS_OK);
        assert_eq!(mode, 0, "and changes nothing");

        abyss_world_destroy(world);
    }
}

#[test]
fn a_ui_document_is_edited_as_a_draft_scene_drawn_on_a_canvas() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(core::ptr::null(), &mut world), ABYSS_OK);

        let mut scene = 0;
        assert_eq!(
            abyss_scene_create(world, c"menu".as_ptr(), c"ui/menu.ui".as_ptr(), &mut scene),
            ABYSS_OK
        );
        let mut count = u32::MAX;
        assert_eq!(abyss_scene_set_draft(world, scene, 1, &mut count), ABYSS_OK);
        assert_eq!(count, 0, "nothing in it yet");
        assert_eq!(abyss_scene_set_draft(world, 1, 1, &mut count), AbyssError::NotAScene(1).code());

        assert_eq!(
            abyss_ui_canvas_show(world, scene, 25, 64, 32, 1920.0, 1080.0),
            AbyssError::NoRenderer.code()
        );
        assert_eq!(abyss_ui_canvas_hide(world), ABYSS_OK, "nothing to hide is no mistake");

        let (mut written, mut total) = (u32::MAX, u32::MAX);
        let mut hits = [0u64; 4];
        assert_eq!(
            abyss_ui_canvas_pick(world, 10.0, 10.0, hits.as_mut_ptr(), 4, &mut written, &mut total),
            ABYSS_OK
        );
        assert_eq!((written, total), (0, 0), "nothing drawn, nothing found");

        let mut corners = [1.0f32; 8];
        let mut drawn = u32::MAX;
        assert_eq!(abyss_ui_canvas_corners(world, scene, &mut corners, &mut drawn), ABYSS_OK);
        assert_eq!((drawn, corners), (0, [0.0; 8]));

        let mut laid = [1.0f32; 7];
        let mut copy = u64::MAX;
        assert_eq!(abyss_ui_canvas_laid(world, scene, &mut laid, &mut copy), ABYSS_OK);
        assert_eq!((copy, laid), (0, [0.0; 7]), "nothing drawn, nothing laid out");
        assert_eq!(
            abyss_ui_canvas_laid(world, 0, &mut laid, &mut copy),
            AbyssError::MalformedEntityId(0).code()
        );

        let mut text = [0 as c_char; 16];
        let mut written = 0u32;
        assert_eq!(
            abyss_ui_canvas_rules(world, scene, text.as_mut_ptr(), 16, &mut written),
            ABYSS_OK
        );
        assert_eq!(written, 3, "nothing drawn, no rules: [] and its zero");
        assert_eq!(abyss_ui_canvas_hold(world, scene, 1), ABYSS_OK, "nothing drawn to hold");
        assert_eq!(abyss_ui_canvas_hold(world, 0, 1), AbyssError::MalformedEntityId(0).code());

        abyss_world_destroy(world);
    }
}

/// A video needs a renderer and a quality there is one of; with none being recorded, there is
/// nothing to stop, nothing kept and nothing finished.
#[test]
fn a_video_needs_a_renderer_and_says_how_it_is_recorded() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(core::ptr::null(), &mut world), ABYSS_OK);

        let mut id = u32::MAX;
        let start = |quality: u32, id: &mut u32| {
            abyss_record_start(world, c"clips/a.mp4".as_ptr(), 30, quality, 1, 1, 1, id)
        };
        assert_eq!(start(1, &mut id), AbyssError::NoRenderer.code());
        assert_eq!(start(7, &mut id), AbyssError::InvalidRecording(String::new()).code());
        assert_eq!(
            abyss_record_start(world, ptr::null(), 30, 1, 1, 1, 1, &mut id),
            AbyssError::NullArgument("path").code()
        );
        assert_eq!(id, u32::MAX, "no number given");

        let (mut state, mut seconds) = (u32::MAX, f64::NAN);
        assert_eq!(abyss_record_state(world, &mut state, &mut seconds), ABYSS_OK);
        assert_eq!((state, seconds), (0, 0.0));
        assert_eq!(abyss_record_stop(world), ABYSS_OK, "nothing to stop is no mistake");
        let (mut pictures, mut written, mut taken) = (u64::MAX, -1, -1);
        let (mut path, mut needed) = ([0 as c_char; 16], u32::MAX);
        assert_eq!(
            abyss_record_finished(
                world,
                &mut id,
                &mut pictures,
                &mut written,
                path.as_mut_ptr(),
                16,
                &mut needed,
                &mut taken
            ),
            ABYSS_OK
        );
        assert_eq!((taken, needed), (0, 0), "none finished");

        abyss_world_destroy(world);
    }
}

/// A finished video is said with the path it was written to, and taken where that fits; where it
/// does not, the room it needs is said, and it is left to be taken.
#[test]
fn a_finished_video_says_where_it_was_written_where_its_path_fits() {
    use abyss_core::record::Finished;

    /// Whether `finished` is taken with `capacity` bytes at `path`, and what is said of it: its
    /// number, pictures, whether it was written, the bytes its path needs and `out_taken`.
    fn said(finished: &Finished, path: *mut c_char, capacity: u32) -> (bool, [u64; 5]) {
        let (mut id, mut pictures, mut written, mut needed, mut taken) = (0, 0, -1, 0, -1);
        // SAFETY: each pointer is to a live local, and `path` null or as long as `capacity`.
        let took = unsafe {
            capture::write_finished(
                Some(finished),
                &mut id,
                &mut pictures,
                &mut written,
                path,
                capacity,
                &mut needed,
                &mut taken,
            )
        }
        .unwrap();
        let wrote = [u64::from(id), pictures, written as u64, u64::from(needed), taken as u64];
        (took, wrote)
    }

    let finished = Finished { id: 4, path: "clips/a.webm".into(), pictures: 90, failed: None };
    let mut path = [0 as c_char; 13];

    let (took, [id, _, _, needed, taken]) = said(&finished, path.as_mut_ptr(), 12);
    assert!(!took, "a byte short of its terminator");
    assert_eq!((id, needed, taken), (0, 13, 0), "left, nothing else said but its room");
    let (took, [_, _, _, needed, _]) = said(&finished, ptr::null_mut(), 0);
    assert!(!took);
    assert_eq!(needed, 13, "no room at all asks how much");

    let (took, wrote) = said(&finished, path.as_mut_ptr(), 13);
    assert!(took);
    assert_eq!(wrote, [4, 90, 1, 13, 1]);
    // SAFETY: written above, terminated.
    assert_eq!(unsafe { CStr::from_ptr(path.as_ptr()) }.to_str(), Ok("clips/a.webm"));

    let failed = Finished { failed: Some("the disk is full".into()), ..finished };
    let (took, [_, _, written, _, _]) = said(&failed, path.as_mut_ptr(), 13);
    assert!(took);
    assert_eq!(written, 0, "not written");
}

#[test]
fn a_preview_needs_a_renderer_and_takes_a_model_and_an_orbit() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(core::ptr::null(), &mut world), ABYSS_OK);

        for stage in [0, 1] {
            assert_eq!(
                abyss_preview_show(world, stage, 15, 64, 32, 1.0),
                AbyssError::NoRenderer.code()
            );
            assert_eq!(abyss_preview_hide(world, stage), ABYSS_OK, "nothing to hide is no mistake");
            assert_eq!(abyss_preview_adopt(world, stage, 0), ABYSS_OK, "no model");
            assert_eq!(
                abyss_preview_adopt(world, stage, u64::MAX),
                AbyssError::EntityNotFound(u64::MAX).code(),
                "no such entity"
            );
            assert_eq!(abyss_preview_orbit(world, stage, 30.0, 15.0, 1.0), ABYSS_OK);
            assert_ne!(
                abyss_preview_orbit(world, stage, 30.0, 15.0, 0.0),
                ABYSS_OK,
                "no zoom at all"
            );
            assert_eq!(abyss_preview_light(world, stage, 0), ABYSS_OK, "its light off");
            assert_eq!(abyss_preview_light(world, stage, 1), ABYSS_OK, "and on");
            assert_eq!(abyss_preview_reframe(world, stage), ABYSS_OK, "framed afresh");
        }

        // Two previews, and no third.
        let none = AbyssError::InvalidPaintFrame(String::new()).code();
        assert_eq!(abyss_preview_hide(world, 2), none);
        assert_eq!(abyss_preview_adopt(world, 2, 0), none);
        assert_eq!(abyss_preview_orbit(world, 2, 30.0, 15.0, 1.0), none);
        assert_eq!(abyss_preview_light(world, 2, 1), none);
        assert_eq!(abyss_preview_reframe(world, 2), none);
        assert_ne!(abyss_animator_pose(world, 1, 1, 0.5), ABYSS_OK, "no such clip");

        abyss_world_destroy(world);
    }
}

#[test]
fn a_thumbnail_needs_a_renderer_and_none_is_finished_before_one_is_asked_for() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(core::ptr::null(), &mut world), ABYSS_OK);

        let file = std::ffi::CString::new("thumbs/a.png").unwrap();
        assert_eq!(abyss_thumbnail_take(world, 1, file.as_ptr()), AbyssError::NoRenderer.code());
        assert_eq!(
            abyss_thumbnail_take(world, 1, ptr::null()),
            AbyssError::NullArgument("file").code(),
            "a file is needed"
        );

        let (mut root, mut written, mut taken) = (7u64, 7i32, 7i32);
        assert_eq!(abyss_thumbnail_finished(world, &mut root, &mut written, &mut taken), ABYSS_OK);
        assert_eq!(taken, 0, "none asked for, none finished");

        abyss_world_destroy(world);
    }
}

#[test]
fn a_game_view_needs_a_renderer_and_a_camera_says_what_bevy_works_out() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(core::ptr::null(), &mut world), ABYSS_OK);

        assert_eq!(abyss_render_show_game(world, 2, 64, 32, 1.0), AbyssError::NoRenderer.code());

        let mut count = u32::MAX;
        assert_eq!(abyss_render_game_cameras(world, &mut count), ABYSS_OK);
        assert_eq!(count, 0, "a world that draws nothing has no camera drawing");

        count = u32::MAX;
        assert_eq!(abyss_render_unseen_sprites(world, &mut count), ABYSS_OK);
        assert_eq!(count, 0, "a world that draws nothing has no sprite unseen");

        let (mut camera, mut size, mut align) = (0, 0, 0);
        assert_eq!(
            abyss_component_lookup(world, c"Camera".as_ptr(), &mut camera, &mut size, &mut align),
            ABYSS_OK
        );

        let mut buffer = [0u8; 64];
        let mut written = 0;
        let read = |component: u32, buffer: &mut [u8; 64], written: &mut u32| {
            abyss_component_computed_fields(
                world,
                component,
                buffer.as_mut_ptr().cast(),
                buffer.len() as u32,
                written,
            )
        };

        assert_eq!(read(camera, &mut buffer, &mut written), ABYSS_OK);
        let text = CStr::from_bytes_until_nul(&buffer).expect("terminated");
        assert_eq!(text.to_bytes(), br#"["computed"]"#);

        assert_eq!(
            read(u32::MAX, &mut buffer, &mut written),
            AbyssError::ComponentNotRegistered(u32::MAX).code()
        );

        abyss_world_destroy(world);
    }
}

/// A project's sorting layers cross as their file's text and a layer is found by its name; a
/// list that is not one is refused, and the one the world had kept.
#[test]
fn sorting_layers_cross_as_their_files_text() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(core::ptr::null(), &mut world), ABYSS_OK);

        let named = |world, name: &core::ffi::CStr| {
            let (mut layer, mut found) = (u32::MAX, 9u8);
            assert_eq!(
                abyss_sprite_sorting_layer_named(world, name.as_ptr(), &mut layer, &mut found),
                ABYSS_OK
            );
            (layer, found)
        };

        let json =
            c"{\"layers\": [{\"id\": 0, \"name\": \"Default\"}, {\"id\": 5, \"name\": \"Front\"}]}";
        assert_eq!(abyss_sprite_use_sorting_layers(world, json.as_ptr()), ABYSS_OK);
        assert_eq!(named(world, c"Front"), (5, 1));
        assert_eq!(named(world, c"Default"), (0, 1));
        assert_eq!(named(world, c"Back"), (0, 0));

        assert_eq!(
            abyss_sprite_use_sorting_layers(world, c"{\"layers\": []}".as_ptr()),
            AbyssError::InvalidSortingLayers(String::new()).code()
        );
        assert_eq!(named(world, c"Front"), (5, 1), "the list the world had");

        abyss_world_destroy(world);
    }
}

/// A game's actions cross as their file's text; a key and a gamepad written in move them on the
/// next frame, read as every action's state in one call; a map goes off and on; what is not
/// actions, a player or a map is refused, the actions the world had kept.
#[test]
fn input_actions_cross_as_their_files_text_and_their_states_in_one_call() {
    use abyss_core::input::actions::{ActionState, action_flags};
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(core::ptr::null(), &mut world), ABYSS_OK);

        let (mut size, mut buttons, mut axes) = (0, 0, 0);
        assert_eq!(abyss_input_action_layout(&mut size, &mut buttons, &mut axes), ABYSS_OK);
        assert_eq!((size, buttons, axes), (20, 16, 4));

        let json = cr#"{"abyssInput": 1, "maps": [{"id": "00000000000000a1", "name": "Player", "actions": [
                {"id": "00000000000000a2", "name": "Jump", "type": "Button", "bindings": [
                    {"id": "00000000000000a3", "key": "Space"}, {"id": "00000000000000a4", "button": "South"}]},
                {"id": "00000000000000a5", "name": "Move", "type": "Vector2", "bindings": [
                    {"id": "00000000000000a6", "stick": "Left", "deadzone": 0}]}]}]}"#;
        let mut count = 0;
        assert_eq!(abyss_input_use_actions(world, json.as_ptr(), 0, &mut count), ABYSS_OK);
        assert_eq!(count, 2);

        let frame = |world| {
            let mut ran = 0;
            assert_eq!(abyss_bevy_update(world, &mut ran), ABYSS_OK);
            let mut states = [ActionState::default(); 2];
            let mut count = 0;
            assert_eq!(
                abyss_input_action_states(
                    world,
                    0,
                    0,
                    states.as_mut_ptr(),
                    2,
                    &mut count,
                    ptr::null_mut()
                ),
                ABYSS_OK
            );
            assert_eq!(count, 2);
            states
        };

        assert_eq!(
            abyss_input_inject_key(world, abyss_core::input::Key::Space as u32, 1),
            ABYSS_OK
        );
        assert_eq!(frame(world)[0].flags, action_flags::HELD | action_flags::PRESSED);

        let mut pad = 0;
        assert_eq!(abyss_input_inject_pad(world, 0, &mut pad), ABYSS_OK);
        frame(world);
        assert_eq!(abyss_input_inject_pad_axis(world, pad, 1, -0.5), ABYSS_OK);
        assert_eq!(frame(world)[1].y, -0.5);

        assert_eq!(abyss_input_set_map_enabled(world, 0, 0, 0), ABYSS_OK);
        let mut enabled = 9;
        assert_eq!(abyss_input_map_enabled(world, 0, 0, &mut enabled), ABYSS_OK);
        assert_eq!(enabled, 0);
        let states = frame(world);
        assert_eq!(
            (states[0].flags, states[1].flags),
            (action_flags::RELEASED, action_flags::RELEASED)
        );

        // Fewer asked for than there are: as many copied, and how many there are said.
        let mut one = [ActionState::default(); 1];
        assert_eq!(
            abyss_input_action_states(
                world,
                0,
                0,
                one.as_mut_ptr(),
                1,
                &mut count,
                ptr::null_mut()
            ),
            ABYSS_OK
        );
        assert_eq!(count, 2);
        assert_eq!(
            abyss_input_action_states(world, 0, 0, ptr::null_mut(), 0, &mut count, ptr::null_mut()),
            ABYSS_OK
        );

        let refused = AbyssError::InvalidInputActions(String::new()).code();
        assert_eq!(abyss_input_use_actions(world, c"{}".as_ptr(), 0, &mut count), refused);
        assert_eq!(abyss_input_map_enabled(world, 0, 1, &mut enabled), refused);
        assert_eq!(
            abyss_input_action_states(
                world,
                8,
                0,
                one.as_mut_ptr(),
                1,
                &mut count,
                ptr::null_mut()
            ),
            refused
        );
        assert_eq!(abyss_input_inject_key(world, 103, 1), refused);
        assert_eq!(abyss_input_inject_pad_button(world, pad, 16, 1.0), refused);
        assert_eq!(abyss_input_inject_mouse_button(world, 3, 1), refused);
        assert_eq!(abyss_input_set_map_enabled(world, 0, 0, 1), ABYSS_OK, "the actions it had");

        // The keyboard kept from the game; the next key pressed heard all the same.
        assert_eq!(
            abyss_input_set_gate(world, 0, 1, 0, 1, 0, 10.0, 20.0, 300.0, 200.0, 0.0, 0.0),
            ABYSS_OK
        );
        assert_eq!(abyss_input_listen(world, 1, 0x1F), ABYSS_OK);
        assert_eq!(abyss_input_inject_key(world, abyss_core::input::Key::Q as u32, 1), ABYSS_OK);
        let states = frame(world);
        assert_eq!(states[0].flags, 0, "Space is held, and the editor's");
        let (mut kind, mut number, mut sign) = (9, 9, 9);
        assert_eq!(abyss_input_listened(world, &mut kind, &mut number, &mut sign), ABYSS_OK);
        assert_eq!((kind, number, sign), (1, abyss_core::input::Key::Q as u32, 0));
        assert_eq!(abyss_input_listen(world, 0, 0), ABYSS_OK);
        assert_eq!(abyss_input_listened(world, &mut kind, &mut number, &mut sign), ABYSS_OK);
        assert_eq!(kind, 0);
        assert_eq!(
            abyss_input_set_gate(world, 1, 1, 1, 1, 77, 0.0, 0.0, 1.0, 1.0, 0.0, 0.0),
            AbyssError::WindowNotFound(0).code()
        );
        assert_eq!(
            abyss_input_set_gate(world, 1, 1, 1, 0, 0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0),
            ABYSS_OK
        );

        let (mut locked, mut hidden) = (9, 9);
        assert_eq!(abyss_input_set_cursor(world, 1, 0), ABYSS_OK);
        assert_eq!(abyss_input_cursor(world, &mut locked, &mut hidden), ABYSS_OK);
        assert_eq!((locked, hidden), (1, 0));
        assert_eq!(abyss_window_show_cursor(world, 0, 1), AbyssError::WindowNotFound(0).code());

        // Changed while it plays, a map switched on stays on; used again, it starts afresh.
        assert_eq!(abyss_input_set_map_enabled(world, 0, 0, 0), ABYSS_OK);
        assert_eq!(abyss_input_use_actions(world, json.as_ptr(), 1, &mut count), ABYSS_OK);
        assert_eq!(abyss_input_map_enabled(world, 0, 0, &mut enabled), ABYSS_OK);
        assert_eq!(enabled, 0, "kept off");
        assert_eq!(abyss_input_use_actions(world, json.as_ptr(), 0, &mut count), ABYSS_OK);
        assert_eq!(abyss_input_map_enabled(world, 0, 0, &mut enabled), ABYSS_OK);
        assert_eq!(enabled, 1, "as the file says");

        assert_eq!(abyss_input_inject_mouse_motion(world, 1.0, 2.0), ABYSS_OK);
        assert_eq!(abyss_input_inject_scroll(world, 0.0, 1.0), ABYSS_OK);
        assert_eq!(abyss_input_inject_pad_button(world, pad, 0, 1.0), ABYSS_OK);
        assert_eq!(abyss_input_inject_pad_gone(world, pad), ABYSS_OK);

        abyss_world_destroy(world);
    }
}

/// A player's data crosses as names and bytes: written whole into the folder said, read back,
/// deleted; with no folder, refused. A player's own bindings cross as text, and the device last
/// used with the frame's states.
#[test]
fn a_player_s_data_and_bindings_cross_the_abi() {
    use abyss_core::input::actions::{ActionState, DeviceState, device_kind};
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(core::ptr::null(), &mut world), ABYSS_OK);

        let refused = AbyssError::InvalidPlayerData(String::new()).code();
        assert_eq!(abyss_preferences_write(world, c"input.json".as_ptr(), ptr::null(), 0), refused);
        let (mut written, mut has) = (9, 9);
        assert_eq!(
            abyss_preferences_folder(world, ptr::null_mut(), 0, &mut written, &mut has),
            ABYSS_OK
        );
        assert_eq!((written, has), (0, 0));

        let folder = std::env::temp_dir().join(format!("abyss-ffi-player-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&folder);
        let named = std::ffi::CString::new(folder.to_string_lossy().into_owned()).unwrap();
        assert_eq!(abyss_preferences_use_folder(world, named.as_ptr()), ABYSS_OK);
        let mut text = [0 as c_char; 512];
        assert_eq!(
            abyss_preferences_folder(world, text.as_mut_ptr(), 512, &mut written, &mut has),
            ABYSS_OK
        );
        assert_eq!((written as usize, has), (named.as_bytes().len(), 1));

        let bytes = b"{\"a\":1}";
        assert_eq!(
            abyss_preferences_write(
                world,
                c"sub/a.json".as_ptr(),
                bytes.as_ptr(),
                bytes.len() as u32
            ),
            ABYSS_OK
        );
        let (mut out, mut len, mut found) = (ptr::null::<u8>(), 0, 9);
        assert_eq!(
            abyss_preferences_read(world, c"sub/a.json".as_ptr(), &mut out, &mut len, &mut found),
            ABYSS_OK
        );
        assert_eq!((found, core::slice::from_raw_parts(out, len as usize)), (1, &bytes[..]));
        let mut existed = 9;
        assert_eq!(abyss_preferences_delete(world, c"sub/a.json".as_ptr(), &mut existed), ABYSS_OK);
        assert_eq!(existed, 1);
        assert_eq!(
            abyss_preferences_read(world, c"sub/a.json".as_ptr(), &mut out, &mut len, &mut found),
            ABYSS_OK
        );
        assert_eq!(found, 0);
        assert_eq!(
            abyss_preferences_write(world, c"../out.json".as_ptr(), bytes.as_ptr(), 1),
            refused
        );
        assert_eq!(
            abyss_preferences_use_game(world, c"Acme".as_ptr(), c"Rocket".as_ptr()),
            ABYSS_OK
        );
        assert_eq!(abyss_preferences_use_folder(world, ptr::null()), ABYSS_OK);
        assert_eq!(
            abyss_preferences_folder(world, ptr::null_mut(), 0, &mut written, &mut has),
            ABYSS_OK
        );
        assert_eq!(has, 0);
        let _ = std::fs::remove_dir_all(&folder);

        let json = cr#"{"abyssInput": 1, "maps": [{"id": "00000000000000b1", "name": "Player", "actions": [
                {"id": "00000000000000b2", "name": "Jump", "type": "Button", "bindings": [
                    {"id": "00000000000000b3", "key": "Space"}]}]}]}"#;
        let mut count = 0;
        assert_eq!(abyss_input_use_actions(world, json.as_ptr(), 0, &mut count), ABYSS_OK);
        assert_eq!(
            abyss_input_set_overrides(
                world,
                0,
                cr#"[{"binding": "00000000000000b3", "key": "F"}]"#.as_ptr()
            ),
            ABYSS_OK
        );
        assert_eq!(
            abyss_input_set_overrides(
                world,
                0,
                cr#"[{"binding": "00000000000000b9", "key": "F"}]"#.as_ptr()
            ),
            AbyssError::InvalidInputActions(String::new()).code()
        );
        assert_eq!(abyss_input_inject_key(world, abyss_core::input::Key::F as u32, 1), ABYSS_OK);
        let mut ran = 0;
        assert_eq!(abyss_bevy_update(world, &mut ran), ABYSS_OK);
        let mut states = [ActionState::default(); 1];
        let mut device = DeviceState::default();
        assert_eq!(
            abyss_input_action_states(world, 0, 0, states.as_mut_ptr(), 1, &mut count, &mut device),
            ABYSS_OK
        );
        assert_eq!(states[0].x, 1.0, "F is Jump now");
        assert_eq!((device.kind, device.changed), (device_kind::KEYBOARD_MOUSE, 1));

        abyss_world_destroy(world);
    }
}

#[test]
fn a_rename_crosses_as_text_and_a_value_follows_it() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(core::ptr::null(), &mut world), ABYSS_OK);

        let register = |field: &CStr| {
            let fields = [AbyssFieldDescriptor {
                name: field.as_ptr(),
                offset: 0,
                kind: FieldKind::F32 as u32,
                count: 1,
            }];
            let mut id = 0;
            assert_eq!(
                abyss_component_register_described(
                    world,
                    c"Wobble".as_ptr(),
                    4,
                    4,
                    fields.as_ptr(),
                    1,
                    &mut id
                ),
                ABYSS_OK
            );
            id
        };

        let was = register(c"height");
        let entity = (*world).world.spawn_batch(&[was], 1).unwrap()[0];
        (*world).world.write_component(entity.to_bits(), was, 0, &0.25_f32.to_ne_bytes()).unwrap();
        let now = register(c"lift");

        let mut buffer = [0u8; 256];
        let mut written = 0;
        assert_eq!(
            abyss_component_mapping(
                world,
                was,
                now,
                c"height\tlift\n".as_ptr(),
                buffer.as_mut_ptr().cast(),
                buffer.len() as u32,
                &mut written,
            ),
            ABYSS_OK
        );
        let text = CStr::from_bytes_until_nul(&buffer).expect("terminated").to_str().unwrap();
        assert!(text.contains(r#""renamed":[["height","lift"]]"#), "{text}");

        let mut moved = 0;
        assert_eq!(
            abyss_component_move(world, was, now, c"height\tlift\n".as_ptr(), &mut moved),
            ABYSS_OK
        );
        assert_eq!(moved, 1);

        let mut bytes = [0u8; 4];
        (*world).world.read_component(entity.to_bits(), now, &mut bytes).unwrap();
        assert_eq!(f32::from_ne_bytes(bytes), 0.25);

        abyss_world_destroy(world);
    }
}

#[test]
fn rejects_a_bad_component_layout() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(core::ptr::null(), &mut world), ABYSS_OK);

        let mut id = 0;
        // Size 12 is not a multiple of align 8: Bevy would assert, so the engine refuses it.
        let code = abyss_component_register(world, c"Bad".as_ptr(), 12, 8, &mut id);
        assert_eq!(code, AbyssError::InvalidLayout { size: 12, align: 8 }.code());

        abyss_world_destroy(world);
    }
}

#[test]
fn detects_stale_chunks_via_the_version_stamp() {
    unsafe {
        let mut world = ptr::null_mut();
        abyss_world_create(core::ptr::null(), &mut world);

        let mut marker = 0;
        abyss_component_register(world, c"Marker".as_ptr(), 4, 4, &mut marker);
        abyss_entity_spawn_batch(world, &marker, 1, 4);

        let terms = [QueryTerm::read(marker)];
        let mut query = ptr::null_mut();
        abyss_query_create(world, terms.as_ptr(), 1, ptr::null(), 0, &mut query);

        let (mut chunks, mut chunk_count, mut resolved_version) = (ptr::null(), 0, 0);
        abyss_query_resolve(world, query, &mut chunks, &mut chunk_count, &mut resolved_version);

        // A spawn after resolving must move the world past the stamped version, which is how
        // the C# wrapper knows its `Span`s are no longer safe to touch.
        abyss_entity_spawn_batch(world, &marker, 1, 1);

        let mut current_version = 0;
        abyss_world_version(world, &mut current_version);
        assert_ne!(current_version, resolved_version);

        // And the core refuses to re-hand out the stale chunks.
        assert_eq!(
            abyss_query_mark_changed(world, query),
            AbyssError::StalePointers { stamped: 0, current: 0 }.code()
        );

        abyss_query_destroy(query);
        abyss_world_destroy(world);
    }
}

/// Registers a small schedule through the ABI and checks that the conflict graph comes back
/// with the right pairs and the right component names attached.
#[test]
fn schedule_validation_reports_conflicts_across_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        abyss_world_create(core::ptr::null(), &mut world);

        let (mut position, mut velocity, mut health) = (0, 0, 0);
        abyss_component_register(world, c"Position".as_ptr(), 12, 4, &mut position);
        abyss_component_register(world, c"Velocity".as_ptr(), 12, 4, &mut velocity);
        abyss_component_register(world, c"Health".as_ptr(), 8, 4, &mut health);

        // 0: writes Position. 1: reads Position. 2: writes Health.
        let movement = [QueryTerm::write(position), QueryTerm::read(velocity)];
        let render = [QueryTerm::read(position)];
        let damage = [QueryTerm::write(health)];

        let mut ids = [0u32; 3];
        for (i, (name, terms)) in [
            (c"Movement".as_ptr(), &movement[..]),
            (c"Render".as_ptr(), &render[..]),
            (c"Damage".as_ptr(), &damage[..]),
        ]
        .into_iter()
        .enumerate()
        {
            assert_eq!(
                abyss_system_register(
                    world,
                    name,
                    terms.as_ptr(),
                    terms.len() as u32,
                    ptr::null(),
                    0,
                    ptr::null(),
                    0,
                    &mut ids[i],
                ),
                ABYSS_OK
            );
        }

        let mut count = 0;
        abyss_system_count(world, &mut count);
        // Four, not three: the engine registers the optional in-schedule transform resolve
        // into every world ahead of any caller's system. It touches none of these
        // components, so it clashes with none.
        assert_eq!(count, 4);

        let mut conflicts = ptr::null();
        let mut conflict_count = 0;
        assert_eq!(abyss_schedule_conflicts(world, &mut conflicts, &mut conflict_count), ABYSS_OK);

        assert_eq!(conflict_count, 1, "only Movement and Render should clash");

        let conflict = *conflicts;
        assert_eq!(conflict.first_system, ids[0]);
        assert_eq!(conflict.second_system, ids[1]);
        assert_eq!(conflict.total, 0);
        assert_eq!(conflict.component_count, 1);
        assert_eq!(
            slice::from_raw_parts(conflict.components, conflict.component_count as usize),
            &[position],
            "the conflict must name Position, not just report that one exists",
        );

        // Damage is compatible with both of the others.
        let mut compatible = 0;
        abyss_system_compatible(world, ids[2], ids[0], &mut compatible);
        assert_eq!(compatible, 1);
        abyss_system_compatible(world, ids[0], ids[1], &mut compatible);
        assert_eq!(compatible, 0);

        // Clearing after a count keeps the systems before it: the engine's, and Movement.
        assert_eq!(abyss_system_clear_after(world, 2), ABYSS_OK);
        abyss_system_count(world, &mut count);
        assert_eq!(count, 2);

        // Clearing takes the caller's systems and leaves the engine's, which is why one
        // remains rather than none.
        abyss_system_clear(world);
        abyss_system_count(world, &mut count);
        assert_eq!(count, 1);

        abyss_world_destroy(world);
    }
}

#[test]
fn filters_narrow_matching_across_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        abyss_world_create(core::ptr::null(), &mut world);

        let (mut position, mut player) = (0, 0);
        abyss_component_register(world, c"Position".as_ptr(), 12, 4, &mut position);
        abyss_component_register(world, c"Player".as_ptr(), 1, 1, &mut player);

        abyss_entity_spawn_batch(world, [position, player].as_ptr(), 2, 5);
        abyss_entity_spawn_batch(world, &position, 1, 9);

        let terms = [QueryTerm::read(position)];
        let filters = [QueryFilter::with(player)];

        let mut query = ptr::null_mut();
        assert_eq!(
            abyss_query_create(world, terms.as_ptr(), 1, filters.as_ptr(), 1, &mut query),
            ABYSS_OK
        );

        let (mut chunks, mut chunk_count, mut version) = (ptr::null(), 0, 0);
        abyss_query_resolve(world, query, &mut chunks, &mut chunk_count, &mut version);

        let total: u32 =
            slice::from_raw_parts(chunks, chunk_count as usize).iter().map(|c| c.count).sum();
        assert_eq!(total, 5, "the Without-Player entities must not match");

        abyss_query_destroy(query);
        abyss_world_destroy(world);
    }
}

#[test]
fn borrow_checking_is_reported_and_enforced_across_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        abyss_world_create(core::ptr::null(), &mut world);

        let mut position = 0;
        abyss_component_register(world, c"Position".as_ptr(), 12, 4, &mut position);
        abyss_entity_spawn_batch(world, &position, 1, 4);

        let mut enabled = 1;
        abyss_world_borrow_checking(world, &mut enabled);
        assert_eq!(enabled, 0, "borrow checking must be off unless asked for");

        assert_eq!(abyss_world_set_borrow_checking(world, 1), ABYSS_OK);
        abyss_world_borrow_checking(world, &mut enabled);
        assert_eq!(enabled, 1);

        let terms = [QueryTerm::write(position)];
        let (mut first, mut second) = (ptr::null_mut(), ptr::null_mut());
        abyss_query_create(world, terms.as_ptr(), 1, ptr::null(), 0, &mut first);
        abyss_query_create(world, terms.as_ptr(), 1, ptr::null(), 0, &mut second);

        let (mut chunks, mut chunk_count, mut version) = (ptr::null(), 0, 0);
        assert_eq!(
            abyss_query_resolve(world, first, &mut chunks, &mut chunk_count, &mut version),
            ABYSS_OK
        );

        assert_eq!(
            abyss_query_resolve(world, second, &mut chunks, &mut chunk_count, &mut version),
            AbyssError::ConflictingBorrow { component: 0, table: 0, requested_write: true }.code(),
            "two live writers of the same column must be refused",
        );

        assert_eq!(abyss_query_release(world, first), ABYSS_OK);
        assert_eq!(
            abyss_query_resolve(world, second, &mut chunks, &mut chunk_count, &mut version),
            ABYSS_OK
        );

        abyss_query_destroy(first);
        abyss_query_destroy(second);
        abyss_world_destroy(world);
    }
}

/// The field table has to survive the boundary intact, because it is the only thing standing
/// between C# and a guessed layout.
#[test]
fn engine_component_fields_cross_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        abyss_world_create(core::ptr::null(), &mut world);

        let (mut probe, mut size, mut align) = (0, 0, 0);
        assert_eq!(
            abyss_component_lookup(
                world,
                c"LayoutProbe".as_ptr(),
                &mut probe,
                &mut size,
                &mut align,
            ),
            ABYSS_OK
        );

        let mut fields =
            [AbyssFieldDescriptor { name: ptr::null(), offset: 0, kind: 0, count: 0 }; 4];

        let (mut written, mut total) = (0, 0);
        assert_eq!(
            abyss_component_fields(world, probe, fields.as_mut_ptr(), 4, &mut written, &mut total,),
            ABYSS_OK
        );
        assert_eq!((written, total), (4, 4));

        let named = |want: &str| {
            fields
                .iter()
                .find(|f| CStr::from_ptr(f.name).to_str().unwrap() == want)
                .unwrap_or_else(|| panic!("no field {want}"))
        };

        // The probe exists for exactly this assertion: the compiler reordered it, so a C#
        // mirror written in declaration order would have read `scale` from offset 1.
        assert_ne!(named("flag").offset, 0);
        assert_eq!(named("scale").offset % 8, 0);
        assert_eq!(named("scale").kind, abyss_core::FieldKind::F64 as u32);
        assert_eq!(named("weight").count, 1);

        // A buffer too small is filled as far as it goes, never past, and says how much more
        // there was.
        let mut one = [AbyssFieldDescriptor { name: ptr::null(), offset: 0, kind: 0, count: 0 }; 1];
        assert_eq!(
            abyss_component_fields(world, probe, one.as_mut_ptr(), 1, &mut written, &mut total),
            ABYSS_OK
        );
        assert_eq!((written, total), (1, 4));

        abyss_world_destroy(world);
    }
}

/// The frame loop, driven across the ABI exactly as a C# host drives it.
///
/// This is the reentrancy claim at the only place it counts: the callback is a plain
/// `extern "C"` function that reaches back through the *same handle* it was started with, and
/// every call it makes takes its borrow and releases it as usual. A world that were still
/// borrowed by the runner would fail these with `AppIsDriving` rather than aliasing quietly.
#[test]
fn a_host_drives_its_frames_from_inside_bevys_loop() {
    use std::sync::atomic::{AtomicU32, Ordering};

    // The callback is a bare function pointer, so what it needs is reached through statics
    // rather than captured. A test's own state, not a pattern for callers: a real host passes
    // its state through `user_data`, which is what the C# binding does.
    static FRAMES: AtomicU32 = AtomicU32::new(0);
    static ENTITIES: AtomicU32 = AtomicU32::new(0);
    static FAILURES: AtomicU32 = AtomicU32::new(0);

    extern "C" fn frame(user_data: *mut c_void, time: *const abyss_core::time::FrameTime) -> i32 {
        let world = user_data.cast::<AbyssWorldHandle>();
        // SAFETY: the engine hands a frame's time valid for the call.
        let delta = unsafe { (*time).unscaled_delta };

        if delta < 0.0 {
            FAILURES.fetch_add(1, Ordering::SeqCst);
        }

        // Re-entering the handle Bevy is currently driving. Everything here is an ordinary
        // FFI call; none of it knows it is being made from inside a Bevy system.
        let mut count = 0;
        unsafe {
            let mut component = 0;
            if abyss_component_register(world, c"Position".as_ptr(), 12, 4, &mut component)
                != ABYSS_OK
            {
                FAILURES.fetch_add(1, Ordering::SeqCst);
            }

            let ids = [component];
            if abyss_entity_spawn_batch(world, ids.as_ptr(), 1, 2) != ABYSS_OK {
                FAILURES.fetch_add(1, Ordering::SeqCst);
            }

            if abyss_world_entity_count(world, &mut count) != ABYSS_OK {
                FAILURES.fetch_add(1, Ordering::SeqCst);
            }
        }

        ENTITIES.store(count, Ordering::SeqCst);
        i32::from(FRAMES.fetch_add(1, Ordering::SeqCst) + 1 == 3)
    }

    unsafe {
        let mut world = ptr::null_mut();
        abyss_world_create(core::ptr::null(), &mut world);

        // The headless runner stands in for `bevy_winit`: a runner that owns the loop, which
        // is the only part of a window this has to be tested against.
        let handle = &mut *world;
        handle
            .world
            .app_mut()
            .unwrap()
            .add_plugins(bevy_app::ScheduleRunnerPlugin::run_loop(core::time::Duration::ZERO));

        let mut exit = -1;
        assert_eq!(
            abyss_app_run(world, Some(frame), None, world.cast::<c_void>(), &mut exit),
            ABYSS_OK
        );

        assert_eq!(exit, 0);
        assert_eq!(FRAMES.load(Ordering::SeqCst), 3);
        assert_eq!(FAILURES.load(Ordering::SeqCst), 0, "an FFI call from the callback failed");
        assert_eq!(ENTITIES.load(Ordering::SeqCst), 6, "three frames spawning two each");

        // Terminal, and it says so rather than handing back an empty world.
        let mut count = 0;
        assert_eq!(abyss_world_entity_count(world, &mut count), AbyssError::AppExited.code());

        abyss_world_destroy(world);
    }
}

/// A Bevy frame runs across the boundary and stamps the world.
///
/// Nothing is installed in this world's `Update`, so the frame does no work - which is the
/// point: the version still moves, because what a plugin's systems did is not something the
/// engine can ask about, and treating every Bevy frame as structural is the only safe rule.
#[test]
fn a_bevy_frame_crosses_the_abi_and_invalidates() {
    unsafe {
        let mut world = ptr::null_mut();
        abyss_world_create(core::ptr::null(), &mut world);

        let mut before = 0;
        abyss_world_version(world, &mut before);

        let mut ran = 0;
        assert_eq!(abyss_bevy_update(world, &mut ran), ABYSS_OK);
        assert_eq!(ran, 1, "no plugin is initializing, so the frame must have run");

        let mut after = 0;
        abyss_world_version(world, &mut after);
        assert_ne!(after, before);

        assert_ne!(abyss_bevy_update(ptr::null_mut(), &mut ran), ABYSS_OK);

        abyss_world_destroy(world);
    }
}

/// A message written across the boundary is read back across it, in any script, and a buffer
/// too small for it is told how big to be.
#[test]
fn a_message_crosses_the_abi_both_ways() {
    let target = "game";
    let message = "Привет — a message longer than the first buffer";

    unsafe {
        let mut from = 0;
        assert_eq!(abyss_log_latest(&mut from), ABYSS_OK);

        assert_eq!(
            abyss_log_write(
                3,
                target.as_ptr(),
                target.len() as u32,
                message.as_ptr(),
                message.len() as u32,
            ),
            ABYSS_OK
        );

        // Walk forward to it: other tests are writing to the same log.
        let mut after = from;
        let mut small = [0u8; 8];
        let (mut entry, mut found) = (AbyssLogEntry::default(), 0);

        loop {
            assert_eq!(
                abyss_log_read(
                    after,
                    &mut entry,
                    small.as_mut_ptr(),
                    small.len() as u32,
                    &mut found
                ),
                ABYSS_OK
            );
            assert_eq!(found, 1, "the message was never read back");

            if entry.target_len as usize == target.len()
                && entry.message_len as usize == message.len()
            {
                break;
            }

            after = entry.sequence;
        }

        // Too small for it: the entry says so, and nothing was written into the buffer.
        assert_eq!(small, [0u8; 8]);
        assert_eq!(entry.severity, 3);
        assert!(entry.unix_ms > 0);

        let mut text = vec![0u8; (entry.target_len + entry.message_len) as usize];
        assert_eq!(
            abyss_log_read(after, &mut entry, text.as_mut_ptr(), text.len() as u32, &mut found),
            ABYSS_OK
        );
        assert_eq!(&text[..target.len()], target.as_bytes());
        assert_eq!(&text[target.len()..], message.as_bytes());

        // Past the newest there is nothing, which is not an error.
        let mut latest = 0;
        abyss_log_latest(&mut latest);
        assert_eq!(abyss_log_read(latest, &mut entry, ptr::null_mut(), 0, &mut found), ABYSS_OK);
        assert_eq!((found, entry), (0, AbyssLogEntry::default()));

        // A severity the ABI does not number, and bytes that are not UTF-8, are refused.
        assert_eq!(
            abyss_log_write(5, target.as_ptr(), 4, message.as_ptr(), 4),
            AbyssError::UnknownLogSeverity(5).code()
        );
        assert_eq!(
            abyss_log_write(2, target.as_ptr(), 4, [0xffu8, 0xfe].as_ptr(), 2),
            AbyssError::InvalidUtf8.code()
        );
    }
}

/// A component the engine names nowhere crosses the same entry points as one it declares.
///
/// `ReflectProbe` is on no list the engine keeps: the name finds it through Bevy's type
/// registry and its offsets were recovered from a value. The ABI has no idea, which is the
/// property worth a test of its own - the seam was built at the table rather than at the
/// producer, so a third producer cost the boundary nothing.
#[test]
fn a_component_the_engine_never_names_crosses_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        abyss_world_create(core::ptr::null(), &mut world);

        // Not the engine's, so the binding that checks a mirror against the engine's own
        // declaration does not find it - and the general lookup does.
        let (mut probe, mut size, mut align) = (0, 0, 0);
        assert_eq!(
            abyss_engine_component_lookup(
                world,
                c"ReflectProbe".as_ptr(),
                &mut probe,
                &mut size,
                &mut align,
            ),
            AbyssError::EngineComponentNotFound(String::new()).code()
        );
        assert_eq!(
            abyss_component_lookup(
                world,
                c"ReflectProbe".as_ptr(),
                &mut probe,
                &mut size,
                &mut align,
            ),
            ABYSS_OK
        );

        let (mut traits, mut found) = (0, 0);
        assert_eq!(abyss_component_traits(world, probe, &mut traits, &mut found), ABYSS_OK);
        assert_eq!(found, 1);
        assert_eq!(
            traits,
            abyss_core::inspect::COMPONENT_IS_RUST | abyss_core::inspect::COMPONENT_CAN_BE_ADDED,
            "a Rust type with a default and an enum and a string in it, each kept as a choice \
                 — neither plain data nor the engine's own, and nothing of it left out"
        );

        // It owns a `String`, so zeroes are not a value of it and the spawn says so.
        let ids = [probe];
        assert_eq!(
            abyss_entity_spawn_batch(world, ids.as_ptr(), 1, 1),
            AbyssError::ComponentNotPlainData(probe).code()
        );

        let mut fields =
            vec![AbyssFieldDescriptor { name: ptr::null(), offset: 0, kind: 0, count: 0 }; 8];

        let (mut written, mut count) = (0, 0);
        assert_eq!(
            abyss_component_fields(
                world,
                probe,
                fields.as_mut_ptr(),
                fields.len() as u32,
                &mut written,
                &mut count,
            ),
            ABYSS_OK
        );
        assert!(count >= 4, "got {count} fields");
        assert_eq!(written, count);

        let named = |want: &str| {
            fields[..written as usize]
                .iter()
                .find(|f| CStr::from_ptr(f.name).to_str().unwrap() == want)
                .unwrap_or_else(|| panic!("no field {want}"))
        };

        // A nested struct's field, named through the dot and carrying a real offset.
        assert_eq!(named("offset.x").kind, abyss_core::FieldKind::F32 as u32);
        assert_eq!(named("channels").count, 2);

        abyss_world_destroy(world);
    }
}

/// The resource half of the same guard rail, and the reason the fetch takes terms rather than
/// bare ids: a borrow has to know whether it is shared or exclusive.
#[test]
fn resource_borrows_are_tracked_across_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        abyss_world_create(core::ptr::null(), &mut world);

        let mut gravity = 0;
        abyss_resource_register(world, c"Gravity".as_ptr(), 4, 4, &mut gravity);
        abyss_resource_insert(world, gravity);
        abyss_world_set_borrow_checking(world, 1);

        let write = [ResourceTerm::write(gravity)];
        let read = [ResourceTerm::read(gravity)];
        let mut pointer = ptr::null_mut();

        assert_eq!(abyss_resource_pointers(world, write.as_ptr(), 1, &mut pointer), ABYSS_OK);
        assert_eq!(
            abyss_resource_pointers(world, read.as_ptr(), 1, &mut pointer),
            AbyssError::ConflictingResourceBorrow { resource: gravity, requested_write: false }
                .code(),
            "a reader must not see a resource somebody is writing",
        );

        assert_eq!(abyss_resource_release(world, write.as_ptr(), 1), ABYSS_OK);
        assert_eq!(abyss_resource_pointers(world, read.as_ptr(), 1, &mut pointer), ABYSS_OK);

        abyss_world_destroy(world);
    }
}

/// Resources and components are numbered out of one id pool but borrowed in two spaces, so a
/// component borrow must never stand in the way of a resource one. In a real world the two
/// ids differ anyway; what this pins is that the *error* names the right kind, which is what
/// a developer has to act on.
#[test]
fn a_component_borrow_does_not_block_a_resource() {
    unsafe {
        let mut world = ptr::null_mut();
        abyss_world_create(core::ptr::null(), &mut world);

        let mut position = 0;
        abyss_component_register(world, c"Position".as_ptr(), 12, 4, &mut position);
        abyss_entity_spawn_batch(world, &position, 1, 4);

        let mut gravity = 0;
        abyss_resource_register(world, c"Gravity".as_ptr(), 4, 4, &mut gravity);
        abyss_resource_insert(world, gravity);
        abyss_world_set_borrow_checking(world, 1);

        let terms = [QueryTerm::write(position)];
        let mut query = ptr::null_mut();
        abyss_query_create(world, terms.as_ptr(), 1, ptr::null(), 0, &mut query);

        let (mut chunks, mut chunk_count, mut version) = (ptr::null(), 0, 0);
        abyss_query_resolve(world, query, &mut chunks, &mut chunk_count, &mut version);

        let resources = [ResourceTerm::write(gravity)];
        let mut pointer = ptr::null_mut();
        assert_eq!(
            abyss_resource_pointers(world, resources.as_ptr(), 1, &mut pointer),
            ABYSS_OK,
            "a live component borrow says nothing about resources",
        );

        abyss_query_destroy(query);
        abyss_world_destroy(world);
    }
}

#[test]
fn resources_round_trip_across_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        abyss_world_create(core::ptr::null(), &mut world);

        let mut gravity = 0;
        assert_eq!(
            abyss_resource_register(world, c"Gravity".as_ptr(), 4, 4, &mut gravity),
            ABYSS_OK
        );

        let mut present = 1;
        abyss_resource_has(world, gravity, &mut present);
        assert_eq!(present, 0, "registration does not supply a value");

        // Reading before inserting is a named error, not a null pointer.
        let term = ResourceTerm::write(gravity);
        let mut pointer = ptr::null_mut();
        assert_eq!(
            abyss_resource_pointers(world, &term, 1, &mut pointer),
            AbyssError::ResourceNotInserted(gravity).code()
        );
        assert!(pointer.is_null(), "a failed fetch must not write the output");

        assert_eq!(abyss_resource_insert(world, gravity), ABYSS_OK);
        abyss_resource_has(world, gravity, &mut present);
        assert_eq!(present, 1);

        assert_eq!(abyss_resource_pointers(world, &term, 1, &mut pointer), ABYSS_OK);
        assert!(!pointer.is_null());

        *pointer.cast::<f32>() = 9.81;

        let mut again = ptr::null_mut();
        abyss_resource_pointers(world, &term, 1, &mut again);
        assert_eq!(*again.cast::<f32>(), 9.81, "the write must land in Bevy storage");

        // A resource is not a game entity.
        let mut entities = 99;
        abyss_world_entity_count(world, &mut entities);
        assert_eq!(entities, 0);

        let mut removed = 0;
        assert_eq!(abyss_resource_remove(world, gravity, &mut removed), ABYSS_OK);
        assert_eq!(removed, 1);

        // Let go of with its entity, given a value again first.
        assert_eq!(abyss_resource_insert(world, gravity), ABYSS_OK);
        assert_eq!(abyss_resource_forget(world, gravity, &mut removed), ABYSS_OK);
        assert_eq!(removed, 1);
        abyss_resource_has(world, gravity, &mut present);
        assert_eq!(present, 0);

        abyss_world_destroy(world);
    }
}

#[test]
fn resource_only_systems_register_and_conflict() {
    unsafe {
        let mut world = ptr::null_mut();
        abyss_world_create(core::ptr::null(), &mut world);

        let mut clock = 0;
        abyss_resource_register(world, c"Clock".as_ptr(), 8, 8, &mut clock);
        abyss_resource_insert(world, clock);

        let writes = [ResourceTerm::write(clock)];
        let reads = [ResourceTerm::read(clock)];

        let (mut a, mut b) = (0, 0);
        assert_eq!(
            abyss_system_register(
                world,
                c"Advance".as_ptr(),
                ptr::null(),
                0,
                ptr::null(),
                0,
                writes.as_ptr(),
                1,
                &mut a,
            ),
            ABYSS_OK,
            "a system touching only resources is legitimate"
        );
        assert_eq!(
            abyss_system_register(
                world,
                c"Read".as_ptr(),
                ptr::null(),
                0,
                ptr::null(),
                0,
                reads.as_ptr(),
                1,
                &mut b,
            ),
            ABYSS_OK
        );

        let mut compatible = 1;
        abyss_system_compatible(world, a, b, &mut compatible);
        assert_eq!(compatible, 0, "a resource writer and reader must conflict");

        abyss_world_destroy(world);
    }
}

/// An inspector's questions cross the ABI: what is here, what does it carry, what is inside it.
///
/// Driven in the order a panel asks them, because that order is the contract: page the
/// entities, take one, list its components, name them, ask for a field table, read the bytes,
/// decode a field at the offset the engine gave, write a new value back.
#[test]
fn an_inspector_reads_and_writes_across_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(core::ptr::null(), &mut world), ABYSS_OK);

        let mut transform = 0;
        let mut size = 0;
        let mut align = 0;
        assert_eq!(
            abyss_engine_component_lookup(
                world,
                c"Transform".as_ptr(),
                &mut transform,
                &mut size,
                &mut align
            ),
            ABYSS_OK
        );

        let ids = [transform];
        assert_eq!(abyss_entity_spawn_batch(world, ids.as_ptr(), 1, 1), ABYSS_OK);

        // Page the world. Asking with a null buffer is how a caller sizes its own.
        let mut written = 0;
        let mut total = 0;
        assert_eq!(
            abyss_world_entities(world, 0, ptr::null_mut(), 0, &mut written, &mut total),
            ABYSS_OK
        );
        assert_eq!(written, 0);
        assert!(total >= 1);

        let mut page = vec![abyss_core::inspect::EntityRow::default(); total as usize];
        assert_eq!(
            abyss_world_entities(world, 0, page.as_mut_ptr(), total, &mut written, &mut total),
            ABYSS_OK
        );
        assert_eq!(written, total);

        // Find the one carrying a transform, which is the one just spawned.
        let mut components = vec![0u32; 32];
        let mut found = 0;
        let entity = page
            .iter()
            .map(|row| row.bits)
            .find(|entity| {
                let mut count = 0;
                abyss_entity_components(
                    world,
                    *entity,
                    components.as_mut_ptr(),
                    components.len() as u32,
                    &mut found,
                    &mut count,
                ) == ABYSS_OK
                    && components[..found as usize].contains(&transform)
            })
            .expect("the spawned entity is in the page");

        // Its row names an archetype, and asking the archetype gives the answer asking the
        // entity gave - which is what lets a search ask once per archetype instead.
        let row = page.iter().find(|row| row.bits == entity).expect("its row");
        let mut carried = vec![0u32; 32];
        let mut carried_count = 0;
        let mut carried_total = 0;
        assert_eq!(
            abyss_archetype_components(
                world,
                row.archetype,
                carried.as_mut_ptr(),
                carried.len() as u32,
                &mut carried_count,
                &mut carried_total
            ),
            ABYSS_OK
        );
        assert_eq!(carried[..carried_count as usize], components[..found as usize]);

        // A number nothing built is refused by code, the same as any other missing thing.
        assert_eq!(
            abyss_archetype_components(
                world,
                u32::MAX,
                carried.as_mut_ptr(),
                carried.len() as u32,
                &mut carried_count,
                &mut carried_total
            ),
            AbyssError::ArchetypeNotFound(u32::MAX).code()
        );

        // It has a name, which is only true because `bevy_ecs`'s debug feature is on.
        let mut needed = 0;
        assert_eq!(
            abyss_component_name(world, transform, ptr::null_mut(), 0, &mut needed),
            ABYSS_OK
        );
        let mut name = vec![0u8; needed as usize];
        assert_eq!(
            abyss_component_name(world, transform, name.as_mut_ptr().cast(), needed, &mut needed),
            ABYSS_OK
        );
        assert_eq!(&name[..name.len() - 1], b"Transform");

        // And a field table, found by id rather than by name.
        let mut fields =
            vec![AbyssFieldDescriptor { name: ptr::null(), offset: 0, kind: 0, count: 0 }; 32];
        let mut field_total = 0;
        assert_eq!(
            abyss_component_fields(
                world,
                transform,
                fields.as_mut_ptr(),
                fields.len() as u32,
                &mut written,
                &mut field_total
            ),
            ABYSS_OK
        );
        assert!(field_total > 0);

        let translation_x = fields[..written as usize]
            .iter()
            .find(|field| core::ffi::CStr::from_ptr(field.name).to_str() == Ok("translation.x"))
            .expect("a described translation")
            .offset;

        // Read the bytes and decode the field where the engine said it is.
        let mut bytes = vec![0u8; size as usize];
        assert_eq!(
            abyss_entity_component_read(
                world,
                entity,
                transform,
                bytes.as_mut_ptr(),
                size,
                &mut written
            ),
            ABYSS_OK
        );
        assert_eq!(written, size);

        let at = translation_x as usize;
        assert_eq!(f32::from_ne_bytes(bytes[at..at + 4].try_into().unwrap()), 0.0);

        // Write one back, the way a drag does.
        let value = 4.5f32.to_ne_bytes();
        assert_eq!(
            abyss_entity_component_write(
                world,
                entity,
                transform,
                translation_x,
                value.as_ptr(),
                4
            ),
            ABYSS_OK
        );

        assert_eq!(
            abyss_entity_component_read(
                world,
                entity,
                transform,
                bytes.as_mut_ptr(),
                size,
                &mut written
            ),
            ABYSS_OK
        );
        assert_eq!(f32::from_ne_bytes(bytes[at..at + 4].try_into().unwrap()), 4.5);

        // Writing into the transform's tail padding is refused, even though it is inside the
        // component: what is in the gap between two fields is the compiler's business.
        assert_ne!(
            abyss_entity_component_write(world, entity, transform, size - 4, value.as_ptr(), 4),
            ABYSS_OK
        );

        abyss_world_destroy(world);
    }
}

/// How a file should be read crosses the boundary as a struct, and null means nothing.
///
/// **Null is the interesting half.** Every load this engine has ever made passed no settings,
/// and the version of this feature that made a caller build a "say nothing" value would have
/// been a version where forgetting to is a silent change in how a project loads.
#[test]
fn import_settings_cross_the_abi() {
    const CHECKER: &[u8] = include_bytes!("../../../../assets/textures/checker.png");

    let root = std::env::temp_dir().join("abyss-ffi-import");
    std::fs::create_dir_all(root.join("textures")).expect("a temp directory");
    std::fs::write(root.join("textures").join("checker.png"), CHECKER).expect("the fixture");
    let root = std::ffi::CString::new(root.to_str().unwrap()).expect("a path with no nulls");

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(&assets_at(root.as_ptr()), &mut world), ABYSS_OK);

        let mut plain = u64::MAX;
        assert_eq!(
            abyss_asset_load_image(
                world,
                c"textures/checker.png".as_ptr(),
                ptr::null(),
                &mut plain
            ),
            ABYSS_OK
        );
        assert_ne!(plain, u64::MAX);

        // And a struct that says something reaches the loader, which the core's own tests
        // prove is honored. Here the claim is only that it crosses.
        let nearest = abyss_core::import::ImportSettings {
            filter: abyss_core::import::ImportFilter::Point as u32,
            ..Default::default()
        };

        let mut sampled = u64::MAX;
        assert_eq!(
            abyss_asset_load_image(world, c"textures/blocks.png".as_ptr(), &nearest, &mut sampled),
            ABYSS_OK
        );
        assert_ne!(sampled, plain, "a second file is a second id");

        // A number this build does not name is refused rather than guessed at, and nothing is
        // written to the out parameter when it is.
        let unknown = abyss_core::import::ImportSettings { wrap: 9, ..Default::default() };
        let mut refused = u64::MAX;
        assert_ne!(
            abyss_asset_load_image(world, c"textures/other.png".as_ptr(), &unknown, &mut refused),
            ABYSS_OK
        );
        assert_eq!(refused, u64::MAX, "no id was written for a refused load");

        abyss_world_destroy(world);
    }
}
/// A frame of triangles crosses as three spans and comes back as a count.
///
/// The count is the point. It is what reached a mesh rather than what was submitted, so a
/// caller can tell a frame that was clipped away from a frame that never arrived - and those
/// two look identical from the other side of the boundary otherwise.
#[test]
fn a_painted_frame_crosses_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(&assets_at(ptr::null()), &mut world), ABYSS_OK);

        // Drawing before enabling says so rather than doing nothing quietly.
        let mut refused = u32::MAX;
        assert_ne!(
            abyss_paint_submit(world, ptr::null(), 0, ptr::null(), 0, ptr::null(), 0, &mut refused),
            ABYSS_OK
        );

        assert_eq!(abyss_paint_enable(world, ptr::null_mut()), ABYSS_OK);

        let corner = |x: f32, y: f32| abyss_core::paint::PaintVertex {
            x,
            y,
            u: 0.0,
            v: 0.0,
            color: 0xffff_ffff,
        };
        let vertices = [corner(0.0, 0.0), corner(64.0, 0.0), corner(0.0, 64.0)];
        let indices: [u32; 3] = [0, 1, 2];
        let batches = [abyss_core::paint::PaintBatch {
            clip_min_x: 0.0,
            clip_min_y: 0.0,
            clip_max_x: 1280.0,
            clip_max_y: 720.0,
            index_offset: 0,
            index_count: 3,
            texture: abyss_core::paint::WHITE_TEXTURE,
            reserved: 0,
        }];

        let mut drawn = u32::MAX;
        assert_eq!(
            abyss_paint_submit(
                world,
                vertices.as_ptr(),
                vertices.len() as u32,
                indices.as_ptr(),
                indices.len() as u32,
                batches.as_ptr(),
                batches.len() as u32,
                &mut drawn
            ),
            ABYSS_OK
        );
        assert_eq!(drawn, 1);

        let mut calls = u32::MAX;
        assert_eq!(abyss_paint_draw_calls(world, &mut calls), ABYSS_OK);
        assert_eq!(calls, 1, "one texture is one draw call");

        // A texture that is not four bytes a pixel is refused rather than read past.
        let short = [0xffu8; 4];
        assert_ne!(
            abyss_paint_texture_sampled(world, 1, 2, 2, short.as_ptr(), short.len() as u32, 0),
            ABYSS_OK
        );

        // An empty frame is a frame. An interface with nothing open draws one every frame.
        let mut none = u32::MAX;
        assert_eq!(
            abyss_paint_submit(world, ptr::null(), 0, ptr::null(), 0, ptr::null(), 0, &mut none),
            ABYSS_OK
        );
        assert_eq!(none, 0);

        abyss_world_destroy(world);
    }
}

/// Whether the game is in the background crosses as a number: zero for a world with no window,
/// which no platform says is anywhere; and nowhere to write it is refused.
#[test]
fn whether_the_game_is_in_the_background_crosses_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(&assets_at(ptr::null()), &mut world), ABYSS_OK);

        let mut background = 7u32;
        assert_eq!(abyss_in_background(world, &mut background), ABYSS_OK);
        assert_eq!(background, 0);
        assert_ne!(abyss_in_background(world, ptr::null_mut()), ABYSS_OK);

        abyss_world_destroy(world);
    }
}

/// A window opened beside the primary crosses the boundary as a number and comes back as one.
///
/// Headless, so no platform window appears - what crosses is the engine's half: a window asked
/// for, its state before the platform has made it, a frame painted into it, and closing it.
#[test]
fn a_second_window_crosses_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(&assets_at(ptr::null()), &mut world), ABYSS_OK);
        assert_eq!(abyss_paint_enable(world, ptr::null_mut()), ABYSS_OK);

        let mut id = 0u64;
        assert_eq!(
            abyss_window_spawn(world, 40, 50, 400, 300, 0, 0xff20_1a17, c"Panel".as_ptr(), &mut id),
            ABYSS_OK
        );
        assert_ne!(id, 0, "zero is the primary, so no secondary window is ever called that");

        assert_eq!(abyss_window_place(world, id, 60, 70), ABYSS_OK);
        assert_eq!(abyss_window_resize(world, id, 500, 320), ABYSS_OK);
        assert_eq!(abyss_window_show(world, id), ABYSS_OK);
        assert_eq!(abyss_window_retitle(world, id, c"Inspector".as_ptr()), ABYSS_OK);

        let mut state = abyss_core::window::WindowState::default();
        assert_eq!(abyss_window_state(world, id, &mut state), ABYSS_OK);
        assert_eq!((state.x, state.y, state.width, state.height), (60, 70, 500, 320));
        assert_eq!(state.flags & abyss_core::window::state_flags::CREATED, 0);

        let corner = |x: f32, y: f32| abyss_core::paint::PaintVertex {
            x,
            y,
            u: 0.0,
            v: 0.0,
            color: 0xffff_ffff,
        };
        let vertices = [corner(0.0, 0.0), corner(64.0, 0.0), corner(0.0, 64.0)];
        let indices: [u32; 3] = [0, 1, 2];
        let batches = [abyss_core::paint::PaintBatch {
            clip_min_x: 0.0,
            clip_min_y: 0.0,
            clip_max_x: 500.0,
            clip_max_y: 320.0,
            index_offset: 0,
            index_count: 3,
            texture: abyss_core::paint::WHITE_TEXTURE,
            reserved: 0,
        }];

        let mut drawn = u32::MAX;
        assert_eq!(
            abyss_paint_window(
                world,
                id,
                vertices.as_ptr(),
                3,
                indices.as_ptr(),
                3,
                batches.as_ptr(),
                1,
                500.0,
                320.0,
                &mut drawn
            ),
            ABYSS_OK
        );
        assert_eq!(drawn, 1);

        // Headless: no monitors, and nothing to hand a handle out for yet.
        let mut written = u32::MAX;
        let mut total = u32::MAX;
        assert_eq!(abyss_monitors(world, ptr::null_mut(), 0, &mut written, &mut total), ABYSS_OK);
        assert_eq!(total, 0);

        let mut kind = u32::MAX;
        let mut native = u64::MAX;
        assert_eq!(abyss_window_secondary_handle(world, id, &mut kind, &mut native), ABYSS_OK);
        assert_eq!(kind, abyss_core::window::handle_kind::NONE);

        // The pointer's shape over it, there and back; and no primary to shape it over.
        let text = abyss_core::window::cursor_shape::TEXT;
        let mut shape = u32::MAX;
        assert_eq!(abyss_window_set_cursor(world, id, text), ABYSS_OK);
        assert_eq!(abyss_window_cursor(world, id, &mut shape), ABYSS_OK);
        assert_eq!(shape, text);
        assert_eq!(abyss_window_set_cursor(world, 0, text), AbyssError::WindowNotFound(0).code());

        // The input method asked for in it and off again, nothing composed in it, and no primary
        // to ask it in, though off is always there to ask.
        let (mut written, mut start, mut end) = (u32::MAX, 0, 0);
        assert_eq!(abyss_window_set_input_method(world, id, 1, 40.0, 73.0), ABYSS_OK);
        assert_eq!(
            abyss_window_composition(
                world,
                id,
                core::ptr::null_mut(),
                0,
                &mut written,
                &mut start,
                &mut end
            ),
            ABYSS_OK
        );
        assert_eq!((written, start, end), (0, -1, -1));
        assert_eq!(abyss_window_set_input_method(world, 0, 0, 0.0, 0.0), ABYSS_OK);
        assert_eq!(
            abyss_window_set_input_method(world, 0, 1, 0.0, 0.0),
            AbyssError::WindowNotFound(0).code()
        );
        assert_eq!(
            abyss_window_composition(
                world,
                0,
                core::ptr::null_mut(),
                0,
                &mut written,
                &mut start,
                &mut end
            ),
            AbyssError::WindowNotFound(0).code()
        );

        // The pointer held over it and let go; and no primary to hold it over.
        let mut captured = u32::MAX;
        assert_eq!(abyss_window_capture_cursor(world, id, 1), ABYSS_OK);
        assert_eq!(abyss_window_cursor_captured(world, id, &mut captured), ABYSS_OK);
        assert_eq!(captured, 1);
        assert_eq!(abyss_window_capture_cursor(world, id, 0), ABYSS_OK);
        assert_eq!(abyss_window_cursor_captured(world, id, &mut captured), ABYSS_OK);
        assert_eq!(captured, 0);
        assert_eq!(abyss_window_capture_cursor(world, 0, 1), AbyssError::WindowNotFound(0).code());

        // Moving the game's camera, or switching it off, needs a renderer, and a headless
        // world has none.
        assert_eq!(abyss_render_set_window(world, id), AbyssError::NoRenderer.code());
        assert_eq!(abyss_render_set_active(world, 0), AbyssError::NoRenderer.code());

        assert_eq!(abyss_window_despawn(world, id), ABYSS_OK);
        assert_eq!(
            abyss_window_state(world, id, &mut state),
            AbyssError::WindowNotFound(id).code(),
            "a closed window is not a window",
        );
        assert_eq!(
            abyss_window_state(world, 0, &mut state),
            AbyssError::WindowNotFound(0).code(),
            "and a headless world has no primary either",
        );
        assert_eq!(
            abyss_window_retitle(world, 0, c"Abyss".as_ptr()),
            AbyssError::WindowNotFound(0).code(),
            "nor one to call anything",
        );
        let held = |world: *mut AbyssWorldHandle| {
            (*world)
                .world
                .bevy_world()
                .get_resource::<abyss_core::window::HoldClose>()
                .map(|held| held.0)
        };
        assert_eq!(abyss_window_hold_close(world, 1), ABYSS_OK, "holding needs no window yet");
        assert_eq!(held(world), Some(true));
        assert_eq!(abyss_window_hold_close(world, 0), ABYSS_OK);
        assert_eq!(held(world), Some(false));

        abyss_world_destroy(world);
    }
}

/// What the editor picked crosses the boundary, giving back those in the world; with nowhere to
/// say how many, it is refused and nothing is said.
#[test]
fn what_is_picked_crosses_the_abi() {
    use abyss_core::game_gizmos::EditorSelection;

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);
        let picked = (*world).world.bevy_world_mut().spawn_empty().id();
        let selected = |world: *mut AbyssWorldHandle| {
            (*world).world.bevy_world().resource::<EditorSelection>().selected().collect::<Vec<_>>()
        };

        let (mut kept, mut count) = ([u64::MAX; 2], u32::MAX);
        let bits = [picked.to_bits(), picked.to_bits()];
        assert_eq!(
            abyss_world_select(world, bits.as_ptr(), 2, kept.as_mut_ptr(), &mut count),
            ABYSS_OK
        );
        assert_eq!((count, kept[0], selected(world)), (1, picked.to_bits(), vec![picked]));

        // With nowhere for them, how many still.
        assert_eq!(
            abyss_world_select(world, bits.as_ptr(), 1, ptr::null_mut(), &mut count),
            ABYSS_OK
        );
        assert_eq!(count, 1);

        assert_eq!(
            abyss_world_select(world, ptr::null(), 0, ptr::null_mut(), ptr::null_mut()),
            AbyssError::NullArgument("out_kept_count").code()
        );
        assert_eq!(selected(world), [picked], "nothing was said");

        abyss_world_destroy(world);
    }
}

/// How the Scene panel draws crosses the boundary: a world with no renderer draws it shaded
/// whatever is asked; a number that is no way of drawing, or nowhere to say how it is drawn, is
/// refused.
#[test]
fn how_the_scene_panel_draws_crosses_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);

        for asked in 0..3 {
            let mut drawn = u32::MAX;
            assert_eq!(abyss_world_set_scene_draw(world, asked, &mut drawn), ABYSS_OK);
            assert_eq!(drawn, 0, "asked for {asked}");
        }

        let mut drawn = u32::MAX;
        assert_eq!(
            abyss_world_set_scene_draw(world, 3, &mut drawn),
            AbyssError::UnknownSceneDraw(3).code()
        );
        assert_eq!(drawn, u32::MAX);
        assert_eq!(
            abyss_world_set_scene_draw(world, 1, ptr::null_mut()),
            AbyssError::NullArgument("out_drawn").code()
        );

        abyss_world_destroy(world);
    }
}

/// Whether the Scene panel's grid is drawn crosses the boundary: shown as asked, and hidden; in a
/// world with no renderer, asking does nothing.
#[test]
fn the_scene_panels_grid_crosses_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);
        assert_eq!(abyss_world_set_scene_grid(world, 1, 0), ABYSS_OK);
        assert!(!abyss_core::scene_grid::grid_shown((*world).world.bevy_world()));

        // Given the engine's camera, as a world that renders has.
        let bevy = (*world).world.bevy_world_mut();
        bevy.init_resource::<bevy_asset::Assets<bevy_mesh::Mesh>>();
        bevy.init_resource::<bevy_asset::Assets<abyss_core::scene_grid::SceneGridMaterial>>();
        let camera = bevy.spawn_empty().id();
        bevy.insert_resource(abyss_core::render::EngineCamera { entity: camera, shown: true });
        assert_eq!(abyss_world_set_scene_grid(world, 1, 0), ABYSS_OK);
        assert!(abyss_core::scene_grid::grid_shown((*world).world.bevy_world()));
        assert_eq!(abyss_world_set_scene_grid(world, 0, 1), ABYSS_OK);
        assert!(!abyss_core::scene_grid::grid_shown((*world).world.bevy_world()));

        abyss_world_destroy(world);
    }
}

/// Whether the Scene panel is lit by the scene's lights crosses the boundary, its 2D lights with it:
/// on as a world starts, off and on again as asked.
#[test]
fn the_scene_panels_lighting_crosses_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);
        assert!(abyss_core::light2d::scene_lights_shown((*world).world.bevy_world()));
        assert_eq!(abyss_world_set_scene_lighting(world, 0), ABYSS_OK);
        assert!(!abyss_core::light2d::scene_lights_shown((*world).world.bevy_world()));
        assert_eq!(abyss_world_set_scene_lighting(world, 1), ABYSS_OK);
        assert!(abyss_core::light2d::scene_lights_shown((*world).world.bevy_world()));
        abyss_world_destroy(world);
    }
}

/// Whether the Scene panel draws the game's sky crosses the boundary: off as a world starts, on and
/// off again as asked.
#[test]
fn the_scene_panels_sky_crosses_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);
        assert!(!abyss_core::scene_sky::scene_sky_shown((*world).world.bevy_world()));
        assert_eq!(abyss_world_set_scene_sky(world, 1), ABYSS_OK);
        assert!(abyss_core::scene_sky::scene_sky_shown((*world).world.bevy_world()));
        assert_eq!(abyss_world_set_scene_sky(world, 0), ABYSS_OK);
        assert!(!abyss_core::scene_sky::scene_sky_shown((*world).world.bevy_world()));
        abyss_world_destroy(world);
    }
}

/// A point of a camera's screen and of the world cross the boundary: each way through a camera
/// with its projection worked out, nothing found through one with none, and bits that pack no
/// entity, a point that is not one and a null point refused.
#[test]
fn a_cameras_screen_and_world_cross_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);
        let mut camera = bevy_camera::Camera::default();
        let mut projection = bevy_camera::OrthographicProjection::default_2d();
        bevy_camera::CameraProjection::update(&mut projection, 800.0, 600.0);
        camera.computed.clip_from_view =
            bevy_camera::CameraProjection::get_clip_from_view(&projection);
        camera.computed.target_info = Some(bevy_camera::RenderTargetInfo {
            physical_size: bevy_math::UVec2::new(800, 600),
            scale_factor: 1.0,
        });
        let placed = bevy_transform::components::GlobalTransform::from_translation(
            bevy_math::Vec3::new(10.0, 0.0, 0.0),
        );
        let seen = (*world).world.bevy_world_mut().spawn((camera, placed)).id().to_bits();

        let (mut point, mut found) = ([0f32; 2], 0);
        assert_eq!(
            abyss_camera_screen_to_world(world, seen, 400.0, 300.0, &mut point, &mut found),
            ABYSS_OK
        );
        assert_eq!((point, found), ([10.0, 0.0], 1));
        assert_eq!(
            abyss_camera_world_to_screen(world, seen, &[20.0, 0.0, 0.0], &mut point, &mut found),
            ABYSS_OK
        );
        assert_eq!((point, found), ([410.0, 300.0], 1));

        let unready = (*world)
            .world
            .bevy_world_mut()
            .spawn((
                bevy_camera::Camera::default(),
                bevy_transform::components::GlobalTransform::IDENTITY,
            ))
            .id()
            .to_bits();
        assert_eq!(
            abyss_camera_screen_to_world(world, unready, 1.0, 1.0, &mut point, &mut found),
            ABYSS_OK
        );
        assert_eq!(found, 0);

        assert_eq!(
            abyss_camera_screen_to_world(world, 0, 1.0, 1.0, &mut point, &mut found),
            AbyssError::MalformedEntityId(0).code()
        );
        assert_eq!(
            abyss_camera_screen_to_world(world, seen, f32::NAN, 1.0, &mut point, &mut found),
            AbyssError::InvalidProjection(String::new()).code()
        );
        assert_eq!(
            abyss_camera_world_to_screen(world, seen, ptr::null(), &mut point, &mut found),
            AbyssError::NullArgument("point").code()
        );
        abyss_world_destroy(world);
    }
}

/// A sprite's image crosses the boundary: a shape's image found by its name and named back, an
/// entity given a sprite drawing it and asked which, and none; a name that is no shape's found
/// nothing, an entity that is gone found nothing, and a null name refused.
#[test]
fn a_sprites_image_crosses_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(&assets_at(ptr::null()), &mut world), ABYSS_OK);

        let (mut image, mut found) = (0, 0);
        assert_eq!(
            abyss_image_by_name(world, c"Circle".as_ptr(), &mut image, &mut found),
            ABYSS_OK
        );
        assert_eq!(found, 1);
        assert_ne!(image, 0);
        let mut name = [0u8; 16];
        let mut written = 0;
        assert_eq!(
            abyss_image_name(
                world,
                image,
                name.as_mut_ptr().cast(),
                name.len() as u32,
                &mut written
            ),
            ABYSS_OK
        );
        assert_eq!(&name[..written as usize - 1], b"Circle");
        assert_eq!(abyss_image_name(world, 999_999, ptr::null_mut(), 0, &mut written), ABYSS_OK);
        assert_eq!(written, 1, "nothing called");

        let mut other = 7;
        assert_eq!(abyss_image_by_name(world, c"Cube".as_ptr(), &mut other, &mut found), ABYSS_OK);
        assert_eq!((other, found), (0, 0));
        assert_eq!(
            abyss_image_by_name(world, ptr::null(), &mut other, &mut found),
            AbyssError::NullArgument("name").code()
        );

        let entity = (*world).world.bevy_world_mut().spawn_empty().id().to_bits();
        let mut drawn = 7;
        assert_eq!(abyss_entity_sprite_image(world, entity, &mut drawn, &mut found), ABYSS_OK);
        assert_eq!((drawn, found), (0, 0), "no sprite");
        assert_eq!(abyss_entity_set_sprite_image(world, entity, image, &mut found), ABYSS_OK);
        assert_eq!(found, 1);
        assert_eq!(abyss_entity_sprite_image(world, entity, &mut drawn, &mut found), ABYSS_OK);
        assert_eq!((drawn, found), (image, 1));
        assert_eq!(abyss_entity_set_sprite_image(world, entity, 0, &mut found), ABYSS_OK);
        assert_eq!(abyss_entity_sprite_image(world, entity, &mut drawn, &mut found), ABYSS_OK);
        assert_eq!((drawn, found), (0, 1), "a sprite drawing none");

        // Its size, from its image, in world units: the whole of a circle's, one unit across at its
        // 128 pixels a unit, and a rectangle of it.
        assert_eq!(abyss_entity_set_sprite_image(world, entity, image, &mut found), ABYSS_OK);
        let mut size = [7.0f32; 2];
        assert_eq!(abyss_entity_sprite_size(world, entity, &mut size, &mut found), ABYSS_OK);
        assert_eq!((size, found), ([1.0, 1.0], 1));
        let bevy = (*world).world.bevy_world_mut();
        let mut sprite = bevy
            .get_mut::<bevy_sprite::Sprite>(bevy_ecs::entity::Entity::from_bits(entity))
            .unwrap();
        sprite.rect = Some(bevy_math::Rect::new(0.0, 0.0, 30.0, 20.0));
        assert_eq!(abyss_entity_sprite_size(world, entity, &mut size, &mut found), ABYSS_OK);
        assert_eq!(size, [30.0 / 128.0, 20.0 / 128.0]);
        let bare = (*world).world.bevy_world_mut().spawn_empty().id().to_bits();
        assert_eq!(abyss_entity_sprite_size(world, bare, &mut size, &mut found), ABYSS_OK);
        assert_eq!((size, found), ([0.0, 0.0], 0));

        (*world).world.bevy_world_mut().despawn(bevy_ecs::entity::Entity::from_bits(entity));
        assert_eq!(abyss_entity_set_sprite_image(world, entity, image, &mut found), ABYSS_OK);
        assert_eq!(found, 0);

        abyss_world_destroy(world);
    }
}

/// Making, copying and letting go of assets crosses the boundary: an image from pixels, a copy
/// of a material, the material an entity has, and a release - refused twice, and the id gone
/// at the next tick. Pixels of the wrong length, a color rule the ABI does not number and no
/// pixels at all are refused.
#[test]
fn assets_are_made_copied_and_let_go_of_across_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(&assets_at(ptr::null()), &mut world), ABYSS_OK);

        let pixels = [255u8, 0, 0, 255];
        let mut image = 0;
        assert_eq!(abyss_image_create(world, 1, 1, pixels.as_ptr(), 4, 0, &mut image), ABYSS_OK);
        assert_eq!(
            abyss_core::asset::AssetKind::of(image),
            Some(abyss_core::asset::AssetKind::Image)
        );
        assert_eq!(abyss_image_update(world, image, 1, 1, pixels.as_ptr(), 4), ABYSS_OK);

        let mut refused = 0;
        assert_eq!(
            abyss_image_create(world, 2, 2, pixels.as_ptr(), 4, 0, &mut refused),
            -66,
            "four bytes is not a two by two image"
        );
        assert_eq!(abyss_image_create(world, 1, 1, pixels.as_ptr(), 4, 2, &mut refused), -66);
        assert_eq!(
            abyss_image_create(world, 1, 1, ptr::null(), 4, 0, &mut refused),
            AbyssError::NullArgument("pixels").code()
        );
        assert_eq!(refused, 0, "no id was written for a refused image");

        let spec = abyss_core::asset::MaterialSpec::default();
        let mut material = 0;
        assert_eq!(abyss_material_create(world, &spec, &mut material), ABYSS_OK);
        let mut copy = 0;
        assert_eq!(abyss_material_copy(world, material, &mut copy), ABYSS_OK);
        assert_ne!(copy, material);

        let mut found = u32::MAX;
        let mut drawn = u64::MAX;
        assert_eq!(abyss_entity_material(world, 0, &mut drawn, &mut found), ABYSS_OK);
        assert_eq!((drawn, found), (abyss_core::asset::NO_ASSET, 0), "no entity, no material");

        assert_eq!(abyss_asset_release(world, copy), ABYSS_OK);
        assert_eq!(abyss_asset_release(world, copy), AbyssError::AssetReleased(copy).code());
        assert_eq!(abyss_world_tick(world), ABYSS_OK);

        let mut state = u32::MAX;
        assert_eq!(abyss_asset_state(world, copy, &mut state), ABYSS_OK);
        assert_eq!(state, abyss_core::asset::AssetState::Unloaded as u32);
        assert_eq!(
            abyss_material_copy(world, copy, &mut refused),
            AbyssError::AssetReleased(copy).code()
        );

        abyss_world_destroy(world);
    }
}

/// A game shader's variants cross the boundary: those drawn told once and marked read only
/// once they fit, a compiler made from the world and used to stamp and compile one into a file,
/// and compiled variants drawn from - magenta for one never compiled. A line that is not a
/// variant and a file, and no compiler, are refused.
#[test]
fn a_shader_s_variants_cross_the_abi() {
    let root = std::env::temp_dir().join("abyss-ffi-variants");
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets")).expect("a temp directory");
    std::fs::create_dir_all(root.join("shaders")).expect("a temp directory");
    std::fs::write(
        root.join("shaders").join("flat.wgsl"),
        "struct P {\n    @color color: vec4<f32>,\n}\n\
             @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> p: P;\n\
             @fragment fn fragment() -> @location(0) vec4<f32> {\n\
             @if(WARM) {\n        return p.color * 2.0;\n    } @else {\n        return p.color;\n    }\n}\n",
    )
    .expect("the fixture");
    let assets = std::ffi::CString::new(root.join("assets").to_str().unwrap()).unwrap();
    let artifact = root.join("cache").join("flat-warm.spv");
    let artifact_text = std::ffi::CString::new(artifact.to_str().unwrap()).unwrap();

    let text =
        |bytes: &[u8]| CStr::from_bytes_with_nul(bytes).unwrap().to_str().unwrap().to_owned();

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(&assets_at(assets.as_ptr()), &mut world), ABYSS_OK);

        let mut shader = 0;
        assert_eq!(abyss_shader_load(world, c"flat.wgsl".as_ptr(), &mut shader), ABYSS_OK);
        let mut material = 0;
        assert_eq!(abyss_material_create_shaded(world, shader, &mut material), ABYSS_OK);

        // What `specialize` does as a pipeline is made for the material.
        let draw = |world: *mut AbyssWorldHandle, words: &str| {
            let held = &(*world).world;
            let materials = held
                .bevy_world()
                .resource::<bevy_asset::Assets<abyss_core::shading::ShaderMaterial>>();
            let running = materials.get(&held.assets().shaded_handle(material).unwrap()).unwrap();
            running.variants.pick(
                &running.shader,
                Variant::parse(words).unwrap().defs(),
                &abyss_core::shading::PLACEHOLDER,
            )
        };
        draw(world, "MATERIAL_BIND_GROUP=3u WARM");

        let mut needed = 0;
        assert_eq!(abyss_shader_variants_drawn(world, ptr::null_mut(), 0, &mut needed), ABYSS_OK);
        let mut drawn = vec![0u8; needed as usize];
        assert_eq!(
            abyss_shader_variants_drawn(world, drawn.as_mut_ptr().cast(), needed, &mut needed),
            ABYSS_OK
        );
        assert_eq!(text(&drawn), "flat.wgsl\tMATERIAL_BIND_GROUP=3u WARM\n");
        assert_eq!(abyss_shader_variants_drawn(world, ptr::null_mut(), 0, &mut needed), ABYSS_OK);
        assert_eq!(needed, 1, "read once it fitted");

        assert_eq!(abyss_shader_variants_forget(world, c"flat.wgsl".as_ptr()), ABYSS_OK);
        draw(world, "MATERIAL_BIND_GROUP=3u WARM");
        assert_eq!(abyss_shader_variants_drawn(world, ptr::null_mut(), 0, &mut needed), ABYSS_OK);
        assert!(needed > 1, "told again once forgotten");

        let mut compiler = ptr::null_mut();
        assert_eq!(abyss_shader_compiler_create_for(world, 0, &mut compiler), ABYSS_OK);

        assert_eq!(
            abyss_shader_compiler_stamp(
                compiler,
                c"flat.wgsl".as_ptr(),
                ptr::null_mut(),
                0,
                &mut needed
            ),
            ABYSS_OK
        );
        let mut stamp = vec![0u8; needed as usize];
        assert_eq!(
            abyss_shader_compiler_stamp(
                compiler,
                c"flat.wgsl".as_ptr(),
                stamp.as_mut_ptr().cast(),
                needed,
                &mut needed
            ),
            ABYSS_OK
        );
        assert_eq!(text(&stamp), (*compiler).compiler.stamp("flat.wgsl").unwrap());

        let mut made = abyss_core::shading::variants::CompiledShader::default();
        assert_eq!(
            abyss_shader_compile(
                compiler,
                c"flat.wgsl".as_ptr(),
                c"MATERIAL_BIND_GROUP=3u WARM".as_ptr(),
                artifact_text.as_ptr(),
                &mut made
            ),
            ABYSS_OK
        );
        assert_eq!(made.bytes as usize, std::fs::read(&artifact).unwrap().len());
        assert!(made.packed > 0 && made.packed < made.bytes);
        assert_eq!(
            abyss_shader_compile(
                compiler,
                c"gone.wgsl".as_ptr(),
                c"WARM".as_ptr(),
                artifact_text.as_ptr(),
                &mut made
            ),
            AbyssError::InvalidShader(String::new()).code()
        );
        abyss_shader_compiler_destroy(compiler);
        abyss_shader_compiler_destroy(ptr::null_mut());
        assert_eq!(
            abyss_shader_compiler_stamp(
                ptr::null_mut(),
                c"flat.wgsl".as_ptr(),
                ptr::null_mut(),
                0,
                &mut needed
            ),
            AbyssError::NullArgument("compiler").code()
        );

        let lines = std::ffi::CString::new(format!(
            "MATERIAL_BIND_GROUP=3u WARM\t{}\n",
            artifact.display()
        ))
        .unwrap();
        let mut used = u32::MAX;
        assert_eq!(
            abyss_shader_compiled_variants(world, c"flat.wgsl".as_ptr(), lines.as_ptr(), &mut used),
            ABYSS_OK
        );
        assert_eq!(used, 0, "drawn from the text");

        assert_eq!(abyss_shader_use_compiled(world, 1), ABYSS_OK);
        assert_eq!(draw(world, "MATERIAL_BIND_GROUP=3u"), abyss_core::shading::PLACEHOLDER);
        assert_eq!(
            abyss_shader_compiled_variants(world, c"flat.wgsl".as_ptr(), lines.as_ptr(), &mut used),
            ABYSS_OK
        );
        assert_eq!(used, 1);
        let compiled = draw(world, "MATERIAL_BIND_GROUP=3u WARM");
        assert_ne!(compiled, abyss_core::shading::PLACEHOLDER);
        assert_ne!(compiled, (*world).world.assets().shader_handle(shader).unwrap());

        assert_eq!(
            abyss_shader_compiled_variants(
                world,
                c"flat.wgsl".as_ptr(),
                c"WARM with no file".as_ptr(),
                &mut used
            ),
            AbyssError::InvalidShader(String::new()).code()
        );

        assert_eq!(abyss_shader_use_compiled(world, 0), ABYSS_OK);
        assert_eq!(
            draw(world, "MATERIAL_BIND_GROUP=3u"),
            (*world).world.assets().shader_handle(shader).unwrap()
        );

        abyss_world_destroy(world);
    }
}

/// A game's shader crosses the boundary: read from the `shaders` folder beside the assets, what
/// it takes as JSON, a material running it, a value set and read back by name, a texture slot,
/// the shader a material runs, and the file read again. A name it does not take, and no path,
/// are refused.
#[test]
fn a_game_s_shader_crosses_the_abi() {
    let root = std::env::temp_dir().join("abyss-ffi-shader");
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets")).expect("a temp directory");
    std::fs::create_dir_all(root.join("shaders")).expect("a temp directory");
    std::fs::write(
        root.join("shaders").join("flat.wgsl"),
        "struct P {\n    @color color: vec4<f32>,\n    @default(2) speed: f32,\n}\n\
             @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> p: P;\n\
             @group(constants::MATERIAL_BIND_GROUP) @binding(1) var tint: texture_2d<f32>;\n",
    )
    .expect("the fixture");
    let assets = std::ffi::CString::new(root.join("assets").to_str().unwrap()).unwrap();

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(&assets_at(assets.as_ptr()), &mut world), ABYSS_OK);

        let mut shader = 0;
        assert_eq!(abyss_shader_load(world, c"flat.wgsl".as_ptr(), &mut shader), ABYSS_OK);
        assert_eq!(
            abyss_core::asset::AssetKind::of(shader),
            Some(abyss_core::asset::AssetKind::Shader)
        );

        let mut needed = 0;
        assert_eq!(abyss_shader_layout(world, shader, ptr::null_mut(), 0, &mut needed), ABYSS_OK);
        let mut json = vec![0u8; needed as usize];
        assert_eq!(
            abyss_shader_layout(world, shader, json.as_mut_ptr().cast(), needed, &mut needed),
            ABYSS_OK
        );
        let json = CStr::from_bytes_with_nul(&json).unwrap().to_str().unwrap();
        assert!(json.contains("\"speed\"") && json.contains("\"tint\""), "{json}");

        let mut material = 0;
        assert_eq!(abyss_material_create_shaded(world, shader, &mut material), ABYSS_OK);

        let mut words = [0u32; 4];
        let mut count = 0;
        assert_eq!(
            abyss_material_value(
                world,
                material,
                c"speed".as_ptr(),
                words.as_mut_ptr(),
                4,
                &mut count
            ),
            ABYSS_OK
        );
        assert_eq!((count, f32::from_bits(words[0])), (1, 2.0), "as the comment says");

        let five = 5.0f32.to_bits();
        assert_eq!(
            abyss_material_set_value(world, material, c"speed".as_ptr(), &five, 1),
            ABYSS_OK
        );
        assert_eq!(
            abyss_material_value(
                world,
                material,
                c"speed".as_ptr(),
                words.as_mut_ptr(),
                4,
                &mut count
            ),
            ABYSS_OK
        );
        assert_eq!(f32::from_bits(words[0]), 5.0);

        assert_eq!(
            abyss_material_set_value(world, material, c"nope".as_ptr(), &five, 1),
            AbyssError::InvalidMaterial(String::new()).code()
        );
        assert_eq!(
            abyss_material_set_texture(
                world,
                material,
                c"tint".as_ptr(),
                abyss_core::asset::NO_ASSET
            ),
            ABYSS_OK
        );

        let mut runs = 0;
        let mut found = 0;
        assert_eq!(abyss_material_shader(world, material, &mut runs, &mut found), ABYSS_OK);
        assert_eq!((runs, found), (shader, 1));

        let mut reloaded = 9;
        assert_eq!(abyss_shader_reload(world, c"flat.wgsl".as_ptr(), &mut reloaded), ABYSS_OK);
        assert_eq!(reloaded, 1);
        assert_eq!(abyss_shader_reload(world, c"other.wgsl".as_ptr(), &mut reloaded), ABYSS_OK);
        assert_eq!(reloaded, 0, "a file never read is not read now");

        assert_eq!(
            abyss_shader_load(world, ptr::null(), &mut shader),
            AbyssError::NullArgument("path").code()
        );
        assert_eq!(
            abyss_shader_load(world, c"missing.wgsl".as_ptr(), &mut shader),
            AbyssError::InvalidShader(String::new()).code()
        );

        abyss_world_destroy(world);
    }
}

/// A package crosses the boundary: put in by its id and folder, its material file read by its
/// path in it, running its own shader, which loads by that path too; taken out, and nothing more
/// read from it. An id that is no package's, and a path in a package there is none of, are
/// refused.
#[test]
fn a_package_crosses_the_abi() {
    let root = std::env::temp_dir().join("abyss-ffi-package");
    let _ = std::fs::remove_dir_all(&root);
    let package = root.join("packages").join("acme.demo");
    std::fs::create_dir_all(root.join("assets")).expect("a temp directory");
    std::fs::create_dir_all(package.join("assets").join("materials")).expect("a temp directory");
    std::fs::create_dir_all(package.join("shaders")).expect("a temp directory");
    std::fs::write(
        package.join("shaders").join("flat.wgsl"),
        "struct P {\n    @color color: vec4<f32>,\n}\n\
             @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> p: P;\n",
    )
    .expect("the fixture");
    std::fs::write(
        package.join("assets").join("materials").join("red.mat"),
        r#"{ "abyssMaterial": 1, "shader": "acme.demo://shaders/flat.wgsl" }"#,
    )
    .expect("the fixture");
    std::fs::write(
        package.join("assets").join("materials").join("blue.mat"),
        r#"{ "abyssMaterial": 1 }"#,
    )
    .expect("the fixture");
    let assets = std::ffi::CString::new(root.join("assets").to_str().unwrap()).unwrap();
    let folder = std::ffi::CString::new(package.to_str().unwrap()).unwrap();

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(&assets_at(assets.as_ptr()), &mut world), ABYSS_OK);

        let mut material = 0;
        assert_eq!(
            abyss_asset_load_material(
                world,
                c"acme.demo://materials/red.mat".as_ptr(),
                ptr::null(),
                &mut material
            ),
            AbyssError::InvalidPackage(String::new()).code(),
            "no package of that id yet"
        );

        assert_eq!(
            abyss_package_put(world, c"Acme".as_ptr(), folder.as_ptr()),
            AbyssError::InvalidPackage(String::new()).code()
        );
        assert_eq!(abyss_package_put(world, c"acme.demo".as_ptr(), folder.as_ptr()), ABYSS_OK);

        assert_eq!(
            abyss_asset_load_material(
                world,
                c"acme.demo://materials/red.mat".as_ptr(),
                ptr::null(),
                &mut material
            ),
            ABYSS_OK
        );
        let mut shader = 0;
        assert_eq!(
            abyss_shader_load(world, c"acme.demo://flat.wgsl".as_ptr(), &mut shader),
            ABYSS_OK
        );
        let (mut runs, mut found) = (0, 0);
        assert_eq!(abyss_material_shader(world, material, &mut runs, &mut found), ABYSS_OK);
        assert_eq!((runs, found), (shader, 1), "the material runs the package's shader");
        assert_eq!(
            abyss_shader_load(world, c"flat.wgsl".as_ptr(), &mut shader),
            AbyssError::InvalidShader(String::new()).code(),
            "the game has no shader of that name: it is the package's"
        );

        let mut taken = 9;
        assert_eq!(abyss_package_take_out(world, c"acme.demo".as_ptr(), &mut taken), ABYSS_OK);
        assert_eq!(taken, 1);
        assert_eq!(abyss_package_take_out(world, c"acme.demo".as_ptr(), &mut taken), ABYSS_OK);
        assert_eq!(taken, 0);
        assert_eq!(
            abyss_asset_load_material(
                world,
                c"acme.demo://materials/blue.mat".as_ptr(),
                ptr::null(),
                &mut material
            ),
            AbyssError::InvalidPackage(String::new()).code(),
            "nothing more is read from a package taken out"
        );
        assert_eq!(
            abyss_package_put(world, ptr::null(), folder.as_ptr()),
            AbyssError::NullArgument("id").code()
        );

        abyss_world_destroy(world);
    }
}

/// A material file crosses the boundary: loaded as any material is, read again as it changes,
/// and a material said as a file says it, in two calls.
#[test]
fn a_material_file_crosses_the_abi() {
    let root = std::env::temp_dir().join("abyss-ffi-material-file");
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets")).expect("a temp directory");
    let red = root.join("assets").join("red.mat");
    std::fs::write(&red, r#"{ "abyssMaterial": 1, "values": { "metallic": 0.25 } }"#)
        .expect("the fixture");
    let assets = std::ffi::CString::new(root.join("assets").to_str().unwrap()).unwrap();

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(&assets_at(assets.as_ptr()), &mut world), ABYSS_OK);

        let mut material = 0;
        assert_eq!(
            abyss_asset_load_material(world, c"red.mat".as_ptr(), ptr::null(), &mut material),
            ABYSS_OK
        );

        let mut needed = 0;
        assert_eq!(abyss_material_file(world, material, ptr::null_mut(), 0, &mut needed), ABYSS_OK);
        let mut text = vec![0u8; needed as usize];
        assert_eq!(
            abyss_material_file(world, material, text.as_mut_ptr().cast(), needed, &mut needed),
            ABYSS_OK
        );
        let text = CStr::from_bytes_with_nul(&text).unwrap().to_str().unwrap();
        assert!(text.contains("\"metallic\": 0.25"), "{text}");

        std::fs::write(&red, r#"{ "abyssMaterial": 1, "values": { "metallic": 1 } }"#)
            .expect("the fixture");
        let mut now = 0;
        assert_eq!(abyss_material_reload(world, c"red.mat".as_ptr(), &mut now), ABYSS_OK);
        assert_eq!(now, material, "in place");

        assert_eq!(abyss_material_reload(world, c"blue.mat".as_ptr(), &mut now), ABYSS_OK);
        assert_eq!(now, abyss_core::asset::NO_ASSET, "a file never read is not read now");

        std::fs::write(&red, "{ nope").expect("the fixture");
        assert_eq!(
            abyss_material_reload(world, c"red.mat".as_ptr(), &mut now),
            AbyssError::InvalidMaterial(String::new()).code()
        );
        assert_eq!(
            abyss_material_reload(world, ptr::null(), &mut now),
            AbyssError::NullArgument("path").code()
        );

        abyss_world_destroy(world);
    }
}

/// What a curve would start from crosses the ABI as a number and the unit of a length, and
/// whether the entity carries it; a field a curve cannot write is refused, saying why; and the
/// canvas, held and let go of, says whether it draws a copy of the entity.
#[test]
fn a_curves_value_and_the_canvas_held_cross_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(&assets_at(ptr::null()), &mut world), ABYSS_OK);
        let held = &mut (*world).world;
        let (node, ..) = held.component_lookup("Node").unwrap();
        let entity = held.bevy_world_mut().spawn_empty().id().to_bits();
        held.add_component(entity, node).unwrap();
        held.write_choice(entity, node, "width", r#"{"Percent": 40.0}"#).unwrap();
        let bare = held.bevy_world_mut().spawn_empty().id().to_bits();

        let (mut value, mut unit, mut found) = (0.0f32, 9u32, 9u32);
        assert_eq!(
            abyss_curve_value(
                world,
                entity,
                c"Node.width".as_ptr(),
                &mut value,
                &mut unit,
                &mut found
            ),
            ABYSS_OK
        );
        assert_eq!((value, unit, found), (40.0, 1, 1), "forty per cent");
        assert_eq!(
            abyss_curve_value(
                world,
                bare,
                c"Node.width".as_ptr(),
                &mut value,
                &mut unit,
                &mut found
            ),
            ABYSS_OK
        );
        assert_eq!(found, 0, "it carries none");
        assert_eq!(
            abyss_curve_value(
                world,
                entity,
                c"Node.display".as_ptr(),
                &mut value,
                &mut unit,
                &mut found
            ),
            AbyssError::InvalidAnimation(String::new()).code()
        );
        assert_eq!(
            abyss_curve_value(world, entity, ptr::null(), &mut value, &mut unit, &mut found),
            AbyssError::NullArgument("field").code()
        );

        // No canvas draws it: nothing held, nothing let go of.
        found = 9;
        assert_eq!(abyss_ui_canvas_pose(world, entity, 0, 0.0, &mut found), ABYSS_OK);
        assert_eq!(found, 0);
        found = 9;
        assert_eq!(abyss_ui_canvas_pose_end(world, entity, &mut found), ABYSS_OK);
        assert_eq!(found, 0);
        abyss_world_destroy(world);
    }
}

/// A packed texture's picture crosses as its channels make it, at the size asked, with its own; a
/// buffer too small for it and channels missing are refused.
#[test]
fn a_packed_textures_picture_crosses_the_abi() {
    let root = std::env::temp_dir().join("abyss-ffi-packed-picture");
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(&root).expect("a temp directory");
    let rough = root.join("rough.png");
    image::GrayImage::from_pixel(16, 16, image::Luma([90])).save(&rough).expect("the fixture");
    // A JSON string of the path, its backslashes doubled.
    let file = rough.to_str().unwrap().replace('\\', "\\\\");
    let channels =
        std::ffi::CString::new(format!(r#"[{{}}, {{"file": "{file}"}}, {{"value": 0}}, {{}}]"#))
            .unwrap();
    let name = std::ffi::CString::new(root.join("rock.texture").to_str().unwrap()).unwrap();

    unsafe {
        let (mut width, mut height, mut wide, mut high) = (0, 0, 0, 0);
        let mut pixels = vec![0u8; 8 * 8 * 4];
        let mut shown = |capacity: usize| {
            abyss_texture_source_packed(
                channels.as_ptr(),
                name.as_ptr(),
                8,
                pixels.as_mut_ptr(),
                capacity as u32,
                &mut width,
                &mut height,
                &mut wide,
                &mut high,
            )
        };
        assert_eq!(shown(8 * 8 * 4), ABYSS_OK);
        assert_eq!(shown(4), AbyssError::InvalidImage(String::new()).code(), "too small");
        assert_eq!((width, height, wide, high), (8, 8, 16, 16));
        assert_eq!(&pixels[..4], &[255, 90, 0, 255]);

        assert_eq!(
            abyss_texture_source_packed(
                ptr::null(),
                name.as_ptr(),
                8,
                pixels.as_mut_ptr(),
                0,
                &mut width,
                &mut height,
                &mut wide,
                &mut high,
            ),
            AbyssError::NullArgument("channels").code()
        );
    }
}

/// An image's slices cross as their sidecar's text, given and taken away, and refused saying
/// why; a source image crosses as it is, its islands as rectangles of four numbers, as many as
/// the buffer holds and how many there are, and a slice traced as its loops' corners and their
/// counts.
#[test]
fn a_sprite_sheet_crosses_the_abi() {
    let root = std::env::temp_dir().join("abyss-ffi-sprite-sheet");
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets/sprites")).expect("a temp directory");
    let file = root.join("assets/sprites/two.png");
    let mut picture = image::RgbaImage::new(16, 8);
    for (x, y, pixel) in picture.enumerate_pixels_mut() {
        let inside = (1..4).contains(&x) && (1..4).contains(&y)
            || (9..15).contains(&x) && (2..7).contains(&y);
        *pixel = image::Rgba([10, 20, 30, if inside { 255 } else { 0 }]);
    }
    picture.save(&file).expect("the fixture");
    let assets = std::ffi::CString::new(root.join("assets").to_str().unwrap()).unwrap();
    let source = std::ffi::CString::new(file.to_str().unwrap()).unwrap();

    unsafe {
        let (mut width, mut height, mut wide, mut high) = (0, 0, 0, 0);
        let mut pixels = vec![0u8; 16 * 8 * 4];
        assert_eq!(
            abyss_texture_source(
                source.as_ptr(),
                64,
                pixels.as_mut_ptr(),
                pixels.len() as u32,
                &mut width,
                &mut height,
                &mut wide,
                &mut high
            ),
            ABYSS_OK
        );
        assert_eq!((width, height, wide, high), (16, 8, 16, 8));
        assert_eq!(&pixels[..4], &[10, 20, 30, 0], "clear, as it is");
        assert_eq!(
            abyss_texture_source(
                source.as_ptr(),
                64,
                pixels.as_mut_ptr(),
                4,
                &mut width,
                &mut height,
                &mut wide,
                &mut high
            ),
            AbyssError::InvalidImage(String::new()).code(),
            "a buffer too small for it"
        );

        let mut rects = [0u32; 4];
        let (mut count, mut across, mut down) = (0, 0, 0);
        assert_eq!(
            abyss_sprite_islands(
                source.as_ptr(),
                2,
                rects.as_mut_ptr(),
                1,
                &mut count,
                &mut across,
                &mut down
            ),
            ABYSS_OK
        );
        assert_eq!((count, across, down), (2, 16, 8), "two, though there was room for one");
        assert_eq!(rects, [1, 1, 3, 3]);
        assert_eq!(
            abyss_sprite_islands(
                source.as_ptr(),
                2,
                ptr::null_mut(),
                0,
                &mut count,
                &mut across,
                &mut down
            ),
            ABYSS_OK
        );
        assert_eq!(count, 2, "counted with nowhere to write them");

        // A strip down the right of a slice of eight, as a Traced tile of it is met: its
        // corners from the slice's top left down, counted where there is no room for them.
        let strip: Vec<u8> =
            (0..64u32).flat_map(|at| [255, 255, 255, if at % 8 >= 6 { 255 } else { 0 }]).collect();
        let (sizes, slice) = ([8u32, 8, 8, 8], [0u32, 0, 8, 8]);
        let mut corners = [[0f32; 2]; 8];
        let mut lengths = [0u32; 2];
        let (mut point_count, mut loop_count) = (0, 0);
        assert_eq!(
            abyss_sprite_trace(
                strip.as_ptr(),
                &sizes,
                &slice,
                1.0,
                corners.as_mut_ptr(),
                8,
                lengths.as_mut_ptr(),
                2,
                &mut point_count,
                &mut loop_count
            ),
            ABYSS_OK
        );
        assert_eq!((point_count, loop_count, lengths[0]), (4, 1, 4));
        assert_eq!(&corners[..4], &[[6.0, 8.0], [8.0, 8.0], [8.0, 0.0], [6.0, 0.0]]);
        assert_eq!(
            abyss_sprite_trace(
                strip.as_ptr(),
                &sizes,
                &slice,
                1.0,
                ptr::null_mut(),
                0,
                ptr::null_mut(),
                0,
                &mut point_count,
                &mut loop_count
            ),
            ABYSS_OK
        );
        assert_eq!((point_count, loop_count), (4, 1), "counted with nowhere to write them");
        let past = [0u32, 0, 9, 8];
        assert_eq!(
            abyss_sprite_trace(
                strip.as_ptr(),
                &sizes,
                &past,
                1.0,
                ptr::null_mut(),
                0,
                ptr::null_mut(),
                0,
                &mut point_count,
                &mut loop_count
            ),
            AbyssError::InvalidSpriteSheet(String::new()).code()
        );

        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(&assets_at(assets.as_ptr()), &mut world), ABYSS_OK);
        let sheet = c"{\"size\":[16,8],\"slices\":[{\"id\":\"0000000000000001\",\"name\":\"a\",\"rect\":[1,1,3,3]}]}";
        assert_eq!(
            abyss_sprite_use_sheet(world, c"sprites/two.png".as_ptr(), sheet.as_ptr()),
            ABYSS_OK
        );

        // A slice by its name, and a name the image has no slice of.
        let mut image = 0;
        assert_eq!(
            abyss_asset_load_image(world, c"sprites/two.png".as_ptr(), ptr::null(), &mut image),
            ABYSS_OK
        );
        let entity = (*world).world.bevy_world_mut().spawn_empty().id().to_bits();
        let mut found = 7;
        assert_eq!(
            abyss_entity_set_sprite_slice(world, entity, image, c"a".as_ptr(), &mut found),
            ABYSS_OK
        );
        assert_eq!(found, 1);
        assert_eq!(
            abyss_entity_set_sprite_slice(world, entity, image, c"b".as_ptr(), &mut found),
            AbyssError::InvalidSpriteSheet(String::new()).code()
        );
        assert_eq!(
            abyss_entity_set_sprite_slice(world, entity, image, ptr::null(), &mut found),
            AbyssError::NullArgument("name").code()
        );

        // Drawn at another frame by a stand-in, and that ended.
        assert_eq!(
            abyss_sprite_preview_frame(world, entity, c"sprites/two.png".as_ptr(), 1, &mut found),
            ABYSS_OK
        );
        assert_eq!(found, 1);
        assert_eq!(abyss_sprite_preview_end(world, entity, &mut found), ABYSS_OK);
        assert_eq!(found, 1);
        assert_eq!(abyss_sprite_preview_end(world, entity, &mut found), ABYSS_OK);
        assert_eq!(found, 0, "nothing to end");
        assert_eq!(
            abyss_sprite_preview_frame(world, entity, ptr::null(), 0, &mut found),
            AbyssError::NullArgument("path").code()
        );

        // A clip file showing it, read again and packed.
        std::fs::write(
                root.join("assets/sprites/spin.anim"),
                r#"{ "abyssClip": 1, "frames": [ { "time": 0, "image": "sprites/two.png", "slice": "0000000000000001" } ] }"#,
            )
            .expect("the clip");
        let mut clip = 0;
        assert_eq!(abyss_clip_load(world, c"sprites/spin.anim".as_ptr(), &mut clip), ABYSS_OK);
        assert_eq!(abyss_clip_file_reload(world, c"sprites/spin.anim".as_ptr()), ABYSS_OK);
        assert_eq!(
            abyss_clip_file_reload(world, c"sprites/two.png".as_ptr()),
            AbyssError::InvalidAssetPath(String::new()).code()
        );
        let mut written = 0;
        assert_eq!(
            abyss_clip_file_pack(
                world,
                c"sprites/spin.anim".as_ptr(),
                ptr::null_mut(),
                0,
                &mut written
            ),
            ABYSS_OK
        );
        let mut packed = vec![0u8; written as usize];
        assert_eq!(
            abyss_clip_file_pack(
                world,
                c"sprites/spin.anim".as_ptr(),
                packed.as_mut_ptr(),
                written,
                &mut written
            ),
            ABYSS_OK
        );
        assert_eq!(&packed[..8], b"ABYCLIP\0");
        assert_eq!(
            abyss_sprite_use_sheet(
                world,
                c"sprites/two.png".as_ptr(),
                c"{\"size\":[0,0]}".as_ptr()
            ),
            AbyssError::InvalidSpriteSheet(String::new()).code()
        );
        assert_eq!(
            abyss_sprite_use_sheet(world, c"sprites/two.png".as_ptr(), ptr::null()),
            ABYSS_OK
        );
        assert_eq!(
            abyss_sprite_use_sheet(world, ptr::null(), ptr::null()),
            AbyssError::NullArgument("path").code()
        );

        abyss_world_destroy(world);
    }

    let _ = std::fs::remove_dir_all(&root);
}

/// A texture's import crosses the boundary: imported with no world, previewed, and read in
/// place of its source by a world told of it; what it made is the struct the ABI names.
#[test]
fn a_texture_import_crosses_the_abi() {
    assert_eq!(core::mem::size_of::<abyss_core::texture::ImportedTexture>(), 40);

    let root = std::env::temp_dir().join("abyss-ffi-texture-import");
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets/textures")).expect("a temp directory");
    let source = root.join("assets/textures/a.png");
    image::RgbaImage::from_pixel(16, 8, image::Rgba([200, 100, 50, 255]))
        .save(&source)
        .expect("the fixture");

    let assets = std::ffi::CString::new(root.join("assets").to_str().unwrap()).unwrap();
    let source = std::ffi::CString::new(source.to_str().unwrap()).unwrap();
    let artifact = std::ffi::CString::new(root.join("cache/a.ktx2").to_str().unwrap()).unwrap();

    unsafe {
        let mut version = 0;
        assert_eq!(abyss_texture_importer_version(&mut version), ABYSS_OK);
        assert_eq!(version, abyss_core::texture::IMPORTER_VERSION);

        let mut made = abyss_core::texture::ImportedTexture::default();
        assert_eq!(
            abyss_texture_import(
                source.as_ptr(),
                ptr::null(),
                ptr::null(),
                artifact.as_ptr(),
                &mut made
            ),
            ABYSS_OK
        );
        assert_eq!((made.width, made.height, made.levels), (16, 8, 5));
        assert_eq!(
            made.format,
            abyss_core::texture::ImportedFormat::Bc1Srgb as u32,
            "compressed, nothing said"
        );

        // For a phone: ASTC 6x6, its sides made whole blocks of six.
        assert_eq!(core::mem::size_of::<abyss_core::import::ImportTarget>(), 8);
        let phone = abyss_core::import::ImportTarget { gpu: 1, format: 0 };
        let android =
            std::ffi::CString::new(root.join("cache/android.ktx2").to_str().unwrap()).unwrap();
        let mut astc = abyss_core::texture::ImportedTexture::default();
        assert_eq!(
            abyss_texture_import(source.as_ptr(), ptr::null(), &phone, android.as_ptr(), &mut astc),
            ABYSS_OK
        );
        assert_eq!((astc.width, astc.height), (18, 12));
        assert_eq!(astc.format, abyss_core::texture::ImportedFormat::Astc6x6Srgb as u32);
        let unknown = abyss_core::import::ImportTarget { gpu: 7, format: 0 };
        assert_ne!(
            abyss_texture_import(
                source.as_ptr(),
                ptr::null(),
                &unknown,
                android.as_ptr(),
                &mut astc
            ),
            ABYSS_OK
        );

        let (mut width, mut height) = (0, 0);
        let mut pixels = vec![0u8; 8 * 8 * 4];
        assert_eq!(
            abyss_texture_preview(
                artifact.as_ptr(),
                1,
                0,
                1,
                8,
                pixels.as_mut_ptr(),
                pixels.len() as u32,
                &mut width,
                &mut height
            ),
            ABYSS_OK
        );
        assert_eq!((width, height), (8, 4));
        assert!(pixels[0].abs_diff(200) <= 4, "its red, decoded: {:?}", &pixels[..4]);
        assert_eq!(&pixels[..4], &[pixels[0], pixels[0], pixels[0], 255], "as gray");

        assert_eq!(
            abyss_texture_preview(
                artifact.as_ptr(),
                0,
                0,
                0,
                16,
                pixels.as_mut_ptr(),
                4,
                &mut width,
                &mut height
            ),
            AbyssError::InvalidImage(String::new()).code(),
            "a buffer too small for it"
        );

        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(&assets_at(assets.as_ptr()), &mut world), ABYSS_OK);
        assert_eq!(
            abyss_image_use_imported(
                world,
                c"textures/a.png".as_ptr(),
                artifact.as_ptr(),
                ptr::null()
            ),
            ABYSS_OK
        );

        let mut image = 0;
        assert_eq!(
            abyss_asset_load_image(world, c"textures/a.png".as_ptr(), ptr::null(), &mut image),
            ABYSS_OK
        );
        let mut state = u32::MAX;
        assert_eq!(abyss_asset_state(world, image, &mut state), ABYSS_OK);
        assert_eq!(state, abyss_core::asset::AssetState::Loaded as u32, "read at once");

        assert_eq!(
            abyss_image_use_imported(world, ptr::null(), artifact.as_ptr(), ptr::null()),
            AbyssError::NullArgument("path").code()
        );

        // How an image is read from its source crosses too, and what it cannot be is refused.
        let blocks = abyss_core::import::ImportSettings {
            filter: abyss_core::import::ImportFilter::Point as u32,
            ..Default::default()
        };
        assert_eq!(abyss_image_use_settings(world, c"textures/b.png".as_ptr(), &blocks), ABYSS_OK);
        assert_eq!(
            abyss_image_use_settings(world, c"textures/b.png".as_ptr(), ptr::null()),
            ABYSS_OK,
            "nothing said"
        );
        let unnamed = abyss_core::import::ImportSettings { wrap: 9, ..Default::default() };
        assert_eq!(
            abyss_image_use_settings(world, c"textures/b.png".as_ptr(), &unnamed),
            AbyssError::InvalidImportSettings(String::new()).code()
        );
        assert_eq!(
            abyss_image_use_settings(world, c"../b.png".as_ptr(), &blocks),
            AbyssError::InvalidAssetPath(String::new()).code()
        );
        assert_eq!(
            abyss_image_use_settings(world, ptr::null(), &blocks),
            AbyssError::NullArgument("path").code()
        );
        abyss_world_destroy(world);
    }

    let missing = std::ffi::CString::new(root.join("none.png").to_str().unwrap()).unwrap();
    let mut made = abyss_core::texture::ImportedTexture::default();
    assert_eq!(
        unsafe {
            abyss_texture_import(
                missing.as_ptr(),
                ptr::null(),
                ptr::null(),
                artifact.as_ptr(),
                &mut made,
            )
        },
        AbyssError::InvalidImage(String::new()).code()
    );
}

/// A world's index of files by identity crosses the boundary, and a material file's image moved
/// since it was written is found through it; a line that is not an identity, a tab and a path
/// is refused, and the index told before is kept.
#[test]
fn an_asset_index_crosses_the_abi() {
    const CHECKER: &[u8] = include_bytes!("../../../../assets/textures/checker.png");
    const STONE: &str = "6d33cf113bfc4cd183855291b38be3c0";

    let root = std::env::temp_dir().join("abyss-ffi-asset-index");
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets/textures")).expect("a temp directory");
    std::fs::write(root.join("assets/textures/stone.png"), CHECKER).expect("the fixture");
    std::fs::write(
            root.join("assets/red.mat"),
            format!(
                r#"{{ "abyssMaterial": 1, "textures": {{ "base_color": "textures/old.png" }}, "ids": {{ "base_color": "{STONE}" }} }}"#
            ),
        )
        .expect("the fixture");
    let assets = std::ffi::CString::new(root.join("assets").to_str().unwrap()).unwrap();

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(&assets_at(assets.as_ptr()), &mut world), ABYSS_OK);

        let index = std::ffi::CString::new(format!("{STONE}\ttextures/stone.png\n")).unwrap();
        assert_eq!(abyss_asset_index_set(world, index.as_ptr()), ABYSS_OK);
        assert_eq!(
            abyss_asset_index_set(world, c"stone\ttextures/stone.png".as_ptr()),
            AbyssError::InvalidAssetPath(String::new()).code()
        );
        assert_eq!(
            abyss_asset_index_set(world, ptr::null()),
            AbyssError::NullArgument("index").code()
        );

        let mut material = 0;
        assert_eq!(
            abyss_asset_load_material(world, c"red.mat".as_ptr(), ptr::null(), &mut material),
            ABYSS_OK
        );
        let mut spec = abyss_core::asset::MaterialSpec::default();
        assert_eq!(abyss_material_spec(world, material, &mut spec), ABYSS_OK);
        let mut path = [0u8; 64];
        let mut written = 0;
        assert_eq!(
            abyss_asset_path(
                world,
                spec.base_color_texture,
                path.as_mut_ptr().cast(),
                path.len() as u32,
                &mut written
            ),
            ABYSS_OK
        );
        assert_eq!(
            &path[..written as usize - 1],
            b"textures/stone.png",
            "its image found by its identity, at the path the index says"
        );
        abyss_world_destroy(world);
    }
}

/// A model's import crosses the boundary: the importer's version, what an import made, what
/// its file holds as JSON in two calls, and a world reading a mesh out of it.
#[test]
fn a_model_import_crosses_the_abi() {
    const PYRAMID: &[u8] = include_bytes!("../../../../assets/models/pyramid.gltf");
    assert_eq!(core::mem::size_of::<abyss_core::model::ImportedModel>(), 48);

    let root = std::env::temp_dir().join("abyss-ffi-model-import");
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets/models")).expect("a temp directory");
    std::fs::write(root.join("assets/models/pyramid.gltf"), PYRAMID).expect("the fixture");

    let assets = std::ffi::CString::new(root.join("assets").to_str().unwrap()).unwrap();
    let source = root.join("assets/models/pyramid.gltf");
    let source = std::ffi::CString::new(source.to_str().unwrap()).unwrap();
    let artifact = root.join("cache/models/b6/pyramid.abymesh");
    let artifact = std::ffi::CString::new(artifact.to_str().unwrap()).unwrap();

    unsafe {
        let mut version = 0;
        assert_eq!(abyss_model_importer_version(&mut version), ABYSS_OK);
        assert_eq!(version, abyss_core::model::IMPORTER_VERSION);

        let mut made = abyss_core::model::ImportedModel::default();
        assert_eq!(
            abyss_model_import(
                ptr::null(),
                source.as_ptr(),
                ptr::null(),
                ptr::null(),
                artifact.as_ptr(),
                &mut made
            ),
            ABYSS_OK
        );
        assert_eq!((made.meshes, made.vertices, made.triangles), (1, 18, 6));
        assert_eq!((made.textures, made.textures_refused), (1, 0), "the tiles it carries");
        assert!(root.join("cache/models/b6/pyramid.json").exists(), "its description");
        assert!(root.join("cache/models/b6/pyramid.Texture0.ktx2").exists(), "its tiles");

        let mut needed = 0;
        assert_eq!(
            abyss_model_contents(artifact.as_ptr(), ptr::null_mut(), 0, &mut needed),
            ABYSS_OK
        );
        let mut text = vec![0u8; needed as usize];
        assert_eq!(
            abyss_model_contents(artifact.as_ptr(), text.as_mut_ptr().cast(), needed, &mut needed),
            ABYSS_OK
        );
        let text = std::ffi::CStr::from_bytes_until_nul(&text).unwrap().to_str().unwrap();
        assert!(text.contains(r#""label":"Mesh0/Primitive0""#), "{text}");
        assert!(text.contains(r#""name":"Pyramid""#), "{text}");
        assert!(text.contains(r#""streams":["position","normal","UV0","tangent"]"#), "{text}");
        assert!(text.contains(r#""topology":"triangles""#), "{text}");

        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(&assets_at(assets.as_ptr()), &mut world), ABYSS_OK);
        assert_eq!(
            abyss_model_use_imported(world, c"models/pyramid.gltf".as_ptr(), artifact.as_ptr()),
            ABYSS_OK
        );
        let mut mesh = 0;
        assert_eq!(
            abyss_asset_load_mesh(
                world,
                c"models/pyramid.gltf#Mesh0/Primitive0".as_ptr(),
                ptr::null(),
                &mut mesh
            ),
            ABYSS_OK
        );

        let loaded = abyss_core::asset::AssetState::Loaded as u32;
        let mut state = u32::MAX;
        let deadline = std::time::Instant::now() + std::time::Duration::from_secs(10);
        while state != loaded && std::time::Instant::now() < deadline {
            let mut ran = 0;
            assert_eq!(abyss_bevy_update(world, &mut ran), ABYSS_OK);
            assert_eq!(abyss_world_tick(world), ABYSS_OK);
            assert_eq!(abyss_asset_state(world, mesh, &mut state), ABYSS_OK);
            std::thread::sleep(std::time::Duration::from_millis(2));
        }
        assert_eq!(state, loaded, "read out of the import, on the IO threads");

        assert_eq!(
            abyss_model_use_imported(
                world,
                c"models/pyramid.gltf#Mesh0".as_ptr(),
                artifact.as_ptr()
            ),
            AbyssError::InvalidAssetPath(String::new()).code(),
            "an import is of a whole file"
        );
        assert_eq!(
            abyss_model_use_imported(world, ptr::null(), artifact.as_ptr()),
            AbyssError::NullArgument("path").code()
        );
        abyss_world_destroy(world);
    }

    let missing = std::ffi::CString::new(root.join("none.gltf").to_str().unwrap()).unwrap();
    let mut made = abyss_core::model::ImportedModel::default();
    assert_eq!(
        unsafe {
            abyss_model_import(
                ptr::null(),
                missing.as_ptr(),
                ptr::null(),
                ptr::null(),
                artifact.as_ptr(),
                &mut made,
            )
        },
        AbyssError::InvalidMesh(String::new()).code()
    );
}

/// What a rectangle in the Scene panel sees crosses the boundary: none in a world with nothing
/// drawn, said with no buffer to write them to; with no lens, or nowhere to say how many, it is
/// refused. What it sees of a world with meshes is asked from C#, as a ray's hits are.
#[test]
fn what_a_rectangle_sees_crosses_the_abi() {
    use abyss_core::gizmo::Lens;

    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);
        let lens = Lens {
            position: [0.0; 3],
            rotation: [0.0, 0.0, 0.0, 1.0],
            fov: core::f32::consts::FRAC_PI_4,
            near: 0.1,
            width: 200.0,
            height: 200.0,
            half_height: 0.0,
        };

        let (mut written, mut total) = (u32::MAX, u32::MAX);
        let mut seen = [u64::MAX; 2];
        assert_eq!(
            abyss_world_seen_in(
                world,
                &lens,
                0.0,
                0.0,
                200.0,
                200.0,
                seen.as_mut_ptr(),
                2,
                &mut written,
                &mut total
            ),
            ABYSS_OK
        );
        assert_eq!((written, total, seen), (0, 0, [u64::MAX; 2]));

        assert_eq!(
            abyss_world_seen_in(
                world,
                ptr::null(),
                0.0,
                0.0,
                200.0,
                200.0,
                ptr::null_mut(),
                0,
                &mut written,
                &mut total
            ),
            AbyssError::NullArgument("lens").code()
        );
        assert_eq!(
            abyss_world_seen_in(
                world,
                &lens,
                0.0,
                0.0,
                200.0,
                200.0,
                ptr::null_mut(),
                0,
                &mut written,
                ptr::null_mut()
            ),
            AbyssError::NullArgument("out_total").code()
        );

        abyss_world_destroy(world);
    }
}

/// A pack is written and read across the boundary, found by its path; a buffer too small for
/// an entry is refused by its code and nothing is written into it.
#[test]
fn a_pack_is_written_and_read_across_the_abi() {
    let root = std::env::temp_dir().join(format!("abyss-ffi-pack-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(&root).unwrap();
    let path = std::ffi::CString::new(root.join("game.abypack").to_str().unwrap()).unwrap();
    let name = std::ffi::CString::new("scenes/level.scene").unwrap();
    let other = std::ffi::CString::new("scenes/other.scene").unwrap();
    let id = [5u8; 16];
    let bytes = [1u8, 2, 3, 4, 5];

    // SAFETY: every pointer is to a live local of the size each call says.
    unsafe {
        let mut writer = ptr::null_mut();
        assert_eq!(abyss_pack_writer_create(path.as_ptr(), 2, &mut writer), 0);
        assert_eq!(
            abyss_pack_writer_add(
                writer,
                id.as_ptr(),
                0,
                abyss_core::pack::EntryKind::Scene as u32,
                name.as_ptr(),
                bytes.as_ptr(),
                bytes.len() as u64,
                ptr::null(),
                0
            ),
            0
        );
        let (mut entries, mut length, mut stored) = (0, 0, 0);
        assert_eq!(abyss_pack_writer_finish(writer, &mut entries, &mut length, &mut stored), 0);
        assert_eq!((entries, length), (1, 5));
        abyss_pack_writer_destroy(writer);

        let mut pack = ptr::null_mut();
        assert_eq!(abyss_pack_open(path.as_ptr(), &mut pack), 0);
        let (mut kind, mut held) = (0, 0);
        assert_eq!(abyss_pack_find(pack, name.as_ptr(), &mut kind, &mut held), 0);
        assert_eq!((kind, held), (abyss_core::pack::EntryKind::Scene as u32, 5));
        assert_eq!(abyss_pack_find(pack, other.as_ptr(), &mut kind, &mut held), 0);
        assert_eq!((kind, held), (0, 0));

        let mut out = [0u8; 8];
        assert_eq!(
            abyss_pack_read(pack, name.as_ptr(), out.as_mut_ptr(), 4),
            AbyssError::InvalidPack(String::new()).code()
        );
        assert_eq!(out, [0; 8], "nothing written into a buffer too small");
        assert_eq!(abyss_pack_read(pack, name.as_ptr(), out.as_mut_ptr(), 8), 0);
        assert_eq!(out[..5], bytes);
        assert_eq!(
            abyss_pack_read(pack, other.as_ptr(), out.as_mut_ptr(), 8),
            AbyssError::InvalidPack(String::new()).code()
        );
        abyss_pack_destroy(pack);
    }

    let _ = std::fs::remove_dir_all(&root);
}

/// The Profiler's calls cross the boundary: recording asked for and read back with nothing yet
/// timed - a world whose loop has not started has no marks - a null buffer with room asked of it
/// refused, and the render thread's parts named, an index past them or another kind empty.
#[test]
fn the_profile_crosses_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);
        assert_eq!(abyss_profile_record(world, 1), ABYSS_OK);

        let (mut frame, mut found) = (7u64, 7u32);
        assert_eq!(abyss_profile_frame(world, &mut frame, &mut found), ABYSS_OK);
        assert_eq!((frame, found), (0, 0), "no frame is being timed");

        let mut frames = [abyss_core::profile::ProfiledFrame::default(); 4];
        let mut written = 9u32;
        assert_eq!(abyss_profile_frames(world, frames.as_mut_ptr(), 4, &mut written), ABYSS_OK);
        assert_eq!(written, 0);
        assert_eq!(
            abyss_profile_frames(world, ptr::null_mut(), 4, &mut written),
            AbyssError::NullArgument("").code()
        );
        let mut renders = [abyss_core::profile::ProfiledRender::default(); 4];
        assert_eq!(abyss_profile_renders(world, renders.as_mut_ptr(), 4, &mut written), ABYSS_OK);
        assert_eq!(written, 0);

        let mut text = [0u8; 64];
        assert_eq!(
            abyss_profile_part_name(world, 1, 1, text.as_mut_ptr().cast(), 64, &mut written),
            ABYSS_OK
        );
        let name = std::ffi::CStr::from_bytes_until_nul(&text).unwrap().to_str().unwrap();
        assert_eq!(name, "Window (waits for the display)");
        assert_eq!(written as usize, name.len() + 1);
        for (kind, index) in [(1, 9), (0, 0), (5, 0)] {
            assert_eq!(
                abyss_profile_part_name(world, kind, index, ptr::null_mut(), 0, &mut written),
                ABYSS_OK
            );
            assert_eq!(written, 1, "kind {kind}, index {index}: empty");
        }

        assert_eq!(abyss_profile_record(world, 0), ABYSS_OK);
        abyss_world_destroy(world);
    }
}

/// The safe area crosses the boundary as the engine measured it, each side in its place as the C#
/// lays it out (`SafeAreaRecord`: top, right, bottom, left); and nowhere to write it is refused.
/// What a view of the game's own is told to cover grows it, the device's own kept apart, until it
/// is told none; a name that is not UTF-8 is refused.
#[test]
fn the_safe_area_crosses_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);
        let measured =
            abyss_core::display::SafeArea { top: 1.0, right: 2.0, bottom: 3.0, left: 4.0 };
        (*world).world.bevy_world_mut().insert_resource(measured);

        let mut sides = [0.0f32; 4];
        assert_eq!(abyss_display_safe_area(world, sides.as_mut_ptr().cast()), ABYSS_OK);
        assert_eq!(sides, [1.0, 2.0, 3.0, 4.0]);
        assert_ne!(abyss_display_safe_area(world, ptr::null_mut()), ABYSS_OK);

        let by = b"ads";
        assert_eq!(
            abyss_display_set_covered(world, by.as_ptr(), by.len() as u32, 0.0, 0.0, 53.0, 0.0),
            ABYSS_OK
        );
        assert_eq!(abyss_display_safe_area(world, sides.as_mut_ptr().cast()), ABYSS_OK);
        assert_eq!(sides, [1.0, 2.0, 53.0, 4.0]);
        assert_eq!(abyss_display_device_safe_area(world, sides.as_mut_ptr().cast()), ABYSS_OK);
        assert_eq!(sides, [1.0, 2.0, 3.0, 4.0]);
        assert_ne!(abyss_display_device_safe_area(world, ptr::null_mut()), ABYSS_OK);

        assert_eq!(
            abyss_display_set_covered(world, by.as_ptr(), by.len() as u32, 0.0, 0.0, 0.0, 0.0),
            ABYSS_OK
        );
        assert_eq!(abyss_display_safe_area(world, sides.as_mut_ptr().cast()), ABYSS_OK);
        assert_eq!(sides, [1.0, 2.0, 3.0, 4.0]);
        let broken = [0xffu8];
        assert_ne!(
            abyss_display_set_covered(world, broken.as_ptr(), 1, 0.0, 0.0, 9.0, 0.0),
            ABYSS_OK
        );
        abyss_world_destroy(world);
    }
}

/// How far up a phone's keyboard reaches is what the engine keeps: none while none is shown, as
/// it is in a world with no window; and nowhere to write it is refused.
#[test]
fn the_keyboard_crosses_the_abi() {
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);
        let mut bottom = -1.0f32;
        assert_eq!(abyss_display_keyboard(world, &mut bottom), ABYSS_OK);
        assert_eq!(bottom, 0.0, "none shown");
        let shown = abyss_core::ui::keyboard::ScreenKeyboard {
            bottom: 280.0,
            ..abyss_core::ui::keyboard::ScreenKeyboard::default()
        };
        (*world).world.bevy_world_mut().insert_resource(shown);
        assert_eq!(abyss_display_keyboard(world, &mut bottom), ABYSS_OK);
        assert_eq!(bottom, 280.0);
        assert_ne!(abyss_display_keyboard(world, ptr::null_mut()), ABYSS_OK);
        abyss_world_destroy(world);
    }
}
