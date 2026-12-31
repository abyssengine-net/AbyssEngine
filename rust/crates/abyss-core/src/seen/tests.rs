use bevy_asset::{Handle, RenderAssetUsages};
use bevy_camera::visibility::Visibility;
use bevy_ecs::entity_disabling::Disabled;
use bevy_ecs::hierarchy::ChildOf;
use bevy_math::Quat;
use bevy_mesh::{Indices, PrimitiveTopology};
use bevy_render::render_resource::Face;
use bevy_transform::components::Transform;

use core::f32::consts::FRAC_PI_4;

use bevy_pbr::StandardMaterial;

use super::*;
use crate::primitive::Primitive;
use crate::render::EngineCamera;
use crate::surface::surface;

/// A world with meshes and materials to hold, and nothing else: no renderer, no camera.
fn world() -> World {
    let mut world = World::new();
    world.insert_resource(Assets::<Mesh>::default());
    world.insert_resource(Assets::<SurfaceMaterial>::default());
    world
}

fn mesh(world: &mut World, mesh: Mesh) -> Handle<Mesh> {
    world.resource_mut::<Assets<Mesh>>().add(mesh)
}

/// An entity drawing `primitive` where `transform` puts it, with Bevy's default material, which
/// draws the front alone.
fn put(world: &mut World, primitive: Primitive, transform: Transform) -> Entity {
    put_drawn(world, primitive, transform, Some(Face::Back))
}

/// The same, drawn with a material that culls `cull`.
fn put_drawn(
    world: &mut World,
    primitive: Primitive,
    transform: Transform,
    cull: Option<Face>,
) -> Entity {
    let handle = mesh(world, primitive.mesh());
    let material = world
        .resource_mut::<Assets<SurfaceMaterial>>()
        .add(surface(StandardMaterial { cull_mode: cull, ..StandardMaterial::default() }, false));
    world.spawn((Mesh3d(handle), MeshMaterial3d(material), GlobalTransform::from(transform))).id()
}

fn at(x: f32, y: f32, z: f32) -> Transform {
    Transform::from_xyz(x, y, z)
}

/// Bevy's default perspective, at the origin looking along `-Z`, into a view 200 by 200.
fn ahead() -> Lens {
    Lens {
        position: [0.0; 3],
        rotation: Quat::IDENTITY.to_array(),
        fov: core::f32::consts::FRAC_PI_4,
        near: 0.1,
        width: 200.0,
        height: 200.0,
        half_height: 0.0,
    }
}

/// How far a front face `half` units across each way, `depth` in front of the lens, reaches across
/// the 200-pixel view from its middle: Bevy's default field of view is a quarter of a turn.
fn reach(half: f32, depth: f32) -> f32 {
    half / (depth * (core::f32::consts::FRAC_PI_8).tan()) * 100.0
}

/// What is seen in the rectangle from `from` to `to`, through [`ahead`].
fn seen(world: &mut World, from: (f32, f32), to: (f32, f32)) -> Vec<Entity> {
    let mut seen: Vec<Entity> =
        seen_in(world, &ahead(), Vec2::new(from.0, from.1), Vec2::new(to.0, to.1))
            .into_iter()
            .map(Entity::from_bits)
            .collect();
    seen.sort();
    seen
}

/// A cube ahead is seen by a rectangle over the square it makes on the screen, by one over a sliver
/// of it, and by one round all of it; not by one beside it.
#[test]
fn what_a_rectangle_covers_any_of_is_seen() {
    let mut world = world();
    let cube = put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));
    let edge = 100.0 + reach(0.5, 4.5);

    assert_eq!(seen(&mut world, (90.0, 90.0), (110.0, 110.0)), [cube], "inside it");
    assert_eq!(seen(&mut world, (edge - 2.0, 95.0), (edge + 40.0, 105.0)), [cube], "a sliver");
    assert_eq!(seen(&mut world, (0.0, 0.0), (200.0, 200.0)), [cube], "round all of it");
    assert!(seen(&mut world, (edge + 2.0, 0.0), (200.0, 200.0)).is_empty(), "beside it");
    assert!(seen(&mut world, (0.0, 0.0), (40.0, 40.0)).is_empty(), "in a corner");
}

