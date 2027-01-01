//! Clips, animators and controllers.

use super::*;

impl AbyssWorld {
    /// Plays clip `clip` on the animator `entity`, faded in over `fade` seconds (at once for zero),
    /// looping or once as `looped` says, or as the clip's own setting says for none. See
    /// [`crate::animation::play`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for an entity that is
    /// not there, an id error for a clip id that names none, and [`AbyssError::InvalidAnimation`]
    /// for a fade that is not a time.
    pub fn play_clip(
        &mut self,
        entity: u64,
        clip: u64,
        fade: f32,
        looped: Option<bool>,
    ) -> AbyssResult<()> {
        self.play_action(entity, clip, fade, looped, 0, 0).map(|_| ())
    }

    /// Plays clip `clip` on the animator `entity` as [`play_clip`](Self::play_clip) does, as an
    /// action: on the layer `layer` names - by [`crate::animation::layer_key`] of its name, 0 for
    /// the first - of an animator a controller runs, at `priority`; and gives the action's id. On a
    /// layer that adds, the clip relative to its first frame plays. See
    /// [`crate::animation::play_action`].
    ///
    /// # Errors
    ///
    /// As [`play_clip`](Self::play_clip).
    pub fn play_action(
        &mut self,
        entity: u64,
        clip: u64,
        fade: f32,
        looped: Option<bool>,
        layer: u64,
        priority: i32,
    ) -> AbyssResult<u64> {
        self.play_as(entity, None, clip, fade, looped, layer, priority)
    }

    /// Plays clip `clip` on the animator `entity` as [`play_action`](Self::play_action) does, as
    /// the action `action`, whose id a command buffer gave it as it was recorded. See
    /// [`crate::animation::play_action_as`].
    ///
    /// # Errors
    ///
    /// As [`play_clip`](Self::play_clip).
    #[allow(clippy::too_many_arguments)]
    pub fn play_action_as(
        &mut self,
        entity: u64,
        action: u64,
        clip: u64,
        fade: f32,
        looped: Option<bool>,
        layer: u64,
        priority: i32,
    ) -> AbyssResult<()> {
        self.play_as(entity, Some(action), clip, fade, looped, layer, priority).map(|_| ())
    }

    /// [`play_action`](Self::play_action) as the action `action` names, or as one of the world's
    /// next id for none: the action's id.
    #[allow(clippy::too_many_arguments)]
    fn play_as(
        &mut self,
        entity: u64,
        action: Option<u64>,
        clip: u64,
        fade: f32,
        looped: Option<bool>,
        layer: u64,
        priority: i32,
    ) -> AbyssResult<u64> {
        let target = entity_of(entity)?;
        let handle = self.asset_registry.clip(clip)?;
        let fade = crate::animation::fade(fade)?;
        // Which layers add is not known until the controller is read: any but the first may.
        let relative = if layer == 0 {
            None
        } else {
            let relative = self.with_registry(|world, registry| {
                registry.relative_clip(world, clip).and_then(|relative| registry.clip(relative))
            });
            Some(relative?)
        };
        let on = crate::animation::ActionOn { layer, priority, relative };
        let world = self.try_bevy_world_mut()?;
        match action {
            None => crate::animation::play_action(world, target, clip, &handle, fade, looped, on),
            Some(action) => crate::animation::play_action_as(
                world, target, action, clip, &handle, fade, looped, on,
            )
            .map(|()| action),
        }
    }

    /// How the action `action` played on the animator `entity` is getting on, or how it ended. See
    /// [`crate::animation::action_state`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for an entity that is
    /// not there.
    pub fn action_state(
        &self,
        entity: u64,
        action: u64,
    ) -> AbyssResult<crate::animation::ActionState> {
        let target = entity_of(entity)?;
        crate::animation::action_state(self.try_bevy_world()?, target, action)
    }

    /// Has the layer `layer` names - by [`crate::animation::layer_key`] of its name - of the
    /// animator `entity` weigh `weight`, going there over `fade` seconds. See
    /// [`crate::animation::set_layer_weight`].
    ///
    /// # Errors
    ///
    /// As [`play_clip`](Self::play_clip), and [`AbyssError::InvalidAnimation`] for a weight that
    /// is not a number, and an animator no controller runs.
    pub fn set_layer_weight(
        &mut self,
        entity: u64,
        layer: u64,
        weight: f32,
        fade: f32,
    ) -> AbyssResult<()> {
        let target = entity_of(entity)?;
        let fade = crate::animation::fade(fade)?;
        crate::animation::set_layer_weight(self.try_bevy_world_mut()?, target, layer, weight, fade)
    }

