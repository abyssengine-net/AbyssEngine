//! A hard shadow's edge smoothed.

use bevy_color::LinearRgba;
use bevy_ecs::entity::EntityIndexMap;
use bevy_ecs::prelude::Entity;
use bevy_math::{Affine2, Vec2};
use bevy_render::sync_world::{MainEntity, MainEntityHashMap};
use bevy_ui::ResolvedBorderRadius;
use bevy_ui_render::box_shadow::{ExtractedBoxShadow, ExtractedBoxShadows};

use super::*;

/// A shadow with no blur, or less than a smooth edge's, is drawn with that much and room for it; one
/// blurred more is as it is.
#[test]
fn a_hard_shadow_is_drawn_with_a_smooth_edge() {
    let shadow = |blur: f32| ExtractedBoxShadow {
        stack_index: 0,
        transform: Affine2::IDENTITY,
        bounds: Vec2::new(100.0 + 6.0 * blur, 40.0 + 6.0 * blur),
        clip: None,
        color: LinearRgba::RED,
        radius: ResolvedBorderRadius::ZERO,
        blur_radius: blur,
        size: Vec2::new(100.0, 40.0),
    };
    let mut kept = EntityIndexMap::default();
    for (at, blur) in [0.0, 0.2, 5.0].into_iter().enumerate() {
        kept.insert(Entity::from_raw_u32(100 + at as u32).unwrap(), shadow(blur));
    }
    let mut shadows = ExtractedBoxShadows { box_shadows: MainEntityHashMap::default() };
    shadows.box_shadows.insert(MainEntity::from(Entity::PLACEHOLDER), (Entity::PLACEHOLDER, kept));
    smooth(&mut shadows);
    // Met again, as Bevy keeps what it extracted from frame to frame: as it was made the first time.
    smooth(&mut shadows);
    let drawn: Vec<&ExtractedBoxShadow> =
        shadows.box_shadows.values().flat_map(|(_, kept)| kept.values()).collect();
    let [hard, faint, soft] = drawn[..] else { unreachable!() };
    assert_eq!((hard.blur_radius, hard.bounds), (EDGE, Vec2::new(100.0, 40.0) + 6.0 * EDGE));
    assert!((faint.blur_radius - EDGE).abs() < 1e-6);
    assert!((faint.bounds - (Vec2::new(100.0, 40.0) + 6.0 * EDGE)).length() < 1e-4);
    assert_eq!((soft.blur_radius, soft.bounds), (5.0, Vec2::new(130.0, 70.0)), "as it is");
}
