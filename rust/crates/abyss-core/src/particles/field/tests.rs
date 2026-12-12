use std::time::Duration;

use bevy_asset::RenderAssetUsages;
use bevy_math::{Affine3A, Quat, Vec3};
use bevy_render::render_resource::{Extent3d, TextureDimension};
use bevy_transform::components::{GlobalTransform, Transform};

use super::*;
use crate::gizmo::{MARKER_FORCE_FIELD, SHAPE_CYLINDER, scene_markers};
use crate::import::{ImportSettings, ImportShape};
use crate::particles::simulate::ParticleRuns;
use crate::particles::{ParticleBurst, ParticleEmitter, ParticleShape, ParticleSpace};
use crate::world::{AbyssWorld, WorldSetup};

/// `field` where `placed` puts it, on `layer`, as particles feel it.
fn at(field: ParticleForceField, placed: Affine3A, layer: u8) -> FieldAt {
    let (_, turn, middle) = placed.to_scale_rotation_translation();
    FieldAt {
        field,
        field_from_world: placed.inverse(),
        world_from_field: placed,
        turn,
        middle,
        layer: 1 << layer,
        vectors: None,
    }
}

/// A 3D texture `size` texels a side, four bytes each, each texel the color `color` gives the
/// texel at `[x, y, z]`.
fn volume(size: [u32; 3], color: impl Fn([u32; 3]) -> [u8; 4]) -> Image {
    let mut data = Vec::new();
    for z in 0..size[2] {
        for y in 0..size[1] {
            for x in 0..size[0] {
                data.extend_from_slice(&color([x, y, z]));
            }
        }
    }
    let extent = Extent3d { width: size[0], height: size[1], depth_or_array_layers: size[2] };
    Image::new(
        extent,
        TextureDimension::D3,
        data,
        TextureFormat::Rgba8Unorm,
        RenderAssetUsages::default(),
    )
}

/// The color that keeps `way`, each part from -1 to 1, as a Vector Field reads one.
fn color_of(way: Vec3) -> [u8; 4] {
    let byte = |part: f32| ((part.clamp(-1.0, 1.0) + 1.0) * 127.5).round() as u8;
    [byte(way.x), byte(way.y), byte(way.z), 255]
}

/// `field` with the ways `ways` gives each texel of a 3D texture `size` texels a side.
fn with_ways(
    field: ParticleForceField,
    size: [u32; 3],
    ways: impl Fn([u32; 3]) -> Vec3,
) -> FieldAt {
    let grid = VectorGrid::of(&volume(size, |texel| color_of(ways(texel)))).expect("a 3D texture");
    FieldAt { vectors: Some(Arc::new(grid)), ..at(field, Affine3A::IDENTITY, 0) }
}

/// A field that does nothing but its Vector Field, at `speed` and `attraction`.
fn flowing(shape: ForceFieldShape, speed: f32, attraction: f32) -> ParticleForceField {
    ParticleForceField {
        shape,
        end_range: 2.0,
        length: 4.0,
        vector_field_speed: ParticleNumber::Constant(speed),
        vector_field_attraction: ParticleNumber::Constant(attraction),
        ..ParticleForceField::default()
    }
}

