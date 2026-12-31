//! What the editor's Inspector reads and writes of entities and components.

use super::*;

impl AbyssWorld {
    /// Fills `out` with a page of this world's entities and returns `(written, total)`.
    ///
    /// Walks and sorts every entity in the world; see [`crate::inspect::entities`] for why, and
    /// for why this is not a per-frame call on a large one.
    pub fn entities(&self, skip: u32, out: &mut [crate::inspect::EntityRow]) -> (u32, u32) {
        match self.try_bevy_world() {
            Ok(world) => crate::inspect::entities(world, skip, out),
            Err(_) => (0, 0),
        }
    }

    /// The components an entity carries, by id, in the order an inspector lists them: the order
    /// the world registered them in, with a component loaded again where the one it replaced was.
    ///
    /// # A component loaded again
    ///
    /// A game's C# rebuilt with the editor open registers its components again, after everything
    /// else, and [`move_component`](Self::move_component) moves the values across. Listed by id,
    /// they would sink below the rest at every rebuild, so one a move went onto takes the place of
    /// the one it came from.
    ///
    /// # Errors
    ///
    /// [`AbyssError::EntityNotFound`] if the entity is gone or never existed.
    pub fn components_of(&self, entity: u64) -> AbyssResult<Vec<u32>> {
        let entity = entity_of(entity)?;
        let mut components = crate::inspect::components_of(self.try_bevy_world()?, entity)?;

        if !self.places.is_empty() {
            components.sort_by_key(|&component| (self.place_of(component), component));
        }

        Ok(components)
    }

    /// Where a component is listed among an entity's: at its own id, or where the one a move
    /// took its values from was.
    pub(super) fn place_of(&self, component: u32) -> u32 {
        self.places.get(&component).copied().unwrap_or(component)
    }

    /// Lists `to` where `from` is listed from now on: what a move from one onto the other does.
    /// See [`components_of`](Self::components_of).
    pub(crate) fn take_place(&mut self, to: u32, from: u32) {
        let place = self.place_of(from);
        self.places.insert(to, place);
    }

    /// Stops a declared component's name finding it, if it still does: what a move off it and a
    /// strip do, since no code declares it any more. A name registered again since finds the new
    /// registration, and is left alone.
    ///
    /// The registration itself stays - a world cannot take one back - and so does what it is called
    /// ([`component_name`](Self::component_name)), which is how anything still holding its id says
    /// what it was.
    pub(crate) fn forget_declared_name(&mut self, component: u32) {
        self.dynamic_names.retain(|_, id| *id != component);
        if let Ok(world) = self.try_bevy_world_mut()
            && let Some(mut targets) = world.get_resource_mut::<crate::animation::CurveTargets>()
        {
            targets.retain(|_, (id, _)| id.index() as u32 != component);
        }
    }

    /// The components Bevy puts on an entity along with this one, by id: the components it
    /// requires, and theirs, in the order Bevy inserts them.
    ///
    /// Read from `ComponentInfo::required_components` (bevy_ecs 0.20.1,
    /// `src/component/info.rs:142`), whose ids include what is required of what is required
    /// (`src/component/required.rs:306-314`). An editor hides a marker that arrived this way, since
    /// it came with something shown and nobody sets it, and takes off only what nothing left on
    /// the entity requires.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotRegistered`] for an id that names nothing.
    pub fn required_components(&self, component: u32) -> AbyssResult<Vec<u32>> {
        let info = self
            .try_bevy_world()?
            .components()
            .get_info(ComponentId::new(component as usize))
            .ok_or(AbyssError::ComponentNotRegistered(component))?;

        Ok(info.required_components().iter_ids().map(|id| id.index() as u32).collect())
    }

    /// What a load would give each of `asked` on its own, field by field, if the entity were built
    /// from `roots` as a load builds it: what a scene does not need to write. See
    /// [`crate::implied`].
    ///
    /// A byte-based root starts as [`start_value`](Self::start_value) says, as a load spawns it;
    /// any other is added with its default, as Add Component adds it. Each answer follows the
    /// component's field table ([`component_fields`](Self::component_fields)) and its enums
    /// ([`crate::choice::choices_of`]). Bevy is asked with a temporary entity that is despawned
    /// again, so every column pointer resolved before this is stale, as after any structural
    /// change.
    ///
    /// # Errors
    ///
    /// [`AbyssError::EntityNotFound`] for a removed entity, and
    /// [`AbyssError::ComponentNotRegistered`] for an id that names nothing.
    pub fn given(
        &mut self,
        entity: u64,
        roots: &[u32],
        asked: &[u32],
    ) -> AbyssResult<Vec<crate::implied::Given>> {
        let entity = entity_of(entity)?;

        let known = |id: u32| {
            self.try_bevy_world()?
                .components()
                .get_info(ComponentId::new(id as usize))
                .map(|_| ComponentId::new(id as usize))
                .ok_or(AbyssError::ComponentNotRegistered(id))
        };

        let mut starts = Vec::with_capacity(roots.len());
        for &root in roots {
            let id = known(root)?;
            let start = if self.is_made_from_bytes(root) {
                let mut bytes = vec![0; self.component_size(root).unwrap_or(0) as usize];
                self.start_value(root, &mut bytes)?;
                crate::implied::Start::Bytes(bytes)
            } else if let Some(item) = self.list_item(root) {
                // Empty, so it owns nothing a copy would share.
                crate::implied::Start::Bytes(item.empty().as_bytes().to_vec())
            } else {
                crate::implied::Start::Default
            };
            starts.push((id, start));
        }

        let tables = asked
            .iter()
            .map(|&id| Ok((known(id)?, self.component_fields(id).unwrap_or_default().to_vec())))
            .collect::<AbyssResult<Vec<_>>>()?;
        let tables = tables.iter().map(|(id, fields)| (*id, fields.as_slice())).collect::<Vec<_>>();

        let answer = crate::implied::given(self.try_bevy_world_mut()?, entity, &starts, &tables)?;
        self.invalidate();
        Ok(answer)
    }

