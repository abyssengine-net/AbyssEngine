//! Particles, trails, lines and tilemaps.

use super::*;

impl AbyssWorld {
    /// Asks the emitter on `entity` to play, stop or emit on the next frame the game plays; see
    /// [`crate::particles`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and
    /// [`AbyssError::AssetsNotEnabled`] for a world with no particles.
    pub fn ask_particles(
        &mut self,
        entity: u64,
        request: crate::particles::ParticleRequest,
    ) -> AbyssResult<()> {
        let target = entity_of(entity)?;
        let world = self.try_bevy_world_mut()?;
        let requests = world
            .get_resource::<crate::particles::ParticleRequests>()
            .ok_or(AbyssError::AssetsNotEnabled)?;
        requests.ask(target, request);
        Ok(())
    }

    /// How the emitter on `entity` was as of the last frame: none out and not playing for one the
    /// engine has not moved, and in a world with no particles.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn particle_state(&mut self, entity: u64) -> AbyssResult<crate::particles::ParticleState> {
        let target = entity_of(entity)?;
        Ok(self
            .try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource::<crate::particles::ParticleRequests>())
            .map_or_else(Default::default, |requests| requests.state_of(target)))
    }

    /// Has the editor play the emitters on and under `picked` while the game is edited, held where
    /// they are while `paused`: from their start as what is picked changes, and none for none. Not
    /// in a world with no particles. See `crate::particles::ParticlePreview`.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn preview_particles(&mut self, picked: &[u64], paused: bool) -> AbyssResult<()> {
        let picked = picked.iter().map(|&bits| entity_of(bits)).collect::<AbyssResult<Vec<_>>>()?;
        if let Some(mut preview) = self
            .try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource_mut::<crate::particles::ParticlePreview>())
        {
            preview.show(picked, paused);
        }
        Ok(())
    }

    /// Starts what the editor plays again from nothing on the next frame; see
    /// [`preview_particles`](Self::preview_particles). Nothing in a world with no particles.
    pub fn restart_particle_preview(&mut self) {
        if let Some(mut preview) = self
            .try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource_mut::<crate::particles::ParticlePreview>())
        {
            preview.restart();
        }
    }

    /// How what the editor plays was on the last frame: nothing, in a world with no particles; see
    /// [`preview_particles`](Self::preview_particles).
    pub fn particle_preview(&mut self) -> crate::particles::PreviewState {
        self.try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource::<crate::particles::ParticlePreview>())
            .map(crate::particles::ParticlePreview::state)
            .unwrap_or_default()
    }

    /// The particles of the emitter on `entity` as of the last frame, in the world: none for one
    /// with none out, and in a world with no particles. See `crate::particles::ParticleView`.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn particles_of(
        &mut self,
        entity: u64,
    ) -> AbyssResult<Vec<crate::particles::ParticleView>> {
        let target = entity_of(entity)?;
        let Ok(world) = self.try_bevy_world_mut() else {
            return Ok(Vec::new());
        };
        let Some(run) = world
            .get_resource::<crate::particles::simulate::ParticleRuns>()
            .and_then(|runs| runs.get(target))
        else {
            return Ok(Vec::new());
        };

        let space = world
            .get::<crate::particles::ParticleEmitter>(target)
            .map_or(crate::particles::ParticleSpace::World, |emitter| emitter.simulation_space);
        let world_from_local = world
            .get::<bevy_transform::components::GlobalTransform>(target)
            .map_or(bevy_math::Affine3A::IDENTITY, |transform| transform.affine());
        Ok(run
            .particles
            .iter()
            .map(|particle| {
                let (position, velocity) = match space {
                    crate::particles::ParticleSpace::World => (particle.position, particle.moving),
                    crate::particles::ParticleSpace::Local => (
                        world_from_local.transform_point3(particle.position),
                        world_from_local.transform_vector3(particle.moving),
                    ),
                };
                crate::particles::ParticleView {
                    position: position.to_array(),
                    velocity: velocity.to_array(),
                    age: particle.age,
                    lifetime: particle.lifetime,
                    size: particle.size.to_array(),
                    color: particle.color.to_array(),
                }
            })
            .collect())
    }

    /// Lets go of every point the Trail on `entity` has left: its ribbon begins again from where
    /// its entity is, as one moved far at once wants. See [`crate::trail`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and
    /// [`AbyssError::AssetsNotEnabled`] for a world with no Trails.
    pub fn clear_trail(&mut self, entity: u64) -> AbyssResult<()> {
        let target = entity_of(entity)?;
        self.trail_runs()?.clear(target);
        Ok(())
    }

    /// Has the Trail on `entity` leave a point at `position`, in the world, now: its newest,
    /// lasting as each it leaves does.
    ///
    /// # Errors
    ///
    /// As [`clear_trail`](Self::clear_trail).
    pub fn add_trail_point(&mut self, entity: u64, position: [f32; 3]) -> AbyssResult<()> {
        let target = entity_of(entity)?;
        self.trail_runs()?.add_point(target, bevy_math::Vec3::from_array(position));
        Ok(())
    }

    /// The points the Trail on `entity` has left, the oldest first, in the world: none for one that
    /// has left none, and in a world with no Trails.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn trail_points(&mut self, entity: u64) -> AbyssResult<Vec<bevy_math::Vec3>> {
        let target = entity_of(entity)?;
        Ok(self.trail_runs().map(|runs| runs.points(target)).unwrap_or_default())
    }

    /// Has the Trail on `entity` leave points as it moves, or stop; nothing for an entity with
    /// none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn set_trail_emitting(&mut self, entity: u64, emitting: bool) -> AbyssResult<()> {
        let target = entity_of(entity)?;
        if let Ok(world) = self.try_bevy_world_mut()
            && let Some(mut trail) = world.get_mut::<crate::trail::Trail>(target)
            && trail.emitting != emitting
        {
            trail.emitting = emitting;
        }
        Ok(())
    }

    /// Whether the Trail on `entity` leaves points as it moves: false for an entity with none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn trail_emitting(&self, entity: u64) -> AbyssResult<bool> {
        let target = entity_of(entity)?;
        Ok(self
            .try_bevy_world()
            .ok()
            .and_then(|world| world.get::<crate::trail::Trail>(target))
            .is_some_and(|trail| trail.emitting))
    }

    /// Gives the Line on `entity` the points `points`, in its entity's space or the world's as it
    /// says; see [`crate::line`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity,
    /// [`AbyssError::EntityNotFound`] for an entity that is gone, and
    /// [`AbyssError::ComponentNotPresent`] for one with no Line.
    pub fn set_line_points(&mut self, entity: u64, points: &[[f32; 3]]) -> AbyssResult<()> {
        let target = entity_of(entity)?;
        let points: Vec<bevy_math::Vec3> =
            points.iter().map(|&point| bevy_math::Vec3::from_array(point)).collect();
        crate::line::set_points(self.try_bevy_world_mut()?, target, &points)
    }

    /// Moves the Line on `entity`'s point `index` to `point`.
    ///
    /// # Errors
    ///
    /// [`AbyssError::LinePointOutOfRange`] for an index past its last point, and those of
    /// [`set_line_points`](Self::set_line_points).
    pub fn set_line_point(&mut self, entity: u64, index: u32, point: [f32; 3]) -> AbyssResult<()> {
        let target = entity_of(entity)?;
        crate::line::set_point(
            self.try_bevy_world_mut()?,
            target,
            index,
            bevy_math::Vec3::from_array(point),
        )
    }

    /// The points of the Line on `entity`, in its entity's space or the world's as it says: none
    /// for an entity with no Line.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn line_points(&self, entity: u64) -> AbyssResult<Vec<[f32; 3]>> {
        let target = entity_of(entity)?;
        Ok(self
            .try_bevy_world()
            .ok()
            .and_then(|world| world.get::<crate::line::Line>(target))
            .map(|line| line.points.iter().map(|point| point.to_array()).collect())
            .unwrap_or_default())
    }

    /// Puts each of `cells` in its cell of the Tilemap on `entity`, writing its tiles' text once;
    /// see [`crate::tilemap`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::set_tiles`] refuses.
    pub fn set_tiles(
        &mut self,
        entity: u64,
        cells: &[crate::tilemap::TileCell],
    ) -> AbyssResult<()> {
        let target = entity_of(entity)?;
        let cells: Vec<_> = cells.iter().map(crate::tilemap::TileCell::placed).collect();
        crate::tilemap::set_tiles(self.try_bevy_world_mut()?, target, &cells)
    }

    /// Fills the cells of the Tilemap on `entity` joined to `cell`'s cell holding what it holds
    /// with what `cell` says, or empties them: how many changed.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::fill_tiles`] refuses.
    pub fn fill_tiles(&mut self, entity: u64, cell: crate::tilemap::TileCell) -> AbyssResult<u32> {
        let target = entity_of(entity)?;
        let (at, tile) = cell.placed();
        crate::tilemap::fill_tiles(self.try_bevy_world_mut()?, target, at, tile)
    }

    /// The outline of the Tilemap on `entity` as Physics 2D meets it, and its version; see
    /// [`crate::tilemap::outlines`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::outlines`] refuses.
    pub fn tilemap_outlines(
        &mut self,
        entity: u64,
    ) -> AbyssResult<(u64, Vec<crate::tilemap::TileOutline>)> {
        let target = entity_of(entity)?;
        crate::tilemap::outlines(self.try_bevy_world_mut()?, target)
    }

    /// How lit the world's point `point` is by its 2D lights, linear: what multiplies what is drawn
    /// there, one as drawn; see [`crate::light2d::light_at`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidLight`] for a point that is not one.
    pub fn light_2d_at(&mut self, point: [f32; 2]) -> AbyssResult<[f32; 3]> {
        if !point.iter().all(|number| number.is_finite()) {
            return Err(AbyssError::InvalidLight("a point that is not one".into()));
        }
        let lit = crate::light2d::light_at(
            self.try_bevy_world_mut()?,
            bevy_math::Vec2::from_array(point),
        );
        Ok([lit.red, lit.green, lit.blue])
    }

    /// The version of the outline of the Tilemap on `entity`, which changes only as the outline is
    /// made again; see [`crate::tilemap::outline_version`].
    ///
    /// # Errors
    ///
    /// As [`tilemap_outlines`](Self::tilemap_outlines) says.
    pub fn tilemap_outline_version(&mut self, entity: u64) -> AbyssResult<u64> {
        let target = entity_of(entity)?;
        crate::tilemap::outline_version(self.try_bevy_world_mut()?, target)
    }

    /// What the cell at `x`, `y` of the Tilemap on `entity` holds: a slice of zero for none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::tile_at`] refuses.
    pub fn tile_at(
        &mut self,
        entity: u64,
        x: i32,
        y: i32,
    ) -> AbyssResult<crate::tilemap::TileCell> {
        let target = entity_of(entity)?;
        let cell = bevy_math::IVec2::new(x, y);
        let tile = crate::tilemap::tile_at(self.try_bevy_world_mut()?, target, cell)?;
        Ok(crate::tilemap::TileCell::of(cell, tile))
    }

    /// Every cell of the Tilemap on `entity` holding a tile, and what it holds.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::tiles_of`] refuses.
    pub fn tiles(&mut self, entity: u64) -> AbyssResult<Vec<crate::tilemap::TileCell>> {
        let target = entity_of(entity)?;
        let tiles = crate::tilemap::tiles_of(self.try_bevy_world_mut()?, target)?;
        Ok(tiles
            .into_iter()
            .map(|(cell, tile)| crate::tilemap::TileCell::of(cell, Some(tile)))
            .collect())
    }

    /// Takes every tile off the Tilemap on `entity`.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::clear_tiles`] refuses.
    pub fn clear_tiles(&mut self, entity: u64) -> AbyssResult<()> {
        let target = entity_of(entity)?;
        crate::tilemap::clear_tiles(self.try_bevy_world_mut()?, target)
    }

    /// How wide and tall a tile of the Tilemap on `entity` is, in units: its Tile Size, or its tile
    /// set's own; see [`crate::tilemap::cell_size`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::tile_size_of`] refuses.
    pub fn tilemap_tile_size(&self, entity: u64) -> AbyssResult<[f32; 2]> {
        let target = entity_of(entity)?;
        Ok(crate::tilemap::tile_size_of(self.try_bevy_world()?, target)?.to_array())
    }

    /// The cell of the Tilemap on `entity` the world's point `point` is over.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::cell_at`] refuses.
    pub fn tilemap_cell_at(&self, entity: u64, point: [f32; 3]) -> AbyssResult<[i32; 2]> {
        let target = entity_of(entity)?;
        let point = bevy_math::Vec3::from_array(point);
        Ok(crate::tilemap::cell_at(self.try_bevy_world()?, target, point)?.to_array())
    }

    /// Gives the Tilemap on `entity` the image `image` as its tile set, 0 for none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::set_tileset`] refuses.
    pub fn set_tileset(&mut self, entity: u64, image: u64) -> AbyssResult<()> {
        let target = entity_of(entity)?;
        self.with_registry(|world, registry| {
            crate::tilemap::set_tileset(world, registry, target, image)
        })
    }

    /// The image the Tilemap on `entity` takes its tiles from: 0 for none, and for one the engine
    /// neither made nor read.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::tileset_of`] refuses.
    pub fn tileset_of(&self, entity: u64) -> AbyssResult<u64> {
        let target = entity_of(entity)?;
        crate::tilemap::tileset_of(self.try_bevy_world()?, &self.asset_registry, target)
    }

    /// The identity of the slice called `name` of the tile set of the Tilemap on `entity`.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::slice_named`] refuses.
    pub fn tileset_slice_named(&self, entity: u64, name: &str) -> AbyssResult<u64> {
        let target = entity_of(entity)?;
        crate::tilemap::slice_named(self.try_bevy_world()?, &self.asset_registry, target, name)
    }

    /// What every Trail has left, to change.
    pub(super) fn trail_runs(
        &mut self,
    ) -> AbyssResult<bevy_ecs::change_detection::Mut<'_, crate::trail::TrailRuns>> {
        self.try_bevy_world_mut()?
            .get_resource_mut::<crate::trail::TrailRuns>()
            .ok_or(AbyssError::AssetsNotEnabled)
    }

    /// Registers a provider of particle colliders, in place of one with the same id; see
    /// `crate::particles::colliders`. Nothing in a world with no particles, which nothing meets in.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidParticleColliders`] for a version other than the engine's and for an
    /// empty id.
    ///
    /// # Safety
    ///
    /// `cast` must be callable with `context` from the engine's thread until the provider is
    /// unregistered or another takes its place.
    pub unsafe fn register_particle_colliders(
        &mut self,
        id: &str,
        name: &str,
        flat: bool,
        version: u32,
        cast: crate::particles::colliders::ParticleCastFn,
        context: *mut std::ffi::c_void,
    ) -> AbyssResult<()> {
        match self
            .try_bevy_world_mut()?
            .get_resource_mut::<crate::particles::colliders::ParticleColliders>()
        {
            // SAFETY: forwarded to the caller's obligation.
            Some(mut colliders) => unsafe {
                colliders.register(id, name, flat, version, cast, context)
            },
            None if version != crate::particles::colliders::PARTICLE_COLLIDERS_VERSION => {
                Err(AbyssError::InvalidParticleColliders(format!("version {version}")))
            }
            None => Ok(()),
        }
    }

    /// Unregisters the provider of particle colliders `id`: whether there was one. None in a world
    /// with no particles.
    pub fn unregister_particle_colliders(&mut self, id: &str) -> bool {
        self.try_bevy_world_mut()
            .ok()
            .and_then(|world| {
                world.get_resource_mut::<crate::particles::colliders::ParticleColliders>()
            })
            .is_some_and(|mut colliders| colliders.unregister(id))
    }

    /// The providers of particle colliders registered, as JSON: an array of `{"id", "name",
    /// "flat"}`, in the order they were.
    pub fn particle_colliders_json(&self) -> String {
        let listed: Vec<serde_json::Value> = self
            .try_bevy_world()
            .ok()
            .and_then(|world| world.get_resource::<crate::particles::colliders::ParticleColliders>())
            .map(|colliders| {
                colliders
                    .providers()
                    .iter()
                    .map(|provider| {
                        serde_json::json!({ "id": provider.id, "name": provider.name, "flat": provider.flat })
                    })
                    .collect()
            })
            .unwrap_or_default();
        serde_json::Value::Array(listed).to_string()
    }

    /// The sub-emitters of the emitter on `entity`, as JSON: an array of `{"entity", "trigger"}`,
    /// in the order they are under it - each emitter under it with a Sub Emitter module whose
    /// nearest emitter above is it, as the engine fires them. Empty where it carries none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits no entity has.
    pub fn sub_emitters_json(&self, entity: u64) -> AbyssResult<String> {
        use crate::particles::ParticleEmitter;
        use bevy_reflect::enums::Enum;

        /// Each emitter under `at`, down to the first on each way, that is a sub-emitter.
        fn gather(world: &bevy_ecs::world::World, at: Entity, found: &mut Vec<serde_json::Value>) {
            let Some(children) = world.get::<bevy_ecs::hierarchy::Children>(at) else {
                return;
            };
            for &child in children.iter() {
                match world.get::<ParticleEmitter>(child) {
                    Some(emitter) => {
                        // By its variant's name, as a scene file says it.
                        if let Some(sub) = &emitter.sub_emitter {
                            let trigger = sub.trigger.variant_name();
                            found.push(serde_json::json!({ "entity": child.to_bits(), "trigger": trigger }));
                        }
                    }
                    None => gather(world, child, found),
                }
            }
        }

        let target = entity_of(entity)?;
        let mut found = Vec::new();
        if let Ok(world) = self.try_bevy_world()
            && world.get::<ParticleEmitter>(target).is_some()
        {
            gather(world, target, &mut found);
        }
        Ok(serde_json::Value::Array(found).to_string())
    }
}
