use bevy_math::{Affine3A, Vec3, Vec4};
use bevy_mesh::VertexAttributeValues;

use super::*;
use crate::particles::simulate::Particle;
use crate::particles::{ParticleCurve, ParticleKey, ParticleNumber, ParticleSpace};

/// A particle at `position`, a unit across, white, a second into its life of four, known by `id`.
fn particle(id: u64, position: Vec3) -> Particle {
    Particle {
        position,
        velocity: Vec3::ZERO,
        age: 1.0,
        lifetime: 4.0,
        size: Vec3::ONE,
        rotation: Vec3::ZERO,
        color: Vec4::ONE,
        gravity: 0.0,
        start_size: Vec3::ONE,
        start_color: Vec4::ONE,
        roll: 0.5,
        moving: Vec3::ZERO,
        id,
    }
}

/// From 1 at its start to 0 at its end, in a straight line.
fn falling() -> ParticleNumber {
    let key = |time, value| ParticleKey {
        mode: crate::particles::ParticleKeyMode::Linear,
        ..ParticleKey::at(time, value)
    };
    ParticleNumber::Curve(ParticleCurve { keys: vec![key(0.0, 1.0), key(1.0, 0.0)] })
}

/// A trail has a point each time its particle has gone Minimum Vertex Distance from the last, its
/// head where the particle is; each point lasts its Lifetime of the particle's life, a quarter of four
/// seconds here, and goes once it has.
#[test]
fn a_trail_has_a_point_each_distance_its_particle_goes_each_lasting_its_lifetime() {
    let settings = ParticleTrails { minimum_vertex_distance: 0.25, ..ParticleTrails::default() };
    let mut trails = Vec::new();
    for frame in 0..10 {
        let at = Vec3::new(frame as f32 * 0.1, 0.0, 0.0);
        follow(&mut trails, &[particle(7, at)], &settings, frame as f32 * 0.1);
    }

    let trail = trails.first().unwrap();
    assert_eq!((trail.id, trail.lasts, trail.alive), (7, 1.0, true));
    let xs: Vec<f32> = trail.points.iter().map(|point| point.position.x).collect();
    assert_eq!(xs.len(), 4, "{xs:?}");
    assert!(xs.windows(2).all(|pair| pair[1] - pair[0] >= 0.25 - 1e-5), "{xs:?}");
    assert!(trail.head.abs_diff_eq(Vec3::new(0.9, 0.0, 0.0), 1e-5));

    // Standing still for a second and a half, its points go as they last out.
    for frame in 10..25 {
        follow(
            &mut trails,
            &[particle(7, Vec3::new(0.9, 0.0, 0.0))],
            &settings,
            frame as f32 * 0.1,
        );
    }
    let left: Vec<f32> = trails[0].points.iter().map(|point| point.position.x).collect();
    assert_eq!(left.len(), 1, "the last only, where it stands: {left:?}");
}

/// A trail goes as its particle dies; without Die with Particles it fades out instead, its head
/// where it was last, until its last point has lasted out. Trails stay in order of their particles.
#[test]
fn a_trail_dies_with_its_particle_or_fades_out_after_it() {
    let dying = ParticleTrails { minimum_vertex_distance: 0.0, ..ParticleTrails::default() };
    let fading = ParticleTrails { die_with_particles: false, ..dying.clone() };
    for (settings, kept) in [(&dying, false), (&fading, true)] {
        let mut trails = Vec::new();
        let both = [particle(1, Vec3::ZERO), particle(2, Vec3::X)];
        follow(&mut trails, &both, settings, 0.0);
        follow(&mut trails, &[particle(1, Vec3::Y), particle(2, Vec3::X + Vec3::Y)], settings, 0.1);
        follow(&mut trails, &[particle(2, Vec3::X * 2.0)], settings, 0.2);
        assert_eq!(
            trails.iter().map(|trail| trail.id).collect::<Vec<_>>(),
            if kept { vec![1, 2] } else { vec![2] }
        );
        if kept {
            assert!(!trails[0].alive && trails[0].head == Vec3::Y);
            follow(&mut trails, &[particle(2, Vec3::X * 2.0)], settings, 5.0);
            assert_eq!(
                trails.iter().map(|trail| trail.id).collect::<Vec<_>>(),
                vec![2],
                "faded out"
            );
        }
    }
}

