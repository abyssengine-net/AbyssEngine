//! Input as the host reads it, the input actions, and input injected by tests and the editor.

use super::*;

impl AbyssWorld {
    /// The keyboard and mouse as the game has them, flattened into one snapshot: in an editor, only
    /// while its Game panel has them, the cursor in the game's picture; see
    /// [`crate::input::capture_for_game`].
    ///
    /// Read once per frame; see [`crate::input`] for why it is a snapshot. Everything is zero on a
    /// world with no window. Not cached: it reads Bevy's resources, and "pressed this frame" is
    /// Bevy's own bookkeeping, so two reads in a frame agree. `in_step`, as a fixed step reads it:
    /// pressed and released since the step before began ([`crate::input::capture_for_step`]).
    pub fn input(&mut self, in_step: bool) -> crate::input::InputState {
        match self.try_bevy_world_mut() {
            Ok(world) if in_step => crate::input::capture_for_step(world),
            Ok(world) => crate::input::capture_for_game(world),
            Err(_) => crate::input::InputState::default(),
        }
    }

    /// A fixed step no engine's clock takes begins: what fixed steps read of the keyboard, the mouse
    /// and the actions moves on to it, as Bevy's fixed clock moves it on for its own steps; see
    /// [`crate::input::begin_step`]. Nothing on a world with no Bevy world.
    pub fn begin_input_step(&mut self) {
        if let Ok(world) = self.try_bevy_world_mut() {
            crate::input::begin_step(world);
        }
    }

    /// The keyboard and mouse as the primary window has them, whoever they are for: what an editor
    /// drawing its own interface reads; a game reads [`Self::input`].
    pub fn window_input(&mut self) -> crate::input::InputState {
        match self.try_bevy_world_mut() {
            Ok(world) => crate::input::capture(world),
            Err(_) => crate::input::InputState::default(),
        }
    }

    /// Uses the game's input actions `json` says - the text of `settings/input.json` - from the
    /// next frame, every player starting again; see [`crate::input::actions`]. Returns how many
    /// actions there are, every map's one after another's.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidInputActions`] for text that is not actions, saying why, the world
    /// keeping the ones it had.
    pub fn use_input_actions(&mut self, json: &str) -> AbyssResult<u32> {
        let set = crate::input::actions::ActionSet::parse(json)?;
        let count = set.actions().len() as u32;
        self.input_actions()?.use_set(set);
        Ok(count)
    }

    /// Changes to the input actions `json` says as a game plays, each player keeping its maps and
    /// what it holds; see [`crate::input::actions::InputActions::change_set`]. Returns how many
    /// actions there are.
    ///
    /// # Errors
    ///
    /// As [`use_input_actions`](Self::use_input_actions).
    pub fn change_input_actions(&mut self, json: &str) -> AbyssResult<u32> {
        let set = crate::input::actions::ActionSet::parse(json)?;
        let count = set.actions().len() as u32;
        self.input_actions()?.change_set(set);
        Ok(count)
    }

    /// Says what of the devices the game has, and where its picture is: `window` (zero for the
    /// primary), the rectangle `x`, `y`, `width`, `height` of it in its logical pixels, and the
    /// size of the game it shows, `game_width` by `game_height` - its own where either is not
    /// above zero. See [`crate::input::actions::InputGate`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for a window there is not.
    pub fn set_input_gate(
        &mut self,
        keyboard_mouse: bool,
        pads: bool,
        cursor: bool,
        picture: Option<(u64, [f32; 6])>,
    ) -> AbyssResult<()> {
        use crate::input::actions::{GamePicture, InputGate};
        let picture = match picture {
            None => None,
            Some((window, [x, y, width, height, game_width, game_height])) => Some(GamePicture {
                window: if window == 0 {
                    None
                } else {
                    Some(crate::window::window_entity(self.try_bevy_world()?, window)?)
                },
                min: bevy_math::Vec2::new(x, y),
                size: bevy_math::Vec2::new(width, height),
                game: if game_width > 0.0 && game_height > 0.0 {
                    bevy_math::Vec2::new(game_width, game_height)
                } else {
                    bevy_math::Vec2::new(width, height)
                },
            }),
        };
        self.input_actions()?.set_gate(InputGate { keyboard_mouse, pads, picture, cursor });
        Ok(())
    }

