//! Native system bodies: engine work written in Rust, scheduled alongside C# systems.
//!
//! # Why the engine needs these at all
//!
//! Not everything a frame does belongs in a script. Transform propagation, physics, culling —
//! these are engine work: they run every frame for every game, they are performance-critical, and
//! nobody wants to write them in gameplay code. They should be Rust.
//!
//! But they cannot be a *separate* schedule that runs before or after the C# one. A game's frame
//! is one dependency graph, not two: a script that reads a transform has to be ordered against
//! whatever computed it, and a script that writes velocity has to be ordered against whatever
//! integrates it. Two schedules would either serialize against each other wholesale — losing the
//! parallelism the conflict analysis exists to find — or need a second, separate rule for deciding
//! what may overlap, which is the thing this engine most wanted to avoid.
//!
//! So a native system is an ordinary member of the same schedule. It declares access the same way,
//! goes into the same [`SystemRegistry`](crate::system::SystemRegistry), and is judged by the same
//! `FilteredAccess` comparison. The C# scheduler does not treat it specially; it only calls a
//! different kind of body.
//!
//! # A body is a pure function over chunks
//!
//! A native body receives exactly what a C# system receives — the chunks its query resolved to,
//! the frame's delta time — and nothing else. It gets no world handle, and that restriction is
//! doing real work:
//!
//! - **It makes native bodies trivially parallel.** The scheduler serializes entry into the native
//!   world because the borrow ledger is shared mutable state. If a body held the world it would
//!   have to hold that lock for its whole duration, and a native system could never overlap
//!   anything. Taking only chunks means a body touches no shared state at all, so it runs outside
//!   the lock like a C# body does.
//! - **It keeps one rule for aliasing.** A body writing through a chunk pointer is doing exactly
//!   what a C# body does, so the conflict graph's guarantee covers both without a second argument.
//!
//! Hosting a real `bevy_ecs` system — one with `Query`/`Res` parameters, which does need the
//! world — is [`AbyssWorld::register_bevy_system`](crate::AbyssWorld::register_bevy_system).
//! That path exists for future Bevy plugins and takes its access declaration from Bevy itself.
//!
//! # Why the registry is global
//!
//! Bodies are code, not world state: the same `integrate` serves every world in the process. A
//! per-world registry would also have to be read while a body runs, and a body runs concurrently
//! with other systems mutating that world — a shared borrow aliasing an exclusive one, which is
//! unsound however carefully it is written. A process-global registry sidesteps that: the body
//! pointer is copied out under a read lock and the lock is dropped before the body is called.

use std::sync::{LazyLock, RwLock};

use crate::chunk::Chunk;
use crate::error::{AbyssError, AbyssResult};

/// One column a native body expects, in the order the body reads its terms.
///
/// Declared so a system can be checked against its body at registration. A chunk carries base
/// pointers and a row count but not element sizes, so nothing downstream could catch a body being
/// handed the wrong columns — it would simply reinterpret whatever memory it was given.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NativeColumn {
    /// Size of one element in bytes.
    pub size: u32,
    /// Whether the body writes the column. Non-zero for a write.
    pub write: u32,
}

impl NativeColumn {
    /// A column the body only reads.
    pub const fn read(size: u32) -> Self {
        Self { size, write: 0 }
    }

    /// A column the body writes.
    pub const fn write(size: u32) -> Self {
        Self { size, write: 1 }
    }
}

/// What a native body receives.
pub struct NativeContext<'a> {
    chunks: &'a [Chunk],
    delta_time: f32,
    frame: u64,
}

impl<'a> NativeContext<'a> {
    /// Creates a context over already-resolved chunks.
    pub fn new(chunks: &'a [Chunk], delta_time: f32, frame: u64) -> Self {
        Self { chunks, delta_time, frame }
    }

    /// The chunks this system's query resolved to, one per matching table.
    pub fn chunks(&self) -> &'a [Chunk] {
        self.chunks
    }

    /// Seconds since the previous frame.
    pub fn delta_time(&self) -> f32 {
        self.delta_time
    }

    /// Monotonic frame counter.
    pub fn frame(&self) -> u64 {
        self.frame
    }
}

