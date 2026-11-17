//! 2D lights: what a light reaches past what casts, which edges cast and which faces are lit; each
//! frame's polygons and their looks, kept while nothing a light meets changes; sprites and Tilemaps
//! casting where they are; how lit a point is through the same shadows; which lights a camera
//! sees; and a camera's phase cut where what it draws turns unlit.

use bevy_camera::visibility::{RenderLayers, Visibility};
use bevy_color::{Color, LinearRgba};
use bevy_ecs::entity::Entity;
use bevy_ecs::system::RunSystemOnce;
use bevy_math::{IVec2, Quat, Vec2, Vec3};
use bevy_sprite::Sprite;
use bevy_transform::components::{GlobalTransform, Transform};

use super::shade::{self, Edge, RAYS};
use super::*;
use crate::sprite::SpriteSize;
use crate::tilemap::{Tile, Tilemap, Tiles};
use crate::world::{AbyssWorld, WorldSetup};

fn world() -> AbyssWorld {
    AbyssWorld::with(&WorldSetup::assets(None)).unwrap()
}

/// Placed at `at`, as Bevy would have placed it.
fn placed(at: Vec3) -> (Transform, GlobalTransform) {
    (Transform::from_translation(at), GlobalTransform::from_translation(at))
}

fn light(world: &mut AbyssWorld, at: Vec2, light: PointLight2D) -> Entity {
    world.bevy_world_mut().spawn((light, placed(at.extend(0.0)))).id()
}

fn global(world: &mut AbyssWorld, intensity: f32) -> Entity {
    world.bevy_world_mut().spawn(GlobalLight2D { color: Color::WHITE, intensity }).id()
}

/// A sprite `size` across with its middle at `at`, casting its rectangle.
fn crate_at(world: &mut AbyssWorld, at: Vec2, size: Vec2) -> Entity {
    world
        .bevy_world_mut()
        .spawn((
            Sprite::default(),
            SpriteSize { size: Some(size) },
            ShadowCaster2D { shape: ShadowShape::Rectangle },
            placed(at.extend(0.0)),
        ))
        .id()
}

/// A Tilemap of unit tiles, the cells `rows` mark with `#` solid, its bottom row at its origin.
fn tilemap(world: &mut AbyssWorld, rows: &[&str], at: Transform, casts: bool) -> Entity {
    let mut tiles = Tiles::default();
    let top = rows.len() as i32 - 1;
    for (row, line) in rows.iter().enumerate() {
        for (column, mark) in line.chars().enumerate() {
            if mark == '#' {
                tiles.set(IVec2::new(column as i32, top - row as i32), Some(Tile::of(1)));
            }
        }
    }

    let tilemap = Tilemap { tile_size: Vec2::ONE, tiles: tiles.write(), ..Tilemap::default() };
    let mut entity = world.bevy_world_mut().spawn((tilemap, at, GlobalTransform::from(at)));
    if casts {
        entity.insert(ShadowCaster2D::default());
    }
    entity.id()
}

/// This frame's lights, worked out.
fn lit(world: &mut AbyssWorld) -> LitFrame {
    let bevy = world.bevy_world_mut();
    bevy.init_resource::<LitFrame>();
    bevy.init_resource::<KeptLights>();
    bevy.run_system_once(light_frame).unwrap();
    bevy.resource::<LitFrame>().clone()
}

/// The sides of a box from `low` to `high`, anticlockwise, what it is made of on their left.
fn boxed(low: Vec2, high: Vec2) -> Vec<Edge> {
    let corners = [low, Vec2::new(high.x, low.y), high, Vec2::new(low.x, high.y)];
    (0..4).map(|at| Edge::side(corners[at], corners[(at + 1) % 4])).collect()
}

