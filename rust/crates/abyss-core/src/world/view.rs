//! What the world's cameras draw and where: the game view, captures, recordings, previews and
//! each camera's rendering settings.

use super::*;

impl AbyssWorld {
    /// Moves the engine's camera into a window: zero for the primary, or a secondary window's id.
    ///
    /// The rectangle within it is still [`set_camera_viewport`](Self::set_camera_viewport)'s, in
    /// that window's physical pixels. See [`crate::render::set_target`] for the one thing Bevy
    /// does not notice about a camera changing windows, and [`crate::paint::host_scene`] for why
    /// the interface cameras have to be told.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] if rendering was never enabled, and
    /// [`AbyssError::WindowNotFound`] for an id that is not a secondary window.
    pub fn set_camera_window(&mut self, id: u64) -> AbyssResult<()> {
        let camera = self.render_entities.ok_or(AbyssError::NoRenderer)?.camera;
        self.with_paint(|world, paint| {
            let window = if id == 0 { None } else { Some(crate::window::secondary(world, id)?) };

            crate::render::set_target(world, camera, window)?;

            if paint.scene_window() != window {
                crate::paint::host_scene(world, paint, window);
            }

            Ok(())
        })
    }

    /// Switches the engine's camera on or off.
    ///
    /// Off, the scene costs nothing to draw, and every window's interface clears what is under it,
    /// the window the camera was drawing into included - see [`crate::paint::show_scene`]. Which
    /// window it is pointed at and the rectangle it is confined to are kept, so switching it back
    /// on puts the game back where it was. An editor switches it off while nothing shows the
    /// game: its Scene panel closed, or behind another tab.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] if rendering was never enabled.
    pub fn set_camera_active(&mut self, active: bool) -> AbyssResult<()> {
        let camera = self.render_entities.ok_or(AbyssError::NoRenderer)?.camera;
        self.with_paint(|world, paint| {
            crate::render::set_active(world, camera, active)?;

            // What the camera standing aside for a game's own starts from, at the end of the frame;
            // see `crate::render::EngineCamera`.
            if let Some(mut engine) = world.get_resource_mut::<crate::render::EngineCamera>() {
                engine.shown = active;
            }

            if paint.scene_shown() != active {
                crate::paint::show_scene(world, paint, active);
            }

            Ok(())
        })
    }

    /// The camera and light the renderer spawned, so a game can move them.
    ///
    /// They are ordinary entities with ordinary transforms; see
    /// [`crate::render::RenderEntities`] for why that is the whole of the feature.
    pub fn render_entities(&self) -> Option<crate::render::RenderEntities> {
        self.render_entities
    }

    /// Draws the game's cameras into paint texture `texture`, `width` by `height` physical pixels
    /// at `scale`, rather than into a window: an editor's Game view. See
    /// [`crate::render::GameView`] and [`crate::paint::set_view_texture`].
    ///
    /// Said again at every frame costs nothing until the size or the scale changes.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] if rendering was never enabled, and
    /// [`AbyssError::InvalidPaintFrame`] for a texture with no pixels, the reserved id, or a scale
    /// that is not a positive number.
    pub fn show_game_in(
        &mut self,
        texture: u32,
        width: u32,
        height: u32,
        scale: f32,
    ) -> AbyssResult<()> {
        if self.render_entities.is_none() {
            return Err(AbyssError::NoRenderer);
        }

        let result = self.with_paint(|world, paint| {
            let image = crate::paint::set_view_texture(world, paint, texture, width, height)?;
            crate::render::show_game_in(world, image, scale)
        });

        self.invalidate();
        result
    }

    /// Asks for a screenshot of the game as the Game view draws it and gives the number
    /// [`finished_screenshot`](Self::finished_screenshot) will say it by; see
    /// [`crate::capture::take`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] in a world that draws nothing, and as [`crate::capture::take`].
    #[cfg(feature = "editor")]
    pub fn take_screenshot(
        &mut self,
        width: u32,
        height: u32,
        supersample: u32,
        keeping: crate::capture::Keeping,
    ) -> AbyssResult<u32> {
        if self.render_entities.is_none() {
            return Err(AbyssError::NoRenderer);
        }

        crate::capture::take(self.try_bevy_world_mut()?, width, height, supersample, keeping)
    }

