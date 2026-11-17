use bevy_camera::visibility::Visibility;
use bevy_ecs::entity_disabling::Disabled;
use bevy_math::{Quat, Vec3};

use super::*;
use crate::primitive::Primitive;

/// A world with meshes to hold, and nothing else.
fn world() -> World {
    let mut world = World::new();
    world.insert_resource(Assets::<Mesh>::default());
    world
}

/// An entity with `transform`, under `parent` if there is one, its world transform worked out as
/// Bevy's propagation would; drawing a cube one unit across if `cube`.
fn put(world: &mut World, transform: Transform, parent: Option<Entity>, cube: bool) -> Entity {
    let global = parent
        .and_then(|parent| world.get::<GlobalTransform>(parent).copied())
        .map_or_else(|| GlobalTransform::from(transform), |above| above.mul_transform(transform));

    let entity = world.spawn((transform, global)).id();

    if let Some(parent) = parent {
        world.entity_mut(entity).insert(ChildOf(parent));
    }

    if cube {
        let mesh = world.resource_mut::<Assets<Mesh>>().add(Primitive::Cube.mesh());
        world.entity_mut(entity).insert(Mesh3d(mesh));
    }

    entity
}

fn close(a: Vec3, b: Vec3) -> bool {
    a.distance(b) < 1e-5
}

/// A picked entity is placed as it is: its own transform, where it is in the world, the world's own
/// axes for the parent it does not have, and the box round the cube it draws.
#[test]
fn a_picked_entity_is_placed_as_it_is() {
    let mut world = world();
    let turned = Quat::from_rotation_y(0.5);
    let cube = put(
        &mut world,
        Transform {
            translation: Vec3::new(2.0, 0.0, 0.0),
            rotation: turned,
            scale: Vec3::splat(2.0),
        },
        None,
        true,
    );

    let rows = placements(&world, &[cube]);

    assert_eq!(rows.len(), 1);
    let row = rows[0];
    assert_eq!(row.entity, cube.to_bits());
    assert_eq!(row.under_picked, 0);
    assert_eq!(row.translation, [2.0, 0.0, 0.0]);
    assert_eq!(row.rotation, turned.to_array());
    assert_eq!(row.scale, [2.0, 2.0, 2.0]);
    assert_eq!(row.parent, [1.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0]);

    // Its axes in the world are its own turned and scaled, X and Z swung about the vertical and Y
    // straight up, each two long; then where it is.
    let (sin, cos) = 0.5_f32.sin_cos();
    let axes =
        [2.0 * cos, 0.0, -2.0 * sin, 0.0, 2.0, 0.0, 2.0 * sin, 0.0, 2.0 * cos, 2.0, 0.0, 0.0];
    for (got, want) in row.world.iter().zip(axes) {
        assert!((got - want).abs() < 1e-5, "{:?}", row.world);
    }

    // A cube two across, turned half a radian about the vertical: a corner of its square reaches
    // out along each level axis by the cosine and the sine of the turn together, and up and down by
    // one.
    let reach = cos + sin;
    assert_eq!(row.bounded, 1);
    assert!(close(Vec3::from(row.low), Vec3::new(2.0 - reach, -1.0, -reach)), "{row:?}");
    assert!(close(Vec3::from(row.high), Vec3::new(2.0 + reach, 1.0, reach)), "{row:?}");
}

/// The box is round a mesh however it is turned: turned about the depth, as wide and as high as the
/// corners of its turned square reach.
#[test]
fn the_box_is_round_a_mesh_turned_any_way() {
    let mut world = world();
    let turned = Transform::from_rotation(Quat::from_rotation_z(0.5)).with_scale(Vec3::splat(2.0));
    let cube = put(&mut world, turned, None, true);

    let row = placements(&world, &[cube])[0];
    let reach = 0.5_f32.cos() + 0.5_f32.sin();
    assert!(close(Vec3::from(row.low), Vec3::new(-reach, -reach, -1.0)), "{row:?}");
    assert!(close(Vec3::from(row.high), Vec3::new(reach, reach, 1.0)), "{row:?}");
}