/// The point of `polygon` that goes most nearly the way `angle` does from `origin`.
fn toward(origin: Vec2, polygon: &[Vec2], angle: f32) -> Vec2 {
    let way = Vec2::from_angle(angle);
    *polygon
        .iter()
        .max_by(|a, b| {
            let along = |point: &Vec2| (*point - origin).normalize_or_zero().dot(way);
            along(a).total_cmp(&along(b))
        })
        .unwrap()
}

fn near(a: f32, b: f32) -> bool {
    (a - b).abs() < 1e-4
}

fn rgb(light: LinearRgba) -> [f32; 3] {
    [light.red, light.green, light.blue]
}

fn gray(light: LinearRgba, value: f32) -> bool {
    rgb(light).iter().all(|&channel| near(channel, value))
}

/// With nothing in the way, a light reaches a circle: a ray every 64th of a turn, going round the
/// way angles do, every one at its reach.
#[test]
fn nothing_in_the_way_reaches_a_circle() {
    let origin = Vec2::new(1.0, 2.0);
    let polygon = shade::reached(origin, 3.0, &[]);
    assert_eq!(polygon.len(), RAYS);
    assert!(polygon.iter().all(|point| near(point.distance(origin), 3.0)));

    let turning =
        |at: usize| (polygon[at] - origin).perp_dot(polygon[(at + 1) % polygon.len()] - origin);
    assert!((0..polygon.len()).all(|at| turning(at) > 0.0), "going round anticlockwise");
}

/// A box casts from its far side as a light sees it: the face turned to the light casts nothing, so
/// it and the box are lit, and a ray through it stops at the face past it; a ray beside it goes on
/// to its reach, and the rays round its near top corner part there — the top casts too, the light
/// under it — one on the box, one past it.
#[test]
fn a_box_casts_from_its_far_side() {
    let light = Vec2::ZERO;
    let sides = boxed(Vec2::new(2.0, -1.0), Vec2::new(3.0, 1.0));
    let casting: Vec<Edge> = sides.iter().copied().filter(|side| side.casts_from(light)).collect();
    assert_eq!(casting.len(), 3);
    assert!(
        !casting.iter().any(|side| side.from.x == 2.0 && side.to.x == 2.0),
        "the face turned to it does not cast"
    );

    let polygon = shade::reached(light, 5.0, &casting);
    assert!(toward(light, &polygon, 0.0).abs_diff_eq(Vec2::new(3.0, 0.0), 1e-4));
    assert!(toward(light, &polygon, std::f32::consts::FRAC_PI_2).abs_diff_eq(Vec2::Y * 5.0, 1e-4));

    // Round the corner at (2, 1): one ray on the box's top, the next at its reach.
    let corner = Vec2::new(2.0, 1.0).to_angle();
    let round: Vec<f32> = polygon
        .iter()
        .filter(|point| ((**point - light).to_angle() - corner).abs() < 1e-3)
        .map(|point| point.distance(light))
        .collect();
    assert!(round.iter().any(|&distance| (distance - Vec2::new(2.0, 1.0).length()).abs() < 1e-3));
    assert!(round.iter().any(|&distance| near(distance, 5.0)), "{round:?}");
}

/// What is behind a caster is hidden from the light; the caster itself, and what is in front of it
/// or beside it, is not.
#[test]
fn what_is_behind_a_caster_is_hidden_and_the_caster_lit() {
    let light = Vec2::ZERO;
    let casting: Vec<Edge> = boxed(Vec2::new(2.0, -1.0), Vec2::new(3.0, 1.0))
        .into_iter()
        .filter(|side| side.casts_from(light))
        .collect();

    assert!(shade::hidden(light, Vec2::new(4.0, 0.0), &casting));
    assert!(shade::hidden(light, Vec2::new(4.0, 1.0), &casting));
    assert!(!shade::hidden(light, Vec2::new(2.5, 0.0), &casting), "the box is lit");
    assert!(!shade::hidden(light, Vec2::new(1.0, 0.0), &casting));
    assert!(!shade::hidden(light, Vec2::new(4.0, 3.0), &casting));
    assert!(!shade::hidden(light, Vec2::new(3.0, 0.0), &casting), "on its far face");
}

