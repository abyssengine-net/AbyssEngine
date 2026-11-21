# Performance

This page lists the engine's benchmark results and what they mean for your systems. To time your own game's systems, use the [Profiler](../editor/profiler.md).

## How the numbers were measured

The C# benchmarks are in `dotnet/bench/Abyss.Bench` in the engine's source, and the native baselines in `rust/crates/abyss-bench`. They ran from release builds on one Windows 10 x64 machine with an Intel Core i7-14700K (20 cores, 8 performance and 12 efficiency, with 28 hardware threads). C# used .NET's JIT unless a row says otherwise. Each benchmark warms up first, except where a row measures the first frames. Your machine and engine version will give other numbers. To run them yourself:

```shell
dotnet run -c Release --project dotnet/bench/Abyss.Bench            # every C# benchmark
dotnet run -c Release --project dotnet/bench/Abyss.Bench -- swarm   # the swarm alone
cargo run --release -p abyss-bench                                  # the native baselines, from rust/
```

## A system over half a million entities

500,000 entities with a position and a velocity, and one system that adds the velocity times the frame time to the position, over 200 measured frames:

| Implementation | Mean frame | Per entity |
| --- | ---: | ---: |
| A native Bevy system, `Query<(&mut Position, &Velocity)>` | 0.700 ms | 1.40 ns |
| Rust, through the engine's chunks | 0.461 ms | 0.92 ns |
| C#, through the engine's chunks (JIT) | 0.414 ms | 0.83 ns |
| C#, through the engine's chunks (NativeAOT, as a built game is compiled) | 0.398 ms | 0.80 ns |

The C# loop allocated nothing and caused no garbage collections. A C# system reads Bevy's memory as spans and calls into the engine only once per frame, so it runs about as fast as Rust.

### The shape a system is written in

The same work in each form a C# system can take (`GeneratedSystemBenchmark`):

| Form | Mean frame | Against the hand-written |
| --- | ---: | ---: |
| Added by hand with `schedule.Add`, a loop over chunks | 0.382 ms | 1.00x |
| `[AbyssSystem]`, per entity (`ref` and `in`) | 0.432 ms | 1.13x |
| `[AbyssSystem]`, per chunk (`Span<T>`) | 0.444 ms | 1.16x |
| `[AbyssSystem]`, per entity, **without** `[MethodImpl(MethodImplOptions.AggressiveInlining)]` | 1.38 to 1.91 ms | 3.6x to 5.0x |

Without the attribute, the JIT doesn't inline the per-entity call. That's why the build warns (`ABYSS010`) when a per-entity system lacks it.

### Rust and vectorization

The same arithmetic in the same schedule and process (`NativeSystemBenchmark`):

| Body | Mean frame | Against native |
| --- | ---: | ---: |
| Native, the engine's Rust | 0.193 ms | 1.00x |
| C#, field by field, as gameplay code is written | 0.381 ms | 1.98x |
| C#, the columns read as flat runs of `float`, the native body's loop shape | 0.582 ms | 3.02x |
| C#, the flat runs vectorized by hand with `Vector<T>` | 0.229 ms | 1.19x |

Rust's compiler turns a simple loop into SIMD instructions by itself, and .NET's doesn't. Vectorized by hand, C# comes within a fifth of native. [Rust in a game](../concepts/rust.md#when-to-use-rust) says when a crate of your own is worth it.

## One system on every core

`[AbyssSystem(Parallel = true)]` splits a system's loop into slices that several threads run (see [One system on every core](systems.md#one-system-on-every-core)). The `swarm` benchmark (`SwarmBenchmark`) writes the transforms of 100,000 entities from one C# system:

| The system's loop | One thread | In slices |
| --- | ---: | ---: |
| Turning each, a quaternion built for each | 1.38 ms | 0.18 ms |
| Circling each, a sine and a cosine for each | 1.61 ms | 0.19 ms |

Neither form allocates once warm. Slices pay off over many thousands of entities with real work on each. Each slice has a cost, so it's at least 1,024 rows, and a loop over a few hundred entities is better left on one thread.

## Scheduling many systems

`Schedule.RunParallel` runs systems that touch different data at the same time, with the same result as running them in order. The editor and built games don't use it. These numbers come from schedules built to measure it, and show how ECS work behaves on many cores.

### What the numbers say

Four systems over 500,000 entities (`ScheduleBenchmark`). One writes the velocity another reads, so those two must run in order:

| | |
| --- | ---: |
| One after another | 1.082 ms |
| In parallel | 0.691 ms |
| Speedup | 1.57x |
| The two that must run in order, alone | 0.561 ms |
| What parallel reached of that floor | 81% |

A schedule can't finish faster than its longest chain of systems that must run in order, which `Schedule.CriticalPathLength` reports. Here that caps the speedup at about 1.93x. Systems like these also stream memory with little arithmetic per byte, so memory bandwidth limits them before the core count does.

### At realistic system counts

128 systems, none touching another's data (`ScheduleScalingBenchmark`):

| Each system's work | One after another | In parallel | Speedup |
| --- | ---: | ---: | ---: |
| 10,000 entities, 8 operations an element | 2.100 ms | 0.301 ms | 6.98x |
| 10,000 entities, 64 operations an element | 45.621 ms | 3.201 ms | 14.25x |
| 200 entities, 8 operations an element | 0.056 ms | 0.189 ms | **0.30x** |

Memory limits the first row, which is the realistic shape for ECS work. With more arithmetic per element, the same schedule reaches 14.25x, close to the limit of this machine's 8 performance and 12 efficiency cores.

