//! Registered systems and the conflict analysis that decides which may run together.
//!
//! # The idea
//!
//! A system declares what it touches (components, and whether it reads or writes them) before it
//! ever runs. That declaration is converted into a Bevy
//! [`FilteredAccess`](bevy_ecs::query::FilteredAccess), and two systems conflict exactly when
//! Bevy says their access sets are incompatible.
//!
//! Reusing Bevy's judgment instead of writing our own matters for two reasons. It is the same rule
//! native Bevy systems are held to, so C# systems and engine systems are checked against one
//! definition instead of two that drift apart. And it already understands archetype
//! disjointness: two systems that both write `Position` but are filtered onto provably disjoint
//! entities are correctly reported compatible, where a naive component-overlap check would
//! serialize them and quietly cost parallelism.
//!
//! # What this module does not do
//!
//! It runs nothing. It answers which of these systems may be in flight at the same time, and
//! leaves execution to the caller: here, the C# side, which owns the job system and the managed
//! call stack. Keeping the analysis here and the execution there puts the correctness-critical
//! half in Bevy's hardened code without paying for managed callbacks from native worker threads.

use bevy_ecs::query::{AccessConflicts, FilteredAccessSet};

use crate::chunk::{QueryFilter, QueryTerm, access_of};
use crate::error::{AbyssError, AbyssResult};
use crate::resource::ResourceTerm;
use crate::world::AbyssWorld;

/// What a system intends to touch.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct SystemSpec {
    /// Display name, used in conflict diagnostics.
    pub name: String,
    /// The components the system reads and writes, in column order.
    pub terms: Vec<QueryTerm>,
    /// Presence constraints narrowing which entities it applies to.
    pub filters: Vec<QueryFilter>,
    /// The resources the system reads and writes.
    pub resources: Vec<ResourceTerm>,
}

impl SystemSpec {
    /// Creates a spec.
    pub fn new(
        name: impl Into<String>,
        terms: impl Into<Vec<QueryTerm>>,
        filters: impl Into<Vec<QueryFilter>>,
    ) -> Self {
        Self {
            name: name.into(),
            terms: terms.into(),
            filters: filters.into(),
            resources: Vec::new(),
        }
    }

    /// Adds resource access to the spec.
    pub fn with_resources(mut self, resources: impl Into<Vec<ResourceTerm>>) -> Self {
        self.resources = resources.into();
        self
    }
}

/// Where a registered system's access declaration came from.
///
/// The registry does not care - conflicts are computed from the access set alone, and that is the
/// whole point. The distinction exists so the engine knows what it can *do* with a system: a
/// declared one is run by the caller over chunks the caller resolved, a hosted Bevy one is run by
/// the engine because only the engine has the world.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum SystemKind {
    /// Declared by terms and filters. A C# system, or a native body over the same chunks.
    Declared,
    /// A hosted `bevy_ecs` system, whose access Bevy computed from its own parameters.
    Bevy,
}

/// A system as the registry holds it.
#[derive(Debug)]
pub struct RegisteredSystem {
    name: String,
    kind: SystemKind,
    terms: Vec<QueryTerm>,
    filters: Vec<QueryFilter>,
    resources: Vec<ResourceTerm>,
    access: FilteredAccessSet,
}

impl RegisteredSystem {
    /// The system's display name.
    pub fn name(&self) -> &str {
        &self.name
    }

    /// Where the system's access declaration came from.
    pub fn kind(&self) -> SystemKind {
        self.kind
    }

    /// The components the system reads and writes.
    pub fn terms(&self) -> &[QueryTerm] {
        &self.terms
    }

    /// The system's presence constraints.
    pub fn filters(&self) -> &[QueryFilter] {
        &self.filters
    }

    /// The resources the system reads and writes.
    pub fn resources(&self) -> &[ResourceTerm] {
        &self.resources
    }

    /// The system's access set.
    pub fn access(&self) -> &FilteredAccessSet {
        &self.access
    }
}

/// One pair of systems that cannot be in flight at the same time.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct SystemConflict {
    /// Id of the first system.
    pub first: u32,
    /// Id of the second system.
    pub second: u32,
    /// The component ids responsible, empty when the conflict is total.
    pub components: Vec<u32>,
    /// Whether the systems conflict on everything rather than on named components.
    pub total: bool,
}

