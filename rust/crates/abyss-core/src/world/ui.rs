//! UI documents, the editor's UI canvas, stylesheets, and the UI state the host reads and sets.

use super::*;

impl AbyssWorld {
    /// Makes a scene a UI document being edited, everything in it a draft, or a scene again; see
    /// [`crate::ui::canvas::set_draft`]. Returns how many entities are in it.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NotAScene`] for an entity that is not a scene.
    pub fn set_scene_draft(&mut self, scene: u64, draft: bool) -> AbyssResult<usize> {
        let id = Entity::try_from_bits(scene).ok_or(AbyssError::NotAScene(scene))?;
        let count = crate::ui::canvas::set_draft(self.try_bevy_world_mut()?, id, draft)?;
        self.invalidate();
        Ok(count)
    }

    /// Draws the draft scene `scene` on the canvas, into paint texture `texture`, `width` by
    /// `height` physical pixels, laid out as a screen `screen_width` by `screen_height` pixels; see
    /// [`crate::ui::canvas::show_in`]. Said again at every frame, it changes nothing until
    /// something it was given does.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] if rendering was never enabled, [`AbyssError::NotAScene`] for an
    /// entity that is not a draft scene, and [`AbyssError::InvalidPaintFrame`] for a texture or a
    /// screen with no pixels, or the reserved id.
    pub fn show_ui_canvas_in(
        &mut self,
        scene: u64,
        texture: u32,
        width: u32,
        height: u32,
        screen_width: f32,
        screen_height: f32,
    ) -> AbyssResult<()> {
        if self.render_entities.is_none() {
            return Err(AbyssError::NoRenderer);
        }
        let scene = Entity::try_from_bits(scene).ok_or(AbyssError::NotAScene(scene))?;

        let result = self.with_paint(|world, paint| {
            let image = crate::paint::set_view_texture(world, paint, texture, width, height)?;
            crate::ui::canvas::show_in(
                world,
                scene,
                image,
                bevy_math::Vec2::new(width as f32, height as f32),
                bevy_math::Vec2::new(screen_width, screen_height),
            )
        });
        self.invalidate();
        result
    }

    /// Stops drawing the canvas, its copy taken away; see [`crate::ui::canvas::hide`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::Poisoned`] for a world a panic left.
    pub fn hide_ui_canvas(&mut self) -> AbyssResult<()> {
        crate::ui::canvas::hide(self.try_bevy_world_mut()?);
        self.invalidate();
        Ok(())
    }

    /// The elements of the draft drawn under the point `x`, `y` of the canvas's picture, as shares
    /// of its width and its height, the one on top first; see [`crate::ui::canvas::pick`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::Poisoned`] for a world a panic left.
    pub fn ui_canvas_pick(&mut self, x: f32, y: f32) -> AbyssResult<Vec<u64>> {
        let hits = crate::ui::canvas::pick(self.try_bevy_world_mut()?, bevy_math::Vec2::new(x, y));
        Ok(hits.into_iter().map(Entity::to_bits).collect())
    }

    /// Where the element of the draft `element` is drawn on the canvas, its corners as shares of
    /// the picture's width and height from the top left round clockwise, each `x` then `y`; none
    /// where it is not drawn. See [`crate::ui::canvas::corners`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity.
    pub fn ui_canvas_corners(&mut self, element: u64) -> AbyssResult<Option<[f32; 8]>> {
        let element = entity_of(element)?;
        let corners = crate::ui::canvas::corners(self.try_bevy_world_mut()?, element);
        Ok(corners
            .map(|at| [at[0].x, at[0].y, at[1].x, at[1].y, at[2].x, at[2].y, at[3].x, at[3].y]))
    }

