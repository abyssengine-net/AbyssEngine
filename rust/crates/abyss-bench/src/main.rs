//! Native baselines for the C# benchmark.
//!
//! The C# benchmark's number means nothing alone: what matters is whether running gameplay logic
//! in C# over Bevy's storage costs about the same as running it in Rust. So this binary measures
//! the identical workload two ways:
//!
//! 1. **Native Bevy**: an ordinary `Query<(&mut Position, &Velocity)>` system over statically
//!    typed Rust components. This is the ceiling: what the engine would cost with no scripting
//!    layer.
//! 2. **Rust via chunks**: the same arithmetic, reached through `abyss-core`'s dynamically
//!    registered components and chunk resolution. Comparing this with (1) isolates the cost of
//!    the chunk abstraction, separately from the cost of crossing into another language.
//!
//! `Abyss.Bench` then runs (3), the same loop in C#. Read together:
//!
//! - (2) vs (1) is the price of type erasure and chunk resolution.
//! - (3) vs (2) is the price of C#.
//!
//! Run with `cargo run --release -p abyss-bench`. Numbers from a debug build mean nothing.

use std::time::Instant;

use abyss_core::{AbyssWorld, ComponentSpec, Query, QueryTerm};
use bevy_ecs::prelude::*;

const ENTITIES: u32 = 500_000;
const WARMUP_FRAMES: u32 = 20;
const MEASURED_FRAMES: u32 = 200;
const DT: f32 = 1.0 / 60.0;

#[derive(Component, Clone, Copy, Debug, PartialEq)]
#[repr(C)]
struct Position {
    x: f32,
    y: f32,
    z: f32,
}

#[derive(Component, Clone, Copy, Debug, PartialEq)]
#[repr(C)]
struct Velocity {
    x: f32,
    y: f32,
    z: f32,
}

fn main() {
    println!("AbyssEngine Phase 1 -- native baselines");
    println!("{ENTITIES} entities, {WARMUP_FRAMES} warmup + {MEASURED_FRAMES} measured frames\n");

    if cfg!(debug_assertions) {
        eprintln!("WARNING: debug build. Run with --release or these numbers mean nothing.\n");
    }

    let native = bench_native_bevy();
    let chunks = bench_via_chunks();

    println!("\n{:<28} {:>12} {:>12} {:>12}", "baseline", "mean ms", "min ms", "M ent/s");
    println!("{}", "-".repeat(68));
    native.report("native Bevy system");
    chunks.report("Rust via abyss chunks");

    bench_field_tables();
    bench_bevy_frame();
    bench_scene_shown();
    bench_scene_unloaded();
    bench_tiles();
}

/// What a Tilemap's tiles cost to keep as the text a scene saves: read whole, written whole, and
/// compared whole, beside reading one cell of tiles already read. A game's tile call pays one or
/// more of the whole-map costs on every call that keeps the text and the tiles as one.
fn bench_tiles() {
    use abyss_core::tilemap::{Tile, Tiles};
    use bevy_math::IVec2;

    println!("\nA Tilemap's tiles, every cell holding one of 8 slices");
    println!("{}", "-".repeat(68));
    println!(
        "{:<10} {:>10} {:>10} {:>10} {:>10} {:>10}",
        "cells", "text KB", "parse us", "write us", "equal us", "get ns"
    );

    for side in [64, 256, 1024] {
        let mut tiles = Tiles::default();
        for x in 0..side {
            for y in 0..side {
                let slice = 1 + ((x * 7 + y * 3) % 8) as u64;
                tiles.set(IVec2::new(x, y), Some(Tile::of(slice)));
            }
        }
        let text = tiles.write();
        let copy = text.clone();

        let runs = (4_000_000 / (side * side)).max(3) as u32;
        let each = |work: &mut dyn FnMut()| {
            let start = Instant::now();
            for _ in 0..runs {
                work();
            }
            start.elapsed().as_secs_f64() * 1e6 / f64::from(runs)
        };
        let parse = each(&mut || {
            std::hint::black_box(Tiles::parse(std::hint::black_box(&text)).unwrap());
        });
        let write = each(&mut || {
            std::hint::black_box(std::hint::black_box(&tiles).write());
        });
        let equal = each(&mut || {
            std::hint::black_box(std::hint::black_box(&text) == std::hint::black_box(&copy));
        });

        const GETS: i32 = 1_000_000;
        let start = Instant::now();
        for at in 0..GETS {
            let cell = IVec2::new(at % side, (at / side) % side);
            std::hint::black_box(tiles.get(std::hint::black_box(cell)));
        }
        let get = start.elapsed().as_secs_f64() * 1e9 / f64::from(GETS);

        let kb = text.len() as f64 / 1024.0;
        let cells = format!("{side}x{side}");
        println!("{cells:<10} {kb:>10.1} {parse:>10.1} {write:>10.1} {equal:>10.2} {get:>10.1}");
    }

    bench_tile_calls();
}

