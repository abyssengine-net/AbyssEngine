//! A UI element's image, kept as a sprite's is.
//!
//! Bevy's `ImageNode` draws an image in an element (bevy_ui 0.19.1, `src/widget/image.rs:14-45`),
//! and holds it as a handle, which reflection cannot write out. So, as for a sprite
//! ([`crate::sprite`]), the engine keeps it among the element's choices, at [`IMAGE_CHOICE`], in the
//! same form: `null` for none - Bevy's transparent image, which an `ImageNode` draws until it is
//! given one (`src/widget/image.rs:47-70`) - `{"shape":"Circle"}` for one of the engine's shapes, and
//! `{"image":"ui/logo.png","guid":"..."}` for a file, found by its identity where the asset index knows
//! it. A document, a scene and a pack write it and read it back as they do a sprite's.

use bevy_ecs::component::ComponentId;
use bevy_ecs::prelude::*;
use bevy_ui::widget::ImageNode;

use crate::{AbyssError, AbyssResult};

/// Where an `ImageNode` keeps its image among its choices: where a sprite keeps its.
pub const IMAGE_CHOICE: &str = crate::sprite::IMAGE_CHOICE;

/// Whether `component` is Bevy's `ImageNode`.
pub(crate) fn is_image_node(world: &World, component: ComponentId) -> bool {
    world.components().get_info(component).and_then(|info| info.type_id())
        == Some(core::any::TypeId::of::<ImageNode>())
}

/// Whether two entities' elements draw the same image and the same part of it, or neither has an
/// `ImageNode`: what tells a scene whether a load gives an element its image as it is, which
/// reflection cannot read (`crate::implied`).
pub(crate) fn same_image(world: &World, entity: Entity, other: Entity) -> bool {
    let drawn =
        |entity| world.get::<ImageNode>(entity).map(|node| (&node.image, &node.texture_atlas));
    drawn(entity) == drawn(other)
}

/// The image an element draws, as a document keeps it ([`crate::sprite::image_written`]). `None` for
/// an entity with no `ImageNode`, and for an image the engine neither made nor read from a file.
pub(crate) fn image_choice(
    world: &World,
    registry: &crate::asset::AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let node = world.get_entity(entity).ok()?.get::<ImageNode>()?;
    crate::sprite::image_written(registry, &node.image, &bevy_image::TRANSPARENT_IMAGE_HANDLE)
        .map(|written| written.to_string())
}

/// Has an element draw the image `json` names, as [`image_choice`] writes one, giving it an
/// `ImageNode` drawing it if it carries none.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no image that way, what reading the file refuses,
/// and [`AbyssError::EntityNotFound`] for an entity that is gone.
pub(crate) fn choose_image(
    world: &mut World,
    registry: &mut crate::asset::AssetRegistry,
    entity: Entity,
    json: &str,
) -> AbyssResult<()> {
    let invalid = |why: &str| AbyssError::InvalidChoice(format!("a UI image {why}: {json}"));
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("is not JSON"))?;
    let (image, _) = crate::sprite::image_named(world, registry, &value, &invalid)?;
    let handle = if image == crate::asset::NO_ASSET {
        bevy_image::TRANSPARENT_IMAGE_HANDLE
    } else {
        registry.image(image)?
    };

    let mut found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    match found.get_mut::<ImageNode>() {
        Some(mut node) if node.image != handle => node.image = handle,
        Some(_) => {}
        None => {
            found.insert(ImageNode::new(handle));
        }
    }
    Ok(())
}

/// Has an element draw the image of id `image` the caller holds - one the game made or loaded - or
/// the rectangle `region` of it, its left, top, right and bottom in the image's pixels, giving it an
/// `ImageNode` if it carries none: an icon of a sheet of them, a cell of an atlas.
/// [`crate::asset::NO_ASSET`] draws none, Bevy's transparent image, as an element given no image
/// does. What is drawn already is no change. On an element shown, held over its sheets' rules
/// ([`super::style::hold`]), so its document's image is not put back.
///
/// # Errors
///
/// [`AbyssError::InvalidUiRequest`] for a region that is no rectangle - a number that is not one,
/// a corner left of or above the image, or one past the other - what
/// [`AssetRegistry::image`](crate::asset::AssetRegistry::image) refuses for an id that names no
/// image, and [`AbyssError::EntityNotFound`] for an entity that is gone.
pub fn set_image(
    world: &mut World,
    registry: &crate::asset::AssetRegistry,
    entity: Entity,
    image: u64,
    region: Option<[f32; 4]>,
) -> AbyssResult<()> {
    let rect = match region {
        None => None,
        Some([left, top, right, bottom]) => {
            let numbers = [left, top, right, bottom].iter().all(|side| side.is_finite());
            if !numbers || left < 0.0 || top < 0.0 || right <= left || bottom <= top {
                return Err(AbyssError::InvalidUiRequest(format!(
                    "a region of an image is a rectangle in its pixels, its right past its left and its bottom below its top: {left}, {top}, {right}, {bottom} is none"
                )));
            }
            Some(bevy_math::Rect::new(left, top, right, bottom))
        }
    };
    let handle = if image == crate::asset::NO_ASSET {
        bevy_image::TRANSPARENT_IMAGE_HANDLE
    } else {
        registry.image(image)?
    };

    let mut found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    let changed = match found.get_mut::<ImageNode>() {
        Some(mut node) => {
            let changed = node.image != handle || node.rect != rect;
            if node.image != handle {
                node.image = handle;
            }
            if node.rect != rect {
                node.rect = rect;
            }
            changed
        }
        None => {
            found.insert(ImageNode { rect, ..ImageNode::new(handle) });
            true
        }
    };
    super::style::hold(world, entity, &["-bevy-image", "-bevy-image-rect"], changed);
    Ok(())
}
