# AddOnDownloadState

Enum in `Abyss.Core`, from `Abyss.Core`.

What a download of an add-on is doing.

```csharp
public enum AddOnDownloadState
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Downloading` | 0 | Its bytes are arriving. |
| `Checking` | 1 | All of it arrived, and its length and SHA-256 are being checked. |
| `Attached` | 2 | It is the add-on its list names, and attached: what is in it is found from now on. |
| `Failed` | 3 | It stopped, and [`AddOnDownload.Problem`](abyss.core.addondownload.md#problem) says why; what arrived is kept for the next download to go on from. |
| `Cancelled` | 4 | The game canceled it; what arrived is kept for the next download to go on from. |
