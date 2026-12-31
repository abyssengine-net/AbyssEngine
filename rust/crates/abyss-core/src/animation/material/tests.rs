//! A clip's curves keying a value of the material an object is drawn with: what a field names, the
//! object's own copy and the id game code is given for it, what a value goes back to and what wins
//! over it, Bevy's own surface, and Stop.

use core::time::Duration;

use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::name::Name;
use bevy_pbr::MeshMaterial3d;
use serde_json::{Value, json};

use super::split;
use crate::animation::Animator;
use crate::model::animation::LengthUnit;
use crate::shading::ShaderMaterial;
use crate::surface::SurfaceMaterial;
use crate::tween::{Ease, TweenTiming};
use crate::world::{AbyssWorld, WorldSetup};

/// A frame of the clocks: a tenth of a second.
const FRAME: Duration = Duration::from_millis(100);

/// A shader of a mesh's taking a color, a speed that starts at 2, and a count.
const GLOW: &str = "import bevy_pbr::render::forward_io::VertexOutput;

struct Params {
    @color color: vec4<f32>,
    @default(2) speed: f32,
    count: i32,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    return params.color;
}
";

/// A world reading `anims/glow.anim`, `clip`, and the shader `glow.wgsl` from a folder of its own,
/// its clocks moving a tenth of a second a frame.
fn project(name: &str, clip: &Value) -> AbyssWorld {
    let root =
        std::env::temp_dir().join(format!("abyss-clip-materials-{name}-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets").join("anims")).unwrap();
    std::fs::create_dir_all(root.join("shaders")).unwrap();
    std::fs::write(root.join("shaders").join("glow.wgsl"), GLOW).unwrap();
    std::fs::write(root.join("assets").join("anims").join("glow.anim"), clip.to_string()).unwrap();
    let assets = root.join("assets");
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(FRAME));
    world
}

/// Doors: `Doors`, its animator, with `Door` and `Sign` under it, and `Other` beside it, each drawn
/// with `material`, a game's shader's.
fn doors(world: &mut AbyssWorld, material: u64) -> (Entity, Entity, Entity, Entity) {
    let handle = world.assets().shaded_handle(material).unwrap();
    let bevy = world.bevy_world_mut();
    let doors = bevy.spawn((Name::new("Doors"), Animator::default())).id();
    let mut drawn = |name: &str, parent: Option<Entity>| {
        let mut made = bevy.spawn((Name::new(name.to_owned()), MeshMaterial3d(handle.clone())));
        if let Some(parent) = parent {
            made.insert(ChildOf(parent));
        }
        made.id()
    };
    let door = drawn("Door", Some(doors));
    let sign = drawn("Sign", Some(doors));
    let other = drawn("Other", None);
    (doors, door, sign, other)
}

fn frame(world: &mut AbyssWorld) {
    world.update_bevy().unwrap();
    world.tick();
}

fn floats(world: &AbyssWorld, material: u64, name: &str) -> Vec<f32> {
    world.get_value(material, name).unwrap().into_iter().map(f32::from_bits).collect()
}

fn bits(numbers: &[f32]) -> Vec<u32> {
    numbers.iter().map(|number| number.to_bits()).collect()
}

/// A field names a value of a material by its name after `Material`, and a part of a value of
/// several numbers by a color's or a vector's letters; anything else names none.
#[test]
fn a_field_names_a_value_of_a_material_and_its_part() {
    assert_eq!(split("Material.speed"), Some(("speed", None)));
    assert_eq!(split("Material.color.g"), Some(("color", Some(1))));
    assert_eq!(split("Material.color.a"), Some(("color", Some(3))));
    assert_eq!(split("Material.tiling.y"), Some(("tiling", Some(1))));
    assert_eq!(split("Material.offset.w"), Some(("offset", Some(3))));
    assert_eq!(split("Material.color.q"), None, "no such part");
    assert_eq!(split("Material.color.r.g"), None);
    assert_eq!(split("Material."), None);
    assert_eq!(split("Material"), None);
    assert_eq!(split("Materials.speed"), None);
    assert_eq!(split("Sprite.color.r"), None);
}