/// A Vector Field's ways are its 3D texture's colors, 0 to 255 a way from -1 to 1, blended between
/// texels as a linear sampler blends them and held at the edge past them; one channel's along X
/// alone. A flat image, or one of a format it cannot read, holds none.
#[test]
fn a_vector_fields_ways_are_read_from_its_3d_texture() {
    let split =
        volume([2, 1, 1], |[x, _, _]| if x == 0 { [255, 128, 0, 255] } else { [0, 128, 255, 255] });
    let grid = VectorGrid::of(&split).unwrap();
    let left = grid.at(Vec3::new(0.0, 0.5, 0.5));
    assert!((left - Vec3::new(1.0, 0.0, -1.0)).length() < 0.01, "the first texel's, held: {left}");
    let between = grid.at(Vec3::new(0.5, 0.5, 0.5));
    assert!(between.length() < 0.01, "halfway, both blended: {between}");
    let right = grid.at(Vec3::new(1.5, 0.5, 0.5));
    assert!(
        (right - Vec3::new(-1.0, 0.0, 1.0)).length() < 0.01,
        "past the edge, the last held: {right}"
    );

    let mut single = split.clone();
    single.texture_descriptor.format = TextureFormat::R8Unorm;
    single.data = Some(vec![255, 0]);
    let along = VectorGrid::of(&single).unwrap().at(Vec3::ZERO);
    assert!((along - Vec3::X).length() < 0.01, "one channel, along X: {along}");

    let flat = Image::new(
        Extent3d { width: 2, height: 1, depth_or_array_layers: 1 },
        TextureDimension::D2,
        vec![0; 8],
        TextureFormat::Rgba8Unorm,
        RenderAssetUsages::default(),
    );
    assert_eq!(VectorGrid::of(&flat), None, "a flat image");
    let mut floats = split;
    floats.texture_descriptor.format = TextureFormat::Rgba16Float;
    assert_eq!(VectorGrid::of(&floats), None, "a format it does not read");
}

/// Speed pushes a particle along the way where it is; Attraction brings its velocity to that way
/// at Speed, so at full Attraction it flows along the field. The texture is stretched over the box
/// round its reach, its first row at the bottom, and turned with the field; a particle drawn flat
/// is moved in its XY plane.
#[test]
fn a_vector_field_pushes_and_steers_along_its_ways() {
    // Pushed: two units a second, along +X, in a second from still.
    let along_x = |_| Vec3::X;
    let pushed_by = |field: FieldAt, place: Vec3, velocity: Vec3, seconds: f32, flat: bool| {
        pushed(&[field], u32::MAX, 1.0, place, velocity, 1.0, 0.5, 0.5, flat, seconds)
    };
    let felt = pushed_by(
        with_ways(flowing(ForceFieldShape::Box, 2.0, 0.0), [2, 2, 2], along_x),
        Vec3::ZERO,
        Vec3::ZERO,
        1.0,
        false,
    );
    assert!((felt - Vec3::new(2.0, 0.0, 0.0)).length() < 0.05, "{felt}");

    // Steered: going the other way, brought round to the field's way at its speed.
    let steered = pushed_by(
        with_ways(flowing(ForceFieldShape::Box, 2.0, 1.0), [2, 2, 2], along_x),
        Vec3::ZERO,
        Vec3::new(0.0, -5.0, 0.0),
        1.0,
        false,
    );
    assert!((steered - Vec3::new(2.0, 0.0, 0.0)).length() < 0.05, "{steered}");
    let half = pushed_by(
        with_ways(flowing(ForceFieldShape::Box, 0.0, 1.0), [2, 2, 2], along_x),
        Vec3::ZERO,
        Vec3::new(4.0, 0.0, 0.0),
        0.05,
        false,
    );
    assert!(
        (half - Vec3::new(2.0, 0.0, 0.0)).length() < 0.05,
        "half a tenth's way to none: {half}"
    );

    // Where it is: +X in the texture's left half, +Y in its right.
    let halves = |[x, _, _]: [u32; 3]| if x < 2 { Vec3::X } else { Vec3::Y };
    let left = pushed_by(
        with_ways(flowing(ForceFieldShape::Box, 1.0, 0.0), [4, 1, 1], halves),
        Vec3::new(-1.5, 0.0, 0.0),
        Vec3::ZERO,
        1.0,
        false,
    );
    let right = pushed_by(
        with_ways(flowing(ForceFieldShape::Box, 1.0, 0.0), [4, 1, 1], halves),
        Vec3::new(1.5, 0.0, 0.0),
        Vec3::ZERO,
        1.0,
        false,
    );
    assert!(left.x > 0.9 && left.y.abs() < 0.05, "{left}");
    assert!(right.y > 0.9 && right.x.abs() < 0.05, "{right}");

    // Its first row at the bottom of a cylinder's length, and of a hemisphere's half.
    let rows = |[_, y, _]: [u32; 3]| if y == 0 { Vec3::X } else { Vec3::Z };
    let low = pushed_by(
        with_ways(flowing(ForceFieldShape::Cylinder, 1.0, 0.0), [1, 4, 1], rows),
        Vec3::new(0.0, -1.8, 0.0),
        Vec3::ZERO,
        1.0,
        false,
    );
    assert!(low.x > 0.9, "the bottom row, near the cylinder's bottom: {low}");
    let base = pushed_by(
        with_ways(flowing(ForceFieldShape::Hemisphere, 1.0, 0.0), [1, 4, 1], rows),
        Vec3::new(0.0, 0.1, 0.0),
        Vec3::ZERO,
        1.0,
        false,
    );
    assert!(base.x > 0.9, "the bottom row, at the hemisphere's flat side: {base}");

    // Turned with the field: its +X is the world's -Z.
    let turned = Affine3A::from_rotation_y(core::f32::consts::FRAC_PI_2);
    let grid = VectorGrid::of(&volume([2, 2, 2], |_| color_of(Vec3::X))).unwrap();
    let field = FieldAt {
        vectors: Some(Arc::new(grid)),
        ..at(flowing(ForceFieldShape::Sphere, 1.0, 0.0), turned, 0)
    };
    let world_way = pushed_by(field, Vec3::ZERO, Vec3::ZERO, 1.0, false);
    assert!((world_way - Vec3::new(0.0, 0.0, -1.0)).length() < 0.05, "{world_way}");

    // Flat: none of its push along Z.
    let deep = |_| Vec3::new(0.0, 1.0, 1.0);
    let flat = pushed_by(
        with_ways(flowing(ForceFieldShape::Box, 1.0, 0.0), [2, 2, 2], deep),
        Vec3::ZERO,
        Vec3::ZERO,
        1.0,
        true,
    );
    assert!(flat.y > 0.9 && flat.z == 0.0, "{flat}");

    // Outside its reach, nothing.
    let outside = pushed_by(
        with_ways(flowing(ForceFieldShape::Sphere, 1.0, 1.0), [2, 2, 2], along_x),
        Vec3::new(3.0, 0.0, 0.0),
        Vec3::ZERO,
        1.0,
        false,
    );
    assert_eq!(outside, Vec3::ZERO);
}

