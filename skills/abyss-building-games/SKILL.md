---
name: abyss-building-games
description: Builds, exports and ships a game made with AbyssEngine (C# on Bevy). Covers the game project's layout and its .csproj naming AbyssEngine.Sdk, which settings/*.json file holds what, building and running the code with the .NET SDK (dotnet build, run, publish), Build Settings and settings/build.json (scenes in the build, Build Profiles: their symbols, own scenes, Player values and Profiler), Player settings in settings/player.json (name, version, icon, identifier, window, web page, Android), the platforms the editor builds for (Windows, Linux, macOS, web with WebGPU and WebGL2, Android APK and App Bundle) and what each needs installed, command-line builds with AbyssEditor --project --build --profile --version --android-version-code for CI and build servers, what a build outputs (game.abypack, executable, index.html, .apk), the shader variants a build compiles, and why a build fails. Use when asked to build, export, publish, package or release an AbyssEngine game, set up a build machine, or fix a failed build.
license: MIT OR Apache-2.0
---

# Building AbyssEngine games

A game is a folder with one C# project that names the engine's MSBuild SDK. The editor builds it into what players run: the C# compiled ahead of time with NativeAOT and linked with the engine and any Rust, beside packs that hold the assets. Writing game code and UI is covered by other skills.

## The project

```
MyGame/
  MyGame.csproj      <Project Sdk="AbyssEngine.Sdk/<version>" />
  assets/ scripts/ shaders/ settings/ packages/ rust/ web/    source
  cache/ builds/ bin/ obj/ MyGame.slnx Cargo.toml Cargo.lock  generated
  Directory.Solution.targets                                  generated
```

- The version in `AbyssEngine.Sdk/<version>` is the engine version. Build with the editor of that same version. Do not add a `TargetFramework` or engine package references: the SDK sets `net10.0` and brings the engine.
- Keep exactly one `.csproj` at the top of the folder. Every `.cs` file under the folder, except in `cache/`, `builds/`, `packages/`, `bin/` and `obj/`, compiles into the game, so do not nest other projects in it.
- Commit `assets/` with its `.abyss` sidecars, `scripts/`, `shaders/`, `settings/`, `rust/`, `web/` and packages made in the game. Never commit `cache/`, `builds/`, `bin/`, `obj/`, the `.slnx`, `Directory.Solution.targets` or the `Cargo.*` files. The template's and the editor's `.gitignore` files already leave them out.

### settings/

| File | Holds |
| --- | --- |
| `project.json` | The engine version that last opened the project, the game's identity (`game`, stamped into every pack), `versionControl`. Leave it alone. |
| `build.json` | The scenes in the build; the Build Profiles, each with its own scenes and Player values where it has them |
| `player.json` | Player: name, version, icon, identifier, window, per-platform options |
| `packages.json` | The packages every build puts back, with their versions |
| `shader-variants.json` | The shader variants a build compiles |
| `addressables.json` / `addons.json` | Addressables groups / where a built game downloads add-ons from |
| `input.json`, `layers.json`, `sorting.json`, `time.json`, `audio.json`, `ui.json`, `localization.json` | Input actions, layers, sorting layers, fixed step and time scale, audio buses, UI theme and reference size, localization |
| `snapping.json` | The Scene view's snapping steps |
| any other `<name>.json` | Settings declared in code with `[ProjectSettings("Title")]`, such as a package's `physics-2d.json` |

Each file starts with its format key (`"abyssBuild": 1`, `"abyssPlayer": 1`). Keep it. When a file does not parse, the log says so, and a build may go on without it: a broken `build.json` still builds, into a game that opens no scene.

## Code with the .NET SDK

Every computer needs the .NET SDK 10 and Rust (rustup). To build an executable it also needs: Visual Studio C++ Build Tools 17 on Windows; Xcode Command Line Tools on macOS (with the whole Xcode, a macOS app also gets a Liquid Glass icon of its Mac icon layers, which macOS 26 shows); on Linux, `pkg-config libasound2-dev libudev-dev libx11-dev libxkbcommon-dev clang zlib1g-dev`.

```shell
dotnet build    # in the game folder: compiles the C#, puts back the packages settings/packages.json lists
dotnet run      # plays the game from its folders (scripts/Program.cs calls AbyssGame.Run)
```

- These commands work once an editor of the project's version has run on the computer. It copies its SDK into `%LOCALAPPDATA%\AbyssEngine\Sdk` (`~/.local/share/AbyssEngine/Sdk` on Linux) and registers that folder as the NuGet source `AbyssEngine`. On a machine that has never run the editor, copy the editor's `sdk` folder there and name it in a `nuget.config` beside the project.
- Fix compile errors with `dotnet build` before you start an editor build. An editor build whose C# fails stops with `the game's C# did not build`.
- The first build on a computer compiles the engine with Cargo into `%LOCALAPPDATA%\AbyssEngine\cargo\<version>`, which takes minutes. A long first build is normal, so do not kill it as hung.
- `dotnet publish MyGame.csproj -c Release -p:AbyssPlayer=true -p:AbyssPlayerOutput=out/` builds only the desktop executable, with no packs, so it is not a game a player can run. It also takes `-p:AbyssPlayerName=<name>`, `-p:AbyssPlayerOptimize=size|speed` and `-p:InvariantGlobalization=false`. For a real build, use the editor.

## Scenes in the build: settings/build.json

```json
{
  "abyssBuild": 1,
  "scenes": [
    { "path": "scenes/Main.scene", "guid": "27aaf76d486f5c87de4b402ed2e00732" },
    { "path": "scenes/Test.scene", "guid": "<the guid in Test.scene.abyss>", "enabled": false }
  ]
}
```

- `path` is relative to `assets/`: write `scenes/Main.scene`, never `assets/scenes/Main.scene`. `guid` is the `guid` in the scene's sidecar, which keeps the entry valid after a move.
- The first scene not marked `"enabled": false` is the one the game opens, so order matters. In the editor: File ▸ Build Settings… (Ctrl+Shift+B).
- `profiles` lists the Build Profiles, each one way the game is built. Without it there is one per platform, its `id` the platform's folder: `win64`, `linux64`, `macos`, `web`, `android`, `ios`.
  - `id`: lowercase letters, digits and hyphens. It names the build's folder, `builds/<id>`, and is what `--profile` takes. `name` is only shown. `platform` (`Windows`, `Linux`, `macOS`, `Web`, `Android`, `iOS`) is fixed once the profile is made.
  - `defines`: symbols compiled into the game's and its packages' C# in the profile's builds, such as `["STEAM"]` for `#if STEAM`.
  - `profiler`: `true` puts the Profiler in the profile's builds, and Build And Run connects the game to the editor's Profiler, on a phone too. Off by default, and nothing of the Profiler is in the build: leave it off for builds that ship. In the editor: Build Settings' Profiler tick.
  - Android: `"android": { "appBundle": true, "upload": true, "track": "internal" }` writes an `.aab` and uploads it to Google Play (`internal`, `alpha`, `beta`, `production`). iOS: `"ios": { "device": true, "appStore": true, "upload": true }`.
  - `scenes`: the profile's own list, the same shape as the top-level one, built in place of it (not merged with it). Leave it out to build the game's list. In the editor: Override Scenes.
  - `player`: the Player fields the profile builds with values of its own, with `player.json`'s keys and nesting, only those that differ: `"player": { "product": "Orbit Demo", "android": { "package": "net.example.orbit.demo" } }`. An image (`icon`, an icon layer) is set whole, `{ "path": ..., "guid": ... }`; `null` is none. A key `player.json` does not have fails the parse. A build takes these over `player.json`, and the command line over both. In the editor: Player's Build Profile menu.
  - Example: `{ "id": "windows-steam", "name": "Steam", "platform": "Windows", "defines": ["STEAM"] }`. Several profiles may share a platform, one per store.
- A built game reads its profile's `id` from `world.Application.Profile` (`"windows-steam"`); in Play, the profile picked on this computer. Prefer `#if` symbols for code that differs per store; use `Profile` for data such as analytics tags.
- The profile picked on this computer (the menu at the right end of the menu bar) is kept in `cache/`, not in the project. The editor compiles the game with its symbols. Each teammate picks their own.
- A profile's builds take only the packages made for its platform. `settings/packages.json` can put a package into only some profiles' builds: `"profiles": ["android-play"]` on its entry. Code using a package the picked profile leaves out is error ABYSS069.
- `build.json` holds no `product` or `window` of its own: Player does, in `player.json`, and a profile only what it builds otherwise, under its `player`.
- A build packs the enabled scenes and everything they reach, the addressable assets and every UI document. An asset that code loads only by path or address must be addressable, or the build leaves it out: it works in Play and is missing from the build.

## Player: settings/player.json

```json
{
  "abyssPlayer": 1,
  "company": "Example Studio",
  "product": "Space Race",
  "version": "1.2.0",
  "identifier": "net.example.spacerace",
  "icon": { "path": "textures/icon.png", "guid": "<the guid in icon.png.abyss>" },
  "window": { "fullscreen": "windowed", "width": 1280, "height": 720, "resizable": true }
}
```

The editor's page for it is Edit ▸ Project Settings… ▸ Player.
- `product` is the window title and the executable's name. When it is empty, the folder's name is used. `version` is `major.minor.patch`.
- `identifier` is a reversed domain followed by the game. macOS and Android builds refuse to start without one. Ask the user for it and never invent one: it names a domain they own, and Google Play never lets it change.
- `icon` is an image under `assets/`, with its path relative to `assets/`.
- The top-level keys `optimize: "size"` (the default is speed), `cultureData: true` and `thirdPartyNotices: false` are each written only when they differ from the default. `optimize: "size"` makes the engine's code smaller and compresses the packs with Zstd, about half the size and slower to load. Web builds and add-ons always use Zstd.
- `mac`: `bundleIdentifier`. `windows`: `overrideIcons`, `icons`.
- `android`: `package`, `versionCode`, `orientation` (`landscape`, `portrait`, `auto`), `fullscreen`, `msaa` (`1`, `2`, `4`, `8`), `x64`, `releaseKey`, `keystore`, `keyAlias`. Passwords are never stored in the file.
- `web`: `page` (`minimal`, `branded`, `framed`, `click`, `own`), `background` and `accent` (`#rrggbb`), `badge`.
- Enumerated values are matched exactly. An unknown one, such as `"page": "ClickToPlay"` or `"fullscreen": "Borderless"`, silently falls back to the default.

## Platforms

| Platform | Default profile | Editor runs on | Output | Needs besides the tools above |
| --- | --- | --- | --- | --- |
| Windows x64 | `win64` | Windows | `builds/win64/<Name>.exe` | |
| Linux x64 | `linux64` | Linux | `builds/linux64/<Name>` | |
| macOS Apple Silicon | `macos` | a Mac | `builds/macos/<Name>.app` | an identifier |
| Web | `web` | Windows or Linux | `builds/web/index.html` | Web Build Support |
| Android ARM64 | `android` | any of the three | `builds/android/<Name>.apk` or `.aab` | Android Build Support, a package name |

- Each desktop is built only on itself, with no cross-compiling. `<Name>` is Player's `product`, or the folder's name.
- **Web:** click Install Web Build Support once (Build Settings ▸ Web). It installs the WASI SDK, wasm-bindgen, Binaryen and Rust's `wasm32-unknown-unknown` target. One page plays the WebGPU build, or the WebGL2 build where WebGPU is missing. Serve the folder over HTTP: an `index.html` opened from disk does not work. The project's `web/` folder is copied over the output. `web/index.html` is used only with `"page": "own"`. Web code compiles with `ABYSS_WEB` defined and runs on one thread: `Task.Run`, `Task.Delay`, timers and `CancelAfter` work, between frames (queued work up to about 30 ms a frame); split long work across frames. `HttpClient` works on the web through the page's `fetch`: CORS applies, the browser sets `User-Agent`, `Cookie` and `Host`, only async calls work (`Send` throws). `ClientWebSocket` opens the browser's `WebSocket`: only the address and sub-protocols are sent (headers, credentials and certificates in `Options` are left out, warned in the console); `TcpClient`, `UdpClient` and other sockets do not work.
- **Android:** click Install Android Build Support once (Build Settings ▸ Android). It installs Java, the Android SDK, NDK r28, Gradle and Rust's `aarch64-linux-android` and `x86_64-linux-android` targets. An existing SDK, NDK 27+ and Java 17+ are found through `ANDROID_HOME` or `ANDROID_SDK_ROOT`, `ANDROID_NDK_HOME` or `ANDROID_NDK_ROOT`, and `JAVA_HOME`. Gradle and both Rust targets are always required.
- The Android package name is `android.package`, or `identifier` when that is not set. It needs two or more parts, each starting with a letter and holding only letters, digits and underscores. An identifier with a hyphen therefore needs its own `android.package`.
- The Android version code is `versionCode`, or else major×10000 + minor×100 + patch. A minor or patch of 100 or more needs `versionCode` set. Without `releaseKey`, the APK is signed with the computer's debug key: phones install it, Google Play refuses it.
- With an online project and a signed-in account, an App Bundle or an App Store `.ipa` takes its version code or build number from abyssengine.net: Player's if higher than the last build's, else the next. A cloud build asks with its own token. Player's file is not changed; the build log says which number was used.

## Build through the open editor

- With the editor open on the game and its MCP server `abyss` (named in `.mcp.json`) connected, `build` builds a Build Profile, named by its `id` or name (none for the one Build Settings shows), as Build Settings' Build does. It answers once the build has ended: `built`, `output` (the executable, page or app, under the game's folder), `errors` as the compiler and the platform's tools wrote them, and `warnings`.
- It builds the files as saved, so call `save_scene` first. It never uploads to Google Play or App Store Connect, whatever the profile says. It is refused, with what is missing, where the editor cannot build the profile now: ask the user to install Web or Android Build Support from Build Settings.
- A build takes minutes, and the first after an engine update compiles the engine too. If the call is cut short, the build goes on: `editor_state`'s `build` says how far it has come, and how it ended. Do not start another meanwhile.
- To fix a failed build, read `errors`, fix the cause, and call `build` again. For C# errors, `reload_scripts` is faster to check the fix.

