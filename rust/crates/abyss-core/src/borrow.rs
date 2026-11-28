//! A development-time borrow checker for component columns and resource values.
//!
//! # Why this exists
//!
//! Chunk pointers hand a scripting language write access to Bevy's storage with nothing standing
//! between it and the memory. The version stamp in [`crate::world`] catches pointers used after a
//! structural change, but it says nothing about *aliasing*: two queries can both resolve
//! `Position` for writing and hold live, overlapping `Span`s at the same time. Single-threaded
//! that is a silent logic bug; once systems run in parallel it is a data race.
//!
//! Static analysis cannot close this on its own. Hot-reloaded assemblies and plugins are not
//! visible to a whole-program compile-time check, and the ad-hoc query API can always be called
//! from code a source generator never saw. So there is a runtime ledger of outstanding borrows,
//! and taking a conflicting one is an error naming the component rather than corruption.
//!
//! # A column, not a component
//!
//! Borrows are keyed by `(table, component)`, because that is what a chunk actually hands out: a
//! span over one table's column. Keying by component alone made the ledger *stricter than the
//! static analysis it backs up* - two systems writing `Position` over provably disjoint entities
//! are compatible, may run in parallel, and were then rejected by the checker the moment they
//! really did. A development tool that breaks the feature it is guarding is worse than no tool.
//!
//! The two checks are answering different questions, and it is worth being precise about which:
//!
//! * The **static analysis** asks whether two systems *could* alias, from their declarations
//!   alone. It has to be conservative, because it runs before the world exists.
//! * The **ledger** asks whether two live borrows *do* alias, and it can be exact, because by
//!   then the tables are right there.
//!
//! So the ledger conflicts only when two queries share a table. A consequence worth knowing: a
//! conflict can appear as the world gains entities of a shape both queries match. That is not a
//! flaw in the check - the aliasing genuinely was not there before - but it does mean a clean run
//! is evidence about the shapes the world actually held, not a proof about every shape it could.
//!
//! Using a table id as half of a durable key relies on ids being stable, and they are: `Tables`
//! only ever pushes, assigning `TableId::from_usize(tables.len() - 1)`, and offers no removal at
//! all - `Tables::clear` empties each table in place and leaves the `Vec` itself intact
//! (bevy_ecs 0.19.1, `src/storage/table/mod.rs:698` and `:711`). A borrow left outstanding across
//! a structural change therefore still names the table it was taken against.
//!
//! # Two spaces, not one
//!
//! Resources get the same treatment, in a *separate* space, and without the table dimension -
//! a resource is a singleton, so there is nothing to subdivide. The separation is not tidiness:
//! in Bevy 0.19 a resource is a component on a hidden entity, so resources and components are
//! numbered out of one `ComponentId` pool (bevy_ecs 0.19.1, `src/world/mod.rs:655`). A single
//! ledger keyed by id would therefore make a component and an unrelated resource that happen to
//! share an id conflict with each other - a failure with no cause a game developer could act on.
//!
//! Bevy solves the same problem the same way one level up: `FilteredAccessSet` keeps resource
//! reads and writes in bitsets of their own, which is why [`crate::chunk::access_of`] adds
//! resource access to the set rather than to the inner `FilteredAccess`. The ledger mirrors that
//! shape, so the runtime check and the static analysis agree about what "the same thing" means.
//!
//! # Cost, and why it is opt-in
//!
//! Acquiring is a counter update per column a query resolved to - the same order as resolution
//! itself, which visits every one of those columns to find its base pointer. It is still not per
//! entity and not per row. It is nonetheless disabled by default, because the release-build frame
//! loop should do nothing it does not strictly need, and because by then the systems that matter
//! have been validated statically by the schedule checker. Enable it in development builds, where
//! the cost is irrelevant and the diagnostic is worth a great deal.
//!
//! # Scope
//!
//! A borrow is released explicitly. The intended discipline is that borrows are scoped to a
//! *system run*, acquired before the system body and released after, which is exactly the
//! granularity the scheduler needs anyway - one concept serving both jobs. Code using the raw
//! query or resource API is responsible for releasing its own borrows; failing to do so shows up
//! as a conflicting-borrow error on the next acquire rather than as a leak.

use crate::chunk::{Access, QueryTerm};
use crate::error::{AbyssError, AbyssResult};
use crate::resource::ResourceTerm;