/// A clip keying a value of the material an object is drawn with gives the object a copy of its
/// own, which game code is given as what it is drawn with, and writes into that: the material the
/// others share is left as it was. A curve naming a value the material has none of copies nothing.
/// What a curve would start from is the material's value.
#[test]
fn a_clip_keys_a_value_of_its_objects_own_copy() {
    let clip = json!({
        "abyssClip": 1,
        "curves": [
            { "path": "Door", "field": "Material.speed", "keys": [{ "time": 0, "value": 5 }, { "time": 10, "value": 6 }] },
            { "path": "Door", "field": "Material.color.g", "keys": [{ "time": 0, "value": 0.25 }] },
            { "path": "Sign", "field": "Material.nothing", "keys": [{ "time": 0, "value": 1 }] },
        ],
    });
    let mut world = project("own", &clip);
    let glow = world.load_shader("glow.wgsl").unwrap();
    let shared = world.create_shader_material(glow).unwrap();
    let (doors, door, sign, other) = doors(&mut world, shared);

    let start = |world: &AbyssWorld, field: &str| world.curve_value(door.to_bits(), field).unwrap();
    assert_eq!(start(&world, "Material.speed"), Some((2.0, LengthUnit::Px)));
    assert_eq!(start(&world, "Material.color.a"), Some((1.0, LengthUnit::Px)), "white");
    assert_eq!(start(&world, "Material.nothing"), None);
    assert_eq!(start(&world, "Material.color"), None, "four numbers, and no part said");

    let clip = world.load_clip("anims/glow.anim").unwrap();
    world.play_clip(doors.to_bits(), clip, 0.0, None).unwrap();
    frame(&mut world);
    frame(&mut world);

    let own = world.material_of(door).expect("the door's own, with an id");
    assert_ne!(own, shared);
    let speed = floats(&world, own, "speed")[0];
    assert!((5.0..6.0).contains(&speed), "{speed}");
    assert_eq!(
        floats(&world, own, "color")[1],
        crate::material_values::srgb_to_linear(0.25),
        "keyed in sRGB"
    );
    assert_eq!(floats(&world, shared, "speed"), [2.0], "the shared material as it was");
    assert_eq!(floats(&world, shared, "color")[1], 1.0);
    assert_eq!(world.material_of(other), Some(shared), "and what else is drawn with it");
    assert_eq!(world.material_of(sign), Some(shared), "a value it has none of copies nothing");

    // Kept as the clip plays on, and let go of by the world: it goes with the door.
    frame(&mut world);
    assert_eq!(world.material_of(door), Some(own));
    assert!(floats(&world, own, "speed")[0] > speed);
    world.bevy_world_mut().despawn(door);
    frame(&mut world);
    frame(&mut world);
    assert!(world.get_value(own, "speed").is_err(), "gone with the door");
}

/// A value no clip writes any more goes back to what was under it: what the copy held as the clip
/// first wrote it, or what game code wrote since; what game code writes after the clip stopped
/// stays. A tween of the copy wins while it runs.
#[test]
fn a_keyed_value_goes_back_as_no_clip_writes_it() {
    let clip = json!({
        "abyssClip": 1,
        "loop": true,
        "curves": [ { "path": "Door", "field": "Material.speed", "keys": [{ "time": 0, "value": 5 }, { "time": 10, "value": 6 }] } ],
    });
    let mut world = project("back", &clip);
    let glow = world.load_shader("glow.wgsl").unwrap();
    let shared = world.create_shader_material(glow).unwrap();
    let (doors, door, ..) = doors(&mut world, shared);
    let clip = world.load_clip("anims/glow.anim").unwrap();
    let speed = |world: &AbyssWorld, material: u64| floats(world, material, "speed")[0];

    world.play_clip(doors.to_bits(), clip, 0.0, None).unwrap();
    frame(&mut world);
    let own = world.material_of(door).unwrap();
    assert!(speed(&world, own) >= 5.0);
    world.stop_clips(doors.to_bits()).unwrap();
    frame(&mut world);
    assert_eq!(speed(&world, own), 2.0, "what it held as the clip first wrote it");
    assert_eq!(world.material_of(door), Some(own), "the door keeps its copy");

    // Written by game code while the clip plays: what it goes back to.
    world.play_clip(doors.to_bits(), clip, 0.0, None).unwrap();
    frame(&mut world);
    world.set_value(own, "speed", &bits(&[7.0])).unwrap();
    frame(&mut world);
    assert!(speed(&world, own) < 6.0, "the clip's again");
    world.stop_clips(doors.to_bits()).unwrap();
    frame(&mut world);
    assert_eq!(speed(&world, own), 7.0);
    world.set_value(own, "speed", &bits(&[3.0])).unwrap();
    frame(&mut world);
    assert_eq!(speed(&world, own), 3.0, "written after the clip stopped, it stays");

    // A tween of the copy writes after the clips.
    world.play_clip(doors.to_bits(), clip, 0.0, None).unwrap();
    frame(&mut world);
    let slow = TweenTiming {
        seconds: 10.0,
        delay: 0.0,
        ease: Ease::Linear,
        loops: 1,
        ping_pong: false,
        unscaled: false,
    };
    world.start_material_tween(own, "speed", &[9.0], Some(&[8.0]), slow).unwrap();
    frame(&mut world);
    frame(&mut world);
    assert!(speed(&world, own) > 8.0, "the tween's: {}", speed(&world, own));
}

