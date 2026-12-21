//! The world's windows beside the primary, and the screens they are shown on.

use super::*;

impl AbyssWorld {
    /// The operating system's handle for this world's window, and which kind it is.
    ///
    /// `None` until the window actually exists, which is after the loop has run a frame: see
    /// [`crate::window::window_handle`] for why an editor asks from inside its frame callback.
    pub fn window_handle(&self) -> Option<(u32, u64)> {
        crate::window::window_handle(self.try_bevy_world().ok()?)
    }

    /// How big the window is in logical pixels, and how many physical pixels one of those is.
    ///
    /// `None` until the window exists. See [`crate::window::window_size`] for why both halves are
    /// reported rather than either one.
    pub fn window_size(&self) -> Option<(f32, f32, f32)> {
        crate::window::window_size(self.try_bevy_world().ok()?)
    }

    /// Puts an icon on this world's window, and says whether there was a window to put it on.
    ///
    /// `false` means the window does not exist yet, which is every call before the first frame.
    /// See [`crate::window::set_icon`] for why an executable's icon is not its window's.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidWindowIcon`] if the file cannot be read or decoded.
    pub fn set_window_icon(&self, path: &str) -> AbyssResult<bool> {
        crate::window::set_icon(self.try_bevy_world()?, path)
    }

    // ------------------------------------------------------------------------------------------
    // Windows besides the primary
    // ------------------------------------------------------------------------------------------