/// An emitter with External Forces has its particles carried by a field's Vector Field, read from
/// the texture the field names in the world; the texture changed, they are carried its new way.
#[test]
fn an_emitter_is_carried_along_a_vector_field_and_its_texture_changing() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    world
        .bevy_world_mut()
        .insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(Duration::from_millis(100)));
    let texture = world
        .bevy_world_mut()
        .resource_mut::<Assets<Image>>()
        .add(volume([2, 2, 2], |_| color_of(Vec3::X)));
    let emitter = ParticleEmitter {
        start_speed: ParticleNumber::Constant(0.0),
        rate_over_time: ParticleNumber::Constant(0.0),
        bursts: vec![ParticleBurst::Once { time: 0.0, count: 1 }],
        shape: ParticleShape::Edge { length: 0.0 },
        external_forces: Some(ParticleExternalForces::default()),
        ..ParticleEmitter::default()
    };
    let feels = world
        .bevy_world_mut()
        .spawn((emitter, Transform::default(), GlobalTransform::default()))
        .id();
    let field = ParticleForceField {
        vector_field: Some(texture.clone()),
        ..flowing(ForceFieldShape::Sphere, 3.0, 1.0)
    };
    world.bevy_world_mut().spawn((field, Transform::default(), GlobalTransform::default()));
    let frames = |world: &mut AbyssWorld| {
        for _ in 0..5 {
            world.update_bevy().unwrap();
            world.tick();
        }
    };
    let velocity = |world: &AbyssWorld| {
        world.bevy_world().resource::<ParticleRuns>().get(feels).unwrap().particles[0].velocity
    };

    frames(&mut world);
    assert!(velocity(&world).x > 2.0, "carried along +X: {}", velocity(&world));

    let changed = volume([2, 2, 2], |_| color_of(Vec3::NEG_X));
    *world.bevy_world_mut().resource_mut::<Assets<Image>>().get_mut(&texture).unwrap() = changed;
    frames(&mut world);
    assert!(velocity(&world).x < -2.0, "carried its new way: {}", velocity(&world));
}