/// A triangle covers what is inside it, not the box round it: a square turned a quarter of a right
/// angle is a diamond, seen by a rectangle at its tip and not by one in the corner of its box.
#[test]
fn what_a_rectangle_covers_none_of_is_not_seen() {
    let mut world = world();
    let turned =
        Transform::from_xyz(0.0, 0.0, -5.0).with_rotation(Quat::from_rotation_z(FRAC_PI_4));
    let diamond = put(&mut world, Primitive::Quad, turned);

    // Its tip is about 34 pixels right of the middle; the corner of its box is outside it.
    let tip = 100.0 + reach(core::f32::consts::FRAC_1_SQRT_2, 5.0);
    assert_eq!(seen(&mut world, (tip - 4.0, 98.0), (tip + 4.0, 102.0)), [diamond]);
    assert!(seen(&mut world, (122.0, 76.0), (128.0, 82.0)).is_empty());
}

/// A rectangle is the same whichever corner it was started from.
#[test]
fn a_rectangle_is_the_same_from_either_corner() {
    let mut world = world();
    let cube = put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));

    for (from, to) in [
        ((90.0, 90.0), (150.0, 150.0)),
        ((150.0, 150.0), (90.0, 90.0)),
        ((90.0, 150.0), (150.0, 90.0)),
        ((150.0, 90.0), (90.0, 150.0)),
    ] {
        assert_eq!(seen(&mut world, from, to), [cube], "from {from:?} to {to:?}");
    }
}

/// What is wholly behind something nearer is not seen, wherever the rectangle is; what shows past
/// its edge is, by a rectangle over that part.
#[test]
fn what_is_hidden_behind_something_nearer_is_not_seen() {
    let mut world = world();
    let front = put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));
    let hidden = put(&mut world, Primitive::Cube, at(0.0, 0.0, -9.0));
    let poking = put(&mut world, Primitive::Cube, at(1.4, 0.0, -9.0));

    assert_eq!(seen(&mut world, (90.0, 90.0), (110.0, 110.0)), [front]);

    let mut both = vec![front, poking];
    both.sort();
    assert_eq!(seen(&mut world, (0.0, 0.0), (200.0, 200.0)), both, "round all three");

    let past = 100.0 + reach(0.5, 4.5) + 4.0;
    assert_eq!(seen(&mut world, (past, 95.0), (200.0, 105.0)), [poking], "past the front's edge");
    assert!(!seen(&mut world, (0.0, 0.0), (200.0, 200.0)).contains(&hidden));
}

/// Two quads crossing each other on the screen: where one is nearer it is what is seen, and the
/// other where that one is, which is the depth across each triangle worked out right.
#[test]
fn what_is_nearer_is_seen_where_two_cross() {
    let mut world = world();
    let flat = put_drawn(&mut world, Primitive::Quad, at(0.0, 0.0, -3.0), None);
    let turned = Transform::from_xyz(0.0, 0.0, -3.0).with_rotation(Quat::from_rotation_y(1.0));
    let slanted = put_drawn(&mut world, Primitive::Quad, turned, None);

    // Its left half, toward -X, turned toward the camera, and its right half away.
    assert_eq!(seen(&mut world, (80.0, 98.0), (84.0, 102.0)), [slanted], "left");
    assert_eq!(seen(&mut world, (116.0, 98.0), (120.0, 102.0)), [flat], "right");
}

/// A surface going away from the camera is as near at each pixel as it is there: a floor of two
/// triangles stretching far ahead hides a cube under it, which a depth spread evenly across the
/// screen from the floor's corners, two by the camera and two far off, would put in front of it.
/// Bevy's plane is in pieces too small to tell the two apart, so the floor is made here.
#[test]
fn a_surface_going_away_is_as_near_as_it_is_at_each_pixel() {
    let mut world = world();
    let mut quad = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::default());
    quad.insert_attribute(
        Mesh::ATTRIBUTE_POSITION,
        vec![[-1.0, -1.0, -0.5], [1.0, -1.0, -0.5], [1.0, -1.0, -100.0], [-1.0, -1.0, -100.0]],
    );
    quad.insert_indices(Indices::U32(vec![0, 1, 2, 0, 2, 3]));
    let handle = mesh(&mut world, quad);
    let floor = world.spawn((Mesh3d(handle), GlobalTransform::IDENTITY)).id();
    let under = put(&mut world, Primitive::Cube, at(0.0, -1.6, -30.0));

    // Where the cube is drawn, a little below the middle.
    assert_eq!(seen(&mut world, (96.0, 108.0), (104.0, 116.0)), [floor]);

    world.entity_mut(floor).insert(Visibility::Hidden);
    assert_eq!(seen(&mut world, (96.0, 108.0), (104.0, 116.0)), [under]);
}