    /// Opens a window beside the primary one, hidden, and returns its id.
    ///
    /// Position and size are the desktop's physical pixels; see
    /// [`crate::window::spawn_secondary`] for why. When painting is enabled the window also gets a
    /// camera and a pool of its own, cleared to `background` - packed as a painted vertex's color
    /// is - so a frame can be painted into it straight away with
    /// [`paint_window`](Self::paint_window).
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidWindowRequest`] for a window with no pixels in it.
    pub fn spawn_window(
        &mut self,
        position: (i32, i32),
        size: (u32, u32),
        flags: u32,
        background: u32,
        title: &str,
    ) -> AbyssResult<u64> {
        let result = self.with_paint(|world, paint| {
            let window = crate::window::spawn_secondary(world, position, size, flags, title)?;

            if paint.enabled()
                && let Err(error) = crate::paint::attach(world, paint, window, background)
            {
                world.despawn(window);
                return Err(error);
            }

            Ok(window.to_bits())
        });

        self.invalidate();
        result
    }

    /// Closes a window opened with [`spawn_window`](Self::spawn_window), and everything drawing
    /// into it.
    ///
    /// **The engine's camera goes back to the primary first** if it was in this window, because a
    /// camera aimed at a window that has gone draws nowhere - and the frame after a Scene panel was
    /// docked back into the main window would show a hole where the scene had been.
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that is not a secondary window.
    pub fn despawn_window(&mut self, id: u64) -> AbyssResult<()> {
        let camera = self.render_entities.map(|entities| entities.camera);
        let result = self.with_paint(|world, paint| {
            let window = crate::window::secondary(world, id)?;

            if let Some(camera) = camera
                && crate::render::target(world, camera) == Some(window)
            {
                crate::render::set_target(world, camera, None)?;
            }

            crate::paint::detach(world, paint, window);
            if paint.scene_window() == Some(window) {
                crate::paint::host_scene(world, paint, None);
            }

            crate::window::despawn_secondary(world, id)
        });

        self.invalidate();
        result
    }

    /// Moves a secondary window's top left corner, in the desktop's physical pixels.
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that is not a secondary window.
    pub fn place_window(&mut self, id: u64, x: i32, y: i32) -> AbyssResult<()> {
        crate::window::place(self.try_bevy_world_mut()?, id, x, y)
    }

    /// Sizes a secondary window's client area, in physical pixels.
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that is not a secondary window, and
    /// [`AbyssError::InvalidWindowRequest`] for a size with no pixels in it.
    pub fn resize_window(&mut self, id: u64, width: u32, height: u32) -> AbyssResult<()> {
        crate::window::resize(self.try_bevy_world_mut()?, id, width, height)
    }

    /// Shows a secondary window, which opens hidden.
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that is not a secondary window.
    pub fn show_window(&mut self, id: u64) -> AbyssResult<()> {
        crate::window::show(self.try_bevy_world_mut()?, id)
    }

    /// Gives a secondary window the keyboard.
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that is not a secondary window.
    pub fn focus_window(&mut self, id: u64) -> AbyssResult<()> {
        crate::window::focus(self.try_bevy_world_mut()?, id)
    }

    /// Changes what a window is called: zero for the primary, or a secondary window's id.
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that is not a secondary window, or zero when there
    /// is no primary window.
    pub fn retitle_window(&mut self, id: u64, title: &str) -> AbyssResult<()> {
        crate::window::retitle(self.try_bevy_world_mut()?, id, title)
    }

    /// Says whether the platform's request to close the primary window is the caller's to answer.
    ///
    /// Held, the request is reported once through [`window_state`](Self::window_state), as a
    /// secondary window's is, and the window stays; see [`crate::window::HoldClose`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppIsDriving`] / [`AbyssError::AppExited`] when the app is not the host's.
    pub fn hold_window_close(&mut self, held: bool) -> AbyssResult<()> {
        crate::window::hold_close(self.try_bevy_world_mut()?, held);
        Ok(())
    }

    /// What a window is doing: zero for the primary, or a secondary window's id.
    ///
    /// See [`crate::window::state`], including why a request to close is reported only once.
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that is not a secondary window, or zero when there
    /// is no primary window.
    pub fn window_state(&mut self, id: u64) -> AbyssResult<crate::window::WindowState> {
        crate::window::state(self.try_bevy_world_mut()?, id)
    }

    /// Whether the game is in the background, on a phone; false with no window. See
    /// [`crate::background`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppIsDriving`] / [`AbyssError::AppExited`] when the app is not the host's.
    pub fn in_background(&mut self) -> AbyssResult<bool> {
        Ok(crate::background::in_background(self.try_bevy_world_mut()?))
    }

    /// Sets the pointer's shape over a window: zero for the primary, or a secondary window's id.
    ///
    /// See [`crate::window::set_cursor`] for why it is the window's rather than the application's.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidWindowRequest`] for a number that is not a shape, and
    /// [`AbyssError::WindowNotFound`] for an id that names no window.
    pub fn set_window_cursor(&mut self, id: u64, shape: u32) -> AbyssResult<()> {
        crate::window::set_cursor(self.try_bevy_world_mut()?, id, shape)
    }

    /// The pointer's shape over a window; see [`set_window_cursor`](Self::set_window_cursor).
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that names no window.
    pub fn window_cursor(&self, id: u64) -> AbyssResult<u32> {
        crate::window::cursor(self.try_bevy_world()?, id)
    }

    /// Turns the platform's input method on in a window, for a text field the caller draws itself,
    /// its caret at `x`, `y` in the window's logical pixels; `None` turns it off. See
    /// [`crate::window::set_input_method`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that names no window.
    pub fn set_input_method(&mut self, id: Option<u64>, x: f32, y: f32) -> AbyssResult<()> {
        crate::window::set_input_method(self.try_bevy_world_mut()?, id, bevy_math::Vec2::new(x, y))
    }

    /// What an input method is composing in a window, as the last read of the windows' text left
    /// it ([`read_window_text`](Self::read_window_text)); none while it composes nothing there.
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that names no window.
    pub fn window_composition(&self, id: u64) -> AbyssResult<Option<&crate::input::Composition>> {
        let window = crate::window::any_window(self.try_bevy_world()?, id)?;
        Ok(self.text.composition(window))
    }

    /// Hides the pointer over a window and holds it there, or lets go of it where it was taken.
    ///
    /// See [`crate::window::capture_cursor`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that names no window.
    pub fn capture_window_cursor(&mut self, id: u64, captured: bool) -> AbyssResult<()> {
        crate::window::capture_cursor(self.try_bevy_world_mut()?, id, captured)
    }

    /// Shows or hides the pointer over a window, held or not; see
    /// [`crate::window::show_cursor`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that names no window.
    pub fn show_window_cursor(&mut self, id: u64, shown: bool) -> AbyssResult<()> {
        crate::window::show_cursor(self.try_bevy_world_mut()?, id, shown)
    }

    /// Whether the pointer over a window is held; see
    /// [`capture_window_cursor`](Self::capture_window_cursor).
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that names no window.
    pub fn window_cursor_captured(&self, id: u64) -> AbyssResult<bool> {
        crate::window::cursor_captured(self.try_bevy_world()?, id)
    }

    /// The operating system's handle for a secondary window, once it exists.
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that is not a secondary window.
    pub fn secondary_window_handle(&self, id: u64) -> AbyssResult<Option<(u32, u64)>> {
        crate::window::secondary_handle(self.try_bevy_world()?, id)
    }

    /// Every monitor the platform reported, the primary first. Empty on a headless world.
    pub fn monitors(&mut self) -> Vec<crate::window::MonitorRow> {
        self.try_bevy_world_mut().map(crate::window::monitors).unwrap_or_default()
    }

    /// Draws one frame of triangles into a secondary window, laid out across `size`.
    ///
    /// See [`crate::paint::submit_to`] for why the size is the caller's to say.
    ///
    /// # Errors
    ///
    /// As [`paint`](Self::paint), and [`AbyssError::WindowNotFound`] for an id that is not a
    /// secondary window with a surface.
    pub fn paint_window(
        &mut self,
        id: u64,
        vertices: &[crate::paint::PaintVertex],
        indices: &[u32],
        batches: &[crate::paint::PaintBatch],
        size: (f32, f32),
    ) -> AbyssResult<u32> {
        let result = self.with_paint(|world, paint| {
            let window = crate::window::secondary(world, id)?;
            crate::paint::submit_to(world, paint, window, vertices, indices, batches, size)
        });

        self.invalidate();
        result
    }

    /// Shows the game as `settings` say from the next frame; see [`crate::display::apply`].
    ///
    /// # Errors
    ///
    /// As [`crate::display::apply`].
    pub fn apply_display(&mut self, settings: &crate::display::DisplaySettings) -> AbyssResult<()> {
        crate::display::apply(self.try_bevy_world_mut()?, settings)
    }

    /// How the game is shown now; see [`crate::display::settings_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppExited`] once the app has exited.
    pub fn display(&mut self) -> AbyssResult<crate::display::DisplaySettings> {
        Ok(crate::display::settings_of(self.try_bevy_world_mut()?))
    }

    /// How many frames a second are drawn; see [`crate::display::frame_rate`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppExited`] once the app has exited.
    pub fn frame_rate(&mut self) -> AbyssResult<f32> {
        Ok(crate::display::frame_rate(self.try_bevy_world_mut()?))
    }

    /// The part of the screen nothing covers, as how far in from each edge it starts; see
    /// [`crate::display::safe_area`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppExited`] once the app has exited.
    pub fn safe_area(&mut self) -> AbyssResult<crate::display::SafeArea> {
        Ok(crate::display::safe_area(self.try_bevy_world_mut()?))
    }

    /// The part of the screen the device itself leaves, none of the game's own views over it; see
    /// [`crate::display::device_safe_area`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppExited`] once the app has exited.
    pub fn device_safe_area(&mut self) -> AbyssResult<crate::display::SafeArea> {
        Ok(crate::display::device_safe_area(self.try_bevy_world_mut()?))
    }

    /// Tells what a view of the game's own over the screen, called `by`, covers of it; see
    /// [`crate::display::set_covered`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppExited`] once the app has exited.
    pub fn set_covered(&mut self, by: &str, covered: crate::display::SafeArea) -> AbyssResult<()> {
        crate::display::set_covered(self.try_bevy_world_mut()?, by, covered);
        Ok(())
    }

    /// How far up from the bottom of the screen a phone's on-screen keyboard reaches, in logical
    /// pixels; none while none is shown. See [`crate::ui::keyboard::ScreenKeyboard`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppExited`] once the app has exited.
    pub fn screen_keyboard(&mut self) -> AbyssResult<f32> {
        let world = self.try_bevy_world_mut()?;
        #[cfg(feature = "ui")]
        let bottom = world
            .get_resource::<crate::ui::keyboard::ScreenKeyboard>()
            .map_or(0.0, |kept| kept.bottom);
        // A text field of the interface is what shows it, so a game built without one shows none.
        #[cfg(not(feature = "ui"))]
        let bottom = {
            let _ = world;
            0.0
        };
        Ok(bottom)
    }

    /// The refresh rates the game's display shows, and the one it shows now; see
    /// [`crate::display::refresh_rates`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppExited`] once the app has exited.
    pub fn refresh_rates(&mut self) -> AbyssResult<crate::display::RefreshRates> {
        Ok(crate::display::refresh_rates(self.try_bevy_world_mut()?))
    }

    /// The ways the game's screen can be shown; see [`crate::display::screen_modes`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppExited`] once the app has exited.
    pub fn screen_modes(&mut self) -> AbyssResult<Vec<crate::display::ScreenMode>> {
        Ok(crate::display::screen_modes(self.try_bevy_world_mut()?))
    }

    /// The screens the game can be shown on, and the place among them of the one it is on now; see
    /// [`crate::display::screens`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppExited`] once the app has exited.
    pub fn screens(&mut self) -> AbyssResult<(Vec<crate::display::Screen>, Option<usize>)> {
        Ok(crate::display::screens(self.try_bevy_world_mut()?))
    }
}
