//! Particles drawn: their shaders valid, blended and turned as their settings say, a sheet's
//! tiles gone through, stretched along their way, as squares or copies of a mesh; and trails and
//! lines on meshes of their own.

use super::meshes::{corners, flat_corners, uvs_of};
use super::*;

use crate::particles::{ParticleNumber, ParticleSheetAnimation};

/// A particle still, at the origin, half way through its life, its roll a quarter.
fn still(moving: Vec3) -> Particle {
    Particle {
        position: Vec3::ZERO,
        velocity: moving,
        age: 0.5,
        lifetime: 1.0,
        size: Vec3::ONE,
        rotation: Vec3::ZERO,
        color: Vec4::ONE,
        gravity: 0.0,
        start_size: Vec3::ONE,
        start_color: Vec4::ONE,
        roll: 0.25,
        moving,
        id: 0,
    }
}

/// The particle shaders' own modules - where each puts a corner, every way of drawing one, and
/// how each blends a color - compose and are WGSL naga takes, given the view the first reads in
/// place of Bevy's.
#[test]
fn the_particle_shaders_own_modules_are_valid() {
    use crate::shading::composed::{composed, module, valid};
    // What a module alone is, every function of it kept: as its own main module.
    let kept = "fn kept() {}\n";
    let placing_module = module("abyss_core", &["particle"]);
    let placing = composed(
        &placing_module,
        &[
            (placing_module.clone(), &format!("{PLACING_SHADER_SOURCE}{kept}")),
            (
                module("bevy_pbr", &["render", "mesh_view_bindings"]),
                "struct View { world_from_view: mat4x4<f32>, world_position: vec3<f32> }\n\
                 @group(0) @binding(0) var<uniform> view: View;",
            ),
        ],
        &[],
        "",
    );
    valid(&placing, "the placing module");
    for mode in ["1u", "2u", "3u", "5u", "6u", "7u"] {
        assert!(PLACING_SHADER_SOURCE.contains(&format!("mode == {mode}")), "mode {mode}");
    }
    let blending_module = module("abyss_core", &["particle_blending"]);
    valid(
        &composed(&blending_module, &[(blending_module.clone(), BLENDING_SHADER_SOURCE)], &[], ""),
        "the blending module",
    );
    for shader in [PARTICLE_SHADER_SOURCE, FLAT_PARTICLE_SHADER_SOURCE] {
        assert!(shader.contains("return blended("), "{shader}");
    }
}

/// Opaque, a texture's material draws solid, the nearest drawn and cut away where less than
/// half opaque - Bevy's alpha mask - where laid over or added it blends premultiplied.
#[test]
fn opaque_is_drawn_solid_and_the_rest_blended() {
    let drawn = |blending| ParticleMaterial {
        picture: Handle::default(),
        blending: blending_for(blending),
    };
    assert_eq!(blending_for(ParticleBlending::Opaque), Vec4::new(0.0, 1.0, 0.0, 0.0));
    assert_eq!(drawn(ParticleBlending::Opaque).alpha_mode(), AlphaMode::Mask(0.5));
    assert_eq!(drawn(ParticleBlending::Alpha).alpha_mode(), AlphaMode::Premultiplied);
    assert_eq!(drawn(ParticleBlending::Additive).alpha_mode(), AlphaMode::Premultiplied);
}

/// A sheet's tiles are gone through over a particle's life: a whole sheet a row at a time from
/// the top left; a single row its own row; a random row one picked by the particle's roll; from
/// the tile it starts on, as many times as its cycles say. A particle's square shows its tile.
#[test]
fn a_sheets_tiles_are_gone_through_over_a_life() {
    let whole = ParticleSheet::default();
    let tiles: Vec<(u32, u32)> =
        [0.0, 0.3, 0.6, 0.9].iter().map(|&life| whole.tile(life, 0.0, 0.0)).collect();
    assert_eq!(tiles, [(0, 0), (1, 0), (0, 1), (1, 1)]);

    let twice = ParticleSheet { cycles: 2.0, ..ParticleSheet::default() };
    assert_eq!((twice.tile(0.3, 0.0, 0.0), twice.tile(0.6, 0.0, 0.0)), ((0, 1), (0, 0)));
    let later =
        ParticleSheet { start_frame: ParticleNumber::Constant(3.0), ..ParticleSheet::default() };
    assert_eq!((later.tile(0.0, 0.0, 0.0), later.tile(0.3, 0.0, 0.0)), ((1, 1), (0, 0)));

    let row = ParticleSheet {
        tiles_x: 4,
        tiles_y: 3,
        animation: ParticleSheetAnimation::SingleRow,
        row: 1,
        ..ParticleSheet::default()
    };
    assert_eq!((row.tile(0.0, 0.0, 0.0), row.tile(0.6, 0.0, 0.0)), ((0, 1), (2, 1)));
    assert_eq!(
        ParticleSheet { row: 9, ..row.clone() }.tile(0.0, 0.0, 0.0),
        (0, 2),
        "the last row there is"
    );

    let random = ParticleSheet { animation: ParticleSheetAnimation::RandomRow, ..row };
    let rows: std::collections::HashSet<u32> =
        (0..50).map(|step| random.tile(0.0, 0.0, step as f32 / 50.0).1).collect();
    assert_eq!(rows.len(), 3, "every row, picked by the roll: {rows:?}");

    // At so many frames a second, by its age whatever its life, round and round.
    let fps = ParticleSheet {
        time_mode: crate::particles::ParticleSheetTime::Fps,
        fps: 10.0,
        ..ParticleSheet::default()
    };
    assert_eq!(
        [0.05, 0.15, 0.25, 0.35, 0.45].map(|age| fps.tile(0.9, age, 0.0)),
        [(0, 0), (1, 0), (0, 1), (1, 1), (0, 0)]
    );
    assert_eq!(fps.tile(0.0, 0.15, 0.0), fps.tile(0.99, 0.15, 0.0), "its life says nothing");

    let sheet = ParticleSheet::default();
    let uvs = uvs_of(&still(Vec3::ZERO), Some(&sheet));
    assert_eq!(
        uvs,
        [[0.0, 1.0], [0.5, 1.0], [0.5, 0.5], [0.0, 0.5]],
        "the bottom left tile, half way"
    );
    assert_eq!(uvs_of(&still(Vec3::ZERO), None), UVS, "the whole texture");
}

