//! Archetypes, resources, spawning and despawning: the world's structural changes.

use super::*;

impl AbyssWorld {
    /// The archetypes registered against this world.
    pub fn archetypes(&self) -> &ArchetypeRegistry {
        &self.archetypes
    }

    /// Registers a component set that entities can be created with, returning its id.
    ///
    /// Registered up front rather than named per command so the ids are validated at setup
    /// instead of mid-frame, and so the layout arithmetic is computed once.
    pub fn register_archetype(&mut self, components: &[u32]) -> AbyssResult<u32> {
        // The registry validates against `self` while `self.archetypes` is being mutated, which
        // the borrow checker will not allow through `self`. Taking it out keeps the two borrows
        // disjoint; putting it back is unconditional.
        let mut archetypes = core::mem::take(&mut self.archetypes);
        let result = archetypes.register(self, components);
        self.archetypes = archetypes;
        result
    }

    // ------------------------------------------------------------------------------------------
    // Resources
    // ------------------------------------------------------------------------------------------

    /// Registers a resource type, returning its id.
    ///
    /// Registration and insertion are separate because a system can declare access to a resource
    /// before anything has supplied a value, exactly as it can query a component no entity has
    /// yet. See [`crate::resource`] for why this shares the component id space.
    pub fn register_resource(&mut self, spec: &ComponentSpec) -> AbyssResult<u32> {
        let descriptor = spec.descriptor()?;
        let id =
            self.bevy_world_mut().register_component_with_descriptor(descriptor).index() as u32;
        self.resources.insert(id);
        Ok(id)
    }

    /// Checks that `resource_id` was registered as a resource.
    pub fn validate_resource(&self, resource_id: u32) -> AbyssResult<()> {
        if !self.resources.contains(&resource_id) {
            return Err(AbyssError::ResourceNotRegistered(resource_id));
        }

        Ok(())
    }

    /// Inserts a zero-initialized value for the resource, replacing any existing one.
    pub fn insert_resource(&mut self, resource_id: u32) -> AbyssResult<()> {
        self.validate_resource(resource_id)?;

        let id = ComponentId::new(resource_id as usize);
        let layout = self
            .bevy_world_mut()
            .components()
            .get_info(id)
            .expect("validated immediately above")
            .layout();

        let value = OwnedValue::new(layout);

        // Bevy marks a resource by putting an `IsResource` component on the entity that holds the
        // value; hooks on `IsResource` are what maintain the id-to-entity map that
        // `get_resource_by_id` reads. Upstream documents that a custom resource must add
        // `IsResource` as a *required component* (bevy_ecs 0.20.1,
        // `src/component/register.rs:274`), but the only API for that is typed and needs
        // `R: Default`, which `IsResource` is not - it carries the resource's own id.
        //
        // So the marker is inserted by hand. Skipping it is not a cosmetic omission: without it
        // the value lands on an anonymous entity, the map is never updated, and every later read
        // reports the resource as absent.
        let existing = self.bevy_world_mut().resource_entities().get(id);
        let entity = existing.unwrap_or_else(|| self.bevy_world_mut().spawn_empty().id());

        let mut entity_mut = self.bevy_world_mut().entity_mut(entity);

        // SAFETY: `EntityWorldMut::insert_by_id` requires the pointer to reference a valid, owned
        // value of `id`'s component type. `OwnedValue` was allocated with exactly that layout
        // and zero-filled, which is valid for the plain-data resources this engine allows.
        unsafe {
            entity_mut.insert_by_id(id, value.owning_ptr());
        }

        // Only on an entity not marked already. One that held the value before keeps the marker
        // when the value is taken away - Stop takes away what a game gave a resource, and the next
        // Play gives it one again - and marking it again replaces the marker, whose hook takes the
        // value off as the marker it replaces goes (bevy_ecs 0.20.1, `src/resource.rs:184-206`):
        // the value just written would be gone at the next flush.
        if existing.is_none() {
            entity_mut.insert(IsResource::new(id));
        }

        // Insertion spawns an entity to hold the value the first time, so the world's shape has
        // changed and outstanding pointers must be treated as stale.
        self.invalidate();
        Ok(())
    }

    /// Whether the resource currently holds a value.
    pub fn has_resource(&self, resource_id: u32) -> bool {
        self.bevy_world().contains_resource_by_id(ComponentId::new(resource_id as usize))
    }

    /// Removes the resource's value. Returns whether there was one.
    pub fn remove_resource(&mut self, resource_id: u32) -> AbyssResult<bool> {
        self.validate_resource(resource_id)?;

        let removed =
            self.bevy_world_mut().remove_resource_by_id(ComponentId::new(resource_id as usize));
        if removed {
            self.invalidate();
        }

        Ok(removed)
    }

    /// Removes the resource's value and the entity Bevy held it on: what a registration nothing
    /// will give a value again is let go of with, as the code that registered it is. Returns
    /// whether it had a value.
    ///
    /// [`remove_resource`](Self::remove_resource) leaves that entity, still marked as the
    /// resource's, for the next value to go on (bevy_ecs 0.20.1, `src/world/mod.rs:3819-3829`),
    /// which is what puts a value back where it was at Stop. A registration let go of would keep
    /// it for good: one more entity at every build of a game's scripts, for each resource they
    /// register. The marker goes first, which takes the resource out of Bevy's map of them
    /// (`src/resource.rs:184-201`), so the entity goes as any other does, where despawning a
    /// resource's own is warned of (`src/resource.rs:203-205`).
    pub fn forget_resource(&mut self, resource_id: u32) -> AbyssResult<bool> {
        let removed = self.remove_resource(resource_id)?;

        let world = self.bevy_world_mut();
        if let Some(entity) = world.resource_entities().get(ComponentId::new(resource_id as usize))
        {
            let mut held = world.entity_mut(entity);
            held.remove::<IsResource>();
            held.despawn();
            self.invalidate();
        }

        Ok(removed)
    }