    /// The events clips fired on the last frame, in the order they fired. See
    /// [`crate::animation::ClipEvents`].
    pub fn fired_events(&self) -> Vec<crate::animation::FiredEvent> {
        self.try_bevy_world()
            .ok()
            .and_then(|world| world.get_resource::<crate::animation::ClipEvents>())
            .map_or_else(Vec::new, |events| events.fired().to_vec())
    }

    /// The events on the clip `clip`, as JSON: `[{"time": seconds, "type": name, "fields": {..}}]`,
    /// in the order of their times; an empty list until it has landed.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] or what the registry says of an id that names no clip.
    pub fn clip_events(&self, clip: u64) -> AbyssResult<String> {
        let events = self.asset_registry.clip_events(clip)?;
        let mut text = String::from("[");
        for (at, event) in events.iter().enumerate() {
            if at > 0 {
                text.push(',');
            }
            text.push_str(&format!(
                "{{\"time\":{},\"type\":{},\"fields\":{}}}",
                event.time,
                serde_json::json!(event.kind),
                event.fields
            ));
        }
        text.push(']');
        Ok(text)
    }

    /// Holds the animator `entity` `time` seconds into the clip `clip`, paused. See
    /// [`crate::animation::pose`].
    ///
    /// # Errors
    ///
    /// As [`play_clip`](Self::play_clip), and [`AbyssError::InvalidAnimation`] for a time that is
    /// not one.
    pub fn pose_clip(&mut self, entity: u64, clip: u64, time: f32) -> AbyssResult<()> {
        let target = entity_of(entity)?;
        let handle = self.asset_registry.clip(clip)?;
        crate::animation::pose(self.try_bevy_world_mut()?, target, clip, &handle, time)
    }

    /// What a curve writing `field` - `BackgroundColor.a`, `Node.width` - would start from on
    /// `entity`, and the unit of a length: what is shown, the copy a UI document's canvas draws for
    /// an element of the draft among it. None where it carries no such component. See
    /// [`crate::animation::values`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for an id that is not one, and
    /// [`AbyssError::InvalidAnimation`] for a field a curve cannot write, saying why.
    pub fn curve_value(
        &self,
        entity: u64,
        field: &str,
    ) -> AbyssResult<Option<(f32, crate::model::animation::LengthUnit)>> {
        let target = entity_of(entity)?;
        crate::animation::values::shown(self.try_bevy_world()?, target, field)
            .map_err(AbyssError::InvalidAnimation)
    }

    /// Holds the copy a UI document's canvas draws for the draft's animator `entity` `time` seconds
    /// into the clip `clip`, as the Animation window's playhead shows it, its curves written into
    /// the copy alone; false where the canvas draws no copy of it. Asked each frame, as the copy is
    /// made again as the draft changes. See [`crate::ui::canvas`].
    ///
    /// # Errors
    ///
    /// As [`pose_clip`](Self::pose_clip).
    pub fn pose_canvas(&mut self, entity: u64, clip: u64, time: f32) -> AbyssResult<bool> {
        let Some(drawn) = self.canvas_copy(entity)? else {
            return Ok(false);
        };
        self.pose_clip(drawn, clip, time)?;
        Ok(true)
    }

    /// Shows the weights the clip `clip`'s curves give the blend shapes of the meshes under the
    /// animator `entity` `time` seconds in, in what is drawn alone, as the Animation window's
    /// playhead shows them; false where the clip sets none. See [`crate::shapes::pose`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`], and a clip the world
    /// has none of.
    pub fn pose_blend_shapes(&mut self, entity: u64, clip: u64, time: f32) -> AbyssResult<bool> {
        let animator = entity_of(entity)?;
        let handle = self.asset_registry.clip(clip)?;
        crate::shapes::pose(self.try_bevy_world_mut()?, animator, handle.id(), time)
    }

    /// Lets go of what [`pose_blend_shapes`](Self::pose_blend_shapes) showed under `entity`.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for an id that is not one.
    pub fn end_blend_shape_pose(&mut self, entity: u64) -> AbyssResult<()> {
        let animator = entity_of(entity)?;
        crate::shapes::end_pose(self.try_bevy_world_mut()?, animator);
        Ok(())
    }

