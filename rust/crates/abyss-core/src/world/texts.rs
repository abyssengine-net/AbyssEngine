//! What a world does with texts: making and reading them, and noting where a component holds them.
//! See [`crate::text`].

use bevy_ecs::component::ComponentId;

use super::AbyssWorld;
use crate::error::{AbyssError, AbyssResult};
use crate::layout::{FieldDescriptor, FieldKind};
use crate::text::{SharedStore, TextHandle, Texts};

impl AbyssWorld {
    /// A handle to `text`, held by the world until nothing holds it; see [`crate::text`]. Zero for
    /// an empty text.
    pub fn make_text(&self, text: &str) -> TextHandle {
        crate::text::lock(&self.texts).make(text)
    }

    /// The world's store of texts, to make and read them from any thread under its own lock.
    pub fn text_store(&self) -> SharedStore {
        self.texts.clone()
    }

    /// The text a handle names: empty for zero.
    ///
    /// # Errors
    ///
    /// [`AbyssError::TextGone`] for a handle whose text has been let go of, or that names none.
    pub fn text_of(&self, text: TextHandle) -> AbyssResult<String> {
        if text == 0 {
            return Ok(String::new());
        }

        crate::text::lock(&self.texts)
            .read(text)
            .map(str::to_owned)
            .ok_or(AbyssError::TextGone(text))
    }

    /// How many sweeps have let go of a text; see [`crate::text::Store::swept`].
    pub fn texts_swept(&self) -> u64 {
        crate::text::lock(&self.texts).swept()
    }

    /// Notes where a declared component's fields hold a text, or a list's items' do, so a sweep
    /// looks there and a kept copy holds them; see [`crate::text`].
    pub(crate) fn hold_texts(&mut self, component: u32, fields: &[FieldDescriptor], items: bool) {
        let offsets: Vec<u32> = fields
            .iter()
            .filter(|field| field.kind == FieldKind::Text)
            .flat_map(|field| (0..field.count).map(move |at| field.offset + (at * 8)))
            .collect();
        if offsets.is_empty() || self.texts().is_err() {
            return;
        }

        let Ok(world) = self.try_bevy_world_mut() else { return };
        let mut texts = world.resource_mut::<Texts>();
        let id = ComponentId::new(component as usize);
        if items {
            texts.hold_in_items(id, offsets);
        } else {
            texts.hold_in(id, offsets);
        }
    }

    /// The world's texts, made the first time they are needed; the resource holding them is held on
    /// an entity of its own, which the engine counts as its own.
    fn texts(&mut self) -> AbyssResult<()> {
        let store = self.texts.clone();
        let world = self.try_bevy_world_mut()?;
        if world.get_resource::<Texts>().is_none() {
            world.insert_resource(Texts::sharing(store));
            self.count_as_internal(1);
        }

        Ok(())
    }
}
