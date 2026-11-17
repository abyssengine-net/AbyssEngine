# AddOnDownload

Class in `Abyss.Core`, from `Abyss.Core`.

A download of an add-on from the game's content address into the player's folder ([`PackAccess.Download`](abyss.core.packaccess.md#download)): how far it has got, read each frame, and awaited, which ends once it is attached, has failed or was canceled. A group's add-on with string tables comes with its strings in the language in use, an add-on of their own: one download of both, its size and progress theirs together, attached once both are.

```csharp
public sealed class AddOnDownload
```

## Example

```csharp
AddOnDownload bonus = flow.Packs.Download(addOn);
bar.Value = bonus.Progress;
if (await bonus == AddOnDownloadState.Attached) { ... }
```

## Properties

### AddOn

```csharp
public AddOn AddOn { get; }
```

The add-on, as its list names it.

### State

```csharp
public AddOnDownloadState State { get; }
```

What it is doing: downloading while a part is, then checking.

### Received

```csharp
public long Received { get; }
```

How many of its bytes are on the computer, what an earlier download left included.

### Size

```csharp
public long Size { get; }
```

How many bytes it is, as its list says: with its strings, theirs too.

### Progress

```csharp
public float Progress { get; }
```

How far it has got, from 0 to 1.

### Problem

```csharp
public string? Problem { get; }
```

Why it failed; null while it has not.

### IsDone

```csharp
public bool IsDone { get; }
```

Whether it has ended: attached, failed or canceled.

### Ended

```csharp
public Task<AddOnDownloadState> Ended { get; }
```

What it ends as, once it has.

## Methods

### Cancel

```csharp
public void Cancel()
```

Stops it; what arrived is kept for the next download of the add-on to go on from.

### GetAwaiter

```csharp
public TaskAwaiter<AddOnDownloadState> GetAwaiter()
```

Waits for it to end, and gives what it ended as.