/// Ratio is the share of particles that leave a trail, each by a lot of its own: about half of a
/// thousand at a half, every one at one, none at nought.
#[test]
fn ratio_is_the_share_of_particles_that_leave_a_trail() {
    let half = (0..1000).filter(|&id| leaves_trail(id, 0.5)).count();
    assert!((420..=580).contains(&half), "{half}");
    assert!((0..1000).all(|id| leaves_trail(id, 1.0)));
    assert!(!(0..1000).any(|id| leaves_trail(id, 0.0)));

    let settings = ParticleTrails { ratio: 0.0, ..ParticleTrails::default() };
    let mut trails = Vec::new();
    follow(&mut trails, &[particle(3, Vec3::ZERO)], &settings, 0.0);
    assert!(trails.is_empty());
}

/// A trail's ribbon goes from its head, where its particle is, back along its points: as wide as its
/// particle times Width over Trail along it, its color the particle's times Color over Trail; and in
/// the world where its particles are in the emitter's space.
#[test]
fn a_trails_ribbon_goes_from_its_particle_back_along_where_it_has_been() {
    let settings = ParticleTrails {
        minimum_vertex_distance: 0.0,
        width_over_trail: falling(),
        ..ParticleTrails::default()
    };
    let mut trails = Vec::new();
    for step in 0..3 {
        let mut moving = particle(1, Vec3::new(step as f32, 0.0, 0.0));
        moving.size = Vec3::splat(2.0);
        moving.color = Vec4::new(1.0, 0.5, 0.25, 1.0);
        follow(&mut trails, &[moving], &settings, step as f32 * 0.1);
    }

    let moved = Affine3A::from_translation(Vec3::new(0.0, 10.0, 0.0));
    let made = ribbons(&settings, &[], &trails, ParticleSpace::Local, &moved);
    let ribbon = made.first().unwrap();
    let xs: Vec<f32> = ribbon.iter().map(|point| point.position.x).collect();
    assert_eq!(xs, vec![2.0, 1.0, 0.0], "its head first");
    assert!(ribbon.iter().all(|point| point.position.y == 10.0), "in the world");
    let widths: Vec<f32> = ribbon.iter().map(|point| point.width).collect();
    assert!(
        widths.iter().zip([2.0, 1.0, 0.0]).all(|(width, want)| (width - want).abs() < 1e-4),
        "{widths:?}"
    );
    assert!(ribbon[0].color.abs_diff_eq(Vec4::new(1.0, 0.5, 0.25, 1.0), 1e-5));

    let plain =
        ParticleTrails { size_affects_width: false, inherit_particle_color: false, ..settings };
    let ribbon = &ribbons(&plain, &[], &trails, ParticleSpace::World, &Affine3A::IDENTITY)[0];
    assert!((ribbon[0].width - 1.0).abs() < 1e-5 && ribbon[0].color == Vec4::ONE);
}

/// In Ribbon mode the ribbons go through the particles from the newest to the oldest, each particle
/// on one of Ribbon Count in turn; one with fewer than two particles is none.
#[test]
fn ribbon_mode_goes_through_the_particles_newest_first() {
    let settings = ParticleTrails { mode: TrailMode::Ribbon, ..ParticleTrails::default() };
    let particles: Vec<Particle> =
        (0..5).map(|id| particle(id, Vec3::new(id as f32, 0.0, 0.0))).collect();
    let one = ribbons(&settings, &particles, &[], ParticleSpace::World, &Affine3A::IDENTITY);
    assert_eq!(one.len(), 1);
    let xs: Vec<f32> = one[0].iter().map(|point| point.position.x).collect();
    assert_eq!(xs, vec![4.0, 3.0, 2.0, 1.0, 0.0]);

    let two = ParticleTrails { ribbon_count: 2, ..settings.clone() };
    let split = ribbons(&two, &particles, &[], ParticleSpace::World, &Affine3A::IDENTITY);
    let xs: Vec<Vec<f32>> =
        split.iter().map(|ribbon| ribbon.iter().map(|point| point.position.x).collect()).collect();
    assert_eq!(xs, vec![vec![4.0, 2.0, 0.0], vec![3.0, 1.0]]);
    assert!(
        ribbons(&settings, &particles[..1], &[], ParticleSpace::World, &Affine3A::IDENTITY)
            .is_empty()
    );
}