/// What a game's calls cost on the same Tilemaps, through the world: one cell read, and one cell
/// set to the other of two slices it already holds, each a call of its own.
fn bench_tile_calls() {
    use abyss_core::tilemap::{Tile, TileCell, Tilemap, Tiles};
    use bevy_math::IVec2;

    println!("\nA game's calls on those Tilemaps, through the world");
    println!("{}", "-".repeat(68));
    println!("{:<10} {:>16} {:>16}", "cells", "tile_at us", "set_tiles us");

    for side in [64, 256, 1024] {
        let mut tiles = Tiles::default();
        for x in 0..side {
            for y in 0..side {
                let slice = 1 + ((x * 7 + y * 3) % 8) as u64;
                tiles.set(IVec2::new(x, y), Some(Tile::of(slice)));
            }
        }
        let mut world = AbyssWorld::new();
        let entity = world
            .bevy_world_mut()
            .spawn(Tilemap { tiles: tiles.write(), ..Tilemap::default() })
            .id()
            .to_bits();

        // The first of each reads the tiles from their text, and the first set writes it whole, as
        // a game's first calls on a Tilemap do; what follows is what each call after them costs.
        world.tile_at(entity, 0, 0).unwrap();
        world.set_tiles(entity, &[TileCell::of(IVec2::ZERO, Some(Tile::of(1)))]).unwrap();

        let calls = 10_000;
        let start = Instant::now();
        for at in 0..calls {
            std::hint::black_box(world.tile_at(entity, at % side, (at * 7) % side).unwrap());
        }
        let read = start.elapsed().as_secs_f64() * 1e6 / f64::from(calls);

        let start = Instant::now();
        for at in 0..calls {
            let cell = IVec2::new((at * 5) % side, (at * 3) % side);
            let tile = Tile::of(if at % 2 == 0 { 1 } else { 2 });
            world.set_tiles(entity, &[TileCell::of(cell, Some(tile))]).unwrap();
        }
        let set = start.elapsed().as_secs_f64() * 1e6 / f64::from(calls);

        let cells = format!("{side}x{side}");
        println!("{cells:<10} {read:>16.3} {set:>16.3}");
    }
}

/// Timing statistics over the measured frames.
struct Stats {
    mean_ms: f64,
    min_ms: f64,
}

impl Stats {
    fn from(frames: &[f64]) -> Self {
        let mean_ms = frames.iter().sum::<f64>() / frames.len() as f64;
        let min_ms = frames.iter().copied().fold(f64::INFINITY, f64::min);
        Self { mean_ms, min_ms }
    }

    fn report(&self, label: &str) {
        let throughput = ENTITIES as f64 / (self.mean_ms / 1000.0) / 1_000_000.0;
        println!("{:<28} {:>12.4} {:>12.4} {:>12.1}", label, self.mean_ms, self.min_ms, throughput);
    }
}

/// (1) An ordinary Bevy system over statically typed components.
fn bench_native_bevy() -> Stats {
    let mut world = World::new();

    print!("spawning {ENTITIES} entities (native)... ");
    let spawn_start = Instant::now();
    world.spawn_batch(
        (0..ENTITIES)
            .map(|_| (Position { x: 0.0, y: 0.0, z: 0.0 }, Velocity { x: 1.0, y: 2.0, z: 3.0 })),
    );
    println!("{:.2?}", spawn_start.elapsed());

    let mut query = world.query::<(&mut Position, &Velocity)>();

    let mut frames = Vec::with_capacity(MEASURED_FRAMES as usize);
    for frame in 0..(WARMUP_FRAMES + MEASURED_FRAMES) {
        let start = Instant::now();

        for (mut position, velocity) in query.iter_mut(&mut world) {
            position.x += velocity.x * DT;
            position.y += velocity.y * DT;
            position.z += velocity.z * DT;
        }

        let elapsed = start.elapsed().as_secs_f64() * 1000.0;
        if frame >= WARMUP_FRAMES {
            frames.push(elapsed);
        }
    }

    verify_native(&mut world);
    Stats::from(&frames)
}