    /// The world's input actions and every player's states of them.
    pub fn input_actions(&mut self) -> AbyssResult<&mut crate::input::actions::InputActions> {
        Ok(self
            .try_bevy_world_mut()?
            .resource_mut::<crate::input::actions::InputActions>()
            .into_inner())
    }

    /// Writes the key numbered `key` going down or up, as a keyboard would; Bevy reads it on the
    /// next frame. For a test of a game's input.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidInputActions`] for a number that is no key's.
    pub fn inject_key(&mut self, key: u32, down: bool) -> AbyssResult<()> {
        let key = crate::input::Key::ALL.get(key as usize).copied().ok_or_else(|| {
            AbyssError::InvalidInputActions(format!("there is no key numbered {key}"))
        })?;
        crate::input::actions::inject_key(self.try_bevy_world_mut()?, key, down);
        Ok(())
    }

    /// Writes a mouse button, by its bit, going down or up; see
    /// [`crate::input::actions::inject_mouse_button`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidInputActions`] for a number that is not one button's bit.
    pub fn inject_mouse_button(&mut self, button: u32, down: bool) -> AbyssResult<()> {
        crate::input::actions::inject_mouse_button(self.try_bevy_world_mut()?, button, down)
    }

    /// Writes the mouse moving by `x` and `y`, down positive as the screen's pixels are.
    pub fn inject_mouse_motion(&mut self, x: f32, y: f32) -> AbyssResult<()> {
        let delta = bevy_math::Vec2::new(x, y);
        crate::input::actions::inject_mouse_motion(self.try_bevy_world_mut()?, delta);
        Ok(())
    }

    /// The fingers on the game's picture, and those that lifted, this frame: in a fixed step
    /// (`in_step`), as it reads them; see [`crate::input::touch`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppIsDriving`] or [`AbyssError::AppExited`] where the Bevy world cannot be reached.
    pub fn touches(&mut self, in_step: bool) -> AbyssResult<&[crate::input::touch::TouchReading]> {
        let touches = self.try_bevy_world_mut()?.resource::<crate::input::touch::GameTouches>();
        Ok(if in_step { touches.step() } else { touches.frame() })
    }

    /// Writes a finger, `finger` its number while it is down, coming down at `x` and `y` in the
    /// primary window's logical pixels (`phase` 0), moving there (1), lifting there (2) or taken
    /// by the system (3), as a touch screen would. For a test of a game's input.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidInputActions`] for a phase that is none of those.
    pub fn inject_touch(&mut self, finger: u64, phase: u32, x: f32, y: f32) -> AbyssResult<()> {
        use bevy_input::touch::TouchPhase;
        let phase = match phase {
            0 => TouchPhase::Started,
            1 => TouchPhase::Moved,
            2 => TouchPhase::Ended,
            3 => TouchPhase::Canceled,
            other => {
                return Err(AbyssError::InvalidInputActions(format!(
                    "there is no touch phase numbered {other}"
                )));
            }
        };
        let position = bevy_math::Vec2::new(x, y);
        crate::input::actions::inject_touch(self.try_bevy_world_mut()?, finger, phase, position);
        Ok(())
    }

    /// Shakes `player`'s gamepads' motors at `strong` and `weak`, zero to one, for `seconds` of
    /// real time, in place of what they did; see [`crate::input::rumble`]. Player zero has every
    /// gamepad, and a player after it none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppIsDriving`] or [`AbyssError::AppExited`] where the Bevy world cannot be reached.
    pub fn rumble(&mut self, player: u32, strong: f32, weak: f32, seconds: f32) -> AbyssResult<()> {
        let world = self.try_bevy_world_mut()?;
        if player != 0 {
            return Ok(());
        }
        let now = world
            .get_resource::<bevy_time::Time<bevy_time::Real>>()
            .map_or(core::time::Duration::ZERO, |time| time.elapsed());
        world.resource_mut::<crate::input::rumble::GameRumble>().rumble(strong, weak, seconds, now);
        Ok(())
    }