/// A child is placed from its parent: where the parent is in the world, and its own transform
/// relative to it; and it says it is under something picked when that is picked too, however far
/// above.
#[test]
fn a_child_is_placed_from_its_parent_and_says_whether_that_is_picked() {
    let mut world = world();
    let top = put(
        &mut world,
        Transform::from_xyz(1.0, 0.0, 0.0).with_rotation(Quat::from_rotation_z(0.3)),
        None,
        false,
    );
    let middle = put(&mut world, Transform::from_xyz(0.0, 2.0, 0.0), Some(top), false);
    let bottom = put(&mut world, Transform::from_xyz(0.0, 0.0, 3.0), Some(middle), true);

    let alone = placements(&world, &[bottom]);
    assert_eq!(alone[0].under_picked, 0);
    assert_eq!(alone[0].translation, [0.0, 0.0, 3.0]);
    assert_eq!(alone[0].parent, columns(world.get::<GlobalTransform>(middle).unwrap().affine()));

    let with_top = placements(&world, &[bottom, top]);
    assert_eq!(
        with_top.iter().map(|row| row.entity).collect::<Vec<_>>(),
        [bottom.to_bits(), top.to_bits()]
    );
    assert_eq!(with_top[0].under_picked, 1);
    assert_eq!(with_top[1].under_picked, 0);
    assert_eq!(with_top[1].parent, columns(Affine3A::IDENTITY));

    // What the top draws is what is under it: the cube two levels down.
    let cube = world.get::<GlobalTransform>(bottom).unwrap().translation();
    assert_eq!(with_top[1].bounded, 1);
    assert!(
        close((Vec3::from(with_top[1].low) + Vec3::from(with_top[1].high)) / 2.0, cube),
        "{:?}",
        with_top[1]
    );
}

/// The box is round what is drawn and only that: not round a child that is hidden, switched off or
/// on a layer the camera does not see; and an entity drawing nothing has none.
#[test]
fn the_box_is_round_what_is_drawn() {
    let mut world = world();
    let parent = put(&mut world, Transform::IDENTITY, None, false);
    put(&mut world, Transform::from_xyz(5.0, 0.0, 0.0), Some(parent), true);

    let hidden = put(&mut world, Transform::from_xyz(-50.0, 0.0, 0.0), Some(parent), true);
    world.entity_mut(hidden).insert(Visibility::Hidden);
    let off = put(&mut world, Transform::from_xyz(0.0, 50.0, 0.0), Some(parent), true);
    world.entity_mut(off).insert(Disabled);
    let elsewhere = put(&mut world, Transform::from_xyz(0.0, 0.0, 50.0), Some(parent), true);
    world.entity_mut(elsewhere).insert(RenderLayers::layer(3));

    let row = placements(&world, &[parent])[0];
    assert_eq!(row.bounded, 1);
    assert!(close(Vec3::from(row.low), Vec3::new(4.5, -0.5, -0.5)), "{row:?}");
    assert!(close(Vec3::from(row.high), Vec3::new(5.5, 0.5, 0.5)), "{row:?}");

    let empty = put(&mut world, Transform::from_xyz(7.0, 0.0, 0.0), None, false);
    let row = placements(&world, &[empty])[0];
    assert_eq!(row.bounded, 0);
    assert_eq!((row.low, row.high), ([0.0; 3], [0.0; 3]));
}

/// What a handle cannot move is not placed: an entity with no transform, the engine's own, one that
/// is gone; and one picked twice is placed once.
#[test]
fn what_cannot_be_moved_is_not_placed() {
    let mut world = world();
    let moved = put(&mut world, Transform::IDENTITY, None, false);
    let bare = world.spawn_empty().id();
    let owned = put(&mut world, Transform::IDENTITY, None, false);
    world.entity_mut(owned).insert(EngineOwned);
    let gone = put(&mut world, Transform::IDENTITY, None, false);
    world.despawn(gone);

    let rows = placements(&world, &[moved, bare, owned, gone, moved]);

    assert_eq!(rows.iter().map(|row| row.entity).collect::<Vec<_>>(), [moved.to_bits()]);
}

/// An entity placed is moved at once, and what is under it with it: their world transforms are
/// what Bevy's propagation would make them, before it runs.
#[test]
fn what_is_placed_and_what_is_under_it_move_at_once() {
    let mut world = world();
    let top = put(&mut world, Transform::IDENTITY, None, false);
    let middle = put(&mut world, Transform::from_xyz(0.0, 2.0, 0.0), Some(top), false);
    let bottom = put(&mut world, Transform::from_xyz(0.0, 0.0, 3.0), Some(middle), false);

    let moved = Transform::from_xyz(10.0, 0.0, 0.0)
        .with_rotation(Quat::from_rotation_y(core::f32::consts::FRAC_PI_2));
    place(&mut world, &[(top, moved)]).unwrap();

    assert_eq!(*world.get::<Transform>(top).unwrap(), moved);
    assert!(close(
        world.get::<GlobalTransform>(top).unwrap().translation(),
        Vec3::new(10.0, 0.0, 0.0)
    ));
    assert!(close(
        world.get::<GlobalTransform>(middle).unwrap().translation(),
        Vec3::new(10.0, 2.0, 0.0)
    ));
    // A quarter turn about the vertical takes its +Z to +X.
    assert!(close(
        world.get::<GlobalTransform>(bottom).unwrap().translation(),
        Vec3::new(13.0, 2.0, 0.0)
    ));
}