    /// The oldest screenshot taken since this was last asked, or `None` where none has been; see
    /// [`crate::capture::take_finished`].
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world`](Self::try_bevy_world).
    #[cfg(feature = "editor")]
    pub fn finished_screenshot(&self) -> AbyssResult<Option<crate::capture::Finished>> {
        Ok(crate::capture::take_finished(self.try_bevy_world()?))
    }

    /// Starts recording a video of the game as the Game view draws it and gives the number
    /// [`finished_recording`](Self::finished_recording) will say it by; see
    /// [`crate::record::start`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] in a world that draws nothing, and as [`crate::record::start`].
    #[cfg(feature = "editor")]
    pub fn start_recording(&mut self, request: crate::record::Request) -> AbyssResult<u32> {
        if self.render_entities.is_none() {
            return Err(AbyssError::NoRenderer);
        }

        crate::record::start(self.try_bevy_world_mut()?, request)
    }

    /// Stops the video being recorded, which is finished once its last pictures are in; see
    /// [`crate::record::stop`].
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    #[cfg(feature = "editor")]
    pub fn stop_recording(&mut self) -> AbyssResult<()> {
        crate::record::stop(self.try_bevy_world_mut()?);
        Ok(())
    }

    /// Whether a video is being recorded, and how many seconds of it have been kept; see
    /// [`crate::record::state`].
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world`](Self::try_bevy_world).
    #[cfg(feature = "editor")]
    pub fn recording(&self) -> AbyssResult<(crate::record::State, f64)> {
        Ok(crate::record::state(self.try_bevy_world()?))
    }

    /// The oldest video written since this was last asked, or `None` where none has been; see
    /// [`crate::record::take_finished`].
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world`](Self::try_bevy_world).
    #[cfg(feature = "editor")]
    pub fn finished_recording(&self) -> AbyssResult<Option<crate::record::Finished>> {
        Ok(crate::record::take_finished(self.try_bevy_world()?))
    }

    /// What [`finished_recording`](Self::finished_recording) would take, left to be taken; see
    /// [`crate::record::next_finished`].
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world`](Self::try_bevy_world).
    #[cfg(feature = "editor")]
    pub fn next_finished_recording(&self) -> AbyssResult<Option<crate::record::Finished>> {
        Ok(crate::record::next_finished(self.try_bevy_world()?))
    }

    /// Has `stage`'s camera draw into paint texture `texture`, `width` by `height` pixels at
    /// `scale` physical pixels to a logical one, for an editor to show a model in; see
    /// [`crate::preview`]. Asking again at the same size changes nothing.
    ///
    /// # Errors
    ///
    /// As [`show_game_in`](Self::show_game_in).
    #[cfg(feature = "editor")]
    pub fn show_preview_in(
        &mut self,
        stage: crate::preview::Stage,
        texture: u32,
        width: u32,
        height: u32,
        scale: f32,
    ) -> AbyssResult<()> {
        if self.render_entities.is_none() {
            return Err(AbyssError::NoRenderer);
        }

        let result = self.with_paint(|world, paint| {
            let image = crate::paint::set_view_texture(world, paint, texture, width, height)?;
            crate::preview::show_in(world, stage, image, scale)
        });

        self.invalidate();
        result
    }

    /// Stops `stage`'s camera drawing; see [`crate::preview::hide`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::Poisoned`] for a world a panic left.
    #[cfg(feature = "editor")]
    pub fn hide_preview(&mut self, stage: crate::preview::Stage) -> AbyssResult<()> {
        crate::preview::hide(self.try_bevy_world_mut()?, stage);
        Ok(())
    }

    /// Makes the entity `root`, and what is under it, the model `stage` shows, or none for `0`;
    /// see [`crate::preview::adopt`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for a root that is not
    /// there.
    #[cfg(feature = "editor")]
    pub fn adopt_preview(&mut self, stage: crate::preview::Stage, root: u64) -> AbyssResult<()> {
        let root = match root {
            0 => None,
            bits => Some(entity_of(bits)?),
        };
        crate::preview::adopt(self.try_bevy_world_mut()?, stage, root)?;
        // Marking it puts every entity of it in another table.
        self.invalidate();
        Ok(())
    }

    /// Turns `stage`'s camera round its model; see [`crate::preview::Orbit`].
    ///
    /// # Errors
    ///
    /// As [`crate::preview::Orbit::checked`].
    #[cfg(feature = "editor")]
    pub fn orbit_preview(
        &mut self,
        stage: crate::preview::Stage,
        yaw: f32,
        pitch: f32,
        zoom: f32,
    ) -> AbyssResult<()> {
        crate::preview::orbit(
            self.try_bevy_world_mut()?,
            stage,
            crate::preview::Orbit { yaw, pitch, zoom },
        )
    }

    /// Switches `stage`'s light on or off; see [`crate::preview::light`].
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut), for a world no longer reachable.
    #[cfg(feature = "editor")]
    pub fn light_preview(&mut self, stage: crate::preview::Stage, on: bool) -> AbyssResult<()> {
        crate::preview::light(self.try_bevy_world_mut()?, stage, on);
        Ok(())
    }

    /// Asks for the picture of the entity `root`, and what is under it, to be drawn and written
    /// to the PNG `file`; see [`crate::thumbnail::take`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] in a world that draws nothing,
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for a root that is
    /// not there, and as [`crate::thumbnail::take`].
    #[cfg(feature = "editor")]
    pub fn take_thumbnail(&mut self, root: u64, file: &std::path::Path) -> AbyssResult<()> {
        if self.render_entities.is_none() {
            return Err(AbyssError::NoRenderer);
        }
        let root = entity_of(root)?;
        crate::thumbnail::take(self.try_bevy_world_mut()?, root, file)?;
        // Marking it puts every entity of it in another table.
        self.invalidate();
        Ok(())
    }

    /// The oldest thumbnail done with since this was last asked, or none; see
    /// [`crate::thumbnail::take_finished`].
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut), for a world no longer reachable.
    #[cfg(feature = "editor")]
    pub fn finished_thumbnail(&mut self) -> AbyssResult<Option<crate::thumbnail::Finished>> {
        Ok(crate::thumbnail::take_finished(self.try_bevy_world_mut()?))
    }

    /// Frames `stage`'s model afresh; see [`crate::preview::reframe`].
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut), for a world no longer reachable.
    #[cfg(feature = "editor")]
    pub fn reframe_preview(&mut self, stage: crate::preview::Stage) -> AbyssResult<()> {
        crate::preview::reframe(self.try_bevy_world_mut()?, stage);
        Ok(())
    }

    /// How many of the game's cameras are drawing; see [`crate::render::game_cameras`]. Zero
    /// without rendering.
    pub fn game_cameras(&mut self) -> u32 {
        if self.render_entities.is_none() {
            return 0;
        }

        self.try_bevy_world_mut().map(crate::render::game_cameras).unwrap_or(0)
    }

    /// Shakes the camera on `camera` as far as `strength` units at most, fading over `seconds`;
    /// see [`crate::camera_follow::shake`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::camera_follow::shake`] refuses.
    pub fn shake_camera(&mut self, camera: u64, strength: f32, seconds: f32) -> AbyssResult<()> {
        let target = entity_of(camera)?;
        crate::camera_follow::shake(self.try_bevy_world_mut()?, target, strength, seconds)
    }

    /// The shot the camera on `director` shows now, by its bits, or 0 for none; see
    /// [`crate::camera_shots::live_shot`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::camera_shots::live_shot`] refuses.
    pub fn live_shot(&mut self, director: u64) -> AbyssResult<u64> {
        let director = entity_of(director)?;
        let live = crate::camera_shots::live_shot(self.try_bevy_world_mut()?, director)?;
        Ok(live.map_or(0, |live| live.to_bits()))
    }

    /// The yaw and pitch of the Look Control on `shot`, in degrees; see
    /// [`crate::camera_shots::look_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::camera_shots::look_of`] refuses.
    pub fn camera_look(&mut self, shot: u64) -> AbyssResult<[f32; 2]> {
        let shot = entity_of(shot)?;
        let (yaw, pitch) = crate::camera_shots::look_of(self.try_bevy_world_mut()?, shot)?;
        Ok([yaw, pitch])
    }

    /// Turns the Look Control on `shot` to `yaw` and `pitch`, in degrees; see
    /// [`crate::camera_shots::set_look`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::camera_shots::set_look`] refuses.
    pub fn set_camera_look(&mut self, shot: u64, yaw: f32, pitch: f32) -> AbyssResult<()> {
        let shot = entity_of(shot)?;
        crate::camera_shots::set_look(self.try_bevy_world_mut()?, shot, yaw, pitch)
    }

    /// Has `shot` follow `target`, by their bits, or nothing for 0; see
    /// [`crate::camera_shots::set_target`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::camera_shots::set_target`] refuses.
    pub fn set_camera_target(&mut self, shot: u64, target: u64) -> AbyssResult<()> {
        let shot = entity_of(shot)?;
        let target = if target == 0 { None } else { Some(entity_of(target)?) };
        crate::camera_shots::set_target(self.try_bevy_world_mut()?, shot, target)
    }

    /// Has the Look At Target on `shot` turn toward `target`, by their bits, or nothing for 0; see
    /// [`crate::camera_shots::set_look_at_target`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::camera_shots::set_look_at_target`] refuses.
    pub fn set_camera_look_at_target(&mut self, shot: u64, target: u64) -> AbyssResult<()> {
        let shot = entity_of(shot)?;
        let target = if target == 0 { None } else { Some(entity_of(target)?) };
        crate::camera_shots::set_look_at_target(self.try_bevy_world_mut()?, shot, target)
    }

    /// Has every directed camera look through the shot `shot`, by its bits, while the game is
    /// edited, or none for 0; see [`crate::camera_shots::look_through`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn look_through_shot(&mut self, shot: u64) -> AbyssResult<()> {
        let shot = if shot == 0 { None } else { Some(entity_of(shot)?) };
        crate::camera_shots::look_through(self.try_bevy_world_mut()?, shot);
        Ok(())
    }

    /// The point of the world on the XY plane under `at`, in logical pixels from the top left of
    /// where the camera on `camera` draws, through a Pixel Perfect Camera's enlargement; `None`
    /// where it sees none there. See [`crate::pixel_camera::screen_to_world`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and
    /// [`AbyssError::InvalidProjection`] for a point that is not one.
    pub fn screen_to_world(&mut self, camera: u64, at: [f32; 2]) -> AbyssResult<Option<[f32; 2]>> {
        let target = entity_of(camera)?;
        if !at.iter().all(|number| number.is_finite()) {
            return Err(AbyssError::InvalidProjection(
                "a point of the screen that is not one".into(),
            ));
        }
        Ok(crate::pixel_camera::screen_to_world(
            self.try_bevy_world_mut()?,
            target,
            bevy_math::Vec2::from_array(at),
        )
        .map(|found| found.to_array()))
    }

    /// The ray the camera on `camera` sees along through `at`, logical pixels from the top left of
    /// where it draws, as where it starts and the way it goes; `None` where it sees nothing
    /// through it. See [`crate::pixel_camera::screen_ray`].
    ///
    /// # Errors
    ///
    /// As [`screen_to_world`](Self::screen_to_world) says.
    pub fn screen_ray(
        &mut self,
        camera: u64,
        at: [f32; 2],
    ) -> AbyssResult<Option<([f32; 3], [f32; 3])>> {
        let target = entity_of(camera)?;
        if !at.iter().all(|number| number.is_finite()) {
            return Err(AbyssError::InvalidProjection(
                "a point of the screen that is not one".into(),
            ));
        }
        Ok(crate::pixel_camera::screen_ray(
            self.try_bevy_world_mut()?,
            target,
            bevy_math::Vec2::from_array(at),
        )
        .map(|(origin, direction)| (origin.to_array(), direction.to_array())))
    }

    /// Where the world's `point` is drawn, in logical pixels from the top left of where the camera
    /// on `camera` draws, through a Pixel Perfect Camera's enlargement; `None` where it does not
    /// see it. See [`crate::pixel_camera::world_to_screen`].
    ///
    /// # Errors
    ///
    /// As [`screen_to_world`](Self::screen_to_world) says.
    pub fn world_to_screen(
        &mut self,
        camera: u64,
        point: [f32; 3],
    ) -> AbyssResult<Option<[f32; 2]>> {
        let target = entity_of(camera)?;
        if !point.iter().all(|number| number.is_finite()) {
            return Err(AbyssError::InvalidProjection(
                "a point of the world that is not one".into(),
            ));
        }
        Ok(crate::pixel_camera::world_to_screen(
            self.try_bevy_world_mut()?,
            target,
            bevy_math::Vec3::from_array(point),
        )
        .map(|found| found.to_array()))
    }

    /// Changes the color the window is cleared to each frame, in sRGB as a person picks a color:
    /// the same numbers as a camera's fog make the sky and the fog one. Works while the loop runs.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] if rendering was never enabled.
    pub fn set_clear_color(&mut self, color: [f32; 4]) -> AbyssResult<()> {
        if !self.rendering {
            return Err(AbyssError::NoRenderer);
        }

        // Deliberately through the world rather than the app: while Bevy drives the loop there is
        // no app here to reach, and this is a call a host makes from inside its frame.
        self.bevy_world_mut().insert_resource(bevy_camera::ClearColor(bevy_color::Color::srgba(
            color[0], color[1], color[2], color[3],
        )));
        Ok(())
    }

    /// Whether rendering has been installed.
    pub fn is_rendering(&self) -> bool {
        self.rendering
    }

    /// What the renderer is running on, or `None` until the GPU device is built.
    ///
    /// See [`crate::render::adapter_description`] for why this is worth asking.
    pub fn adapter_description(&self) -> Option<String> {
        if !self.rendering {
            return None;
        }

        crate::render::adapter_description(self.try_bevy_world().ok()?)
    }

    /// How many entities the renderer decided to draw on the last frame.
    ///
    /// Zero without rendering, which is the truth rather than an error. See
    /// [`crate::render::visible_count`] for why this is the evidence worth having.
    pub fn visible_count(&mut self) -> u32 {
        if !self.rendering {
            return 0;
        }

        match self.try_bevy_world_mut() {
            Ok(world) => crate::render::visible_count(world),
            Err(_) => 0,
        }
    }

    /// Has the engine's camera project as the editor's Scene panel asks; see
    /// [`crate::render::set_projection`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] if rendering was never enabled, and as
    /// [`crate::render::set_projection`] says.
    pub fn set_camera_projection(
        &mut self,
        projection: &crate::render::SceneProjection,
    ) -> AbyssResult<()> {
        let camera = self.render_entities.ok_or(AbyssError::NoRenderer)?.camera;

        self.try_bevy_world_mut()
            .and_then(|world| crate::render::set_projection(world, camera, projection))
    }

    /// Has a camera of the game's - an entity with a projection, a scene's camera - project as
    /// `projection` says; see [`crate::render::set_projection`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity,
    /// [`AbyssError::InvalidProjection`] for an entity that is no camera or a projection that
    /// projects nothing, and as [`crate::render::set_projection`] says.
    pub fn set_projection_of(
        &mut self,
        camera: u64,
        projection: &crate::render::SceneProjection,
    ) -> AbyssResult<()> {
        let entity = entity_of(camera)?;
        let world = self.try_bevy_world_mut()?;
        if crate::render::projection_of(world, entity).is_err() {
            return Err(AbyssError::InvalidProjection(format!("entity {camera} is no camera")));
        }

        crate::render::set_projection(world, entity, projection)
    }

    /// How a camera of the game's projects; see [`crate::render::projection_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and
    /// [`AbyssError::InvalidProjection`] for an entity that is no camera.
    pub fn projection_of(&mut self, camera: u64) -> AbyssResult<crate::render::SceneProjection> {
        let entity = entity_of(camera)?;
        crate::render::projection_of(self.try_bevy_world()?, entity)
            .map_err(|_| AbyssError::InvalidProjection(format!("entity {camera} is no camera")))
    }

    /// Gives a light of the game's the color and strength `light` says; see
    /// [`crate::lighting::set_light`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::lighting::set_light`] says.
    pub fn set_light(
        &mut self,
        light: u64,
        value: &crate::lighting::SceneLight,
    ) -> AbyssResult<()> {
        let entity = entity_of(light)?;
        crate::lighting::set_light(self.try_bevy_world_mut()?, entity, value)
    }

    /// A light's kind, color and strength; see [`crate::lighting::light_of`].
    ///
    /// # Errors
    ///
    /// As [`Self::set_light`].
    pub fn light_of(&mut self, light: u64) -> AbyssResult<crate::lighting::SceneLight> {
        let entity = entity_of(light)?;
        crate::lighting::light_of(self.try_bevy_world()?, entity)
    }

    /// Lights what a camera of the game's sees by `ambient`, or by the world's ambient light for
    /// none; see [`crate::lighting::set_ambient`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::lighting::set_ambient`] says.
    pub fn set_ambient_of(
        &mut self,
        camera: u64,
        ambient: Option<&crate::lighting::AmbientLighting>,
    ) -> AbyssResult<()> {
        let entity = entity_of(camera)?;
        self.reshaping(entity, |world, _| crate::lighting::set_ambient(world, entity, ambient))
    }

    /// The ambient light a camera of the game's sees by as its own; see
    /// [`crate::lighting::ambient_of`].
    ///
    /// # Errors
    ///
    /// As [`Self::set_ambient_of`].
    pub fn ambient_of(
        &mut self,
        camera: u64,
    ) -> AbyssResult<Option<crate::lighting::AmbientLighting>> {
        let entity = entity_of(camera)?;
        crate::lighting::ambient_of(self.try_bevy_world()?, entity)
    }

    /// Fogs a camera of the game's as `fog` says, or clears it of fog; see
    /// [`crate::render::set_fog`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::render::set_fog`] says.
    pub fn set_fog_of(
        &mut self,
        camera: u64,
        fog: Option<&crate::render::CameraFog>,
    ) -> AbyssResult<()> {
        let entity = entity_of(camera)?;
        self.reshaping(entity, |world, _| crate::render::set_fog(world, entity, fog))
    }

    /// How a camera of the game's is fogged; see [`crate::render::fog_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and
    /// [`AbyssError::InvalidFog`] for an entity that is no camera.
    pub fn fog_of(&mut self, camera: u64) -> AbyssResult<Option<crate::render::CameraFog>> {
        let entity = entity_of(camera)?;
        crate::render::fog_of(self.try_bevy_world()?, entity)
    }

    /// Gives a 3D camera of the game's volumetric fog as `fog` says, or takes it off; see
    /// [`crate::volumetric::set_volumetric_fog`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::volumetric::set_volumetric_fog`] says.
    pub fn set_volumetric_fog_of(
        &mut self,
        camera: u64,
        fog: Option<&crate::volumetric::CameraVolumetricFog>,
    ) -> AbyssResult<()> {
        let entity = entity_of(camera)?;
        self.reshaping(entity, |world, _| crate::volumetric::set_volumetric_fog(world, entity, fog))
    }

    /// A 3D camera's volumetric fog; see [`crate::volumetric::volumetric_fog_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and
    /// [`AbyssError::InvalidFog`] for an entity that is no 3D camera.
    pub fn volumetric_fog_of(
        &mut self,
        camera: u64,
    ) -> AbyssResult<Option<crate::volumetric::CameraVolumetricFog>> {
        let entity = entity_of(camera)?;
        crate::volumetric::volumetric_fog_of(self.try_bevy_world()?, entity)
    }

    /// Makes an entity of the game's a box of fog as `volume` says, or takes its fog away; see
    /// [`crate::volumetric::set_fog_volume`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::volumetric::set_fog_volume`] says.
    pub fn set_fog_volume_of(
        &mut self,
        entity: u64,
        volume: Option<&crate::volumetric::FogVolumeSettings>,
    ) -> AbyssResult<()> {
        let entity = entity_of(entity)?;
        self.reshaping(entity, |world, registry| {
            crate::volumetric::set_fog_volume(world, registry, entity, volume)
        })
    }

    /// An entity's box of fog; see [`crate::volumetric::fog_volume_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and
    /// [`AbyssError::EntityNotFound`] for one that is not there.
    pub fn fog_volume_of(
        &mut self,
        entity: u64,
    ) -> AbyssResult<Option<crate::volumetric::FogVolumeSettings>> {
        let entity = entity_of(entity)?;
        crate::volumetric::fog_volume_of(self.try_bevy_world()?, &self.asset_registry, entity)
    }

    /// Starts loading the 3D texture the image at `path` is imported as, a fog volume's density,
    /// and returns its id; see [`crate::asset::AssetRegistry::load_volume`].
    ///
    /// # Errors
    ///
    /// As [`crate::asset::AssetRegistry::load_volume`] says.
    pub fn load_volume(&mut self, path: &str) -> AbyssResult<u64> {
        self.with_registry(|world, registry| registry.load_volume(world, path))
    }

    /// Gives a camera of the game's the sky `sky` says, or takes its sky away; see
    /// [`crate::sky::set_sky`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::sky::set_sky`] says.
    pub fn set_sky_of(
        &mut self,
        camera: u64,
        sky: Option<&crate::sky::CameraSky>,
    ) -> AbyssResult<()> {
        let entity = entity_of(camera)?;
        self.reshaping(entity, |world, _| crate::sky::set_sky(world, entity, sky))
    }

    /// The sky a camera of the game's has; see [`crate::sky::sky_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and
    /// [`AbyssError::InvalidSky`] for an entity that is no camera.
    pub fn sky_of(&mut self, camera: u64) -> AbyssResult<Option<crate::sky::CameraSky>> {
        let entity = entity_of(camera)?;
        crate::sky::sky_of(self.try_bevy_world()?, entity)
    }

    /// Makes a directional light of the game's the sun `sun` says, or no sun; see
    /// [`crate::sun::set_sun`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::sun::set_sun`] says.
    pub fn set_sun_of(
        &mut self,
        light: u64,
        sun: Option<&crate::sun::LightSun>,
    ) -> AbyssResult<()> {
        let entity = entity_of(light)?;
        self.reshaping(entity, |world, _| crate::sun::set_sun(world, entity, sun))
    }

    /// The sun a directional light of the game's is; see [`crate::sun::sun_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and
    /// [`AbyssError::InvalidLight`] for an entity that is no directional light.
    pub fn sun_of(&mut self, light: u64) -> AbyssResult<Option<crate::sun::LightSun>> {
        let entity = entity_of(light)?;
        crate::sun::sun_of(self.try_bevy_world()?, entity)
    }

    /// Makes a directional light of the game's the moon `moon` says, or no moon; see
    /// [`crate::moon::set_moon`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::moon::set_moon`] says.
    pub fn set_moon_of(
        &mut self,
        light: u64,
        moon: Option<&crate::moon::LightMoon>,
    ) -> AbyssResult<()> {
        let entity = entity_of(light)?;
        self.reshaping(entity, |world, _| crate::moon::set_moon(world, entity, moon))
    }

    /// The moon a directional light of the game's is; see [`crate::moon::moon_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and
    /// [`AbyssError::InvalidLight`] for an entity that is no directional light.
    pub fn moon_of(&mut self, light: u64) -> AbyssResult<Option<crate::moon::LightMoon>> {
        let entity = entity_of(light)?;
        crate::moon::moon_of(self.try_bevy_world()?, entity)
    }

    /// Gives a camera of the game's the clouds `clouds` says, or takes its clouds away; see
    /// [`crate::clouds::set_clouds`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::clouds::set_clouds`] says.
    pub fn set_clouds_of(
        &mut self,
        camera: u64,
        clouds: Option<&crate::clouds::CameraClouds>,
    ) -> AbyssResult<()> {
        let entity = entity_of(camera)?;
        self.reshaping(entity, |world, _| crate::clouds::set_clouds(world, entity, clouds))
    }

    /// The clouds a camera of the game's has; see [`crate::clouds::clouds_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and
    /// [`AbyssError::InvalidClouds`] for an entity that is no camera.
    pub fn clouds_of(&mut self, camera: u64) -> AbyssResult<Option<crate::clouds::CameraClouds>> {
        let entity = entity_of(camera)?;
        crate::clouds::clouds_of(self.try_bevy_world()?, entity)
    }

    /// Gives a camera of the game's the skybox `sky` says, or takes its skybox away; see
    /// [`crate::skybox::set_skybox`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::skybox::set_skybox`] says.
    pub fn set_skybox_of(
        &mut self,
        camera: u64,
        sky: Option<&crate::skybox::CameraSkybox>,
    ) -> AbyssResult<()> {
        let entity = entity_of(camera)?;
        self.reshaping(entity, |world, registry| {
            crate::skybox::set_skybox(world, registry, entity, sky)
        })
    }

    /// Starts loading the cubemap the image at `path` is imported as, a sky's, and returns its id;
    /// see [`crate::asset::AssetRegistry::load_cubemap`].
    ///
    /// # Errors
    ///
    /// As [`crate::asset::AssetRegistry::load_cubemap`] says.
    pub fn load_cubemap(&mut self, path: &str) -> AbyssResult<u64> {
        self.with_registry(|world, registry| registry.load_cubemap(world, path))
    }

    /// The skybox a camera of the game's has; see [`crate::skybox::skybox_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and
    /// [`AbyssError::InvalidSky`] for an entity that is no camera.
    pub fn skybox_of(&self, camera: u64) -> AbyssResult<Option<crate::skybox::CameraSkybox>> {
        let entity = entity_of(camera)?;
        crate::skybox::skybox_of(self.try_bevy_world()?, &self.asset_registry, entity)
    }

    /// Gives a camera of the game's the bloom `bloom` says, or takes it away; see
    /// [`crate::post::set_bloom`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::post::set_bloom`] says.
    pub fn set_bloom_of(
        &mut self,
        camera: u64,
        bloom: Option<&crate::post::CameraBloom>,
    ) -> AbyssResult<()> {
        let entity = entity_of(camera)?;
        self.reshaping(entity, |world, _| crate::post::set_bloom(world, entity, bloom))
    }

    /// A camera of the game's bloom; see [`crate::post::bloom_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and
    /// [`AbyssError::InvalidCameraEffect`] for an entity that is no camera.
    pub fn bloom_of(&mut self, camera: u64) -> AbyssResult<Option<crate::post::CameraBloom>> {
        let entity = entity_of(camera)?;
        crate::post::bloom_of(self.try_bevy_world()?, entity)
    }

    /// Gives a camera of the game's the depth of field `depth` says, or takes it away; see
    /// [`crate::post::set_depth_of_field`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::post::set_depth_of_field`] says.
    pub fn set_depth_of_field_of(
        &mut self,
        camera: u64,
        depth: Option<&crate::post::CameraDepthOfField>,
    ) -> AbyssResult<()> {
        let entity = entity_of(camera)?;
        self.reshaping(entity, |world, _| crate::post::set_depth_of_field(world, entity, depth))
    }

    /// A camera of the game's depth of field; see [`crate::post::depth_of_field_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and
    /// [`AbyssError::InvalidCameraEffect`] for an entity that is no camera.
    pub fn depth_of_field_of(
        &mut self,
        camera: u64,
    ) -> AbyssResult<Option<crate::post::CameraDepthOfField>> {
        let entity = entity_of(camera)?;
        crate::post::depth_of_field_of(self.try_bevy_world()?, entity)
    }

    /// Confines the engine's camera to a rectangle of the window, in physical pixels.
    ///
    /// `None` fills the window. See [`crate::render::set_viewport`] for why an editor needs this
    /// and why the rectangle is in physical pixels rather than logical ones.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] if rendering was never enabled.
    pub fn set_camera_viewport(&mut self, rect: Option<(u32, u32, u32, u32)>) -> AbyssResult<()> {
        let camera = self.render_entities.ok_or(AbyssError::NoRenderer)?.camera;

        self.try_bevy_world_mut().and_then(|world| crate::render::set_viewport(world, camera, rect))
    }
}
