use bevy_ecs::hierarchy::ChildOf;
use bevy_transform::components::Transform;

use super::*;
use crate::command::{CommandHeader, CommandKind};
use crate::inspect::{ENTITY_IS_SCENE, EntityRow};
use crate::world::AbyssWorld;

fn spawn(world: &mut World) -> Entity {
    world.spawn(Transform::default()).id()
}

/// Three deep: a root, a child and a grandchild.
fn tree(world: &mut World) -> (Entity, Entity, Entity) {
    let root = spawn(world);
    let child = world.spawn((Transform::default(), ChildOf(root))).id();
    let grandchild = world.spawn((Transform::default(), ChildOf(child))).id();
    (root, child, grandchild)
}

fn name_of(world: &World, entity: Entity) -> Option<&str> {
    world.get::<Name>(entity).map(Name::as_str)
}

/// A scene is an entity: called something, from a file or none, and listed among the scenes.
#[test]
fn a_scene_is_an_entity_with_a_name_and_a_path() {
    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();

    let orbit = create(world, "orbit", "scenes/orbit.scene");
    let untitled = create(world, "Untitled", "");

    assert!(is_scene(world, orbit));
    assert_eq!(name_of(world, orbit), Some("orbit"));
    assert_eq!(path_of(world, orbit).unwrap(), "scenes/orbit.scene");
    assert_eq!(path_of(world, untitled).unwrap(), "", "never saved");
    assert_eq!(scenes(world), [orbit, untitled]);
    assert_eq!(entities_in(world, orbit).unwrap(), []);

    saved_as(world, untitled, "arena", "scenes/arena.scene").unwrap();
    assert_eq!(name_of(world, untitled), Some("arena"));
    assert_eq!(path_of(world, untitled).unwrap(), "scenes/arena.scene");

    let thing = spawn(world);
    assert!(!is_scene(world, thing));
    assert!(matches!(path_of(world, thing), Err(AbyssError::NotAScene(_))));
    assert!(matches!(entities_in(world, thing), Err(AbyssError::NotAScene(_))));
    assert!(matches!(saved_as(world, thing, "x", "y"), Err(AbyssError::NotAScene(_))));
}

/// Scenes are listed in the order of the entities with no parent, and a new one is given its place
/// at the end of it as it is made - rather than left to its index, which Bevy gives out again.
#[test]
fn a_new_scene_comes_after_every_scene_there_is() {
    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();

    let first = create(world, "first", "");
    let second = create(world, "second", "");
    assert!(world.get::<crate::order::RootOrder>(second).is_some(), "placed as it was made");

    crate::order::order_roots(world, &[first]).unwrap();
    assert_eq!(scenes(world), [second, first]);

    let third = create(world, "third", "");
    assert_eq!(scenes(world), [second, first, third]);
}

/// The scene keeps the list of what is in it, and nobody writes it but Bevy: an entity that joins
/// is on it, one that dies or leaves is not.
#[test]
fn the_scene_keeps_the_list_of_what_is_in_it() {
    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();
    let scene = create(world, "orbit", "");

    let (first, second) = (spawn(world), spawn(world));
    move_to(world, first, Some(scene)).unwrap();
    move_to(world, second, Some(scene)).unwrap();

    assert_eq!(entities_in(world, scene).unwrap(), [first, second]);
    assert_eq!(scene_of(world, first), Some(scene));

    world.despawn(first);
    assert_eq!(entities_in(world, scene).unwrap(), [second]);

    move_to(world, second, None).unwrap();
    assert_eq!(entities_in(world, scene).unwrap(), []);
    assert_eq!(scene_of(world, second), None);
}

/// Moved from one scene to another, an entity is on the second's list and off the first's.
#[test]
fn an_entity_moved_between_scenes_is_in_one_list() {
    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();
    let (orbit, moons) = (create(world, "orbit", ""), create(world, "moons", ""));

    let thing = spawn(world);
    move_to(world, thing, Some(orbit)).unwrap();
    move_to(world, thing, Some(moons)).unwrap();

    assert_eq!(entities_in(world, orbit).unwrap(), []);
    assert_eq!(entities_in(world, moons).unwrap(), [thing]);
}

