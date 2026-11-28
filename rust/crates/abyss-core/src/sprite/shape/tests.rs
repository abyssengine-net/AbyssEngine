//! What shows of a sprite: the texel under a point, as Bevy maps it; a ray meeting it; and the
//! shape traced round it, by marching squares, kept until its image changes.

use bevy_asset::{AssetEvent, Assets, Handle, RenderAssetUsages};
use bevy_ecs::message::Messages;
use bevy_ecs::prelude::*;
use bevy_ecs::system::RunSystemOnce;
use bevy_image::{Image, TextureAtlas, TextureAtlasLayout};
use bevy_math::{Dir3, Quat, Rect, UVec2, Vec2, Vec3};
use bevy_render::render_resource::{Extent3d, TextureDimension, TextureFormat};
use bevy_sprite::{Anchor, Sprite, SpriteImageMode};
use bevy_transform::components::{GlobalTransform, Transform};

use super::{CELLS, Piece, SpriteAlpha, forget_changed, hit, march, shows_at, world_triangles};
use crate::sprite::Shape;

/// A world with images, the alpha it keeps of them, and atlas layouts, as one with sprites has.
fn world() -> World {
    let mut world = World::new();
    world.init_resource::<Assets<Image>>();
    world.init_resource::<Assets<TextureAtlasLayout>>();
    world.init_resource::<SpriteAlpha>();
    world.init_resource::<Messages<AssetEvent<Image>>>();
    world
}

fn image(world: &mut World, image: Image) -> Handle<Image> {
    let handle = world.resource_mut::<Assets<Image>>().add(image);
    crate::sprite::a_unit_a_pixel(world, &handle);
    handle
}

/// An entity drawing `sprite` where `transform` puts it.
fn put(world: &mut World, sprite: Sprite, transform: Transform) -> Entity {
    world.spawn((sprite, transform, GlobalTransform::from(transform))).id()
}

fn circle(world: &mut World) -> Handle<Image> {
    image(world, Shape::Circle.image())
}

/// An image `width` by `height` that shows where `shown` says, in sRGB, rows from the top.
fn pattern(width: u32, height: u32, shown: impl Fn(u32, u32) -> bool) -> Image {
    let data = (0..height)
        .flat_map(|y| (0..width).map(move |x| (x, y)))
        .flat_map(|(x, y)| [255, 255, 255, if shown(x, y) { 255 } else { 0 }])
        .collect();
    Image::new(
        Extent3d { width, height, depth_or_array_layers: 1 },
        TextureDimension::D2,
        data,
        TextureFormat::Rgba8UnormSrgb,
        RenderAssetUsages::all(),
    )
}

/// The area of these triangles, and the length of their sides on the edge of what shows.
fn measure<T: Copy>(pieces: &[Piece<T>], flat: impl Fn(T) -> Vec2) -> (f32, f32) {
    let mut area = 0.0;
    let mut edge = 0.0;
    for &(corners, edges) in pieces {
        let [a, b, c] = corners.map(&flat);
        area += (b - a).perp_dot(c - a).abs() / 2.0;
        for side in 0..3 {
            if edges[side] {
                edge += [a, b, c][side].distance([a, b, c][(side + 1) % 3]);
            }
        }
    }
    (area, edge)
}