fn verify_native(world: &mut World) {
    let total_frames = (WARMUP_FRAMES + MEASURED_FRAMES) as f32;
    let expected = 1.0 * DT * total_frames;

    let mut query = world.query::<&Position>();
    let sample = query.iter(world).next().expect("entities were spawned");
    assert!(
        (sample.x - expected).abs() < expected * 1e-3,
        "native baseline produced {} for x, expected about {expected}",
        sample.x,
    );
}

/// (2) The same arithmetic through dynamically registered components and chunk resolution.
fn bench_via_chunks() -> Stats {
    let mut world = AbyssWorld::new();
    let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
    let velocity = world.register_component(&ComponentSpec::new("Velocity", 12, 4)).unwrap();

    print!("spawning {ENTITIES} entities (chunked)... ");
    let spawn_start = Instant::now();
    world.spawn_batch(&[position, velocity], ENTITIES).unwrap();
    println!("{:.2?}", spawn_start.elapsed());

    let mut query =
        Query::new(&world, &[QueryTerm::write(position), QueryTerm::read(velocity)], &[]).unwrap();

    // Seed velocities once, the way C# will: by writing straight through the chunk pointers.
    query.resolve(&mut world).unwrap();
    for chunk in query.chunks(&world).unwrap() {
        // SAFETY: column 1 is `Velocity`, registered with the layout of `Vec3`, and the chunk
        // reports `count` contiguous elements.
        let velocities = unsafe {
            std::slice::from_raw_parts_mut(
                (*chunk.columns.add(1)).cast::<Vec3>(),
                chunk.count as usize,
            )
        };
        velocities.fill(Vec3 { x: 1.0, y: 2.0, z: 3.0 });
    }

    let mut frames = Vec::with_capacity(MEASURED_FRAMES as usize);
    for frame in 0..(WARMUP_FRAMES + MEASURED_FRAMES) {
        let start = Instant::now();

        // A resolve every frame, exactly as a real system would: the world's shape can change
        // between frames, so caching chunks across them would be unsound.
        query.resolve(&mut world).unwrap();
        for chunk in query.chunks(&world).unwrap() {
            let count = chunk.count as usize;
            // SAFETY: columns 0 and 1 are `Position` and `Velocity`, both registered with the
            // layout of `Vec3`, and each is contiguous for `count` elements. The two columns are
            // distinct components, so the mutable and shared slices cannot alias.
            let (positions, velocities) = unsafe {
                (
                    std::slice::from_raw_parts_mut((*chunk.columns).cast::<Vec3>(), count),
                    std::slice::from_raw_parts((*chunk.columns.add(1)).cast::<Vec3>(), count),
                )
            };

            for (p, v) in positions.iter_mut().zip(velocities) {
                p.x += v.x * DT;
                p.y += v.y * DT;
                p.z += v.z * DT;
            }
        }

        let elapsed = start.elapsed().as_secs_f64() * 1000.0;
        if frame >= WARMUP_FRAMES {
            frames.push(elapsed);
        }
    }

    verify_chunks(&mut query, &mut world);
    Stats::from(&frames)
}

#[repr(C)]
#[derive(Clone, Copy, PartialEq, Debug)]
struct Vec3 {
    x: f32,
    y: f32,
    z: f32,
}

fn verify_chunks(query: &mut Query, world: &mut AbyssWorld) {
    let total_frames = (WARMUP_FRAMES + MEASURED_FRAMES) as f32;
    let expected = 1.0 * DT * total_frames;

    query.resolve(world).unwrap();
    let chunk = query.chunks(world).unwrap()[0];
    // SAFETY: column 0 is `Position` and the chunk has at least one row.
    let first = unsafe { *(*chunk.columns).cast::<Vec3>() };
    assert!(
        (first.x - expected).abs() < expected * 1e-3,
        "chunk baseline produced {} for x, expected about {expected}",
        first.x,
    );
}

// ---------------------------------------------------------------------------------------------
// Field tables
// ---------------------------------------------------------------------------------------------

