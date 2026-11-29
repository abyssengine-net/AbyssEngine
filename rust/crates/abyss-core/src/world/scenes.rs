//! Scenes, and where entities are in the hierarchy.

use super::*;

impl AbyssWorld {
    /// Makes a scene called `name`, read from or to be written to `path`, with nothing in it, and
    /// returns its entity. See [`crate::scene`] for what one is.
    pub fn create_scene(&mut self, name: &str, path: &str) -> AbyssResult<u64> {
        let scene = crate::scene::create(self.try_bevy_world_mut()?, name, path);
        self.invalidate();
        Ok(scene.to_bits())
    }

    /// The scene an entity is in: zero for none, and for an entity that is gone, since the caller
    /// did not choose when it died.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity.
    pub fn scene_of(&self, entity: u64) -> AbyssResult<u64> {
        let id = entity_of(entity)?;
        Ok(crate::scene::scene_of(self.try_bevy_world()?, id).map_or(0, Entity::to_bits))
    }

    /// Everything in a scene, children included, in the order each joined it, or in tree order once
    /// [`Self::sort_scene_by_tree`] has put it so.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NotAScene`] for an entity that is not a scene.
    pub fn scene_entities(&self, scene: u64) -> AbyssResult<Vec<u64>> {
        let id = Entity::try_from_bits(scene).ok_or(AbyssError::NotAScene(scene))?;
        let found = crate::scene::entities_in(self.try_bevy_world()?, id)?;
        Ok(found.into_iter().map(Entity::to_bits).collect())
    }

    /// Every scene there is, in the order they were made.
    pub fn scenes(&self) -> AbyssResult<Vec<u64>> {
        let found = crate::scene::scenes(self.try_bevy_world()?);
        Ok(found.into_iter().map(Entity::to_bits).collect())
    }

    /// The file a scene was read from or last written to; empty for one never saved.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NotAScene`] for an entity that is not a scene.
    pub fn scene_path(&self, scene: u64) -> AbyssResult<&str> {
        let id = Entity::try_from_bits(scene).ok_or(AbyssError::NotAScene(scene))?;
        crate::scene::path_of(self.try_bevy_world()?, id)
    }

    /// Says a scene was written to `path`, and calls it `name` from now on.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NotAScene`] for an entity that is not a scene.
    pub fn scene_saved_as(&mut self, scene: u64, name: &str, path: &str) -> AbyssResult<()> {
        let id = Entity::try_from_bits(scene).ok_or(AbyssError::NotAScene(scene))?;
        crate::scene::saved_as(self.try_bevy_world_mut()?, id, name, path)
    }

    /// Unloads a scene: despawns it and everything in it. Returns how many entities were in it.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NotAScene`] for an entity that is not a scene.
    pub fn unload_scene(&mut self, scene: u64) -> AbyssResult<usize> {
        let id = Entity::try_from_bits(scene).ok_or(AbyssError::NotAScene(scene))?;
        let count = crate::scene::unload(self.try_bevy_world_mut()?, id)?;
        self.invalidate();
        Ok(count)
    }

    /// Makes a scene at an id reserved for it, loading or not; see [`crate::scene::create_at`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for an id that is no entity's, and
    /// [`AbyssError::EntityAlreadyExists`] for one already spawned at.
    pub fn create_scene_at(
        &mut self,
        entity: u64,
        name: &str,
        path: &str,
        loading: bool,
    ) -> AbyssResult<()> {
        let id = entity_of(entity)?;
        crate::scene::create_at(self.try_bevy_world_mut()?, id, name, path, loading)?;
        self.invalidate();
        Ok(())
    }

    /// Whether a scene is loading; see [`crate::scene::is_loading`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::NotAScene`] for an entity that is not a scene.
    pub fn scene_is_loading(&self, scene: u64) -> AbyssResult<bool> {
        let id = Entity::try_from_bits(scene).ok_or(AbyssError::NotAScene(scene))?;
        crate::scene::is_loading(self.try_bevy_world()?, id)
    }

