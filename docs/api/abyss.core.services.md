# Services

Class in `Abyss.Core`, from `Abyss.Core`.

The objects a game keeps that are no data of the ECS's — a web client, a save system, a store's SDK — one of each type, found by the type: [`World.Services`](abyss.core.world.md#services).

```csharp
public sealed class Services
```

## Remarks

**Beside the ECS, not in it.** A component or a resource is plain data the engine keeps in its own memory; an `HttpClient` is an object .NET keeps, with a lifetime and threads of its own. A plugin adds what it makes as it is built, and any code finds it after — another plugin's, a flow, a system through [`SystemContext.Services`](abyss.core.systemcontext.md#services).

**A system may run beside others**, so what systems use from here has to be safe to use from several threads at once, as an `HttpClient` is. Adding and finding are.

**What a game adds goes when it stops** in the editor: Stop takes away what was added since Play, disposing what is disposable, as it puts the world back.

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