/// A line casts from both sides.
#[test]
fn a_line_casts_from_both_sides() {
    let line = Edge::line(Vec2::new(-1.0, 2.0), Vec2::new(1.0, 2.0));
    assert!(line.casts_from(Vec2::ZERO) && line.casts_from(Vec2::new(0.0, 4.0)));
    assert!(shade::hidden(Vec2::ZERO, Vec2::new(0.0, 3.0), &[line]));
    assert!(shade::hidden(Vec2::new(0.0, 4.0), Vec2::new(0.0, 1.0), &[line]));
}

/// Each light shown is its polygons — one for hard shadows and none, twelve for soft, each a share
/// of it — each drawn as triangles round where it is worked out from, with its look: where the
/// light is, its reach, its color times its intensity, linear, its fall-off and its cone. A light
/// hidden, or with no intensity, is none; a Global Light 2D is its light.
#[test]
fn each_light_is_its_polygons_and_its_look() {
    let mut world = world();
    let hard = PointLight2D {
        color: Color::srgb(1.0, 0.5, 0.0),
        intensity: 2.0,
        radius: 3.0,
        inner_radius: 1.0,
        falloff: 1.5,
        ..PointLight2D::default()
    };
    light(&mut world, Vec2::new(1.0, 2.0), hard);
    let soft = PointLight2D { shadows: Shadows2D::Soft { size: 0.5 }, ..PointLight2D::default() };
    light(&mut world, Vec2::new(-10.0, 0.0), soft);
    let hidden = light(&mut world, Vec2::ZERO, PointLight2D::default());
    world.bevy_world_mut().entity_mut(hidden).insert(Visibility::Hidden);
    light(&mut world, Vec2::ZERO, PointLight2D { intensity: 0.0, ..PointLight2D::default() });
    global(&mut world, 0.5);

    let frame = lit(&mut world);
    assert_eq!(frame.lights.len(), 2);
    let mut lights = frame.lights.clone();
    lights.sort_by_key(|(polygons, _)| polygons.len());
    let (hard_polygons, layers) = &lights[0];
    assert_eq!(hard_polygons.len(), 1);
    assert_eq!(*layers, RenderLayers::default());
    assert_eq!(lights[1].0.len(), SOFT_SAMPLES);

    let shine = frame.shines[hard_polygons.start as usize];
    let orange = LinearRgba::from(Color::srgb(1.0, 0.5, 0.0));
    assert_eq!(shine.center, [1.0, 2.0]);
    assert_eq!(shine.reach, [3.0, 1.0]);
    assert_eq!(shine.color, [orange.red * 2.0, orange.green * 2.0, orange.blue * 2.0, 1.5]);
    assert_eq!(shine.cone, [0.0, 1.0, 1.0, -2.0], "all round, its up +Y");
    let corners = &frame.polygons[hard_polygons.start as usize];
    assert_eq!(corners.len(), RAYS * 3, "a triangle a ray");
    assert_eq!(frame.corners[corners.start as usize], [1.0, 2.0], "round where it is");

    let shares: Vec<f32> =
        lights[1].0.clone().map(|polygon| frame.shines[polygon as usize].color[0]).collect();
    assert!(shares.iter().all(|&share| near(share, 1.0 / SOFT_SAMPLES as f32)), "{shares:?}");

    assert_eq!(frame.globals.len(), 1);
    assert!(gray(frame.globals[0].0, 0.5));
}