/// Put under an entity in a scene, an entity joins that scene, and what is under it joins too; put
/// under one in none, it leaves.
#[test]
fn a_child_is_in_its_parent_s_scene() {
    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();
    let scene = create(world, "orbit", "");

    let holder = spawn(world);
    move_to(world, holder, Some(scene)).unwrap();

    let (root, child, grandchild) = tree(world);
    world.entity_mut(root).insert(ChildOf(holder));

    for entity in [root, child, grandchild] {
        assert_eq!(scene_of(world, entity), Some(scene), "{entity}");
    }

    let outside = spawn(world);
    world.entity_mut(child).insert(ChildOf(outside));

    assert_eq!(scene_of(world, root), Some(scene), "it kept its own parent");
    assert_eq!(scene_of(world, child), None);
    assert_eq!(scene_of(world, grandchild), None);
    assert_eq!(entities_in(world, scene).unwrap(), [holder, root]);
}

/// A child spawned under an entity in a scene is in that scene from the start.
#[test]
fn a_child_spawned_in_place_is_in_its_parent_s_scene() {
    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();
    let scene = create(world, "orbit", "");

    let parent = spawn(world);
    move_to(world, parent, Some(scene)).unwrap();
    let child = world.spawn((Transform::default(), ChildOf(parent))).id();

    assert_eq!(scene_of(world, child), Some(scene));
}

/// Taken out from under its parent, an entity stays in the scene it was in: it is a root of that
/// scene now.
#[test]
fn taken_from_under_its_parent_an_entity_stays_in_its_scene() {
    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();
    let scene = create(world, "orbit", "");

    let (root, child, grandchild) = tree(world);
    move_to(world, root, Some(scene)).unwrap();
    world.entity_mut(child).remove::<ChildOf>();

    assert_eq!(scene_of(world, child), Some(scene));
    assert_eq!(scene_of(world, grandchild), Some(scene));
}

/// Moving an entity with no parent takes everything under it, to a scene and out of every one.
#[test]
fn moving_a_root_takes_everything_under_it() {
    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();
    let (orbit, moons) = (create(world, "orbit", ""), create(world, "moons", ""));
    let (root, child, grandchild) = tree(world);

    for (wanted, why) in [(Some(orbit), "in"), (Some(moons), "moved on"), (None, "out")] {
        move_to(world, root, wanted).unwrap();

        for entity in [root, child, grandchild] {
            assert_eq!(scene_of(world, entity), wanted, "{why}: {entity}");
        }
    }

    assert_eq!(entities_in(world, orbit).unwrap(), []);
    assert_eq!(entities_in(world, moons).unwrap(), []);
}

/// A child is in its parent's scene and a scene is in none, so neither can be moved; nor can
/// anything be moved into an entity that is not a scene.
#[test]
fn a_child_or_a_scene_cannot_be_moved() {
    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();
    let (orbit, moons) = (create(world, "orbit", ""), create(world, "moons", ""));
    let (root, child, _) = tree(world);
    move_to(world, root, Some(orbit)).unwrap();

    assert!(matches!(move_to(world, child, Some(moons)), Err(AbyssError::InvalidSceneMove(_))));
    assert!(matches!(move_to(world, child, None), Err(AbyssError::InvalidSceneMove(_))));
    assert!(matches!(move_to(world, moons, Some(orbit)), Err(AbyssError::InvalidSceneMove(_))));
    assert!(matches!(move_to(world, root, Some(child)), Err(AbyssError::NotAScene(_))));
    assert_eq!(scene_of(world, child), Some(orbit), "nothing refused moved anything");

    world.despawn(moons);
    assert!(matches!(move_to(world, root, Some(moons)), Err(AbyssError::NotAScene(_))));

    let gone = spawn(world);
    world.despawn(gone);
    assert!(matches!(move_to(world, gone, Some(orbit)), Err(AbyssError::EntityNotFound(_))));
}

/// Unloading a scene despawns it and everything in it, children included, and nothing else.
#[test]
fn unloading_a_scene_despawns_everything_in_it_and_nothing_else() {
    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();
    let (orbit, moons) = (create(world, "orbit", ""), create(world, "moons", ""));

    let (root, child, grandchild) = tree(world);
    move_to(world, root, Some(orbit)).unwrap();
    let moon = spawn(world);
    move_to(world, moon, Some(moons)).unwrap();
    let outside = spawn(world);

    assert_eq!(unload(world, orbit).unwrap(), 3);

    for gone in [orbit, root, child, grandchild] {
        assert!(world.get_entity(gone).is_err(), "{gone}");
    }

    for kept in [moons, moon, outside] {
        assert!(world.get_entity(kept).is_ok(), "{kept}");
    }

    assert_eq!(scenes(world), [moons]);
    assert!(matches!(unload(world, orbit), Err(AbyssError::NotAScene(_))));
    assert!(matches!(unload(world, outside), Err(AbyssError::NotAScene(_))));
}