/// A sprite shows where its image does: in the middle and along the side of a circle, and not in
/// its clear corner, nor beyond its rectangle; and the same where the world keeps no alpha.
#[test]
fn a_sprite_shows_where_its_image_does() {
    let mut world = world();
    let handle = circle(&mut world);
    let sprite = put(&mut world, Sprite::from_image(handle), Transform::IDENTITY);

    assert!(shows_at(&world, sprite, Vec2::ZERO), "its middle");
    assert!(shows_at(&world, sprite, Vec2::new(-63.0, 0.0)), "its side");
    assert!(!shows_at(&world, sprite, Vec2::new(-60.0, 60.0)), "its clear corner");
    assert!(!shows_at(&world, sprite, Vec2::new(64.5, 0.0)), "beyond its rectangle");
    assert!(!shows_at(&world, sprite, Vec2::new(0.0, -64.5)), "below it");

    world.remove_resource::<SpriteAlpha>();
    assert!(shows_at(&world, sprite, Vec2::ZERO), "read with nothing kept");
    assert!(!shows_at(&world, sprite, Vec2::new(-60.0, 60.0)));

    let bare = world.spawn(GlobalTransform::default()).id();
    assert!(!shows_at(&world, bare, Vec2::ZERO), "no sprite");
}

/// A point of a sprite is the texel Bevy maps it to, whatever part of the image it draws, at
/// whatever size, mirrored either way, about whatever pivot: shown where that texel's alpha is
/// above a tenth, as Bevy's picking has it, and not where Bevy maps it outside the image.
#[test]
fn a_point_is_the_texel_bevy_maps_it_to() {
    let mut world = world();
    let shown = |x: u32, y: u32| (x * 3 + y * 5) % 7 < 3;
    let handle = image(&mut world, pattern(16, 8, shown));
    let layout = world
        .resource_mut::<Assets<TextureAtlasLayout>>()
        .add(TextureAtlasLayout::from_grid(UVec2::new(8, 8), 2, 1, None, None));
    let cell = Some(TextureAtlas { layout, index: 1 });

    let plain = Sprite::from_image(handle.clone());
    let variants = [
        (plain.clone(), Anchor::CENTER),
        (Sprite { custom_size: Some(Vec2::new(40.0, 24.0)), ..plain.clone() }, Anchor::CENTER),
        (Sprite { rect: Some(Rect::new(2.0, 1.0, 12.0, 7.0)), ..plain.clone() }, Anchor::CENTER),
        (Sprite { flip_x: true, ..plain.clone() }, Anchor::CENTER),
        (Sprite { flip_y: true, ..plain.clone() }, Anchor::CENTER),
        (plain.clone(), Anchor::BOTTOM_LEFT),
        (
            Sprite {
                custom_size: Some(Vec2::new(30.0, 50.0)),
                rect: Some(Rect::new(3.0, 2.0, 15.0, 8.0)),
                flip_x: true,
                flip_y: true,
                ..plain.clone()
            },
            Anchor::TOP_RIGHT,
        ),
        (Sprite { texture_atlas: cell.clone(), ..plain.clone() }, Anchor::CENTER),
        (
            Sprite {
                texture_atlas: cell,
                rect: Some(Rect::new(1.0, 2.0, 6.0, 7.0)),
                ..plain.clone()
            },
            Anchor::CENTER,
        ),
    ];

    for (index, (sprite, anchor)) in variants.into_iter().enumerate() {
        let entity = world.spawn((sprite.clone(), anchor, GlobalTransform::default())).id();
        let mut tried = 0;
        for i in 0..40 {
            for j in 0..40 {
                // Off the texels' edges, so neither way of reading an edge is asked.
                let local = Vec2::new(-30.0 + i as f32 * 1.537, -30.0 + j as f32 * 1.537);
                let bevy = sprite.compute_pixel_space_point(
                    local,
                    anchor,
                    world.resource::<Assets<Image>>(),
                    world.resource::<Assets<TextureAtlasLayout>>(),
                );
                let wanted = bevy.is_ok_and(|texel| shown(texel.x as u32, texel.y as u32));
                assert_eq!(shows_at(&world, entity, local), wanted, "variant {index} at {local}");
                tried += usize::from(wanted);
            }
        }
        assert!(tried > 5, "variant {index} showed at only {tried} points");
    }
}