/// A side its material does not draw hides nothing: the back of a one-sided quad in front of a cube
/// is passed through, and the cube is seen; the quad is not.
#[test]
fn a_side_that_is_not_drawn_hides_nothing() {
    let mut world = world();
    let cube = put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));
    let away = Transform::from_xyz(0.0, 0.0, -2.0)
        .with_rotation(Quat::from_rotation_y(core::f32::consts::PI));
    put(&mut world, Primitive::Quad, away);

    assert_eq!(seen(&mut world, (95.0, 95.0), (105.0, 105.0)), [cube]);
}

/// A mirroring transform turns a one-sided quad's winding over, and the renderer draws the side it
/// drew all the same: a mirrored quad facing the lens is seen and hides the cube behind it, and one
/// turned away hides nothing.
#[test]
fn a_mirrored_surface_is_seen_from_the_side_it_shows() {
    let mirrored = |turn| {
        Transform::from_xyz(0.0, 0.0, -2.0)
            .with_rotation(Quat::from_rotation_y(turn))
            .with_scale(Vec3::new(-1.0, 1.0, 1.0))
    };

    let mut facing = world();
    put(&mut facing, Primitive::Cube, at(0.0, 0.0, -5.0));
    let quad = put(&mut facing, Primitive::Quad, mirrored(0.0));
    assert_eq!(seen(&mut facing, (95.0, 95.0), (105.0, 105.0)), [quad]);

    let mut away = world();
    let cube = put(&mut away, Primitive::Cube, at(0.0, 0.0, -5.0));
    put(&mut away, Primitive::Quad, mirrored(core::f32::consts::PI));
    assert_eq!(seen(&mut away, (95.0, 95.0), (105.0, 105.0)), [cube]);
}

/// What is hidden, switched off or on a layer the engine's camera does not see is neither seen nor
/// in the way of what is behind it.
#[test]
fn what_is_not_drawn_is_not_seen_and_hides_nothing() {
    let mut world = world();
    let behind = put(&mut world, Primitive::Cube, at(0.0, 0.0, -9.0));
    let hidden = put(&mut world, Primitive::Cube, at(0.0, 0.0, -3.0));
    world.entity_mut(hidden).insert(Visibility::Hidden);
    let off = put(&mut world, Primitive::Cube, at(0.0, 0.0, -4.0));
    world.entity_mut(off).insert(Disabled);
    let layered = put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));
    world.entity_mut(layered).insert(RenderLayers::layer(3));
    let parent = world.spawn((GlobalTransform::IDENTITY, Visibility::Hidden)).id();
    let under = put(&mut world, Primitive::Cube, at(0.0, 0.0, -6.0));
    world.entity_mut(under).insert(ChildOf(parent));

    assert_eq!(seen(&mut world, (95.0, 95.0), (105.0, 105.0)), [behind]);

    // On the engine camera's layer, it is seen.
    let camera = world.spawn(RenderLayers::layer(3)).id();
    world.insert_resource(EngineCamera { entity: camera, shown: true });
    assert_eq!(seen(&mut world, (95.0, 95.0), (105.0, 105.0)), [layered]);
}

/// What the near plane cuts is seen where it is in front of the plane; what is behind the camera is
/// not.
#[test]
fn what_the_near_plane_cuts_is_seen_where_it_is_in_front_of_it() {
    let mut world = world();
    let around = put_drawn(&mut world, Primitive::Cube, at(0.0, 0.0, -0.3), None);
    put(&mut world, Primitive::Cube, at(0.0, 0.0, 5.0));

    assert_eq!(seen(&mut world, (0.0, 0.0), (200.0, 200.0)), [around]);
}

/// A rectangle holding the middle of no pixel, one off the view, and a lens that sees nothing see
/// nothing.
#[test]
fn a_rectangle_off_the_pixels_or_a_lens_that_sees_nothing_sees_nothing() {
    let mut world = world();
    put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));

    assert!(seen(&mut world, (100.6, 100.6), (100.9, 100.9)).is_empty(), "between middles");
    assert!(seen(&mut world, (-50.0, -50.0), (-10.0, -10.0)).is_empty(), "off the view");
    assert!(seen(&mut world, (210.0, 0.0), (300.0, 200.0)).is_empty(), "past its right");

    let blind = Lens { width: 0.0, ..ahead() };
    assert!(seen_in(&mut world, &blind, Vec2::ZERO, Vec2::splat(200.0)).is_empty());

    let mut empty = World::new();
    assert!(seen_in(&mut empty, &ahead(), Vec2::ZERO, Vec2::splat(200.0)).is_empty());
}