/// A spot shines about its entity's up, as wide as its angles; what is outside its cone it does not
/// light.
#[test]
fn a_spot_shines_about_its_up() {
    let mut world = world();
    let spot = PointLight2D { outer_angle: 90.0, inner_angle: 60.0, ..PointLight2D::default() };
    let turned = Transform::from_rotation(Quat::from_rotation_z(std::f32::consts::FRAC_PI_2));
    world.bevy_world_mut().spawn((spot, turned, GlobalTransform::from(turned)));

    let frame = lit(&mut world);
    let [x, y, inner, outer] = frame.shines[0].cone;
    assert!(near(x, -1.0) && near(y, 0.0), "turned a quarter, its up is -X");
    assert!(near(inner, 30f32.to_radians().cos()) && near(outer, 45f32.to_radians().cos()));

    let ahead = light_at(world.bevy_world_mut(), Vec2::new(-2.0, 0.0));
    assert!(gray(ahead, 0.5), "half way out, ahead: {ahead:?}");
    assert!(gray(light_at(world.bevy_world_mut(), Vec2::new(2.0, 0.0)), 0.0), "behind");
    assert!(gray(light_at(world.bevy_world_mut(), Vec2::new(0.0, 2.0)), 0.0), "beside");
}

/// What lights a point: the Global Lights together; and each Point Light reaching it, falling off
/// from its inner radius to its radius — none past it — unless a caster is in the way, which is lit
/// itself, and for a soft light a share of it past a caster's edge.
#[test]
fn how_lit_a_point_is() {
    let mut world = world();
    let bevy = world.bevy_world_mut();
    assert_eq!(light_at(bevy, Vec2::ZERO), LinearRgba::BLACK);

    global(&mut world, 0.25);
    assert!(gray(light_at(world.bevy_world_mut(), Vec2::new(30.0, 0.0)), 0.25));

    let torch = light(&mut world, Vec2::ZERO, PointLight2D::default());
    assert!(gray(light_at(world.bevy_world_mut(), Vec2::new(2.0, 0.0)), 0.75), "half way out");
    assert!(gray(light_at(world.bevy_world_mut(), Vec2::new(5.0, 0.0)), 0.25), "past its radius");

    crate_at(&mut world, Vec2::new(1.25, 0.0), Vec2::new(0.5, 1.0));
    let bevy = world.bevy_world_mut();
    assert!(gray(light_at(bevy, Vec2::new(2.0, 0.0)), 0.25), "behind the crate");
    assert!(gray(light_at(bevy, Vec2::new(1.25, 0.0)), 0.25 + (1.0 - 1.25 / 4.0)), "the crate");
    assert!(gray(light_at(bevy, Vec2::new(-2.0, 0.0)), 0.75), "away from it");

    let wide = PointLight2D { inner_radius: 2.0, ..PointLight2D::default() };
    *world.bevy_world_mut().get_mut::<PointLight2D>(torch).unwrap() = wide;
    assert!(gray(light_at(world.bevy_world_mut(), Vec2::new(-1.0, 0.0)), 1.25), "whole inside");
    assert!(gray(light_at(world.bevy_world_mut(), Vec2::new(-3.0, 0.0)), 0.75));

    // Just past the crate's top, in its shadow from the light's middle, but not from all round it.
    let soft = PointLight2D { shadows: Shadows2D::Soft { size: 0.3 }, ..PointLight2D::default() };
    *world.bevy_world_mut().get_mut::<PointLight2D>(torch).unwrap() = soft;
    let edge = light_at(world.bevy_world_mut(), Vec2::new(3.0, 1.0));
    let whole = 0.25 + (1.0 - Vec2::new(3.0, 1.0).length() / 4.0);
    assert!(edge.red > 0.26 && edge.red < whole - 0.01, "a share of {whole}: {edge:?}");
}