    /// Writes into `out` what a new value of a component made from bytes starts as: its own
    /// default where the engine declares it with one - a transform is the identity - and for one
    /// declared from C# what its declaration said (its field initializers; see
    /// [`set_component_start`](Self::set_component_start)), or zero. The same value Add Component
    /// gives it.
    ///
    /// What a scene load spawns it with, before it writes what the file says: a field the file
    /// leaves out then holds what [`given`](Self::given) compared it with.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotPlainData`] for a component not made from bytes, whose starting
    /// value its own type makes, and [`AbyssError::InvalidLayout`] for an `out` shorter than one
    /// value.
    pub fn start_value(&self, component: u32, out: &mut [u8]) -> AbyssResult<()> {
        // A list's is what a new item of it starts as.
        if let Some(item) = self.list_item(component) {
            let start = &item.start;
            if out.len() < start.len() {
                return Err(AbyssError::InvalidLayout { size: out.len() as u32, align: item.size });
            }
            out[..start.len()].copy_from_slice(start);
            return Ok(());
        }

        self.validate_made_from_bytes(component)?;

        let size =
            self.component_size(component).ok_or(AbyssError::ComponentNotRegistered(component))?;
        if out.len() < size as usize {
            return Err(AbyssError::InvalidLayout { size: out.len() as u32, align: size });
        }

        let out = &mut out[..size as usize];
        match self.engine_component_by_id(component) {
            Some(engine) => (engine.start)(engine.fields, out),
            None => match self.component_starts.get(&component) {
                Some(start) => out.copy_from_slice(start),
                None => out.fill(0),
            },
        }

        Ok(())
    }

    /// Says what a new value of a component a scripting language declared starts as: `start`, one
    /// value's bytes, which a C# struct's constructor made from its field initializers. What
    /// [`start_value`](Self::start_value) gives from then on - Add Component, and a scene load
    /// before it writes what the file says - and what [`spawn_batch`](Self::spawn_batch) and an
    /// insert give a new one. All zero is the same as saying nothing.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotRegistered`] for an id that names nothing, and
    /// [`AbyssError::InvalidLayout`] for a component the engine declares, whose start its own type
    /// makes, or bytes that are not one value of it.
    pub fn set_component_start(&mut self, component: u32, start: &[u8]) -> AbyssResult<()> {
        // A list's is what a new item of it starts as.
        if self.is_list(component) {
            return self.set_list_start(component, start);
        }

        let size =
            self.component_size(component).ok_or(AbyssError::ComponentNotRegistered(component))?;
        if !self.dynamic_components.contains(&component) || start.len() != size as usize {
            return Err(AbyssError::InvalidLayout { size: start.len() as u32, align: size });
        }

        if start.iter().all(|&byte| byte == 0) {
            self.component_starts.remove(&component);
        } else {
            self.component_starts.insert(component, start.into());
        }

        Ok(())
    }

    /// A new value of a plain-data component, as [`start_value`](Self::start_value) gives it for
    /// one declared with a start, and zero for any other.
    pub(super) fn started_value(&self, id: ComponentId, layout: Layout) -> OwnedValue {
        match self.component_starts.get(&(id.index() as u32)) {
            Some(start) => OwnedValue::holding(layout, start),
            None => OwnedValue::new(layout),
        }
    }

    /// The components every entity in one archetype carries, by id.
    ///
    /// See [`crate::inspect::archetype_components`] for why the answer never changes.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ArchetypeNotFound`] if the number names no archetype this world has built.
    pub fn archetype_components(&self, archetype: u32) -> AbyssResult<Vec<u32>> {
        crate::inspect::archetype_components(self.try_bevy_world()?, archetype)
            .ok_or(AbyssError::ArchetypeNotFound(archetype))
    }

    /// What a component is called: the shortest name that finds it again.
    ///
    /// Bevy's short name - `DirectionalLight` - unless that name finds something else, which
    /// happens two ways: a game declared a component of the same name, which
    /// [`component_by_name`](Self::component_by_name) finds first, or two Rust types share it and
    /// the registry will not guess. Then it is the full type path, which is what a scene file has
    /// to write for the name to come back as this component rather than the other one.
    pub fn component_name(&self, component: u32) -> Option<String> {
        let world = self.try_bevy_world().ok()?;
        let short = crate::inspect::component_name(world, component)?;

        if matches!(self.find_component(&short), Some(Named::Id(found)) if found == component) {
            return Some(short);
        }

        Some(
            crate::reflect::full_name(world, ComponentId::new(component as usize)).unwrap_or(short),
        )
    }

    /// What a component is, as a set of `COMPONENT_*` bits; `None` if the id names nothing.
    ///
    /// See [`crate::inspect::COMPONENT_IS_RUST`] and its neighbors for what each one decides.
    pub fn component_traits(&self, component: u32) -> Option<u32> {
        let info = self
            .try_bevy_world()
            .ok()?
            .components()
            .get_info(ComponentId::new(component as usize))?;

        let mut traits = 0;

        if info.type_id().is_some() {
            traits |= crate::inspect::COMPONENT_IS_RUST;
        }

        if self.is_made_from_bytes(component) {
            traits |= crate::inspect::COMPONENT_IS_PLAIN_DATA;
        }

        if self.is_engine_component(component) {
            traits |= crate::inspect::COMPONENT_IS_ENGINE;
        }

        let world = self.try_bevy_world().ok()?;
        let id = ComponentId::new(component as usize);

        if crate::computed::is_computed(world, id) {
            traits |= crate::inspect::COMPONENT_IS_COMPUTED;
        }

        if self.has_start(world, id) {
            traits |= crate::inspect::COMPONENT_CAN_BE_ADDED;
        }

        if crate::list::is_list(world, id) {
            traits |= crate::inspect::COMPONENT_IS_LIST;
        }

        if crate::implied::serializes_all_fields(world, id) {
            traits |= crate::inspect::COMPONENT_SERIALIZES_ALL_FIELDS;
        }

        // Asked only of what the registry describes: a table declared by hand, here or in C#,
        // says what it says, and whether its author left something out is not the engine's to
        // know.
        if !self.is_engine_component(component)
            && !self.dynamic_fields.contains_key(&component)
            && crate::reflect::registered_is_complete(world, id) == Some(false)
        {
            traits |= crate::inspect::COMPONENT_IS_PARTIAL;
        }

        Some(traits)
    }

    /// Whether something says what a new value of the component is: a Rust type Bevy's registry
    /// can make, plain data, which its declaration starts or zero does, or a list, which starts
    /// empty. What [`add_component`](Self::add_component) can put on, and
    /// [`reset_components`](Self::reset_components) set back.
    fn has_start(&self, world: &bevy_ecs::world::World, id: ComponentId) -> bool {
        self.is_made_from_bytes(id.index() as u32)
            || crate::list::is_list(world, id)
            || crate::reflect::has_default(world, id)
    }