/// An entity under another is placed from where that is.
#[test]
fn a_child_placed_is_moved_from_its_parent() {
    let mut world = world();
    let parent = put(
        &mut world,
        Transform::from_xyz(1.0, 1.0, 1.0).with_scale(Vec3::splat(2.0)),
        None,
        false,
    );
    let child = put(&mut world, Transform::IDENTITY, Some(parent), false);

    place(&mut world, &[(child, Transform::from_xyz(1.0, 0.0, 0.0))]).unwrap();

    assert!(close(
        world.get::<GlobalTransform>(child).unwrap().translation(),
        Vec3::new(3.0, 1.0, 1.0)
    ));
    assert!(close(
        world.get::<GlobalTransform>(parent).unwrap().translation(),
        Vec3::new(1.0, 1.0, 1.0)
    ));
}

/// Nothing is placed when one of them cannot be: an entity that is gone, one with no transform, the
/// engine's own, or a number that is not one.
#[test]
fn nothing_is_placed_when_one_cannot_be() {
    let mut world = world();
    let fine = put(&mut world, Transform::IDENTITY, None, false);
    let gone = put(&mut world, Transform::IDENTITY, None, false);
    world.despawn(gone);
    let bare = world.spawn_empty().id();
    let owned = put(&mut world, Transform::IDENTITY, None, false);
    world.entity_mut(owned).insert(EngineOwned);

    let moved = Transform::from_xyz(4.0, 0.0, 0.0);
    let unnumbered = Transform::from_xyz(f32::NAN, 0.0, 0.0);
    let endless = Transform::IDENTITY.with_scale(Vec3::new(1.0, f32::INFINITY, 1.0));
    let unturned = Transform::IDENTITY.with_rotation(Quat::from_xyzw(0.0, f32::NAN, 0.0, 1.0));

    assert!(matches!(
        place(&mut world, &[(fine, moved), (gone, moved)]),
        Err(AbyssError::EntityNotFound(bits)) if bits == gone.to_bits()
    ));
    assert!(matches!(
        place(&mut world, &[(fine, moved), (bare, moved)]),
        Err(AbyssError::ComponentNotPresent { entity, .. }) if entity == bare.to_bits()
    ));
    assert!(matches!(
        place(&mut world, &[(fine, moved), (owned, moved)]),
        Err(AbyssError::InvalidPlacement(_))
    ));

    for wrong in [unnumbered, endless, unturned] {
        assert!(matches!(
            place(&mut world, &[(fine, moved), (fine, wrong)]),
            Err(AbyssError::InvalidPlacement(_))
        ));
    }

    assert_eq!(*world.get::<Transform>(fine).unwrap(), Transform::IDENTITY);
    assert_eq!(*world.get::<GlobalTransform>(fine).unwrap(), GlobalTransform::IDENTITY);
}

/// The rows the editor reads and writes, as C# mirrors them.
#[test]
fn the_rows_are_laid_out_as_the_editor_reads_them() {
    assert_eq!(core::mem::size_of::<Placement>(), 224);
    assert_eq!(core::mem::offset_of!(Placement, under_picked), 8);
    assert_eq!(core::mem::offset_of!(Placement, bounded), 12);
    assert_eq!(core::mem::offset_of!(Placement, translation), 16);
    assert_eq!(core::mem::offset_of!(Placement, rotation), 28);
    assert_eq!(core::mem::offset_of!(Placement, scale), 44);
    assert_eq!(core::mem::offset_of!(Placement, world), 56);
    assert_eq!(core::mem::offset_of!(Placement, parent), 104);
    assert_eq!(core::mem::offset_of!(Placement, low), 152);
    assert_eq!(core::mem::offset_of!(Placement, high), 164);
    assert_eq!(core::mem::offset_of!(Placement, own), 176);
    assert_eq!(core::mem::offset_of!(Placement, sprite), 180);
    assert_eq!(core::mem::offset_of!(Placement, own_center), 184);
    assert_eq!(core::mem::offset_of!(Placement, own_half), 196);
    assert_eq!(core::mem::offset_of!(Placement, anchor), 208);
    assert_eq!(core::mem::offset_of!(Placement, size), 216);

    assert_eq!(core::mem::size_of::<Placed>(), 48);
    assert_eq!(core::mem::offset_of!(Placed, translation), 8);
    assert_eq!(core::mem::offset_of!(Placed, rotation), 20);
    assert_eq!(core::mem::offset_of!(Placed, scale), 36);
}

