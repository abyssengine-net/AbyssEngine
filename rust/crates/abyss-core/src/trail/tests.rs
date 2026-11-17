use std::time::Duration;

use bevy_mesh::VertexAttributeValues;
use bevy_transform::components::Transform;

use super::*;
use crate::particles::trails::{LYING_RIBBON_DRAWING, RIBBON_DRAWING};
use crate::world::{AbyssWorld, WorldSetup};

/// A frame's time: a tenth of a second, so ten make one.
const FRAME: Duration = Duration::from_millis(100);

/// A world with assets whose frames each take [`FRAME`], playing.
fn world() -> AbyssWorld {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(FRAME));
    world
}

/// `count` frames.
fn frames(world: &mut AbyssWorld, count: u32) {
    for _ in 0..count {
        world.update_bevy().unwrap();
        world.tick();
    }
}

/// A Trail on an entity at the origin.
fn trail(world: &mut AbyssWorld, trail: Trail) -> Entity {
    world.bevy_world_mut().spawn((trail, Transform::default(), GlobalTransform::default())).id()
}

/// Moves `entity` to `x` along X.
fn move_to(world: &mut AbyssWorld, entity: Entity, x: f32) {
    world.bevy_world_mut().get_mut::<Transform>(entity).unwrap().translation =
        Vec3::new(x, 0.0, 0.0);
}

/// Where the points the Trail on `entity` has left are along X, the oldest first.
fn left(world: &AbyssWorld, entity: Entity) -> Vec<f32> {
    world.bevy_world().resource::<TrailRuns>().points(entity).iter().map(|point| point.x).collect()
}

/// A Trail's entity leaves a point where it is as it starts, and another each time it has gone Min
/// Vertex Distance from the last, never between; each lasts Time seconds and goes, the oldest first.
#[test]
fn its_entity_leaves_points_as_it_moves_each_lasting_its_time() {
    let mut world = world();
    let entity =
        trail(&mut world, Trail { time: 0.45, minimum_vertex_distance: 0.5, ..Trail::default() });

    frames(&mut world, 1);
    assert_eq!(left(&world, entity), vec![0.0], "where it starts");

    move_to(&mut world, entity, 0.3);
    frames(&mut world, 1);
    assert_eq!(left(&world, entity), vec![0.0], "not far enough");
    assert_eq!(world.bevy_world().resource::<TrailRuns>().get(entity).unwrap().head.x, 0.3);

    move_to(&mut world, entity, 0.6);
    frames(&mut world, 1);
    assert_eq!(left(&world, entity), vec![0.0, 0.6]);

    // The first, left three frames ago, lasts until its time is up; the second a little longer.
    frames(&mut world, 2);
    assert_eq!(left(&world, entity), vec![0.0, 0.6]);
    frames(&mut world, 1);
    assert_eq!(left(&world, entity), vec![0.6], "the oldest gone first");

    // A Trail taken off goes with what it left.
    world.bevy_world_mut().entity_mut(entity).remove::<Trail>();
    frames(&mut world, 1);
    assert!(world.bevy_world().resource::<TrailRuns>().get(entity).is_none());
}

/// One not emitting leaves nothing as its entity moves, and its ribbon lets go of its entity: what it
/// left fades as its points go. A game's code adds points of its own, and clears them.
#[test]
fn one_not_emitting_leaves_nothing_and_code_adds_points_and_clears_them() {
    let mut world = world();
    let entity = trail(&mut world, Trail { emitting: false, ..Trail::default() });
    frames(&mut world, 1);
    move_to(&mut world, entity, 2.0);
    frames(&mut world, 1);
    assert!(left(&world, entity).is_empty());

    {
        let runs = &mut *world.bevy_world_mut().resource_mut::<TrailRuns>();
        runs.add_point(entity, Vec3::new(5.0, 0.0, 0.0));
        runs.add_point(entity, Vec3::new(6.0, 0.0, 0.0));
    }
    assert_eq!(left(&world, entity), vec![5.0, 6.0], "the newest last");
    let held = world.bevy_world().get::<Trail>(entity).unwrap().clone();
    let run = world.bevy_world().resource::<TrailRuns>().get(entity).unwrap().clone();
    let ribbon: Vec<f32> =
        ribbon_of(&held, &run, 0.5).iter().map(|point| point.position.x).collect();
    assert_eq!(ribbon, vec![6.0, 5.0], "from the newest, not from its entity at 2");

    world.bevy_world_mut().resource_mut::<TrailRuns>().clear(entity);
    assert!(left(&world, entity).is_empty());

    // Emitting again, from where its entity is.
    world.bevy_world_mut().get_mut::<Trail>(entity).unwrap().emitting = true;
    frames(&mut world, 1);
    assert_eq!(left(&world, entity), vec![2.0]);
}