/// A ribbon's mesh in 3D has two points for each of the ribbon's, both where it is, their sides half
/// its width either way for the shader to turn across the way it goes, drawn as a ribbon; and two
/// triangles between each two, facing whoever looks. Its texture is stretched from its head to its
/// tail, or tiled once every Tile Length. Flat, its sides are laid in the XY plane across its way.
#[test]
fn a_ribbons_mesh_has_its_sides_said_apart_and_its_texture_along_it() {
    let ribbon = vec![
        RibbonPoint { position: Vec3::new(4.0, 0.0, 0.0), width: 2.0, color: Vec4::ONE },
        RibbonPoint { position: Vec3::new(2.0, 0.0, 0.0), width: 1.0, color: Vec4::ONE },
        RibbonPoint { position: Vec3::ZERO, width: 1.0, color: Vec4::ONE },
    ];
    let stretched = ParticleTrails::default();
    let mesh = ribbon_mesh(
        std::slice::from_ref(&ribbon),
        Vec3::new(1.0, 0.0, 0.0),
        RibbonFacing::Camera,
        (&stretched).into(),
        RibbonShape::default(),
    );
    let Some(VertexAttributeValues::Float32x3(positions)) =
        mesh.attribute(Mesh::ATTRIBUTE_POSITION)
    else {
        panic!("positions");
    };
    assert_eq!(positions.len(), 6);
    assert_eq!(
        (positions[0], positions[1]),
        ([3.0, 0.0, 0.0], [3.0, 0.0, 0.0]),
        "from where the mesh stands"
    );
    let Some(VertexAttributeValues::Float32x2(sides)) =
        mesh.attribute(crate::particles::draw::CORNER)
    else {
        panic!("sides");
    };
    assert_eq!((sides[0], sides[1], sides[2]), ([-1.0, 0.0], [1.0, 0.0], [-0.5, 0.0]));
    let Some(VertexAttributeValues::Float32x4(drawn)) =
        mesh.attribute(crate::particles::draw::DRAWING)
    else {
        panic!("drawing");
    };
    assert!(drawn.iter().all(|drawing| drawing[0] == RIBBON_DRAWING));
    let Some(VertexAttributeValues::Float32x3(ways)) =
        mesh.attribute(crate::particles::draw::MOVING)
    else {
        panic!("ways");
    };
    assert!(ways.iter().all(|way| *way == [1.0, 0.0, 0.0]), "toward its head: {ways:?}");
    let Some(VertexAttributeValues::Float32x2(uvs)) = mesh.attribute(Mesh::ATTRIBUTE_UV_0) else {
        panic!("uvs");
    };
    assert_eq!(uvs.iter().step_by(2).map(|uv| uv[0]).collect::<Vec<_>>(), vec![0.0, 0.5, 1.0]);
    assert_eq!((uvs[0][1], uvs[1][1]), (0.0, 1.0));
    let Some(bevy_mesh::Indices::U32(indices)) = mesh.indices() else {
        panic!("indices");
    };
    assert_eq!(indices.len(), 12, "two triangles between each two points");
    assert_eq!(&indices[..6], &[0, 3, 1, 0, 2, 3]);

    let tiled = ParticleTrails {
        texture_mode: TrailTextureMode::Tile,
        tile_length: 0.5,
        ..stretched.clone()
    };
    let mesh = ribbon_mesh(
        std::slice::from_ref(&ribbon),
        Vec3::ZERO,
        RibbonFacing::Camera,
        (&tiled).into(),
        RibbonShape::default(),
    );
    let Some(VertexAttributeValues::Float32x2(uvs)) = mesh.attribute(Mesh::ATTRIBUTE_UV_0) else {
        panic!("uvs");
    };
    assert_eq!(
        uvs.iter().step_by(2).map(|uv| uv[0]).collect::<Vec<_>>(),
        vec![0.0, 4.0, 8.0],
        "once every half unit"
    );

    let mesh = ribbon_mesh(
        std::slice::from_ref(&ribbon),
        Vec3::ZERO,
        RibbonFacing::Flat,
        (&stretched).into(),
        RibbonShape::default(),
    );
    assert!(mesh.attribute(crate::particles::draw::CORNER).is_none());
    let Some(VertexAttributeValues::Float32x3(positions)) =
        mesh.attribute(Mesh::ATTRIBUTE_POSITION)
    else {
        panic!("positions");
    };
    assert_eq!(
        (positions[0], positions[1]),
        ([4.0, 1.0, 0.0], [4.0, -1.0, 0.0]),
        "its left, then its right, going +X"
    );
}

