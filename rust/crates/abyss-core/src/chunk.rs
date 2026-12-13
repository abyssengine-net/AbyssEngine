//! Resolving a query into contiguous memory chunks that a scripting language can write through.
//!
//! # Why chunks
//!
//! Bevy does not keep one global array per component type. It keeps a table per archetype, and a
//! component's values are contiguous only within a table. A query over `(Position, Velocity)`
//! therefore resolves to a set of contiguous regions, one per matching table, rather than to one
//! slice.
//!
//! That is what makes the shared-memory design pay off: the cost of crossing the FFI boundary is
//! proportional to the number of matching tables, not of entities. A world with 500,000 entities
//! of one shape resolves to exactly one chunk, so a C# system pays one boundary crossing per
//! frame and then runs a tight native loop over half a million elements.
//!
//! # Matching tables, not archetypes
//!
//! Resolution walks [`Tables`] directly instead of archetypes. Several archetypes can share one
//! table when they differ only in sparse-set components, and an archetype's entities are not
//! necessarily contiguous within a shared table. Matching tables avoids that: every row of a
//! table has every one of its columns, so a matching table is always one fully contiguous chunk,
//! and no table is visited twice.
//!
//! # Skipping what is disabled
//!
//! A Bevy query skips an entity carrying a disabling component (`Disabled`, or the engine's
//! `DisabledByParent`) unless it names that component itself (bevy_ecs 0.20.1,
//! `src/entity_disabling.rs:36-44`). Resolution does the same, from the same list
//! (`DefaultQueryFilters::disabling_ids`, `:221`), so a C# system and a Bevy one agree on what is
//! disabled: a table carrying one is skipped unless a term or a filter names it. The disabling
//! components here are table components, which lets a table answer for all its rows; one stored
//! as a sparse set would not be seen this way.
//!
//! [`Tables`]: bevy_ecs::storage::Tables

use core::ptr;

use bevy_ecs::component::ComponentId;
use bevy_ecs::query::{FilteredAccess, FilteredAccessSet};
use bevy_ecs::storage::TableRow;
use nonmax::NonMaxU32;

use crate::error::{AbyssError, AbyssResult};
use crate::resource::ResourceTerm;
use crate::world::AbyssWorld;

/// Builds a Bevy access set from a query's terms and filters.
///
/// Shared by [`Query::access`] and the system registry so that a registered system and the query
/// it runs can never disagree about what the system touches.
pub(crate) fn access_of(
    terms: &[QueryTerm],
    filters: &[QueryFilter],
    resources: &[ResourceTerm],
) -> FilteredAccessSet {
    let mut access = FilteredAccess::default();

    for term in terms {
        match Access::from_abi(term.access) {
            Access::Read => access.add_read(term.id()),
            Access::Write => access.add_write(term.id()),
        }
    }

    for filter in filters {
        match FilterKind::from_abi(filter.kind) {
            FilterKind::With => access.and_with(filter.id()),
            FilterKind::Without => access.and_without(filter.id()),
        }
    }

    // Resource access is added to the *set* rather than the inner `Access`, which is the API
    // Bevy now directs callers to. It lives in its own bitsets, which is what keeps a
    // `ComponentId` used as a resource by one system and as a component by another from
    // conflicting spuriously - the two share an id space but not an access space.
    let mut set = FilteredAccessSet::from(access);

    for resource in resources {
        match Access::from_abi(resource.access) {
            Access::Read => set.add_resource_read(resource.id()),
            Access::Write => set.add_resource_write(resource.id()),
        }
    }

    set
}

/// How a query term intends to touch its component.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Access {
    /// Read-only. The column pointer is still handed out as `*mut u8`; it is the caller's
    /// responsibility, enforced by the C# wrapper's type system, not to write through it.
    Read = 0,
    /// Read/write. Included in the set of columns whose change ticks
    /// [`Query::mark_changed`] bumps.
    Write = 1,
}

impl Access {
    /// Converts the ABI representation, defaulting unknown values to [`Access::Read`].
    ///
    /// Read is the safe default: mislabeling a write as a read only costs a missed change-tick
    /// notification, whereas the reverse would silently mark untouched data as dirty.
    pub const fn from_abi(value: u32) -> Self {
        match value {
            1 => Self::Write,
            _ => Self::Read,
        }
    }
}

/// Whether a filter requires a component's presence or its absence.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum FilterKind {
    /// The entity must have the component. Equivalent to Bevy's `With<T>`.
    With = 0,
    /// The entity must not have the component. Equivalent to Bevy's `Without<T>`.
    Without = 1,
}