/// A material's settings say how particles are blended, which render mode turns them, and the
/// stretched's speed and length scales.
#[test]
fn settings_say_how_particles_are_blended_turned_and_stretched() {
    let emitter = ParticleEmitter {
        blending: ParticleBlending::Additive,
        render_mode: ParticleRenderMode::Stretched,
        speed_scale: 0.5,
        length_scale: 3.0,
        ..ParticleEmitter::default()
    };
    assert_eq!(blending_of(&emitter), Vec4::new(1.0, 0.0, 0.0, 0.0));
    assert_eq!(drawing_of(&emitter), [1.0, 0.5, 3.0, 0.0]);
    let vertical = ParticleEmitter {
        render_mode: ParticleRenderMode::VerticalBillboard,
        ..ParticleEmitter::default()
    };
    assert_eq!(blending_of(&vertical), Vec4::ZERO);
    assert_eq!(drawing_of(&vertical), [3.0, 0.0, 2.0, 0.0]);

    // Every corner of the mesh says it, so a material file draws it as the texture does.
    let mesh = facing_mesh(&[still(Vec3::X)], &emitter, &Affine3A::IDENTITY, Vec3::ZERO);
    let Some(bevy_mesh::VertexAttributeValues::Float32x4(drawn)) = mesh.attribute(DRAWING) else {
        panic!("drawing");
    };
    assert_eq!(drawn.as_slice(), [[1.0, 0.5, 3.0, 0.0]; 4]);
}

/// Drawn flat and stretched, a particle that goes is as wide as its size across its way and as
/// long as its size times the length scale and its speed times the speed scale along it; one
/// that stands still, or a billboard, is its square turned on its face. In 3D its square is
/// left unturned for the shader to stretch, and its way given in the world's space.
#[test]
fn a_stretched_particle_is_drawn_along_its_way() {
    let emitter = ParticleEmitter {
        render_mode: ParticleRenderMode::Stretched,
        speed_scale: 0.5,
        length_scale: 2.0,
        ..ParticleEmitter::default()
    };
    let going = still(Vec3::new(2.0, 0.0, 0.0));
    let drawn = flat_corners(&going, Vec2::new(2.0, 0.0), &emitter);
    let (low, high) = drawn
        .iter()
        .fold((Vec2::MAX, Vec2::MIN), |(low, high), corner| (low.min(*corner), high.max(*corner)));
    assert!((high - low).abs_diff_eq(Vec2::new(3.0, 1.0), 1e-5), "{low} to {high}");

    let turned = Particle { rotation: Vec3::new(0.0, 0.0, 0.5), ..still(Vec3::ZERO) };
    assert_eq!(
        flat_corners(&turned, Vec2::ZERO, &emitter),
        corners(Vec2::ONE, 0.5),
        "standing still"
    );
    assert_eq!(
        flat_corners(
            &Particle { rotation: Vec3::new(0.0, 0.0, 0.5), ..going },
            Vec2::new(2.0, 0.0),
            &ParticleEmitter::default()
        ),
        corners(Vec2::ONE, 0.5),
        "a billboard"
    );

    let local = ParticleEmitter { simulation_space: ParticleSpace::Local, ..emitter };
    let turning = Affine3A::from_rotation_z(std::f32::consts::FRAC_PI_2);
    let mesh = facing_mesh(
        &[Particle { rotation: Vec3::new(0.0, 0.0, 0.5), ..going }],
        &local,
        &turning,
        Vec3::ZERO,
    );
    let Some(bevy_mesh::VertexAttributeValues::Float32x3(ways)) = mesh.attribute(MOVING) else {
        panic!("ways");
    };
    assert!(Vec3::from_array(ways[0]).abs_diff_eq(Vec3::new(0.0, 2.0, 0.0), 1e-5), "{:?}", ways[0]);
    let Some(bevy_mesh::VertexAttributeValues::Float32x2(offsets)) = mesh.attribute(CORNER) else {
        panic!("corners");
    };
    assert_eq!(offsets[0], [-0.5, -0.5], "unturned");
}