    /// Each field of the element of the draft `element` a stylesheet's rule sets as it is drawn on
    /// the canvas, with the rule, its sheet read from the asset root; nothing where it is not
    /// drawn. See [`crate::ui::rules::of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity.
    pub fn ui_canvas_rules(&mut self, element: u64) -> AbyssResult<Vec<crate::ui::rules::Ruled>> {
        let element = entity_of(element)?;
        let roots = self.asset_registry.roots().clone();
        let world = self.try_bevy_world()?;
        let Some(drawn) = world
            .get_resource::<crate::ui::canvas::Canvas>()
            .and_then(|canvas| canvas.drawn_for(element))
        else {
            return Ok(Vec::new());
        };
        Ok(crate::ui::rules::of(world, drawn, &|sheet| {
            crate::ui::logical::sheet_text(sheet, |file| {
                std::fs::read_to_string(roots.asset_file(file).ok()?).ok()
            })
        }))
    }

    /// Every rule of the document's sheets applying to an element drawn on the canvas, as flair
    /// applies it now, with the elements of the draft it applies to. See
    /// [`crate::ui::rules::matched`]; nothing while the canvas is hidden.
    ///
    /// # Errors
    ///
    /// [`AbyssError::Poisoned`] after a panic.
    pub fn ui_canvas_matched(&mut self) -> AbyssResult<Vec<crate::ui::rules::Matched>> {
        let roots = self.asset_registry.roots().clone();
        let world = self.try_bevy_world()?;
        let Some(canvas) = world.get_resource::<crate::ui::canvas::Canvas>() else {
            return Ok(Vec::new());
        };
        let drafts = canvas.drafts();
        Ok(crate::ui::rules::matched(world, &drafts, &|sheet| {
            crate::ui::logical::sheet_text(sheet, |file| {
                std::fs::read_to_string(roots.asset_file(file).ok()?).ok()
            })
        }))
    }

    /// What a selector can name the element of the draft `element` by, as flair styles it on the
    /// canvas: its kind, its name and its classes. None where it is not drawn.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity.
    pub fn ui_canvas_named(
        &mut self,
        element: u64,
    ) -> AbyssResult<Option<crate::ui::rules::Named>> {
        let element = entity_of(element)?;
        let world = self.try_bevy_world()?;
        let Some(drawn) = world
            .get_resource::<crate::ui::canvas::Canvas>()
            .and_then(|canvas| canvas.drawn_for(element))
        else {
            return Ok(None);
        };
        Ok(crate::ui::rules::named(world, drawn))
    }

    /// Holds the element of the draft `element` in `states` on the canvas, a bit of
    /// [`crate::ui::canvas::held`] each, or lets it go with none. See [`crate::ui::canvas::hold`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity.
    pub fn ui_canvas_hold(&mut self, element: u64, states: u32) -> AbyssResult<()> {
        let element = entity_of(element)?;
        crate::ui::canvas::hold(self.try_bevy_world_mut()?, element, states);
        Ok(())
    }

    /// How the element of the draft `element` is laid out on the canvas, in the document's pixels;
    /// none where it is not drawn. See [`crate::ui::canvas::laid`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity.
    pub fn ui_canvas_laid(&mut self, element: u64) -> AbyssResult<Option<crate::ui::canvas::Laid>> {
        let element = entity_of(element)?;
        Ok(crate::ui::canvas::laid(self.try_bevy_world_mut()?, element))
    }