    /// Shows the scene's objects under the animator `entity` `time` seconds into the clip `clip`,
    /// as the Animation window's playhead shows them, in what is drawn alone: everything the editor
    /// reads and saves between frames is the scene as it is. Shown from the next frame until
    /// [`end_scene_pose`](Self::end_scene_pose); asked again, moved. Whether the clip writes
    /// anything a pose shows. See [`crate::animation::scene_pose`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`], a clip the world has
    /// none of, and [`AbyssError::InvalidAnimation`] for a time that is not one.
    #[cfg(feature = "editor")]
    pub fn pose_scene(&mut self, entity: u64, clip: u64, time: f32) -> AbyssResult<bool> {
        let animator = entity_of(entity)?;
        let handle = self.asset_registry.clip(clip)?;
        crate::animation::scene_pose::pose(self.try_bevy_world_mut()?, animator, handle.id(), time)
    }

    /// Lets go of what [`pose_scene`](Self::pose_scene) showed under `entity`: drawn as it is from
    /// the next frame.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for an id that is not one.
    #[cfg(feature = "editor")]
    pub fn end_scene_pose(&mut self, entity: u64) -> AbyssResult<()> {
        let animator = entity_of(entity)?;
        crate::animation::scene_pose::end(self.try_bevy_world_mut()?, animator);
        Ok(())
    }

    /// Lets go of the copy [`pose_canvas`](Self::pose_canvas) held, its clips stopped and what they
    /// wrote put back; false where the canvas draws no copy of it.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for an id that is not one.
    pub fn end_canvas_pose(&mut self, entity: u64) -> AbyssResult<bool> {
        let Some(drawn) = self.canvas_copy(entity)? else {
            return Ok(false);
        };
        self.stop_clips(drawn)?;
        Ok(true)
    }

    /// The copy a UI document's canvas draws for the draft's element `entity`, carrying an
    /// animator.
    pub(super) fn canvas_copy(&self, entity: u64) -> AbyssResult<Option<u64>> {
        let draft = entity_of(entity)?;
        let world = self.try_bevy_world()?;
        #[cfg(feature = "ui")]
        let copy = world
            .get_resource::<crate::ui::canvas::Canvas>()
            .and_then(|canvas| canvas.drawn_for(draft))
            .filter(|&drawn| world.get::<crate::animation::Animator>(drawn).is_some())
            .map(Entity::to_bits);
        // The canvas is the interface's, which a game built without it has none of.
        #[cfg(not(feature = "ui"))]
        let copy = {
            let _ = (draft, world);
            None
        };
        Ok(copy)
    }

    /// Stops every clip the animator `entity` plays, at once. See [`crate::animation::stop`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for an entity that is
    /// not there.
    pub fn stop_clips(&mut self, entity: u64) -> AbyssResult<()> {
        self.stop_layer(entity, 0)
    }

    /// As [`stop_clips`](Self::stop_clips), and on an animator a controller runs, only what code
    /// played on the layer `layer` names by [`crate::animation::layer_key`]; 0 for every layer's.
    /// See [`crate::animation::stop_layer`].
    ///
    /// # Errors
    ///
    /// As [`stop_clips`](Self::stop_clips).
    pub fn stop_layer(&mut self, entity: u64, layer: u64) -> AbyssResult<()> {
        let target = entity_of(entity)?;
        crate::animation::stop_layer(self.try_bevy_world_mut()?, target, layer)
    }

    /// How far the animator `entity`'s clips moved it on the last frame, their root motion mixed:
    /// the travel in its own space as it stood, and the turning about its up axis, in radians; none
    /// for one that has played no clip with root motion. Worked out whether it moved the entity or
    /// not. See [`crate::animation::root`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for no such entity.
    pub fn root_motion(&self, entity: u64) -> AbyssResult<Option<(bevy_math::Vec3, f32)>> {
        let target = entity_of(entity)?;
        let world = self.try_bevy_world()?;
        let found = world.get_entity(target).map_err(|_| AbyssError::EntityNotFound(entity))?;
        Ok(found.get::<crate::animation::root::RootMotion>().map(|step| (step.moved, step.turned)))
    }