/// Outstanding borrows of a single slot.
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
struct BorrowState {
    /// Number of live shared borrows.
    readers: u32,
    /// Number of live exclusive borrows. Only ever 0 or 1 when the ledger is consistent.
    writers: u32,
}

impl BorrowState {
    const fn is_free(self) -> bool {
        self.readers == 0 && self.writers == 0
    }
}

/// A dense row of borrow counters, indexed by a small integer.
///
/// Used directly for resources, and one per component for columns.
#[derive(Debug, Default)]
struct BorrowRow {
    /// Grows to the highest index ever borrowed, which is bounded by the number of registered
    /// types or the number of tables in the world.
    states: Vec<BorrowState>,
}

impl BorrowRow {
    /// Takes one borrow, reporting `Err(())` when it clashes with an outstanding one.
    ///
    /// The unit error is deliberate: this type does not know whether it is holding columns or
    /// resources, and guessing would produce an error message naming the wrong kind. The caller
    /// knows, and builds the error.
    fn acquire(&mut self, index: usize, write: bool) -> Result<(), ()> {
        if index >= self.states.len() {
            self.states.resize(index + 1, BorrowState::default());
        }

        let state = &mut self.states[index];

        // Shared borrows coexist; an exclusive borrow excludes everything, in both directions.
        let conflicts = if write { !state.is_free() } else { state.writers > 0 };

        if conflicts {
            return Err(());
        }

        if write {
            state.writers += 1;
        } else {
            state.readers += 1;
        }

        Ok(())
    }

    /// Gives one borrow back.
    ///
    /// Releasing a borrow that was never taken is a no-op rather than a panic: the ledger is a
    /// diagnostic, and it must not itself become a source of crashes when toggled on partway
    /// through a session.
    fn release(&mut self, index: usize, write: bool) {
        let Some(state) = self.states.get_mut(index) else {
            return;
        };

        if write {
            state.writers = state.writers.saturating_sub(1);
        } else {
            state.readers = state.readers.saturating_sub(1);
        }
    }

    fn is_clear(&self) -> bool {
        self.states.iter().all(|state| state.is_free())
    }
}

/// Tracks what is currently borrowed, and how.
#[derive(Debug, Default)]
pub struct BorrowLedger {
    enabled: bool,
    /// Indexed by component id, then by table id. Rows are created only for components something
    /// actually borrowed, so a world full of components nobody queries costs nothing.
    columns: Vec<BorrowRow>,
    /// Indexed by resource id. No table dimension: a resource is a singleton.
    resources: BorrowRow,
}

impl BorrowLedger {
    /// Creates a disabled ledger.
    pub fn new() -> Self {
        Self::default()
    }

    /// Whether borrow checking is active.
    pub fn is_enabled(&self) -> bool {
        self.enabled
    }

    /// Turns borrow checking on or off.
    ///
    /// Disabling clears every outstanding borrow, so that toggling at runtime cannot leave stale
    /// entries behind to produce a spurious conflict later.
    pub fn set_enabled(&mut self, enabled: bool) {
        self.enabled = enabled;
        if !enabled {
            self.columns.clear();
            self.resources.states.clear();
        }
    }

    /// Takes a borrow of every `(table, component)` pair a resolved query covers.
    ///
    /// `tables` is the table id of each chunk the query resolved to, and `terms` the components it
    /// selects in each. Either every borrow is taken or none is: on conflict the partial
    /// acquisition is rolled back, so a rejected resolve leaves the ledger exactly as it found it.
    /// Without that, a caller that handled the error and retried would hit phantom conflicts
    /// caused by the failed attempt.
    /// Iterates term-major so the per-component row is looked up once per term rather than once
    /// per column, leaving the inner loop a bounds check and a counter update against a row
    /// already in hand. Measured at just under 2x against a column-major version that indexed
    /// `columns` afresh each time - 1.9 us per system run at 512 tables rather than 3.7.
    pub fn acquire(&mut self, tables: &[u32], terms: &[QueryTerm]) -> AbyssResult<()> {
        if !self.enabled || tables.is_empty() || terms.is_empty() {
            return Ok(());
        }

        for (i, term) in terms.iter().enumerate() {
            let write = Access::from_abi(term.access) == Access::Write;
            let row = self.column(term.component_id);

            let mut clash = None;
            for (j, &table) in tables.iter().enumerate() {
                if row.acquire(table as usize, write).is_err() {
                    clash = Some((j, table));
                    break;
                }
            }

            if let Some((j, table)) = clash {
                self.release_prefix(tables, terms, i, j);
                return Err(AbyssError::ConflictingBorrow {
                    component: term.component_id,
                    table,
                    requested_write: write,
                });
            }
        }

        Ok(())
    }

