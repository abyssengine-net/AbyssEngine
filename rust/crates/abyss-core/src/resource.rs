//! Resources: singleton data a system can read or write, with no entity attached.
//!
//! # How Bevy stores them, and why it matters here
//!
//! In Bevy a resource is a component on a hidden entity: registering a resource is
//! `register_component`, and `insert_resource_by_id` spawns an entity to hold the value
//! (bevy_ecs 0.20.1, `src/world/mod.rs:327-328` and `:3080`). Resources and components therefore
//! share one `ComponentId` space.
//!
//! That has three consequences the engine handles rather than inherits:
//!
//! 1. An id registered as a resource must not be usable as a query term, and vice versa. Nothing
//!    in Bevy stops it, and the failure would be a query silently matching a resource's hidden
//!    entity. [`crate::world::AbyssWorld`] records which ids are resources and rejects the
//!    crossover.
//! 2. Resources inflate the entity count, since each really is an entity. The reported count
//!    subtracts them, so a game developer sees the number they meant.
//! 3. Resource access still needs its own place in the access set. Bevy keeps resource reads and
//!    writes in bitsets separate from component ones, so two systems sharing a `ComponentId`, one
//!    using it as a component and one as a resource, do not conflict spuriously.
//!
//! # Pointer validity
//!
//! A resource's value stays at one address until that resource is removed. Each one sits alone on
//! its own entity, which no query can reach (point 1), so nothing else ever joins its table, and
//! inserting over the value writes it in place. Spawning, despawning and inserting or removing
//! other resources leave it where it is. Removing it and inserting it again may put it elsewhere,
//! so resource pointers are still fetched per system run rather than cached, and the world's
//! version counter covers them.

use crate::chunk::Access;

/// A resource a system reads or writes.
///
/// Layout matches [`crate::chunk::QueryTerm`] but the type is distinct, because mixing the two up
/// would silently declare component access where resource access was meant.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct ResourceTerm {
    /// Bevy `ComponentId` index of the resource.
    pub resource_id: u32,
    /// [`Access`] as its ABI representation.
    pub access: u32,
}

impl ResourceTerm {
    /// Creates a read term.
    pub const fn read(resource_id: u32) -> Self {
        Self { resource_id, access: Access::Read as u32 }
    }

    /// Creates a write term.
    pub const fn write(resource_id: u32) -> Self {
        Self { resource_id, access: Access::Write as u32 }
    }