/// A Particle Force Field's Vector Field is a choice its component keeps, written by its file and
/// read back as that file's 3D texture on another field; none takes it away, and one of the
/// engine's shapes, which are flat, is refused.
#[test]
fn a_vector_field_is_kept_by_its_file() {
    const FLOW: &str = "flows/swirl.png";
    let root = std::env::temp_dir().join("abyss-vector-field-kept");
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets/flows")).unwrap();
    image::RgbaImage::from_fn(8, 8, |x, y| image::Rgba([255, (x * 30) as u8, (y * 30) as u8, 255]))
        .save(root.join("assets").join(FLOW))
        .unwrap();
    let assets = root.join("assets");
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    let settings = ImportSettings {
        shape: ImportShape::Volume as u32,
        columns: 2,
        rows: 2,
        ..Default::default()
    };
    let artifact = root.join("cache/swirl.ktx2");
    crate::texture::import(&assets.join(FLOW), &settings, &artifact).unwrap();
    world.use_imported(FLOW, &artifact, settings).unwrap();

    let component = world.component_by_name("ParticleForceField").unwrap();
    assert!(
        world
            .component_choices(component)
            .unwrap()
            .iter()
            .any(|choice| choice.path == VECTOR_FIELD_CHOICE)
    );
    let entity = world.bevy_world_mut().spawn(ParticleForceField::default()).id();
    let named = format!(r#"{{"image":"{FLOW}"}}"#);
    world.write_choice(entity.to_bits(), component, VECTOR_FIELD_CHOICE, &named).unwrap();
    let held = |world: &AbyssWorld, entity| {
        world.bevy_world().get::<ParticleForceField>(entity).unwrap().vector_field.clone()
    };
    let texture = held(&world, entity).expect("given its texture");
    let images = world.bevy_world().resource::<Assets<Image>>();
    assert!(crate::texture::is_volume(images.get(&texture).unwrap()), "read as a 3D texture");

    let choices = world.read_choices(entity.to_bits(), component).unwrap();
    let (_, json) = choices.iter().find(|(path, _)| path == VECTOR_FIELD_CHOICE).unwrap();
    let written: serde_json::Value = serde_json::from_str(json).unwrap();
    assert_eq!(written["image"], FLOW);

    let other = world.bevy_world_mut().spawn(ParticleForceField::default()).id();
    world.write_choice(other.to_bits(), component, VECTOR_FIELD_CHOICE, json).unwrap();
    assert_eq!(held(&world, other), Some(texture));
    world.write_choice(other.to_bits(), component, VECTOR_FIELD_CHOICE, "null").unwrap();
    assert_eq!(held(&world, other), None);
    match world.write_choice(
        other.to_bits(),
        component,
        VECTOR_FIELD_CHOICE,
        r#"{"shape":"Circle"}"#,
    ) {
        Err(AbyssError::InvalidChoice(why)) => assert!(why.contains("3D texture"), "{why}"),
        other => panic!("refused, not {other:?}"),
    }
}

/// The velocity a still particle at `place` has after a second of `field`, at the world's middle,
/// on Default.
fn after_a_second(field: ParticleForceField, place: Vec3) -> Vec3 {
    let fields = [at(field, Affine3A::IDENTITY, 0)];
    pushed(&fields, u32::MAX, 1.0, place, Vec3::ZERO, 1.0, 0.5, 0.5, false, 1.0)
}

/// A field that does nothing but pull, `gravity` hard.
fn pulling(shape: ForceFieldShape, gravity: f32) -> ParticleForceField {
    ParticleForceField {
        shape,
        gravity: ParticleNumber::Constant(gravity),
        ..ParticleForceField::default()
    }
}

/// Each shape pulls what is within it, between its Start Range and its End Range, toward its
/// middle - a cylinder toward its axis, as long as its Length - and nothing out of its reach: a
/// hemisphere nothing below its middle, a box what is at its corners as well.
#[test]
fn each_shape_pulls_what_is_within_its_reach() {
    let sphere = pulling(ForceFieldShape::Sphere, 2.0);
    assert!(
        after_a_second(sphere.clone(), Vec3::new(0.5, 0.0, 0.0))
            .abs_diff_eq(Vec3::new(-2.0, 0.0, 0.0), 1e-5)
    );
    assert_eq!(
        after_a_second(sphere.clone(), Vec3::new(1.5, 0.0, 0.0)),
        Vec3::ZERO,
        "out of reach"
    );
    let hollow = ParticleForceField { start_range: 0.3, ..sphere.clone() };
    assert_eq!(
        after_a_second(hollow, Vec3::new(0.2, 0.0, 0.0)),
        Vec3::ZERO,
        "nearer than its start"
    );

    let half = pulling(ForceFieldShape::Hemisphere, 2.0);
    assert_eq!(after_a_second(half.clone(), Vec3::new(0.0, -0.5, 0.0)), Vec3::ZERO, "below it");
    assert!(
        after_a_second(half, Vec3::new(0.0, 0.5, 0.0)).abs_diff_eq(Vec3::new(0.0, -2.0, 0.0), 1e-5)
    );

    let cylinder = ParticleForceField { length: 2.0, ..pulling(ForceFieldShape::Cylinder, 2.0) };
    let toward_axis = after_a_second(cylinder.clone(), Vec3::new(0.5, 0.8, 0.0));
    assert!(toward_axis.abs_diff_eq(Vec3::new(-2.0, 0.0, 0.0), 1e-5), "{toward_axis}");
    assert_eq!(after_a_second(cylinder, Vec3::new(0.5, 1.2, 0.0)), Vec3::ZERO, "past its end");

    let corner = Vec3::new(0.9, 0.9, 0.0);
    assert_eq!(after_a_second(pulling(ForceFieldShape::Sphere, 2.0), corner), Vec3::ZERO);
    let boxed = after_a_second(pulling(ForceFieldShape::Box, 2.0), corner);
    assert!(boxed.abs_diff_eq(-corner.normalize() * 2.0, 1e-5), "{boxed}");
}

/// Gravity's Focus pulls toward the surface that far out: from inside it outward, from outside it
/// inward; negative Gravity pushes away.
#[test]
fn focus_pulls_toward_a_shell_and_negative_gravity_pushes() {
    let shell = ParticleForceField { gravity_focus: 0.5, ..pulling(ForceFieldShape::Sphere, 1.0) };
    assert!(after_a_second(shell.clone(), Vec3::new(0.2, 0.0, 0.0)).x > 0.0, "out to the shell");
    assert!(after_a_second(shell.clone(), Vec3::new(0.8, 0.0, 0.0)).x < 0.0, "in to the shell");
    // Focus is a share of its End Range: half of two units is a unit out.
    let wide = ParticleForceField { end_range: 2.0, ..shell };
    assert!(after_a_second(wide, Vec3::new(0.8, 0.0, 0.0)).x > 0.0, "out to a unit");
    assert!(
        after_a_second(pulling(ForceFieldShape::Sphere, -1.0), Vec3::new(0.5, 0.0, 0.0)).x > 0.0
    );
}

/// Its Direction pushes along its own axes, turned with it; its reach is scaled with it.
#[test]
fn direction_turns_and_reach_scales_with_the_field() {
    let pushing = ParticleForceField {
        direction_x: ParticleNumber::Constant(3.0),
        ..ParticleForceField::default()
    };
    let turned = Affine3A::from_scale_rotation_translation(
        Vec3::splat(2.0),
        Quat::from_rotation_z(core::f32::consts::FRAC_PI_2),
        Vec3::ZERO,
    );
    let fields = [at(pushing, turned, 0)];
    let pushed_up = pushed(
        &fields,
        u32::MAX,
        1.0,
        Vec3::new(1.5, 0.0, 0.0),
        Vec3::ZERO,
        1.0,
        0.5,
        0.5,
        false,
        1.0,
    );
    assert!(pushed_up.abs_diff_eq(Vec3::new(0.0, 3.0, 0.0), 1e-5), "{pushed_up}");
}

/// Rotation brings a particle's way round its Y toward its Speed, all at once with Attraction 1,
/// half as fast as it could with a half; flat, round Z. Randomness tilts each particle's axis its
/// own way.
#[test]
fn rotation_swirls_about_its_axis() {
    let swirl = |attraction: f32, randomness: f32| ParticleForceField {
        rotation_speed: ParticleNumber::Constant(2.0),
        rotation_attraction: ParticleNumber::Constant(attraction),
        rotation_randomness: randomness,
        drag_by_speed: false,
        ..ParticleForceField::default()
    };
    let place = Vec3::new(0.5, 0.0, 0.0);
    let round = |field: ParticleForceField, flat: bool, roll: f32, seconds: f32| {
        pushed(
            &[at(field, Affine3A::IDENTITY, 0)],
            u32::MAX,
            1.0,
            place,
            Vec3::ZERO,
            1.0,
            0.5,
            roll,
            flat,
            seconds,
        )
    };
    assert!(round(swirl(1.0, 0.0), false, 0.5, 1.0).abs_diff_eq(Vec3::new(0.0, 0.0, -2.0), 1e-5));
    assert!(
        round(swirl(1.0, 0.0), true, 0.5, 1.0).abs_diff_eq(Vec3::new(0.0, 2.0, 0.0), 1e-5),
        "flat, round Z"
    );
    let gently = round(swirl(0.5, 0.0), false, 0.5, 0.1);
    assert!(gently.abs_diff_eq(Vec3::new(0.0, 0.0, -1.0), 1e-5), "{gently}");
    assert_eq!(round(swirl(0.0, 0.0), false, 0.5, 1.0), Vec3::ZERO, "no attraction, no swirl");
    // At no Speed, a particle going round already goes on as it was: Attraction alone holds nothing.
    let still =
        ParticleForceField { rotation_speed: ParticleNumber::Constant(0.0), ..swirl(1.0, 0.0) };
    let going = Vec3::new(0.0, 0.0, -3.0);
    let kept = pushed(
        &[at(still, Affine3A::IDENTITY, 0)],
        u32::MAX,
        1.0,
        place,
        going,
        1.0,
        0.5,
        0.5,
        false,
        1.0,
    );
    assert_eq!(kept, going);
    let tilted = [0.1, 0.6].map(|roll| round(swirl(1.0, 1.0), false, roll, 1.0));
    assert!(!tilted[0].abs_diff_eq(tilted[1], 1e-3), "{tilted:?}");
}

/// Drag slows a particle, times its size and its speed where it says.
#[test]
fn drag_slows_by_size_and_speed() {
    let drag = |by_size: bool, by_speed: bool| ParticleForceField {
        drag: ParticleNumber::Constant(0.25),
        drag_by_size: by_size,
        drag_by_speed: by_speed,
        ..ParticleForceField::default()
    };
    let slowed = |field: ParticleForceField| {
        pushed(
            &[at(field, Affine3A::IDENTITY, 0)],
            u32::MAX,
            1.0,
            Vec3::ZERO,
            Vec3::new(2.0, 0.0, 0.0),
            2.0,
            0.5,
            0.5,
            false,
            1.0,
        )
        .x
    };
    assert!((slowed(drag(false, false)) - 1.5).abs() < 1e-5);
    assert!((slowed(drag(true, false)) - 1.0).abs() < 1e-5, "twice as big");
    assert!(slowed(drag(true, true)).abs() < 1e-5, "and twice as fast: stopped");
}

/// Only fields on the layers it counts move a particle, each force times its Multiplier; flat, it
/// is pushed and pulled in its XY plane alone.
#[test]
fn layers_multiplier_and_flat() {
    let both = ParticleForceField {
        direction_z: ParticleNumber::Constant(1.0),
        ..pulling(ForceFieldShape::Sphere, 1.0)
    };
    let fields = [at(both, Affine3A::from_translation(Vec3::new(0.0, 0.0, 0.5)), 3)];
    let felt = |layers: u32, multiplier: f32, flat: bool| {
        pushed(
            &fields,
            layers,
            multiplier,
            Vec3::new(0.3, 0.0, 0.0),
            Vec3::ZERO,
            1.0,
            0.5,
            0.5,
            flat,
            1.0,
        )
    };
    assert_eq!(felt(!(1 << 3), 1.0, false), Vec3::ZERO, "its layer not counted");
    let once = felt(1 << 3, 1.0, false);
    assert!(felt(1 << 3, 2.0, false).abs_diff_eq(once * 2.0, 1e-5));
    let flat = felt(1 << 3, 1.0, true);
    assert!(flat.z == 0.0 && flat.x < 0.0, "{flat}");
}

/// An emitter with External Forces has its particles moved by a field in the world; one without, or
/// one in its own space with it, as it does - its particles' ways in its space.
#[test]
fn an_emitter_with_external_forces_feels_the_fields() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    world
        .bevy_world_mut()
        .insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(Duration::from_millis(100)));
    let still = |external: Option<ParticleExternalForces>, space: ParticleSpace| ParticleEmitter {
        start_speed: ParticleNumber::Constant(0.0),
        rate_over_time: ParticleNumber::Constant(0.0),
        bursts: vec![ParticleBurst::Once { time: 0.0, count: 1 }],
        shape: ParticleShape::Edge { length: 0.0 },
        external_forces: external,
        simulation_space: space,
        ..ParticleEmitter::default()
    };
    let place = Vec3::new(1.0, 0.0, 0.0);
    let mut spawn = |emitter: ParticleEmitter, place: Vec3, turned: Quat| {
        let transform = Transform::from_translation(place).with_rotation(turned);
        world.bevy_world_mut().spawn((emitter, transform, GlobalTransform::from(transform))).id()
    };
    let feels = spawn(
        still(Some(ParticleExternalForces::default()), ParticleSpace::World),
        place,
        Quat::IDENTITY,
    );
    let deaf = spawn(still(None, ParticleSpace::World), place, Quat::IDENTITY);
    let turned = Quat::from_rotation_z(core::f32::consts::FRAC_PI_2);
    let local =
        spawn(still(Some(ParticleExternalForces::default()), ParticleSpace::Local), place, turned);
    world.bevy_world_mut().spawn((
        pulling(ForceFieldShape::Sphere, 4.0),
        Transform::from_scale(Vec3::splat(3.0)),
        GlobalTransform::from_scale(Vec3::splat(3.0)),
    ));
    for _ in 0..3 {
        world.update_bevy().unwrap();
        world.tick();
    }
    let velocity = |entity| {
        world.bevy_world().resource::<ParticleRuns>().get(entity).unwrap().particles[0].velocity
    };
    assert!(velocity(feels).x < -0.5, "pulled toward the field's middle: {}", velocity(feels));
    assert_eq!(velocity(deaf), Vec3::ZERO);
    // Its own X is the world's Y: pulled along the world's -X, which is its own +Y.
    let own = velocity(local);
    assert!(own.y > 0.5 && own.x.abs() < 1e-4, "{own}");
}

/// The Scene panel marks a field with its shape, its Start Range, End Range and Length.
#[test]
fn the_scene_panel_marks_a_field() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let field = ParticleForceField {
        shape: ForceFieldShape::Cylinder,
        start_range: 0.25,
        end_range: 2.0,
        length: 3.0,
        ..ParticleForceField::default()
    };
    world.bevy_world_mut().spawn((field, Transform::default(), GlobalTransform::default()));
    let markers = scene_markers(world.bevy_world_mut());
    let marker = markers.iter().find(|marker| marker.kind == MARKER_FORCE_FIELD).unwrap();
    assert_eq!((marker.shape, marker.area), (SHAPE_CYLINDER, [0.25, 2.0, 3.0, 0.0]));
}