/// The command puts entities in a scene and out of one, and skips what it cannot move as a command
/// skips what has gone: a child, a scene that is not there.
#[test]
fn the_set_scene_command_moves_and_skips_what_it_cannot() {
    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();
    let scene = create(world, "orbit", "");
    let (root, child, _) = tree(world);
    let loose = spawn(world);
    let elsewhere = spawn(world);
    move_to(world, elsewhere, Some(scene)).unwrap();
    let gone = create(world, "gone", "");
    world.despawn(gone);

    let pairs = [(root, scene.to_bits()), (child, 0), (loose, gone.to_bits()), (elsewhere, 0)];
    let mut data = Vec::new();
    for (entity, _) in pairs {
        data.extend_from_slice(&entity.to_bits().to_ne_bytes());
    }
    for (_, scene) in pairs {
        data.extend_from_slice(&scene.to_ne_bytes());
    }

    let headers = [CommandHeader {
        kind: CommandKind::SetScene as u32,
        archetype: 0,
        count: pairs.len() as u32,
        data_offset: 0,
    }];
    // SAFETY: the payload holds four entity ids followed by four scene ids.
    let outcome =
        unsafe { crate::command::apply(&mut abyss, &headers, data.as_ptr(), data.len()) }.unwrap();
    let world = abyss.bevy_world();

    assert_eq!(outcome.added, 2, "the root, in; the one elsewhere, out");
    assert_eq!(scene_of(world, root), Some(scene));
    assert_eq!(scene_of(world, child), Some(scene), "with its parent, not as it was told");
    assert_eq!(scene_of(world, loose), None, "its scene had gone");
    assert_eq!(scene_of(world, elsewhere), None);
}

/// Each row says which scene its entity is in, and a scene's own row says it is one.
#[test]
fn each_row_says_its_scene_and_a_scene_says_it_is_one() {
    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();
    let scene = create(world, "orbit", "");
    let (root, child, _) = tree(world);
    move_to(world, root, Some(scene)).unwrap();
    let outside = spawn(world);

    let mut rows = vec![EntityRow::default(); 4096];
    let (written, _) = crate::inspect::entities(abyss.bevy_world(), 0, &mut rows);
    let row = |entity: Entity| {
        *rows[..written as usize].iter().find(|row| row.bits == entity.to_bits()).unwrap()
    };

    assert_eq!(row(root).scene, scene.to_bits());
    assert_eq!(row(child).scene, scene.to_bits());
    assert_eq!(row(outside).scene, 0);
    assert_eq!(row(scene).scene, 0, "a scene is in none");
    assert_ne!(row(scene).flags & ENTITY_IS_SCENE, 0);
    assert_eq!(row(root).flags & ENTITY_IS_SCENE, 0);
}

/// How many entities a query that names no marker finds: what a game's system or the renderer
/// would see.
fn seen(world: &mut World) -> Vec<Entity> {
    let mut found: Vec<Entity> =
        world.query_filtered::<Entity, bevy_ecs::query::With<Transform>>().iter(world).collect();
    found.sort_unstable_by_key(|entity| entity.index());
    found
}

/// Anything in a loading scene is left out of every query - put in it, spawned under something in
/// it, or there before it was switched - and anything that leaves it is seen again.
#[test]
fn anything_in_a_loading_scene_is_left_out_of_every_query() {
    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();
    let level = create(world, "level", "");
    let outside = spawn(world);
    let early = spawn(world);
    move_to(world, early, Some(level)).unwrap();

    assert_eq!(set_loading(world, level, true).unwrap(), 1);
    assert!(is_loading(world, level).unwrap());
    assert!(world.get::<Loading>(early).is_some(), "there before it was switched");

    let (root, child, grandchild) = tree(world);
    move_to(world, root, Some(level)).unwrap();
    world.flush();
    let late = world.spawn((Transform::default(), ChildOf(root))).id();
    world.flush();

    for hidden in [early, root, child, grandchild, late] {
        assert!(world.get::<Loading>(hidden).is_some(), "{hidden}");
    }
    assert_eq!(seen(world), [outside]);

    move_to(world, early, None).unwrap();
    assert!(world.get::<Loading>(early).is_none(), "out of the scene, it is seen again");
    assert_eq!(seen(world), [outside, early]);
}