    /// Whether a value of the component may be made from bytes - zeroed at a spawn, or copied in
    /// from a command buffer.
    ///
    /// Everything declared from C#, whose contract is plain data, and the engine's own components,
    /// which it declares plain. Never Bevy's or a plugin's: those hold handles, enums and entities,
    /// and a byte pattern is not a value of them - a zeroed `Mesh3d` is a reference count at
    /// address zero.
    pub fn is_made_from_bytes(&self, component: u32) -> bool {
        self.dynamic_components.contains(&component) || self.is_engine_component(component)
    }

    /// Refuses a component whose values cannot be made from bytes; see
    /// [`is_made_from_bytes`](Self::is_made_from_bytes).
    pub fn validate_made_from_bytes(&self, component: u32) -> AbyssResult<()> {
        if self.is_made_from_bytes(component) {
            Ok(())
        } else {
            Err(AbyssError::ComponentNotPlainData(component))
        }
    }

    /// Adds a component to an entity with a starting value, and reports whether it did.
    ///
    /// The starting value is the type's own default when it has a Rust type Bevy's registry can
    /// create (a light arrives lit, a transform as the identity, with whatever the type requires
    /// alongside), and zero when it was declared from C#, whose values are plain data without a
    /// constructor. That is what the Inspector's Add Component adds: the component as its author
    /// defined a new one. `Ok(false)` when the entity already has it, which is left untouched.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentHasNoDefault`] for a Rust type the registry cannot create,
    /// [`AbyssError::EntityNotFound`] for a removed entity, and whatever
    /// [`validate_table_component`](Self::validate_table_component) reports about the id.
    pub fn add_component(&mut self, entity: u64, component: u32) -> AbyssResult<bool> {
        let entity = entity_of(entity)?;
        self.validate_table_component(component)?;

        let id = ComponentId::new(component as usize);
        let rust = self.try_bevy_world()?.components().get_info(id).and_then(|info| info.type_id());

        let added = if rust.is_some() {
            match crate::reflect::insert_default(self.try_bevy_world_mut()?, entity, id) {
                // The engine's own plain components do not all register a default - `LayoutProbe`
                // is reflected as no component at all - and zero is what the engine already says
                // they start as.
                Err(AbyssError::ComponentHasNoDefault(_))
                    if self.is_engine_component(component) =>
                {
                    self.insert_started(entity, id)?
                }
                other => other?,
            }
        } else {
            self.insert_started(entity, id)?
        };

        if added {
            // A component added moves the entity to another table, so every chunk pointer resolved
            // before this is stale - the same rule every structural change follows.
            self.invalidate();
        }

        Ok(added)
    }

    /// Removes a component from an entity, and reports whether it was there.
    ///
    /// Only that component: what it required stays, since Bevy's `remove_with_requires` removes
    /// every required component whether or not something else still needs it (bevy_ecs 0.20.1,
    /// `src/world/entity_access/world_mut.rs:1372-1378`), and which may go is the editor's
    /// decision. Hooks and observers run as for any removal, so removing
    /// [`Disabled`](bevy_ecs::entity_disabling::Disabled) brings back what was under it. Any
    /// storage works: unlike adding, removing creates no value, so sparse-set components go the
    /// same way as table ones.
    ///
    /// # Errors
    ///
    /// [`AbyssError::EntityNotFound`] for a removed entity, [`AbyssError::NotAComponent`] for a
    /// resource's id, and [`AbyssError::ComponentNotRegistered`] for an id that names nothing.
    pub fn remove_component(&mut self, entity: u64, component: u32) -> AbyssResult<bool> {
        let entity = entity_of(entity)?;

        // A resource is a component on a hidden entity; see `validate_table_component`.
        if self.resources.contains(&component) {
            return Err(AbyssError::NotAComponent(component));
        }

        let id = ComponentId::new(component as usize);
        if self.try_bevy_world()?.components().get_info(id).is_none() {
            return Err(AbyssError::ComponentNotRegistered(component));
        }

        let mut target = self
            .try_bevy_world_mut()?
            .get_entity_mut(entity)
            .map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;

        if !target.contains_id(id) {
            return Ok(false);
        }

        target.remove_by_id(id);

        // The entity moved to another table; see `add_component`.
        self.invalidate();
        Ok(true)
    }

    /// Every component that could be put on an entity with [`add_component`](Self::add_component),
    /// by the name that finds it again and the crate it comes from - what the inspector's Add
    /// Component list offers.
    ///
    /// Bevy's and every plugin's component types the registry can make a value of, whether or not
    /// this world has registered them yet, and every component declared from C#, whose values are
    /// plain data and start at zero. Not what Bevy works out for itself ([`crate::computed`]),
    /// which nobody adds, not Bevy's own standard material's component, which only the engine's
    /// drawings carry (a game's is a [`crate::surface::SurfaceMaterial`]'s), and not a type the
    /// registry cannot make. Sorted by name.
    ///
    /// # Errors
    ///
    /// Only for a world that has been handed to a host and is not reachable.
    pub fn addable_components(&self) -> AbyssResult<Vec<(String, String)>> {
        let world = self.try_bevy_world()?;
        let mut found: Vec<(String, String)> = Vec::new();

        for makeable in crate::reflect::makeable(world) {
            if crate::computed::is_computed_type(world, makeable.type_id)
                || makeable.type_id
                    == std::any::TypeId::of::<bevy_pbr::MeshMaterial3d<bevy_pbr::StandardMaterial>>(
                    )
            {
                continue;
            }

            // The name that finds this type again, as `component_name` chooses it: the short one
            // unless that finds something else.
            let name = if self.finds_type(makeable.short, makeable.type_id) {
                makeable.short
            } else {
                makeable.full
            };

            found.push((name.to_string(), makeable.module.to_string()));
        }

        for name in self.dynamic_names.keys() {
            found.push((name.clone(), "game".to_string()));
        }

        found.sort();
        found.dedup_by(|later, earlier| later.0 == earlier.0);
        Ok(found)
    }

    /// The enums a component holds, which its field table cannot describe; see [`crate::choice`].
    ///
    /// Empty for a component declared from C#, and for one Bevy's registry cannot reach.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotRegistered`] for an id that names nothing.
    pub fn component_choices(
        &self,
        component: u32,
    ) -> AbyssResult<std::sync::Arc<[crate::choice::Choice]>> {
        let world = self.try_bevy_world()?;
        let id = ComponentId::new(component as usize);
        if world.components().get_info(id).is_none() {
            return Err(AbyssError::ComponentNotRegistered(component));
        }

        Ok(crate::choice::choices_of(world, id))
    }

