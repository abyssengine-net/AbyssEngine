# Abyss Engine

A game engine built on [Bevy](https://bevyengine.org), with gameplay written in C#.

C# systems run directly on Bevy's component storage. There's no call into Rust per entity and no garbage collection during a frame. The editor has a Scene view, Hierarchy, Inspector and prefabs, plus tools for sprites, tilemaps, physics, navigation, animation, audio, UI and particles. Games build for Windows, macOS, Linux, the web, Android and iOS.

The manual is at [abyssengine.net/docs](https://abyssengine.net/docs). Its source is in [`docs/`](docs/README.md).

<img width="1503" height="825" alt="bandicam 2026-11-30 11-56-15-509" src="https://github.com/user-attachments/assets/03629e18-ddc5-4dd7-a88a-8b62233e9107" />


## Get started

1. Download the Abyss Hub from [abyssengine.net/download](https://abyssengine.net/download) and install an engine version.
2. Click **New Project**, pick **3D Game** or **2D Game**, and name your game.
3. When the editor opens, press **Play** (Ctrl+P).

For details, see [Your first project](docs/manual/getting-started/first-project.md). To build a small game in about 30 minutes, follow [Your first 3D game](docs/tutorials/first-3d-game.md).

## Example

A component holds data. A system runs on every entity that has it:

```csharp
[AbyssComponent]
public partial struct Mover
{
    public float Speed = 2f;   // shown in the Inspector, saved with the scene
}

public static partial class Moving
{
    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Move(ref Transform transform, in Mover mover, in SystemContext context) =>
        transform.TranslationX += mover.Speed * context.DeltaTime;
}
```

See [Entities, components and systems](docs/manual/concepts/ecs.md) and [C# in a game](docs/manual/concepts/csharp.md). Coming from another engine? Start with the [tutorials](docs/tutorials/index.md).

## Manual

| Section | Topics |
| :--- | :--- |
| [Getting started](docs/manual/getting-started/install.md) | The Hub, your first project, the editor, building a game |
| [Concepts](docs/manual/concepts/ecs.md) | ECS, scenes and prefabs, assets, C# and Rust |
| [The editor](docs/manual/editor/hierarchy.md) | Hierarchy, Inspector, Scene view, Project panel, Game view, Profiler |
| [Scripting](docs/manual/scripting/systems.md) | Systems, transforms, layers, game lifecycle, preferences, performance |
| [Graphics](docs/manual/graphics/cameras.md) | Cameras, lights, meshes, materials, textures, models, shaders |
| [2D](docs/manual/2d/sprites.md) | Sprites, tilemaps, 2D lights, 2D cameras |
| [Animation](docs/manual/animation/clips.md) and [Audio](docs/manual/audio/sources.md) | Clips, the Animator, audio sources, buses and effects |
| [UI](docs/manual/ui/documents.md) and [Input](docs/manual/input/actions.md) | UI documents, style sheets, UI from code, input actions, devices |
| [Effects](docs/manual/effects/particle-emitter.md) | Particles, trails, lines, force fields |
| [Physics 2D](docs/manual/physics-2d/bodies.md), [Physics 3D](docs/manual/physics-3d/bodies.md), [Navigation](docs/manual/navigation/navmeshes.md), [Purchases](docs/manual/purchases/purchases.md) | The official packages |
| [Packages](docs/manual/packages/using.md) and [the web](docs/manual/web/javascript.md) | Using and making packages, web builds |
| [Scripting API](https://abyssengine.net/docs/api) | Every public type in the engine and the official packages |

## Versions

Versions have three numbers: major.minor.patch. From the first public release on:

| Version | Contains | API |
| :--- | :--- | :--- |
| Patch, 1.4.2 to 1.4.3 | Bug fixes | No changes |
| Minor, 1.4 to 1.5 | New features and bug fixes | Additions only. A game that builds on 1.4 builds on any later 1.x. |
| Major, 1.x to 2.0 | Breaking changes | May break. A migration tool updates your code. |

See the [roadmap](ROADMAP.md) for what's next.

## How it works

Bevy stores components in tables, one per archetype. For each table a query matches, Abyss gives C# a pointer to each component's column and a row count. A query crosses from Rust to C# once per table, and C# then loops over a `Span<T>` that points into Bevy's memory. Components written in C# are registered with Bevy at runtime by name and memory layout.

500,000 entities running `position += velocity * dt`, averaged over 200 frames:

| Implementation | Mean frame | Per entity |
| :--- | ---: | ---: |
| Native Bevy system | 0.700 ms | 1.40 ns |
| Rust through Abyss chunks | 0.461 ms | 0.92 ns |
| C# through Abyss chunks (JIT) | 0.414 ms | 0.83 ns |
| C# through Abyss chunks (NativeAOT) | 0.398 ms | 0.80 ns |

No memory was allocated and no garbage collection ran during the measured frames. See [Performance](docs/manual/scripting/performance.md) for more.

## Build from source

You need **rustup** and the **.NET 10 SDK**. The engine pins its Rust release in `rust/rust-toolchain.toml`, which rustup installs the first time it builds, and its .NET SDK in `global.json`. On Windows, you also need the MSVC toolchain. The .NET build runs `cargo` for you:

```sh
cd dotnet
dotnet build Abyss.slnx
dotnet test Abyss.slnx
dotnet run --project src/Abyss.Editor.App -- --project samples/Abyss.Orbit
```

To check formatting, run clippy and run all tests in one command:

```powershell
./tools/build.ps1            # build and test
./tools/build.ps1 -Bench     # also a release build and the full benchmark
```

- **Linux tests on another OS**: `./tools/test-linux.ps1` builds the engine and runs its tests in a Linux Docker container. Use `-Project` and `-Filter` to run fewer tests. The editor on Linux needs glibc 2.34 or later.
- **Benchmarks**: in `rust/`, `cargo run --release -p abyss-bench` runs the native baselines. In `dotnet/`, `dotnet run --project bench/Abyss.Bench -c Release` runs the C# side and fails if it allocates or gets a wrong result.
- **NativeAOT**: in `dotnet/`, run `dotnet publish bench/Abyss.Bench -c Release -r win-x64`. On Windows, `vswhere.exe` must be on `PATH`. A Developer Command Prompt has it.
- **The SDK**: a Release build of the editor also packs the engine as an MSBuild SDK, `AbyssEngine.Sdk`. Games reference it in their project file. See [The engine's SDK](docs/manual/getting-started/build.md#the-engines-sdk).
- **Releases**: GitHub Actions build the editor and SDK for Windows, Linux and macOS (`build.yml`, `release-editor.yml`). When a package version changes on `main`, `packages.yml` publishes it to the Abyss registry. A run that fails only because GitHub dropped a job for want of a runner, as its scarce macOS runners do, is run again by `rerun-dropped.yml`.

## Repository layout

| Path | Contents |
| :--- | :--- |
| [`rust/crates/abyss-core/`](rust/crates/abyss-core/) | The engine: Bevy setup, component registration, chunks and the engine's systems |
| [`rust/crates/abyss-ffi/`](rust/crates/abyss-ffi/) | The C ABI that C# calls |
| [`rust/crates/abyss-bench/`](rust/crates/abyss-bench/) | Native baselines for the benchmarks |
| [`dotnet/src/Abyss.Core/`](dotnet/src/Abyss.Core/) | The C# API games use: `World`, `Schedule`, `Chunk` and more |
| [`dotnet/src/Abyss.Native/`](dotnet/src/Abyss.Native/) | Bindings to the C ABI. Also builds the Rust crates. |
| [`dotnet/src/Abyss.Tooling/`](dotnet/src/Abyss.Tooling/) | What the editor and a build do that a game never does: the package registry, the pack writer, a Windows executable's resources |
| [`dotnet/src/Abyss.SourceGenerators/`](dotnet/src/Abyss.SourceGenerators/) | The generators behind `[AbyssComponent]`, `[AbyssSystem]` and others, and their analyzers |
| [`dotnet/src/Abyss.Editor.App/`](dotnet/src/Abyss.Editor.App/) | The editor program and its panels |
| [`dotnet/src/Abyss.Editor.ViewModels/`](dotnet/src/Abyss.Editor.ViewModels/) | The editor's logic, without UI code, so it can be tested |
| [`dotnet/src/Abyss.Editor.Gui/`](dotnet/src/Abyss.Editor.Gui/) | Dear ImGui for the editor |
| [`dotnet/sdk/`](dotnet/sdk/) | The MSBuild SDK, `AbyssEngine.Sdk` |
| [`dotnet/samples/`](dotnet/samples/) | Sample games, such as `Abyss.Orbit` |
| [`packages/`](packages/) | The official packages: Physics 2D, Physics 3D and Navigation |
| [`templates/`](templates/) | The 3D and 2D templates the Hub creates projects from |
| [`docs/`](docs/README.md) | The manual, tutorials and Scripting API reference |

## License

© Null Software LLC, 2026.

Abyss Engine is licensed under [MIT](LICENSE-MIT) or [Apache-2.0](LICENSE-APACHE), at your option, like Bevy and most Rust projects.

Abyss uses Bevy as an unmodified dependency from crates.io. This repository includes the unmodified source of Box2D (MIT), Jolt Physics (MIT), Recast & Detour (zlib), ARM's ASTC encoder (Apache-2.0), and [Dear ImGui](https://github.com/ocornut/imgui) with [cimgui](https://github.com/cimgui/cimgui) (MIT), which the editor draws with. The editor also uses [Roslyn](https://github.com/dotnet/roslyn) (MIT), the Roboto font (SIL Open Font License 1.1) and [Phosphor](https://phosphoricons.com) icons (MIT). Font and icon licenses are in `assets/fonts`. See [`CREDITS.md`](CREDITS.md) for all third-party licenses.
