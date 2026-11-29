//! Registering components, and finding them by name.

use super::*;

impl AbyssWorld {
    /// Registers a component type declared by a scripting language, returning its component id.
    pub fn register_component(&mut self, spec: &ComponentSpec) -> AbyssResult<u32> {
        self.register_component_described(spec, &[])
    }

    /// Registers a declared component that can also say where its fields are.
    ///
    /// Without a table a C# component is only a size and an alignment, stored and written whole
    /// with nothing to show; with one it is inspected as `Transform` is. The offsets are the
    /// managed compiler's, measured from a real value; see [`crate::layout::DeclaredField`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidFieldTable`] if the table does not fit the component it describes, and
    /// whatever [`ComponentSpec::layout`] rejects.
    pub fn register_component_described(
        &mut self,
        spec: &ComponentSpec,
        fields: &[crate::layout::DeclaredField],
    ) -> AbyssResult<u32> {
        // Validated before anything is registered, so a bad table leaves the world untouched
        // rather than half-way through a registration nobody can undo.
        crate::layout::validate_fields(fields, spec.size)?;
        let table = self.intern_fields(fields)?;

        let descriptor = spec.descriptor()?;
        let id =
            self.bevy_world_mut().register_component_with_descriptor(descriptor).index() as u32;
        self.hold_texts(id, &table, false);

        // Recorded so an inspector can know this component is plain data by contract; Bevy keeps
        // no such flag, and "has no destructor" is not the same question. See `crate::inspect`.
        self.dynamic_components.insert(id);

        // And by name, which is the only handle a file has on a component. Bevy gives every
        // registration a new id, the same name or not (bevy_ecs 0.20.1,
        // `src/component/register.rs:285`), so a name registered again - a game's scripts built
        // again - names the newest: the component as it is declared now.
        self.dynamic_names.insert(spec.name.clone(), id);

        // And for a clip's curves, which name a field by its component's name and its own; see
        // `crate::animation::CurveTargets`. Only where animation is installed: a resource is an
        // entity, which a world without it would count.
        if let Some(mut targets) =
            self.bevy_world_mut().get_resource_mut::<crate::animation::CurveTargets>()
        {
            targets.insert(
                spec.name.clone(),
                (bevy_ecs::component::ComponentId::new(id as usize), table.clone().into()),
            );
        }

        if !table.is_empty() {
            // Each registration is an id of its own, with a table of its own.
            self.dynamic_fields.insert(id, table);
        }

        Ok(id)
    }

    /// Says which fields of the declared component `component` are turns, each by the name its four
    /// numbers are under - `Aim` for `Aim.X` to `Aim.W` - so a clip keys and plays each as one
    /// ([`crate::animation::rotation`]); none, for a component with no turn. What a game's scripts
    /// say of each `Quaternion` field as they register its component, which the field table alone
    /// cannot tell from four numbers.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotRegistered`] for a component nothing declared by name, and
    /// [`AbyssError::InvalidFieldTable`] for a turn whose four numbers its table does not hold as
    /// 32-bit floats.
    pub fn set_component_turns(&mut self, component: u32, turns: &[String]) -> AbyssResult<()> {
        let Some(name) = self
            .dynamic_names
            .iter()
            .find(|(_, id)| **id == component)
            .map(|(name, _)| name.clone())
        else {
            return Err(AbyssError::ComponentNotRegistered(component));
        };
        let table = self.dynamic_fields.get(&component);
        for turn in turns {
            for axis in ["X", "Y", "Z", "W"] {
                let wanted = format!("{turn}.{axis}");
                let held = table.is_some_and(|table| {
                    table.iter().any(|described| {
                        described.name.to_bytes() == wanted.as_bytes()
                            && described.kind == crate::layout::FieldKind::F32
                            && described.count == 1
                    })
                });
                if !held {
                    return Err(AbyssError::InvalidFieldTable(format!(
                        "{name} says {turn} is a turn, and its field table holds no 32-bit {wanted}"
                    )));
                }
            }
        }
        if let Ok(world) = self.try_bevy_world_mut()
            && let Some(mut targets) = world.get_resource_mut::<crate::animation::CurveTargets>()
        {
            targets.set_turns(&name, turns.into());
        }
        Ok(())
    }

