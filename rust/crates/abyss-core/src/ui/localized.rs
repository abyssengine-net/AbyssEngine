//! A text the engine fills from a game's strings. [`LocalizedText`] names an entry of a string
//! table, and the element's `Text` says it in the language in use: again as the language changes or
//! the strings do, and nothing done in a frame where neither moved.
//!
//! # What the document wrote is kept
//!
//! The text filled in is the language's, and a file is written in none: so what the element was
//! written as is kept beside it ([`WrittenText`]), and is what a file keeps of it (see
//! `AbyssWorld::read_choices`), what shows while the game is not localized, and what comes back
//! when the element stops being localized. A document saved while the editor shows it in Russian
//! keeps its own words. Text written over a filled one, by a scene loaded or the editor, is the
//! element's words from then on, and is filled over again.

use bevy_app::App;
use bevy_ecs::prelude::*;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_ui::widget::Text;

use crate::hint::Tooltip;
use crate::localization::{Argument, Kind, Localization, table_of};

/// An element's text, filled by the engine from a string table's entry in the language in use.
#[derive(Component, Reflect, Clone, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
#[component(on_remove = stopped)]
pub struct LocalizedText {
    /// The string table, by its asset identity as a file writes it: thirty-two hex digits.
    #[reflect(@Tooltip("The string table, by its identity."))]
    pub table: String,
    /// The table's entry, by the identity it was given as it was made.
    #[reflect(@Tooltip("The table's entry, by its identity."))]
    pub entry: u32,
    /// The entry's name, `Menu.Play`, shown where no language has it.
    #[reflect(@Tooltip("The entry's name, shown where no language has it."))]
    pub name: String,
}

/// What a localized text's arguments are filled with, as the game's code gave them: each name, its
/// value as text and its kind, `("count", "5", Number)`. A file keeps none.
#[derive(Component, Clone, Debug, Default, PartialEq, Eq)]
pub struct LocalizedArguments(pub Vec<(String, String, Kind)>);

/// What a localized element's text was written as, and what it was last filled with.
#[derive(Component, Clone, Debug, Default, PartialEq, Eq)]
pub(crate) struct WrittenText {
    pub(crate) written: String,
    pub(crate) shown: String,
}

/// Adds localized texts to a world with an interface.
pub(crate) fn install(app: &mut App) {
    app.register_type::<LocalizedText>();
    app.add_systems(
        bevy_app::PostUpdate,
        fill.after(crate::animation::AnimatorsSettled)
            // Before a panel is made again, which takes the world, so it shows the text filled.
            .before(super::panel::make)
            .before(bevy_ui::UiSystems::Prepare),
    );
}

/// What a localized element's text was written as, where it is one: what a file keeps of it.
pub(crate) fn written(world: &World, entity: Entity) -> Option<&str> {
    world.get::<WrittenText>(entity).map(|kept| kept.written.as_str())
}

/// Fills each localized text that needs it: every one as the language or the strings change, else
/// those named again, given other arguments, or written over since.
#[allow(clippy::type_complexity, reason = "one query, of what a localized text is filled from")]
pub(crate) fn fill(
    mut commands: Commands,
    localization: Option<Res<Localization>>,
    mut told: Local<Option<u64>>,
    mut texts: Query<(
        Entity,
        Ref<LocalizedText>,
        Option<Ref<LocalizedArguments>>,
        &mut Text,
        Option<&mut WrittenText>,
    )>,
) {
    let Some(localization) = localization else {
        return;
    };
    let all = *told != Some(localization.version());
    *told = Some(localization.version());
    for (entity, localized, arguments, mut text, kept) in &mut texts {
        // Written over since it was filled, or never filled: what it says is its words now.
        let rewritten = match &kept {
            Some(kept) => text.is_changed() && text.0 != kept.shown,
            None => true,
        };
        if !(all
            || rewritten
            || localized.is_changed()
            || arguments.as_ref().is_some_and(Ref::is_changed))
        {
            continue;
        }
        let written = match &kept {
            Some(kept) if !rewritten => kept.written.clone(),
            _ => text.0.clone(),
        };
        let shown = said(&localization, &localized, arguments.as_deref(), &written);
        if text.0 != shown {
            text.0.clone_from(&shown);
        }
        match kept {
            Some(mut kept) => *kept = WrittenText { written, shown },
            None => {
                commands.entity(entity).insert(WrittenText { written, shown });
            }
        }
    }
}

