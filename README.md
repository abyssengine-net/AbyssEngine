# AbyssEngine

> A game engine with a Rust core and C# gameplay code, where the two share memory instead of
> talking through it.

AbyssEngine builds on [Bevy](https://bevyengine.org). A game's systems are written in C# and work
directly on Bevy's component storage, so there is no per-entity call across languages, no
marshalling, and no garbage to collect in the frame loop. It comes with an editor, drawn with Dear
ImGui: a Scene view, a Hierarchy and an Inspector, prefabs and variants, and the tools a game needs,
from sprites, tilemaps and 2D lights to physics, navigation, animation, audio, UI and effects. Games
build for Windows, macOS, Linux and the web.

**The manual is at [abyssengine.net/docs](https://abyssengine.net/docs).** It is written in this
repository's [`docs/`](docs/README.md) folder, beside the code it describes.

## Get started

1. Download the Abyss Hub from [abyssengine.net/download](https://abyssengine.net/download), and
   install an engine version from it.
2. In the Hub, click **New Project**, pick the **3D Game** or **2D Game** template, and name your game.
3. The editor opens on your game's first scene. Press **Play** (Ctrl+P).

[Install the Hub](docs/manual/getting-started/install.md) and
[Your first project](docs/manual/getting-started/first-project.md) walk through each step, and
[A first 3D game](docs/tutorials/first-3d-game.md) builds a small game in half an hour.

## A taste of the code

A component holds data, and a system runs over every entity that has it:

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

[Entities, components and systems](docs/manual/concepts/ecs.md) and
[C# in a game](docs/manual/concepts/csharp.md) explain how it fits together. Coming from another
engine? Start with the [tutorials](docs/tutorials/index.md).

## The manual

| Section | What it covers |
| :--- | :--- |
| [Getting started](docs/manual/getting-started/install.md) | The Hub, your first project, the editor's windows, building a game |
| [Concepts](docs/manual/concepts/ecs.md) | Entities, components and systems; scenes and prefabs; assets and addresses; C# and Rust in a game |
| [The editor](docs/manual/editor/hierarchy.md) | The Hierarchy, Inspector, Scene view, Project panel, Game view and Profiler |
| [Scripting](docs/manual/scripting/systems.md) | Systems and schedules, transforms, layers, flows and services, preferences, performance |
| [Graphics](docs/manual/graphics/cameras.md) | Cameras, lights, meshes and materials, textures, models, shaders, the window |
| [2D](docs/manual/2d/sprites.md) | Sprites, tilemaps, 2D lights, 2D cameras |
| [Animation](docs/manual/animation/clips.md) and [Audio](docs/manual/audio/sources.md) | Clips and the Animator; sounds, sources, buses and effects |
| [UI](docs/manual/ui/documents.md) and [Input](docs/manual/input/actions.md) | UI documents, style sheets and UI from code; input actions and devices |
| [Effects](docs/manual/effects/particle-emitter.md) | Particle Emitter, Trail, Line and Particle Force Field |
| [Physics 2D](docs/manual/physics-2d/bodies.md), [Physics 3D](docs/manual/physics-3d/bodies.md), [Navigation](docs/manual/navigation/navmeshes.md) | The official packages |
| [Packages](docs/manual/packages/using.md) and [the web](docs/manual/web/javascript.md) | Using and making packages; a web game and its page |
| [Scripting API](https://abyssengine.net/docs/api) | Every public type of the engine and the official packages, made from their code |

## Versions

An engine version has three numbers: major, minor and patch. From the first public release on,
each kind of version promises this about the API, every public type and member the Scripting API
lists:

| Version | What it brings | The API |
| :--- | :--- | :--- |
| Patch, 1.4.2 to 1.4.3 | Bug fixes | Unchanged |
| Minor, 1.4 to 1.5 | New features and bug fixes | Only added to: a game that builds on 1.4 builds on every later 1.x |
| Major, 1.x to 2.0 | Anything, breaking changes among it | May break, and every break comes with a migration tool that moves a game's code across |

## How it works

Bevy stores components in a table per archetype, contiguous within each table. A query resolves to
a set of contiguous regions, one per matching table, which AbyssEngine calls **chunks**, and hands
C# a base pointer per component and a row count. So crossing the language boundary costs once per
archetype, not once per entity: everything after that is a loop over a `Span<T>` that points
straight at Bevy's memory. Components declared in C# are registered with Bevy at runtime by name
and layout, which is what makes C#-authored components possible at all.

500,000 entities, `position += velocity * dt`, 200 measured frames:

| Implementation | Mean frame | Per entity |
| :--- | ---: | ---: |
| Native Bevy system | 0.700 ms | 1.40 ns |
| Rust via AbyssEngine chunks | 0.461 ms | 0.92 ns |
| C# via AbyssEngine chunks (JIT) | 0.414 ms | 0.83 ns |
| C# via AbyssEngine chunks (NativeAOT) | 0.398 ms | 0.80 ns |

0 bytes allocated and 0 garbage collections across the measured window.
[Performance](docs/manual/scripting/performance.md) has the rest of the measurements.

## Building the engine from source

Requires **Rust 1.90+** and the **.NET 10 SDK**. On Windows you also need the MSVC toolchain, which
both Rust and NativeAOT link through. The .NET build runs `cargo` itself:

```sh
cd dotnet
dotnet build Abyss.slnx
dotnet test Abyss.slnx
dotnet run --project src/Abyss.Editor.App -- --project samples/Abyss.Orbit
```

Or run everything, formatting, clippy and both test suites, in one command:

```powershell
./tools/build.ps1            # build and test
./tools/build.ps1 -Bench     # release build, plus the full measurement
```

- **Linux, from a computer without it**: `./tools/test-linux.ps1` builds the engine and runs its
  Rust and C# tests on Linux x64 in a Docker container (Debian 13, Mesa's software Vulkan, Xvfb).
  `-Project` and `-Filter` narrow it to one test project or some of its tests. The editor on Linux
  needs glibc 2.38 or later.
- **Benchmarks**: `cargo run --release -p abyss-bench` in `rust/` for the native baselines, and
  `dotnet run --project bench/Abyss.Bench -c Release` in `dotnet/`, which fails if it allocates or
  its results are wrong.
- **NativeAOT**: `dotnet publish bench/Abyss.Bench -c Release -r win-x64` in `dotnet/`. On Windows,
  `vswhere.exe` must be on `PATH` (a Developer Command Prompt has it), or the link step fails.
- **The SDK**: a Release build of the editor packs the engine as an MSBuild SDK, `AbyssEngine.Sdk`,
  which a game names in its project, `<Project Sdk="AbyssEngine.Sdk/0.1.4" />`; `dotnet pack sdk -c
  Release` packs it by hand. [Build and run your game](docs/manual/getting-started/build.md#the-engines-sdk)
  explains where it goes.
- **Releases**: GitHub Actions build the editor and the SDK for Windows, Linux and macOS
  (`.github/workflows/build.yml` and `release-editor.yml`), and publish the engine's own packages,
  `packages/`, to the Abyss registry whenever a version is raised on `main` (`packages.yml`).

## Repository layout

| Path | What it is |
| :--- | :--- |
| [`rust/crates/abyss-core/`](rust/crates/abyss-core/) | The engine: Bevy, component registration, chunks, and every system the engine runs |
| [`rust/crates/abyss-ffi/`](rust/crates/abyss-ffi/) | The C ABI: handles, validation, panic containment |
| [`rust/crates/abyss-bench/`](rust/crates/abyss-bench/) | Native baselines to measure the C# numbers against |
| [`dotnet/src/Abyss.Core/`](dotnet/src/Abyss.Core/) | The C# API a game is written against: `World`, `Schedule`, `Chunk` and the rest |
| [`dotnet/src/Abyss.Native/`](dotnet/src/Abyss.Native/) | `LibraryImport` bindings; also builds the Rust crate through MSBuild |
| [`dotnet/src/Abyss.SourceGenerators/`](dotnet/src/Abyss.SourceGenerators/) | The generators behind `[AbyssComponent]`, `[AbyssSystem]` and the rest, and their diagnostics |
| [`dotnet/src/Abyss.Editor.App/`](dotnet/src/Abyss.Editor.App/) | The editor: an engine that draws its own interface |
| [`dotnet/src/Abyss.Editor.ViewModels/`](dotnet/src/Abyss.Editor.ViewModels/) | The editor's panels as behavior, with no toolkit in them, so they can be tested |
| [`dotnet/src/Abyss.Editor.Gui/`](dotnet/src/Abyss.Editor.Gui/) | Dear ImGui bound to the engine |
| [`dotnet/sdk/`](dotnet/sdk/) | The engine as an MSBuild SDK, `AbyssEngine.Sdk` |
| [`dotnet/samples/`](dotnet/samples/) | Sample games, among them `Abyss.Orbit`, in the shape the editor opens |
| [`packages/`](packages/) | The engine's own packages: Physics 2D, Physics 3D and Navigation |
| [`templates/`](templates/) | The 3D and 2D templates the Hub makes new games from |
| [`docs/`](docs/README.md) | The manual, the tutorials and the Scripting API reference |

## License

© Null Software LLC, 2026. AbyssEngine is made by Null Software (Null Software LLC), whom every
assembly of the engine, the editor's executable and the SDK's package name as its company and
authors, and the Rust crates as their authors.

Dual-licensed under [MIT](LICENSE-MIT) or [Apache-2.0](LICENSE-APACHE), at your option: the same
arrangement Bevy and most of the Rust ecosystem use, so code and contributors can move between
projects freely.

AbyssEngine depends on Bevy as an unmodified crates.io dependency; it is not a fork, and no Bevy
source is vendored here. The source of four libraries is: Box2D's (MIT) for Physics 2D, Jolt
Physics' (MIT) for Physics 3D, Recast & Detour's (zlib) for Navigation, and ARM's ASTC encoder
(Apache-2.0) for textures on phones, each unchanged. See [`CREDITS.md`](CREDITS.md) for every
third-party license.

The editor is drawn with [Dear ImGui](https://github.com/ocornut/imgui) (MIT), through
[ImGui.NET](https://github.com/ImGuiNET/ImGui.NET) (MIT); it reads and renames a game's C# with
[Roslyn](https://github.com/dotnet/roslyn) (MIT). Its typeface, Roboto (SIL Open Font License 1.1),
and its icons, [Phosphor](https://phosphoricons.com) (MIT), have their licenses beside them in
`assets/fonts`.