/// A Point Light with no shadows shines through every caster: its polygon is its circle.
#[test]
fn no_shadows_shine_through_everything() {
    let mut world = world();
    light(
        &mut world,
        Vec2::ZERO,
        PointLight2D { shadows: Shadows2D::None, ..PointLight2D::default() },
    );
    crate_at(&mut world, Vec2::new(2.0, 0.0), Vec2::ONE);

    let frame = lit(&mut world);
    let corners = frame.polygons[0].clone();
    let points = &frame.corners[corners.start as usize..corners.end as usize];
    assert!(points.chunks(3).all(|triangle| {
        triangle[1..].iter().all(|&corner| near(Vec2::from(corner).length(), 4.0))
    }));
    assert!(gray(light_at(world.bevy_world_mut(), Vec2::new(3.0, 0.0)), 0.25));
}

/// A light keeps the polygons it had while it and what it meets stay as they are, and works them out
/// again as soon as either moves.
#[test]
fn a_light_keeps_its_polygons_while_nothing_it_meets_moves() {
    let mut world = world();
    let torch = light(&mut world, Vec2::ZERO, PointLight2D::default());
    let crate_ = crate_at(&mut world, Vec2::new(2.0, 0.0), Vec2::ONE);
    let first = lit(&mut world);

    // Marked, to see whether it is worked out again.
    let marked = vec![Vec2::ZERO, Vec2::X, Vec2::Y];
    let bevy = world.bevy_world_mut();
    bevy.resource_mut::<KeptLights>().0.get_mut(&torch).unwrap().polygons[0].2 = marked.clone();
    let again = lit(&mut world);
    assert_eq!(again.corners.len(), 9, "kept: {}", again.corners.len());

    let moved = Vec3::new(2.0, 1.5, 0.0);
    world.bevy_world_mut().entity_mut(crate_).insert(placed(moved));
    let after = lit(&mut world);
    assert!(after.corners.len() > 9);
    assert_ne!(after.corners, first.corners, "the crate moved");

    world.bevy_world_mut().entity_mut(torch).insert(placed(Vec3::new(0.0, 1.0, 0.0)));
    let bevy = world.bevy_world_mut();
    bevy.resource_mut::<KeptLights>().0.get_mut(&torch).unwrap().polygons[0].2 = marked;
    assert!(lit(&mut world).corners.len() > 9, "the light moved");
}

/// A sprite casts its rectangle, or the outline of what shows of it — its rectangle where it shows
/// whole — in the world, what it is made of on the left of each edge, mirrored or not; one with no
/// Shadow Caster 2D, or hidden, casts nothing.
#[test]
fn a_sprite_casts_where_it_is() {
    let mut world = world();
    crate_at(&mut world, Vec2::new(5.0, 0.0), Vec2::new(2.0, 1.0));
    let mut found = casters(world.bevy_world_mut());
    assert_eq!(found.len(), 1);
    let caster = found.remove(0);
    assert_eq!(caster.edges.len(), 4);
    assert_eq!((caster.low, caster.high), (Vec2::new(4.0, -0.5), Vec2::new(6.0, 0.5)));
    assert!(caster.holds(Vec2::new(5.0, 0.0)) && !caster.holds(Vec2::new(7.0, 0.0)));
    let turned_to =
        |light: Vec2| caster.edges.iter().filter(|edge| !edge.casts_from(light)).count();
    assert_eq!(turned_to(Vec2::new(0.0, 0.0)), 1, "its left face turned to a light on its left");

    let bevy = world.bevy_world_mut();
    let mirrored = bevy
        .spawn((
            Sprite::default(),
            SpriteSize { size: Some(Vec2::ONE) },
            ShadowCaster2D { shape: ShadowShape::Outline },
            Transform::from_scale(Vec3::new(-1.0, 1.0, 1.0)),
            GlobalTransform::from_scale(Vec3::new(-1.0, 1.0, 1.0)),
        ))
        .id();
    let outline = casters(bevy).into_iter().find(|caster| caster.low.x < 1.0).unwrap();
    assert_eq!(outline.edges.len(), 4, "an outline showing whole is its rectangle");
    let turned: Vec<&Edge> =
        outline.edges.iter().filter(|edge| !edge.casts_from(Vec2::new(-3.0, 0.0))).collect();
    assert_eq!(turned.len(), 1);
    assert!(turned[0].from.x == -0.5 && turned[0].to.x == -0.5, "its face toward the light");
    assert!(outline.holds(Vec2::ZERO), "mirrored, still round what it is made of");

    bevy.entity_mut(mirrored).insert(Visibility::Hidden);
    assert_eq!(casters(bevy).len(), 1, "hidden");
    bevy.spawn((Sprite::default(), SpriteSize { size: Some(Vec2::ONE) }, placed(Vec3::ZERO)));
    assert_eq!(casters(bevy).len(), 1, "no Shadow Caster 2D");
}