/// A texel shows where its alpha is above a tenth, 26 out of 255, and not at 25.
#[test]
fn a_texel_shows_above_a_tenth() {
    let mut world = world();
    let mut faint = pattern(2, 1, |_, _| true);
    faint.data.as_mut().unwrap()[3] = 25;
    faint.data.as_mut().unwrap()[7] = 26;
    let handle = image(&mut world, faint);
    let sprite = put(&mut world, Sprite::from_image(handle), Transform::IDENTITY);

    assert!(!shows_at(&world, sprite, Vec2::new(-0.5, 0.0)), "25");
    assert!(shows_at(&world, sprite, Vec2::new(0.5, 0.0)), "26");
}

/// An image is traced between its texels' middles, its alpha taken between them: the left half of
/// one four texels wide shown and the right half clear, its corners between the second and third
/// texels half way between, and its edge where that falls to a tenth, four fifths of the way on.
#[test]
fn an_image_is_traced_between_its_texels() {
    let mut world = world();
    let handle = image(&mut world, pattern(4, 4, |x, _| x < 2));
    let sprite = put(&mut world, Sprite::from_image(handle), Transform::IDENTITY);

    let pieces = world_triangles(&world, sprite).unwrap();
    let right = pieces
        .iter()
        .flat_map(|(corners, _)| corners.iter().map(|corner| corner.x))
        .fold(f32::MIN, f32::max);
    assert!((right - 0.8).abs() < 1e-4, "{right}");
    let (area, _) = measure(&pieces, |corner: Vec3| corner.truncate());
    assert!((area - 2.8 * 4.0).abs() < 1e-3, "{area}");
}

/// A sprite drawn Sliced, Tiled or Scaled shows its whole rectangle, as does one whose image is not
/// read yet; one with no size shows nothing.
#[test]
fn a_sprite_drawn_other_than_once_shows_its_whole_rectangle() {
    let mut world = world();
    let handle = circle(&mut world);
    let corner = Vec2::new(-60.0, 60.0);

    for mode in [
        SpriteImageMode::Tiled { tile_x: true, tile_y: true, stretch_value: 1.0 },
        SpriteImageMode::Sliced(bevy_sprite::TextureSlicer::default()),
        SpriteImageMode::Scale(bevy_sprite::SpriteScalingMode::FillCenter),
    ] {
        let sprite = Sprite { image_mode: mode.clone(), ..Sprite::from_image(handle.clone()) };
        let entity = put(&mut world, sprite, Transform::IDENTITY);
        assert!(shows_at(&world, entity, corner), "{mode:?}");
        let (area, edge) =
            measure(&world_triangles(&world, entity).unwrap(), |corner: Vec3| corner.truncate());
        assert!((area - 128.0 * 128.0).abs() < 1.0 && (edge - 4.0 * 128.0).abs() < 1.0, "{mode:?}");
    }

    let unread = Handle::<Image>::from(bevy_asset::uuid::Uuid::from_u128(7));
    let sized =
        Sprite { custom_size: Some(Vec2::splat(10.0)), ..Sprite::from_image(unread.clone()) };
    let sized = put(&mut world, sized, Transform::IDENTITY);
    assert!(shows_at(&world, sized, Vec2::new(-4.9, 4.9)), "an image not read yet");
    assert!(!shows_at(&world, sized, Vec2::new(-5.1, 0.0)));

    let sizeless = put(&mut world, Sprite::from_image(unread), Transform::IDENTITY);
    assert!(!shows_at(&world, sizeless, Vec2::ZERO), "no size");
    assert!(world_triangles(&world, sizeless).is_none());
}

