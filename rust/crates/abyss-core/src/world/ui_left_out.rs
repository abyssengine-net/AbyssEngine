//! The interface's calls every game makes - as it starts, and each frame - for a game built without
//! the engine's interface (`crate::ui`): `Abyss.Core/Player.cs` gives every game its theme and
//! reference resolution, and its `GameUi` asks each frame what its documents did and which a scene
//! wants shown. Here there is nothing to style, hear or show, so a game with no interface runs as
//! it would with one; what would show a document says the game was built without it, as only a
//! game with none is.

use super::*;

impl AbyssWorld {
    /// A game built without the interface has no document to show.
    ///
    /// # Errors
    ///
    /// [`AbyssError::LeftOutOfBuild`] always.
    pub fn show_ui_document(&mut self, _root: u64, _owner: u64) -> AbyssResult<()> {
        Err(AbyssError::LeftOutOfBuild("abyss_ui_show", "ui"))
    }

    /// A game built without the interface has no template to show.
    ///
    /// # Errors
    ///
    /// [`AbyssError::LeftOutOfBuild`] always.
    pub fn show_ui_template(&mut self, _root: u64) -> AbyssResult<u64> {
        Err(AbyssError::LeftOutOfBuild("abyss_ui_show_template", "ui"))
    }

    /// Expects nothing: `root` or `owner` zero, which forgets what was expected, is what a game
    /// with no document says.
    ///
    /// # Errors
    ///
    /// [`AbyssError::LeftOutOfBuild`] for a document to show.
    pub fn expect_ui_document(&mut self, root: u64, owner: u64) -> AbyssResult<()> {
        if root == 0 || owner == 0 {
            Ok(())
        } else {
            Err(AbyssError::LeftOutOfBuild("abyss_ui_expect", "ui"))
        }
    }

    /// None: no element to have done anything.
    ///
    /// # Errors
    ///
    /// None; a `Result` as the interface's own is.
    pub fn take_ui_events(&mut self) -> AbyssResult<&[crate::ui::UiEvent]> {
        Ok(&[])
    }

    /// None: a game with no interface has no UI Document.
    ///
    /// # Errors
    ///
    /// None; a `Result` as the interface's own is.
    pub fn ui_wanted(&mut self) -> AbyssResult<Vec<crate::ui::UiWanted>> {
        Ok(Vec::new())
    }

    /// None: no document is shown under any root.
    ///
    /// # Errors
    ///
    /// None; a `Result` as the interface's own is.
    pub fn ui_parts(&mut self, _root: u64) -> AbyssResult<Vec<u64>> {
        Ok(Vec::new())
    }

    /// Nothing to lay out.
    ///
    /// # Errors
    ///
    /// None; a `Result` as the interface's own is.
    pub fn set_ui_reference(&mut self, _reference: crate::ui::UiReference) -> AbyssResult<()> {
        Ok(())
    }

    /// No glass to draw.
    ///
    /// # Errors
    ///
    /// None; a `Result` as the interface's own is.
    pub fn set_ui_glass_shows_interface(&mut self, _shows: bool) -> AbyssResult<()> {
        Ok(())
    }

    /// Nothing to style.
    ///
    /// # Errors
    ///
    /// None; a `Result` as the interface's own is.
    pub fn set_ui_theme(&mut self, _json: &str) -> AbyssResult<()> {
        Ok(())
    }

    /// No field to type into: what a keyboard of Steam's or the game's own asks each frame.
    ///
    /// # Errors
    ///
    /// None; a `Result` as the interface's own is.
    pub fn ui_typing(&mut self) -> AbyssResult<Option<crate::ui::entry::Typing>> {
        Ok(None)
    }
}
