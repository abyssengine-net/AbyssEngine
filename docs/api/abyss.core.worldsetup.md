# WorldSetup

Record in `Abyss.Core`, from `Abyss.Core`.

What a world has from the moment it is created: a window, assets, a renderer.

```csharp
public record WorldSetup
```

## Remarks

These are set at creation because a game's Rust plugins are installed last and find what is already there, as a Bevy game's plugins come after `DefaultPlugins`: a plugin checking for Bevy's clock or a renderer sees what was added before it. Nothing adds these later.

A part left `null` is one the world does not have. A world with none is headless (tests, benchmarks, a dedicated server) and pays for none of it.

## Example

```csharp
using World world = World.Create(new WorldSetup
{
    Window = new WindowSetup("Orbit", 1280, 720),
    Assets = new AssetSetup(Path.Combine(AppContext.BaseDirectory, "assets")),
    Rendering = new RenderSetup(),
});
```

## Properties

### Window

```csharp
public WindowSetup? Window { get; init; }
```

The engine's window, and the input that comes through it.

### Assets

```csharp
public AssetSetup? Assets { get; init; }
```

The asset server and the asset types. A renderer brings them too, from Bevy's default root, when this is `null`.

Available without a renderer: a dedicated server may want mesh data for collision with no GPU.

### Rendering

```csharp
public RenderSetup? Rendering { get; init; }
```

The renderer, and the camera and light it starts with. Needs [`WorldSetup.Window`](abyss.core.worldsetup.md#window), since it presents into one.

The GPU device is built asynchronously, so a host driving frames itself gets `false` from [`World.RunBevyFrame`](abyss.core.world.md#runbevyframe) for the first few; under `RunFrameLoop` the runner waits.

### Audio

```csharp
public bool Audio { get; init; }
```

Whether sound is heard: played to the platform's output, where there is one, rather than to nothing. A world with assets plays sound either way, so a test runs a game's sound silently.