/// The set of systems declared against a world.
#[derive(Debug, Default)]
pub struct SystemRegistry {
    systems: Vec<RegisteredSystem>,
}

impl SystemRegistry {
    /// Creates an empty registry.
    pub fn new() -> Self {
        Self::default()
    }

    /// Number of registered systems.
    pub fn len(&self) -> usize {
        self.systems.len()
    }

    /// Whether no systems are registered.
    pub fn is_empty(&self) -> bool {
        self.systems.is_empty()
    }

    /// Looks up a system by id.
    pub fn get(&self, id: u32) -> AbyssResult<&RegisteredSystem> {
        self.systems.get(id as usize).ok_or(AbyssError::SystemNotRegistered(id))
    }

    /// Registers a system, returning its id.
    ///
    /// The spec is validated exactly as a query would be, because the system will run that query:
    /// catching a duplicate term or a contradictory filter at registration turns a bug that would
    /// otherwise surface mid-frame into one that surfaces at startup.
    pub fn register(&mut self, world: &AbyssWorld, spec: &SystemSpec) -> AbyssResult<u32> {
        // A system with no component terms is legitimate, with resources or without: one that reads
        // only the devices or the network, or records commands, touches no component, and has no
        // entities to iterate and no access to conflict with another's.
        if spec.terms.is_empty() && !spec.filters.is_empty() {
            // Filters narrow a set of entities; with no terms there is no set to narrow.
            return Err(AbyssError::EmptyQuery);
        }

        // Building the query validates terms and filters against the world and throws the result
        // away; the system only needs the access set. Doing it through the same code path is
        // deliberate, so a system can never be accepted with a shape its query would reject.
        if !spec.terms.is_empty() {
            crate::chunk::Query::new(world, &spec.terms, &spec.filters)?;
        }

        for resource in &spec.resources {
            world.validate_resource(resource.resource_id)?;
        }

        let id = self.systems.len() as u32;
        self.systems.push(RegisteredSystem {
            name: spec.name.clone(),
            kind: SystemKind::Declared,
            terms: spec.terms.clone(),
            filters: spec.filters.clone(),
            resources: spec.resources.clone(),
            access: access_of(&spec.terms, &spec.filters, &spec.resources),
        });

        Ok(id)
    }

    /// Registers a system whose access set was computed elsewhere, returning its id.
    ///
    /// The one caller is
    /// [`AbyssWorld::register_bevy_system`](crate::AbyssWorld::register_bevy_system), which passes
    /// what `System::initialize` returned. That is the point of the whole exercise: a hosted Bevy
    /// system's access is *Bevy's own answer*, not a second declaration that could disagree with
    /// the first, and it lands in the same list as every C# system so
    /// [`conflicts`](Self::conflicts) needs no knowledge that the two kinds exist.
    pub fn register_with_access(
        &mut self,
        name: impl Into<String>,
        access: FilteredAccessSet,
    ) -> u32 {
        let id = self.systems.len() as u32;
        self.systems.push(RegisteredSystem {
            name: name.into(),
            kind: SystemKind::Bevy,
            terms: Vec::new(),
            filters: Vec::new(),
            resources: Vec::new(),
            access,
        });

        id
    }

    /// Removes every registered system.
    ///
    /// Hot reload replaces whole assemblies worth of systems at once, so the registry is rebuilt
    /// rather than edited. System ids are not stable across a clear.
    pub fn clear(&mut self) {
        self.systems.clear();
    }

    /// Removes every system after the first `len`. The ones before keep their ids.
    pub fn truncate(&mut self, len: usize) {
        self.systems.truncate(len);
    }