/// What is read of an image, and the shape traced from it, is kept: an image changed under it goes
/// on showing as it was, until the world hears it changed, and then shows as it is.
#[test]
fn what_is_read_of_an_image_is_kept_until_it_changes() {
    let mut world = world();
    let handle = circle(&mut world);
    let sprite = put(&mut world, Sprite::from_image(handle.clone()), Transform::IDENTITY);
    let corner = Vec2::new(-60.0, 60.0);
    let round = world_triangles(&world, sprite).unwrap().len();

    assert!(!shows_at(&world, sprite, corner));
    assert!(round > 2, "a circle is more than a rectangle");

    *world.resource_mut::<Assets<Image>>().get_mut(&handle).unwrap() = Shape::Square.image();
    assert!(!shows_at(&world, sprite, corner), "kept");
    assert_eq!(world_triangles(&world, sprite).unwrap().len(), round, "kept");

    world.write_message(AssetEvent::Modified { id: handle.id() });
    world.run_system_once(forget_changed).unwrap();
    assert!(shows_at(&world, sprite, corner), "read again");
    let square = world_triangles(&world, sprite).unwrap().len();
    assert_eq!(square, 2 * CELLS as usize, "traced again, a rectangle a row");

    // Another image changing lets go of nothing of this one, read or traced.
    world.resource_mut::<Messages<AssetEvent<Image>>>().clear();
    *world.resource_mut::<Assets<Image>>().get_mut(&handle).unwrap() = Shape::Circle.image();
    let other = circle(&mut world).id();
    world.write_message(AssetEvent::Modified { id: other });
    world.run_system_once(forget_changed).unwrap();
    assert!(shows_at(&world, sprite, corner), "kept");
    assert_eq!(world_triangles(&world, sprite).unwrap().len(), square, "kept");
}

/// A ray meets a sprite where it crosses its plane, from either side, and only where it shows: how
/// far along it in the world, however the sprite is scaled or turned.
#[test]
fn a_ray_meets_a_sprite_where_it_shows() {
    let mut world = world();
    let handle = circle(&mut world);
    let at = Transform::from_xyz(0.0, 0.0, -10.0);
    let sprite = put(&mut world, Sprite::from_image(handle.clone()), at);
    let transform = *world.get::<GlobalTransform>(sprite).unwrap();
    let toward = |point: Vec3| Dir3::new(point).unwrap();

    let (distance, point) = hit(&world, sprite, &transform, Vec3::ZERO, Dir3::NEG_Z).unwrap();
    assert!((distance - 10.0).abs() < 1e-4 && point.distance(Vec3::new(0.0, 0.0, -10.0)) < 1e-4);

    let (distance, point) =
        hit(&world, sprite, &transform, Vec3::new(30.0, 0.0, -25.0), Dir3::Z).unwrap();
    assert!((distance - 15.0).abs() < 1e-4, "from behind: {distance}");
    assert!(point.distance(Vec3::new(30.0, 0.0, -10.0)) < 1e-4);

    assert!(
        hit(&world, sprite, &transform, Vec3::ZERO, toward(Vec3::new(-60.0, 60.0, -10.0)))
            .is_none(),
        "its clear corner"
    );
    assert!(
        hit(&world, sprite, &transform, Vec3::ZERO, toward(Vec3::new(-50.0, 0.0, -10.0))).is_some()
    );
    assert!(hit(&world, sprite, &transform, Vec3::ZERO, Dir3::Z).is_none(), "behind the ray");
    assert!(
        hit(&world, sprite, &transform, Vec3::new(0.0, 0.0, -10.0), Dir3::X).is_none(),
        "along its plane"
    );

    // Twice as large and turned to face along X: a point half way to its doubled edge is in it.
    let turned = Transform::from_xyz(-10.0, 0.0, 0.0)
        .with_rotation(Quat::from_rotation_y(core::f32::consts::FRAC_PI_2))
        .with_scale(Vec3::splat(2.0));
    let big = put(&mut world, Sprite::from_image(handle), turned);
    let transform = *world.get::<GlobalTransform>(big).unwrap();
    let (distance, point) =
        hit(&world, big, &transform, Vec3::new(0.0, 100.0, 0.0), Dir3::NEG_X).unwrap();
    assert!((distance - 10.0).abs() < 1e-3, "{distance}");
    assert!(point.distance(Vec3::new(-10.0, 100.0, 0.0)) < 1e-3);
    assert!(
        hit(&world, big, &transform, Vec3::new(0.0, 120.0, 120.0), Dir3::NEG_X).is_none(),
        "its clear corner"
    );
}

