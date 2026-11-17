# NavMeshAvoidance2D

Enum in `Abyss.Navigation`, from `Abyss.Navigation`.

How well a [`NavMeshAgent2D`](abyss.navigation.navmeshagent2d.md) steers around other agents and moving obstacles: better costs more.

```csharp
public enum NavMeshAvoidance2D
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `None` | 0 | Not at all: it walks through them. |
| `Low` | 1 | A little. |
| `Medium` | 2 | Middling. |
| `Good` | 3 | Well. |
| `High` | 4 | Best, at the most cost. |