/// An orthographic lens: the 200-by-200 view takes in four units of the world from its top to its
/// bottom, and its near plane is far behind it.
fn flat() -> Lens {
    Lens { fov: 0.0, near: -1000.0, half_height: 2.0, ..ahead() }
}

/// Orthographic, what is nearer is what is seen: of two cubes one behind the other the front one,
/// and of those and one behind the camera that one; and where two quads cross, the nearer half of
/// each, the depth across each triangle worked out along a line, as it goes on the screen without
/// perspective.
#[test]
fn orthographic_what_is_nearer_is_seen() {
    let flat_seen = |world: &mut World, from: (f32, f32), to: (f32, f32)| {
        let mut seen: Vec<Entity> =
            seen_in(world, &flat(), Vec2::new(from.0, from.1), Vec2::new(to.0, to.1))
                .into_iter()
                .map(Entity::from_bits)
                .collect();
        seen.sort();
        seen
    };

    let mut world = world();
    let front = put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));
    put(&mut world, Primitive::Cube, at(0.0, 0.0, -9.0));
    assert_eq!(flat_seen(&mut world, (90.0, 90.0), (110.0, 110.0)), [front]);

    // Behind the camera is nearer still, its near plane behind it, as it is drawn.
    let behind = put(&mut world, Primitive::Cube, at(0.0, 0.0, 3.0));
    assert_eq!(flat_seen(&mut world, (90.0, 90.0), (110.0, 110.0)), [behind]);

    let mut world = self::world();
    let level = put_drawn(&mut world, Primitive::Quad, at(0.0, 0.0, -3.0), None);
    let turned = Transform::from_xyz(0.0, 0.0, -3.0).with_rotation(Quat::from_rotation_y(1.0));
    let slanted = put_drawn(&mut world, Primitive::Quad, turned, None);

    // Its left half, toward -X, turned toward the camera, and its right half away.
    assert_eq!(flat_seen(&mut world, (88.0, 98.0), (92.0, 102.0)), [slanted], "left");
    assert_eq!(flat_seen(&mut world, (108.0, 98.0), (112.0, 102.0)), [level], "right");
}

/// A skinned mesh is seen where its joints have bent it: its right half, lifted two units, by a
/// rectangle where it now is, and not by one where it was bound.
#[test]
fn a_skinned_mesh_is_seen_where_its_joints_have_bent_it() {
    let mut world = world();
    let quad = crate::pick::skinned_quad(&mut world, 2.0);
    let lens = Lens { position: [0.0, 0.0, 5.0], ..ahead() };
    let at = |x: f32, y: f32| Vec2::new(100.0 + reach(x, 5.0), 100.0 - reach(y, 5.0));
    let seen_at = |world: &mut World, point: Vec2| {
        seen_in(world, &lens, point - Vec2::splat(2.0), point + Vec2::splat(2.0))
            .into_iter()
            .map(Entity::from_bits)
            .collect::<Vec<_>>()
    };

    assert_eq!(seen_at(&mut world, at(0.25, 1.5)), [quad], "where it is now");
    assert!(seen_at(&mut world, at(0.25, -0.25)).is_empty(), "where it was bound");
}

/// A circle sprite where `transform` puts it, two units across where that does not scale it.
fn sprite(world: &mut World, transform: Transform) -> Entity {
    world.init_resource::<Assets<bevy_image::Image>>();
    let image =
        world.resource_mut::<Assets<bevy_image::Image>>().add(crate::sprite::Shape::Circle.image());
    crate::sprite::a_unit_a_pixel(world, &image);
    let transform = transform.with_scale(transform.scale / 64.0);
    world.spawn((Sprite::from_image(image), GlobalTransform::from(transform))).id()
}