/// A Trail is left as its entity is moved while the game is edited; begun again, empty, as play
/// starts and as it stops; and held while the game is paused, its points neither left nor let go of.
#[test]
fn it_is_left_while_edited_begun_again_at_play_and_stop_and_held_while_paused() {
    let mut world = world();
    world.set_game_mode(GameMode::Editing).unwrap();
    let entity =
        trail(&mut world, Trail { time: 0.35, minimum_vertex_distance: 0.1, ..Trail::default() });
    frames(&mut world, 1);
    move_to(&mut world, entity, 1.0);
    frames(&mut world, 1);
    assert_eq!(left(&world, entity), vec![0.0, 1.0], "while edited");

    world.set_game_mode(GameMode::Playing).unwrap();
    frames(&mut world, 1);
    assert_eq!(left(&world, entity), vec![1.0], "begun again as play starts");

    world.set_game_mode(GameMode::Paused).unwrap();
    move_to(&mut world, entity, 2.0);
    frames(&mut world, 10);
    assert_eq!(left(&world, entity), vec![1.0], "held: nothing left, nothing let go of");

    world.set_game_mode(GameMode::Playing).unwrap();
    frames(&mut world, 1);
    assert_eq!(left(&world, entity), vec![1.0, 2.0], "on again from where it was");

    world.set_game_mode(GameMode::Editing).unwrap();
    frames(&mut world, 1);
    assert_eq!(left(&world, entity), vec![2.0], "begun again as play stops");
}

/// Its ribbon runs from its entity through its points from the newest to the oldest, each as wide as
/// Width times Width over Trail and of Color over Trail's color for how far along it is; a number
/// picked between two is picked by its lot. One point, or its entity where it left its last, is no
/// ribbon.
#[test]
fn its_ribbon_runs_from_its_entity_wide_and_colored_along_it() {
    let at = |x: f32, born: f32| TrailPoint { position: Vec3::new(x, 0.0, 0.0), born };
    let run = TrailRun {
        points: VecDeque::from([at(0.0, 0.0), at(1.0, 0.1), at(3.0, 0.2)]),
        head: Vec3::new(4.0, 0.0, 0.0),
        up: Vec3::Y,
    };
    let trail = Trail { width: 2.0, ..Trail::default() };
    let ribbon = ribbon_of(&trail, &run, 0.5);
    let places: Vec<f32> = ribbon.iter().map(|point| point.position.x).collect();
    assert_eq!(places, vec![4.0, 3.0, 1.0, 0.0], "from its entity, the newest first");
    assert!((ribbon[0].width - 2.0).abs() < 1e-5 && ribbon[3].width.abs() < 1e-5, "{ribbon:?}");
    assert!(ribbon[1].width > ribbon[2].width, "narrowing toward its tail");
    assert_eq!((ribbon[0].color.w, ribbon[3].color.w), (1.0, 0.0), "white, fading out");

    let between = Trail {
        width: 1.0,
        width_over_trail: ParticleNumber::RandomBetween { min: 1.0, max: 3.0 },
        ..Trail::default()
    };
    assert!(ribbon_of(&between, &run, 0.25).iter().all(|point| (point.width - 1.5).abs() < 1e-5));

    let alone = TrailRun { points: VecDeque::from([at(4.0, 0.0)]), ..run.clone() };
    assert!(ribbon_of(&trail, &alone, 0.5).is_empty(), "its entity where it left its last");
    let stopped = Trail { emitting: false, ..trail.clone() };
    assert!(
        ribbon_of(&stopped, &TrailRun { points: VecDeque::from([at(0.0, 0.0)]), ..run }, 0.5)
            .is_empty()
    );
}