    /// Makes the component `component` one that takes the root motion of an animator on an entity
    /// carrying it or under one: such an animator is not moved, and what it would have been is kept
    /// for [`take_root_motion`](Self::take_root_motion). A package's character controller, which
    /// moves its entity itself. Asked again, nothing changes.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotRegistered`] for an id this world never gave out.
    pub fn claim_root_motion(&mut self, component: u32) -> AbyssResult<()> {
        let world = self.try_bevy_world_mut()?;
        let id = ComponentId::new(component as usize);
        if world.components().get_info(id).is_none() {
            return Err(AbyssError::ComponentNotRegistered(component));
        }
        let mut claims = world.get_resource_or_init::<crate::animation::root::RootMotionClaims>();
        if !claims.0.contains(&id) {
            claims.0.push(id);
        }
        Ok(())
    }

    /// The root motion given to `entity` since it was last taken, as an entity carrying a component
    /// that takes it is given it ([`claim_root_motion`](Self::claim_root_motion)): the travel in
    /// the world and the turning about the up axis of every animator on it or under it, added up;
    /// none left after. Nothing for an entity given none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for no such entity.
    pub fn take_root_motion(&mut self, entity: u64) -> AbyssResult<(bevy_math::Vec3, f32)> {
        let target = entity_of(entity)?;
        let world = self.try_bevy_world_mut()?;
        let mut found =
            world.get_entity_mut(target).map_err(|_| AbyssError::EntityNotFound(entity))?;
        Ok(found
            .get_mut::<crate::animation::root::ClaimedRootMotion>()
            .map(|mut claimed| {
                let taken = (claimed.moved, claimed.turned);
                *claimed = crate::animation::root::ClaimedRootMotion::default();
                taken
            })
            .unwrap_or((bevy_math::Vec3::ZERO, 0.0)))
    }

    /// Every clip the animator `entity` plays, the one last played first. See
    /// [`crate::animation::state`].
    ///
    /// # Errors
    ///
    /// As [`stop_clips`](Self::stop_clips), and [`AbyssError::InvalidAnimation`] for an entity with
    /// no animator.
    pub fn animator_state(&self, entity: u64) -> AbyssResult<Vec<crate::animation::ClipState>> {
        let target = entity_of(entity)?;
        crate::animation::state(self.try_bevy_world()?, target)
    }

    /// What the animator `entity` plays, layer by layer, as its controller runs it; see
    /// [`crate::animation::states::layers`].
    ///
    /// # Errors
    ///
    /// As [`animator_state`](Self::animator_state).
    pub fn animator_layers(&self, entity: u64) -> AbyssResult<crate::animation::states::Report> {
        let target = entity_of(entity)?;
        crate::animation::states::layers(self.try_bevy_world()?, target)
    }

    /// Reads the controller at `path` again for every animator naming it; see
    /// [`crate::asset::AssetRegistry::reload_controller`].
    ///
    /// # Errors
    ///
    /// As that, and [`AbyssError::AssetsNotEnabled`] in a world with no Bevy world.
    pub fn reload_controller(&mut self, path: &str) -> AbyssResult<()> {
        self.with_registry(|world, registry| registry.reload_controller(world, path))
    }

    /// What a built game reads of the controller at `path`; see
    /// [`crate::asset::AssetRegistry::pack_controller`].
    ///
    /// # Errors
    ///
    /// As that.
    pub fn pack_controller(&self, path: &str) -> AbyssResult<Vec<u8>> {
        self.asset_registry.pack_controller(path)
    }

    /// Reads the clip file at `path` again into the clips loaded of it; see
    /// [`crate::asset::AssetRegistry::reload_clip_file`].
    ///
    /// # Errors
    ///
    /// As that, and [`AbyssError::AssetsNotEnabled`] in a world with no Bevy world.
    pub fn reload_clip_file(&mut self, path: &str) -> AbyssResult<()> {
        self.with_registry(|world, registry| registry.reload_clip_file(world, path))
    }

    /// What a built game reads of the clip file at `path`; see
    /// [`crate::asset::AssetRegistry::pack_clip_file`].
    ///
    /// # Errors
    ///
    /// As that.
    pub fn pack_clip_file(&self, path: &str) -> AbyssResult<Vec<u8>> {
        self.asset_registry.pack_clip_file(path)
    }