    /// Switches a scene to loading, or shows it; see [`crate::scene::set_loading`]. Returns how
    /// many entities are in it.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NotAScene`] for an entity that is not a scene.
    pub fn set_scene_loading(&mut self, scene: u64, loading: bool) -> AbyssResult<usize> {
        let id = Entity::try_from_bits(scene).ok_or(AbyssError::NotAScene(scene))?;
        let count = crate::scene::set_loading(self.try_bevy_world_mut()?, id, loading)?;
        self.invalidate();
        Ok(count)
    }

    /// Shows some entities of a loading scene ahead of the rest, with whatever above them is still
    /// loading; see [`crate::scene::show`]. Returns how many were shown.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity.
    pub fn show_scene_entities(&mut self, entities: &[u64]) -> AbyssResult<usize> {
        let ids = entities.iter().map(|&bits| entity_of(bits)).collect::<AbyssResult<Vec<_>>>()?;
        let count = crate::scene::show(self.try_bevy_world_mut()?, &ids);
        self.invalidate();
        Ok(count)
    }

    /// Puts a scene's list of what is in it in tree order, so that it can be taken away from the
    /// end; see [`crate::scene::sort_by_tree`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::NotAScene`] for an entity that is not a scene.
    pub fn sort_scene_by_tree(&mut self, scene: u64) -> AbyssResult<()> {
        let id = Entity::try_from_bits(scene).ok_or(AbyssError::NotAScene(scene))?;
        crate::scene::sort_by_tree(self.try_bevy_world_mut()?, id)?;
        Ok(())
    }

    /// Gives an entity a name, or takes its name away when `name` is `None`.
    ///
    /// A call of its own because a name is a **`String`**, which owns a heap allocation, so copying
    /// its bytes into a row would make two owners. The engine owns the value and the boundary
    /// carries a copy of the text. Not a command: naming is authoring, outside chunk iteration; a
    /// system names an entity with [`crate::command::CommandKind::SetName`].
    ///
    /// Returns whether the entity was there to name.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity.
    pub fn set_entity_name(&mut self, entity: u64, name: Option<&str>) -> AbyssResult<bool> {
        let id = entity_of(entity)?;
        let world = self.try_bevy_world_mut()?;

        let Ok(mut found) = world.get_entity_mut(id) else {
            // The rule every other call that names an entity somebody found follows: the caller
            // did not choose when it died.
            return Ok(false);
        };

        match name {
            Some(name) => {
                found.insert(bevy_ecs::name::Name::new(name.to_owned()));
            }
            None => {
                found.remove::<bevy_ecs::name::Name>();
            }
        }

        // Naming moves the entity between archetypes, so any chunk pointer anybody is holding is
        // now stale. Every other structural change stamps the version; so does this.
        self.invalidate();
        Ok(true)
    }

    /// Puts an entity under `parent`, zero for none, before `before`, zero for last, keeping where
    /// it is in the world with `keep_world`; see [`crate::order::place`]. Returns where it was: its
    /// parent and the sibling it came before, zero for none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity, and what
    /// [`crate::order::place`] refuses.
    pub fn place_entity(
        &mut self,
        entity: u64,
        parent: u64,
        before: u64,
        keep_world: bool,
    ) -> AbyssResult<(u64, u64)> {
        let id = entity_of(entity)?;
        let parent = optional_entity(parent)?;
        let before = optional_entity(before)?;
        let world = self.try_bevy_world_mut()?;

        let was = crate::order::place(world, id, parent, before, keep_world)?;

        // A parent given or taken away, and an order put on or taken off, move the entity between
        // archetypes; see `set_entity_name`.
        self.invalidate();
        Ok((was.parent.map_or(0, Entity::to_bits), was.before.map_or(0, Entity::to_bits)))
    }