/// Shown, a scene's entities come back into every query with their transforms marked changed, so
/// propagation places them; what the scene switched off itself stays off, since only the loader's
/// marker comes off.
#[test]
fn showing_a_scene_takes_off_only_the_loader_s_marker() {
    use bevy_ecs::change_detection::DetectChanges;
    use bevy_ecs::entity_disabling::Disabled;

    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();
    let level = create(world, "level", "");
    set_loading(world, level, true).unwrap();

    let shown = spawn(world);
    let off = spawn(world);
    move_to(world, shown, Some(level)).unwrap();
    move_to(world, off, Some(level)).unwrap();
    world.entity_mut(off).insert(Disabled);
    world.clear_trackers();

    assert_eq!(set_loading(world, level, false).unwrap(), 2);

    assert!(!is_loading(world, level).unwrap());
    assert_eq!(seen(world), [shown]);
    assert!(world.get::<Disabled>(off).is_some(), "switched off by the scene, it stays off");
    assert!(world.get::<Loading>(off).is_none());
    assert!(
        world.entity(shown).get_ref::<Transform>().unwrap().is_changed(),
        "propagation sees it"
    );
}

/// A camera shown is set up again for what it draws into: Bevy does that only for a camera added
/// or whose projection changed since it last looked, and it never looked at one while it was
/// loading, so its projection is woken as it is shown - all at once, or a few at a time.
#[test]
fn a_camera_shown_after_its_scene_loaded_is_set_up_again() {
    use bevy_camera::Projection;
    use bevy_ecs::change_detection::DetectChanges;

    for gradually in [false, true] {
        let mut abyss = AbyssWorld::new();
        let world = abyss.bevy_world_mut();
        let level = create(world, "level", "");
        set_loading(world, level, true).unwrap();
        let camera = world.spawn((Transform::default(), Projection::default())).id();
        move_to(world, camera, Some(level)).unwrap();
        world.clear_trackers();

        if gradually {
            assert_eq!(show(world, &[camera]), 1);
        } else {
            set_loading(world, level, false).unwrap();
        }

        assert!(
            world.entity(camera).get_ref::<Projection>().unwrap().is_changed(),
            "gradually: {gradually}"
        );
    }
}

/// What a system waits to see added: as Bevy gives a sprite its quad only when its `Sprite` was
/// added since it last looked (bevy_sprite_render 0.20.1, `src/sprite_mesh/mod.rs:61-80`).
#[derive(Component)]
struct Awaited;

/// What [`notice`] saw added, in the order it saw it.
#[derive(bevy_ecs::resource::Resource, Default)]
struct Noticed(Vec<Entity>);

fn notice(
    added: bevy_ecs::system::Query<Entity, bevy_ecs::query::Added<Awaited>>,
    mut noticed: bevy_ecs::system::ResMut<Noticed>,
) {
    noticed.0.extend(&added);
}

/// A scene shown after frames of loading is new to every system: each left its entities out while
/// they were loading, and one that waits for a component added would otherwise never see them -
/// as a game's sprites were never given their quads, and drew nothing. All at once, or a few at a
/// time.
#[test]
fn what_a_scene_shows_is_added_for_every_system() {
    for gradually in [false, true] {
        let mut abyss = AbyssWorld::new();
        let app = abyss.app_mut().unwrap();
        app.init_resource::<Noticed>();
        app.add_systems(bevy_app::PostUpdate, notice);
        let world = abyss.bevy_world_mut();
        let level = create(world, "level", "");
        set_loading(world, level, true).unwrap();
        let awaited = world.spawn((Transform::default(), Awaited)).id();
        move_to(world, awaited, Some(level)).unwrap();

        abyss.update_bevy().unwrap();
        abyss.update_bevy().unwrap();
        assert!(abyss.bevy_world().resource::<Noticed>().0.is_empty(), "loading, it is left out");

        let world = abyss.bevy_world_mut();
        if gradually {
            show(world, &[awaited]);
        } else {
            set_loading(world, level, false).unwrap();
        }

        abyss.update_bevy().unwrap();
        assert_eq!(abyss.bevy_world().resource::<Noticed>().0, [awaited], "gradually: {gradually}");
    }
}

