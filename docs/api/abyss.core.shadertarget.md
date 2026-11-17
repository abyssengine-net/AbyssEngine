# ShaderTarget

Enum in `Abyss.Core`, from `Abyss.Core`.

What a game's shaders are compiled for.

```csharp
public enum ShaderTarget : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Native` | 0 | A desktop's GPU, as a game built for Windows, macOS or Linux is drawn, and as the editor draws. |
| `WebGl2` | 1 | WebGL2, in a browser, as a game built for the web is drawn where the browser has no WebGPU. |
| `WebGpu` | 2 | WebGPU, in a browser, as a game built for the web is drawn where the browser has it. |
| `Mobile` | 3 | A phone's GPU, as a game built for Android is drawn. |
