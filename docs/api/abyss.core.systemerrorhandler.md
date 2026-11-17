# SystemErrorHandler

Delegate in `Abyss.Core`, from `Abyss.Core`.

Called when a system fails. See [`Schedule.SystemFailed`](abyss.core.schedule.md#systemfailed).

```csharp
public delegate void SystemErrorHandler(SystemFailure failure);
```

**Parameters**

- `failure`