## Build from the command line

```shell
AbyssEditor --project path/to/MyGame --build                  # the profile picked on this computer, into builds/<id>/
AbyssEditor --project path/to/MyGame --build path/to/out      # straight into that folder
AbyssEditor --project path/to/MyGame --build --profile web
AbyssEditor --project path/to/MyGame --build --profile android --version 1.4.0 --android-version-code 57
```

```powershell
& "<editor folder>\AbyssEditor.exe" --project C:\games\MyGame --build | Out-Host   # without | Out-Host, PowerShell does not wait
if ($LASTEXITCODE -ne 0) { throw "build failed" }
```

- The executable is `AbyssEditor.exe` on Windows and `AbyssEditor` elsewhere. It writes its log to the terminal and exits with 0 when the game built, 1 when it did not. It needs no window, GPU or screen. A fresh clone without `cache/` builds too, importing everything first.
- `--project` is the game folder, or its `.csproj` when the folder holds more than one. `--profile` takes a Build Profile's `id`. Without it, the build is of the profile picked on this computer, or else of the only profile for the editor's own platform. Where that platform has several, the build stops and lists them. There is no `--platform`.
- `--version` takes whole numbers between dots (`1.4.0`). `--android-version-code` takes 1 to 2100000000. Both apply to that build only and are never written back. The command line wins over `ABYSS_VERSION` and `ABYSS_ANDROID_VERSION_CODE`, which win over the profile's `player` in `build.json`, which wins over `player.json`.
- A command line the editor does not wholly understand builds nothing and exits 1: a `--version` with anything but digits and dots, such as `1.4.0-beta` or `v1.4`, a version code out of range, an unknown switch or one with no value. A bad `ABYSS_VERSION` stops the build too.
- Use the editor whose version matches the `.csproj`. A command-line build in another version's editor warns, then rewrites `settings/project.json` and the `.csproj` to its own version.
- A command-line build installs nothing: Web or Android Build Support must already be on that machine. It lists what is missing.
- On a build server, put the SDK in `nuget.config` (see above). Give `ABYSS_REGISTRY_TOKEN` (a Read-scope access token) for packages from an account. Sign Android release builds with `ABYSS_ANDROID_KEYSTORE`, `ABYSS_ANDROID_KEYSTORE_PASSWORD`, `ABYSS_ANDROID_KEY_ALIAS` and `ABYSS_ANDROID_KEY_PASSWORD`. Keep the keystore and its passwords out of the repository.