/// A sprite is seen where what shows of it is: in its middle, and not in the clear corner of its
/// rectangle; by a rectangle round all of it, or over its edge, wherever on the screen it is, and
/// not by one beside it.
#[test]
fn a_sprite_is_seen_where_it_shows() {
    let mut world = world();
    let circle = sprite(&mut world, at(0.0, 0.0, -4.0));
    let radius = reach(1.0, 4.0);

    assert_eq!(seen(&mut world, (95.0, 95.0), (105.0, 105.0)), [circle], "its middle");
    let corner = 100.0 - radius;
    assert!(
        seen(&mut world, (corner + 2.0, corner + 2.0), (corner + 8.0, corner + 8.0)).is_empty(),
        "its clear corner"
    );
    assert_eq!(seen(&mut world, (0.0, 0.0), (200.0, 200.0)), [circle], "round all of it");

    // Off to the right, alone, its left edge on the screen at 100 + 90 - 60.
    let mut alone = self::world();
    let right = sprite(&mut alone, at(1.5, 0.0, -4.0));
    let left_edge = 100.0 + reach(1.5, 4.0) - radius;
    assert_eq!(
        seen(&mut alone, (left_edge + 1.0, 98.0), (left_edge + 5.0, 102.0)),
        [right],
        "over its edge"
    );
    assert!(
        seen(&mut alone, (left_edge - 4.0, 98.0), (left_edge - 2.0, 102.0)).is_empty(),
        "beside it"
    );
    let far = sprite(&mut alone, at(-3.0, 0.0, -4.0));
    assert!(!seen(&mut alone, (0.0, 0.0), (200.0, 200.0)).contains(&far), "off the screen");
}

/// A stand-in drawing a sprite at another frame for the editor is the engine's, and is never seen by
/// a rectangle: the sprite it stands in for is (`crate::sprite::preview`).
#[test]
fn a_stand_in_is_not_seen() {
    let mut world = world();
    let circle = sprite(&mut world, at(0.0, 0.0, -4.0));
    let stand_in = sprite(&mut world, at(0.0, 0.0, -4.0));
    world.entity_mut(stand_in).insert(crate::engine::EngineOwned);

    assert_eq!(seen(&mut world, (0.0, 0.0), (200.0, 200.0)), [circle]);
}

/// A sprite is passed over without laying it on the picture only where its rectangle is wholly in
/// front of the camera and wholly beside the picture's pixels: not where a corner of it is.
#[test]
fn a_sprite_beside_the_rectangle_is_passed_over() {
    let mut world = world();
    let view = View::new(&ahead()).unwrap();
    let picture = Picture::new(&view, Vec2::new(90.0, 90.0), Vec2::new(110.0, 110.0)).unwrap();

    let middle = sprite(&mut world, at(0.0, 0.0, -4.0));
    let left = sprite(&mut world, at(-2.0, 0.0, -4.0));
    let right = sprite(&mut world, at(2.0, 0.0, -4.0));
    let above = sprite(&mut world, at(0.0, 2.0, -4.0));
    let below = sprite(&mut world, at(0.0, -2.0, -4.0));
    let corner = sprite(&mut world, at(1.0, 1.0, -4.0));
    let crossing = sprite(&mut world, at(-2.0, 0.0, 0.0).with_rotation(Quat::from_rotation_y(1.2)));
    let bare = world.spawn(GlobalTransform::default()).id();

    assert!(!picture.misses(&view, &world, middle));
    for (name, entity) in [("left", left), ("right", right), ("above", above), ("below", below)] {
        assert!(picture.misses(&view, &world, entity), "{name}");
    }
    assert!(!picture.misses(&view, &world, corner), "a corner of it over the picture's");
    assert!(!picture.misses(&view, &world, crossing), "through the camera's plane");

    // Lying flat under the camera, from behind it to in front, and seen low in the view, where its
    // corners behind the camera, put on the screen, would say it is not.
    let flat = Quat::from_rotation_x(-core::f32::consts::FRAC_PI_2);
    let floor =
        sprite(&mut world, at(0.0, -0.5, 0.0).with_rotation(flat).with_scale(Vec3::splat(5.0)));
    let low = Picture::new(&view, Vec2::new(95.0, 150.0), Vec2::new(105.0, 160.0)).unwrap();
    assert!(!low.misses(&view, &world, floor), "under the camera, through its plane");
    assert!(!picture.misses(&view, &world, bare), "no sprite: not passed over by this");
}

