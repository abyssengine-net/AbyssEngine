# Services

Class in `Abyss.Core`, from `Abyss.Core`.

The objects a game keeps that are not ECS data (a web client, a save system, a store's SDK), one per type, found by type: [`World.Services`](abyss.core.world.md#services).

```csharp
public sealed class Services
```

## Remarks

They live beside the ECS, not in it: a component or resource is plain data in the engine's memory, while an `HttpClient` is a .NET object with its own lifetime and threads. A plugin adds what it makes while it is built, and any code finds it afterward: another plugin, a flow, or a system through [`SystemContext.Services`](abyss.core.systemcontext.md#services).

Systems may run in parallel, so anything they use from here must be thread-safe, as `HttpClient` is; adding and finding are. In the editor, Stop removes what was added since Play, disposing what is disposable, as it restores the world.

## Properties

### Count

```csharp
public int Count { get; }
```

How many there are.

## Methods

### Add\<T\>

```csharp
public void Add<T>(T service) where T : class
```

Adds a service, found from now on by `T`.

**Type parameters**

- `T`

**Parameters**

- `service`

**Exceptions**

- `InvalidOperationException`: There is one of that type already.

### Get\<T\>

```csharp
public T Get<T>() where T : class
```

The service of a type.

**Type parameters**

- `T`

**Exceptions**

- `InvalidOperationException`: There is none of that type.

### TryGet\<T\>

```csharp
public bool TryGet<T>(out T? service) where T : class
```

The service of a type, if there is one.

**Type parameters**

- `T`

**Parameters**

- `service`

### Remove\<T\>

```csharp
public bool Remove<T>() where T : class
```

Takes away the service of a type, if there is one; disposing it is the caller's.

**Type parameters**

- `T`

**Returns** Whether there was one.

### Mark

```csharp
public long Mark()
```

Where the list is now, to go back to: what Play keeps for Stop, and what runs a game calls.

### RollBack

```csharp
public void RollBack(long mark)
```

Takes away what was added since `mark`, the last first, disposing what is disposable: what Stop does.

**Parameters**

- `mark`