/// A square's corners are half its size each way from its middle, turned with it.
#[test]
fn a_squares_corners_are_half_its_size_out_turned_with_it() {
    let [first, second, third, fourth] = corners(Vec2::splat(2.0), 0.0);
    assert_eq!(
        [first, second, third, fourth],
        [Vec2::new(-1.0, -1.0), Vec2::new(1.0, -1.0), Vec2::new(1.0, 1.0), Vec2::new(-1.0, 1.0)]
    );

    let turned = corners(Vec2::splat(2.0), std::f32::consts::FRAC_PI_2);
    assert!(turned[0].abs_diff_eq(Vec2::new(1.0, -1.0), 1e-5), "{:?}", turned[0]);
}

/// Particles in the emitter's space are drawn where it puts them, from where the mesh stands,
/// and in the world's where they are; four corners and six indices each.
#[test]
fn a_mesh_has_a_square_for_each_particle_where_it_is() {
    let particle = Particle {
        position: Vec3::new(1.0, 0.0, 0.0),
        velocity: Vec3::ZERO,
        age: 0.0,
        lifetime: 1.0,
        size: Vec3::ONE,
        rotation: Vec3::ZERO,
        color: Vec4::ONE,
        gravity: 0.0,
        start_size: Vec3::ONE,
        start_color: Vec4::ONE,
        roll: 0.0,
        moving: Vec3::ZERO,
        id: 0,
    };
    let world_from_local = Affine3A::from_translation(Vec3::new(10.0, 0.0, 0.0));
    let at = Vec3::new(10.0, 0.0, 0.0);
    let local_emitter =
        ParticleEmitter { simulation_space: ParticleSpace::Local, ..ParticleEmitter::default() };
    let world_emitter =
        ParticleEmitter { simulation_space: ParticleSpace::World, ..ParticleEmitter::default() };

    let local = facing_mesh(&[particle], &local_emitter, &world_from_local, at);
    let Some(bevy_mesh::VertexAttributeValues::Float32x3(positions)) =
        local.attribute(Mesh::ATTRIBUTE_POSITION)
    else {
        panic!("positions");
    };
    assert_eq!(positions.len(), 4);
    assert_eq!(positions[0], [1.0, 0.0, 0.0], "from where the mesh stands, which is the emitter");
    assert_eq!(local.indices().map(Indices::len), Some(6));

    let world = flat_mesh(&[particle], &world_emitter, &world_from_local, at);
    let Some(bevy_mesh::VertexAttributeValues::Float32x3(flat)) =
        world.attribute(Mesh::ATTRIBUTE_POSITION)
    else {
        panic!("positions");
    };
    assert_eq!(
        flat[0],
        [-9.5, -0.5, 0.0],
        "where it is in the world, from where the mesh stands, a corner"
    );
}

/// A square is as wide as its size along X and as tall as along Y, and a stretched one as long
/// as its height times the length scale and its speed times the speed scale.
#[test]
fn a_square_is_as_wide_and_tall_as_its_size() {
    let [low, _, high, _] = corners(Vec2::new(2.0, 4.0), 0.0);
    assert_eq!((low, high), (Vec2::new(-1.0, -2.0), Vec2::new(1.0, 2.0)));

    let emitter = ParticleEmitter {
        render_mode: ParticleRenderMode::Stretched,
        speed_scale: 0.5,
        length_scale: 2.0,
        ..ParticleEmitter::default()
    };
    let tall = Particle { size: Vec3::new(1.0, 2.0, 1.0), ..still(Vec3::new(2.0, 0.0, 0.0)) };
    let drawn = flat_corners(&tall, Vec2::new(2.0, 0.0), &emitter);
    let (low, high) = drawn
        .iter()
        .fold((Vec2::MAX, Vec2::MIN), |(low, high), corner| (low.min(*corner), high.max(*corner)));
    assert!((high - low).abs_diff_eq(Vec2::new(5.0, 1.0), 1e-5), "{low} to {high}");
}