/// Bevy's own surface's values are keyed by the names game code gives them, a color in sRGB: a mesh
/// drawn with it is given a copy, and the material shared is left as it was.
#[test]
fn a_clip_keys_bevys_own_surfaces_values() {
    let clip = json!({
        "abyssClip": 1,
        "curves": [
            { "path": "Lamp", "field": "Material.metallic", "keys": [{ "time": 0, "value": 0.75 }] },
            { "path": "Lamp", "field": "Material.emissive.r", "keys": [{ "time": 0, "value": 2.5 }] },
            { "path": "Lamp", "field": "Material.tiling.y", "keys": [{ "time": 0, "value": 3 }] },
        ],
    });
    let mut world = project("standard", &clip);
    let shared = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();
    let handle = world.assets().material(shared).unwrap();
    let bevy = world.bevy_world_mut();
    let lamps = bevy.spawn((Name::new("Lamps"), Animator::default())).id();
    let lamp = bevy.spawn((Name::new("Lamp"), MeshMaterial3d(handle), ChildOf(lamps))).id();
    let clip = world.load_clip("anims/glow.anim").unwrap();
    world.play_clip(lamps.to_bits(), clip, 0.0, None).unwrap();
    frame(&mut world);

    let own = world.material_of(lamp).unwrap();
    assert_ne!(own, shared);
    assert_eq!(floats(&world, own, "metallic"), [0.75]);
    let linear = crate::material_values::srgb_to_linear(2.5);
    assert_eq!(floats(&world, own, "emissive")[0], linear, "keyed in sRGB, held linear");
    assert_eq!(floats(&world, own, "tiling"), [1.0, 3.0]);
    assert_eq!(floats(&world, shared, "metallic"), [0.0]);
    let drawn = world.bevy_world().get::<MeshMaterial3d<SurfaceMaterial>>(lamp).unwrap();
    assert_eq!(world.assets().material_id(&drawn.0), Some(own));
}

/// Stop puts back what a clip did as the game played: the object is drawn with the material the
/// scene gave it, which is as it was.
#[test]
fn stop_puts_back_the_material_a_clip_copied() {
    let clip = json!({
        "abyssClip": 1,
        "curves": [ { "path": "Door", "field": "Material.speed", "keys": [{ "time": 0, "value": 5 }] } ],
    });
    let mut world = project("stop", &clip);
    let glow = world.load_shader("glow.wgsl").unwrap();
    let shared = world.create_shader_material(glow).unwrap();
    let (doors, door, ..) = doors(&mut world, shared);
    let clip = world.load_clip("anims/glow.anim").unwrap();

    let mut play = world.snapshot_for_play(&[]).unwrap();
    world.play_clip(doors.to_bits(), clip, 0.0, None).unwrap();
    frame(&mut world);
    assert_ne!(world.material_of(door), Some(shared));
    world.restore(&mut play).unwrap();
    frame(&mut world);
    assert_eq!(world.material_of(door), Some(shared));
    assert_eq!(floats(&world, shared, "speed"), [2.0]);
    let drawn = world.bevy_world().get::<MeshMaterial3d<ShaderMaterial>>(door).unwrap();
    assert_eq!(world.assets().shaded_id(&drawn.0), Some(shared));
}