/// A Tilemap with a Shadow Caster 2D casts its solid tiles' outline where it is, what it is made of
/// on the left, mirrored or not; one without casts nothing.
#[test]
fn a_tilemap_casts_its_solid_tiles_where_it_is() {
    let mut world = world();
    tilemap(&mut world, &["##"], Transform::from_xyz(10.0, 0.0, 0.0), true);
    tilemap(&mut world, &["###"], Transform::from_xyz(-10.0, 0.0, 0.0), false);
    let casters = casters(world.bevy_world_mut());
    assert_eq!(casters.len(), 1);
    let corners: Vec<Vec2> = casters[0].edges.iter().map(|edge| edge.from).collect();
    assert_eq!(
        corners,
        [Vec2::new(10.0, 0.0), Vec2::new(12.0, 0.0), Vec2::new(12.0, 1.0), Vec2::new(10.0, 1.0)]
    );

    let mut world = self::world();
    let mirrored = Transform::from_scale(Vec3::new(-1.0, 1.0, 1.0));
    tilemap(&mut world, &["##"], mirrored, true);
    let casters = super::casters(world.bevy_world_mut());
    let light = Vec2::new(-5.0, 0.5);
    let turned: Vec<&Edge> =
        casters[0].edges.iter().filter(|edge| !edge.casts_from(light)).collect();
    assert_eq!(turned.len(), 1);
    assert!(turned[0].from.x == -2.0 && turned[0].to.x == -2.0, "its face toward the light");
    assert!(casters[0].holds(Vec2::new(-1.0, 0.5)));
}

/// A light inside a sprite that casts — a lantern carried — is not shadowed by it; one inside a
/// Tilemap's solid tiles lights only them.
#[test]
fn a_lantern_carried_shines_out_and_a_light_in_a_wall_lights_only_it() {
    let mut world = world();
    crate_at(&mut world, Vec2::ZERO, Vec2::ONE);
    light(&mut world, Vec2::ZERO, PointLight2D::default());
    assert!(gray(light_at(world.bevy_world_mut(), Vec2::new(2.0, 0.0)), 0.5));

    let mut world = self::world();
    tilemap(&mut world, &["###", "###", "###"], Transform::from_xyz(10.0, 0.0, 0.0), true);
    light(&mut world, Vec2::new(11.5, 1.5), PointLight2D::default());
    assert!(gray(light_at(world.bevy_world_mut(), Vec2::new(14.0, 1.5)), 0.0), "outside it");
    assert!(light_at(world.bevy_world_mut(), Vec2::new(12.5, 1.5)).red > 0.5, "inside it");
}