    /// A raw pointer to the resource's value.
    ///
    /// Valid until this resource is removed, as [`crate::resource`] explains: spawning, despawning
    /// and inserting over its value or other resources leave it where it is. Removing and
    /// re-inserting this one may move it, which is why the version counter covers resources too.
    pub fn resource_ptr(&self, resource_id: u32) -> AbyssResult<*mut u8> {
        self.validate_resource(resource_id)?;

        self.bevy_world()
            .get_resource_by_id(ComponentId::new(resource_id as usize))
            .map(|ptr| ptr.as_ptr().cast_mut())
            .ok_or(AbyssError::ResourceNotInserted(resource_id))
    }

    /// Fetches one pointer per term into `out`, taking the borrows those terms declare.
    ///
    /// The resource half of [`Query::resolve`](crate::Query::resolve): borrows are taken before the
    /// memory is touched and given back with [`release_resources`](Self::release_resources), a
    /// system run being the scope.
    ///
    /// Pointers are resolved *before* any borrow is taken and written only once all succeeded, so a
    /// missing resource leaves no borrows held and `out` is never half-filled; the second pass is a
    /// hash lookup per resource, with no scratch allocation.
    ///
    /// Reports [`AbyssError::ConflictingResourceBorrow`] when borrow checking is on and a term
    /// clashes with a borrow already outstanding.
    pub fn resource_pointers(
        &mut self,
        terms: &[ResourceTerm],
        out: &mut [*mut u8],
    ) -> AbyssResult<()> {
        debug_assert!(out.len() >= terms.len(), "caller must size the output for every term");

        for term in terms {
            self.resource_ptr(term.resource_id)?;
        }

        self.borrows.acquire_resources(terms)?;

        for (slot, term) in out.iter_mut().zip(terms) {
            *slot = self.resource_ptr(term.resource_id)?;
        }

        Ok(())
    }

    /// Gives back the borrows [`resource_pointers`](Self::resource_pointers) took.
    ///
    /// A no-op when borrow checking is off, and harmless when the borrows were never taken - the
    /// ledger is a diagnostic and must not become a second source of failure.
    pub fn release_resources(&mut self, terms: &[ResourceTerm]) {
        self.borrows.release_resources(terms);
    }

    /// Spawns `count` entities, each carrying every component in `component_ids`, each as its
    /// declaration says it starts - a C# struct's field initializers - or zero.
    ///
    /// Zero where nothing says otherwise, as a C#-declared component has no Rust type and no
    /// `Default`; see [`set_component_start`](Self::set_component_start). C# then writes the values
    /// through the chunk pointers.
    ///
    /// # Performance
    ///
    /// Bevy has no type-erased batch-spawn path, so this inserts one entity at a time: a load cost,
    /// not a per-frame one.
    pub fn spawn_batch(&mut self, component_ids: &[u32], count: u32) -> AbyssResult<Vec<Entity>> {
        for &id in component_ids {
            self.validate_table_component(id)?;
            // Zero is a value of plain data and not of anything else; see `is_made_from_bytes`.
            // An empty list owns nothing, so one copied into every entity is a list of each's own.
            if !self.is_list(id) {
                self.validate_made_from_bytes(id)?;
            }
        }

        let ids: Vec<ComponentId> =
            component_ids.iter().map(|&id| ComponentId::new(id as usize)).collect();

        // One source buffer per component, reused for every entity: its start where its declaration
        // gives one, and zeroes otherwise. `insert_by_ids` moves out of each pointer, but these
        // components have no drop and no interior pointers, so the buffer is indistinguishable from
        // a freshly made one every time.
        let mut scratch = Vec::with_capacity(ids.len());
        for &id in &ids {
            let layout = self
                .bevy_world_mut()
                .components()
                .get_info(id)
                .expect("validated immediately above")
                .layout();
            scratch.push(match self.list_item(id.index() as u32) {
                Some(item) => OwnedValue::holding(layout, item.empty().as_bytes()),
                None => self.started_value(id, layout),
            });
        }

        let mut spawned = Vec::with_capacity(count as usize);
        for _ in 0..count {
            let mut entity = self.bevy_world_mut().spawn_empty();

            // SAFETY: `EntityWorldMut::insert_by_ids` (bevy_ecs 0.20.1,
            // `src/world/entity_access/world_mut.rs:1204`) requires each pointer to point to a
            // valid, owned value of the component at the same index in `ids`. Each `OwnedValue`
            // was allocated with exactly that component's layout and holds its declared start, a
            // list's empty header, or zeros, each a valid value of the plain-data components this
            // engine allows. The pointers are distinct because `scratch` holds one allocation per
            // component.
            unsafe {
                entity.insert_by_ids(&ids, scratch.iter().map(OwnedValue::owning_ptr));
            }

            spawned.push(entity.id());
        }

        self.invalidate();
        Ok(spawned)
    }

    /// Despawns an entity, reporting whether there was one to despawn.
    ///
    /// The answer is the return value and not a warning as well, which is what Bevy's own
    /// `despawn` adds (bevy_ecs 0.20.1, `src/world/mod.rs:1576-1583`); see `crate::log`.
    pub fn despawn(&mut self, entity: Entity) -> bool {
        let despawned = self.bevy_world_mut().try_despawn(entity).is_ok();
        if despawned {
            self.invalidate();
        }
        despawned
    }
}