/// What a localized text says: its entry in the language in use, filled with its arguments; its
/// name where no language it is looked for in has it; its own words while the game is not localized.
pub fn said(
    localization: &Localization,
    localized: &LocalizedText,
    arguments: Option<&LocalizedArguments>,
    written: &str,
) -> String {
    if !localization.is_enabled() {
        return written.to_owned();
    }
    let given: Vec<Argument> = arguments
        .map(|given| {
            given
                .0
                .iter()
                .map(|(name, value, kind)| (name.as_str(), value.as_str(), *kind))
                .collect()
        })
        .unwrap_or_default();
    table_of(&localized.table)
        .and_then(|table| localization.format((table, localized.entry), &given))
        .unwrap_or_else(|| {
            if localized.name.is_empty() { written.to_owned() } else { localized.name.clone() }
        })
}

/// Runs as the component goes, a hook rather than an observer: an observer is an entity, and one
/// made as every world starts moves every entity made after it. The queued work runs once it is
/// gone, and sees the element as it is left.
fn stopped(mut world: bevy_ecs::world::DeferredWorld, context: bevy_ecs::lifecycle::HookContext) {
    let entity = context.entity;
    world.commands().queue(move |world: &mut World| unfill(world, entity));
}

/// Gives an element that stopped being localized its own words back.
fn unfill(world: &mut World, entity: Entity) {
    let Ok(mut found) = world.get_entity_mut(entity) else {
        return;
    };
    if found.contains::<LocalizedText>() {
        return;
    }
    if let Some(kept) = found.take::<WrittenText>()
        && let Some(mut text) = found.get_mut::<Text>()
        && text.0 == kept.shown
    {
        text.0 = kept.written;
    }
    found.remove::<LocalizedArguments>();
}

/// Makes an element's text the entry `(table, entry)` of the game's strings, named `name`, filled
/// with `arguments`: filled now, and again as the language changes. Its words as they are now are
/// what it was written as, unless it was localized already.
///
/// # Errors
///
/// [`crate::AbyssError::EntityNotFound`] when `entity` is none.
pub fn localize(
    world: &mut World,
    entity: Entity,
    table: &str,
    entry: u32,
    name: &str,
    arguments: Vec<(String, String, Kind)>,
) -> crate::AbyssResult<()> {
    let localized = LocalizedText { table: table.to_owned(), entry, name: name.to_owned() };
    let mut found = world
        .get_entity_mut(entity)
        .map_err(|_| crate::AbyssError::EntityNotFound(entity.to_bits()))?;
    if found.get::<LocalizedText>() != Some(&localized) {
        found.insert(localized.clone());
    }
    if arguments.is_empty() {
        found.remove::<LocalizedArguments>();
    } else if found.get::<LocalizedArguments>().is_none_or(|given| given.0 != arguments) {
        found.insert(LocalizedArguments(arguments));
    }
    let text = match found.get::<Text>() {
        Some(text) => text.0.clone(),
        None => {
            found.insert(Text::new(String::new()));
            String::new()
        }
    };
    let written = found
        .get::<WrittenText>()
        .filter(|kept| kept.shown == text)
        .map_or(text, |kept| kept.written.clone());

    // Filled now, so what the element says is read back at once, as code that gave it expects.
    if let Some(localization) = world.get_resource::<Localization>() {
        let shown =
            said(localization, &localized, world.get::<LocalizedArguments>(entity), &written);
        let mut found = world.entity_mut(entity);
        if let Some(mut text) = found.get_mut::<Text>()
            && text.0 != shown
        {
            text.0.clone_from(&shown);
        }
        found.insert(WrittenText { written, shown });
    }
    Ok(())
}

#[cfg(test)]
mod tests;