## What a build writes

- `game.abypack`: the enabled scenes and what they reach, the default Addressables group, every UI document, and the project's settings. Each other shipping group gets a pack of its own, such as `level2.abypack`.
- Desktop: the executable, the packs, `THIRD-PARTY-NOTICES.txt` and the packages' native libraries. A Mac app holds the packs in `Contents/Resources`; it is signed by the team its Build Profile's Publishing names (Team ID), with the team's Developer ID Application or Apple Development certificate on the Mac, else ad hoc. With Notarize ticked there (`"mac": { "notarize": true, "apiKey", "apiKeyId", "apiIssuer" }` in the profile), Build signs it with the Developer ID certificate under the hardened runtime, sends it to Apple's notary service with that App Store Connect API key (or `ABYSS_MAC_API_KEY`, `ABYSS_MAC_API_KEY_ID`, `ABYSS_MAC_API_ISSUER_ID`) and staples the ticket, so macOS opens a downloaded copy (asking once, as for any download) instead of refusing it; it fails where the Mac has no Developer ID Application certificate of the team, or Apple refuses the app. Build And Run and cloud builds don't notarize.
- Web: `index.html`, `abyss-web.js`, `game.js`, `game.d.ts`, the WebAssembly modules, the packs and the notices. Android: the packs and the notices are inside the APK.
- Add-on groups go to `<build folder>-addons/`, such as `builds/win64-addons`, with `catalog_<version>.json` or `catalog.json`. Upload that folder to the add-on host and ship the build folder without it.
- Ship the whole build folder. A built game reads `game.abypack` beside it and nothing from the project. It takes `--pack <file>`, `--no-vsync`, and `--headless` on a computer: no window, renderer or sound, frames capped at the fixed rate, as a dedicated server runs (`world.Application.IsHeadless`).
- Built games cannot import glTF, FBX or OBJ files, compress textures, or decode JPEG, BMP or TGA images. Those calls throw an `AbyssException` with `AbyssStatus.NotInBuiltGame`.