/// A particle drawn as a mesh is a copy of it, sized along each axis, turned about Z, then X,
/// then Y, and placed where it is from where the mesh stands, its normals turned with it, its
/// UVs in its tile, each copy's triangles its own; turned with the emitter in its space; and
/// nothing for a mesh with no points.
#[test]
fn a_mesh_particle_is_a_copy_of_its_mesh_sized_turned_and_placed() {
    let mut source = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::all());
    let points = vec![[1.0f32, 0.0, 0.0], [0.0, 1.0, 0.0], [0.0, 0.0, 1.0]];
    source.insert_attribute(Mesh::ATTRIBUTE_POSITION, points.clone());
    source.insert_attribute(Mesh::ATTRIBUTE_NORMAL, points);
    source.insert_attribute(Mesh::ATTRIBUTE_UV_0, vec![[0.0f32, 0.0], [1.0, 0.0], [1.0, 1.0]]);
    source.insert_indices(Indices::U32(vec![0, 1, 2]));

    let emitter = ParticleEmitter {
        render_mode: ParticleRenderMode::Mesh,
        texture_sheet: Some(ParticleSheet::default()),
        ..ParticleEmitter::default()
    };
    let quarter = std::f32::consts::FRAC_PI_2;
    let first = Particle {
        position: Vec3::new(1.0, 2.0, 3.0),
        size: Vec3::new(2.0, 3.0, 4.0),
        rotation: Vec3::new(0.0, 0.0, quarter),
        color: Vec4::new(1.0, 0.5, 0.25, 1.0),
        ..still(Vec3::new(0.0, 0.0, 2.0))
    };
    let second = Particle { rotation: Vec3::new(quarter, quarter, 0.0), ..still(Vec3::ZERO) };
    let at = Vec3::new(1.0, 0.0, 0.0);
    let mesh =
        mesh_particles(&[first, second], &emitter, &source, &Affine3A::IDENTITY, at).unwrap();

    let read = |attribute| match mesh.attribute(attribute) {
        Some(bevy_mesh::VertexAttributeValues::Float32x3(values)) => {
            values.iter().map(|value| Vec3::from_array(*value)).collect::<Vec<_>>()
        }
        _ => panic!("{attribute:?}"),
    };
    let near = |got: &[Vec3], want: &[Vec3]| {
        got.len() == want.len()
            && got.iter().zip(want).all(|(got, want)| got.abs_diff_eq(*want, 1e-5))
    };
    let positions = read(Mesh::ATTRIBUTE_POSITION);
    let want = [
        Vec3::new(0.0, 4.0, 3.0),
        Vec3::new(-3.0, 2.0, 3.0),
        Vec3::new(0.0, 2.0, 7.0),
        // About X, then Y: X stays as Y turns it to -Z; Y goes to Z, which Y turns to X.
        Vec3::new(-1.0, 0.0, -1.0),
        Vec3::new(0.0, 0.0, 0.0),
        Vec3::new(-1.0, -1.0, 0.0),
    ];
    assert!(near(&positions, &want), "{positions:?}");
    let normals = read(Mesh::ATTRIBUTE_NORMAL);
    let want = [Vec3::Y, Vec3::NEG_X, Vec3::Z, Vec3::NEG_Z, Vec3::X, Vec3::NEG_Y];
    assert!(near(&normals, &want), "{normals:?}");
    assert_eq!(read(MOVING)[0], Vec3::new(0.0, 0.0, 2.0));

    let Some(bevy_mesh::VertexAttributeValues::Float32x2(uvs)) =
        mesh.attribute(Mesh::ATTRIBUTE_UV_0)
    else {
        panic!("uvs");
    };
    assert_eq!(&uvs[..3], &[[0.0, 0.5], [0.5, 0.5], [0.5, 1.0]], "its tile, the third");
    let Some(bevy_mesh::VertexAttributeValues::Float32x4(colors)) =
        mesh.attribute(Mesh::ATTRIBUTE_COLOR)
    else {
        panic!("colors");
    };
    assert_eq!((colors[2], colors[3]), ([1.0, 0.5, 0.25, 1.0], [1.0; 4]));
    let Some(bevy_mesh::VertexAttributeValues::Float32x4(drawn)) = mesh.attribute(DRAWING) else {
        panic!("drawing");
    };
    assert_eq!(drawn[0][0], 4.0, "a mesh, placed where it is");
    let Some(bevy_mesh::VertexAttributeValues::Float32x2(offsets)) = mesh.attribute(CORNER) else {
        panic!("corners");
    };
    assert!(offsets.iter().all(|offset| *offset == [0.0, 0.0]));
    let indices: Vec<usize> = mesh.indices().unwrap().iter().collect();
    assert_eq!(indices, [0, 1, 2, 3, 4, 5]);

    let local = ParticleEmitter { simulation_space: ParticleSpace::Local, ..emitter.clone() };
    let turning = Affine3A::from_rotation_z(quarter);
    let mesh = mesh_particles(&[still(Vec3::ZERO)], &local, &source, &turning, Vec3::ZERO).unwrap();
    let Some(bevy_mesh::VertexAttributeValues::Float32x3(points)) =
        mesh.attribute(Mesh::ATTRIBUTE_POSITION)
    else {
        panic!("points");
    };
    assert!(Vec3::from_array(points[0]).abs_diff_eq(Vec3::Y, 1e-5), "{:?}", points[0]);

    // A slope stretched along X is less steep in Y: its normal sized back, not as it was.
    let mut sloped = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::all());
    sloped.insert_attribute(Mesh::ATTRIBUTE_POSITION, vec![[0.0f32, 0.0, 0.0]; 3]);
    let slope = std::f32::consts::FRAC_1_SQRT_2;
    sloped.insert_attribute(Mesh::ATTRIBUTE_NORMAL, vec![[slope, slope, 0.0]; 3]);
    let wide = Particle { size: Vec3::new(2.0, 1.0, 1.0), ..still(Vec3::ZERO) };
    let mesh = mesh_particles(&[wide], &emitter, &sloped, &Affine3A::IDENTITY, Vec3::ZERO).unwrap();
    let Some(bevy_mesh::VertexAttributeValues::Float32x3(normals)) =
        mesh.attribute(Mesh::ATTRIBUTE_NORMAL)
    else {
        panic!("normals");
    };
    let want = Vec3::new(0.5, 1.0, 0.0).normalize();
    assert!(Vec3::from_array(normals[0]).abs_diff_eq(want, 1e-5), "{:?}", normals[0]);

    let empty = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::all());
    assert!(mesh_particles(&[still(Vec3::ZERO)], &emitter, &empty, &turning, at).is_none());
}