impl FilterKind {
    /// Converts the ABI representation, defaulting unknown values to [`FilterKind::With`].
    pub const fn from_abi(value: u32) -> Self {
        match value {
            1 => Self::Without,
            _ => Self::With,
        }
    }
}

/// A presence constraint that narrows which entities a query matches, without producing a column.
///
/// Filters exist for more than convenience. Two systems that both write `Position` but over
/// provably disjoint sets of entities do not actually conflict, and Bevy's
/// [`FilteredAccess::is_compatible`] can prove that - but only if the disjointness is expressed as
/// `With`/`Without` filters. Without them, every writer of a component conflicts with every other
/// writer, and the scheduler serializes work that could have run in parallel.
///
/// [`FilteredAccess::is_compatible`]: bevy_ecs::query::FilteredAccess::is_compatible
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct QueryFilter {
    /// Bevy `ComponentId` index.
    pub component_id: u32,
    /// [`FilterKind`] as its ABI representation.
    pub kind: u32,
}

impl QueryFilter {
    /// Requires the component to be present.
    pub const fn with(component_id: u32) -> Self {
        Self { component_id, kind: FilterKind::With as u32 }
    }

    /// Requires the component to be absent.
    pub const fn without(component_id: u32) -> Self {
        Self { component_id, kind: FilterKind::Without as u32 }
    }

    pub(crate) fn id(&self) -> ComponentId {
        ComponentId::new(self.component_id as usize)
    }
}

/// One component the query touches.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct QueryTerm {
    /// Bevy `ComponentId` index.
    pub component_id: u32,
    /// [`Access`] as its ABI representation.
    pub access: u32,
}

impl QueryTerm {
    /// Creates a read term.
    pub const fn read(component_id: u32) -> Self {
        Self { component_id, access: Access::Read as u32 }
    }

    /// Creates a write term.
    pub const fn write(component_id: u32) -> Self {
        Self { component_id, access: Access::Write as u32 }
    }

    pub(crate) fn id(&self) -> ComponentId {
        ComponentId::new(self.component_id as usize)
    }
}

/// One contiguous match: all the rows of a single table, with a base pointer per queried
/// component.
///
/// This struct crosses the FFI boundary by value, so its layout is part of the ABI.
#[repr(C)]
#[derive(Debug, Clone, Copy)]
pub struct Chunk {
    /// The entity ids of this chunk's rows, `count` of them.
    ///
    /// Bevy's `Entity` is `#[repr(C, align(8))]` and documented upstream as being laid out to be
    /// "equivalent to a u64" (bevy_ecs 0.20.1, `src/entity/mod.rs:421-432`), matching
    /// `Entity::to_bits`. `entity_layout_matches_to_bits` in this module's tests pins that
    /// assumption so a Bevy upgrade that changes it fails loudly rather than silently.
    pub entities: *const u64,
    /// One base pointer per query term, in the order the terms were given. Points into a buffer
    /// owned by the [`Query`], and is valid for `term_count` entries.
    pub columns: *const *mut u8,
    /// Number of rows in this chunk.
    pub count: u32,
    /// Reserved for future use; always zero. Present so the struct is 8-byte aligned and the
    /// same size on every supported target.
    pub reserved: u32,
}

/// A prepared query over a fixed set of components.
///
/// Holds the scratch buffers used for resolution so that a steady-state frame performs no
/// allocation at all: the buffers grow once, to the high-water mark of the world's shape, and are
/// reused from then on.
#[derive(Debug)]
pub struct Query {
    terms: Vec<QueryTerm>,
    filters: Vec<QueryFilter>,
    /// Flat array of column base pointers: chunk `i` owns the `term_count` entries starting at
    /// `i * term_count`.
    columns: Vec<*mut u8>,
    chunks: Vec<Chunk>,
    /// Table id of each chunk, in chunk order.
    ///
    /// Kept because borrows are per `(table, component)`: this is the other half of the key, and
    /// it is also what the borrows have to be released against later. Bevy documents
    /// `Tables::iter` as yielding tables in `TableId` order (bevy_ecs 0.20.1,
    /// `src/storage/table/mod.rs:697`), so the enumeration index during resolution *is* the id.
    tables: Vec<u32>,
    /// World version the current contents of `chunks` were resolved against.
    stamp: u64,
    resolved: bool,
    /// Whether it is a predicted system's: on a player's machine it sees only the copies that
    /// player predicts (`crate::net::replication::Predicting`); everywhere else, all it matches.
    predicted: bool,
    /// Whether this query currently holds entries in the world's borrow ledger.
    borrowed: bool,
}

