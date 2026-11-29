//! A document on the screen following a point in the world: a health bar over a character, a name
//! over a head.
//!
//! # On the screen, where the point is drawn
//!
//! A [`UiFollow`] beside an entity's UI Document puts the document's top element, each frame, where
//! the camera drawing it draws a point of the entity's - its middle, moved by an offset in the
//! world's units - the element's pivot on it. So the document stays as sharp as the rest of the
//! screen's, its pixels the screen's whatever the distance, and is drawn over the world, as a
//! panel in the world is not (`super::panel`); the screen's scale and the reference resolution
//! size it as they size any document. Where the point is behind the camera, or the entity is
//! hidden, the element is moved off the screen.
//!
//! # Moved after layout
//!
//! The element is moved by its `UiTransform`, which Bevy applies after it lays the document out
//! (bevy_ui 0.20.1, `src/layout/mod.rs:357-408`), so following costs no layout, and nothing beside
//! it moves; it is written after the sheets and the clips write theirs, which it stands over. The
//! entity and the camera are placed as they are this frame, worked out from their transforms, not
//! as Bevy last propagated them, so the element keeps up with what it follows.

use bevy_camera::Camera;
use bevy_camera::visibility::InheritedVisibility;
use bevy_ecs::prelude::*;
use bevy_math::{Vec2, Vec3};
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_transform::helper::TransformHelper;
use bevy_ui::{ComputedNode, UiGlobalTransform, UiTargetCamera, UiTransform, Val2};

use super::document::{DocumentRoot, UiDocument};
use super::panel::UiPanel;
use crate::hint::Tooltip;

/// How far off the screen a followed element whose point cannot be seen is moved, in pixels.
const AWAY: f32 = 100_000.0;

/// Puts the top element of its entity's UI Document where the camera drawing it draws a point of
/// the entity's, each frame; see the module's notes.
#[derive(Component, Reflect, Clone, Debug, PartialEq)]
#[reflect(Component, Default, Clone)]
#[require(UiDocument)]
pub struct UiFollow {
    /// Where the point followed is from the entity, in the world's units and directions.
    #[reflect(@Tooltip("Where the point followed is from the entity, in world units and the world's directions: two up for over a head."))]
    pub offset: Vec3,
    /// Which point of the top element is put on it, in shares of its width and height from its
    /// top left: its bottom middle at a half and one.
    #[reflect(@Tooltip("Which point of the document's top element sits on the point followed, in shares of its width and height from its top left: 0.5, 1 is its bottom middle."))]
    pub pivot: Vec2,
}

impl Default for UiFollow {
    fn default() -> Self {
        Self { offset: Vec3::ZERO, pivot: Vec2::new(0.5, 1.0) }
    }
}

/// How far a followed document's top element was moved, in physical pixels: what is taken from
/// where it is drawn for where its layout put it.
#[derive(Component, Clone, Copy, Debug, Default, PartialEq)]
pub(crate) struct Followed {
    moved: Vec2,
}

/// Moves each followed document's top element to where its point is drawn, and puts back one no
/// longer followed; see the module's notes.
#[allow(clippy::type_complexity, reason = "what a root is drawn at, read at once")]
pub(crate) fn follow(
    mut commands: Commands,
    mut roots: Query<(
        Entity,
        &DocumentRoot,
        Option<&UiTargetCamera>,
        &ComputedNode,
        &UiGlobalTransform,
        &mut UiTransform,
        Option<&Followed>,
    )>,
    follows: Query<(&UiFollow, Option<&InheritedVisibility>), Without<UiPanel>>,
    cameras: Query<&Camera>,
    presenters: Query<&crate::pixel_camera::PixelPresenter>,
    pixels: Option<Res<crate::pixel_camera::PixelCameras>>,
    placed: TransformHelper,
) {
    for (root, shown, camera, node, drawn, mut transform, followed) in &mut roots {
        let Ok((follow, seen)) = follows.get(shown.owner) else {
            // Followed no more: back where its layout puts it.
            if followed.is_some() {
                transform.translation = Val2::ZERO;
                commands.entity(root).remove::<Followed>();
            }
            continue;
        };
        let Some(camera_entity) = camera.map(|camera| camera.0) else {
            continue;
        };
        let (Ok(camera), Ok(eye)) =
            (cameras.get(camera_entity), placed.compute_global_transform(camera_entity))
        else {
            continue;
        };
        let at = placed
            .compute_global_transform(shown.owner)
            .map_or(Vec3::ZERO, |owner| owner.translation())
            + follow.offset;
        let scale = camera.target_scaling_factor().unwrap_or(1.0);
        let size = node.size();

        // Its top left where its pivot puts the point, on a whole pixel; or off the screen. Drawn by
        // a Pixel Perfect Camera's presenter, where that camera draws the point in its picture.
        let pictured = presenters.get(camera_entity).ok().and_then(|presenter| {
            let inner = cameras.get(presenter.camera).ok()?;
            let inner_eye = placed.compute_global_transform(presenter.camera).ok()?;
            let in_picture = inner.world_to_viewport(&inner_eye, at).ok()?;
            pixels.as_ref()?.in_target(presenter.camera, in_picture)
        });
        let corner = match presenters.get(camera_entity) {
            Ok(_) => pictured,
            Err(_) => camera.world_to_viewport(&eye, at).ok().map(|drawn_at| {
                let viewport = camera.logical_viewport_rect().map_or(Vec2::ZERO, |rect| rect.min);
                (drawn_at - viewport) * scale
            }),
        }
        .filter(|_| seen.is_none_or(|seen| seen.get()))
        .map_or(Vec2::splat(-AWAY), |drawn_at| (drawn_at - follow.pivot * size).round());
        let laid = drawn.translation - followed.map_or(Vec2::ZERO, |followed| followed.moved);
        let moved = corner + size / 2.0 - laid;

        let per_pixel = node.inverse_scale_factor();
        let wanted = Val2::px(moved.x * per_pixel, moved.y * per_pixel);
        if transform.translation != wanted {
            transform.translation = wanted;
        }
        if followed.is_none_or(|followed| followed.moved != moved) {
            commands.entity(root).insert(Followed { moved });
        }
    }
}

#[cfg(test)]
mod tests;