/// A grid that shows whole is a rectangle a row, its sides on the edge only round the outside.
#[test]
fn a_grid_that_shows_whole_is_a_rectangle_a_row() {
    let pieces = march(3, 2, |_, _| 255.0);
    assert_eq!(pieces.len(), 4);
    let (area, edge) = measure(&pieces, |corner| corner);
    assert!((area - 1.0).abs() < 1e-5, "{area}");
    assert!((edge - 4.0).abs() < 1e-5, "round it once: {edge}");

    assert!(march(3, 2, |_, _| 25.5).is_empty(), "a tenth is not above a tenth");
}

/// A circle's alpha is traced round the circle: the shape as large as it, and its edge as long as
/// its rim, every side on the edge where the alpha is a tenth.
#[test]
fn a_circle_is_traced_round_its_rim() {
    let alpha = |column: f32, row: f32| {
        let from_middle = Vec2::new(column, row).distance(Vec2::splat(20.0));
        (15.0 - from_middle) * 10.0 + 25.5
    };
    let pieces = march(40, 40, alpha);
    let (area, edge) = measure(&pieces, |corner| corner * 40.0);

    let round = core::f32::consts::PI * 15.0 * 15.0;
    assert!((area - round).abs() < round * 0.01, "{area} of {round}");
    let rim = core::f32::consts::TAU * 15.0;
    assert!((edge - rim).abs() < rim * 0.01, "{edge} of {rim}");

    for (corners, edges) in &pieces {
        for side in (0..3).filter(|&side| edges[side]) {
            let middle = (corners[side] + corners[(side + 1) % 3]) * 20.0;
            assert!((middle.distance(Vec2::splat(20.0)) - 15.0).abs() < 0.05, "{middle}");
        }
    }
}

/// Where two corners across a cell from each other show and the other two do not, they are one
/// piece where the middle shows - the cell less its two clear corners - and two where it does not.
#[test]
fn opposite_corners_are_joined_by_what_shows_between_them() {
    let cell = |middle: f32| {
        move |column: f32, row: f32| match (column, row) {
            (0.0, 0.0) | (1.0, 1.0) => 255.0,
            (1.0, 0.0) | (0.0, 1.0) => 0.0,
            _ => middle,
        }
    };

    // Crossed a tenth of the way from each clear corner: two corners of 0.1 by 0.1 cut off.
    let joined = march(1, 1, cell(200.0));
    let (area, edge) = measure(&joined, |corner| corner);
    assert!((area - 0.99).abs() < 1e-4, "{area}");
    let cuts = 2.0 * 0.1 * core::f32::consts::SQRT_2;
    assert!((edge - (4.0 - 0.4 + cuts)).abs() < 1e-4, "{edge}");

    // Two corners of 0.9 by 0.9.
    let apart = march(1, 1, cell(20.0));
    assert_eq!(apart.len(), 2);
    let (area, edge) = measure(&apart, |corner| corner);
    assert!((area - 0.81).abs() < 1e-4, "{area}");
    assert!((edge - 2.0 * (1.8 + 0.9 * core::f32::consts::SQRT_2)).abs() < 1e-4, "{edge}");

    let other = march(1, 1, |column, row| match (column, row) {
        (1.0, 0.0) | (0.0, 1.0) => 255.0,
        (0.0, 0.0) | (1.0, 1.0) => 0.0,
        _ => 20.0,
    });
    assert_eq!(other.len(), 2, "the other two corners, apart");
}