    /// Shows the tree under `root` as the UI document `owner` shows; see [`crate::ui::show`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for bits that are no
    /// entity's, and [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn show_ui_document(&mut self, root: u64, owner: u64) -> AbyssResult<()> {
        let root = entity_of(root)?;
        let owner = entity_of(owner)?;
        let world = self.ui_world()?;
        crate::ui::show(world, root, owner)?;
        self.invalidate();
        Ok(())
    }

    /// Takes the template's instance built under `root` into the document its parent element is
    /// part of; see [`crate::ui::template::show`]. The root of that document, as its bits.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for bits that are no
    /// entity's, [`AbyssError::InvalidPlacement`] for an instance under no element of a document
    /// shown, and [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn show_ui_template(&mut self, root: u64) -> AbyssResult<u64> {
        let root = entity_of(root)?;
        let world = self.ui_world()?;
        let host = crate::ui::template::show(world, root)?;
        self.invalidate();
        Ok(host.to_bits())
    }

    /// Shows the instance whose top is `root`, asked for and not built yet, as the document
    /// `owner`'s UI Document names as soon as it is built; with `owner` zero it is not expected
    /// any more, and with `root` zero, nothing is. See [`crate::ui::expect`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that are no entity's, and
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn expect_ui_document(&mut self, root: u64, owner: u64) -> AbyssResult<()> {
        let entity = |bits: u64| match bits {
            0 => Ok(None),
            bits => entity_of(bits).map(Some),
        };
        let (root, owner) = (entity(root)?, entity(owner)?);
        crate::ui::expect(self.ui_world()?, root, owner);
        Ok(())
    }

    /// What the shown UI documents' elements did since the last time this was asked, oldest first,
    /// kept by the world until the next time; see [`crate::ui::UiEvents`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn take_ui_events(&mut self) -> AbyssResult<&[crate::ui::UiEvent]> {
        Ok(self.ui_world()?.resource_mut::<crate::ui::UiEvents>().into_inner().take())
    }

    /// Every UI Document and the root of the document shown for it, where one is; see
    /// [`crate::ui::wanted`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn ui_wanted(&mut self) -> AbyssResult<Vec<crate::ui::UiWanted>> {
        Ok(crate::ui::wanted(self.ui_world()?))
    }

    /// The entities of the document shown under `root`, as bits, `root` first; see
    /// [`crate::ui::parts`].
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn ui_parts(&mut self, root: u64) -> AbyssResult<Vec<u64>> {
        let root = entity_of(root)?;
        Ok(crate::ui::parts(self.ui_world()?, root).iter().map(|part| part.to_bits()).collect())
    }

    /// Gives an element the interface's focus; see [`crate::ui::focus`].
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn focus_ui(&mut self, entity: u64) -> AbyssResult<()> {
        let entity = entity_of(entity)?;
        crate::ui::focus(self.ui_world()?, entity)
    }

    /// Presses an element as a click on it would; see [`crate::ui::click`].
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn click_ui(&mut self, entity: u64) -> AbyssResult<()> {
        let entity = entity_of(entity)?;
        crate::ui::click(self.ui_world()?, entity)
    }

    /// The element the interface's focus is on, as its bits; zero for none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn ui_focused(&mut self) -> AbyssResult<u64> {
        Ok(crate::ui::focused(self.ui_world()?).map_or(0, Entity::to_bits))
    }

    /// The text or number field being typed into, where one has focus; none in a world with no
    /// interface. See [`crate::ui::keyboard::typing`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppExited`] once the app has exited.
    pub fn ui_typing(&mut self) -> AbyssResult<Option<crate::ui::entry::Typing>> {
        Ok(crate::ui::keyboard::typing(self.try_bevy_world_mut()?))
    }

    /// Engages the panel in the world `panel` names, or with zero only asks; the panel engaged
    /// now, as its bits, zero for none. See [`crate::ui::panel::engage`].
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn engage_ui_panel(&mut self, panel: u64) -> AbyssResult<u64> {
        let world = self.ui_world()?;
        if panel != 0 {
            let panel = entity_of(panel)?;
            crate::ui::panel::engage(world, panel);
        }
        Ok(crate::ui::panel::engaged(world).map_or(0, Entity::to_bits))
    }

    /// Lets go of the panel in the world engaged; whether one was. See
    /// [`crate::ui::panel::release`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn release_ui_panel(&mut self) -> AbyssResult<bool> {
        Ok(crate::ui::panel::release(self.ui_world()?))
    }

    /// The panel in the world in front of the player, which Submit engages, as its bits; zero
    /// for none. See [`crate::ui::panel::in_front`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn ui_panel_in_front(&mut self) -> AbyssResult<u64> {
        Ok(crate::ui::panel::in_front(self.ui_world()?).map_or(0, Entity::to_bits))
    }

    /// Every property a stylesheet's rule can set, as JSON; see
    /// [`crate::ui::sheet::properties`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn ui_sheet_properties(&mut self) -> AbyssResult<String> {
        let world = self.ui_world()?;
        Ok(serde_json::to_string(&crate::ui::sheet::properties(world)).unwrap_or_default())
    }

    /// What the rule at `rule` among a sheet's rules sets, as JSON; see
    /// [`crate::ui::sheet::values`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn ui_sheet_values(&mut self, text: &str, rule: usize) -> AbyssResult<String> {
        let world = self.ui_world()?;
        Ok(serde_json::to_string(&crate::ui::sheet::values(world, text, rule)).unwrap_or_default())
    }

    /// A sheet's `text` with the edit `edit` says, as JSON, done to it - or why it cannot be; see
    /// [`crate::ui::sheet::edit_in`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn ui_sheet_edit(&mut self, text: &str, edit: &str) -> AbyssResult<Result<String, String>> {
        let world = self.ui_world()?;
        Ok(match serde_json::from_str::<crate::ui::sheet::Edit>(edit) {
            Ok(edit) => crate::ui::sheet::edit_in(world, text, &edit),
            Err(error) => Err(format!("no edit a sheet knows: {error}")),
        })
    }

    /// Why `value` is no value of the property `css` flair reads, or none where it is one; see
    /// [`crate::ui::sheet::value_problem`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn ui_sheet_value_problem(
        &mut self,
        css: &str,
        value: &str,
    ) -> AbyssResult<Option<String>> {
        let world = self.ui_world()?;
        Ok(crate::ui::sheet::value_problem(world, css, value))
    }

    /// An element's text, where it has one.
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn ui_text(&mut self, entity: u64) -> AbyssResult<Option<String>> {
        let entity = entity_of(entity)?;
        crate::ui::text_of(self.ui_world()?, entity)
    }

    /// Gives an element `text`, making it a text element where it was none.
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn set_ui_text(&mut self, entity: u64, text: &str) -> AbyssResult<()> {
        let entity = entity_of(entity)?;
        let had = self.ui_world()?.get::<bevy_ui::widget::Text>(entity).is_some();
        crate::ui::set_text(self.ui_world()?, entity, text)?;
        if !had {
            self.invalidate();
        }
        Ok(())
    }

    /// Makes an element's text the entry `entry` of the string table `table`, named `name`, filled
    /// with `arguments`: filled now, and again as the language changes; nothing done where it says
    /// that already. See [`crate::ui::localized::localize`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for no element.
    pub fn localize_ui(
        &mut self,
        entity: u64,
        table: u128,
        entry: u32,
        name: &str,
        arguments: &[crate::localization::Argument],
    ) -> AbyssResult<()> {
        let entity = entity_of(entity)?;
        // Asked again as it is, it writes nothing; only an element given or rid of a component
        // moves, and stales the chunks a system holds.
        if crate::ui::localized::localize(self.ui_world()?, entity, table, entry, name, arguments)?
        {
            self.invalidate();
        }
        Ok(())
    }

    /// Stops filling an element's text from the game's strings: it says its own words again, what
    /// it was written as. Nothing for one that was not.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for no element.
    pub fn unlocalize_ui(&mut self, entity: u64) -> AbyssResult<()> {
        let entity = entity_of(entity)?;
        let world = self.ui_world()?;
        let mut found = world
            .get_entity_mut(entity)
            .map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
        if found.take::<crate::ui::localized::LocalizedText>().is_some() {
            world.flush();
            self.invalidate();
        }
        Ok(())
    }

    /// Has an element draw the image of id `image`, or the rectangle `region` of it in its pixels;
    /// see [`crate::ui::image::set_image`].
    ///
    /// # Errors
    ///
    /// As [`crate::ui::image::set_image`], and as [`show_ui_document`](Self::show_ui_document).
    pub fn set_ui_image(
        &mut self,
        entity: u64,
        image: u64,
        region: Option<[f32; 4]>,
    ) -> AbyssResult<()> {
        let entity = entity_of(entity)?;
        let registry = core::mem::take(&mut self.asset_registry);
        let set = self.ui_world().and_then(|world| {
            let before = archetype_of(world, entity);
            crate::ui::image::set_image(world, &registry, entity, image, region)
                .map(|()| before != archetype_of(world, entity))
        });
        self.asset_registry = registry;

        // An image given where there was none, or an inline style holding it, moves the element to
        // another table.
        if set == Ok(true) {
            self.invalidate();
        }
        set.map(|_| ())
    }

    /// Has an element's text drawn in the font at `path`; see [`crate::ui::font::set_font`].
    ///
    /// # Errors
    ///
    /// As [`crate::ui::font::set_font`], and as [`show_ui_document`](Self::show_ui_document).
    pub fn set_ui_font(&mut self, entity: u64, path: &str) -> AbyssResult<()> {
        let entity = entity_of(entity)?;
        let set = self.ui_world().and_then(|world| {
            let before = archetype_of(world, entity);
            crate::ui::font::set_font(world, entity, path)
                .map(|()| before != archetype_of(world, entity))
        });

        // A font given where there was none, or an inline style holding it, moves the element to
        // another table.
        if set == Ok(true) {
            self.invalidate();
        }
        set.map(|_| ())
    }

    /// Puts an element at `(x, y)` in its document's units; see [`crate::ui::document::move_to`].
    ///
    /// # Errors
    ///
    /// As [`crate::ui::document::move_to`], and as [`show_ui_document`](Self::show_ui_document).
    pub fn move_ui(&mut self, entity: u64, x: f32, y: f32) -> AbyssResult<()> {
        let entity = entity_of(entity)?;
        let world = self.ui_world()?;
        let before = archetype_of(world, entity);
        crate::ui::document::move_to(world, entity, bevy_math::Vec2::new(x, y))?;

        // An inline style holding the place where there was none moves the element to another
        // table.
        if before != archetype_of(world, entity) {
            self.invalidate();
        }
        Ok(())
    }

    /// Gives back to an element's stylesheets what the game's code set of `fields` on it, each a
    /// clip's name of a number; see [`crate::ui::style::clear`].
    ///
    /// # Errors
    ///
    /// As [`crate::ui::style::clear`], and as [`show_ui_document`](Self::show_ui_document).
    pub fn clear_ui_style(&mut self, entity: u64, fields: &[&str]) -> AbyssResult<()> {
        let entity = entity_of(entity)?;
        let world = self.ui_world()?;
        let before = archetype_of(world, entity);
        crate::ui::style::clear(world, entity, fields)?;

        // An element holding nothing over its sheets any more moves to another table.
        if before != archetype_of(world, entity) {
            self.invalidate();
        }
        Ok(())
    }

    /// Where the pointer is over the game's picture, in its documents' units; see
    /// [`crate::ui::pointer::position`].
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn ui_pointer(&mut self) -> AbyssResult<Option<bevy_math::Vec2>> {
        Ok(crate::ui::pointer::position(self.ui_world()?))
    }

    /// Shows the document of identity `document` on an entity of its own, and gives the entity;
    /// see [`crate::ui::document::open`].
    ///
    /// # Errors
    ///
    /// As [`crate::ui::document::open`], and as [`show_ui_document`](Self::show_ui_document).
    pub fn open_ui(
        &mut self,
        document: [u64; 2],
        modal: bool,
        sort_order: i32,
    ) -> AbyssResult<u64> {
        let opened = crate::ui::document::open(self.ui_world()?, document, modal, sort_order)?;
        self.invalidate();
        Ok(opened.to_bits())
    }

    /// The value an element holds - a toggle's, one or zero, a slider's, a dropdown's pick or a
    /// number field's number - and what holds it; see [`crate::ui::controls::value_of`].
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn ui_value(&mut self, entity: u64) -> AbyssResult<(crate::ui::controls::ValueKind, f64)> {
        let entity = entity_of(entity)?;
        crate::ui::controls::value_of(self.ui_world()?, entity)
    }

    /// Whether an element's typewriter has shown its last letter, which one with none has; see
    /// [`crate::ui::text_effects::revealed`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::EntityNotFound`] for an element that is gone, and as
    /// [`show_ui_document`](Self::show_ui_document).
    pub fn ui_text_revealed(&mut self, entity: u64) -> AbyssResult<bool> {
        let entity = entity_of(entity)?;
        let world = self.ui_world()?;
        world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
        Ok(crate::ui::text_effects::revealed(world, entity))
    }

    /// Shows all of an element's text at once where its typewriter is revealing it; see
    /// [`crate::ui::text_effects::reveal_all`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::EntityNotFound`] for an element that is gone, and as
    /// [`show_ui_document`](Self::show_ui_document).
    pub fn reveal_ui_text(&mut self, entity: u64) -> AbyssResult<()> {
        let entity = entity_of(entity)?;
        let world = self.ui_world()?;
        world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
        crate::ui::text_effects::reveal_all(world, entity);
        self.invalidate();
        Ok(())
    }

    /// Sets the value an element holds; see [`crate::ui::controls::set_value`].
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn set_ui_value(&mut self, entity: u64, value: f64) -> AbyssResult<()> {
        let entity = entity_of(entity)?;
        crate::ui::controls::set_value(self.ui_world()?, entity, value)?;
        self.invalidate();
        Ok(())
    }

    /// Whether a text field shows a bullet for each character; see
    /// [`crate::ui::controls::password_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidUiRequest`] for an element that is no text field, and as
    /// [`show_ui_document`](Self::show_ui_document).
    pub fn ui_password(&mut self, entity: u64) -> AbyssResult<bool> {
        let entity = entity_of(entity)?;
        crate::ui::controls::password_of(self.ui_world()?, entity)
    }

    /// Has a text field show a bullet for each character, or its text again; see
    /// [`crate::ui::controls::set_password`].
    ///
    /// # Errors
    ///
    /// As [`ui_password`](Self::ui_password).
    pub fn set_ui_password(&mut self, entity: u64, password: bool) -> AbyssResult<()> {
        let entity = entity_of(entity)?;
        crate::ui::controls::set_password(self.ui_world()?, entity, password)?;
        self.invalidate();
        Ok(())
    }

    /// The words of each of a dropdown's options, in order; see [`crate::ui::dropdown::options`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidUiRequest`] for an element that is no dropdown, and as
    /// [`show_ui_document`](Self::show_ui_document).
    pub fn ui_dropdown_options(&mut self, entity: u64) -> AbyssResult<Vec<String>> {
        let entity = entity_of(entity)?;
        crate::ui::dropdown::options(self.ui_world()?, entity)
    }

    /// Gives a dropdown these options; see [`crate::ui::dropdown::set_options`].
    ///
    /// # Errors
    ///
    /// As [`ui_dropdown_options`](Self::ui_dropdown_options), and for a dropdown with no list.
    pub fn set_ui_dropdown_options(&mut self, entity: u64, words: &[&str]) -> AbyssResult<()> {
        let entity = entity_of(entity)?;
        crate::ui::dropdown::set_options(self.ui_world()?, entity, words)?;
        self.invalidate();
        Ok(())
    }

    /// Whether a dropdown's list is open; see [`crate::ui::dropdown::is_open`].
    ///
    /// # Errors
    ///
    /// As [`ui_dropdown_options`](Self::ui_dropdown_options).
    pub fn ui_dropdown_is_open(&mut self, entity: u64) -> AbyssResult<bool> {
        let entity = entity_of(entity)?;
        crate::ui::dropdown::is_open(self.ui_world()?, entity)
    }

    /// Opens a dropdown's list, or closes it, focus on its picked option or back on it; see
    /// [`crate::ui::dropdown::open`] and [`crate::ui::dropdown::close`].
    ///
    /// # Errors
    ///
    /// As [`ui_dropdown_options`](Self::ui_dropdown_options).
    pub fn open_ui_dropdown(&mut self, entity: u64, open: bool) -> AbyssResult<()> {
        let entity = entity_of(entity)?;
        let world = self.ui_world()?;
        if open {
            crate::ui::dropdown::open(world, entity, false)?;
        } else {
            crate::ui::dropdown::close(world, entity, true)?;
        }
        self.invalidate();
        Ok(())
    }

    /// Whether the game is taken to be on a touch screen, which gives every document the class
    /// `touch`; see [`crate::ui::UiTouch`].
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn ui_touch(&mut self) -> AbyssResult<bool> {
        Ok(self.ui_world()?.get_resource::<crate::ui::UiTouch>().is_some_and(|touch| touch.0))
    }

    /// Mirrors the node `entity`, one the game spawned, and what is under it, while the game is
    /// shown right to left, or no longer: see [`crate::ui::mirror`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity,
    /// [`AbyssError::EntityNotFound`] for one that is gone, and [`AbyssError::InvalidUiRequest`]
    /// for one that is no node of an interface.
    pub fn set_ui_mirror(&mut self, entity: u64, mirrored: bool) -> AbyssResult<()> {
        let entity = entity_of(entity)?;
        let mut found = self
            .ui_world()?
            .get_entity_mut(entity)
            .map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
        if !found.contains::<bevy_ui::Node>() {
            return Err(AbyssError::InvalidUiRequest(format!(
                "entity {} is no node of an interface, so there is nothing of it to mirror",
                entity.to_bits()
            )));
        }
        if mirrored {
            found.insert(crate::ui::UiMirror);
        } else {
            found.remove::<crate::ui::UiMirror>();
        }
        self.invalidate();
        Ok(())
    }

    /// Says whether the game is on a touch screen, over what its platform says: what the editor
    /// shows a phone's look by, or a game that knows better.
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn set_ui_touch(&mut self, touch: bool) -> AbyssResult<()> {
        let world = self.ui_world()?;
        if world.get_resource::<crate::ui::UiTouch>().is_none_or(|was| was.0 != touch) {
            world.insert_resource(crate::ui::UiTouch(touch));
        }
        self.invalidate();
        Ok(())
    }

    /// Adds, takes away or toggles one of an element's classes, or asks after it, and says whether
    /// it has it after; see [`crate::ui::style::change_class`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidUiClass`] for a name that is no class, and as
    /// [`show_ui_document`](Self::show_ui_document).
    pub fn change_ui_class(
        &mut self,
        entity: u64,
        name: &str,
        change: crate::ui::style::ClassChange,
    ) -> AbyssResult<bool> {
        let entity = entity_of(entity)?;
        let had = self.ui_world()?.get::<crate::ui::UiClasses>(entity).is_some();
        let has = crate::ui::style::change_class(self.ui_world()?, entity, name, change)?;
        if !had && self.ui_world()?.get::<crate::ui::UiClasses>(entity).is_some() {
            self.invalidate();
        }
        Ok(has)
    }

    /// The resolution a game's interface is laid out for; see [`crate::ui::UiReference`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn set_ui_reference(&mut self, reference: crate::ui::UiReference) -> AbyssResult<()> {
        *self.ui_world()?.resource_mut::<crate::ui::UiReference>() = reference;
        Ok(())
    }

    /// Whether glass whose filter shows everything behind it shows the interface under it, or the
    /// scene alone at no more cost; see [`crate::ui::BackdropSettings`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] for a world with no interface.
    pub fn set_ui_glass_shows_interface(&mut self, shows: bool) -> AbyssResult<()> {
        self.ui_world()?.resource_mut::<crate::ui::BackdropSettings>().shows_interface = shows;
        Ok(())
    }

    /// The Bevy world, where it has an interface: a world with assets.
    pub(super) fn ui_world(&mut self) -> AbyssResult<&mut World> {
        let world = self.try_bevy_world_mut()?;
        if world.contains_resource::<crate::ui::UiEvents>() {
            Ok(world)
        } else {
            Err(AbyssError::AssetsNotEnabled)
        }
    }

    /// Gives the project's interface a theme, the stylesheet every document is styled by beneath
    /// its own: the file `json` names, `{"css":"ui/theme.css","guid":"..."}`, or none for `null`.
    /// See [`crate::ui::style`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidChoice`] for JSON naming no sheet that way.
    pub fn set_ui_theme(&mut self, json: &str) -> AbyssResult<()> {
        self.with_registry(|world, registry| crate::ui::style::choose_theme(world, registry, json))
    }

    /// Reads the stylesheet at `path`, under the asset root, again, and restyles each document it
    /// styles once it is read: what the editor asks as a sheet is saved.
    ///
    /// # Errors
    ///
    /// The world's, where it is gone.
    pub fn reload_style_sheet(&mut self, path: &str) -> AbyssResult<()> {
        crate::ui::style::reload(self.try_bevy_world()?, path);
        Ok(())
    }
}