/// Its mesh faces the camera; with Local alignment lies in its entity's XZ plane, facing its +Y, seen
/// from either side; flat, is laid in the XY plane; its texture tiled once every Tile Length.
#[test]
fn its_mesh_faces_the_camera_lies_in_its_plane_or_is_flat() {
    let entity = bevy_ecs::world::World::new().spawn_empty().id();
    let run = TrailRun {
        points: VecDeque::from([
            TrailPoint { position: Vec3::ZERO, born: 0.0 },
            TrailPoint { position: Vec3::new(1.0, 0.0, 0.0), born: 0.1 },
        ]),
        head: Vec3::new(2.0, 0.0, 0.0),
        up: Vec3::Z,
    };
    let drawing = |mesh: &Mesh| match mesh.attribute(crate::particles::draw::DRAWING) {
        Some(VertexAttributeValues::Float32x4(drawn)) => drawn[0],
        _ => panic!("drawing"),
    };
    let triangles = |mesh: &Mesh| mesh.indices().map_or(0, |indices| indices.len() / 3);

    let view = mesh_of(&Trail::default(), &run, entity, Vec3::ZERO).unwrap();
    assert_eq!(drawing(&view), [RIBBON_DRAWING, 0.0, 0.0, 0.0]);
    assert_eq!(triangles(&view), 4, "two a piece, facing whoever looks");

    let local = Trail { alignment: RibbonAlignment::Local, ..Trail::default() };
    let lying = mesh_of(&local, &run, entity, Vec3::ZERO).unwrap();
    assert_eq!(drawing(&lying), [LYING_RIBBON_DRAWING, 0.0, 0.0, 1.0], "facing its +Y, here Z");
    assert_eq!(triangles(&lying), 8, "both ways, its back too");

    let flat = Trail { flat: true, alignment: RibbonAlignment::Local, ..Trail::default() };
    let laid = mesh_of(&flat, &run, entity, Vec3::new(2.0, 0.0, 0.0)).unwrap();
    assert!(laid.attribute(crate::particles::draw::DRAWING).is_none(), "laid flat on the CPU");
    let Some(VertexAttributeValues::Float32x3(positions)) =
        laid.attribute(Mesh::ATTRIBUTE_POSITION)
    else {
        panic!("positions");
    };
    assert_eq!((positions[0], positions[1]), ([0.0, 0.25, 0.0], [0.0, -0.25, 0.0]));

    let tiled =
        Trail { texture_mode: TrailTextureMode::Tile, tile_length: 0.5, ..Trail::default() };
    let mesh = mesh_of(&tiled, &run, entity, Vec3::ZERO).unwrap();
    let Some(VertexAttributeValues::Float32x2(uvs)) = mesh.attribute(Mesh::ATTRIBUTE_UV_0) else {
        panic!("uvs");
    };
    assert_eq!(uvs.iter().step_by(2).map(|uv| uv[0]).collect::<Vec<_>>(), vec![0.0, 2.0, 4.0]);

    // A width picked between two is picked by its entity's own lot, the same every frame.
    let lot = crate::particles::trails::lot_of(entity.to_bits());
    assert!((lot - 0.5).abs() > 1e-3, "a lot that tells it from the middle: {lot}");
    let between = Trail {
        width: 1.0,
        width_over_trail: ParticleNumber::RandomBetween { min: 1.0, max: 3.0 },
        ..Trail::default()
    };
    let mesh = mesh_of(&between, &run, entity, Vec3::ZERO).unwrap();
    let Some(VertexAttributeValues::Float32x2(sides)) =
        mesh.attribute(crate::particles::draw::CORNER)
    else {
        panic!("sides");
    };
    assert!((sides[1][0] - ((1.0 + (2.0 * lot)) / 2.0)).abs() < 1e-5, "{sides:?} for {lot}");

    // Its corner and its ends rounded as it says: three pairs at its one corner, and a half disc of
    // four points and its middle at each end.
    let rounded = Trail { corner_vertices: 1, end_cap_vertices: 2, ..Trail::default() };
    let mesh = mesh_of(&rounded, &run, entity, Vec3::ZERO).unwrap();
    assert_eq!(mesh.count_vertices(), (2 + 6 + 2) + (2 * 5));

    let nothing = TrailRun { points: VecDeque::new(), ..run };
    assert!(mesh_of(&Trail::default(), &nothing, entity, Vec3::ZERO).is_none());
}