    /// Stops `player`'s gamepads' motors.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppIsDriving`] or [`AbyssError::AppExited`] where the Bevy world cannot be reached.
    pub fn stop_rumble(&mut self, player: u32) -> AbyssResult<()> {
        let world = self.try_bevy_world_mut()?;
        if player == 0 {
            world.resource_mut::<crate::input::rumble::GameRumble>().stop();
        }
        Ok(())
    }

    /// Writes the mouse's wheel turning by `x` and `y` lines.
    pub fn inject_scroll(&mut self, x: f32, y: f32) -> AbyssResult<()> {
        let delta = bevy_math::Vec2::new(x, y);
        crate::input::actions::inject_scroll(self.try_bevy_world_mut()?, delta);
        Ok(())
    }

    /// The keyboard and mouse played into the game alone; see [`crate::input::PlayedInput`].
    fn played(&mut self) -> AbyssResult<&mut crate::input::PlayedInput> {
        Ok(self
            .try_bevy_world_mut()?
            .get_resource_or_init::<crate::input::PlayedInput>()
            .into_inner())
    }

    /// Plays the key numbered `key` going down or up into the game alone, read as the next frame
    /// begins whatever has the keyboard; see [`crate::input::PlayedInput`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidInputActions`] for a number that is no key's.
    pub fn play_key(&mut self, key: u32, down: bool) -> AbyssResult<()> {
        let key = crate::input::Key::ALL.get(key as usize).copied().ok_or_else(|| {
            AbyssError::InvalidInputActions(format!("there is no key numbered {key}"))
        })?;
        self.played()?.key(key, down);
        Ok(())
    }

    /// Plays a mouse button, by its bit, going down or up into the game alone.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidInputActions`] for a number that is not one button's bit.
    pub fn play_mouse_button(&mut self, button: u32, down: bool) -> AbyssResult<()> {
        self.played()?.button(button, down)
    }

    /// Plays the mouse moving by `x` and `y` pixels into the game alone, down positive.
    pub fn play_mouse_motion(&mut self, x: f32, y: f32) -> AbyssResult<()> {
        self.played()?.moved(bevy_math::Vec2::new(x, y));
        Ok(())
    }

    /// Plays the wheel turning by `x` and `y` lines into the game alone.
    pub fn play_scroll(&mut self, x: f32, y: f32) -> AbyssResult<()> {
        self.played()?.scrolled(bevy_math::Vec2::new(x, y));
        Ok(())
    }

    /// Lets go of every key and mouse button played into the game.
    pub fn let_go_of_played(&mut self) -> AbyssResult<()> {
        self.played()?.let_go();
        Ok(())
    }

    /// Connects a gamepad that is not there, a pad from the next frame, made by `vendor` where it
    /// says one; returns its entity's bits.
    pub fn inject_pad(&mut self, vendor: Option<u16>) -> AbyssResult<u64> {
        Ok(crate::input::actions::inject_pad(self.try_bevy_world_mut()?, vendor).to_bits())
    }

    /// Disconnects the gamepad `pad`, as one unplugged would be.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that are no entity's.
    pub fn inject_pad_gone(&mut self, pad: u64) -> AbyssResult<()> {
        let pad = entity_of(pad)?;
        crate::input::actions::inject_pad_gone(self.try_bevy_world_mut()?, pad);
        Ok(())
    }

    /// Writes the gamepad `pad`'s button numbered `button` at `value`, zero to one.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that are no entity's;
    /// [`AbyssError::InvalidInputActions`] for a number that is no button's.
    pub fn inject_pad_button(&mut self, pad: u64, button: u32, value: f32) -> AbyssResult<()> {
        use crate::input::actions::PadButton;
        let pad = entity_of(pad)?;
        let button = PadButton::from_number(button).ok_or_else(|| {
            AbyssError::InvalidInputActions(format!("there is no gamepad button numbered {button}"))
        })?;
        crate::input::actions::inject_pad_button(self.try_bevy_world_mut()?, pad, button, value);
        Ok(())
    }