impl Query {
    /// Creates a query, validating its terms and filters against `world`.
    pub fn new(
        world: &AbyssWorld,
        terms: &[QueryTerm],
        filters: &[QueryFilter],
    ) -> AbyssResult<Self> {
        if terms.is_empty() {
            return Err(AbyssError::EmptyQuery);
        }

        for (i, term) in terms.iter().enumerate() {
            world.validate_table_component(term.component_id)?;

            if terms[..i].iter().any(|prev| prev.component_id == term.component_id) {
                return Err(AbyssError::DuplicateQueryTerm(term.component_id));
            }
        }

        for filter in filters {
            // Filters are matched at table granularity like everything else, so a filter
            // component must also be table-stored: presence of a sparse-set component varies
            // between archetypes that share a table, and could not be answered here.
            world.validate_table_component(filter.component_id)?;

            // A `Without` filter on a component the query also reads or writes can never match,
            // and a `With` on one is redundant. Both are mistakes worth naming rather than
            // silently resolving to nothing.
            if terms.iter().any(|term| term.component_id == filter.component_id) {
                return Err(AbyssError::ContradictoryFilter(filter.component_id));
            }

            if filters
                .iter()
                .any(|other| other.component_id == filter.component_id && other.kind != filter.kind)
            {
                return Err(AbyssError::ContradictoryFilter(filter.component_id));
            }
        }

        Ok(Self {
            terms: terms.to_vec(),
            filters: filters.to_vec(),
            columns: Vec::new(),
            chunks: Vec::new(),
            tables: Vec::new(),
            stamp: 0,
            resolved: false,
            borrowed: false,
            predicted: false,
        })
    }

    /// The components this query touches, in chunk column order.
    pub fn terms(&self) -> &[QueryTerm] {
        &self.terms
    }

    /// The presence constraints this query applies.
    pub fn filters(&self) -> &[QueryFilter] {
        &self.filters
    }

    /// Builds this query's access set in the form Bevy's scheduler understands.
    ///
    /// This is the single source of truth for conflict detection. Rather than inventing a notion
    /// of "these two systems clash", AbyssEngine hands the access set to
    /// [`FilteredAccess::is_compatible`], which is the same code Bevy uses to decide whether its
    /// own systems may run concurrently. The practical benefit is that C# systems and native Bevy
    /// systems are judged by one rule instead of two that drift apart, and that provably disjoint
    /// writers are correctly reported as compatible rather than needlessly serialized.
    ///
    /// [`FilteredAccess::is_compatible`]: bevy_ecs::query::FilteredAccess::is_compatible
    pub fn access(&self) -> FilteredAccessSet {
        access_of(&self.terms, &self.filters, &[])
    }

    /// The disabling components this query does not mention, which it therefore leaves out.
    ///
    /// Bevy's rule: a query that names one, as a term or as a filter, sees the entities carrying
    /// it and leaves the rest to its other terms. See the module docs.
    fn unmentioned_disabling(&self, world: &bevy_ecs::world::World) -> Vec<ComponentId> {
        let Some(filters) = world.get_resource::<bevy_ecs::entity_disabling::DefaultQueryFilters>()
        else {
            return Vec::new();
        };

        filters
            .disabling_ids()
            .filter(|id| {
                !self.terms.iter().any(|term| term.id() == *id)
                    && !self.filters.iter().any(|filter| filter.id() == *id)
            })
            .collect()
    }

    /// Marks it a predicted system's, or no longer: on a player's machine it then sees only the
    /// copies that player predicts. See `crate::net::prediction`.
    pub fn set_predicted(&mut self, predicted: bool) {
        self.predicted = predicted;
    }

    /// Whether it is a predicted system's.
    pub fn predicted(&self) -> bool {
        self.predicted
    }

    /// The mark a table must carry besides what the terms and filters say, where this is a
    /// predicted system's on a player's machine: the mark of the copies it predicts, or none within
    /// for a world that never marked one, where it sees nothing. None elsewhere.
    fn only_predicted(&self, world: &bevy_ecs::world::World) -> Option<Option<ComponentId>> {
        (self.predicted && crate::net::predicts_only(world))
            .then(|| world.component_id::<crate::net::replication::Predicting>())
    }

    /// Whether `table` satisfies every term and filter, carries none of `left_out`, and carries
    /// `only`'s mark where it names one.
    fn matches(
        &self,
        table: &bevy_ecs::storage::Table,
        left_out: &[ComponentId],
        only: Option<Option<ComponentId>>,
    ) -> bool {
        left_out.iter().all(|id| !table.has_column(*id))
            && only.is_none_or(|mark| mark.is_some_and(|mark| table.has_column(mark)))
            && self.terms.iter().all(|term| table.has_column(term.id()))
            && self.filters.iter().all(|filter| match FilterKind::from_abi(filter.kind) {
                FilterKind::With => table.has_column(filter.id()),
                FilterKind::Without => !table.has_column(filter.id()),
            })
    }

