# NativeBody

Record struct in `Abyss.Core`, from `Abyss.Core`.

A body of engine work written in Rust that a [`Schedule`](abyss.core.schedule.md) runs as a system alongside C\# ones.

```csharp
public readonly record struct NativeBody
```

## Remarks

Hot per-frame work (propagation, physics, culling) belongs in Rust, but a separate schedule before or after the C\# one would serialize against it entirely or need a second overlap rule, since a frame is one dependency graph. So a native system is an ordinary schedule member, with the same terms, registry and conflict analysis; only the body differs. It receives what a C\# system does, its resolved chunks and the delta time, and no world handle, so it touches nothing shared and runs on a worker thread without a lock.

## Properties

### Integrate

```csharp
public static NativeBody Integrate { get; }
```

The engine's reference body: `a += b * deltaTime` over two three-`float` columns.

The benchmarks' workload, kept so the native and managed paths compare under the same chunks, schedule and frame.

## Methods

### Lookup

```csharp
public static NativeBody Lookup(string name)
```

Finds a registered native body by name.

**Parameters**

- `name`

**Exceptions**

- `AbyssException`: Nothing is registered under that name.
