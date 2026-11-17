//! A sprite drawn at another frame by a stand-in: the stand-in the engine's, following the sprite,
//! showing the frame's slice; the sprite left as it was, but for not being drawn; and the stand-in
//! gone as the preview ends or the sprite does.

use bevy_camera::visibility::{InheritedVisibility, ViewVisibility, Visibility};
use bevy_color::Color;
use bevy_ecs::prelude::*;
use bevy_math::{Quat, Vec2, Vec3};
use bevy_sprite::{Anchor, Sprite};
use bevy_transform::components::Transform;

use super::{FramePreview, Previewed};
use crate::engine::EngineOwned;
use crate::sprite::sheet::id_text;
use crate::sprite::sorting::SortingOrder;
use crate::world::{AbyssWorld, WorldSetup};

const COIN: u64 = 0x0123_4567_89ab_cdef;
const SLIME: u64 = 0x0fed_cba9_8765_4321;

/// A project of an image cut into two slices, the second's pivot at its foot.
fn project(name: &str) -> (AbyssWorld, std::path::PathBuf) {
    let root = std::env::temp_dir().join(format!("abyss-preview-{name}-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("sprites")).unwrap();
    let checker = include_bytes!("../../../../../../assets/textures/checker.png");
    std::fs::write(root.join("sprites/sheet.png"), checker).unwrap();
    std::fs::write(root.join("sprites/whole.png"), checker).unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
    let slices = serde_json::json!({
        "size": [64, 64],
        "slices": [
            { "id": id_text(COIN), "name": "coin", "rect": [0, 0, 32, 32] },
            { "id": id_text(SLIME), "name": "slime", "rect": [32, 32, 32, 32], "pivot": [0.0, -0.5] },
        ],
    })
    .to_string();
    world.use_sprite_sheet("sprites/sheet.png", Some(&slices)).unwrap();
    (world, root)
}

fn frame(world: &mut AbyssWorld) {
    world.update_bevy().unwrap();
    world.tick();
}

/// The stand-in drawing `entity`, if it has one.
fn stand_in(world: &mut AbyssWorld, entity: Entity) -> Option<Entity> {
    world.bevy_world().get::<Previewed>(entity).map(|previewed| previewed.0)
}

#[test]
fn a_frame_is_drawn_by_a_stand_in_and_the_sprite_is_left_as_it_was() {
    let (mut world, root) = project("drawn");
    let (sprite_id, ..) = world.component_lookup("Sprite").unwrap();
    let whole = world.load_image("sprites/whole.png").unwrap();
    let placed = Transform::from_xyz(5.0, 6.0, 1.0)
        .with_rotation(Quat::from_rotation_z(0.5))
        .with_scale(Vec3::splat(2.0));
    let entity = world
        .bevy_world_mut()
        .spawn((
            placed,
            Anchor(Vec2::new(0.25, 0.25)),
            SortingOrder { layer: 7, order: 3 },
            ViewVisibility::default(),
        ))
        .id();
    world.set_sprite_image(entity.to_bits(), whole).unwrap();
    world.bevy_world_mut().get_mut::<Sprite>(entity).unwrap().flip_x = true;
    frame(&mut world);
    let before = world.read_choices(entity.to_bits(), sprite_id).unwrap();
    let images = world.assets().image_count();

    assert_eq!(
        world.preview_sprite_frame(entity.to_bits(), "sprites/sheet.png", Some(SLIME)),
        Ok(true)
    );
    // Two frames: the slice's pivot is the stand-in's own, not the sheet's put back each frame.
    frame(&mut world);
    frame(&mut world);
    let shown = stand_in(&mut world, entity).expect("a stand-in");
    let bevy = world.bevy_world();
    assert!(bevy.get::<EngineOwned>(shown).is_some(), "the engine's, so in no scene");
    let drawn = bevy.get::<Sprite>(shown).unwrap();
    assert_ne!(drawn.image, bevy.get::<Sprite>(entity).unwrap().image, "the frame's image");
    assert_eq!(drawn.texture_atlas.as_ref().map(|atlas| atlas.index), Some(1), "the frame's slice");
    assert!(drawn.flip_x, "the rest of the sprite as it is");
    assert_eq!(
        bevy.get::<Anchor>(shown).unwrap().as_vec(),
        Vec2::new(0.0, -0.5),
        "the slice's pivot"
    );
    assert_eq!(bevy.get::<SortingOrder>(shown), Some(&SortingOrder { layer: 7, order: 3 }));
    let at = bevy.get::<Transform>(shown).unwrap();
    assert!(at.translation.abs_diff_eq(placed.translation, 1e-4), "{at:?}");
    assert!(
        at.rotation.abs_diff_eq(placed.rotation, 1e-4) && at.scale.abs_diff_eq(placed.scale, 1e-4)
    );

    // The sprite itself: its image, its slice and its anchor as they were, and what a scene keeps.
    let original = bevy.get::<Sprite>(entity).unwrap();
    assert_eq!((original.texture_atlas.is_none(), original.flip_x), (true, true));
    assert_eq!(bevy.get::<Anchor>(entity).unwrap().as_vec(), Vec2::new(0.25, 0.25));
    assert_eq!(world.sprite_image(entity.to_bits()), Some(whole));
    assert_eq!(world.read_choices(entity.to_bits(), sprite_id).unwrap(), before);

    // Another frame: the same stand-in.
    world.preview_sprite_frame(entity.to_bits(), "sprites/sheet.png", Some(COIN)).unwrap();
    frame(&mut world);
    assert_eq!(stand_in(&mut world, entity), Some(shown));
    let drawn = world.bevy_world().get::<Sprite>(shown).unwrap();
    assert_eq!(drawn.texture_atlas.as_ref().map(|atlas| atlas.index), Some(0));
    world.preview_sprite_frame(entity.to_bits(), "sprites/whole.png", None).unwrap();
    frame(&mut world);
    let drawn = world.bevy_world().get::<Sprite>(shown).unwrap();
    assert!(drawn.texture_atlas.is_none(), "whole");
    assert_eq!(drawn.image, world.bevy_world().get::<Sprite>(entity).unwrap().image);

    // It follows the sprite as it moves, and as its color changes.
    world.bevy_world_mut().get_mut::<Transform>(entity).unwrap().translation =
        Vec3::new(-3.0, 0.0, 0.0);
    world.bevy_world_mut().get_mut::<Sprite>(entity).unwrap().color = Color::srgb(1.0, 0.0, 0.0);
    frame(&mut world);
    frame(&mut world);
    let at = world.bevy_world().get::<Transform>(shown).unwrap().translation;
    assert!(at.abs_diff_eq(Vec3::new(-3.0, 0.0, 0.0), 1e-4), "{at}");
    let tint = world.bevy_world().get::<Sprite>(shown).unwrap().color;
    assert_eq!(tint, Color::srgb(1.0, 0.0, 0.0));

    // Ended: the stand-in gone, the sprite drawn again, and the frames' images let go of.
    assert_eq!(world.end_sprite_preview(entity.to_bits()), Ok(true));
    assert_eq!(world.end_sprite_preview(entity.to_bits()), Ok(false), "nothing to end");
    frame(&mut world);
    frame(&mut world);
    assert!(world.bevy_world().get_entity(shown).is_err());
    assert!(world.bevy_world().get::<Previewed>(entity).is_none());
    assert_eq!(world.assets().image_count(), images, "held by the stand-in alone");
    let _ = std::fs::remove_dir_all(&root);
}

/// A sprite inside a sorting group is drawn at another frame by a stand-in drawn in that group, so
/// the frame comes where the sprite would among the rest of its character.
#[test]
fn a_stand_in_is_drawn_in_its_sprites_sorting_group() {
    use crate::sprite::SortingGroup;
    use crate::sprite::sorting::GroupMembers;

    let (mut world, root) = project("grouped");
    let character =
        world.bevy_world_mut().spawn((SortingGroup::default(), Transform::default())).id();
    let entity = world
        .bevy_world_mut()
        .spawn((Sprite::default(), Transform::default(), ViewVisibility::default()))
        .insert(bevy_ecs::hierarchy::ChildOf(character))
        .id();
    // A frame first, so the stand-in is all that comes when it does.
    frame(&mut world);
    world.preview_sprite_frame(entity.to_bits(), "sprites/sheet.png", Some(COIN)).unwrap();
    frame(&mut world);
    let shown = stand_in(&mut world, entity).unwrap();
    let members = world.bevy_world().resource::<GroupMembers>();
    assert_eq!(members.groups(shown), Some((character, &[character][..])));
    let _ = std::fs::remove_dir_all(&root);
}

#[test]
fn a_previewed_sprite_is_not_drawn_and_its_stand_in_goes_with_it() {
    let (mut world, root) = project("hidden");
    let entity = world
        .bevy_world_mut()
        .spawn((Sprite::default(), Transform::default(), ViewVisibility::default()))
        .id();
    world.preview_sprite_frame(entity.to_bits(), "sprites/sheet.png", Some(COIN)).unwrap();

    // Left out of what is drawn whatever Bevy worked out, after Bevy has.
    *world.bevy_world_mut().get_mut::<ViewVisibility>(entity).unwrap() = ViewVisibility::VISIBLE;
    frame(&mut world);
    assert!(!world.bevy_world().get::<ViewVisibility>(entity).unwrap().get());

    // Not shown where the sprite is not.
    let shown = stand_in(&mut world, entity).unwrap();
    world.bevy_world_mut().entity_mut(entity).insert(InheritedVisibility::HIDDEN);
    frame(&mut world);
    assert_eq!(world.bevy_world().get::<Visibility>(shown), Some(&Visibility::Hidden));

    // Its stand-in taken away by something else: another made at once, before a frame has passed,
    // and the sprite drawn again where none is asked for.
    world.bevy_world_mut().entity_mut(shown).despawn();
    world.preview_sprite_frame(entity.to_bits(), "sprites/sheet.png", Some(COIN)).unwrap();
    let again = stand_in(&mut world, entity).unwrap();
    assert_ne!(again, shown);
    world.bevy_world_mut().entity_mut(again).despawn();
    frame(&mut world);
    assert!(world.bevy_world().get::<Previewed>(entity).is_none());
    world.preview_sprite_frame(entity.to_bits(), "sprites/sheet.png", Some(COIN)).unwrap();
    frame(&mut world);
    let shown = stand_in(&mut world, entity).unwrap();

    // The sprite gone: its stand-in goes too.
    world.bevy_world_mut().entity_mut(entity).despawn();
    frame(&mut world);
    assert!(world.bevy_world().get_entity(shown).is_err());
    let left: Vec<Entity> = world
        .bevy_world_mut()
        .query_filtered::<Entity, With<FramePreview>>()
        .iter(world.bevy_world())
        .collect();
    assert!(left.is_empty());

    // An entity that is not there, and a path outside the assets.
    assert_eq!(world.preview_sprite_frame(entity.to_bits(), "sprites/sheet.png", None), Ok(false));
    assert!(world.preview_sprite_frame(entity.to_bits(), "../sheet.png", None).is_err());
    let _ = std::fs::remove_dir_all(&root);
}