    /// Whether `text` is a condition a controller's state can run in this world, or the mistake in
    /// it; see [`crate::animation::states::check_condition`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no Bevy world.
    pub fn check_condition(
        &self,
        text: &str,
    ) -> AbyssResult<Result<(), crate::animation::condition::Mistake>> {
        Ok(crate::animation::states::check_condition(self.try_bevy_world()?, text))
    }

    /// Every field a condition can read in this world; see
    /// [`crate::animation::states::readable_fields`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no Bevy world.
    pub fn condition_fields(
        &self,
    ) -> AbyssResult<Vec<(String, crate::animation::condition::Kind)>> {
        Ok(crate::animation::states::readable_fields(self.try_bevy_world()?))
    }

    /// The component a field's path names, `Abyss.Orbit.Wobble` in `Abyss.Orbit.Wobble.Speed`; see
    /// [`crate::animation::states::field_component`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no Bevy world.
    pub fn field_component<'a>(&self, name: &'a str) -> AbyssResult<&'a str> {
        Ok(crate::animation::states::field_component(self.try_bevy_world()?, name))
    }

    /// Starts a tween of what `fields` name on `entity`, to `to`, from `from` or from where each
    /// value is; its id. See [`crate::tween::start`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for an entity that is
    /// not there, and [`AbyssError::InvalidAnimation`] for what a tween cannot do, saying why.
    pub fn start_tween(
        &mut self,
        entity: u64,
        fields: &[&str],
        to: &[f32],
        from: Option<&[f32]>,
        unit: crate::model::animation::LengthUnit,
        timing: crate::tween::TweenTiming,
    ) -> AbyssResult<u64> {
        let target = entity_of(entity)?;
        let world = self.try_bevy_world_mut()?;
        let before = archetype_of(world, target);
        let id = crate::tween::start(world, target, fields, to, from, unit, timing)?;

        // An entity's first tween gives it `Tweens`, which moves it to another table.
        if before != archetype_of(world, target) {
            self.invalidate();
        }
        Ok(id)
    }

    /// How the tween `id` is getting on, or how it ended. See [`crate::tween::state`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no Bevy world.
    pub fn tween_state(&self, id: u64) -> AbyssResult<crate::tween::TweenState> {
        Ok(crate::tween::state(self.try_bevy_world()?, id))
    }

    /// Stops the tween `id` where it is, or, `complete`, where it goes; whether it was running. See
    /// [`crate::tween::stop`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no Bevy world.
    pub fn stop_tween(&mut self, id: u64, complete: bool) -> AbyssResult<bool> {
        let stopped = crate::tween::stop(self.try_bevy_world_mut()?, id, complete);
        // Its entity's tweens gone, and what it left of an element's style held over its sheets,
        // move the entity to another table.
        if stopped {
            self.invalidate();
        }
        Ok(stopped)
    }

    /// Stops every tween of `entity` where each is; how many there were. See
    /// [`crate::tween::stop_all`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for an id that is not one.
    pub fn stop_tweens(&mut self, entity: u64) -> AbyssResult<usize> {
        let target = entity_of(entity)?;
        let stopped = crate::tween::stop_all(self.try_bevy_world_mut()?, target);
        // As in `stop_tween`.
        if stopped > 0 {
            self.invalidate();
        }
        Ok(stopped)
    }

    /// Starts a tween of `material`'s value `name` - a value of the shader it runs, or of Bevy's own
    /// surface - to `to`, as `timing` says; from `from`, or from what it holds once its delay is
    /// over. See [`crate::tween::start_material`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMaterial`] for a name the material has no value of;
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id naming no material;
    /// and as [`crate::tween::start_material`].
    pub fn start_material_tween(
        &mut self,
        material: u64,
        name: &str,
        to: &[f32],
        from: Option<&[f32]>,
        timing: crate::tween::TweenTiming,
    ) -> AbyssResult<u64> {
        let value = self.asset_registry.material_value(material, name)?;
        crate::tween::start_material(
            self.try_bevy_world_mut()?,
            material,
            name,
            value,
            to,
            from,
            timing,
        )
    }

    /// Stops every tween of `material`'s values where each is; how many there were. See
    /// [`crate::tween::stop_all_material`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no Bevy world.
    pub fn stop_material_tweens(&mut self, material: u64) -> AbyssResult<usize> {
        Ok(crate::tween::stop_all_material(self.try_bevy_world_mut()?, material))
    }
}