The third row matters most. Handing a system to another thread costs about 1.5 µs, so many systems that each do almost nothing run three to five times slower in parallel.

## Many archetypes

Each set of components is its own table, and each component you add or remove makes a new set. 500,000 entities spread evenly over more and more archetypes, with one query matching all of them (`ArchetypeBenchmark`):

| Archetypes | Rows in each | Finding the chunks | First frames, per entity | Once warm, per entity |
| ---: | ---: | ---: | ---: | ---: |
| 1 | 500,000 | 0.0000 ms | 0.83 ns | 0.83 ns |
| 8 | 62,500 | 0.0001 ms | 0.89 ns | 0.87 ns |
| 64 | 7,812 | 0.0002 ms | 1.49 ns | 0.82 ns |
| 512 | 976 | 0.0018 ms | 4.71 ns | 0.84 ns |

Once warm, spreading entities thin costs nothing per entity, and finding the chunks stays negligible. A query matching one archetype of 512 took 0.0008 ms.

The first frames differ. In a chunk of half a million rows, the JIT swaps in optimized code partway through the loop. A chunk of a thousand rows waits until its method has been called often enough, so the same work runs 5.7x slower in a game's first second. A native body stays at 0.38 to 0.40 ns per entity over the same spreads, which shows the cause is compilation.

## Changing the world

Spawning 10,000 entities of two components each, every frame (`SpawnBenchmark`):

| | Per frame | Per entity |
| --- | ---: | ---: |
| Recording them into a command buffer | 0.013 ms | 1.3 ns |
| Applying the buffer | 0.761 ms | 76.1 ns |

Recording writes into memory .NET owns, and the whole buffer crosses into the engine once. The cost is Bevy inserting each entity.

Adding one component to 10,000 entities, then removing it, every frame (`RetagBenchmark`):

| | Per frame | Per entity |
| --- | ---: | ---: |
| Adding one component | 0.354 ms | 35.4 ns |
| Removing it again | 0.468 ms | 46.8 ns |

Moving an entity to another table costs less than spawning one, and more the more components it carries, since they're all copied.

## Transforms

100,000 entities, 20,000 parents with four children each (`TransformBenchmark`):

| World positions worked out | Per frame |
| --- | ---: |
| By Bevy's propagation, after the frame's systems, with nothing moved | 0.144 ms |
| By Bevy's propagation, with every transform written | 2.078 ms |
| Of which, the C# system writing them | 0.101 ms |
| By `ResolveTransforms` in the schedule, nothing moved | 1.87 ms |
| By `ResolveTransforms` in the schedule, every transform written | 2.00 ms |

Propagation skips whatever didn't move, including whole branches, so a mostly still scene costs almost nothing. `ResolveTransforms` updates world positions partway through a frame (see [The same frame's positions](transforms.md#the-same-frames-positions)). It recomputes every entity each time it runs, so add it only where a system needs it.

## What the borrow checks cost

`world.BorrowChecking` turns on a development check that refuses overlapping spans over the same column. It's off unless your code turns it on, and counts one borrow per column a query reaches, once per system run. Thirty-two empty systems over 1,000 entities, spread over a number of tables, so the frame is almost all system overhead (`BorrowCheckBenchmark`):

| Tables | Frame, checks off | Frame, checks on | Added to each system run |
| ---: | ---: | ---: | ---: |
| 1 | 0.0022 ms | 0.0029 ms | 21 ns |
| 8 | 0.0030 ms | 0.0059 ms | 90 ns |
| 64 | 0.0086 ms | 0.0171 ms | 266 ns |
| 512 | 0.0679 ms | 0.1277 ms | 1,870 ns |

The checks roughly double the cost of finding a system's chunks, which is microseconds. In a frame of real work, four systems over 500,000 entities, the difference was smaller than the frame's own variation between runs.

## One sharp edge

In code that resolves a query outside a schedule, such as a tool or a flow that uses `world.CreateQuery`, keep the per-entity loop out of the block that holds the borrow:

```csharp
using Query query = world.CreateQuery(position.Write(), velocity.Read());

void Frame()
{
    using ChunkCollection chunks = query.Resolve();   // gives the borrow back at the end of the block
    foreach (Chunk chunk in chunks)
    {
        Integrate(chunk);                              // the loop, in a method of its own
    }
}

[MethodImpl(MethodImplOptions.NoInlining)]
static void Integrate(Chunk chunk)
{
    Span<Position> positions = chunk.GetSpan<Position>(0);
    ReadOnlySpan<Velocity> velocities = chunk.GetReadOnlySpan<Velocity>(1);
    for (int i = 0; i < positions.Length; i++)
    {
        positions[i].X += velocities[i].X * (1f / 60f);
    }
}
```

A `using` becomes a `try`/`finally`, and the JIT optimizes code inside one less. With the loop inside the `using` block, the benchmark measured about 7% slower. Systems in a schedule don't need this, because the schedule calls each body as a method of its own.

## In the Scripting API

- [Schedule](../../api/abyss.core.schedule.md): `Run`, `RunParallel` and `CriticalPathLength`.
- [SystemContext](../../api/abyss.core.systemcontext.md): `ForEachChunkParallel`.
- [Query](../../api/abyss.core.query.md) and [ChunkCollection](../../api/abyss.core.chunkcollection.md): a query resolved outside a schedule.
- [World](../../api/abyss.core.world.md): `BorrowChecking`.

## See also

- [Systems and schedules](systems.md)
- [The Profiler](../editor/profiler.md)
- [Rust in a game](../concepts/rust.md)