    /// The enums a component holds, as [`crate::choice::choices_json`] writes them, each variant
    /// with the value choosing it gives: what the editor's inspector shows, and a scene asks of.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotRegistered`] for an id that names nothing.
    pub fn component_choices_json(&self, component: u32) -> AbyssResult<String> {
        let choices = self.component_choices(component)?;
        let world = self.try_bevy_world()?;
        Ok(match world.get_resource::<bevy_ecs::reflect::AppTypeRegistry>() {
            Some(registry) => crate::choice::choices_json(&choices, &registry.read()),
            // A world with no registry has no choices, so none has a value to make.
            None => crate::choice::choices_json(&choices, &bevy_reflect::TypeRegistry::empty()),
        })
    }

    /// What a component's fields say about themselves - how they are shown and what they were
    /// called before; see [`crate::hint`].
    ///
    /// Empty for a component declared from C#, which says all of it on its own side, and for one
    /// Bevy's registry cannot reach.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotRegistered`] for an id that names nothing.
    pub fn field_hints(
        &self,
        component: u32,
    ) -> AbyssResult<std::sync::Arc<[crate::hint::FieldHint]>> {
        let world = self.try_bevy_world()?;
        let id = ComponentId::new(component as usize);
        if world.components().get_info(id).is_none() {
            return Err(AbyssError::ComponentNotRegistered(component));
        }

        Ok(crate::hint::hints_of(world, id))
    }

