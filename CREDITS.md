# Credits and Third-Party Licenses

AbyssEngine is dual-licensed under [MIT](LICENSE-MIT) or [Apache-2.0](LICENSE-APACHE), at your option.

A game built with the engine carries `THIRD-PARTY-NOTICES.txt` beside its executable: the full license
texts of everything it ships, gathered as it is built. The editor carries its own, written as the Build
workflow builds it (`tools/editor-notices.cs`) and opened from **Help ▸ About**.

## Source in this repository that is not the project's own

Each is unchanged unless said otherwise, with its license file beside it.

| What | Where | Version | License |
| :--- | :--- | :--- | :--- |
| [Box2D](https://github.com/erincatto/box2d), copyright 2022 Erin Catto | `rust/crates/abyss-box2d/box2d` | v3.1.1 (`8c66146`) | MIT |
| [Jolt Physics](https://github.com/jrouwe/JoltPhysics), copyright 2021 Jorrit Rouwe | `rust/crates/abyss-jolt/jolt` | v5.6.0 (`e77f175`) | MIT |
| [Recast & Detour](https://github.com/recastnavigation/recastnavigation), copyright 2009 Mikko Mononen | `rust/crates/abyss-recast/recast` | v1.6.0 (`6dc1667`) | zlib |
| [ASTC encoder](https://github.com/ARM-software/astc-encoder), copyright 2011-2026 Arm Limited | `rust/crates/abyss-astcenc/astcenc` | 5.7.1 (`0affb51`) | Apache-2.0 |
| [Dear ImGui](https://github.com/ocornut/imgui), copyright 2014-2026 Omar Cornut | `rust/crates/abyss-imgui/cimgui/imgui` | v1.93.1-docking (`144727f`) | MIT |
| [cimgui](https://github.com/cimgui/cimgui), copyright 2015 Stephan Dilly | `rust/crates/abyss-imgui/cimgui` | written by its generator at 1.93.1WIPdock | MIT |
| [bevy_render](https://github.com/bevyengine/bevy), copyright the Bevy contributors | `rust/patches/bevy_render` | 0.20.1 | MIT OR Apache-2.0 |
| [wgpu-hal](https://github.com/gfx-rs/wgpu), copyright the wgpu developers | `rust/patches/wgpu-hal` | 30.0.2 | MIT OR Apache-2.0 |
| [winit](https://github.com/rust-windowing/winit), copyright the winit contributors | `rust/patches/winit` | 0.30.13 | Apache-2.0 |
| [renet](https://github.com/lucaspoffo/renet), copyright 2021 Lucas Poffo | `rust/crates/abyss-net/src` (`channel`, `connection.rs`, `error.rs`, `packet.rs`, `stats.rs`) | 2.0.1 | MIT OR Apache-2.0, under MIT: `rust/crates/abyss-net/LICENSE-renet` |

- **renet is changed**: its connection is `Connection`, its errors say why a connection ended as the engine's
  own connection layer (`link.rs`) needs, and two nested conditions are joined as clippy asks. Its server and
  its `renetcode` transport are not used.
- **bevy_render is changed**: `src/renderer/render_context.rs` finishes a frame's command encoders one after
  another on a Mali GPU, whose driver otherwise sometimes draws whole tiles black for a frame. Only a game built
  for Android uses this copy.
- **wgpu-hal is changed**: `src/vulkan/descriptor.rs` carries the fix of
  [gfx-rs/wgpu#10264](https://github.com/gfx-rs/wgpu/pull/10264). Only a game built for Android uses this copy.
- **winit is changed**: a window on iOS is attached to the scene UIKit connects, from
  [rust-windowing/winit#4723](https://github.com/rust-windowing/winit/pull/4723)'s backport, and the engine adds
  the on-screen keyboard's kinds and height, whether the game's view is shown, the redraws of a view out of its
  window, and the application's delegate; `rust/patches/README.md` lists each file. Only a game built for iOS
  uses this copy.
- **Recast & Detour is changed**: a tile's tree of polygons is not asked of a box that misses the tile
  (`dtNavMesh::queryPolygonsInTile` and `dtNavMeshQuery::queryPolygonsInTile`), which it would clamp into the
  tile and find the polygons along its edge: a box high over a floor would find the floor.
- **`shim/abyss_recast.cpp`** follows Recast's demo (`RecastDemo`, zlib, Mikko Mononen) for its tiled bake
  and its crowd's avoidance settings.
- **The editor's binding to Dear ImGui**, `dotnet/src/Abyss.DearImGui`, is made from
  [ImGui.NET](https://github.com/ImGuiNET/ImGui.NET)'s 1.91.6.1 (MIT, Eric Mellino): its generator, rewritten as
  `dotnet/tools/Abyss.DearImGui.Generator`, and the calls it writes by hand.

## Unicode data

Under the [Unicode License v3](https://www.unicode.org/license.txt), copyright Unicode, Inc.:

- Unicode CLDR 49: `rust/crates/abyss-core/src/localization/plural/cldr.rs` and
  `localization/format/cldr.rs`, with the license in `plural/CLDR-LICENSE.txt`.
- The Unicode Character Database 17.0.0: `dotnet/src/Abyss.Editor.Gui/TextOrder.Data.cs`.

## Fonts

| Font | Where | License |
| :--- | :--- | :--- |
| [Roboto](https://github.com/googlefonts/roboto-classic) 3.015, Christian Robertson | `assets/fonts/Roboto` | SIL Open Font License 1.1 |
| [Noto Sans](https://github.com/notofonts/notofonts.github.io) Arabic, Hebrew, Thai, Lao, Armenian, Georgian and Ethiopic | `assets/fonts/Noto` | SIL Open Font License 1.1 |
| [Phosphor Icons](https://github.com/phosphor-icons/web) 2.1.2, copyright Phosphor Icons | `assets/fonts/Phosphor` | MIT |

## Sample assets

- **Fox**, from the Khronos Group's [glTF Sample Assets](https://github.com/KhronosGroup/glTF-Sample-Assets/tree/main/Models/Fox),
  in `dotnet/samples/Abyss.Orbit/assets/models/fox`: the model by PixelMannen (CC0 1.0), its rigging and
  animation by tomkranis (CC BY 4.0), its conversion to glTF by AsoboStudio and scurest (CC BY 4.0).
  Unchanged, renamed `fox.glb`.
- **Animated Morph Cube**, from the same repository, in `dotnet/samples/Abyss.Orbit/assets/models/morph-cube`:
  by Microsoft (CC0 1.0). Unchanged, renamed `morph-cube.glb`.

## Shipped in built games

- **The .NET runtime** (MIT, the .NET Foundation), compiled into every game; its notices come from the
  NativeAOT compiler's package.
- **The WASI SDK 29.0's libraries** in a game built for the web: wasi-libc, musl, cloudlibc, musl-fts,
  LLVM's libc++, libc++abi and compiler-rt, and dlmalloc (CC0 1.0). Their texts are in
  `dotnet/src/Abyss.Editor.ViewModels/Licenses/WasiSdk`.
- Standard license texts for a dependency that ships none are in `dotnet/src/Abyss.Editor.ViewModels/Licenses`.

## Shipped in the editor

- **Dear ImGui and cimgui**, built from the source above into the editor's `cimgui` library, and its binding,
  made from **ImGui.NET**'s, whose license text the editor carries, as published, in
  `dotnet/src/Abyss.Editor.ViewModels/Licenses/Editor`.
- **[NativeFileDialogNET](https://github.com/byte-0x74/NativeFiledialogNET)** (zlib), with
  **[nativefiledialog-extended](https://github.com/btzy/nativefiledialog-extended)** (zlib) in it. Its package
  ships no license texts, so the editor carries them, as published, in the same folder.
- **[Markdig](https://github.com/xoofx/markdig)** (BSD-2-Clause), which reads a package's README. Its package
  ships no license text, so the editor carries it, as published, in the same folder.

## Rust dependencies

| Crate | License |
| :--- | :--- |
| [Bevy](https://github.com/bevyengine/bevy) (`bevy_*`) | MIT OR Apache-2.0 |
| `astc-decode` | Apache-2.0 |
| `base64` | MIT OR Apache-2.0 |
| `bcdec_rs` | MIT |
| `blake3` | CC0-1.0 OR Apache-2.0 OR Apache-2.0 WITH LLVM-exception |
| `block2` | MIT |
| `bytemuck` | Zlib OR Apache-2.0 OR MIT |
| `bytes` | MIT |
| `chacha20poly1305` | Apache-2.0 OR MIT |
| `getrandom` | MIT OR Apache-2.0 |
| `gltf` | MIT OR Apache-2.0 |
| `image` | MIT OR Apache-2.0 |
| `intel_tex_2` | MIT OR Apache-2.0 |
| `inventory` | MIT OR Apache-2.0 |
| `kira` | MIT OR Apache-2.0 |
| `ktx2` | Apache-2.0 |
| `log` | MIT OR Apache-2.0 |
| `lz4_flex` | MIT |
| `mint` | MIT |
| `naga` | MIT OR Apache-2.0 |
| `nonmax` | MIT OR Apache-2.0 |
| `objc2`, `objc2-foundation` | MIT |
| `objc2-av-foundation`, `objc2-avf-audio`, `objc2-core-audio-types`, `objc2-core-foundation`, `objc2-core-media`, `objc2-core-video` | Zlib OR Apache-2.0 OR MIT |
| `octets` | BSD-2-Clause |
| `percent-encoding` | MIT OR Apache-2.0 |
| `proc-macro2`, `quote`, `syn` | MIT OR Apache-2.0 |
| `rtrb` | MIT OR Apache-2.0 |
| `rubato` | MIT OR Apache-2.0 |
| `rustc-hash` | Apache-2.0 OR MIT |
| `ruzstd` | MIT |
| `serde`, `serde_json` | MIT OR Apache-2.0 |
| `symphonia` | MPL-2.0 |
| `sys-locale` | MIT OR Apache-2.0 |
| `tracing-log` | MIT |
| `trash` | MIT |
| `tungstenite` | MIT OR Apache-2.0 |
| `ufbx` | MIT OR Unlicense |
| `vorbis_rs` | BSD-3-Clause |
| `wgpu-naga-bridge` | MIT OR Apache-2.0 |
| `windows`, `windows-sys` | MIT OR Apache-2.0 |
| `winit` | Apache-2.0 |
| `x25519-dalek`, with `curve25519-dalek` | BSD-3-Clause |
| `zstd`, `zstd-safe` and `zstd-sys`, with Zstandard's C library | BSD-3-Clause; `zstd-sys` BSD-3-Clause AND BSD-2-Clause |

`bevy_flair` brings Servo's `cssparser`, `cssparser-color`, `cssparser-macros`, `dtoa-short` and
`selectors` (MPL-2.0, unchanged). Every crate's license, transitive ones included, is in a built game's
notices.

## .NET dependencies

| Package | License |
| :--- | :--- |
| `NativeFileDialogNET`, with [nativefiledialog-extended](https://github.com/btzy/nativefiledialog-extended) | zlib |
| `Microsoft.CodeAnalysis.CSharp.Workspaces` (Roslyn), with `System.Composition` and `Humanizer.Core` | MIT |
| `System.CommandLine` | MIT |
| `Markdig` | BSD-2-Clause |
| `ModelContextProtocol.AspNetCore` (the Model Context Protocol SDK), with `ModelContextProtocol.Core` and `Microsoft.Extensions.AI.Abstractions` | Apache-2.0, MIT |