/// A camera sees the lights on a layer it draws, and starts from its Global Lights together; one
/// that sees none is not lit.
#[test]
fn a_camera_sees_the_lights_on_its_layers() {
    let other = RenderLayers::layer(5);
    let frame = LitFrame {
        lights: vec![(0..1, RenderLayers::default()), (1..3, other.clone())],
        globals: vec![
            (LinearRgba::rgb(0.2, 0.2, 0.2), RenderLayers::default()),
            (LinearRgba::rgb(0.3, 0.1, 0.0), other.clone()),
        ],
        ..LitFrame::default()
    };

    let (polygons, ambient) = draw::seen_by(&frame, &RenderLayers::default()).unwrap();
    assert_eq!((polygons, rgb(ambient)), (vec![0], [0.2, 0.2, 0.2]));
    let (polygons, ambient) = draw::seen_by(&frame, &other).unwrap();
    assert_eq!((polygons, rgb(ambient)), (vec![1, 2], [0.3, 0.1, 0.0]));
    let both = RenderLayers::from_layers(&[0, 5]);
    let (polygons, ambient) = draw::seen_by(&frame, &both).unwrap();
    assert_eq!(polygons, [0, 1, 2]);
    assert!(near(ambient.red, 0.5) && near(ambient.green, 0.3) && near(ambient.blue, 0.2));
    assert!(draw::seen_by(&frame, &RenderLayers::layer(7)).is_none());
    assert!(draw::seen_by(&LitFrame::default(), &RenderLayers::default()).is_none());
}

/// A camera's phase is cut where what it draws turns from unlit to lit and back, into runs in its
/// order: an item that draws and batches nothing before each run after the first, gone next frame,
/// and nothing cut where everything is lit. The first run is lit: an empty one before what is unlit
/// where that comes first, so the clear color is lit whatever the camera sees first.
#[test]
fn a_phase_is_cut_where_it_turns_unlit() {
    use bevy_core_pipeline::core_2d::Transparent2d;
    use bevy_math::FloatOrd;
    use bevy_platform::collections::HashSet;
    use bevy_render::render_phase::{
        DrawFunctionId, PhaseItem, PhaseItemExtraIndex, SortedRenderPhase,
    };
    use bevy_render::render_resource::CachedRenderPipelineId;
    use bevy_render::sync_world::MainEntity;

    let mut entities = bevy_ecs::world::World::new();
    let drawn: Vec<Entity> = (0..6).map(|_| entities.spawn_empty().id()).collect();
    let starts: Vec<Entity> = (0..3).map(|_| entities.spawn_empty().id()).collect();
    let phase_of = |drawn: &[Entity]| {
        let mut phase = SortedRenderPhase::<Transparent2d>::default();
        for &entity in drawn {
            phase.add_retained(Transparent2d {
                sort_key: FloatOrd(0.0),
                entity: (entity, MainEntity::from(entity)),
                pipeline: CachedRenderPipelineId::INVALID,
                draw_function: DrawFunctionId(0),
                batch_range: 0..1,
                extracted_index: 0,
                extra_index: PhaseItemExtraIndex::None,
                indexed: false,
            });
        }
        phase
    };

    // A background unlit under the level, then a sign that glows over it: the light laid over the
    // clear color first, in an empty run.
    let unlit: HashSet<MainEntity> =
        [drawn[0], drawn[1], drawn[5]].into_iter().map(MainEntity::from).collect();
    let mut phase = phase_of(&drawn);
    let runs = draw::cut(&mut phase, &unlit, DrawFunctionId(7), |index| starts[index]).unwrap();
    assert_eq!(
        runs,
        [
            draw::Run { items: 0..0, lit: true },
            draw::Run { items: 0..3, lit: false },
            draw::Run { items: 3..7, lit: true },
            draw::Run { items: 7..9, lit: false },
        ]
    );
    let order: Vec<Entity> = phase.items.values().map(PhaseItem::entity).collect();
    assert_eq!(
        order,
        [
            starts[0], drawn[0], drawn[1], starts[1], drawn[2], drawn[3], drawn[4], starts[2],
            drawn[5]
        ]
    );
    for at in [0, 3, 7] {
        let start = &phase.items[at];
        assert!(start.batch_range.is_empty() && start.extracted_index == usize::MAX);
        assert_eq!(start.draw_function, DrawFunctionId(7));
    }
    assert_eq!(phase.transient_items.len(), 3);

    // The level first, the sign after it: no empty run.
    let sign: HashSet<MainEntity> = [MainEntity::from(drawn[5])].into_iter().collect();
    let mut phase = phase_of(&drawn);
    let runs = draw::cut(&mut phase, &sign, DrawFunctionId(7), |index| starts[index]).unwrap();
    assert_eq!(runs, [draw::Run { items: 0..5, lit: true }, draw::Run { items: 5..7, lit: false }]);

    // Everything unlit is one run after the empty lit one, and everything lit none, its phase as it
    // was.
    let all: HashSet<MainEntity> = drawn.iter().copied().map(MainEntity::from).collect();
    let mut phase = phase_of(&drawn);
    let runs = draw::cut(&mut phase, &all, DrawFunctionId(7), |index| starts[index]).unwrap();
    assert_eq!(runs, [draw::Run { items: 0..0, lit: true }, draw::Run { items: 0..7, lit: false }]);
    let mut phase = phase_of(&drawn);
    assert!(
        draw::cut(&mut phase, &HashSet::default(), DrawFunctionId(7), |_| unreachable!()).is_none()
    );
    assert_eq!(phase.items.len(), 6);
}

