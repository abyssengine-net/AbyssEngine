# Crates patched until their next release

Each folder here is a crate of crates.io as it was published, with one fix its upstream has made and
not yet released, used in place of the published one where that fix is needed. Each is taken out
once a release of its own carries the fix.

## wgpu-hal 30.0.2

wgpu-hal as Bevy 0.20.1's wgpu 30.0.2 has it, with the fix of
[gfx-rs/wgpu#10264](https://github.com/gfx-rs/wgpu/pull/10264) applied to
`src/vulkan/descriptor.rs`, and nothing else of it changed. wgpu 30 allocates descriptor sets from
pools of its own, and takes a pool's refusal as fragmented for something that cannot happen: Mali's
and Adreno's Vulkan drivers refuse so all the same, and the game ends at an unreachable panic as it
draws ([gfx-rs/wgpu#10263](https://github.com/gfx-rs/wgpu/issues/10263)). The fix gives up a refused
pool and allocates from another.

Only a game built for Android uses it, as its player's crate names it
(`dotnet/build/player-android/Cargo.toml.in`); the editor and every other build of the engine use
wgpu-hal as published. Take it out when a wgpu 30 release carries #10264: the folder, the
`[patch.crates-io]` of that template, and its line in `dotnet/sdk/AbyssEngine.Sdk.csproj`.