    /// Writes the gamepad `pad`'s axis numbered `axis` at `value`, negative one to one.
    ///
    /// # Errors
    ///
    /// As [`inject_pad_button`](Self::inject_pad_button), for an axis.
    pub fn inject_pad_axis(&mut self, pad: u64, axis: u32, value: f32) -> AbyssResult<()> {
        use crate::input::actions::PadAxis;
        let pad = entity_of(pad)?;
        let axis = PadAxis::from_number(axis).ok_or_else(|| {
            AbyssError::InvalidInputActions(format!("there is no gamepad axis numbered {axis}"))
        })?;
        crate::input::actions::inject_pad_axis(self.try_bevy_world_mut()?, pad, axis, value);
        Ok(())
    }

    /// Reads everything typed for the game since the last call: nothing in an editor while its Game
    /// panel does not have the keyboard, as [`Self::input`]; what was typed then is let go of, not
    /// kept for later. Read apart from [`Self::read_window_text`], so each reads every character.
    ///
    /// Unicode scalar values in the order they were typed. See [`crate::input::TextStream`] for
    /// why typing needs its own mechanism rather than more fields on the snapshot, and for what
    /// is deliberately left out of it.
    pub fn read_text(&mut self) -> &[u32] {
        // Taken out and put back for the same reason the asset registry and the paint runtime are:
        // the stream borrows itself mutably while the world is borrowed to read from.
        let mut text = core::mem::take(&mut self.game_text);

        if let Ok(world) = self.try_bevy_world() {
            text.read(world);
            if !crate::input::game_has_keyboard(world) {
                text.forget();
            }
        }

        self.game_text = text;
        self.game_text.characters()
    }

    /// Reads everything typed into the primary window since the last call, whoever it is for: what
    /// an editor's own fields are typed into; a game reads [`Self::read_text`].
    pub fn read_window_text(&mut self) -> &[u32] {
        let mut text = core::mem::take(&mut self.text);

        if let Ok(world) = self.try_bevy_world() {
            text.read(world);
        }

        self.text = text;
        self.text.characters()
    }

    /// Reads every key that went down or came up for the game since the last call, in the order it
    /// did: none in an editor while its Game panel does not have the keyboard, as
    /// [`Self::read_text`].
    ///
    /// See [`crate::input::KeyStream`] for why the snapshot's "these keys moved this frame" is not
    /// enough for a shortcut.
    pub fn read_keys(&mut self) -> &[crate::input::KeyEvent] {
        let mut keys = core::mem::take(&mut self.game_keys);

        if let Ok(world) = self.try_bevy_world() {
            keys.read(world);
            if !crate::input::game_has_keyboard(world) {
                keys.forget();
            }
        }

        self.game_keys = keys;
        self.game_keys.events()
    }

    /// Reads every key that went down or came up in the primary window since the last call, whoever
    /// it is for: what an editor's shortcuts read; a game reads [`Self::read_keys`].
    pub fn read_window_keys(&mut self) -> &[crate::input::KeyEvent] {
        let mut keys = core::mem::take(&mut self.keys);

        if let Ok(world) = self.try_bevy_world() {
            keys.read(world);
        }

        self.keys = keys;
        self.keys.events()
    }

    /// Reads every file dragged over a window or dropped on it since the last call, in order,
    /// with the UTF-8 their paths are in.
    ///
    /// See [`crate::input::FileDropStream`] for what the platform says of a drag and what it does
    /// not: which files, and not where they were let go of.
    pub fn read_file_drops(&mut self) -> (&[crate::input::FileDrop], &[u8]) {
        let mut drops = core::mem::take(&mut self.drops);

        if let Ok(world) = self.try_bevy_world() {
            drops.read(world);
        }

        self.drops = drops;
        self.drops.drops()
    }
}