/// Each particle mesh is made before Bevy says which meshes changed, so the renderer takes each
/// one in the frame it is made, and never one it has taken: told of one a frame late, it would
/// be handed the one it had already taken - its data gone to the render world - as the emitter
/// stopped making them, at Stop and as Flat was switched, and say "has already been extracted"
/// (bevy_asset 0.20.1, `src/lib.rs:677-683`; bevy_render 0.20.1,
/// `src/render_asset.rs:346-362`). The renderer is played here as it takes meshes, from Bevy's
/// own events.
#[test]
fn the_renderer_takes_each_particle_mesh_once_as_it_is_made() {
    use bevy_asset::{AssetApp, AssetEvent};
    use bevy_ecs::message::{MessageCursor, Messages};

    let mut world =
        crate::world::AbyssWorld::with(&crate::world::WorldSetup::assets(None)).unwrap();
    {
        let app = world.app_mut().unwrap();
        fn start<A: bevy_asset::Asset>(app: &mut App) {
            if !app.world().contains_resource::<Assets<A>>() {
                app.init_asset::<A>();
            }
        }
        start::<Mesh>(app);
        start::<Image>(app);
        start::<ParticleMaterial>(app);
        start::<FlatParticleMaterial>(app);
        start::<StandardMaterial>(app);
        start::<StandardParticleMaterial>(app);
        start::<ShaderMaterial>(app);
        drawing(app);
    }
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(
        core::time::Duration::from_millis(100),
    ));
    let emitter = world
        .bevy_world_mut()
        .spawn((
            ParticleEmitter::default(),
            Transform::default(),
            GlobalTransform::default(),
            // Shown, as no system here works out what is.
            InheritedVisibility::VISIBLE,
        ))
        .id();

    // The renderer: each mesh an event says was added or changed taken, once, as Bevy takes one
    // kept in the render world alone.
    let mut cursor = MessageCursor::<AssetEvent<Mesh>>::default();
    let (mut taken, mut refused) = (0, 0);
    let mut frame = |world: &mut crate::world::AbyssWorld| {
        let (mut took, mut not) = (0, 0);
        world.update_bevy().unwrap();
        world.tick();
        let bevy = world.bevy_world_mut();
        let mut due = Vec::new();
        for event in cursor.read(bevy.resource::<Messages<AssetEvent<Mesh>>>()) {
            match event {
                AssetEvent::Added { id } | AssetEvent::Modified { id } => due.push(*id),
                AssetEvent::Unused { id } => due.retain(|each| each != id),
                _ => {}
            }
        }
        due.sort();
        due.dedup();
        let mut meshes = bevy.resource_mut::<Assets<Mesh>>();
        for id in due {
            if let Some(mesh) = meshes.get_mut_untracked(id)
                && mesh.asset_usage == RenderAssetUsages::RENDER_WORLD
            {
                match mesh.take_gpu_data() {
                    Ok(_) => took += 1,
                    Err(_) => not += 1,
                }
            }
        }
        (took, not)
    };
    let mut frames = |world: &mut crate::world::AbyssWorld, count: usize| {
        for _ in 0..count {
            let (took, not) = frame(world);
            taken += took;
            refused += not;
        }
        (taken, refused)
    };

    let (taken, _) = frames(&mut world, 10);
    assert!(taken >= 5, "the meshes the particles were drawn as, taken: {taken}");

    // Flat switched while it plays, and stopped, its particles gone.
    world.bevy_world_mut().get_mut::<ParticleEmitter>(emitter).unwrap().flat = true;
    frames(&mut world, 5);
    world
        .bevy_world()
        .resource::<super::super::ParticleRequests>()
        .ask(emitter, super::super::ParticleRequest::Stop { clear: true });
    let (_, refused) = frames(&mut world, 5);
    assert_eq!(refused, 0, "a mesh already taken handed to the renderer again");
}