/// A component with more fields than anything the engine declares, to show how recovery scales.
///
/// Sixteen describable fields across four nested vectors is roughly what a material or a camera
/// looks like, and is deliberately wider than [`abyss_core::engine::ReflectProbe`].
#[derive(bevy_reflect::Reflect, Default)]
#[allow(dead_code)]
struct WideComponent {
    a: BenchVector,
    b: BenchVector,
    c: BenchVector,
    d: BenchVector,
    weight: f64,
    channels: [u32; 4],
    enabled: bool,
    tag: u8,
}

#[derive(bevy_reflect::Reflect, Default)]
#[allow(dead_code)]
struct BenchVector {
    x: f32,
    y: f32,
    z: f32,
}

/// What building a field table costs, and therefore what a plugin's components cost at startup.
///
/// This is the only cost reflection adds: recovery happens once per type, and what a frame sees is
/// the same `&'static [FieldDescriptor]` a `describe_layout!` produces. There is nothing to measure
/// per frame, which is the reason this sits here rather than in the frame loop above.
fn bench_field_tables() {
    use abyss_core::reflect::{describe, fields_of};

    const ITERATIONS: u32 = 10_000;

    println!("\nfield tables (one-off, at registration)");
    println!("{}", "-".repeat(68));

    let measure = |label: &str, body: &mut dyn FnMut()| {
        for _ in 0..100 {
            body();
        }

        let start = Instant::now();
        for _ in 0..ITERATIONS {
            body();
        }
        let per = start.elapsed().as_secs_f64() * 1e6 / ITERATIONS as f64;
        println!("{label:<44} {per:>10.3} us");
    };

    let probe = abyss_core::engine::ReflectProbe::default();
    let wide = WideComponent::default();

    measure("recover by reflection (ReflectProbe, 6 fields)", &mut || {
        std::hint::black_box(describe(std::hint::black_box(&probe)));
    });
    measure("recover by reflection (WideComponent, 16 fields)", &mut || {
        std::hint::black_box(describe(std::hint::black_box(&wide)));
    });
    measure("look up an interned table", &mut || {
        std::hint::black_box(fields_of::<abyss_core::engine::ReflectProbe>());
    });
    measure("AbyssWorld::new()", &mut || {
        std::hint::black_box(AbyssWorld::new());
    });

    // So the labels above cannot drift from what is actually being walked.
    assert_eq!(describe(&probe).len(), 6);
    assert_eq!(describe(&wide).len(), 16);
}

/// What advancing Bevy's own schedule costs when nothing is installed in it.
///
/// A game calls this every frame once a renderer exists, so the floor matters: it is what a frame
/// pays for the app being an app, before any plugin has done any work. Measured against the
/// managed schedule's own dispatch cost, which is the only useful comparison - both are per-frame
/// overhead on the same frame.
fn bench_bevy_frame() {
    const ITERATIONS: u32 = 20_000;

    println!("\nBevy's frame (empty schedule)");
    println!("{}", "-".repeat(68));

    let mut world = AbyssWorld::new();
    for _ in 0..1_000 {
        world.update_bevy().unwrap();
    }

    let start = Instant::now();
    for _ in 0..ITERATIONS {
        std::hint::black_box(world.update_bevy().unwrap());
    }
    let per = start.elapsed().as_secs_f64() * 1e6 / ITERATIONS as f64;
    println!("{:<44} {per:>10.3} us", "update_bevy(), nothing installed");
}