/// A sprite's box is its rectangle: the size its image gives it, or the size it is given, placed by
/// its pivot and scaled as it is, flat on Z; one whose image is not read yet has none. Its own box is
/// the rectangle in its own space, and the row says what its sprite is: its pivot, its size, whether
/// it is given one, and whether it is drawn across it.
#[test]
fn a_sprites_box_is_its_rectangle() {
    use bevy_sprite::{Anchor, Sprite};

    let mut world = world();
    world.init_resource::<Assets<bevy_image::Image>>();
    let image = world
        .resource_mut::<Assets<bevy_image::Image>>()
        .add(crate::sprite::Shape::Capsule.image());
    crate::sprite::a_unit_a_pixel(&mut world, &image);

    let sprite = put(
        &mut world,
        Transform::from_xyz(10.0, 0.0, 0.0).with_scale(Vec3::splat(0.5)),
        None,
        false,
    );
    world.entity_mut(sprite).insert(Sprite::from_image(image.clone()));
    let row = placements(&world, &[sprite])[0];
    assert_eq!(row.bounded, 1);
    assert!(close(Vec3::from(row.low), Vec3::new(-22.0, -64.0, 0.0)), "{row:?}");
    assert!(close(Vec3::from(row.high), Vec3::new(42.0, 64.0, 0.0)), "{row:?}");
    assert_eq!((row.own, row.sprite), (1, crate::handle::SPRITE));
    assert_eq!((row.own_center, row.own_half), ([0.0; 3], [64.0, 128.0, 0.0]));
    assert_eq!((row.anchor, row.size), ([0.0; 2], [128.0, 256.0]));

    // Given a size, and pivoted on its bottom left corner.
    world
        .entity_mut(sprite)
        .insert(crate::sprite::SpriteSize { size: Some(bevy_math::Vec2::new(20.0, 10.0)) });
    world.entity_mut(sprite).insert(Anchor::BOTTOM_LEFT);
    let row = placements(&world, &[sprite])[0];
    assert!(close(Vec3::from(row.low), Vec3::new(10.0, 0.0, 0.0)), "{row:?}");
    assert!(close(Vec3::from(row.high), Vec3::new(20.0, 5.0, 0.0)), "{row:?}");
    assert_eq!(row.sprite, crate::handle::SPRITE | crate::handle::SPRITE_SIZE_GIVEN);
    assert_eq!((row.own_center, row.own_half), ([10.0, 5.0, 0.0], [10.0, 5.0, 0.0]));
    assert_eq!((row.anchor, row.size), ([-0.5, -0.5], [20.0, 10.0]));

    world.get_mut::<Sprite>(sprite).unwrap().image_mode =
        bevy_sprite::SpriteImageMode::Sliced(bevy_sprite::TextureSlicer::default());
    let row = placements(&world, &[sprite])[0];
    assert_eq!(
        row.sprite,
        crate::handle::SPRITE | crate::handle::SPRITE_SIZE_GIVEN | crate::handle::SPRITE_SIZED_DRAW
    );

    // What draws nothing itself has no box of its own, though what is under it does; nor a pivot
    // that is not a sprite's.
    let parent = put(&mut world, Transform::IDENTITY, None, false);
    world.entity_mut(parent).insert(bevy_sprite::Anchor::TOP_LEFT);
    world.entity_mut(sprite).insert(bevy_ecs::hierarchy::ChildOf(parent));
    let row = placements(&world, &[parent])[0];
    assert_eq!((row.bounded, row.own, row.sprite), (1, 0, 0));
    assert_eq!((row.own_half, row.size, row.anchor), ([0.0; 3], [0.0; 2], [0.0; 2]));

    let unread = put(&mut world, Transform::IDENTITY, None, false);
    world.entity_mut(unread).insert(Sprite::default());
    assert_eq!(placements(&world, &[unread])[0].bounded, 0);
}