/// The five are offered, and start as they should: a white light four units round with hard
/// shadows, a global light showing what is drawn as drawn, a caster's outline, and an image's Pixels
/// Per Unit.
#[test]
fn the_lights_are_offered_and_start_as_they_should() {
    let world = world();
    let offered = world.addable_components().unwrap();
    for name in ["PointLight2D", "GlobalLight2D", "ShadowCaster2D", "PixelPerfectCamera", "Unlit2D"]
    {
        assert!(offered.iter().any(|(offered, _)| offered == name), "{name}");
    }

    let light = PointLight2D::default();
    assert_eq!((light.radius, light.intensity, light.shadows), (4.0, 1.0, Shadows2D::Hard));
    assert_eq!((light.outer_angle, light.inner_angle), (360.0, 360.0));
    assert_eq!(GlobalLight2D::default().intensity, 1.0);
    assert_eq!(ShadowCaster2D::default().shape, ShadowShape::Outline);
    assert_eq!(PixelPerfectCamera::default().pixels_per_unit, crate::sprite::PIXELS_PER_UNIT);
}

/// The lights' shader composes and is WGSL naga takes, every way it is specialized — in HDR or not,
/// blended in sRGB, Oklab or linear light, its picture whole or halved — given a view with what it
/// reads of Bevy's in place of it.
#[test]
fn the_lights_shader_is_valid() {
    use crate::shading::composed::{composed, module};
    let view = "struct View { clip_from_world: mat4x4<f32>, world_from_clip: mat4x4<f32>, viewport: vec4<f32> }";
    let specialized = |defs: &[&str]| -> String {
        let lights = module("abyss_core", &["lights_2d"]);
        composed(
            &lights,
            &[(lights.clone(), draw::SHADER_SOURCE), (module("bevy_render", &["view"]), view)],
            defs,
            "",
        )
    };

    for defs in [
        &[][..],
        &["LIGHTS_HDR"],
        &["LIGHTS_SRGB"],
        &["LIGHTS_HDR", "LIGHTS_OKLAB"],
        &["LIGHTS_HALVED"],
        &["LIGHTS_HALVED", "LIGHTS_SRGB"],
    ] {
        let source = specialized(defs);
        let module = naga::front::wgsl::parse_str(&source)
            .unwrap_or_else(|error| panic!("{defs:?}: {}", error.emit_to_string(&source)));
        naga::valid::Validator::new(
            naga::valid::ValidationFlags::all(),
            naga::valid::Capabilities::empty(),
        )
        .validate(&module)
        .unwrap_or_else(|error| panic!("{defs:?}: {error:?}"));
        for entry in
            ["light_vertex", "light_fragment", "over_vertex", "over_fragment", "laid_fragment"]
        {
            assert!(module.entry_points.iter().any(|point| point.name == entry), "{entry}");
        }
    }
}