/// A world whose particles are drawn, with none of the renderer: the assets the drawing makes,
/// and its frames a tenth of a second each.
fn drawing_world() -> crate::world::AbyssWorld {
    use bevy_asset::AssetApp;

    let mut world =
        crate::world::AbyssWorld::with(&crate::world::WorldSetup::assets(None)).unwrap();
    {
        let app = world.app_mut().unwrap();
        fn start<A: bevy_asset::Asset>(app: &mut App) {
            if !app.world().contains_resource::<Assets<A>>() {
                app.init_asset::<A>();
            }
        }
        start::<Mesh>(app);
        start::<Image>(app);
        start::<ParticleMaterial>(app);
        start::<FlatParticleMaterial>(app);
        start::<StandardMaterial>(app);
        start::<StandardParticleMaterial>(app);
        start::<ShaderMaterial>(app);
        drawing(app);
    }
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(
        core::time::Duration::from_millis(100),
    ));
    world
}

/// An emitter with Trails has them drawn on a mesh of their own, beside its particles', with
/// their own texture - the soft streak, or the particles' where it is the same - and it goes as
/// the module is taken away.
#[test]
fn trails_are_drawn_on_a_mesh_of_their_own_with_their_own_texture() {
    use crate::particles::trails::{ParticleTrails, SAME_AS_PARTICLES, SOFT_STREAK};

    let mut world = drawing_world();
    let emitter = world
        .bevy_world_mut()
        .spawn((
            ParticleEmitter {
                start_speed: crate::particles::ParticleNumber::Constant(5.0),
                trails: Some(ParticleTrails {
                    minimum_vertex_distance: 0.1,
                    ..ParticleTrails::default()
                }),
                ..ParticleEmitter::default()
            },
            Transform::default(),
            GlobalTransform::default(),
            InheritedVisibility::VISIBLE,
        ))
        .id();
    let frames = |world: &mut crate::world::AbyssWorld, count: usize| {
        for _ in 0..count {
            world.update_bevy().unwrap();
            world.tick();
        }
    };
    let pictures = |world: &mut crate::world::AbyssWorld| {
        let bevy = world.bevy_world_mut();
        let mut drawn: Vec<(String, Handle<ParticleMaterial>)> = bevy
            .query_filtered::<(&bevy_ecs::name::Name, &MeshMaterial3d<ParticleMaterial>), With<ParticleSurface>>()
            .iter(bevy)
            .map(|(name, material)| (name.as_str().to_owned(), material.0.clone()))
            .collect();
        drawn.sort_by(|a, b| a.0.cmp(&b.0));
        let materials = bevy.resource::<Assets<ParticleMaterial>>();
        drawn
            .into_iter()
            .map(|(name, material)| (name, materials.get(&material).unwrap().picture.clone()))
            .collect::<Vec<_>>()
    };

    frames(&mut world, 10);
    assert_eq!(
        pictures(&mut world),
        vec![("Particle Trails".to_owned(), SOFT_STREAK), ("Particles".to_owned(), SOFT_DOT)]
    );

    let bevy = world.bevy_world_mut();
    let mut kinds: Vec<(String, bool)> = bevy
        .query::<(&bevy_ecs::name::Name, &ParticleSurface)>()
        .iter(bevy)
        .map(|(name, surface)| (name.as_str().to_owned(), surface.trails))
        .collect();
    kinds.sort();
    assert_eq!(
        kinds,
        vec![("Particle Trails".to_owned(), true), ("Particles".to_owned(), false)],
        "sorted flat as what each is"
    );

    world.bevy_world_mut().get_mut::<ParticleEmitter>(emitter).unwrap().trail_texture =
        SAME_AS_PARTICLES;
    frames(&mut world, 1);
    assert_eq!(pictures(&mut world)[0], ("Particle Trails".to_owned(), SOFT_DOT));

    world.bevy_world_mut().get_mut::<ParticleEmitter>(emitter).unwrap().trails = None;
    frames(&mut world, 2);
    assert_eq!(pictures(&mut world).len(), 1, "the particles' alone");
}