    /// Recomputes the chunk list against the world's current shape.
    ///
    /// This invalidates any chunk pointers previously obtained from this query.
    ///
    /// When borrow checking is enabled, this takes a borrow of every column the query resolved to
    /// and fails without changing anything if any of them conflicts with a borrow already
    /// outstanding. Any borrows this query itself held from a previous resolve are released first,
    /// so repeatedly resolving the same query never collides with itself.
    ///
    /// The chunks are computed *before* the borrows are taken, because the borrows are keyed by
    /// the tables resolution finds. A rejected resolve therefore leaves fresh chunks in place but
    /// marks the query unresolved, so nothing can read pointers it was not granted.
    pub fn resolve(&mut self, world: &mut AbyssWorld) -> AbyssResult<()> {
        let checking = world.borrows().is_enabled();

        if checking && self.borrowed {
            // Released against the tables it was taken against, which `resolve_chunks` is about
            // to overwrite - so this has to happen first.
            world.borrows_mut().release(&self.tables, &self.terms);
            self.borrowed = false;
        }

        self.resolve_chunks(world)?;

        if checking {
            let tables = core::mem::take(&mut self.tables);
            let result = world.borrows_mut().acquire(&tables, &self.terms);
            self.tables = tables;

            if let Err(error) = result {
                self.resolved = false;
                return Err(error);
            }

            self.borrowed = true;
        }

        Ok(())
    }

    /// Releases the borrows this query holds, if any.
    ///
    /// Borrows are intended to be scoped to a system run, which is the same granularity the
    /// scheduler works in. Code driving queries directly is responsible for calling this when it
    /// is finished with the chunks; forgetting to shows up as a conflicting-borrow error on the
    /// next resolve rather than as silent aliasing.
    pub fn release(&mut self, world: &mut AbyssWorld) {
        if self.borrowed {
            world.borrows_mut().release(&self.tables, &self.terms);
            self.borrowed = false;
        }
    }

    /// Whether this query currently holds borrows.
    pub fn holds_borrows(&self) -> bool {
        self.borrowed
    }

    fn resolve_chunks(&mut self, world: &AbyssWorld) -> AbyssResult<()> {
        self.chunks.clear();
        self.columns.clear();
        self.tables.clear();
        self.resolved = false;

        let term_count = self.terms.len();
        let left_out = self.unmentioned_disabling(world.bevy_world());
        let only = self.only_predicted(world.bevy_world());
        let tables = &world.bevy_world().storages().tables;

        // Pass 1: find matching tables and collect every column base pointer.
        //
        // Chunks are pushed with a null `columns` field here and fixed up in pass 2. That
        // sequencing is load-bearing: `self.columns` may reallocate on any push, so no pointer
        // into it can be stored until it has stopped growing.
        // Enumerated because the index is the `TableId` - `Tables::iter` is documented as
        // yielding "all of the tables stored within in `TableId` order" and is a plain slice
        // iterator over the backing `Vec` (bevy_ecs 0.20.1, `src/storage/table/mod.rs:697`).
        // That index is the other half of the borrow ledger's key.
        for (table_id, table) in tables.iter().enumerate() {
            let count = table.entity_count();
            if count == 0 {
                // An empty table has no row 0, so there is no valid base pointer to hand out,
                // and a zero-row chunk would be useless to the caller anyway.
                continue;
            }

            if !self.matches(table, &left_out, only) {
                continue;
            }

            for term in &self.terms {
                let column = table
                    .get_column(term.id())
                    .expect("has_column returned true for every term immediately above");

                // SAFETY: `Column::get_data_unchecked` requires the row to be within
                // `[0, len)` and that no mutable reference to that row's data exists
                // (bevy_ecs 0.20.1, `src/storage/table/column.rs:433`). `count > 0` was checked
                // above, so row 0 is in bounds. We hold `&World` for the whole of resolution, so
                // Bevy cannot be mutating the column concurrently.
                //
                // The resulting pointer is the base of the column because table rows are stored
                // contiguously in row order, which is the defining property of table storage.
                let base = unsafe { column.get_data_unchecked(TableRow::new(NonMaxU32::ZERO)) };

                self.columns.push(base.as_ptr().cast_mut());
            }

            self.chunks.push(Chunk {
                entities: table.entities().as_ptr().cast::<u64>(),
                columns: ptr::null(),
                count,
                reserved: 0,
            });
            self.tables.push(table_id as u32);
        }

        // Pass 2: now that `self.columns` is final, point each chunk at its slice of it.
        let base = self.columns.as_ptr();
        for (i, chunk) in self.chunks.iter_mut().enumerate() {
            // SAFETY: pass 1 pushed exactly `term_count` pointers per chunk, in chunk order, so
            // `i * term_count` is in bounds of `self.columns` for every chunk index `i`.
            chunk.columns = unsafe { base.add(i * term_count) };
        }

        self.stamp = world.version();
        self.resolved = true;
        Ok(())
    }

