//! A UI document instantiated from code under an element of another during play: a template
//! instance, such as a card in a panel of cards, created and removed as the game's list changes.
//!
//! # Part of the document it is in
//!
//! A template is any UI document. Its instance is built under an element like a prefab instance,
//! with that element as its parent, and then taken into the element's document: every entity of
//! it is marked a [`DocumentPart`] of that document, so its elements' events are reported, a modal
//! document holding the game holds it as its own, keys and a gamepad reach it, and the hierarchy
//! hides it like the rest of the document. It stays under its element, where Bevy's UI lays it
//! out with its surroundings: it is not a root, and no camera is named for it
//! (`super::document::show`, which does not show a template instance).
//!
//! # Styled by both
//!
//! Its sheet is composed from the theme, the sheets of the document it was made in, then its own,
//! so the containing document can say where it goes (`.cards > .card`) and its own sheets reach
//! nothing outside it: bevy_flair styles an element by the sheet of the nearest ancestor that has
//! one (bevy_flair_style 0.8.1, `src/systems.rs:147-163`), which for anything inside the instance
//! is the instance's own.
//!
//! # No Tab group of its own
//!
//! It is part of its document's: its elements navigate by direction like the document's, and
//! focus stays where it is when it is created.
//!
//! # Placed in a document's file
//!
//! A template placed in a document in the editor is built with it, a prefab instance inside the
//! document's, and shown with it: part of it from the start, and styled like one made from code
//! where it names sheets of its own (`super::style::prepare_within`). One naming none is the
//! document's elements as they are, styled by its sheets.

use bevy_ecs::prelude::*;

use super::document::{DocumentPart, tree};
use crate::{AbyssError, AbyssResult};

/// The top of a template's instance taken into a document shown.
#[derive(Component, Clone, Copy, Debug, PartialEq, Eq)]
pub struct TemplateRoot {
    /// The root of the document it is part of.
    pub host: Entity,
}

/// Takes the instance built under `root` into the document its parent element is part of, and
/// readies it as that document's own elements are readied: what they do heard, directions given,
/// styled by its sheets after that document's. The root of that document.
///
/// Once: an instance taken in already says which document it is part of.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] when `root` is no entity; [`AbyssError::InvalidPlacement`] when
/// it is under no element of a document shown.
pub fn show(world: &mut World, root: Entity) -> AbyssResult<Entity> {
    if world.get_entity(root).is_err() {
        return Err(AbyssError::EntityNotFound(root.to_bits()));
    }
    if let Some(shown) = world.get::<TemplateRoot>(root) {
        return Ok(shown.host);
    }
    let Some(host) = world
        .get::<ChildOf>(root)
        .map(ChildOf::parent)
        .and_then(|parent| world.get::<DocumentPart>(parent).map(|part| part.root))
    else {
        return Err(AbyssError::InvalidPlacement(
            "a template's instance is made under an element of a document shown".to_owned(),
        ));
    };

    let parts = tree(world, root);
    for &part in &parts {
        world.entity_mut(part).insert(DocumentPart { root: host });
    }
    world.entity_mut(root).insert(TemplateRoot { host });
    super::controls::prepare(world, &parts);
    super::navigation::directions(world, &parts);

    // Styled after the nearest above it with a sheet of the engine's: its document, or an instance
    // it was made in; and a template placed in it, as its file has it, after it.
    let styled = super::style::styled_above(world, root);
    super::style::prepare(world, root, &parts, styled);
    super::style::prepare_within(world, root, &parts);
    Ok(host)
}
