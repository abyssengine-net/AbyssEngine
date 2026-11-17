# EntityKind

Enum in `Abyss.Core`, from `Abyss.Core`.

What sort of entity an [`EntityRow`](abyss.core.entityrow.md) describes, by the markers Bevy and the engine put on their own entities.

```csharp
public enum EntityKind : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Ordinary` | 0 | An ordinary entity: something a game or an editor put in the world. |
| `Engine` | 1 | The engine's machinery, not a thing in the world: a resource (in Bevy, a component on an entity), a one-shot system, an observer, a window, or a camera made to draw an interface. |
| `Scene` | 2 | A scene, standing for everything in it. See [`World.CreateScene`](abyss.core.world.md#createscene-1). |
| `Loading` | 4 | In a scene that is loading or unloading: left out of every query until the scene is shown ([`World.SetSceneLoading`](abyss.core.world.md#setsceneloading)). A flag beside the others. |
| `Ui` | 8 | Part of a UI document shown, which the hierarchy leaves out. A flag beside the others. |
| `Draft` | 16 | An element of a UI document being edited: left out of every query, and listed only while its document is open ([`World.SetSceneDraft`](abyss.core.world.md#setscenedraft)). A flag beside the others. |