    /// The chunks from the most recent [`resolve`](Self::resolve).
    ///
    /// Returns [`AbyssError::StalePointers`] if the world has changed shape since, because the
    /// pointers inside would no longer be valid to dereference.
    pub fn chunks(&self, world: &AbyssWorld) -> AbyssResult<&[Chunk]> {
        self.check_fresh(world)?;
        Ok(&self.chunks)
    }

    /// The world version the current chunks were resolved against.
    pub fn stamp(&self) -> u64 {
        self.stamp
    }

    /// Marks every write term's column as changed in every resolved chunk, so that Bevy-side
    /// change detection observes writes made through the raw pointers.
    ///
    /// Writing through a column pointer bypasses Bevy's change ticks entirely. Calling this after
    /// a system has run restores the invariant that `Changed<T>` filters can rely on.
    pub fn mark_changed(&self, world: &mut AbyssWorld) -> AbyssResult<()> {
        self.check_fresh(world)?;

        let write_terms: Vec<ComponentId> = self
            .terms
            .iter()
            .filter(|term| Access::from_abi(term.access) == Access::Write)
            .map(QueryTerm::id)
            .collect();

        if write_terms.is_empty() {
            return Ok(());
        }

        // Taken through the mutable borrow first so that the immutable borrow of `storages`
        // below does not overlap with it.
        let tick = world.bevy_world_mut().change_tick();
        let left_out = self.unmentioned_disabling(world.bevy_world());
        let only = self.only_predicted(world.bevy_world());
        let tables = &world.bevy_world().storages().tables;

        for table in tables.iter() {
            let count = table.entity_count() as usize;
            if count == 0 || !self.matches(table, &left_out, only) {
                continue;
            }

            for &id in &write_terms {
                let ticks = table
                    .get_changed_ticks_slice_for(id)
                    .expect("has_column returned true for every term immediately above");

                for slot in &ticks[..count] {
                    // SAFETY: `&mut AbyssWorld` gives exclusive access to the world, so no other
                    // reference to these ticks can exist while this loop runs.
                    unsafe { *slot.get() = tick };
                }
            }
        }

        Ok(())
    }