/// An unload starts by switching the scene back: everything in it is gone from every query at once,
/// before anything is despawned.
#[test]
fn switching_a_shown_scene_back_hides_everything_in_it_at_once() {
    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();
    let level = create(world, "level", "");
    let (root, child, _) = tree(world);
    move_to(world, root, Some(level)).unwrap();
    world.flush();
    assert_eq!(seen(world).len(), 3);

    assert_eq!(set_loading(world, level, true).unwrap(), 3);
    assert!(seen(world).is_empty());
    assert!(world.get::<Loading>(child).is_some());

    let thing = spawn(world);
    assert!(matches!(set_loading(world, thing, true), Err(AbyssError::NotAScene(_))));
    assert!(matches!(is_loading(world, thing), Err(AbyssError::NotAScene(_))));
}

/// A scene is made at an id reserved for it, loading or not, listed with the others; an id already
/// spawned at is refused.
#[test]
fn a_scene_is_made_at_an_id_reserved_for_it() {
    let mut abyss = AbyssWorld::new();
    let reserved = crate::command::reserve(&abyss, 2);
    let world = abyss.bevy_world_mut();
    let first = create(world, "first", "");

    let level = Entity::try_from_bits(reserved[0]).unwrap();
    assert_eq!(create_at(world, level, "level", "scenes/level.scene", true).unwrap(), level);
    let shown = Entity::try_from_bits(reserved[1]).unwrap();
    create_at(world, shown, "shown", "", false).unwrap();

    assert_eq!(scenes(world), [first, level, shown]);
    assert_eq!(name_of(world, level), Some("level"));
    assert_eq!(path_of(world, level).unwrap(), "scenes/level.scene");
    assert!(is_loading(world, level).unwrap());
    assert!(!is_loading(world, shown).unwrap());

    assert!(matches!(
        create_at(world, level, "again", "", false),
        Err(AbyssError::EntityAlreadyExists(_))
    ));
}

/// A row says when its entity is in a loading scene, so a panel can leave it out until it is shown.
#[test]
fn a_row_says_its_entity_is_loading() {
    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();
    let level = create(world, "level", "");
    set_loading(world, level, true).unwrap();
    let hidden = spawn(world);
    move_to(world, hidden, Some(level)).unwrap();
    let outside = spawn(world);

    let mut rows = vec![EntityRow::default(); 4096];
    let (written, _) = crate::inspect::entities(abyss.bevy_world(), 0, &mut rows);
    let row = |entity: Entity| {
        *rows[..written as usize].iter().find(|row| row.bits == entity.to_bits()).unwrap()
    };

    assert_ne!(row(hidden).flags & crate::inspect::ENTITY_IS_LOADING, 0);
    assert_eq!(row(outside).flags & crate::inspect::ENTITY_IS_LOADING, 0);
    assert_eq!(row(level).flags & crate::inspect::ENTITY_IS_LOADING, 0, "the scene is listed");
}

/// Entities of a loading scene are shown ahead of the rest, each woken, and one under something
/// still loading brings that in with it; the scene stays loading, so what is put in it after is
/// loading still.
#[test]
fn some_of_a_scene_is_shown_ahead_of_the_rest_and_never_under_something_hidden() {
    use bevy_ecs::change_detection::DetectChanges;

    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();
    let level = create(world, "level", "");
    set_loading(world, level, true).unwrap();

    let (root, child, grandchild) = tree(world);
    let other = spawn(world);
    move_to(world, root, Some(level)).unwrap();
    move_to(world, other, Some(level)).unwrap();
    world.flush();
    world.clear_trackers();

    assert_eq!(show(world, &[child]), 2, "its parent with it");
    assert_eq!(seen(world), [root, child]);
    assert!(world.entity(root).get_ref::<Transform>().unwrap().is_changed());
    assert!(world.entity(child).get_ref::<Transform>().unwrap().is_changed());

    let gone = spawn(world);
    world.despawn(gone);
    assert_eq!(show(world, &[root, grandchild, gone]), 1, "what is shown or gone is passed over");
    assert_eq!(seen(world), [root, child, grandchild]);

    assert!(is_loading(world, level).unwrap(), "the rest of it is still loading");
    assert!(world.get::<Loading>(other).is_some());

    let late = world.spawn((Transform::default(), ChildOf(other))).id();
    world.flush();
    assert!(world.get::<Loading>(late).is_some(), "put in the scene after, it is loading still");
}