/// Between cells, a side is never on the edge: one cell shown whole beside one shown in part is
/// one shape, edged round its outside alone.
#[test]
fn a_side_two_cells_share_is_not_an_edge() {
    // The right column's right corners clear, crossed half way.
    let pieces = march(2, 1, |column, _| if column < 2.0 { 255.0 } else { 0.0 });
    let (area, edge) = measure(&pieces, |corner| corner * Vec2::new(2.0, 1.0));
    let along = (255.0 - 25.5) / 255.0;
    assert!((area - (1.0 + along)).abs() < 1e-4, "{area}");
    assert!((edge - 2.0 * (1.0 + along) - 1.0 - 1.0).abs() < 1e-4, "{edge}");
}

/// A sprite's triangles are in the world, where its transform puts it, and take its image's shape:
/// a circle as large as it is drawn, its edge as long as its rim.
#[test]
fn a_sprites_triangles_are_its_shape_in_the_world() {
    let mut world = world();
    let handle = circle(&mut world);
    let at = Transform::from_xyz(5.0, 6.0, 7.0).with_scale(Vec3::splat(0.5));
    let sprite = put(&mut world, Sprite::from_image(handle), at);

    let pieces = world_triangles(&world, sprite).unwrap();
    assert!(
        pieces
            .iter()
            .all(|(corners, _)| corners.iter().all(|corner| (corner.z - 7.0).abs() < 1e-4))
    );
    let (area, edge) = measure(&pieces, |corner: Vec3| corner.truncate());

    // Its edge softened over a pixel, a tenth of it showing a little beyond 64 pixels out: here
    // half of that.
    let radius = (area / core::f32::consts::PI).sqrt();
    assert!((32.0..32.6).contains(&radius), "as large as a circle of radius {radius}");
    let rim = edge / core::f32::consts::TAU;
    assert!((rim - radius).abs() < radius * 0.02, "round it once: {rim} of {radius}");

    for (corners, _) in &pieces {
        for corner in corners {
            assert!(corner.truncate().distance(Vec2::new(5.0, 6.0)) <= radius + 0.5, "{corner}");
        }
    }

    let bare = world.spawn(GlobalTransform::default()).id();
    assert!(world_triangles(&world, bare).is_none());
}

/// One image drawn three ways is traced three ways, each kept apart: a triangle, its tip up;
/// mirrored top to bottom, its tip down; and its top half alone, the tip of it.
#[test]
fn an_image_drawn_another_way_is_traced_that_way() {
    let mut world = world();
    let handle = image(&mut world, Shape::Triangle.image());
    let plain = Sprite::from_image(handle);
    let up = put(&mut world, plain.clone(), Transform::IDENTITY);
    let down = put(&mut world, Sprite { flip_y: true, ..plain.clone() }, Transform::IDENTITY);
    let top = Sprite { rect: Some(Rect::new(0.0, 0.0, 128.0, 55.5)), ..plain };
    let top = put(&mut world, top, Transform::IDENTITY);

    // Where the middle of what shows is, up or down: a triangle's a third of the way up.
    let middle = |entity: Entity| {
        let pieces = world_triangles(&world, entity).unwrap();
        let (area, _) = measure(&pieces, |corner: Vec3| corner.truncate());
        let moment: f32 = pieces
            .iter()
            .map(|(corners, _)| {
                let [a, b, c] = corners.map(Vec3::truncate);
                (b - a).perp_dot(c - a).abs() / 2.0 * (a.y + b.y + c.y) / 3.0
            })
            .sum();
        (area, moment / area)
    };

    let (whole, rising) = middle(up);
    let (flipped, falling) = middle(down);
    assert!((whole - flipped).abs() < 1.0, "{whole} and {flipped}");
    assert!(rising < -10.0 && (rising + falling).abs() < 1.0, "{rising} and {falling}");

    // The top half of the triangle is a quarter of it, the tip.
    let (tip, _) = middle(top);
    assert!((tip - whole / 4.0).abs() < whole * 0.03, "{tip} of {whole}");
}