    /// Puts `entities`, each with no parent, after the rest in the order given, as a load does a
    /// scene's; see [`crate::order::order_roots`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity, and what
    /// [`crate::order::order_roots`] refuses.
    pub fn order_roots(&mut self, entities: &[u64]) -> AbyssResult<()> {
        let ids = entities.iter().map(|&bits| entity_of(bits)).collect::<AbyssResult<Vec<_>>>()?;
        let world = self.try_bevy_world_mut()?;

        crate::order::order_roots(world, &ids)?;
        self.invalidate();
        Ok(())
    }

    /// Sorts `entities` into the order a hierarchy lists them, in place; see
    /// [`crate::order::depth_first`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity.
    pub fn sort_as_hierarchy(&self, entities: &mut [u64]) -> AbyssResult<()> {
        let ids = entities.iter().map(|&bits| entity_of(bits)).collect::<AbyssResult<Vec<_>>>()?;
        let world = self.try_bevy_world()?;

        for (slot, entity) in entities.iter_mut().zip(crate::order::depth_first(world, &ids)) {
            *slot = entity.to_bits();
        }

        Ok(())
    }

    /// What an entity is called, or `None` if nothing named it.
    pub fn entity_name(&self, entity: u64) -> AbyssResult<Option<&str>> {
        let id = entity_of(entity)?;
        let world = self.try_bevy_world()?;

        let found = world.get_entity(id).map_err(|_| AbyssError::EntityNotFound(entity))?;

        Ok(found.get::<bevy_ecs::name::Name>().map(bevy_ecs::name::Name::as_str))
    }

    /// Which entity this one is a child of, if any.
    ///
    /// # Why this is not read as a component
    ///
    /// `ChildOf` holds an `Entity`, and an entity id is a niche-optimized integer where not every
    /// bit pattern is a valid value - so its one field is `FieldKind::Entity`, which C# reads and
    /// the write gate never lets through. This answers without a component lookup, for whoever
    /// wants one entity's parent rather than a column of them.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity, and
    /// [`AbyssError::EntityNotFound`] if the world does not hold it.
    pub fn parent_of(&self, entity: u64) -> AbyssResult<Option<u64>> {
        let id = entity_of(entity)?;
        let world = self.try_bevy_world()?;

        let found = world.get_entity(id).map_err(|_| AbyssError::EntityNotFound(entity))?;

        Ok(found.get::<bevy_ecs::hierarchy::ChildOf>().map(|child| child.parent().to_bits()))
    }

    /// The entities under this one, in the order the hierarchy lists them; none for one with no
    /// children. Bevy's `Children`, kept as `ChildOf` is set; see [`crate::kin`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity, and
    /// [`AbyssError::EntityNotFound`] if the world does not hold it.
    pub fn children_of(&self, entity: u64) -> AbyssResult<Vec<u64>> {
        let id = entity_of(entity)?;
        let world = self.try_bevy_world()?;

        let found = world.get_entity(id).map_err(|_| AbyssError::EntityNotFound(entity))?;

        Ok(found.get::<bevy_ecs::hierarchy::Children>().map_or_else(Vec::new, |children| {
            children.iter().copied().map(Entity::to_bits).collect()
        }))
    }

    /// [`mesh_of`](Self::mesh_of), for a caller holding a packed id rather than an `Entity`.
    ///
    /// The FFI crate deliberately does not depend on `bevy_ecs` - everything it carries is plain
    /// data, and an `Entity` crosses as the `u64` it packs into - so the unpacking belongs here.
    pub fn mesh_of_bits(&self, entity: u64) -> Option<(u64, u64)> {
        self.mesh_of(Entity::try_from_bits(entity)?)
    }

    /// [`material_of`](Self::material_of), for a caller holding a packed id.
    pub fn material_of_bits(&self, entity: u64) -> Option<u64> {
        self.material_of(Entity::try_from_bits(entity)?)
    }

    /// [`mesh_carried`](Self::mesh_carried), for a caller holding a packed id.
    pub fn mesh_carried_bits(&self, entity: u64) -> Option<u64> {
        self.mesh_carried(Entity::try_from_bits(entity)?)
    }
}