    fn check_fresh(&self, world: &AbyssWorld) -> AbyssResult<()> {
        let current = world.version();
        if !self.resolved || self.stamp != current {
            return Err(AbyssError::StalePointers { stamped: self.stamp, current });
        }
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use bevy_ecs::entity::Entity;

    use super::*;
    use crate::component::ComponentSpec;

    #[repr(C)]
    #[derive(Debug, Clone, Copy, PartialEq)]
    struct Vec3 {
        x: f32,
        y: f32,
        z: f32,
    }

    fn world_with_moving_entities(count: u32) -> (AbyssWorld, u32, u32) {
        let mut world = AbyssWorld::new();
        let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
        let velocity = world.register_component(&ComponentSpec::new("Velocity", 12, 4)).unwrap();
        world.spawn_batch(&[position, velocity], count).unwrap();
        (world, position, velocity)
    }

    /// Pins the upstream layout guarantee that `Chunk::entities` relies on. If a Bevy upgrade
    /// changes `Entity`'s representation, this fails instead of producing silently wrong ids.
    #[test]
    fn entity_layout_matches_to_bits() {
        assert_eq!(size_of::<Entity>(), 8);
        assert_eq!(align_of::<Entity>(), 8);

        let (mut world, position, velocity) = world_with_moving_entities(4);
        let mut query =
            Query::new(&world, &[QueryTerm::read(position), QueryTerm::read(velocity)], &[])
                .unwrap();
        query.resolve(&mut world).unwrap();

        let chunk = query.chunks(&world).unwrap()[0];
        let table =
            world.bevy_world().storages().tables.iter().find(|t| t.entity_count() == 4).unwrap();

        for (i, entity) in table.entities().iter().enumerate() {
            // SAFETY: the chunk reports `count` entity slots and `i < count`.
            let bits = unsafe { *chunk.entities.add(i) };
            assert_eq!(bits, entity.to_bits());
        }
    }

    #[test]
    fn resolves_one_chunk_per_matching_table() {
        let (mut world, position, velocity) = world_with_moving_entities(128);
        let mut query =
            Query::new(&world, &[QueryTerm::write(position), QueryTerm::read(velocity)], &[])
                .unwrap();
        query.resolve(&mut world).unwrap();

        let chunks = query.chunks(&world).unwrap();
        assert_eq!(chunks.len(), 1, "one archetype should produce exactly one chunk");
        assert_eq!(chunks[0].count, 128);
        assert!(!chunks[0].columns.is_null());
    }

    #[test]
    fn columns_are_contiguous_and_writable() {
        let (mut world, position, velocity) = world_with_moving_entities(64);
        let mut query =
            Query::new(&world, &[QueryTerm::write(position), QueryTerm::read(velocity)], &[])
                .unwrap();
        query.resolve(&mut world).unwrap();
        let chunk = query.chunks(&world).unwrap()[0];

        // SAFETY: column 0 is `Position`, registered with the layout of `Vec3`, and the chunk
        // reports `count` contiguous elements.
        let positions = unsafe {
            core::slice::from_raw_parts_mut((*chunk.columns).cast::<Vec3>(), chunk.count as usize)
        };

        assert!(positions.iter().all(|p| *p == Vec3 { x: 0.0, y: 0.0, z: 0.0 }));
        for (i, p) in positions.iter_mut().enumerate() {
            p.x = i as f32;
        }

        // Read the values back through Bevy's own API, proving the write landed in Bevy's
        // storage rather than in a copy.
        let table =
            world.bevy_world().storages().tables.iter().find(|t| t.entity_count() == 64).unwrap();
        // SAFETY: `Vec3` matches the layout `Position` was registered with, and 64 is the
        // column's true length.
        let via_bevy =
            unsafe { table.get_data_slice_for::<Vec3>(ComponentId::new(position as usize)) }
                .unwrap();
        for (i, cell) in via_bevy.iter().enumerate() {
            // SAFETY: no other reference to this cell is live.
            assert_eq!(unsafe { *cell.get() }.x, i as f32);
        }
    }

    #[test]
    fn skips_tables_missing_a_term() {
        let mut world = AbyssWorld::new();
        let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
        let velocity = world.register_component(&ComponentSpec::new("Velocity", 12, 4)).unwrap();

        world.spawn_batch(&[position, velocity], 10).unwrap();
        world.spawn_batch(&[position], 7).unwrap();

        let mut both =
            Query::new(&world, &[QueryTerm::read(position), QueryTerm::read(velocity)], &[])
                .unwrap();
        both.resolve(&mut world).unwrap();
        let total: u32 = both.chunks(&world).unwrap().iter().map(|c| c.count).sum();
        assert_eq!(total, 10, "entities without Velocity must not match");

        let mut positions_only = Query::new(&world, &[QueryTerm::read(position)], &[]).unwrap();
        positions_only.resolve(&mut world).unwrap();
        let chunks = positions_only.chunks(&world).unwrap();
        assert_eq!(chunks.len(), 2, "two archetypes both carrying Position");
        assert_eq!(chunks.iter().map(|c| c.count).sum::<u32>(), 17);
    }

    #[test]
    fn structural_change_invalidates_chunks() {
        let (mut world, position, velocity) = world_with_moving_entities(8);
        let mut query =
            Query::new(&world, &[QueryTerm::read(position), QueryTerm::read(velocity)], &[])
                .unwrap();
        query.resolve(&mut world).unwrap();
        assert!(query.chunks(&world).is_ok());

        world.spawn_batch(&[position, velocity], 1).unwrap();

        let err = query.chunks(&world).unwrap_err();
        assert!(matches!(err, AbyssError::StalePointers { .. }));

        query.resolve(&mut world).unwrap();
        assert_eq!(query.chunks(&world).unwrap()[0].count, 9);
    }

    #[test]
    fn rejects_duplicate_and_empty_terms() {
        let (world, position, _) = world_with_moving_entities(1);

        assert_eq!(Query::new(&world, &[], &[]).unwrap_err(), AbyssError::EmptyQuery);
        assert_eq!(
            Query::new(&world, &[QueryTerm::read(position), QueryTerm::write(position)], &[])
                .unwrap_err(),
            AbyssError::DuplicateQueryTerm(position),
        );
    }

    #[test]
    fn rejects_unregistered_component() {
        let (world, _, _) = world_with_moving_entities(1);
        assert!(matches!(
            Query::new(&world, &[QueryTerm::read(9999)], &[]).unwrap_err(),
            AbyssError::ComponentNotRegistered(9999),
        ));
    }

    #[test]
    fn with_and_without_filters_narrow_the_match() {
        let mut world = AbyssWorld::new();
        let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
        let player = world.register_component(&ComponentSpec::new("Player", 1, 1)).unwrap();

        world.spawn_batch(&[position, player], 6).unwrap();
        world.spawn_batch(&[position], 10).unwrap();

        let mut players =
            Query::new(&world, &[QueryTerm::read(position)], &[QueryFilter::with(player)]).unwrap();
        players.resolve(&mut world).unwrap();
        let matched: u32 = players.chunks(&world).unwrap().iter().map(|c| c.count).sum();
        assert_eq!(matched, 6);

        let mut non_players =
            Query::new(&world, &[QueryTerm::read(position)], &[QueryFilter::without(player)])
                .unwrap();
        non_players.resolve(&mut world).unwrap();
        let matched: u32 = non_players.chunks(&world).unwrap().iter().map(|c| c.count).sum();
        assert_eq!(matched, 10);
    }

    /// A C# query leaves out what is switched off, as a Bevy query does - the entity switched off
    /// and what is under it - and sees it when it names the marker.
    #[test]
    fn a_query_leaves_out_what_is_switched_off() {
        use bevy_ecs::entity_disabling::Disabled;
        use bevy_ecs::hierarchy::ChildOf;

        let mut world = AbyssWorld::new();
        let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
        let entities = world.spawn_batch(&[position], 5).unwrap();

        let bevy = world.bevy_world_mut();
        bevy.entity_mut(entities[1]).insert(ChildOf(entities[0]));
        bevy.entity_mut(entities[0]).insert(Disabled);
        let disabled = bevy.register_component::<Disabled>().index() as u32;

        let count = |world: &mut AbyssWorld, filters: &[QueryFilter]| -> u32 {
            let mut query = Query::new(world, &[QueryTerm::read(position)], filters).unwrap();
            query.resolve(world).unwrap();
            query.chunks(world).unwrap().iter().map(|chunk| chunk.count).sum()
        };

        assert_eq!(count(&mut world, &[]), 3, "the switched-off parent and its child are left out");
        assert_eq!(
            count(&mut world, &[QueryFilter::with(disabled)]),
            1,
            "naming the marker finds it"
        );
    }

    #[test]
    fn rejects_filters_that_contradict_the_query() {
        let (world, position, velocity) = world_with_moving_entities(1);

        // Filtering on a component the query already selects is always either redundant or
        // unsatisfiable, so both directions are refused.
        assert!(matches!(
            Query::new(&world, &[QueryTerm::read(position)], &[QueryFilter::without(position)]),
            Err(AbyssError::ContradictoryFilter(_)),
        ));
        assert!(matches!(
            Query::new(&world, &[QueryTerm::read(position)], &[QueryFilter::with(position)]),
            Err(AbyssError::ContradictoryFilter(_)),
        ));

        // As is requiring a component to be both present and absent.
        assert!(matches!(
            Query::new(
                &world,
                &[QueryTerm::read(position)],
                &[QueryFilter::with(velocity), QueryFilter::without(velocity)],
            ),
            Err(AbyssError::ContradictoryFilter(_)),
        ));
    }

    #[test]
    fn access_set_reflects_terms_and_filters() {
        let (world, position, velocity) = world_with_moving_entities(1);

        let writer =
            Query::new(&world, &[QueryTerm::write(position), QueryTerm::read(velocity)], &[])
                .unwrap();
        let reader = Query::new(&world, &[QueryTerm::read(position)], &[]).unwrap();

        assert!(!writer.access().is_compatible(&reader.access()));

        let other_reader = Query::new(&world, &[QueryTerm::read(velocity)], &[]).unwrap();
        assert!(reader.access().is_compatible(&other_reader.access()));
    }

    #[test]
    fn borrow_checking_catches_two_live_writers() {
        let (mut world, position, _) = world_with_moving_entities(8);
        world.borrows_mut().set_enabled(true);

        let mut first = Query::new(&world, &[QueryTerm::write(position)], &[]).unwrap();
        let mut second = Query::new(&world, &[QueryTerm::write(position)], &[]).unwrap();

        first.resolve(&mut world).unwrap();

        // This is the bug the ledger exists for: single-threaded, silently wrong today, a data
        // race the moment systems run in parallel.
        assert!(matches!(
            second.resolve(&mut world).unwrap_err(),
            AbyssError::ConflictingBorrow { requested_write: true, .. },
        ));

        // Releasing the first hands the column over cleanly.
        first.release(&mut world);
        assert!(second.resolve(&mut world).is_ok());
    }

    #[test]
    fn borrow_checking_permits_concurrent_readers() {
        let (mut world, position, _) = world_with_moving_entities(8);
        world.borrows_mut().set_enabled(true);

        let mut first = Query::new(&world, &[QueryTerm::read(position)], &[]).unwrap();
        let mut second = Query::new(&world, &[QueryTerm::read(position)], &[]).unwrap();

        first.resolve(&mut world).unwrap();
        assert!(second.resolve(&mut world).is_ok());
    }

    #[test]
    fn resolving_the_same_query_twice_does_not_self_conflict() {
        let (mut world, position, _) = world_with_moving_entities(8);
        world.borrows_mut().set_enabled(true);

        let mut query = Query::new(&world, &[QueryTerm::write(position)], &[]).unwrap();

        query.resolve(&mut world).unwrap();
        query.resolve(&mut world).unwrap();
        query.resolve(&mut world).unwrap();

        query.release(&mut world);
        assert!(world.borrows().is_clear());
    }

    #[test]
    fn a_rejected_resolve_leaves_no_borrows_behind() {
        let (mut world, position, velocity) = world_with_moving_entities(8);
        world.borrows_mut().set_enabled(true);

        let mut holder = Query::new(&world, &[QueryTerm::write(position)], &[]).unwrap();
        holder.resolve(&mut world).unwrap();

        // Velocity is acquired first and Position collides, so the partial acquisition must roll
        // back or Velocity would stay locked by a call that failed.
        let mut colliding =
            Query::new(&world, &[QueryTerm::write(velocity), QueryTerm::read(position)], &[])
                .unwrap();
        assert!(colliding.resolve(&mut world).is_err());
        assert!(!colliding.holds_borrows());

        let mut velocity_only = Query::new(&world, &[QueryTerm::write(velocity)], &[]).unwrap();
        assert!(velocity_only.resolve(&mut world).is_ok());
    }

    /// Borrows are keyed by the tables resolution finds, so the chunks are computed before the
    /// borrows are taken. That leaves fresh pointers sitting in a
    /// query whose borrow was refused, and handing those out would be exactly the aliasing the
    /// ledger exists to prevent.
    #[test]
    fn a_rejected_resolve_hands_out_no_chunks() {
        let (mut world, position, _velocity) = world_with_moving_entities(8);
        world.borrows_mut().set_enabled(true);

        let mut holder = Query::new(&world, &[QueryTerm::write(position)], &[]).unwrap();
        holder.resolve(&mut world).unwrap();

        let mut refused = Query::new(&world, &[QueryTerm::write(position)], &[]).unwrap();
        assert!(refused.resolve(&mut world).is_err());

        assert!(
            refused.chunks(&world).is_err(),
            "a query whose borrow was refused must not hand out the chunks it computed",
        );
    }

    /// The whole point of keying borrows by column. Two writers of one component over tables
    /// nothing can be in at once are compatible by the static analysis, so the ledger must not
    /// be the thing that stops them.
    #[test]
    fn writers_of_one_component_in_different_tables_coexist() {
        let mut world = AbyssWorld::new();
        let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
        let player = world.register_component(&ComponentSpec::new("Player", 4, 4)).unwrap();
        let enemy = world.register_component(&ComponentSpec::new("Enemy", 4, 4)).unwrap();

        world.spawn_batch(&[position, player], 8).unwrap();
        world.spawn_batch(&[position, enemy], 8).unwrap();
        world.borrows_mut().set_enabled(true);

        let mut players =
            Query::new(&world, &[QueryTerm::write(position)], &[QueryFilter::with(player)])
                .unwrap();
        let mut enemies =
            Query::new(&world, &[QueryTerm::write(position)], &[QueryFilter::with(enemy)]).unwrap();

        players.resolve(&mut world).unwrap();
        assert!(
            enemies.resolve(&mut world).is_ok(),
            "different tables means different memory, so these cannot alias",
        );

        // A query over both tables overlaps each of them, so it is still refused.
        let mut everything = Query::new(&world, &[QueryTerm::write(position)], &[]).unwrap();
        assert!(everything.resolve(&mut world).is_err());
    }

    #[test]
    fn borrow_checking_is_off_by_default() {
        let (mut world, position, _) = world_with_moving_entities(8);

        let mut first = Query::new(&world, &[QueryTerm::write(position)], &[]).unwrap();
        let mut second = Query::new(&world, &[QueryTerm::write(position)], &[]).unwrap();

        first.resolve(&mut world).unwrap();
        assert!(second.resolve(&mut world).is_ok(), "release builds must not pay for the ledger");
    }
}