    pub(crate) fn id(&self) -> bevy_ecs::component::ComponentId {
        bevy_ecs::component::ComponentId::new(self.resource_id as usize)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::component::ComponentSpec;
    use crate::error::AbyssError;
    use crate::system::{SystemRegistry, SystemSpec};
    use crate::world::AbyssWorld;
    use crate::{QueryTerm, chunk::Query};

    #[repr(C)]
    #[derive(Debug, Clone, Copy, PartialEq)]
    struct Gravity {
        strength: f32,
    }

    fn world_with_gravity() -> (AbyssWorld, u32) {
        let mut world = AbyssWorld::new();
        let gravity = world.register_resource(&ComponentSpec::new("Gravity", 4, 4)).unwrap();
        world.insert_resource(gravity).unwrap();
        (world, gravity)
    }

    #[test]
    fn a_resource_round_trips_through_its_pointer() {
        let (world, gravity) = world_with_gravity();

        let ptr = world.resource_ptr(gravity).unwrap().cast::<Gravity>();
        // SAFETY: the resource was inserted with the layout of `Gravity` and holds one value.
        unsafe {
            assert_eq!(*ptr, Gravity { strength: 0.0 }, "resources start zeroed");
            (*ptr).strength = 9.81;
        }

        // Fetched again, so this reads Bevy's storage rather than a copy.
        let reread = world.resource_ptr(gravity).unwrap().cast::<Gravity>();
        // SAFETY: as above.
        assert_eq!(unsafe { *reread }, Gravity { strength: 9.81 });
    }

    #[test]
    fn a_resource_stays_in_place_until_it_is_removed() {
        let (mut world, gravity) = world_with_gravity();
        let before = world.resource_ptr(gravity).unwrap();

        let marker = world.register_component(&ComponentSpec::new("Marker", 4, 4)).unwrap();
        let spawned = world.spawn_batch(&[marker], 1000).unwrap();
        for entity in spawned.into_iter().step_by(2) {
            assert!(world.despawn(entity));
        }
        let health = world.register_resource(&ComponentSpec::new("Health", 4, 4)).unwrap();
        world.insert_resource(health).unwrap();
        assert!(world.remove_resource(health).unwrap());
        world.insert_resource(gravity).unwrap();

        assert_eq!(world.resource_ptr(gravity).unwrap(), before);
    }

    #[test]
    fn resources_do_not_count_as_entities() {
        let (mut world, _) = world_with_gravity();
        assert_eq!(world.entity_count(), 0, "a resource is not a game entity");

        let marker = world.register_component(&ComponentSpec::new("Marker", 4, 4)).unwrap();
        world.spawn_batch(&[marker], 7).unwrap();

        let health = world.register_resource(&ComponentSpec::new("Health", 4, 4)).unwrap();
        world.insert_resource(health).unwrap();

        assert_eq!(world.entity_count(), 7, "inserting a resource must not inflate the count");
    }

    /// Bevy keeps the entity a resource was held on when the value is removed, for the next
    /// insertion to reuse; that entity was counted as one of the game's.
    #[test]
    fn a_removed_resource_does_not_count_as_an_entity_either() {
        let (mut world, gravity) = world_with_gravity();

        assert!(world.remove_resource(gravity).unwrap());
        assert_eq!(world.entity_count(), 0, "removed");

        world.insert_resource(gravity).unwrap();
        assert_eq!(world.entity_count(), 0, "and inserted again on the entity it had");
    }

    /// Resources and components share an id space in Bevy, so nothing upstream would stop a query
    /// selecting a resource - it would match the hidden entity holding it.
    #[test]
    fn a_resource_cannot_be_queried_as_a_component() {
        let (world, gravity) = world_with_gravity();

        assert!(matches!(
            Query::new(&world, &[QueryTerm::read(gravity)], &[]),
            Err(AbyssError::NotAComponent(_)),
        ));
    }

    #[test]
    fn a_component_cannot_be_used_as_a_resource() {
        let mut world = AbyssWorld::new();
        let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();

        assert!(matches!(
            world.insert_resource(position),
            Err(AbyssError::ResourceNotRegistered(_)),
        ));
    }

    #[test]
    fn reading_an_uninserted_resource_is_an_error_not_a_null() {
        let mut world = AbyssWorld::new();
        let gravity = world.register_resource(&ComponentSpec::new("Gravity", 4, 4)).unwrap();

        assert!(!world.has_resource(gravity));
        assert!(matches!(world.resource_ptr(gravity), Err(AbyssError::ResourceNotInserted(_)),));
    }

    #[test]
    fn removing_a_resource_works_and_is_idempotent() {
        let (mut world, gravity) = world_with_gravity();

        assert!(world.has_resource(gravity));
        assert!(world.remove_resource(gravity).unwrap());
        assert!(!world.has_resource(gravity));
        assert!(!world.remove_resource(gravity).unwrap());
    }

    /// Forgotten, a resource leaves nothing in the world: neither its value nor the entity it was
    /// held on, which a removed one keeps for its next value.
    #[test]
    fn a_forgotten_resource_leaves_no_entity_behind() {
        let (mut world, gravity) = world_with_gravity();
        let all = |world: &AbyssWorld| world.bevy_world().iter_entities().count();
        let held = all(&world);

        assert!(world.remove_resource(gravity).unwrap());
        assert_eq!(all(&world), held, "a removed one keeps its entity");

        world.insert_resource(gravity).unwrap();
        let before = world.version();
        assert!(world.forget_resource(gravity).unwrap());
        assert_eq!(all(&world), held - 1, "a forgotten one does not");
        assert!(!world.has_resource(gravity));
        assert_ne!(world.version(), before, "an entity went, so the shape changed");
        assert!(!world.forget_resource(gravity).unwrap(), "and nothing is left to forget");

        // Given a value again all the same, it is held on an entity of its own.
        world.insert_resource(gravity).unwrap();
        assert!(world.has_resource(gravity));
        assert_eq!(all(&world), held);
    }

    #[test]
    fn inserting_a_resource_invalidates_outstanding_pointers() {
        let (mut world, _gravity) = world_with_gravity();
        let before = world.version();

        let other = world.register_resource(&ComponentSpec::new("Other", 4, 4)).unwrap();
        world.insert_resource(other).unwrap();

        assert_ne!(world.version(), before, "insertion spawns an entity, so the shape changed");
    }

    // ------------------------------------------------------------------------------------------
    // Borrow tracking
    // ------------------------------------------------------------------------------------------

    #[test]
    fn fetching_a_resource_pointer_takes_a_borrow() {
        let (mut world, gravity) = world_with_gravity();
        world.borrows_mut().set_enabled(true);

        let terms = [ResourceTerm::write(gravity)];
        let mut out = [core::ptr::null_mut(); 1];
        world.resource_pointers(&terms, &mut out).unwrap();

        assert_eq!(
            world.resource_pointers(&terms, &mut out).unwrap_err(),
            AbyssError::ConflictingResourceBorrow { resource: gravity, requested_write: true },
            "a second exclusive fetch must be refused while the first is outstanding",
        );

        world.release_resources(&terms);
        assert!(world.resource_pointers(&terms, &mut out).is_ok());
    }

    #[test]
    fn shared_resource_fetches_coexist() {
        let (mut world, gravity) = world_with_gravity();
        world.borrows_mut().set_enabled(true);

        let read = [ResourceTerm::read(gravity)];
        let mut out = [core::ptr::null_mut(); 1];

        world.resource_pointers(&read, &mut out).unwrap();
        assert!(world.resource_pointers(&read, &mut out).is_ok(), "two readers may coexist");
        assert!(world.resource_pointers(&[ResourceTerm::write(gravity)], &mut out).is_err());
    }

    /// Pointers are resolved before borrows are taken, so a system whose resource is missing
    /// cannot leave the ledger holding a borrow nobody will ever release - which would take out
    /// every other system touching that resource for the rest of the session.
    #[test]
    fn a_missing_resource_leaves_no_borrow_behind() {
        let mut world = AbyssWorld::new();
        let gravity = world.register_resource(&ComponentSpec::new("Gravity", 4, 4)).unwrap();
        world.borrows_mut().set_enabled(true);

        let terms = [ResourceTerm::write(gravity)];
        let mut out = [core::ptr::null_mut(); 1];

        assert_eq!(
            world.resource_pointers(&terms, &mut out).unwrap_err(),
            AbyssError::ResourceNotInserted(gravity),
        );

        assert!(world.borrows().is_clear(), "a failed fetch must take nothing");
        assert!(out[0].is_null(), "a failed fetch must not write the output");
    }

    /// Either every pointer is written or none is, so a caller that ignores the error code reads
    /// stale values rather than a half-filled buffer of pointers into nothing.
    #[test]
    fn a_partly_missing_fetch_writes_nothing() {
        let (mut world, gravity) = world_with_gravity();
        let missing = world.register_resource(&ComponentSpec::new("Missing", 4, 4)).unwrap();

        let terms = [ResourceTerm::write(gravity), ResourceTerm::read(missing)];
        let mut out = [core::ptr::null_mut(); 2];

        assert!(world.resource_pointers(&terms, &mut out).is_err());
        assert!(
            out.iter().all(|slot| slot.is_null()),
            "the first term resolved, but nothing lands"
        );
    }

    #[test]
    fn releasing_resources_is_harmless_when_nothing_was_borrowed() {
        let (mut world, gravity) = world_with_gravity();
        world.borrows_mut().set_enabled(true);

        world.release_resources(&[ResourceTerm::write(gravity)]);
        assert!(world.borrows().is_clear());
    }

    // ------------------------------------------------------------------------------------------
    // Conflict analysis
    // ------------------------------------------------------------------------------------------

    #[test]
    fn two_resource_writers_conflict() {
        let (world, gravity) = world_with_gravity();
        let mut registry = SystemRegistry::new();

        registry
            .register(
                &world,
                &SystemSpec::new("A", vec![], vec![])
                    .with_resources(vec![ResourceTerm::write(gravity)]),
            )
            .unwrap();
        registry
            .register(
                &world,
                &SystemSpec::new("B", vec![], vec![])
                    .with_resources(vec![ResourceTerm::write(gravity)]),
            )
            .unwrap();

        assert_eq!(registry.conflicts().len(), 1);
    }

    #[test]
    fn resource_readers_do_not_conflict() {
        let (world, gravity) = world_with_gravity();
        let mut registry = SystemRegistry::new();

        for name in ["A", "B", "C"] {
            registry
                .register(
                    &world,
                    &SystemSpec::new(name, vec![], vec![])
                        .with_resources(vec![ResourceTerm::read(gravity)]),
                )
                .unwrap();
        }

        assert!(registry.conflicts().is_empty());
    }

    /// Resource access lives in its own bitsets, so an id used as a resource by one system must
    /// not collide with an unrelated component in another.
    #[test]
    fn resource_and_component_access_are_separate_spaces() {
        let (mut world, gravity) = world_with_gravity();
        let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
        world.spawn_batch(&[position], 4).unwrap();

        let mut registry = SystemRegistry::new();
        let writer = registry
            .register(
                &world,
                &SystemSpec::new("WritesResource", vec![], vec![])
                    .with_resources(vec![ResourceTerm::write(gravity)]),
            )
            .unwrap();
        let mover = registry
            .register(
                &world,
                &SystemSpec::new("WritesComponent", vec![QueryTerm::write(position)], vec![]),
            )
            .unwrap();

        assert!(registry.are_compatible(writer, mover).unwrap());
    }

    #[test]
    fn registration_rejects_unregistered_resources() {
        let (world, _) = world_with_gravity();
        let mut registry = SystemRegistry::new();

        assert!(matches!(
            registry.register(
                &world,
                &SystemSpec::new("Bad", vec![], vec![])
                    .with_resources(vec![ResourceTerm::read(9999)]),
            ),
            Err(AbyssError::ResourceNotRegistered(9999)),
        ));
    }
}