/// A trail's texture is its own, the soft streak until given one, or the particles'; its material
/// none, the particles', or its own; each kept among the emitter's choices, and read back as written.
#[test]
fn a_trails_texture_and_material_are_choices_of_the_emitters() {
    use crate::world::{AbyssWorld, WorldSetup};

    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let (component, ..) = world.component_lookup("ParticleEmitter").unwrap();
    let choices = world.component_choices(component).unwrap();
    for path in [TRAIL_TEXTURE_CHOICE, TRAIL_MATERIAL_CHOICE] {
        assert_eq!(choices.iter().filter(|choice| choice.path == path).count(), 1, "{path}");
    }

    let entity = world.bevy_world_mut().spawn(ParticleEmitter::default()).id();
    let bits = entity.to_bits();
    let read = |world: &AbyssWorld, path: &str| {
        let read = world.read_choices(bits, component).unwrap();
        read.iter().find(|(at, _)| at == path).map(|(_, json)| json.clone())
    };
    let emitter =
        |world: &AbyssWorld| world.bevy_world().get::<ParticleEmitter>(entity).unwrap().clone();
    assert_eq!(read(&world, TRAIL_TEXTURE_CHOICE).as_deref(), Some("null"), "the soft streak");
    assert_eq!(read(&world, TRAIL_MATERIAL_CHOICE).as_deref(), Some("null"));
    assert_eq!(texture_of(&emitter(&world)), SOFT_STREAK);

    world.write_choice(bits, component, TRAIL_TEXTURE_CHOICE, r#"{"same":true}"#).unwrap();
    world.write_choice(bits, component, TRAIL_MATERIAL_CHOICE, r#"{"same":true}"#).unwrap();
    assert_eq!(read(&world, TRAIL_TEXTURE_CHOICE).as_deref(), Some(r#"{"same":true}"#));
    assert_eq!(read(&world, TRAIL_MATERIAL_CHOICE).as_deref(), Some(r#"{"same":true}"#));
    let same = emitter(&world);
    assert_eq!(
        (texture_of(&same), TrailMaterial::of(&same)),
        (same.texture.clone(), same.material.clone())
    );

    world.write_choice(bits, component, TRAIL_TEXTURE_CHOICE, r#"{"shape":"Circle"}"#).unwrap();
    assert_eq!(read(&world, TRAIL_TEXTURE_CHOICE).as_deref(), Some(r#"{"shape":"Circle"}"#));
    let shaped = emitter(&world);
    assert!(texture_of(&shaped) != SOFT_STREAK && texture_of(&shaped) != shaped.texture);

    let other = world.bevy_world_mut().spawn(ParticleEmitter::default()).id();
    assert!(!same_trail_texture(world.bevy_world(), entity, other));
    assert!(!same_trail_material(world.bevy_world(), entity, other));
    world.write_choice(bits, component, TRAIL_TEXTURE_CHOICE, "null").unwrap();
    world.write_choice(bits, component, TRAIL_MATERIAL_CHOICE, "null").unwrap();
    assert!(same_trail_texture(world.bevy_world(), entity, other));
    assert!(same_trail_material(world.bevy_world(), entity, other));
    assert!(world.write_choice(bits, component, TRAIL_TEXTURE_CHOICE, "7").is_err());
    assert!(world.write_choice(bits, component, TRAIL_MATERIAL_CHOICE, "7").is_err());
}

/// [`SOFT_STREAK`] is opaque along its middle and clear at its edges, the same all along it.
#[test]
fn the_soft_streak_is_opaque_along_its_middle() {
    let streak = soft_streak();
    let data = streak.data.as_ref().unwrap();
    let (along, across) = (streak.width() as usize, streak.height() as usize);
    let alpha = |x: usize, y: usize| data[((y * along) + x) * 4 + 3];
    assert!(alpha(0, across / 2) > 240 && alpha(along - 1, across / 2) > 240);
    assert!(alpha(0, 0) < 10 && alpha(0, across - 1) < 10);
}

/// With Size Affects Lifetime a trail's points last longer on a bigger particle: its Lifetime times
/// the particle's size, twice as long on one two units across.
#[test]
fn size_affects_lifetime_makes_a_bigger_particles_trail_last_longer() {
    let settings = ParticleTrails { size_affects_lifetime: true, ..ParticleTrails::default() };
    let mut big = particle(1, Vec3::ZERO);
    big.size = Vec3::splat(2.0);
    let mut trails = Vec::new();
    follow(&mut trails, &[big], &settings, 0.0);
    assert!((trails[0].lasts - 2.0).abs() < 1e-5, "{}", trails[0].lasts);
}

/// A trail's ribbon begins where its particle is now, though it has not gone far enough from its
/// last point for another; and its color follows Color over Lifetime at its particle's life.
#[test]
fn a_trails_ribbon_begins_at_its_particle_and_colors_over_its_life() {
    use bevy_color::Color;

    let settings = ParticleTrails {
        minimum_vertex_distance: 10.0,
        color_over_lifetime: crate::particles::ParticleColor::Constant(Color::linear_rgba(
            0.5, 0.5, 0.5, 1.0,
        )),
        ..ParticleTrails::default()
    };
    let mut trails = Vec::new();
    for step in 0..3 {
        follow(&mut trails, &[particle(1, Vec3::new(step as f32, 0.0, 0.0))], &settings, 0.0);
    }
    assert_eq!(trails[0].points.len(), 1, "never far enough for another");

    let made = ribbons(&settings, &[], &trails, ParticleSpace::World, &Affine3A::IDENTITY);
    let xs: Vec<f32> = made[0].iter().map(|point| point.position.x).collect();
    assert_eq!(xs, vec![2.0, 0.0], "from where the particle is, back to its point");
    assert!(made[0][0].color.abs_diff_eq(Vec4::new(0.5, 0.5, 0.5, 1.0), 1e-5));
}

/// A trail drawn with the particles' material is drawn with what they are; one of its own with
/// that; none with nothing, its texture then saying.
#[test]
fn a_trails_material_is_its_own_or_the_particles() {
    let drawn = EmitterMaterial::Standard(bevy_asset::Handle::default());
    let emitter = ParticleEmitter {
        material: drawn.clone(),
        trail_material: TrailMaterial::SameAsParticles,
        ..ParticleEmitter::default()
    };
    assert_eq!(TrailMaterial::of(&emitter), drawn);
    let own = ParticleEmitter { trail_material: TrailMaterial::None, ..emitter.clone() };
    assert_eq!(TrailMaterial::of(&own), EmitterMaterial::None);
    let shaded = ParticleEmitter {
        trail_material: TrailMaterial::Shaded(bevy_asset::Handle::default()),
        ..emitter
    };
    assert_eq!(TrailMaterial::of(&shaded), EmitterMaterial::Shaded(bevy_asset::Handle::default()));
}