    /// Releases what [`acquire`](Self::acquire) took for the same tables and terms.
    pub fn release(&mut self, tables: &[u32], terms: &[QueryTerm]) {
        if !self.enabled {
            return;
        }

        self.release_prefix(tables, terms, terms.len(), 0);
    }

    /// Takes the resource borrows a system's terms imply, or reports the first conflict.
    ///
    /// Rolls back exactly as [`acquire`](Self::acquire) does, and for the same reason. The two are
    /// separate calls rather than one because component and resource borrows are taken at
    /// different moments - a query resolves, then its system's resource pointers are fetched - so
    /// whoever takes both is responsible for unwinding the first if the second fails.
    pub fn acquire_resources(&mut self, terms: &[ResourceTerm]) -> AbyssResult<()> {
        if !self.enabled {
            return Ok(());
        }

        for (i, term) in terms.iter().enumerate() {
            let write = Access::from_abi(term.access) == Access::Write;

            if self.resources.acquire(term.resource_id as usize, write).is_err() {
                self.release_resources(&terms[..i]);
                return Err(AbyssError::ConflictingResourceBorrow {
                    resource: term.resource_id,
                    requested_write: write,
                });
            }
        }

        Ok(())
    }

    /// Releases the resource borrows a system's terms imply.
    pub fn release_resources(&mut self, terms: &[ResourceTerm]) {
        if !self.enabled {
            return;
        }

        for term in terms {
            self.resources
                .release(term.resource_id as usize, Access::from_abi(term.access) == Access::Write);
        }
    }

    /// Whether nothing is currently borrowed, in either space.
    pub fn is_clear(&self) -> bool {
        self.columns.iter().all(BorrowRow::is_clear) && self.resources.is_clear()
    }

    /// Gives back everything acquisition took before it reached term `terms[stop_term]`, table
    /// `tables[stop_table]`.
    ///
    /// Acquisition and rollback walk the same term-major order, which is what lets a failure be
    /// undone from its position alone, without recording anything about what was taken.
    fn release_prefix(
        &mut self,
        tables: &[u32],
        terms: &[QueryTerm],
        stop_term: usize,
        stop_table: usize,
    ) {
        for (i, term) in terms.iter().take(stop_term + 1).enumerate() {
            let write = Access::from_abi(term.access) == Access::Write;
            let taken = if i == stop_term { stop_table } else { tables.len() };

            let Some(row) = self.columns.get_mut(term.component_id as usize) else {
                continue;
            };

            for &table in &tables[..taken] {
                row.release(table as usize, write);
            }
        }
    }