/// What showing a scene costs in the frame it is shown, and hiding it in the frame an unload
/// starts.
///
/// Everything in a loading scene carries the loader's marker, kept in the tables as `Disabled` is,
/// so showing it moves each of its entities to another table once: a row copied for every entity,
/// in one frame. This says how long that frame is for scenes of a size a game might load, the rows
/// about as wide as a real scene's - a transform, a world transform, and two of a game's own
/// components - so a game knows when a scene is big enough to show over several frames instead.
fn bench_scene_shown() {
    use abyss_core::{GlobalTransform, Transform};

    const RUNS: u32 = 7;

    println!(
        "
Showing a loaded scene (all at once), and hiding it"
    );
    println!("{}", "-".repeat(68));
    println!(
        "{:<14} {:>12} {:>12} {:>12} {:>12}",
        "entities", "show ms", "min ms", "hide ms", "ns each"
    );

    for count in [1_000u32, 10_000, 50_000, 100_000] {
        let mut world = AbyssWorld::new();
        let health = world.register_component(&ComponentSpec::new("Health", 16, 4)).unwrap();
        let mover = world.register_component(&ComponentSpec::new("Mover", 32, 4)).unwrap();
        let entities = world.spawn_batch(&[health, mover], count).unwrap();

        let bevy = world.bevy_world_mut();
        let scene = abyss_core::scene::create(bevy, "level", "");
        for &entity in &entities {
            bevy.entity_mut(entity).insert((Transform::default(), GlobalTransform::default()));
            abyss_core::scene::move_to(bevy, entity, Some(scene)).unwrap();
        }

        let (mut shown, mut hidden) = (Vec::new(), Vec::new());
        for _ in 0..RUNS {
            let start = Instant::now();
            abyss_core::scene::set_loading(bevy, scene, true).unwrap();
            hidden.push(start.elapsed().as_secs_f64() * 1e3);

            let start = Instant::now();
            abyss_core::scene::set_loading(bevy, scene, false).unwrap();
            shown.push(start.elapsed().as_secs_f64() * 1e3);
        }

        let mean = shown.iter().sum::<f64>() / f64::from(RUNS);
        let min = shown.iter().copied().fold(f64::INFINITY, f64::min);
        let hide = hidden.iter().sum::<f64>() / f64::from(RUNS);
        let each = mean * 1e6 / f64::from(count);
        println!("{count:<14} {mean:>12.3} {min:>12.3} {hide:>12.3} {each:>12.0}");
    }
}

/// What unloading a scene costs: its list put in tree order, once, as an unload starts, and then
/// everything in it despawned from the end, 64 at a time, a piece a frame.
///
/// The scene is a level's shape - a tenth of it with no parent, nine children under each - and
/// "joined ms" is the same scene despawned in the order its entities joined it, from the front, as
/// unloading did before it sorted: every despawn took the entity out of the middle of its scene's
/// list, moving all of the list behind it, so the whole cost rose as the square of the scene.
fn bench_scene_unloaded() {
    use abyss_core::{GlobalTransform, Transform};
    use bevy_ecs::hierarchy::ChildOf;

    const PIECE: usize = 64;

    println!(
        "
Unloading a scene, 64 entities a piece"
    );
    println!("{}", "-".repeat(68));
    println!(
        "{:<14} {:>10} {:>12} {:>12} {:>12}",
        "entities", "sort ms", "despawn ms", "worst 64", "joined ms"
    );

    let level = |count: u32| {
        let mut world = AbyssWorld::new();
        let health = world.register_component(&ComponentSpec::new("Health", 16, 4)).unwrap();
        let entities = world.spawn_batch(&[health], count).unwrap();

        let bevy = world.bevy_world_mut();
        let scene = abyss_core::scene::create(bevy, "level", "");
        for &entity in &entities {
            bevy.entity_mut(entity).insert((Transform::default(), GlobalTransform::default()));
            abyss_core::scene::move_to(bevy, entity, Some(scene)).unwrap();
        }

        for (at, &entity) in entities.iter().enumerate() {
            if at % 10 != 0 {
                bevy.entity_mut(entity).insert(ChildOf(entities[at - at % 10]));
            }
        }

        bevy.flush();
        (world, scene)
    };

    for count in [1_000u32, 10_000, 50_000, 100_000] {
        let (mut world, scene) = level(count);
        let bevy = world.bevy_world_mut();

        let start = Instant::now();
        let order = abyss_core::scene::sort_by_tree(bevy, scene).unwrap();
        let sort = start.elapsed().as_secs_f64() * 1e3;

        let (mut despawn, mut worst) = (0.0f64, 0.0f64);
        for piece in order.rchunks(PIECE) {
            let start = Instant::now();
            for &entity in piece.iter().rev() {
                bevy.despawn(entity);
            }
            bevy.flush();
            let ms = start.elapsed().as_secs_f64() * 1e3;
            despawn += ms;
            worst = worst.max(ms);
        }

        let (mut world, scene) = level(count);
        let bevy = world.bevy_world_mut();
        let joined = abyss_core::scene::entities_in(bevy, scene).unwrap();
        let start = Instant::now();
        for piece in joined.chunks(PIECE) {
            for &entity in piece {
                if bevy.get_entity(entity).is_ok() {
                    bevy.despawn(entity);
                }
            }
            bevy.flush();
        }
        let joined = start.elapsed().as_secs_f64() * 1e3;

        println!("{count:<14} {sort:>10.3} {despawn:>12.3} {worst:>12.3} {joined:>12.3}");
    }
}