/// A Trail's ribbon is drawn on a mesh of its own once its entity has moved, with its soft
/// streak, blended as it says; drawn flat, among sprites by its layer and order as a trail is;
/// and it goes with its Trail.
#[test]
fn a_trail_is_drawn_on_a_mesh_of_its_own_as_its_entity_moves() {
    use crate::particles::trails::SOFT_STREAK;
    use crate::trail::Trail;

    let mut world = drawing_world();
    let entity = world
        .bevy_world_mut()
        .spawn((
            Trail { blending: ParticleBlending::Additive, ..Trail::default() },
            Transform::default(),
            GlobalTransform::default(),
            InheritedVisibility::VISIBLE,
        ))
        .id();
    let frames = |world: &mut crate::world::AbyssWorld, count: usize| {
        for _ in 0..count {
            world.update_bevy().unwrap();
            world.tick();
        }
    };
    let surfaces = |world: &mut crate::world::AbyssWorld| {
        let bevy = world.bevy_world_mut();
        bevy.query::<(&bevy_ecs::name::Name, &ParticleSurface)>()
            .iter(bevy)
            .map(|(name, surface)| (name.as_str().to_owned(), surface.trails))
            .collect::<Vec<_>>()
    };

    frames(&mut world, 3);
    assert!(surfaces(&mut world).is_empty(), "nothing left behind a still entity");

    for step in 1..=5 {
        world.bevy_world_mut().get_mut::<Transform>(entity).unwrap().translation.x = step as f32;
        frames(&mut world, 1);
    }
    assert_eq!(surfaces(&mut world), vec![("Trail".to_owned(), true)]);
    let bevy = world.bevy_world_mut();
    let material =
        bevy.query::<&MeshMaterial3d<ParticleMaterial>>().single(bevy).unwrap().0.clone();
    let drawn = bevy.resource::<Assets<ParticleMaterial>>().get(&material).unwrap();
    assert_eq!(
        (drawn.picture.clone(), drawn.blending),
        (SOFT_STREAK, blending_for(ParticleBlending::Additive))
    );

    let mut trail = world.bevy_world_mut().get_mut::<Trail>(entity).unwrap();
    trail.flat = true;
    trail.order_in_layer = 3;
    frames(&mut world, 2);
    let bevy = world.bevy_world_mut();
    let sorting =
        bevy.query_filtered::<&SortingOrder, With<ParticleSurface>>().single(bevy).unwrap();
    assert_eq!(sorting.order, 3, "drawn flat among sprites by its order");

    world.bevy_world_mut().entity_mut(entity).remove::<Trail>();
    frames(&mut world, 2);
    assert!(surfaces(&mut world).is_empty(), "gone with its Trail");
}

/// A Line is drawn on a mesh of its own, solid white, made as it first is and again only as its
/// points or its entity change, never while both are still; drawn flat by its order; and it
/// goes with its Line.
#[test]
fn a_line_is_drawn_on_a_mesh_of_its_own_made_again_only_as_it_changes() {
    use crate::line::Line;

    let mut world = drawing_world();
    let entity = world
        .bevy_world_mut()
        .spawn((
            Line::default(),
            Transform::default(),
            GlobalTransform::default(),
            InheritedVisibility::VISIBLE,
        ))
        .id();
    // How many times the frame just run changed the Line's mesh.
    let made = |world: &mut crate::world::AbyssWorld| {
        world.update_bevy().unwrap();
        world.tick();
        let bevy = world.bevy_world_mut();
        let Ok(mesh) = bevy
            .query_filtered::<&Mesh3d, With<ParticleSurface>>()
            .single(bevy)
            .map(|mesh| mesh.0.id())
        else {
            return usize::MAX;
        };
        bevy.resource::<bevy_ecs::message::Messages<bevy_asset::AssetEvent<Mesh>>>()
            .iter_current_update_messages()
            .filter(|event| event.is_modified(mesh))
            .count()
    };

    made(&mut world);
    made(&mut world);
    let bevy = world.bevy_world_mut();
    let (name, material) = bevy
        .query_filtered::<(&bevy_ecs::name::Name, &MeshMaterial3d<ParticleMaterial>), With<ParticleSurface>>()
        .single(bevy)
        .map(|(name, material)| (name.as_str().to_owned(), material.0.clone()))
        .unwrap();
    let picture =
        bevy.resource::<Assets<ParticleMaterial>>().get(&material).unwrap().picture.clone();
    assert_eq!((name.as_str(), picture), ("Line", Handle::default()));
    assert_eq!((made(&mut world), made(&mut world)), (0, 0), "still, never made again");

    world.bevy_world_mut().get_mut::<Line>(entity).unwrap().points.push(Vec3::Y);
    assert!(made(&mut world) >= 1, "its points changed");
    assert_eq!(made(&mut world), 0);
    world.bevy_world_mut().get_mut::<Transform>(entity).unwrap().translation.x = 3.0;
    assert!(made(&mut world) >= 1, "its entity moved");
    assert_eq!(made(&mut world), 0);

    // Hidden, its points changed: made again all the same, as nothing would make it to show.
    world.bevy_world_mut().entity_mut(entity).insert(InheritedVisibility::HIDDEN);
    made(&mut world);
    world.bevy_world_mut().get_mut::<Line>(entity).unwrap().points.push(Vec3::Z);
    assert!(made(&mut world) >= 1, "hidden, its points changed");
    world.bevy_world_mut().entity_mut(entity).insert(InheritedVisibility::VISIBLE);

    // Opaque, drawn solid, the nearest drawn, its own crossings too.
    world.bevy_world_mut().get_mut::<Line>(entity).unwrap().blending = ParticleBlending::Opaque;
    made(&mut world);
    let bevy = world.bevy_world_mut();
    let drawn = bevy.resource::<Assets<ParticleMaterial>>().get(&material).unwrap();
    assert_eq!(drawn.alpha_mode(), AlphaMode::Mask(0.5));

    let mut line = world.bevy_world_mut().get_mut::<Line>(entity).unwrap();
    line.flat = true;
    line.order_in_layer = 4;
    made(&mut world);
    made(&mut world);
    let bevy = world.bevy_world_mut();
    let sorting =
        bevy.query_filtered::<&SortingOrder, With<ParticleSurface>>().single(bevy).unwrap();
    assert_eq!(sorting.order, 4, "drawn flat among sprites by its order");

    world.bevy_world_mut().entity_mut(entity).remove::<Line>();
    made(&mut world);
    let bevy = world.bevy_world_mut();
    assert_eq!(bevy.query::<&ParticleSurface>().iter(bevy).count(), 0, "gone with its Line");
}