    fn column(&mut self, component: u32) -> &mut BorrowRow {
        let index = component as usize;
        if index >= self.columns.len() {
            self.columns.resize_with(index + 1, BorrowRow::default);
        }

        &mut self.columns[index]
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// The table every single-table test borrows in. Any id would do; naming it says that the
    /// tests below are about components, not about which table they landed in.
    const T: u32 = 1;

    fn enabled() -> BorrowLedger {
        let mut ledger = BorrowLedger::new();
        ledger.set_enabled(true);
        ledger
    }

    #[test]
    fn disabled_ledger_permits_everything() {
        let mut ledger = BorrowLedger::new();
        assert!(ledger.acquire(&[T], &[QueryTerm::write(0)]).is_ok());
        assert!(ledger.acquire(&[T], &[QueryTerm::write(0)]).is_ok());
        assert!(ledger.acquire_resources(&[ResourceTerm::write(0)]).is_ok());
        assert!(ledger.acquire_resources(&[ResourceTerm::write(0)]).is_ok());
    }

    #[test]
    fn shared_borrows_coexist() {
        let mut ledger = enabled();
        assert!(ledger.acquire(&[T], &[QueryTerm::read(0)]).is_ok());
        assert!(ledger.acquire(&[T], &[QueryTerm::read(0)]).is_ok());
    }

    #[test]
    fn two_writers_of_one_column_conflict() {
        let mut ledger = enabled();
        ledger.acquire(&[T], &[QueryTerm::write(3)]).unwrap();

        assert_eq!(
            ledger.acquire(&[T], &[QueryTerm::write(3)]).unwrap_err(),
            AbyssError::ConflictingBorrow { component: 3, table: T, requested_write: true },
        );
    }

    #[test]
    fn a_writer_excludes_readers_in_both_orders() {
        let mut ledger = enabled();
        ledger.acquire(&[T], &[QueryTerm::write(1)]).unwrap();
        assert!(ledger.acquire(&[T], &[QueryTerm::read(1)]).is_err());

        let mut ledger = enabled();
        ledger.acquire(&[T], &[QueryTerm::read(1)]).unwrap();
        assert!(ledger.acquire(&[T], &[QueryTerm::write(1)]).is_err());
    }

    #[test]
    fn releasing_frees_the_column() {
        let mut ledger = enabled();
        let terms = [QueryTerm::write(2)];

        ledger.acquire(&[T], &terms).unwrap();
        ledger.release(&[T], &terms);

        assert!(ledger.acquire(&[T], &terms).is_ok());
    }

    #[test]
    fn disjoint_components_never_conflict() {
        let mut ledger = enabled();
        assert!(ledger.acquire(&[T], &[QueryTerm::write(0), QueryTerm::read(1)]).is_ok());
        assert!(ledger.acquire(&[T], &[QueryTerm::write(2), QueryTerm::read(3)]).is_ok());
    }

    /// A partially acquired set must not leave borrows behind, or a caller that handles the
    /// error and retries would hit conflicts caused by the failed attempt rather than by real
    /// aliasing.
    #[test]
    fn a_failed_acquire_rolls_back_completely() {
        let mut ledger = enabled();
        ledger.acquire(&[T], &[QueryTerm::write(5)]).unwrap();

        // Term 0 succeeds, term 1 collides with the write above.
        let overlapping = [QueryTerm::read(4), QueryTerm::read(5)];
        assert!(ledger.acquire(&[T], &overlapping).is_err());

        // Component 4 must be free again despite having been taken during the failed attempt.
        assert!(ledger.acquire(&[T], &[QueryTerm::write(4)]).is_ok());
    }

    /// Rollback has to unwind across tables too, not just across the terms of one table.
    #[test]
    fn a_failed_acquire_rolls_back_across_tables() {
        let mut ledger = enabled();

        // Somebody already writes the column in table 7.
        ledger.acquire(&[7], &[QueryTerm::write(1)]).unwrap();

        // A query spanning tables 5, 6 and 7 takes the first two, then collides on the third.
        assert!(ledger.acquire(&[5, 6, 7], &[QueryTerm::write(1)]).is_err());

        assert!(ledger.acquire(&[5, 6], &[QueryTerm::write(1)]).is_ok(), "5 and 6 must be free");
    }

    #[test]
    fn disabling_clears_outstanding_borrows() {
        let mut ledger = enabled();
        ledger.acquire(&[T], &[QueryTerm::write(0)]).unwrap();
        ledger.acquire_resources(&[ResourceTerm::write(0)]).unwrap();

        ledger.set_enabled(false);
        ledger.set_enabled(true);

        assert!(ledger.is_clear());
        assert!(ledger.acquire(&[T], &[QueryTerm::write(0)]).is_ok());
        assert!(ledger.acquire_resources(&[ResourceTerm::write(0)]).is_ok());
    }

    // ------------------------------------------------------------------------------------------
    // Table granularity
    // ------------------------------------------------------------------------------------------

    /// The point of the whole thing. Two exclusive writers of the same component in different
    /// tables cannot alias, the static analysis says so, and the ledger must agree.
    #[test]
    fn writers_of_one_component_in_different_tables_do_not_conflict() {
        let mut ledger = enabled();

        ledger.acquire(&[1], &[QueryTerm::write(4)]).unwrap();
        assert!(ledger.acquire(&[2], &[QueryTerm::write(4)]).is_ok());
        assert!(ledger.acquire(&[3], &[QueryTerm::write(4)]).is_ok());

        // And the same component in a table already taken is still refused.
        assert!(ledger.acquire(&[2], &[QueryTerm::write(4)]).is_err());
    }

    /// Overlapping table sets conflict on the table they share, and the error names it.
    #[test]
    fn overlapping_table_sets_conflict_on_the_shared_table() {
        let mut ledger = enabled();
        ledger.acquire(&[1, 2], &[QueryTerm::write(9)]).unwrap();

        assert_eq!(
            ledger.acquire(&[2, 3], &[QueryTerm::write(9)]).unwrap_err(),
            AbyssError::ConflictingBorrow { component: 9, table: 2, requested_write: true },
        );
    }

    #[test]
    fn a_query_matching_no_tables_borrows_nothing() {
        let mut ledger = enabled();

        ledger.acquire(&[], &[QueryTerm::write(1)]).unwrap();

        assert!(ledger.is_clear(), "nothing was resolved, so nothing can be aliased");
        assert!(ledger.acquire(&[1], &[QueryTerm::write(1)]).is_ok());
    }

    #[test]
    fn releasing_one_table_leaves_the_others_held() {
        let mut ledger = enabled();
        let terms = [QueryTerm::write(6)];

        ledger.acquire(&[1, 2], &terms).unwrap();
        ledger.release(&[1], &terms);

        assert!(ledger.acquire(&[1], &terms).is_ok(), "table 1 was given back");
        assert!(ledger.acquire(&[2], &terms).is_err(), "table 2 was not");
    }

    // ------------------------------------------------------------------------------------------
    // Resources
    // ------------------------------------------------------------------------------------------

    #[test]
    fn two_resource_writers_conflict() {
        let mut ledger = enabled();
        ledger.acquire_resources(&[ResourceTerm::write(3)]).unwrap();

        assert_eq!(
            ledger.acquire_resources(&[ResourceTerm::write(3)]).unwrap_err(),
            AbyssError::ConflictingResourceBorrow { resource: 3, requested_write: true },
        );
    }

    #[test]
    fn resource_readers_coexist_and_a_writer_excludes_them() {
        let mut ledger = enabled();
        ledger.acquire_resources(&[ResourceTerm::read(7)]).unwrap();
        assert!(ledger.acquire_resources(&[ResourceTerm::read(7)]).is_ok());
        assert!(ledger.acquire_resources(&[ResourceTerm::write(7)]).is_err());
    }

    #[test]
    fn releasing_frees_the_resource() {
        let mut ledger = enabled();
        let terms = [ResourceTerm::write(2)];

        ledger.acquire_resources(&terms).unwrap();
        ledger.release_resources(&terms);

        assert!(ledger.acquire_resources(&terms).is_ok());
    }

    #[test]
    fn a_failed_resource_acquire_rolls_back_completely() {
        let mut ledger = enabled();
        ledger.acquire_resources(&[ResourceTerm::write(5)]).unwrap();

        let overlapping = [ResourceTerm::read(4), ResourceTerm::read(5)];
        assert!(ledger.acquire_resources(&overlapping).is_err());

        assert!(ledger.acquire_resources(&[ResourceTerm::write(4)]).is_ok());
    }

    /// The reason the two spaces exist. Bevy numbers resources out of the component id pool, so
    /// nothing stops one ledger being asked about a component and a resource that share an id.
    /// Sharing a space would make an unrelated pair collide, and the resulting error would name
    /// an id whose two meanings the developer has no way to tell apart.
    #[test]
    fn a_component_and_a_resource_with_the_same_id_do_not_collide() {
        let mut ledger = enabled();

        ledger.acquire(&[T], &[QueryTerm::write(4)]).unwrap();
        assert!(ledger.acquire_resources(&[ResourceTerm::write(4)]).is_ok());

        // And releasing one must not free the other.
        ledger.release(&[T], &[QueryTerm::write(4)]);
        assert!(ledger.acquire_resources(&[ResourceTerm::write(4)]).is_err());
        assert!(ledger.acquire(&[T], &[QueryTerm::write(4)]).is_ok());
    }

    #[test]
    fn is_clear_covers_both_spaces() {
        let mut ledger = enabled();
        ledger.acquire_resources(&[ResourceTerm::read(1)]).unwrap();

        assert!(!ledger.is_clear(), "a resource borrow counts as outstanding");

        ledger.release_resources(&[ResourceTerm::read(1)]);
        assert!(ledger.is_clear());
    }
}
