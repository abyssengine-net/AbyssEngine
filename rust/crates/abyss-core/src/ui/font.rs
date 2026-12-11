//! An element's font set by the game's code: a font file's, or what an importer made of a file, by
//! its path, read through the asset server as a sheet's `@font-face` reads it, so a font in a pack
//! mounted is found there and one imported by its extension's loader
//! (`super::imported_fonts`).

use bevy_asset::{AssetServer, Handle};
use bevy_ecs::prelude::*;
use bevy_text::{Font, FontSource, TextFont};

use crate::{AbyssError, AbyssResult};

/// Has an element's text drawn in the font at `path`, a path as the engine names one, giving it a
/// `TextFont` where it carries none. What it is drawn in already is no change. On an element shown,
/// held over its sheets' `font-family` ([`super::style::hold`]), so its document's font is not put
/// back; its runs' fonts follow it (`super::rich_text`).
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and [`AbyssError::InvalidUiRequest`]
/// for a world that reads no assets.
pub fn set_font(world: &mut World, entity: Entity, path: &str) -> AbyssResult<()> {
    let server = world.get_resource::<AssetServer>().cloned().ok_or_else(|| {
        AbyssError::InvalidUiRequest(format!("{path} cannot be read: the world reads no assets"))
    })?;
    let handle: Handle<Font> = server.load(crate::packages::to_bevy(path));
    let mut found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    let changed = match found.get_mut::<TextFont>() {
        Some(mut font) => {
            let same = matches!(&font.font, FontSource::Handle(held) if held.id() == handle.id());
            if !same {
                font.font = FontSource::Handle(handle);
            }
            !same
        }
        None => {
            found.insert(TextFont { font: FontSource::Handle(handle), ..TextFont::default() });
            true
        }
    };
    super::style::hold(world, entity, &["font-family"], changed);
    Ok(())
}