/// The body of a native system.
///
/// A plain `fn` pointer rather than a boxed closure: the registry is process-global and shared
/// across threads, and a `fn` pointer is `Send + Sync` without anything having to be proved about
/// captured state.
pub type NativeBody = fn(&NativeContext<'_>);

/// A registered body and the shape of query it expects.
#[derive(Debug, Clone)]
pub struct NativeBodySpec {
    name: String,
    columns: Vec<NativeColumn>,
    body: NativeBody,
}

impl NativeBodySpec {
    /// The name the body is looked up by.
    pub fn name(&self) -> &str {
        &self.name
    }

    /// The columns the body expects, in term order.
    pub fn columns(&self) -> &[NativeColumn] {
        &self.columns
    }
}

static BODIES: LazyLock<RwLock<Vec<NativeBodySpec>>> = LazyLock::new(|| RwLock::new(builtins()));

/// The bodies the engine ships with.
fn builtins() -> Vec<NativeBodySpec> {
    vec![NativeBodySpec {
        name: "integrate".to_string(),
        columns: vec![NativeColumn::write(12), NativeColumn::read(12)],
        body: integrate,
    }]
}

/// Registers a body, returning the id it is run by.
///
/// This is the extension point for engine systems written in Rust. Registering the same name twice
/// is allowed and produces two distinct ids; lookup finds the most recently registered, so a host
/// can override a built-in without the registry having to support removal.
pub fn register_body(
    name: impl Into<String>,
    columns: impl Into<Vec<NativeColumn>>,
    body: NativeBody,
) -> u32 {
    let mut bodies = BODIES.write().expect("the native body registry is never held across a panic");
    let id = bodies.len() as u32;
    bodies.push(NativeBodySpec { name: name.into(), columns: columns.into(), body });
    id
}

/// Finds a body by name, returning the id it is run by.
pub fn lookup_body(name: &str) -> AbyssResult<u32> {
    let bodies = BODIES.read().expect("the native body registry is never held across a panic");

    bodies
        .iter()
        .rposition(|spec| spec.name == name)
        .map(|index| index as u32)
        .ok_or_else(|| AbyssError::NativeBodyNotFound(name.to_string()))
}

/// The columns a body expects.
pub fn body_columns(id: u32) -> AbyssResult<Vec<NativeColumn>> {
    let bodies = BODIES.read().expect("the native body registry is never held across a panic");

    bodies
        .get(id as usize)
        .map(|spec| spec.columns.clone())
        .ok_or(AbyssError::NativeBodyNotRegistered(id))
}

/// Runs a body over already-resolved chunks.
///
/// # Safety
///
/// Every chunk's columns must match the body's [`NativeColumn`] declaration — same count, same
/// element sizes, and writable where the body writes — and must be valid for the chunk's row
/// count. The scheduler establishes this by checking the system's terms against
/// [`body_columns`] when the system is added, which is the only place the two can be compared.
pub unsafe fn run_body(id: u32, context: &NativeContext<'_>) -> AbyssResult<()> {
    // The pointer is copied out and the lock dropped before the body runs. A body is milliseconds
    // of work; holding a registry lock across it would serialize every other native system in the
    // frame against it for no reason.
    let body = {
        let bodies = BODIES.read().expect("the native body registry is never held across a panic");
        bodies
            .get(id as usize)
            .map(|spec| spec.body)
            .ok_or(AbyssError::NativeBodyNotRegistered(id))?
    };

    body(context);
    Ok(())
}

/// Number of registered bodies. Only useful for diagnostics.
pub fn body_count() -> usize {
    BODIES.read().expect("the native body registry is never held across a panic").len()
}

/// `a += b * delta_time`, over two three-`f32` columns.
///
/// The engine's reference body. It is kept deliberately: it is the workload every benchmark in
/// this repository uses, so it is the only way to compare the native and managed paths under
/// conditions that are otherwise identical — same chunks, same schedule, same frame.
fn integrate(context: &NativeContext<'_>) {
    let dt = context.delta_time();

    for chunk in context.chunks() {
        let lanes = chunk.count as usize * 3;

        // SAFETY: the body's declaration says term 0 is a 12-byte write and term 1 a 12-byte read,
        // and the scheduler refused the system unless its terms matched that. Three `f32`s occupy
        // those twelve bytes with no padding, and the chunk reports how many rows each column
        // holds.
        let (target, delta) = unsafe {
            (
                core::slice::from_raw_parts_mut((*chunk.columns).cast::<f32>(), lanes),
                core::slice::from_raw_parts((*chunk.columns.add(1)).cast::<f32>(), lanes),
            )
        };

        for i in 0..lanes {
            target[i] += delta[i] * dt;
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::chunk::{Query, QueryTerm};
    use crate::component::ComponentSpec;
    use crate::world::AbyssWorld;

    #[test]
    fn the_reference_body_integrates_every_chunk() {
        let mut world = AbyssWorld::new();
        let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
        let velocity = world.register_component(&ComponentSpec::new("Velocity", 12, 4)).unwrap();
        world.spawn_batch(&[position, velocity], 4).unwrap();

        let mut query =
            Query::new(&world, &[QueryTerm::write(position), QueryTerm::read(velocity)], &[])
                .unwrap();
        query.resolve(&mut world).unwrap();

        {
            let chunk = query.chunks(&world).unwrap()[0];
            // SAFETY: both columns hold three `f32`s per row and the chunk reports four rows.
            let velocities = unsafe {
                core::slice::from_raw_parts_mut((*chunk.columns.add(1)).cast::<f32>(), 12)
            };
            velocities.fill(2.0);
        }

        let id = lookup_body("integrate").unwrap();
        let chunks = query.chunks(&world).unwrap();
        let context = NativeContext::new(chunks, 0.5, 0);

        // SAFETY: the query's terms are exactly the columns `integrate` declares.
        unsafe { run_body(id, &context) }.unwrap();

        let chunk = query.chunks(&world).unwrap()[0];
        // SAFETY: as above.
        let positions = unsafe { core::slice::from_raw_parts((*chunk.columns).cast::<f32>(), 12) };

        assert!(positions.iter().all(|&p| p == 1.0), "every lane advances by velocity * dt");
    }

    #[test]
    fn an_empty_query_runs_the_body_over_nothing() {
        let mut world = AbyssWorld::new();
        let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
        let velocity = world.register_component(&ComponentSpec::new("Velocity", 12, 4)).unwrap();

        let mut query =
            Query::new(&world, &[QueryTerm::write(position), QueryTerm::read(velocity)], &[])
                .unwrap();
        query.resolve(&mut world).unwrap();

        let id = lookup_body("integrate").unwrap();
        let context = NativeContext::new(query.chunks(&world).unwrap(), 1.0, 0);

        // SAFETY: there are no chunks, so no pointer is dereferenced.
        unsafe { run_body(id, &context) }.unwrap();
    }

    #[test]
    fn the_builtin_declares_the_columns_it_reads() {
        let id = lookup_body("integrate").unwrap();
        let columns = body_columns(id).unwrap();

        assert_eq!(columns, vec![NativeColumn::write(12), NativeColumn::read(12)]);
    }

    #[test]
    fn unknown_bodies_are_named_in_the_error() {
        assert!(
            matches!(lookup_body("nope"), Err(AbyssError::NativeBodyNotFound(name)) if name == "nope")
        );
        assert!(matches!(body_columns(9999), Err(AbyssError::NativeBodyNotRegistered(9999))));
    }

    /// A host can add its own bodies, and the newest registration of a name wins.
    #[test]
    fn a_registered_body_can_be_looked_up_and_run() {
        fn zero(context: &NativeContext<'_>) {
            for chunk in context.chunks() {
                // SAFETY: the declaration below says one 12-byte write column.
                let values = unsafe {
                    core::slice::from_raw_parts_mut(
                        (*chunk.columns).cast::<f32>(),
                        chunk.count as usize * 3,
                    )
                };
                values.fill(0.0);
            }
        }

        let id = register_body("test::zero", [NativeColumn::write(12)], zero);
        assert_eq!(lookup_body("test::zero").unwrap(), id);
        assert_eq!(body_columns(id).unwrap(), vec![NativeColumn::write(12)]);

        let mut world = AbyssWorld::new();
        let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
        world.spawn_batch(&[position], 2).unwrap();

        let mut query = Query::new(&world, &[QueryTerm::write(position)], &[]).unwrap();
        query.resolve(&mut world).unwrap();

        {
            let chunk = query.chunks(&world).unwrap()[0];
            // SAFETY: the column holds three `f32`s per row and the chunk reports two rows.
            let values =
                unsafe { core::slice::from_raw_parts_mut((*chunk.columns).cast::<f32>(), 6) };
            values.fill(7.0);
        }

        let context = NativeContext::new(query.chunks(&world).unwrap(), 1.0, 0);
        // SAFETY: the query's single term matches the body's one declared column.
        unsafe { run_body(id, &context) }.unwrap();

        let chunk = query.chunks(&world).unwrap()[0];
        // SAFETY: as above.
        let values = unsafe { core::slice::from_raw_parts((*chunk.columns).cast::<f32>(), 6) };
        assert!(values.iter().all(|&v| v == 0.0));
    }
}