/// A scene's list, in the order each joined it, is put in tree order - each entity before what is
/// under it, children in their order, the entities with no parent in theirs - and kept so.
#[test]
fn a_scene_s_list_is_sorted_into_tree_order() {
    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();
    let level = create(world, "level", "");

    // As a load does it: each spawned into the scene with no parent, and parented after.
    let [leaf, second, first, middle] = [(); 4].map(|()| {
        let entity = spawn(world);
        move_to(world, entity, Some(level)).unwrap();
        entity
    });
    world.entity_mut(middle).insert(ChildOf(first));
    world.entity_mut(leaf).insert(ChildOf(middle));
    let last = world.spawn((Transform::default(), ChildOf(first))).id();
    crate::order::order_roots(world, &[first, second]).unwrap();
    world.flush();

    assert_eq!(entities_in(world, level).unwrap(), [leaf, second, first, middle, last]);
    assert_eq!(sort_by_tree(world, level).unwrap(), [first, middle, leaf, last, second]);
    assert_eq!(entities_in(world, level).unwrap(), [first, middle, leaf, last, second], "kept");

    // Read backwards, each comes off the end of the list.
    world.despawn(second);
    world.despawn(last);
    assert_eq!(entities_in(world, level).unwrap(), [first, middle, leaf]);

    let thing = spawn(world);
    assert!(matches!(sort_by_tree(world, thing), Err(AbyssError::NotAScene(_))));
}

/// A sort keeps everything in the scene, what the walk from its roots does not reach too - marked
/// in it straight, under a parent in no scene - after the rest, rather than leave it off the list.
#[test]
fn a_sort_keeps_what_the_walk_from_the_roots_does_not_reach() {
    let mut abyss = AbyssWorld::new();
    let world = abyss.bevy_world_mut();
    let level = create(world, "level", "");

    let loose = spawn(world);
    move_to(world, loose, Some(level)).unwrap();
    let (root, child, grandchild) = tree(world);
    world.entity_mut(child).insert(InScene(level));
    world.flush();
    assert_eq!(scene_of(world, root), None);

    assert_eq!(sort_by_tree(world, level).unwrap(), [loose, child, grandchild]);
    assert_eq!(entities_in(world, level).unwrap(), [loose, child, grandchild]);
}

/// A world that works out what is visible, as one that renders does.
fn seeing() -> AbyssWorld {
    use bevy_asset::AssetApp as _;

    let mut abyss = AbyssWorld::new();
    let app = abyss.app_mut().unwrap();
    app.add_plugins((
        bevy_asset::AssetPlugin::default(),
        bevy_camera::visibility::VisibilityPlugin,
    ));
    app.init_asset::<bevy_mesh::Mesh>();
    app.init_asset::<bevy_mesh::skinning::SkinnedMeshInverseBindposes>();
    abyss
}

fn visible(abyss: &AbyssWorld, entity: Entity) -> bool {
    abyss.bevy_world().get::<bevy_camera::visibility::InheritedVisibility>(entity).unwrap().get()
}

/// A scene shown after frames of loading is seen: Bevy works out whether an entity is visible only
/// when its visibility or its parent changed, and never looked at these while they were loading,
/// so each is woken as it is shown - all at once, or a few at a time.
#[test]
fn a_scene_shown_after_frames_of_loading_is_visible() {
    use bevy_camera::visibility::Visibility;

    for gradually in [false, true] {
        let mut abyss = seeing();
        let world = abyss.bevy_world_mut();
        let level = create(world, "level", "");
        set_loading(world, level, true).unwrap();
        let root = world.spawn((Transform::default(), Visibility::Inherited)).id();
        let child = world.spawn((Transform::default(), Visibility::Inherited, ChildOf(root))).id();
        move_to(world, root, Some(level)).unwrap();

        abyss.update_bevy().unwrap();
        abyss.update_bevy().unwrap();

        let world = abyss.bevy_world_mut();
        if gradually {
            show(world, &[root]);
            abyss.update_bevy().unwrap();
            assert!(visible(&abyss, root), "its root, a frame before the rest");
            show(abyss.bevy_world_mut(), &[child]);
        } else {
            set_loading(world, level, false).unwrap();
        }

        abyss.update_bevy().unwrap();
        assert!(visible(&abyss, root) && visible(&abyss, child), "gradually: {gradually}");
    }
}