/// A Line along a Spline is drawn along its curve, made again as the Spline's knots move and never
/// while they are still; not as a Spline it is not drawn along changes; hidden as its Spline is
/// taken away, and shown again as one is put back.
#[test]
fn a_line_along_a_spline_is_made_again_as_the_spline_changes() {
    use crate::line::Line;
    use crate::spline::Spline;

    let mut world = drawing_world();
    let entity = world
        .bevy_world_mut()
        .spawn((
            Spline::default(),
            Line { along_spline: true, ..Line::default() },
            Transform::default(),
            GlobalTransform::default(),
            InheritedVisibility::VISIBLE,
        ))
        .id();
    // How many times the frame just run changed the Line's mesh.
    let made = |world: &mut crate::world::AbyssWorld| {
        world.update_bevy().unwrap();
        world.tick();
        let bevy = world.bevy_world_mut();
        let mesh =
            bevy.query_filtered::<&Mesh3d, With<ParticleSurface>>().single(bevy).unwrap().0.id();
        bevy.resource::<bevy_ecs::message::Messages<bevy_asset::AssetEvent<Mesh>>>()
            .iter_current_update_messages()
            .filter(|event| event.is_modified(mesh))
            .count()
    };
    let reach = |world: &mut crate::world::AbyssWorld| {
        let bevy = world.bevy_world_mut();
        let mesh =
            bevy.query_filtered::<&Mesh3d, With<ParticleSurface>>().single(bevy).unwrap().0.clone();
        let drawn = bevy.resource::<Assets<Mesh>>().get(&mesh).unwrap();
        let Some(bevy_mesh::VertexAttributeValues::Float32x3(places)) =
            drawn.attribute(Mesh::ATTRIBUTE_POSITION)
        else {
            panic!("positions");
        };
        places.iter().map(|place| place[0]).fold(f32::MIN, f32::max)
    };
    let shown = |world: &mut crate::world::AbyssWorld| {
        let bevy = world.bevy_world_mut();
        *bevy.query_filtered::<&Visibility, With<ParticleSurface>>().single(bevy).unwrap()
            == Visibility::Visible
    };

    made(&mut world);
    made(&mut world);
    assert!((reach(&mut world) - 4.0).abs() < 1e-4, "along its Spline, not its own two points");
    assert_eq!((made(&mut world), made(&mut world)), (0, 0), "still, never made again");

    world.bevy_world_mut().get_mut::<Spline>(entity).unwrap().knots[2].position.x = 6.0;
    assert!(made(&mut world) >= 1, "a knot moved");
    assert!((reach(&mut world) - 6.0).abs() < 1e-4);
    assert_eq!(made(&mut world), 0);

    world.bevy_world_mut().get_mut::<Line>(entity).unwrap().along_spline = false;
    made(&mut world);
    world.bevy_world_mut().get_mut::<Spline>(entity).unwrap().knots[2].position.x = 8.0;
    assert_eq!(made(&mut world), 0, "not drawn along it");
    world.bevy_world_mut().get_mut::<Line>(entity).unwrap().along_spline = true;
    assert!(made(&mut world) >= 1);
    assert!((reach(&mut world) - 8.0).abs() < 1e-4);

    world.bevy_world_mut().entity_mut(entity).remove::<Spline>();
    made(&mut world);
    made(&mut world);
    assert!(!shown(&mut world), "its Spline taken away, nothing to draw along");
    world.bevy_world_mut().entity_mut(entity).insert(Spline::default());
    made(&mut world);
    made(&mut world);
    assert!(shown(&mut world), "a Spline put back");
    assert!((reach(&mut world) - 4.0).abs() < 1e-4);
}