    /// The value of every enum one entity's component holds, as `(path, JSON)`; see
    /// [`crate::choice::read`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotRegistered`], [`AbyssError::EntityNotFound`] and
    /// [`AbyssError::ComponentNotPresent`].
    pub fn read_choices(&self, entity: u64, component: u32) -> AbyssResult<Vec<(String, String)>> {
        let entity = entity_of(entity)?;
        let world = self.try_bevy_world()?;
        let id = ComponentId::new(component as usize);
        if world.components().get_info(id).is_none() {
            return Err(AbyssError::ComponentNotRegistered(component));
        }

        let mut values = crate::choice::read(world, entity, id)?;

        // A sprite's image, which the world keeps, knowing its file; see `crate::sprite`.
        if crate::sprite::is_sprite(world, id)
            && let Some(json) = crate::sprite::image_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::sprite::IMAGE_CHOICE.to_owned(), json));
        }

        // And a particle emitter's texture, kept as a sprite's image; see
        // `crate::particles::texture`.
        if crate::particles::texture::is_emitter(world, id)
            && let Some(json) =
                crate::particles::texture::texture_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::particles::texture::TEXTURE_CHOICE.to_owned(), json));
        }
        if crate::particles::texture::is_emitter(world, id)
            && let Some(json) =
                crate::particles::material::material_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::particles::material::MATERIAL_CHOICE.to_owned(), json));
        }
        if crate::particles::texture::is_emitter(world, id)
            && let Some(json) =
                crate::particles::mesh::mesh_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::particles::mesh::MESH_CHOICE.to_owned(), json));
        }
        if crate::particles::texture::is_emitter(world, id)
            && let Some(json) =
                crate::particles::trails::trail_texture_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::particles::trails::TRAIL_TEXTURE_CHOICE.to_owned(), json));
        }
        if crate::particles::texture::is_emitter(world, id)
            && let Some(json) =
                crate::particles::trails::trail_material_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::particles::trails::TRAIL_MATERIAL_CHOICE.to_owned(), json));
        }

        // And a Trail's texture and material, kept as an emitter's are; see `crate::trail`.
        if crate::trail::is_trail(world, id)
            && let Some(json) = crate::trail::texture_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::trail::TEXTURE_CHOICE.to_owned(), json));
        }
        if crate::trail::is_trail(world, id)
            && let Some(json) = crate::trail::material_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::trail::MATERIAL_CHOICE.to_owned(), json));
        }

        // And a Line's, kept as a Trail's are; see `crate::line`.
        if crate::line::is_line(world, id)
            && let Some(json) = crate::line::texture_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::line::TEXTURE_CHOICE.to_owned(), json));
        }
        if crate::line::is_line(world, id)
            && let Some(json) = crate::line::material_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::line::MATERIAL_CHOICE.to_owned(), json));
        }

        // And a Tilemap's tile set, kept as a sprite's image is; see `crate::tilemap`.
        if crate::tilemap::is_tilemap(world, id)
            && let Some(json) = crate::tilemap::tileset_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::tilemap::TILESET_CHOICE.to_owned(), json));
        }

        // And a Skybox's cubemap, the same way; see `crate::skybox`.
        if crate::skybox::is_skybox(world, id)
            && let Some(json) = crate::skybox::image_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::skybox::IMAGE_CHOICE.to_owned(), json));
        }

        // And a Fog Volume's density texture; see `crate::volumetric`.
        if crate::volumetric::is_fog_volume(world, id)
            && let Some(json) =
                crate::volumetric::density_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::volumetric::DENSITY_CHOICE.to_owned(), json));
        }

        // And a camera's clouds' textures; see `crate::clouds`.
        if crate::clouds::is_clouds(world, id) {
            for path in [
                crate::clouds::SHAPE_CHOICE,
                crate::clouds::DETAIL_CHOICE,
                crate::clouds::WEATHER_CHOICE,
            ] {
                if let Some(json) =
                    crate::clouds::texture_choice(world, &self.asset_registry, entity, path)
                {
                    values.push((path.to_owned(), json));
                }
            }
        }

        // And a Particle Force Field's Vector Field; see `crate::particles::field`.
        if crate::particles::field::is_force_field(world, id)
            && let Some(json) =
                crate::particles::field::vector_field_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::particles::field::VECTOR_FIELD_CHOICE.to_owned(), json));
        }

        // And a UI element's, which it keeps as it keeps a sprite's; see `crate::ui::image`.
        #[cfg(feature = "ui")]
        if crate::ui::image::is_image_node(world, id)
            && let Some(json) = crate::ui::image::image_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::ui::image::IMAGE_CHOICE.to_owned(), json));
        }

        // And a UI element's material, which it keeps as it keeps an image; see
        // `crate::ui::material`.
        #[cfg(feature = "ui")]
        if crate::ui::material::is_material_node(world, id)
            && let Some(json) =
                crate::ui::material::material_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::ui::material::MATERIAL_CHOICE.to_owned(), json));
        }

        // And a sprite's material, kept beside it as an element's is; see
        // `crate::sprite::material`.
        if crate::sprite::material::is_sprite_shading(world, id)
            && let Some(json) =
                crate::sprite::material::material_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::sprite::material::MATERIAL_CHOICE.to_owned(), json));
        }

        // And a document's stylesheets, which it keeps as it keeps an image; see
        // `crate::ui::style`.
        #[cfg(feature = "ui")]
        if crate::ui::style::is_style_sheets(world, id)
            && let Some(json) = crate::ui::style::sheets_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::ui::style::SHEETS_CHOICE.to_owned(), json));
        }

        // And a Terrain's layers, which name images; see `crate::terrain`.
        if crate::terrain::is_terrain(world, id)
            && let Some(json) = crate::terrain::layers_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::terrain::LAYERS_CHOICE.to_owned(), json));
        }

        // And a localized text's words as they were written, not as the language in use fills
        // them, and a text's tags, which it shows as spans; see `crate::ui::localized` and
        // `crate::ui::rich_text`.
        #[cfg(feature = "ui")]
        if world.components().component_id::<bevy_ui::widget::Text>() == Some(id)
            && let Some(written) = crate::ui::localized::written(world, entity)
                .map(str::to_owned)
                .or_else(|| crate::ui::rich_text::written(world, entity))
            && let Some(said) = values.iter_mut().find(|(path, _)| path == "0")
        {
            said.1 = serde_json::to_string(&written).unwrap_or_default();
        }

        Ok(values)
    }

    /// Sets the enum at `path` in one entity's component to a value written as JSON; see
    /// [`crate::choice::write`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::ChoiceNotFound`] for a path that names no enum, [`AbyssError::InvalidChoice`]
    /// for a value that is not one of it, and the entity errors
    /// [`read_choices`](Self::read_choices) has.
    pub fn write_choice(
        &mut self,
        entity: u64,
        component: u32,
        path: &str,
        json: &str,
    ) -> AbyssResult<()> {
        let entity = entity_of(entity)?;
        let world = self.try_bevy_world_mut()?;
        let id = ComponentId::new(component as usize);
        if world.components().get_info(id).is_none() {
            return Err(AbyssError::ComponentNotRegistered(component));
        }

        // A sprite's image, which the world keeps, finding the file it names; see `crate::sprite`.
        if path == crate::sprite::IMAGE_CHOICE && crate::sprite::is_sprite(world, id) {
            let chosen = self.with_registry(|world, registry| {
                crate::sprite::choose_image(world, registry, entity, json)
            });
            return chosen;
        }

        // And a particle emitter's mesh.
        if path == crate::particles::mesh::MESH_CHOICE
            && crate::particles::texture::is_emitter(world, id)
        {
            let chosen = self.with_registry(|world, registry| {
                crate::particles::mesh::choose_mesh(world, registry, entity, id, json)
            });
            return chosen;
        }

        // And a particle emitter's material.
        if path == crate::particles::material::MATERIAL_CHOICE
            && crate::particles::texture::is_emitter(world, id)
        {
            let chosen = self.with_registry(|world, registry| {
                crate::particles::material::choose_material(world, registry, entity, id, json)
            });
            return chosen;
        }

        // And a particle emitter's trails' texture, and their material.
        if path == crate::particles::trails::TRAIL_TEXTURE_CHOICE
            && crate::particles::texture::is_emitter(world, id)
        {
            let chosen = self.with_registry(|world, registry| {
                crate::particles::trails::choose_trail_texture(world, registry, entity, id, json)
            });
            return chosen;
        }
        if path == crate::particles::trails::TRAIL_MATERIAL_CHOICE
            && crate::particles::texture::is_emitter(world, id)
        {
            let chosen = self.with_registry(|world, registry| {
                crate::particles::trails::choose_trail_material(world, registry, entity, id, json)
            });
            return chosen;
        }

        // And a particle emitter's texture.
        if path == crate::particles::texture::TEXTURE_CHOICE
            && crate::particles::texture::is_emitter(world, id)
        {
            let chosen = self.with_registry(|world, registry| {
                crate::particles::texture::choose_texture(world, registry, entity, id, json)
            });
            return chosen;
        }

        // And a Trail's texture, and its material.
        if path == crate::trail::TEXTURE_CHOICE && crate::trail::is_trail(world, id) {
            let chosen = self.with_registry(|world, registry| {
                crate::trail::choose_texture(world, registry, entity, id, json)
            });
            return chosen;
        }
        if path == crate::trail::MATERIAL_CHOICE && crate::trail::is_trail(world, id) {
            let chosen = self.with_registry(|world, registry| {
                crate::trail::choose_material(world, registry, entity, id, json)
            });
            return chosen;
        }

        // And a Line's texture, and its material.
        if path == crate::line::TEXTURE_CHOICE && crate::line::is_line(world, id) {
            let chosen = self.with_registry(|world, registry| {
                crate::line::choose_texture(world, registry, entity, id, json)
            });
            return chosen;
        }
        if path == crate::line::MATERIAL_CHOICE && crate::line::is_line(world, id) {
            let chosen = self.with_registry(|world, registry| {
                crate::line::choose_material(world, registry, entity, id, json)
            });
            return chosen;
        }

        // And a Tilemap's tile set.
        if path == crate::tilemap::TILESET_CHOICE && crate::tilemap::is_tilemap(world, id) {
            let chosen = self.with_registry(|world, registry| {
                crate::tilemap::choose_tileset(world, registry, entity, json)
            });
            return chosen;
        }

        // And a Skybox's cubemap.
        if path == crate::skybox::IMAGE_CHOICE && crate::skybox::is_skybox(world, id) {
            let chosen = self.with_registry(|world, registry| {
                crate::skybox::choose_image(world, registry, entity, json)
            });
            return chosen;
        }

        // And a Fog Volume's density texture.
        if path == crate::volumetric::DENSITY_CHOICE && crate::volumetric::is_fog_volume(world, id)
        {
            let chosen = self.with_registry(|world, registry| {
                crate::volumetric::choose_density(world, registry, entity, json)
            });
            return chosen;
        }

        // And a camera's clouds' textures.
        if matches!(
            path,
            crate::clouds::SHAPE_CHOICE
                | crate::clouds::DETAIL_CHOICE
                | crate::clouds::WEATHER_CHOICE
        ) && crate::clouds::is_clouds(world, id)
        {
            let chosen = self.with_registry(|world, registry| {
                crate::clouds::choose_texture(world, registry, entity, path, json)
            });
            return chosen;
        }

        // And a Particle Force Field's Vector Field.
        if path == crate::particles::field::VECTOR_FIELD_CHOICE
            && crate::particles::field::is_force_field(world, id)
        {
            let chosen = self.with_registry(|world, registry| {
                crate::particles::field::choose_vector_field(world, registry, entity, json)
            });
            return chosen;
        }

        // And a UI element's.
        #[cfg(feature = "ui")]
        if path == crate::ui::image::IMAGE_CHOICE && crate::ui::image::is_image_node(world, id) {
            let chosen = self.with_registry(|world, registry| {
                crate::ui::image::choose_image(world, registry, entity, json)
            });
            return chosen;
        }

        // And a UI element's material.
        #[cfg(feature = "ui")]
        if path == crate::ui::material::MATERIAL_CHOICE
            && crate::ui::material::is_material_node(world, id)
        {
            let chosen = self.with_registry(|world, registry| {
                crate::ui::material::choose_material(world, registry, entity, json)
            });
            return chosen;
        }

        // And a sprite's material.
        if path == crate::sprite::material::MATERIAL_CHOICE
            && crate::sprite::material::is_sprite_shading(world, id)
        {
            let chosen = self.with_registry(|world, registry| {
                crate::sprite::material::choose_material(world, registry, entity, json)
            });
            return chosen;
        }

        // And a document's stylesheets.
        #[cfg(feature = "ui")]
        if path == crate::ui::style::SHEETS_CHOICE && crate::ui::style::is_style_sheets(world, id) {
            let chosen = self.with_registry(|world, registry| {
                crate::ui::style::choose_sheets(world, registry, entity, json)
            });
            return chosen;
        }

        // And a Terrain's layers.
        if path == crate::terrain::LAYERS_CHOICE && crate::terrain::is_terrain(world, id) {
            let chosen = self.with_registry(|world, registry| {
                crate::terrain::choose_layers(world, registry, entity, json)
            });
            return chosen;
        }

        crate::choice::write(world, entity, id, path, json)
    }

    /// Whether a name finds the given Rust type, as [`component_by_name`](Self::component_by_name)
    /// would look it up.
    pub(super) fn finds_type(&self, name: &str, type_id: core::any::TypeId) -> bool {
        match self.find_component(name) {
            Some(Named::Id(id)) => {
                self.bevy_world()
                    .components()
                    .get_info(ComponentId::new(id as usize))
                    .and_then(|info| info.type_id())
                    == Some(type_id)
            }
            // The registry answered a short name because one type has it, or the engine prefers
            // one of the two that do.
            Some(Named::Unregistered(_)) => {
                crate::reflect::type_named(self.bevy_world(), name) == Some(type_id)
            }
            None => false,
        }
    }

    /// Removes components from an entity and keeps them under `token`, so
    /// [`restore_components`](Self::restore_components) can restore them as they were.
    ///
    /// Undoing Remove Component needs this, since a component is not only numbers (a `Mesh3d` is an
    /// asset handle), so restoring what the Inspector showed would restore a default. Each value is
    /// kept as [`keep`](Self::keep) keeps it; a component it cannot keep is removed and not kept,
    /// and only computed components are like that, which Bevy recomputes.
    ///
    /// Components the entity lacks are skipped. Keeping under a used token replaces what was kept
    /// there, since a redo removes the same components again.
    ///
    /// # Errors
    ///
    /// [`AbyssError::EntityNotFound`] for a removed entity.
    pub fn take_components(
        &mut self,
        entity: u64,
        components: &[u32],
        token: u64,
    ) -> AbyssResult<u32> {
        let entity = entity_of(entity)?;
        let (taken, kept) = self.keep(entity, components)?;

        let world = self.try_bevy_world_mut()?;
        let mut target = world.entity_mut(entity);
        for &id in &taken {
            target.remove_by_id(id);
        }

        self.kept.insert(token, kept);

        if !taken.is_empty() {
            // The entity moved to another table; see `add_component`.
            self.invalidate();
        }

        Ok(taken.len() as u32)
    }

    /// Sets components of an entity back to what [`add_component`](Self::add_component) starts
    /// them as, and keeps what each held under `token`, so [`undo_reset`](Self::undo_reset) can
    /// put it back: what the Inspector's Reset does.
    ///
    /// Each value is kept as [`take_components`](Self::take_components) keeps one, and replaced
    /// where it is rather than taken off and put on again: the entity stays in its table, nothing
    /// that requires the component is ever without it, and Bevy sees a change, not an addition. A
    /// value is replaced by an insert, which runs its hooks and observers as any insert does; a
    /// list is emptied.
    ///
    /// Components the entity lacks are skipped. Keeping under a used token replaces what was kept
    /// there, since a redo resets the same components again.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentHasNoDefault`] for a component nothing says how to start, before
    /// anything is reset; [`AbyssError::NotAComponent`] for a resource's id,
    /// [`AbyssError::ComponentNotRegistered`] for an id that names nothing, and
    /// [`AbyssError::EntityNotFound`] for a removed entity.
    pub fn reset_components(
        &mut self,
        entity: u64,
        components: &[u32],
        token: u64,
    ) -> AbyssResult<u32> {
        let entity = entity_of(entity)?;

        for &component in components {
            // A resource is a component on a hidden entity; see `validate_table_component`.
            if self.resources.contains(&component) {
                return Err(AbyssError::NotAComponent(component));
            }

            let world = self.try_bevy_world()?;
            let id = ComponentId::new(component as usize);
            if world.components().get_info(id).is_none() {
                return Err(AbyssError::ComponentNotRegistered(component));
            }

            if !self.has_start(world, id) {
                return Err(AbyssError::ComponentHasNoDefault(component));
            }
        }

        let (reset, kept) = self.keep(entity, components)?;
        // Kept before anything is replaced, so an undo puts back whatever was.
        self.kept.insert(token, kept);

        for &id in &reset {
            self.start_over(entity, id)?;
        }

        if !reset.is_empty() {
            self.follow_replaced_materials();
            // What a component requires and the entity has lost since comes back with it, which
            // moves it to another table; see `add_component`.
            self.invalidate();
        }

        Ok(reset.len() as u32)
    }

    /// What an entity carries of `components`, in the order given, and the value of each, kept
    /// whole for [`put_back`](Self::put_back).
    ///
    /// A value with a Rust type is kept through reflection: cloned if the type supports it
    /// (`PartialReflect::reflect_clone`), otherwise as the dynamic value every reflected type can
    /// produce (`to_dynamic`), which inserting rebuilds it from (bevy_reflect 0.20.1,
    /// `src/reflect.rs:320`). A list is kept as its items, and a plain-data value as its bytes,
    /// each with the texts it holds. A component with none of these is carried and not kept.
    fn keep(
        &self,
        entity: Entity,
        components: &[u32],
    ) -> AbyssResult<(Vec<ComponentId>, Vec<Kept>)> {
        let plain: Vec<bool> =
            components.iter().map(|&component| self.is_made_from_bytes(component)).collect();

        let world = self.try_bevy_world()?;
        let found =
            world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
        let registry = world.get_resource::<bevy_ecs::reflect::AppTypeRegistry>().cloned();

        let mut kept = Vec::new();
        let mut carried = Vec::new();

        for (&component, &plain) in components.iter().zip(&plain) {
            let id = ComponentId::new(component as usize);
            if !found.contains_id(id) {
                continue;
            }

            carried.push(id);

            let info = world
                .components()
                .get_info(id)
                .ok_or(AbyssError::ComponentNotRegistered(component))?;
            let reflected = info.type_id().and_then(|type_id| {
                let registry = registry.as_ref()?.read();
                let reflect =
                    registry.get(type_id)?.data::<bevy_ecs::reflect::ReflectComponent>()?.clone();
                let value = reflect.reflect(found)?;
                let owned = match value.reflect_clone() {
                    Ok(cloned) => cloned.into_partial_reflect(),
                    Err(_) => value.to_dynamic().ok()?,
                };
                Some(Kept::Reflected(type_id, owned))
            });

            if let Some(value) = reflected {
                kept.push(value);
            } else if crate::list::is_list(world, id) {
                let items = crate::list::header(world, entity, id)?.items().to_vec();
                let texts = crate::text::pin_in_items(world, id, &items);
                kept.push(Kept::List(id, items, texts));
            } else if plain {
                let value = found.get_by_id(id).map_err(|_| AbyssError::ComponentNotPresent {
                    entity: entity.to_bits(),
                    component,
                })?;
                // SAFETY: `value` points at a live value of `id`, whose layout is `info.layout()`,
                // and plain data is valid to read as bytes.
                let bytes =
                    unsafe { core::slice::from_raw_parts(value.as_ptr(), info.layout().size()) }
                        .to_vec();
                let texts = crate::text::pin_in(world, id, &bytes);
                kept.push(Kept::Bytes(id, bytes, texts));
            }
        }

        Ok((carried, kept))
    }

    /// Puts what a component starts as over the value an entity carries; see
    /// [`reset_components`](Self::reset_components), which has checked that something says what.
    fn start_over(&mut self, entity: Entity, id: ComponentId) -> AbyssResult<()> {
        let component = id.index() as u32;
        if self.is_list(component) {
            return crate::list::header_mut(self.try_bevy_world_mut()?, entity, id)?.set(&[]);
        }

        let rust = self.try_bevy_world()?.components().get_info(id).and_then(|info| info.type_id());
        if rust.is_some() {
            match crate::reflect::reset_to_default(self.try_bevy_world_mut()?, entity, id) {
                // Started from bytes, as `add_component` starts the engine's own plain
                // components that register no default.
                Err(AbyssError::ComponentHasNoDefault(_))
                    if self.is_engine_component(component) => {}
                other => return other.map(|_| ()),
            }
        }

        self.put_started(entity, id, true).map(|_| ())
    }

    /// Puts back on an entity what [`take_components`](Self::take_components) kept under `token`,
    /// as it was, and keeps it for next time: an undo can be redone and undone again.
    ///
    /// In the reverse of the order they were taken, so that what one component required is back
    /// with its own value before that component is, and Bevy does not put a default there first. A
    /// component the entity already carries again is left as it is. `Ok(0)` for a token nothing is
    /// kept under.
    ///
    /// # Errors
    ///
    /// [`AbyssError::EntityNotFound`] for an entity that is gone.
    pub fn restore_components(&mut self, entity: u64, token: u64) -> AbyssResult<u32> {
        self.restore_kept(entity, token, false)
    }

    /// Puts what [`reset_components`](Self::reset_components) kept under `token` back over the
    /// entity's components, each as it was, and keeps it for next time: an undo of Reset can be
    /// redone and undone again. Replaced as the reset replaced them; one the entity has lost since
    /// is put on again. `Ok(0)` for a token nothing is kept under.
    ///
    /// # Errors
    ///
    /// [`AbyssError::EntityNotFound`] for an entity that is gone.
    pub fn undo_reset(&mut self, entity: u64, token: u64) -> AbyssResult<u32> {
        self.restore_kept(entity, token, true)
    }

    /// What is kept under `token` put back on an entity, or with `over`, over what it carries; see
    /// [`restore_components`](Self::restore_components) and [`undo_reset`](Self::undo_reset).
    fn restore_kept(&mut self, entity: u64, token: u64, over: bool) -> AbyssResult<u32> {
        let entity = entity_of(entity)?;
        let Some(kept) = self.kept.remove(&token) else {
            return Ok(0);
        };

        let restored = self.put_back(entity, &kept, over);
        self.kept.insert(token, kept);
        let restored = restored?;

        if restored > 0 {
            self.follow_replaced_materials();
            self.invalidate();
        }

        Ok(restored)
    }

    /// Puts kept values on an entity, last first. One whose component the entity carries is left
    /// as it is, or with `over`, written over what it holds.
    pub(super) fn put_back(
        &mut self,
        entity: Entity,
        kept: &[Kept],
        over: bool,
    ) -> AbyssResult<u32> {
        let world = self.try_bevy_world_mut()?;
        let registry = world.get_resource::<bevy_ecs::reflect::AppTypeRegistry>().cloned();
        let mut restored = 0;

        for value in kept.iter().rev() {
            match value {
                Kept::Reflected(type_id, value) => {
                    let Some(registry) = registry.as_ref() else {
                        continue;
                    };
                    let registry = registry.read();
                    let Some(reflect) = registry.get(*type_id).and_then(|registration| {
                        registration.data::<bevy_ecs::reflect::ReflectComponent>()
                    }) else {
                        continue;
                    };

                    let present = world.components().get_id(*type_id);
                    let mut target = world
                        .get_entity_mut(entity)
                        .map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;

                    if !over && present.is_some_and(|id| target.contains_id(id)) {
                        continue;
                    }

                    reflect.insert(&mut target, value.as_ref(), &registry);
                    restored += 1;
                }
                Kept::Bytes(id, bytes, _) => {
                    let layout = world
                        .components()
                        .get_info(*id)
                        .ok_or(AbyssError::ComponentNotRegistered(id.index() as u32))?
                        .layout();
                    let mut target = world
                        .get_entity_mut(entity)
                        .map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;

                    if !over && target.contains_id(*id) {
                        continue;
                    }

                    let owned = OwnedValue::holding(layout, bytes);
                    // SAFETY: the bytes are a value of this plain-data component, copied out of
                    // one; see `insert_started` for the same insertion from a start.
                    unsafe { target.insert_by_id(*id, owned.owning_ptr()) };
                    restored += 1;
                }
                Kept::List(id, items, _) => {
                    let carried = world
                        .get_entity(entity)
                        .map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?
                        .contains_id(*id);
                    if over && carried {
                        crate::list::header_mut(world, entity, *id)?.set(items)?;
                        restored += 1;
                        continue;
                    }

                    let mut header = crate::list::item_of(world, *id)
                        .ok_or(AbyssError::ComponentNotAList(id.index() as u32))?
                        .empty();
                    header.set(items)?;
                    if crate::list::insert(world, entity, *id, header)? {
                        restored += 1;
                    }
                }
            }
        }

        Ok(restored)
    }

    /// Inserts a new value of a plain-data component - what its declaration says it starts as, or
    /// zero - unless the entity already has one.
    pub(super) fn insert_started(&mut self, entity: Entity, id: ComponentId) -> AbyssResult<bool> {
        if self.is_list(id.index() as u32) {
            return crate::list::insert_empty(self.try_bevy_world_mut()?, entity, id);
        }

        self.put_started(entity, id, false)
    }

    /// What a plain-data component starts as, put on an entity that does not carry it, or with
    /// `over`, over the value of one that does; `Ok(false)` where it is not put.
    fn put_started(&mut self, entity: Entity, id: ComponentId, over: bool) -> AbyssResult<bool> {
        let layout = self
            .try_bevy_world()?
            .components()
            .get_info(id)
            .expect("validated by the caller")
            .layout();
        let value = self.started_value(id, layout);

        let mut target = self
            .try_bevy_world_mut()?
            .get_entity_mut(entity)
            .map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;

        if target.contains_id(id) != over {
            return Ok(false);
        }

        // SAFETY: `insert_by_id` requires the pointer to reference a valid, owned value of `id`'s
        // component type. The value was allocated with exactly that layout and holds zeroes or a
        // start of one value's bytes, and the caller only reaches here for a component whose
        // values are made from bytes - declared from C# as plain data, or one of the engine's own
        // plain components - for which every such pattern is a value.
        unsafe {
            target.insert_by_id(id, value.owning_ptr());
        }

        Ok(true)
    }

    /// How big one value of a component is, or `None` if the id names nothing.
    pub fn component_size(&self, component: u32) -> Option<u32> {
        crate::inspect::component_size(self.try_bevy_world().ok()?, component)
    }

    /// Finds an engine-owned component by the id Bevy gave it.
    ///
    /// The counterpart of [`engine_component`](Self::engine_component), for a caller that found an
    /// id on an entity and wants to know whether the engine can describe it.
    pub fn engine_component_by_id(&self, component_id: u32) -> Option<EngineComponent> {
        self.engine_components.iter().find(|component| component.id == component_id).copied()
    }

    /// Whether a component was registered through [`ComponentSpec`], and so is plain data.
    ///
    /// The contract that makes a whole-component write sound; see [`crate::inspect`].
    pub fn is_plain_data_component(&self, component_id: u32) -> bool {
        self.dynamic_components.contains(&component_id)
    }

    /// Copies one entity's component into `out` and returns how many bytes were written.
    pub fn read_component(&self, entity: u64, component: u32, out: &mut [u8]) -> AbyssResult<u32> {
        let entity = entity_of(entity)?;
        crate::inspect::read_component(self.try_bevy_world()?, entity, component, out)
    }

    /// Writes `bytes` into one entity's component at `offset`.
    ///
    /// Refused unless the component is plain data by contract or the write lies inside a field the
    /// engine describes. See [`crate::inspect`] for why that rule is what it is.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotWritable`] when the gate refuses, plus the usual
    /// [`AbyssError::EntityNotFound`] and [`AbyssError::ComponentNotPresent`].
    pub fn write_component(
        &mut self,
        entity: u64,
        component: u32,
        offset: u32,
        bytes: &[u8],
    ) -> AbyssResult<()> {
        let entity = entity_of(entity)?;

        let size =
            self.component_size(component).ok_or(AbyssError::ComponentNotRegistered(component))?;
        let plain_data = self.is_plain_data_component(component);
        let fields = self.component_fields(component);

        crate::inspect::check_write(
            component,
            size,
            offset,
            bytes.len() as u32,
            plain_data,
            fields,
        )?;
        crate::inspect::write_component(
            self.try_bevy_world_mut()?,
            entity,
            component,
            offset,
            bytes,
        )
    }

    /// [`crate::inspect::get_component`] for an entity by its bits, bits that pack none being no
    /// entity there: what a game's code reads another entity's component with.
    ///
    /// # Errors
    ///
    /// As [`crate::inspect::get_component`].
    pub fn get_component(&self, entity: u64, component: u32, out: &mut [u8]) -> AbyssResult<bool> {
        let entity = Entity::try_from_bits(entity);
        crate::inspect::get_component(self.try_bevy_world()?, entity, component, out)
    }

    /// Writes one whole value of a component onto an entity by its bits, as
    /// [`crate::inspect::set_component`] does: whether it was there to write. A component declared
    /// from C# is written whole; one of the engine's, field by field, where every field its table
    /// describes is a number, for which any bits are a value.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotWritable`] for one that is neither, or that Bevy keeps immutable,
    /// and as [`crate::inspect::set_component`].
    pub fn set_component(
        &mut self,
        entity: u64,
        component: u32,
        bytes: &[u8],
    ) -> AbyssResult<bool> {
        use crate::layout::FieldKind;

        let settable = if self.is_plain_data_component(component) {
            crate::inspect::Settable::Whole
        } else {
            let numbers =
                |kind| !matches!(kind, FieldKind::Bool | FieldKind::Entity | FieldKind::Text);
            let fields = self
                .engine_component_by_id(component)
                .map(|found| found.fields)
                .filter(|fields| fields.iter().all(|field| numbers(field.kind)))
                .ok_or(AbyssError::ComponentNotWritable(component))?;
            crate::inspect::Settable::Fields(fields)
        };

        let world = self.try_bevy_world_mut()?;
        let id = ComponentId::new(component as usize);
        if world.components().get_info(id).is_some_and(|info| !info.mutable()) {
            return Err(AbyssError::ComponentNotWritable(component));
        }
        let entity = Entity::try_from_bits(entity);
        crate::inspect::set_component(world, entity, component, settable, bytes)
    }
}
