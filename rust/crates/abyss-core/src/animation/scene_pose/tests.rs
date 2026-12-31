//! The Animation window's pose on a scene's objects: drawn as the clip says at the playhead, while
//! what the editor's frame reads is the scene as it is; moved as asked again, let go of, and none
//! while the game plays; and a value of a material's shown on its object alone.

use bevy_app::Update;
use bevy_asset::Assets;
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::name::Name;
use bevy_ecs::prelude::{Query, ResMut, Resource, With};
use bevy_math::{Quat, Vec3};
use bevy_pbr::MeshMaterial3d;
use bevy_transform::components::{GlobalTransform, Transform};

use crate::animation::Animator;
use crate::animation::rotation::from_degrees;
use crate::surface::SurfaceMaterial;
use crate::world::{AbyssWorld, WorldSetup};

/// What the editor's frame, in `Update`, read of the lid's place: its last.
#[derive(Resource, Default)]
struct Read(Option<Transform>);

/// The lid, as what reads it in the editor's frame finds it.
#[derive(bevy_ecs::component::Component)]
struct Lid;

/// A world reading `anims/open.anim`, a box, its animator, and a lid under it turned 30 about X,
/// read each frame in `Update` as the editor's frame would.
fn project(test: &str) -> (AbyssWorld, Entity, Entity, u64) {
    let root = std::env::temp_dir().join(format!("abyss-scene-pose-{test}-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("anims")).unwrap();
    let open = serde_json::json!({
        "abyssClip": 1,
        "curves": [
            { "path": "Lid", "field": "Transform.translation.y", "keys": [{ "time": 0, "value": 0 }, { "time": 1, "value": 2 }] },
            { "path": "Lid", "field": "Transform.rotation.y", "keys": [{ "time": 0, "value": 0 }, { "time": 1, "value": 90 }] },
        ],
    });
    std::fs::write(root.join("anims/open.anim"), open.to_string()).unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
    // Open in the editor, as a world on its own plays its game.
    world.set_game_mode(crate::game::GameMode::Editing).unwrap();
    let clip = world.load_clip("anims/open.anim").unwrap();

    let bevy = world.bevy_world_mut();
    bevy.init_resource::<Read>();
    bevy.resource_mut::<bevy_ecs::schedule::Schedules>().add_systems(
        Update,
        |lids: Query<&Transform, With<Lid>>, mut read: ResMut<Read>| {
            read.0 = lids.iter().next().copied();
        },
    );
    let animator = bevy.spawn((Name::new("Box"), Transform::default(), Animator::default())).id();
    let lid = bevy
        .spawn((
            Name::new("Lid"),
            Lid,
            Transform::from_rotation(from_degrees([30.0, 0.0, 0.0])),
            ChildOf(animator),
        ))
        .id();
    (world, animator, lid, clip)
}

fn frame(world: &mut AbyssWorld) {
    world.update_bevy().unwrap();
    world.tick();
}

/// Where the lid is drawn: its place in the world, as the last frame worked it out.
fn drawn(world: &AbyssWorld, lid: Entity) -> (Vec3, Quat) {
    let placed = world.bevy_world().get::<GlobalTransform>(lid).unwrap().compute_transform();
    (placed.translation, placed.rotation)
}

fn read(world: &AbyssWorld) -> Transform {
    world.bevy_world().resource::<Read>().0.unwrap()
}

fn near(a: Quat, b: Quat) -> bool {
    let chord = if a.dot(b) < 0.0 { a + b } else { a - b };
    chord.length() < 1e-4
}

/// Posed half way, the lid is drawn risen 1 and turned 45 about Y over its 30 about X; what the
/// editor's frame reads of it is where the scene has it, frame after frame; asked again later, it is
/// drawn further on; let go of, it is drawn where it is.
#[test]
fn a_pose_is_drawn_while_the_editor_reads_the_scene() {
    let (mut world, animator, lid, clip) = project("drawn");
    let rest = Transform::from_rotation(from_degrees([30.0, 0.0, 0.0]));
    assert!(world.pose_scene(animator.to_bits(), clip, 0.5).unwrap(), "it shows something");
    for _ in 0..3 {
        frame(&mut world);
        let (place, turn) = drawn(&world, lid);
        assert!((place.y - 1.0).abs() < 1e-4, "{place:?}");
        assert!(near(turn, from_degrees([30.0, 45.0, 0.0])), "{:?}", turn);
        assert_eq!(read(&world), rest, "what the editor reads is the scene's");
    }

    world.pose_scene(animator.to_bits(), clip, 1.0).unwrap();
    frame(&mut world);
    assert!((drawn(&world, lid).0.y - 2.0).abs() < 1e-4, "further on");
    assert!(near(drawn(&world, lid).1, from_degrees([30.0, 90.0, 0.0])));

    world.end_scene_pose(animator.to_bits()).unwrap();
    frame(&mut world);
    frame(&mut world);
    let (place, turn) = drawn(&world, lid);
    assert!(place == Vec3::ZERO && near(turn, rest.rotation), "drawn where it is: {place:?}");
    assert_eq!(*world.bevy_world().get::<Transform>(lid).unwrap(), rest, "and is, to the bit");
}

/// While the game plays, nothing is posed: the lid is drawn where the scene has it.
#[test]
fn nothing_is_posed_while_the_game_plays() {
    let (mut world, animator, lid, clip) = project("playing");
    world.set_game_mode(crate::game::GameMode::Playing).unwrap();
    world.pose_scene(animator.to_bits(), clip, 0.5).unwrap();
    frame(&mut world);
    frame(&mut world);
    assert_eq!(drawn(&world, lid).0, Vec3::ZERO);
    assert!(world.pose_scene(animator.to_bits(), clip, -1.0).is_err(), "no time");
    assert!(world.pose_scene(u64::MAX, clip, 0.0).is_err(), "no animator");
}

/// What the editor's frame, in `Update`, found the lid drawn with: its material's asset.
#[derive(Resource, Default)]
struct ReadMaterial(Option<bevy_asset::AssetId<SurfaceMaterial>>);

/// A clip keying a value of the lid's material is shown on the lid alone: drawn with a copy holding
/// the clip's value, the same frame after frame, while the editor's frame finds it drawn with the
/// scene's material, which is as it was, as is everything else drawn with it. Let go of, the lid is
/// drawn with the scene's again.
#[test]
fn a_materials_value_is_posed_on_its_object_alone() {
    let root =
        std::env::temp_dir().join(format!("abyss-scene-pose-material-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("anims")).unwrap();
    let shine = serde_json::json!({
        "abyssClip": 1,
        "curves": [
            { "path": "Lid", "field": "Material.metallic", "keys": [{ "time": 0, "value": 0 }, { "time": 1, "value": 1 }] },
        ],
    });
    std::fs::write(root.join("anims/shine.anim"), shine.to_string()).unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
    world.set_game_mode(crate::game::GameMode::Editing).unwrap();
    let clip = world.load_clip("anims/shine.anim").unwrap();
    let shared = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();
    let scene = world.assets().material(shared).unwrap();

    let bevy = world.bevy_world_mut();
    bevy.init_resource::<ReadMaterial>();
    bevy.resource_mut::<bevy_ecs::schedule::Schedules>().add_systems(
        Update,
        |lids: Query<&MeshMaterial3d<SurfaceMaterial>, With<Lid>>,
         mut read: ResMut<ReadMaterial>| {
            read.0 = lids.iter().next().map(|drawn| drawn.0.id());
        },
    );
    let animator = bevy.spawn((Name::new("Box"), Transform::default(), Animator::default())).id();
    let lid =
        bevy.spawn((Name::new("Lid"), Lid, MeshMaterial3d(scene.clone()), ChildOf(animator))).id();
    let base = bevy.spawn((Name::new("Base"), MeshMaterial3d(scene.clone()))).id();
    let drawn_with = |world: &AbyssWorld, entity: Entity| {
        world.bevy_world().get::<MeshMaterial3d<SurfaceMaterial>>(entity).unwrap().0.id()
    };
    let metallic = |world: &AbyssWorld, material| {
        world
            .bevy_world()
            .resource::<Assets<SurfaceMaterial>>()
            .get(material)
            .unwrap()
            .base
            .metallic
    };

    world.pose_scene(animator.to_bits(), clip, 0.5).unwrap();
    frame(&mut world);
    let copy = drawn_with(&world, lid);
    assert_ne!(copy, scene.id(), "drawn with a copy");
    for _ in 0..3 {
        frame(&mut world);
        assert_eq!(drawn_with(&world, lid), copy, "the same copy");
        assert!((metallic(&world, copy) - 0.5).abs() < 1e-4, "{}", metallic(&world, copy));
        assert_eq!(world.bevy_world().resource::<ReadMaterial>().0, Some(scene.id()));
        assert_eq!(metallic(&world, scene.id()), 0.0, "the scene's as it was");
        assert_eq!(drawn_with(&world, base), scene.id());
    }

    world.end_scene_pose(animator.to_bits()).unwrap();
    frame(&mut world);
    frame(&mut world);
    assert_eq!(drawn_with(&world, lid), scene.id(), "drawn with the scene's again");
}