## Shader variants

- A build compiles every variant in `settings/shader-variants.json` for its platform, with no GPU and no cache needed. Only the game's own shaders and its packages' shaders have variants. Bevy's are built in.
- The editor adds a variant to the list the first time it draws it. A variant it never drew is missing from the build and draws magenta. The log then says `<shader> has no variants in settings/shader-variants.json`.
- After adding or changing a shader, have the user play every scene that uses it in the editor, ideally with Edit ▸ Use Compiled Shaders on. Then commit the file. Never delete or empty it, and never invent switches for it by hand.

## Packages a build needs

- Every build, including `dotnet build`, first puts back what `settings/packages.json` lists, from the registry or from abyssengine.net. Engine packages (`abyss.*`) download without a sign-in. A version that neither the registry nor the website has stops the build. `ABYSS_OFFLINE=true` downloads nothing.
- A package that has a `native/` folder must carry a build for the target platform: `native/wasi-wasm` for the web, `native/android-arm64` for Android (plus `android-x64` with `x64`). Otherwise the build stops and names the package.

## Why builds fail

- The SDK cannot be resolved: no editor of the project's version has run on this computer, or the `nuget.config` is missing.
- Rust is missing (`needs Rust ... Install Rust from https://rustup.rs`). On Windows, missing C++ Build Tools stop NativeAOT from linking.
- `... is not built here`: a profile for a desktop that is not the editor's own, or for the web on a Mac.
- `the game has no Build Profile with the id ...`, or `has 2 Build Profiles for Windows`: name one with `--profile <id>`.
- Two packages of one exclusive kind in a build, such as two purchase stores for Android, or a package taken whose dependency the profile leaves out. Put each into the builds of its own profile in the Package Manager.
- A macOS or Android build without an identifier, an invalid package name, a version code that cannot be worked out, or a release key whose keystore, password or alias is wrong. Each is refused before anything compiles.
- `needs Web Build Support` or `building for Android needs ...`: install it from Build Settings.
- A scene or prefab the pack holds cannot be read, such as broken JSON. The pack is not made, and the error names the file.
- A package version is not in the registry, there is no token on the build server, or a package lacks its native build.
- Exit code 0 can still hide warnings that break the game. Read the log for `has no variants`, `is not imported`, `could not be packed`, `names no scene ticked`, `is in the build but not in the pack` and `is addressable and in no pack`.