/// What a Trail leaves knows its entity's +Y in the world, which one lying in its plane faces: turned
/// a quarter about X, its +Y is the world's +Z.
#[test]
fn it_knows_which_way_its_entity_is_up() {
    let mut world = world();
    let entity = trail(&mut world, Trail::default());
    world.bevy_world_mut().get_mut::<Transform>(entity).unwrap().rotation =
        bevy_math::Quat::from_rotation_x(core::f32::consts::FRAC_PI_2);
    frames(&mut world, 1);
    let up = world.bevy_world().resource::<TrailRuns>().get(entity).unwrap().up;
    assert!(up.abs_diff_eq(Vec3::Z, 1e-5), "{up}");
}

/// A Trail's texture and material are among its choices, as an emitter's are: none, the soft streak,
/// or one of the engine's shapes; and none, its texture then saying, or a material file.
#[test]
fn its_texture_and_material_are_among_its_choices() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let (component, ..) = world.component_lookup("Trail").unwrap();
    let choices = world.component_choices(component).unwrap();
    for path in [TEXTURE_CHOICE, MATERIAL_CHOICE] {
        let found = choices.iter().find(|choice| choice.path == path).unwrap();
        assert!(found.variants.is_empty(), "{path}");
    }

    let entity = world.bevy_world_mut().spawn(Trail::default()).id();
    let bits = entity.to_bits();
    let read = |world: &AbyssWorld, path: &str| {
        let read = world.read_choices(bits, component).unwrap();
        read.iter().find(|(at, _)| at == path).map(|(_, json)| json.clone())
    };
    assert_eq!(read(&world, TEXTURE_CHOICE).as_deref(), Some("null"), "the soft streak");
    assert_eq!(read(&world, MATERIAL_CHOICE).as_deref(), Some("null"));

    world.write_choice(bits, component, TEXTURE_CHOICE, r#"{"shape":"Circle"}"#).unwrap();
    assert_eq!(read(&world, TEXTURE_CHOICE).as_deref(), Some(r#"{"shape":"Circle"}"#));
    assert_ne!(world.bevy_world().get::<Trail>(entity).unwrap().texture, SOFT_STREAK);
    let other = world.bevy_world_mut().spawn(Trail::default()).id();
    assert!(!same_texture(world.bevy_world(), entity, other));
    assert!(same_material(world.bevy_world(), entity, other));

    world.write_choice(bits, component, TEXTURE_CHOICE, "null").unwrap();
    assert_eq!(world.bevy_world().get::<Trail>(entity).unwrap().texture, SOFT_STREAK);
    assert!(same_texture(world.bevy_world(), entity, other));
    assert!(world.write_choice(bits, component, MATERIAL_CHOICE, "7").is_err());
    assert!(world.write_choice(bits, component, MATERIAL_CHOICE, "{}").is_err(), "names no file");
    world.write_choice(bits, component, MATERIAL_CHOICE, "null").unwrap();
}

/// The Scene panel marks a Trail where its entity is, drawn flat or not as it says.
#[test]
fn the_scene_panel_marks_a_trail() {
    let mut world = world();
    let entity = world
        .bevy_world_mut()
        .spawn((
            Trail { flat: true, ..Trail::default() },
            Transform::from_xyz(1.0, 2.0, 0.0),
            GlobalTransform::from_xyz(1.0, 2.0, 0.0),
        ))
        .id();
    let markers = crate::gizmo::scene_markers(world.bevy_world_mut());
    let marked = markers.iter().find(|marker| marker.entity == entity.to_bits()).unwrap();
    assert_eq!(
        (marked.kind, marked.flat, marked.position),
        (crate::gizmo::MARKER_TRAIL, 1, [1.0, 2.0, 0.0])
    );
}
