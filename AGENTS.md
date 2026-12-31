# AGENTS.md

Instructions for AI coding agents working on the AbyssEngine repository itself: the engine, its editor and its packages. People read [CONTRIBUTING.md](CONTRIBUTING.md); everything there applies here too. For making a game with the engine, see the skills in [skills/](skills/README.md) instead, which the editor writes into every game.

## WARNING: never build a feature nobody will use

> **Every feature is maintained forever, on every platform.** Windows, macOS, iOS, Android, Linux and the web, with its tests, manual pages, skills, ABI entries and bug reports, through every Bevy and platform update. A feature no game developer uses is pure cost: it is never "free because it is already written".
>
> **Before writing any feature, answer three questions, and stop if any answer is weak:**
>
> 1. **Who uses it?** Name the kind of game and the developer who would call it. "Someone might want it" is not an answer.
> 2. **Why can't they do it already?** If the operating system, the store, the editor or a few lines of game code already do it, the engine must not.
> 3. **Is it worth maintaining on every platform for years?** Count the platforms it must work on, not just the one you are on.
>
> **Hard rules:**
>
> - Build what the user asked for, nothing more. A to-do list, a "what is left" list or a task written by another session is **not** permission: check that each item traces back to a request from the user before building it.
> - Never add an unrequested feature to such a list. Suggest it to the user as a question instead, with your answers to the three questions.
> - Making an editor tool work in built games is a new feature, not a fix. Recording the game as a video stays in the editor: players have their platform's own screen recording.
> - When in doubt, ask. Removing a shipped feature later costs far more than not building it.

## What is where

- `rust/` — the engine's Rust: `abyss-core` (the world, rendering, assets, scenes, UI, input, audio, animation and the rest, on Bevy), `abyss-ffi` (the C ABI the C# side calls), `abyss-player` (a built game's executable), the native libraries the packages wrap (`abyss-box2d`, `abyss-jolt`, `abyss-recast`, `abyss-astcenc`), and the editor's: `abyss-imgui`, Dear ImGui with cimgui's C entry points.
- `dotnet/src/` — the C# side: `Abyss.Core` (the API games are written against), `Abyss.Native` (the bindings), `Abyss.Tooling` (what the editor and a build do that a game never does: the package registry, the pack writer, a Windows executable's resources), `Abyss.SourceGenerators` (what a game's build generates, and the analyzers that refuse mistakes), and the editor: `Abyss.Editor.App` (the program and its Dear ImGui panels), `Abyss.Editor.Gui` (the Dear ImGui runtime), `Abyss.DearImGui` (the binding to Dear ImGui, written by `dotnet/tools/Abyss.DearImGui.Generator`), `Abyss.Editor.ViewModels` (the editor's logic, free of any UI toolkit).
- `dotnet/tests/` — the C# test projects; `dotnet/samples/` — sample games (`Abyss.Orbit`, `Abyss.CubeGrid`).
- `packages/` — the engine's own packages (Physics 2D, Physics 3D, Navigation), each with its C# and Rust.
- `templates/` — the projects the Hub makes new games from.
- `docs/` — the published manual (`docs/manual`, `docs/tutorials`) and the generated Scripting API reference (`docs/api`).
- `skills/` — the skills for AI agents making a game, in the Agent Skills format: the editor carries them, writes them into every game it opens and into the templates it carries (`AgentSkills`).
- `tools/` — `build.ps1` (everything in one command), `test-linux.ps1` (the tests in a Linux container), `inspect-editor.ps1` (drives the real editor and checks it by screenshots).

## Build and test

```powershell
./tools/build.ps1                                          # cargo fmt --check, clippy, cargo doc, cargo test, dotnet build and test
dotnet build dotnet/Abyss.slnx                             # the C# side; it runs cargo itself
dotnet test dotnet/tests/<Project>                         # one test project
cargo test --manifest-path rust/Cargo.toml -p abyss-core   # one crate
```

