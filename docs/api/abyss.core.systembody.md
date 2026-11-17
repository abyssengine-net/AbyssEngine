# SystemBody

Delegate in `Abyss.Core`, from `Abyss.Core`.

The body of a system: a `static` lambda or method group, so the schedule allocates nothing per frame.

```csharp
public delegate void SystemBody(SystemContext context);
```

**Parameters**

- `context`
