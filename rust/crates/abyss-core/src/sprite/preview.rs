//! A sprite shown at another frame while the editor's Animation window has its playhead on it: the
//! frame drawn by a stand-in the engine owns, never written into the sprite itself.
//!
//! # Why a stand-in
//!
//! A frame shown by the sprite would change its image, its slice and its anchor, and a scene saved
//! meanwhile would keep them — an anchor most of all, written wherever it differs from what its
//! image says. So the sprite is left as it is: the stand-in, [`EngineOwned`] and so in no scene,
//! listed nowhere and never saved, copies its place, its size, its color, its sorting and whether
//! it is shown, every frame, and draws the frame; the sprite is only left out of what is drawn —
//! its `ViewVisibility`, which Bevy works out again each frame, is put back to hidden once Bevy has
//! (bevy_camera 0.19.1, `src/visibility/mod.rs:226-258`) — and is still picked, outlined and
//! inspected as it is. Ending the preview takes the stand-in away; nothing is put back, as nothing
//! was changed.
//!
//! The frame's slice is found through the image's sheet each frame, so a stand-in made before the
//! slices are known draws the whole image until they are.

use bevy_asset::Handle;
use bevy_camera::visibility::{InheritedVisibility, ViewVisibility, Visibility};
use bevy_ecs::prelude::*;
use bevy_image::Image;
use bevy_sprite::{Anchor, Sprite};
use bevy_transform::components::{GlobalTransform, Transform};

use super::sheet::SpriteSheets;
use super::sorting::SortingOrder;
use crate::engine::EngineOwned;
use crate::error::AbyssResult;

/// The stand-in drawing a frame of [`FramePreview::original`].
#[derive(Component, Debug, Clone)]
pub(crate) struct FramePreview {
    /// The sprite it stands in for.
    pub(crate) original: Entity,
    /// The frame's image.
    image: Handle<Image>,
    /// The image's path, which its slices are kept by.
    path: String,
    /// The slice of it, by its identity; none for the whole image.
    slice: Option<u64>,
}

/// On a sprite drawn by a stand-in: the stand-in.
#[derive(Component, Debug, Clone, Copy)]
pub(crate) struct Previewed(Entity);

/// Has `entity` drawn at the frame `path` and `slice` name — the image by its path under the asset
/// root, the slice by its identity, none for the whole image — by a stand-in, made the first time
/// and drawing from the next frame; see the module's notes. False where the entity is gone.
///
/// # Errors
///
/// What loading the image refuses.
pub fn show(
    world: &mut World,
    registry: &mut crate::asset::AssetRegistry,
    entity: Entity,
    path: &str,
    slice: Option<u64>,
) -> AbyssResult<bool> {
    if world.get_entity(entity).is_err() {
        return Ok(false);
    }

    // Held by the stand-in alone: the id is let go of at once, and goes once the stand-in does.
    let id = registry.load_image(world, path)?;
    let image = registry.image(id)?;
    let _ = registry.release(id);

    let preview =
        FramePreview { original: entity, image: image.clone(), path: path.to_owned(), slice };
    match world.get::<Previewed>(entity).map(|previewed| previewed.0) {
        Some(stand_in) if world.get_entity(stand_in).is_ok() => {
            world.entity_mut(stand_in).insert(preview);
        }
        _ => {
            let stand_in = world
                .spawn((
                    EngineOwned,
                    Sprite::from_image(image),
                    Anchor::default(),
                    Transform::default(),
                    Visibility::Hidden,
                    preview,
                ))
                .id();
            world.entity_mut(entity).insert(Previewed(stand_in));
        }
    }
    Ok(true)
}

/// Stops drawing `entity` at another frame: its stand-in taken away. False where it had none.
pub fn end(world: &mut World, entity: Entity) -> bool {
    let Some(Previewed(stand_in)) =
        world.get_entity_mut(entity).ok().and_then(|mut held| held.take::<Previewed>())
    else {
        return false;
    };
    if let Ok(held) = world.get_entity_mut(stand_in) {
        held.despawn();
    }
    true
}

/// What a stand-in draws through and copies of its sprite.
type StandIn<'a> = (
    Entity,
    &'a FramePreview,
    &'a mut Sprite,
    &'a mut Anchor,
    &'a mut Transform,
    &'a mut Visibility,
    // Every sprite has one, required with it (`super::sorting::install`).
    &'a mut SortingOrder,
);