    /// Finds a component by the name it is registered under, whoever declared it.
    ///
    /// **The lookup a file needs:** inside the process everything holds ids, but a saved scene says
    /// `Transform` and `Spin`, and the saving world's ids mean nothing here.
    ///
    /// Engine components first, so a game's own `Transform` does not take over the renderer's name;
    /// then C#-declared ones; then **every component Bevy's type registry knows**, Bevy's and any
    /// plugin's, by short name or full type path (see [`crate::reflect`]), found because it derives
    /// `Reflect`.
    ///
    /// Mutable because a registry type never stored here has no id yet, and is given one when
    /// found, so a query can be built over it before anything carries it.
    pub fn component_by_name(&mut self, name: &str) -> Option<u32> {
        match self.find_component(name)? {
            Named::Id(id) => Some(id),
            Named::Unregistered(reflect) => {
                let world = self.try_bevy_world_mut().ok()?;
                Some(reflect.register_component(world).index() as u32)
            }
        }
    }

    /// Every component of a Rust type that says it was called `name` before, in the order of their
    /// type paths: `#[reflect(@FormerlySerializedAs("Orbit"))]` on the type. See
    /// [`crate::hint::formerly_named`].
    ///
    /// **What a scene asks once nothing answers to a name it holds**: a file written before a
    /// component was renamed names it as it was. A component declared from C# says its old name on
    /// that side, which asks both. Mutable for the reason [`Self::component_by_name`] is: a type
    /// found this way that the world has not stored yet is given an id.
    pub fn components_formerly_named(&mut self, name: &str) -> Vec<u32> {
        let Ok(world) = self.try_bevy_world() else {
            return Vec::new();
        };
        let found = crate::hint::formerly_named(world, name);

        let Ok(world) = self.try_bevy_world_mut() else {
            return Vec::new();
        };
        found
            .into_iter()
            .map(|registered| match registered {
                crate::reflect::Registered::Id(id) => id.index() as u32,
                crate::reflect::Registered::Unregistered(reflect) => {
                    reflect.register_component(world).index() as u32
                }
            })
            .collect()
    }

    /// Finds a component by name, with its size and alignment; the lookup behind a binding.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotFound`] when nothing answers to the name.
    pub fn component_lookup(&mut self, name: &str) -> AbyssResult<(u32, u32, u32)> {
        let id = self
            .component_by_name(name)
            .ok_or_else(|| AbyssError::ComponentNotFound(name.to_string()))?;

        let layout = self
            .try_bevy_world()?
            .components()
            .get_info(ComponentId::new(id as usize))
            .ok_or(AbyssError::ComponentNotRegistered(id))?
            .layout();

        Ok((id, layout.size() as u32, layout.align() as u32))
    }

    /// What a name finds, without registering anything.
    pub(super) fn find_component(&self, name: &str) -> Option<Named> {
        if let Ok(found) = self.engine_component(name) {
            return Some(Named::Id(found.id));
        }

        if let Some(&id) = self.dynamic_names.get(name) {
            return Some(Named::Id(id));
        }

        match crate::reflect::component_named(self.try_bevy_world().ok()?, name)? {
            crate::reflect::Registered::Id(id) => Some(Named::Id(id.index() as u32)),
            crate::reflect::Registered::Unregistered(reflect) => Some(Named::Unregistered(reflect)),
        }
    }

    /// Where a component's fields are, whoever declared it.
    ///
    /// Engine components carry a table from the Rust compiler, declared ones from the managed
    /// compiler, and anything else with a Rust type (Bevy's, a plugin's) one recovered through
    /// Bevy's type registry the first time it is asked. Everything downstream (the write gate, the
    /// inspector, the boundary) asks this and does not care which.
    pub fn component_fields(&self, component: u32) -> Option<&[crate::layout::FieldDescriptor]> {
        if let Some(found) = self.engine_component_by_id(component) {
            return Some(found.fields);
        }

        if let Some(found) = self.dynamic_fields.get(&component) {
            return Some(found);
        }

        let world = self.try_bevy_world().ok()?;
        crate::reflect::registered_fields(world, ComponentId::new(component as usize))
    }

    /// Checks that `component_id` is registered, table-stored, and not a resource.
    pub fn validate_table_component(&self, component_id: u32) -> AbyssResult<()> {
        // Resources are components on hidden entities in Bevy, so the id spaces overlap and
        // nothing upstream would stop a query from selecting a resource - it would match the
        // entity holding it. Rejecting the crossover here is the only place it can be caught.
        if self.resources.contains(&component_id) {
            return Err(AbyssError::NotAComponent(component_id));
        }

        let info = self
            .bevy_world()
            .components()
            .get_info(ComponentId::new(component_id as usize))
            .ok_or(AbyssError::ComponentNotRegistered(component_id))?;

        if info.storage_type() != StorageType::Table {
            return Err(AbyssError::ComponentNotTableStored(component_id));
        }

        Ok(())
    }
}
