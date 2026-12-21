# AdFailure

Record in `Abyss.Ads`, from `Abyss.Ads`.

Why an ad couldn't be loaded or shown.

```csharp
public record AdFailure
```

## Constructors

### AdFailure

```csharp
public AdFailure(AdError Error, string Message)
```

Why an ad couldn't be loaded or shown.

**Parameters**

- `Error`: What kind of failure it was.
- `Message`: What happened, for the log rather than the player: in English, as the network said it.

## Properties

### Error

```csharp
public AdError Error { get; init; }
```

What kind of failure it was.

### Message

```csharp
public string Message { get; init; }
```

What happened, for the log rather than the player: in English, as the network said it.

## Methods

### ToString

```csharp
public override string ToString()
```

The kind and what happened.