/// What a stand-in copies of the sprite it stands in for.
type Original<'a> = (
    Option<&'a GlobalTransform>,
    Option<&'a Sprite>,
    Option<&'a Anchor>,
    Option<&'a SortingOrder>,
    Option<&'a InheritedVisibility>,
);

/// Gives each stand-in what its sprite has now — where it is, its sprite but for the frame, its
/// sorting, whether it is shown — and the frame's slice through the image's sheet, written only
/// where it changed; a stand-in whose sprite has gone goes too, and a sprite whose stand-in has gone
/// is drawn again.
pub(crate) fn follow(
    mut commands: Commands,
    mut stand_ins: Query<StandIn<'_>>,
    originals: Query<Original<'_>, Without<FramePreview>>,
    previewed: Query<(Entity, &Previewed)>,
    sheets: Option<Res<SpriteSheets>>,
) {
    for (stand_in, preview, mut sprite, mut anchor, mut transform, mut visibility, mut sorting) in
        &mut stand_ins
    {
        let Ok((placed, original, pivot, sorted, inherited)) = originals.get(preview.original)
        else {
            commands.entity(stand_in).despawn();
            continue;
        };

        let atlas = preview
            .slice
            .zip(sheets.as_deref())
            .and_then(|(id, sheets)| sheets.atlas_of(&preview.path, id));
        let mut drawn = original.cloned().unwrap_or_default();
        drawn.image = preview.image.clone();
        drawn.rect = None;
        drawn.texture_atlas = atlas.as_ref().map(|(atlas, _)| atlas.clone());
        if !same(&sprite, &drawn) {
            *sprite = drawn;
        }

        let wanted = atlas.map_or_else(|| pivot.copied().unwrap_or_default(), |(_, at)| Anchor(at));
        if *anchor != wanted {
            *anchor = wanted;
        }

        let (scale, rotation, translation) =
            placed.copied().unwrap_or_default().to_scale_rotation_translation();
        let moved = Transform { translation, rotation, scale };
        if *transform != moved {
            *transform = moved;
        }

        let shown = if inherited.is_none_or(|inherited| inherited.get()) {
            Visibility::Inherited
        } else {
            Visibility::Hidden
        };
        if *visibility != shown {
            *visibility = shown;
        }

        let sorted = sorted.copied().unwrap_or_default();
        if *sorting != sorted {
            *sorting = sorted;
        }
    }

    for (entity, Previewed(stand_in)) in &previewed {
        if !stand_ins.contains(*stand_in) {
            commands.entity(entity).remove::<Previewed>();
        }
    }
}

/// Whether two sprites draw alike: `Sprite` cannot be compared whole.
fn same(a: &Sprite, b: &Sprite) -> bool {
    a.image == b.image
        && a.texture_atlas == b.texture_atlas
        && a.color == b.color
        && a.flip_x == b.flip_x
        && a.flip_y == b.flip_y
        && a.custom_size == b.custom_size
        && a.rect == b.rect
        && a.image_mode == b.image_mode
}

/// Leaves out of what is drawn every sprite a stand-in draws: in `Last`, after Bevy has worked out
/// what is seen in `PostUpdate` and before the frame is copied out to be drawn.
fn hide(mut previewed: Query<&mut ViewVisibility, With<Previewed>>) {
    for mut visibility in &mut previewed {
        *visibility = ViewVisibility::HIDDEN;
    }
}

/// That the stand-ins' systems are in a world, which [`install`] is reached for more than once: a
/// system twice in a schedule cannot be ordered against.
#[derive(Resource, Default)]
struct Installed;

/// Installs the stand-ins' systems into `app`, once however often it is called.
pub(crate) fn install(app: &mut bevy_app::App) {
    use bevy_ecs::schedule::IntoScheduleConfigs;

    if app.world().contains_resource::<Installed>() {
        return;
    }
    app.init_resource::<Installed>();
    let follow = follow
        .after(crate::animation::AnimatorsSettled)
        .before(bevy_transform::TransformSystems::Propagate);
    // After the model preview places what it draws, which moves transforms too, where there is one.
    #[cfg(feature = "editor")]
    let follow = follow.after(crate::preview::place);
    app.add_systems(bevy_app::PostUpdate, follow);
    app.add_systems(bevy_app::Last, hide);
}

#[cfg(test)]
mod tests;
