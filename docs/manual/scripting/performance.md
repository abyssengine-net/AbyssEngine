# Performance

This page lists the engine's benchmark results and what they mean for your systems. To time your own game's systems, use the [Profiler](../editor/profiler.md).

## How the numbers were measured

The C# benchmarks are in `dotnet/bench/Abyss.Bench` in the engine's source, and the native baselines in `rust/crates/abyss-bench`. They ran from release builds on Windows 10 x64 with an Intel Core i7-14700K (8 performance and 12 efficiency cores, 28 hardware threads), with .NET's JIT unless a row says otherwise. Your machine will give other numbers. To run them yourself:

```shell
dotnet run -c Release --project dotnet/bench/Abyss.Bench            # every C# benchmark
dotnet run -c Release --project dotnet/bench/Abyss.Bench -- swarm   # the swarm alone
dotnet run -c Release --project dotnet/bench/Abyss.Bench -- calls   # one call into the engine
cargo run --release -p abyss-bench                                  # the native baselines, from rust/
```

## A system over half a million entities

One system adds a velocity times the frame time to the position of 500,000 entities:

| Implementation | Mean frame | Per entity |
| --- | ---: | ---: |
| A native Bevy system, `Query<(&mut Position, &Velocity)>` | 0.700 ms | 1.40 ns |
| Rust, through the engine's chunks | 0.461 ms | 0.92 ns |
| C#, through the engine's chunks (JIT) | 0.414 ms | 0.83 ns |
| C#, through the engine's chunks (NativeAOT, as a built game is compiled) | 0.398 ms | 0.80 ns |

A C# system reads Bevy's memory as spans and calls into the engine once per frame, so it runs about as fast as Rust. The loop allocated nothing.

A generated `[AbyssSystem]` took 13 to 16% longer than the same loop added by hand with `schedule.Add`. Without `[MethodImpl(MethodImplOptions.AggressiveInlining)]`, a per-entity one took 3.6 to 5 times as long, because the JIT doesn't inline the call. That's why the build warns (`ABYSS010`).

Native Rust ran the same arithmetic about twice as fast as C# written field by field. Vectorized by hand with `Vector<T>`, C# came within a fifth of native, since Rust's compiler vectorizes a simple loop by itself and .NET's doesn't. [Rust in a game](../concepts/rust.md#when-to-use-rust) says when a crate of your own is worth it.

## One call into the engine

A call such as `world.ParentOf(entity)` or `world.WorldToScreen(camera, point)` goes from C# into the engine's native code. The `calls` benchmark times one:

| One call | JIT | NativeAOT |
| --- | ---: | ---: |
| A native function that only returns | 1.66 ns | 3.71 ns |
| An engine call: the world's version | 3.82 ns | 6.33 ns |
| The same call, as the engine makes it | 3.64 ns | 4.41 ns |
| Another entity's component: `world.TryRead<Position>` | 11.55 ns | 13.02 ns |

Most of the difference is .NET's GC transition, which lets a garbage collection run while native code does. The engine skips it for the short calls games make often: each system's query and resources every frame, another entity's component read or written (`TryRead`, `Write`), an entity's name, parent, children and lists, a camera's screen and world points, Trail and Line points, blend shapes, and an animator's state. The rest of a call is the engine checking the world and catching its own failures, so that one becomes an exception in C#.

At about 4 ns a call, 10,000 calls in a frame cost 0.04 ms. A call that returns a string or an array, such as `EntityName` or `ChildrenOf`, also allocates it. A system reads its own entities through its chunks, with no call at all.

## One system on every core

`[AbyssSystem(Parallel = true)]` splits a system's loop into slices that several threads run (see [One system on every core](systems.md#one-system-on-every-core)). The `swarm` benchmark writes the transforms of 100,000 entities from one C# system, turning or circling each. That took 1.38 to 1.61 ms on one thread, and 0.18 to 0.19 ms in slices.

Slices pay off over many thousands of entities with real work on each. Leave a loop over a few hundred entities on one thread.

## Scheduling many systems

`Schedule.RunParallel` runs systems that touch different data at the same time. The editor and built games don't use it. These numbers come from schedules of 128 systems, none touching another's data:

| Each system's work | One after another | In parallel | Speedup |
| --- | ---: | ---: | ---: |
| 10,000 entities, 8 operations an element | 2.100 ms | 0.301 ms | 6.98x |
| 10,000 entities, 64 operations an element | 45.621 ms | 3.201 ms | 14.25x |
| 200 entities, 8 operations an element | 0.056 ms | 0.189 ms | **0.30x** |

Memory bandwidth limits the first row, which is the usual shape of ECS work. A schedule also can't finish faster than its longest chain of systems that must run in order, which `Schedule.CriticalPathLength` reports. Handing a system to another thread costs about 1.5 µs, so many systems that each do almost nothing run three to five times slower in parallel.

## Many archetypes

Each set of components is its own table. Spread over 1 to 512 archetypes, 500,000 entities cost the same per entity once warm, and finding the chunks stayed under 0.002 ms. In the first frames, the JIT hasn't yet optimized a method that runs over small chunks, so with 512 archetypes the same work ran 5.7x slower in a game's first second.

## Changing the world

Recording 10,000 spawns of two components each into a command buffer took 0.013 ms a frame, and applying them 0.761 ms, most of it Bevy inserting each entity. Adding one component to 10,000 entities took 0.354 ms, and removing it 0.468 ms. Moving an entity to another table costs more the more components it carries.

## Transforms

100,000 entities, 20,000 parents with four children each:

| World positions worked out | Per frame |
| --- | ---: |
| By Bevy's propagation, with nothing moved | 0.144 ms |
| By Bevy's propagation, with every transform written | 2.078 ms |
| By `ResolveTransforms` in the schedule, nothing moved | 1.87 ms |

Propagation skips whatever didn't move, so a mostly still scene costs almost nothing. `ResolveTransforms` (see [The same frame's positions](transforms.md#the-same-frames-positions)) recomputes every entity each time it runs, so add it only where a system needs it.

## What the borrow checks cost

`world.BorrowChecking` turns on a development check that refuses overlapping spans over the same column. It's off unless your code turns it on. It adds from 21 ns to each system run over one table to 1.9 µs over 512 tables. In a frame of real work, the difference was smaller than the frame's own variation between runs.

## One sharp edge

In code that resolves a query outside a schedule, such as a flow that uses `world.CreateQuery`, keep the per-entity loop out of the block that holds the borrow. Put it in a method of its own:

```csharp
using ChunkCollection chunks = query.Resolve();   // gives the borrow back at the end of the block
foreach (Chunk chunk in chunks)
{
    Integrate(chunk);   // the loop, in a [MethodImpl(MethodImplOptions.NoInlining)] method
}
```

The JIT optimizes code inside a `using` less, and the loop inside it measured about 7% slower. Systems in a schedule don't need this.

## In the Scripting API

- [Schedule](../../api/abyss.core.schedule.md): `Run`, `RunParallel` and `CriticalPathLength`.
- [SystemContext](../../api/abyss.core.systemcontext.md): `ForEachChunkParallel`.
- [Query](../../api/abyss.core.query.md) and [ChunkCollection](../../api/abyss.core.chunkcollection.md): a query resolved outside a schedule.
- [World](../../api/abyss.core.world.md): `BorrowChecking`.

## See also

- [Systems and schedules](systems.md)
- [The Profiler](../editor/profiler.md)
- [Rust in a game](../concepts/rust.md)
