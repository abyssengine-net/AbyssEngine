# ScenePace

Enum in `Abyss.Core`, from `Abyss.Core`.

How a scene comes in once all of it is built, and how it goes when it is unloaded: in one frame, or over several.

```csharp
public enum ScenePace
```

## Remarks

Showing a scene touches each entity once, as switching each on would, about a millisecond per ten thousand on a fast machine; hiding costs a little less. All at once suits most scenes; one big enough to be felt can come and go over several frames.

## Values

| Name | Value | Description |
| --- | --- | --- |
| `AtOnce` | 0 | In one frame. Loaded, nothing of it is seen before and all of it after; unloaded, all of it is hidden at once, and then despawned a slice at a time. |
| `Gradual` | 1 | Over several frames, as many entities a frame as the loader's budget allows: for a scene big enough to be felt, behind a loading screen or out of view. Loaded, it comes in in file order, never a child before its parent, and is loading until all of it is shown. Unloaded, nothing is hidden first: it is despawned from the end, children first, and what remains is still seen until it goes. To hide it at once, set `Visibility` to `Hidden` on its root entities and let it go gradually behind that. |