    /// Finds every pair of systems that cannot run concurrently.
    ///
    /// The result is the conflict graph: systems *not* joined by an edge may be in flight
    /// together. Deliberately not a stage assignment - Bevy abandoned stage barriers after 0.10
    /// because they cost more parallelism than they save, and an executor working from the graph
    /// can start any system whose neighbors are idle instead of waiting on a barrier.
    pub fn conflicts(&self) -> Vec<SystemConflict> {
        let mut conflicts = Vec::new();

        for (i, first) in self.systems.iter().enumerate() {
            for (j, second) in self.systems.iter().enumerate().skip(i + 1) {
                match first.access.get_conflicts(&second.access) {
                    AccessConflicts::All => conflicts.push(SystemConflict {
                        first: i as u32,
                        second: j as u32,
                        components: Vec::new(),
                        total: true,
                    }),
                    AccessConflicts::Individual(components) => {
                        let components: Vec<u32> =
                            components.iter().map(|id| id.index() as u32).collect();

                        if !components.is_empty() {
                            conflicts.push(SystemConflict {
                                first: i as u32,
                                second: j as u32,
                                components,
                                total: false,
                            });
                        }
                    }
                }
            }
        }

        conflicts
    }

    /// Whether two systems may be in flight at the same time.
    pub fn are_compatible(&self, first: u32, second: u32) -> AbyssResult<bool> {
        let first = self.get(first)?;
        let second = self.get(second)?;
        Ok(first.access.is_compatible(&second.access))
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::component::ComponentSpec;

    struct Fixture {
        world: AbyssWorld,
        position: u32,
        velocity: u32,
        health: u32,
        player: u32,
        enemy: u32,
    }

    fn fixture() -> Fixture {
        let mut world = AbyssWorld::new();
        let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
        let velocity = world.register_component(&ComponentSpec::new("Velocity", 12, 4)).unwrap();
        let health = world.register_component(&ComponentSpec::new("Health", 8, 4)).unwrap();
        let player = world.register_component(&ComponentSpec::new("Player", 1, 1)).unwrap();
        let enemy = world.register_component(&ComponentSpec::new("Enemy", 1, 1)).unwrap();
        Fixture { world, position, velocity, health, player, enemy }
    }

    #[test]
    fn readers_of_the_same_component_are_compatible() {
        let f = fixture();
        let mut registry = SystemRegistry::new();

        let a = registry
            .register(&f.world, &SystemSpec::new("A", vec![QueryTerm::read(f.position)], vec![]))
            .unwrap();
        let b = registry
            .register(&f.world, &SystemSpec::new("B", vec![QueryTerm::read(f.position)], vec![]))
            .unwrap();

        assert!(registry.are_compatible(a, b).unwrap());
        assert!(registry.conflicts().is_empty());
    }

    #[test]
    fn a_writer_conflicts_with_a_reader_and_names_the_component() {
        let f = fixture();
        let mut registry = SystemRegistry::new();

        registry
            .register(
                &f.world,
                &SystemSpec::new("Movement", vec![QueryTerm::write(f.position)], vec![]),
            )
            .unwrap();
        registry
            .register(
                &f.world,
                &SystemSpec::new("Render", vec![QueryTerm::read(f.position)], vec![]),
            )
            .unwrap();

        let conflicts = registry.conflicts();
        assert_eq!(conflicts.len(), 1);
        assert_eq!(conflicts[0].first, 0);
        assert_eq!(conflicts[0].second, 1);
        assert_eq!(conflicts[0].components, vec![f.position]);
        assert!(!conflicts[0].total);
    }

    #[test]
    fn systems_touching_different_components_never_conflict() {
        let f = fixture();
        let mut registry = SystemRegistry::new();

        registry
            .register(
                &f.world,
                &SystemSpec::new("Movement", vec![QueryTerm::write(f.position)], vec![]),
            )
            .unwrap();
        registry
            .register(
                &f.world,
                &SystemSpec::new("Damage", vec![QueryTerm::write(f.health)], vec![]),
            )
            .unwrap();

        assert!(registry.conflicts().is_empty());
    }

    /// The payoff for supporting `With`/`Without`: two systems that both write `Position` are
    /// compatible when their filters prove they can never touch the same entity. A conflict
    /// check that only compared component sets would serialize these for no reason.
    #[test]
    fn disjoint_filters_make_two_writers_compatible() {
        let f = fixture();
        let mut registry = SystemRegistry::new();

        let players = registry
            .register(
                &f.world,
                &SystemSpec::new(
                    "MovePlayers",
                    vec![QueryTerm::write(f.position)],
                    vec![QueryFilter::with(f.player), QueryFilter::without(f.enemy)],
                ),
            )
            .unwrap();

        let enemies = registry
            .register(
                &f.world,
                &SystemSpec::new(
                    "MoveEnemies",
                    vec![QueryTerm::write(f.position)],
                    vec![QueryFilter::with(f.enemy), QueryFilter::without(f.player)],
                ),
            )
            .unwrap();

        assert!(
            registry.are_compatible(players, enemies).unwrap(),
            "writers over provably disjoint entity sets must not be reported as conflicting",
        );
        assert!(registry.conflicts().is_empty());
    }

    /// The converse: overlapping filters leave the conflict in place.
    #[test]
    fn overlapping_filters_still_conflict() {
        let f = fixture();
        let mut registry = SystemRegistry::new();

        registry
            .register(
                &f.world,
                &SystemSpec::new(
                    "A",
                    vec![QueryTerm::write(f.position)],
                    vec![QueryFilter::with(f.player)],
                ),
            )
            .unwrap();
        registry
            .register(
                &f.world,
                &SystemSpec::new(
                    "B",
                    vec![QueryTerm::write(f.position)],
                    vec![QueryFilter::with(f.velocity)],
                ),
            )
            .unwrap();

        assert_eq!(registry.conflicts().len(), 1);
    }

    #[test]
    fn conflicts_are_reported_once_per_pair() {
        let f = fixture();
        let mut registry = SystemRegistry::new();

        for name in ["A", "B", "C"] {
            registry
                .register(
                    &f.world,
                    &SystemSpec::new(name, vec![QueryTerm::write(f.position)], vec![]),
                )
                .unwrap();
        }

        // Three mutually conflicting systems: pairs (0,1), (0,2), (1,2) and nothing repeated.
        let conflicts = registry.conflicts();
        assert_eq!(conflicts.len(), 3);
        assert!(conflicts.iter().all(|c| c.first < c.second));
    }

    #[test]
    fn a_system_that_declares_nothing_is_registered_and_conflicts_with_nothing() {
        let f = fixture();
        let mut registry = SystemRegistry::new();

        // One that reads only the devices or the network, beside a writer of everything it could
        // otherwise have met.
        registry.register(&f.world, &SystemSpec::new("Listen", vec![], vec![])).unwrap();
        registry
            .register(
                &f.world,
                &SystemSpec::new(
                    "Write",
                    vec![QueryTerm::write(f.position), QueryTerm::write(f.velocity)],
                    vec![],
                ),
            )
            .unwrap();

        assert_eq!(registry.len(), 2);
        assert!(registry.conflicts().is_empty());
    }

    #[test]
    fn registration_rejects_what_a_query_would_reject() {
        let f = fixture();
        let mut registry = SystemRegistry::new();

        assert!(matches!(
            registry.register(
                &f.world,
                &SystemSpec::new("Filtered", vec![], vec![QueryFilter::with(f.player)]),
            ),
            Err(AbyssError::EmptyQuery),
        ));

        assert!(matches!(
            registry.register(
                &f.world,
                &SystemSpec::new(
                    "Duplicate",
                    vec![QueryTerm::read(f.position), QueryTerm::write(f.position)],
                    vec![],
                ),
            ),
            Err(AbyssError::DuplicateQueryTerm(_)),
        ));

        assert!(matches!(
            registry.register(
                &f.world,
                &SystemSpec::new(
                    "Contradictory",
                    vec![QueryTerm::read(f.position)],
                    vec![QueryFilter::without(f.position)],
                ),
            ),
            Err(AbyssError::ContradictoryFilter(_)),
        ));
    }

    #[test]
    fn clearing_removes_everything() {
        let f = fixture();
        let mut registry = SystemRegistry::new();

        registry
            .register(&f.world, &SystemSpec::new("A", vec![QueryTerm::write(f.position)], vec![]))
            .unwrap();
        assert_eq!(registry.len(), 1);

        registry.clear();

        assert!(registry.is_empty());
        assert!(registry.conflicts().is_empty());
        assert!(matches!(registry.get(0), Err(AbyssError::SystemNotRegistered(0))));
    }
}