## Manual

- [Build and run your game](https://abyssengine.net/docs/manual/getting-started/build): Build Settings, platforms, what a build writes, Player settings, web and Android builds, Google Play, build servers, the command line, the engine's SDK.
- [AI agents](https://abyssengine.net/docs/manual/editor/ai-agents): the editor's tools for agents, `build` among them.
- [Install the Hub](https://abyssengine.net/docs/manual/getting-started/install): engine versions and the tools games are built with on each platform.
- [Your first project](https://abyssengine.net/docs/manual/getting-started/first-project): templates, what each folder holds, what to commit, `dotnet build` and `dotnet run`.
- [Calling JavaScript](https://abyssengine.net/docs/manual/web/javascript): the `web` folder, page scripts, making your own page, `#if ABYSS_WEB`.
- [Shaders compiled ahead for a build](https://abyssengine.net/docs/manual/graphics/shaders#shaders-compiled-ahead-for-a-build): the variant list, the Shader Variants page, Use Compiled Shaders.
- [Using packages](https://abyssengine.net/docs/manual/packages/using#every-build-puts-the-packages-back): `settings/packages.json`, how builds restore packages, registry variables.
- [Assets, identities and addresses](https://abyssengine.net/docs/manual/concepts/assets#packs): packs, addressable assets, add-ons.
