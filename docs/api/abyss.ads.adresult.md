# AdResult

Record in `Abyss.Ads`, from `Abyss.Ads`.

How an [`Ads.Show`](abyss.ads.ads.md#show) ended.

```csharp
public record AdResult
```

## Constructors

### AdResult

```csharp
public AdResult(AdOutcome Outcome, AdFailure? Failure = null)
```

How an [`Ads.Show`](abyss.ads.ads.md#show) ended.

**Parameters**

- `Outcome`: How it ended.
- `Failure`: Why it couldn't be shown, where it failed.

## Properties

### Outcome

```csharp
public AdOutcome Outcome { get; init; }
```

How it ended.

### Failure

```csharp
public AdFailure? Failure { get; init; }
```

Why it couldn't be shown, where it failed.

### Rewarded

```csharp
public bool Rewarded { get; }
```

Whether a rewarded ad was watched far enough to earn its reward: what to give it by.