- `Abyss.ApiReference.Tests` writes `docs/api` again from the public doc comments and fails once when it changed anything: run it a second time, and commit `docs/api` with the change.
- `dotnet/src/Abyss.DearImGui/Generated` is written from cimgui's description of Dear ImGui (`rust/crates/abyss-imgui/cimgui/generator/output`): after updating Dear ImGui or cimgui there, or changing the generator, run `dotnet run --project dotnet/tools/Abyss.DearImGui.Generator` and commit what it writes. `Abyss.DearImGui.Tests` fails while the two differ.
- The tests that build games, players, the SDK or app bundles are marked `[Trait("Category", "Build")]`, and they take most of `Abyss.Editor.App.Tests`' and `Abyss.Editor.ViewModels.Tests`' time: about 7 of the editor's 9 minutes, as they run one after another. Run what your change touches, then every project before you finish, with `--filter Category!=Build` unless the change touches building games, players, the SDK or packages' code. `build.ps1` runs them all, and must pass before a release.
- Building the editor or a sample can stamp `dotnet/samples/*/settings/project.json` and `packages/.gitignore`; put them back unless the change is about them.

## Rules

- **Tests.** A change comes with tests. A bug fix comes with a test that fails without the fix: check that it does by undoing the fix once.
- **Style.** Follow the code around you. C# builds with warnings as errors and enforced code style; Rust passes `cargo fmt` and `clippy -D warnings`.
- **ECS.** Components are data with no methods; behavior lives in systems. Do not add object-style APIs on components.
- **Leaves.** An entry point games call often that is short, never waits and never calls into .NET is a leaf: `#[leaf]` on it in `abyss-ffi` and `[SuppressGCTransition]` on its C# import, as `abyss_core::leaf` says; `leaf_tests.rs` holds the two lists equal. A change that makes a leaf's body lock, wait, load or run a schedule takes both marks off.
- **The editor.** Panels draw with Dear ImGui in `Abyss.Editor.App`; logic and state belong in `Abyss.Editor.ViewModels`, which must not reference any UI library. Buttons go through the `Buttons` helpers, never `ImGui.Button` (`ButtonsAreTheEditorsOwnTests` enforces it); icons are Phosphor's filled icons from the `Icons` class. Do not add hint lines or explanatory paragraphs to the editor's UI.
- **Comments** say why the code is as it is — an upstream invariant with its file and line, a unit, a thread, an error case — not what it does. No history, no dates, no issue or task numbers. Every public member has a one-line summary: the API reference is made from them.
- **Plain ASCII in comments.** A comment in C# or Rust uses only ASCII symbols: `-` for a dash, `>` between a menu's names (File > Save), `->` for an arrow, `...`, `x` for times, and words where there is no sign (degrees, pi, sqrt). Text a comment quotes exactly, such as what the editor shows or another language's words, stays as it is, and so do strings.
- **Words.** American English everywhere, from identifiers to commit messages. Do not name other game engines in code, docs or commits; Bevy and the engine's dependencies are named.
- **Commits** say what changed and why. The title is one short, clean line, at most about 60 characters, such as `Quaternion fields animate as turns`; the details go in the body, after a blank line. No `Co-authored-by` trailers, for people or tools.
- **The manual.** A change a game developer would notice is described in `docs/manual`.
- **The changelog, a hard rule.** Every feature, bug fix and other change a game developer would notice adds one short line to `## Unreleased` in `CHANGELOG.md`, in the same commit, under Breaking, New, Changed, Faster or Fixed. The line says what changed, as a commit title does, such as `Wrap Mode has Per Axis: a texture can tile one way and clamp the other`: never an explanatory paragraph, which belongs in the commit's body. A Breaking line says what a game writes instead. A Stable or LTS release renames `## Unreleased` to `## <version> - <date>` and starts a new one above it. An Alpha or Beta release never does: its notes are `## Unreleased` as it stands, every change since the last Stable or LTS. `ChangelogTests` holds each change to one line of at most 120 characters, and the release tool refuses a Stable or LTS version with no section and a Beta with one. The website and the Hub show each version's section as its release notes.
- **Skills.** A change that makes a skill in `skills/` wrong, or that an agent making a game should know, updates the skill in the same commit: they ship with the engine they describe. A skill names no engine version, keeps its description under 1024 characters, and links only to manual pages that exist; `AgentSkillsTests` checks it.
- **Versions.** A large feature raises the engine's minor version, a small fix the last number. A package is published when its version is raised on `main`, so raise it only with a change that should ship.