/// Of two sprites, the one on the later sorting layer is seen where both are, though it is behind.
#[test]
fn a_sprite_on_a_later_layer_is_seen_over_one_nearer() {
    use crate::sprite::{SortAxis, SortingLayer, SortingLayers, SortingOrder};

    let mut world = world();
    sprite(&mut world, at(0.0, 0.0, -4.0));
    let back = sprite(&mut world, at(0.0, 0.0, -4.5).with_scale(Vec3::splat(1.5)));
    let named = |id: u32, name: &str| SortingLayer { id, name: name.to_owned() };
    world.insert_resource(
        SortingLayers::new(vec![named(0, "Default"), named(4, "Top")], SortAxis::Z).unwrap(),
    );
    world.entity_mut(back).insert(SortingOrder { layer: 4, order: 0 });
    assert_eq!(seen(&mut world, (95.0, 95.0), (105.0, 105.0)), [back], "the one on Top, behind");
}

/// Of two sprites, the one in a sorting group of a higher order is seen where both are, though it is
/// behind and its own order is lower.
#[test]
fn a_sprite_in_a_group_drawn_over_is_seen_over_one_nearer() {
    use crate::sprite::{SortingGroup, SortingOrder};

    let mut world = world();
    sprite(&mut world, at(0.0, 0.0, -4.0));
    let back = sprite(&mut world, at(0.0, 0.0, -4.5).with_scale(Vec3::splat(1.5)));
    let over = world
        .spawn((
            SortingGroup { order: 1, ..SortingGroup::default() },
            bevy_transform::components::GlobalTransform::default(),
        ))
        .id();
    world.entity_mut(back).insert((ChildOf(over), SortingOrder { layer: 0, order: -5 }));
    assert_eq!(seen(&mut world, (95.0, 95.0), (105.0, 105.0)), [back], "the grouped one, behind");
}

/// A sprite is drawn over every mesh, so it is what is seen where it is, however far behind; of two
/// sprites, the one further along `+Z` is seen where both are, the other where it shows past it.
#[test]
fn a_sprite_is_seen_over_what_it_is_drawn_over() {
    let mut world = world();
    // The cube 160 pixels across, the front sprite 120 and the one behind it 160 nearly.
    let cube = put(&mut world, Primitive::Cube, at(0.0, 0.0, -2.0));
    let front = sprite(&mut world, at(0.0, 0.0, -4.0));
    let back = sprite(&mut world, at(0.0, 0.0, -4.5).with_scale(Vec3::splat(1.5)));

    assert_eq!(seen(&mut world, (95.0, 95.0), (105.0, 105.0)), [front], "the middle");
    assert_eq!(seen(&mut world, (25.0, 98.0), (29.0, 102.0)), [back], "past the front sprite");
    assert_eq!(seen(&mut world, (22.0, 22.0), (25.0, 25.0)), [cube], "past both sprites");

    world.entity_mut(front).insert(Visibility::Hidden);
    assert_eq!(seen(&mut world, (95.0, 95.0), (105.0, 105.0)), [back], "hidden, it hides nothing");
}

/// A Tilemap is seen where its tiles are, as the Tilemap rather than its squares' entities, once
/// however many of its squares a rectangle sees; not by a rectangle beside its tiles, nor while it
/// is hidden.
#[test]
fn a_tilemap_is_seen_where_its_tiles_are() {
    let mut world = world();
    let tilemap = world.spawn(GlobalTransform::from(at(0.0, 0.0, -10.0))).id();
    for _ in 0..2 {
        let mut tiles = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::default());
        tiles.insert_attribute(
            Mesh::ATTRIBUTE_POSITION,
            vec![[0.0f32, 0.0, 0.0], [2.0, 0.0, 0.0], [2.0, 1.0, 0.0], [0.0, 1.0, 0.0]],
        );
        tiles.insert_indices(Indices::U32(vec![0, 1, 2, 0, 2, 3]));
        let handle = mesh(&mut world, tiles);
        world.spawn((
            crate::tilemap::TileChunk { tilemap, place: bevy_math::IVec2::ZERO },
            bevy_mesh::Mesh2d(handle),
            GlobalTransform::from(at(0.0, 0.0, -10.0)),
            crate::engine::EngineOwned,
        ));
    }

    assert_eq!(seen(&mut world, (0.0, 0.0), (200.0, 200.0)), [tilemap], "once, as the Tilemap");
    assert!(seen(&mut world, (10.0, 10.0), (40.0, 40.0)).is_empty(), "beside its tiles");

    world.entity_mut(tilemap).insert(Visibility::Hidden);
    assert!(seen(&mut world, (0.0, 0.0), (200.0, 200.0)).is_empty(), "hidden");
}
