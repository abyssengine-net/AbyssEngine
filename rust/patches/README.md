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

## winit 0.30.13

winit as Bevy 0.20.1 has it, with [rust-windowing/winit#4723](https://github.com/rust-windowing/winit/pull/4723)'s
own backport to 0.30.13 applied (its author's branch `uiscene-minimal-v0.30` of molenick/winit,
commit 94d6a23c42): `UIScene` and `UIWindowScene` among objc2-ui-kit's features in `Cargo.toml` and
`Cargo.toml.orig`, a `scenes` capability in `src/platform_impl/ios/app_state.rs`, and in
`src/platform_impl/ios/window.rs` a new window attached to the scene connected, where the iOS it runs
on has scenes. One change of the engine's own beside it: the window is attached before its root view
controller is set rather than after, as a controller set before takes no orientation from the scene,
and a landscape game's window then had a portrait one's safe area, its insets at the top and the
bottom where the notch is at a side (checked in the iPhone 16e simulator, a landscape app's inner
rectangle 2532 by 927 at 0, 141 against 2250 by 1110 at 141, 0 without the scene manifest, and the
same as without once the order is changed, turned or not). An app built with the iOS 27 SDK launches only with
UIKit's scene life cycle, which an app adopts by declaring a scene manifest in its `Info.plist`, as
every iOS app the editor builds does (`IOSBundle.InfoPlist`); and in such an app winit 0.30.13 makes
a window no scene shows.

The on-screen keyboard, the engine's own as well (`src/platform/ios.rs`, `ScreenKeyboard`, and
`src/platform_impl/ios/view.rs`), which winit 0.30.13 shows for any text field but cannot set: the
view's text input traits, empty upstream, give UIKit the keyboard `WindowExtIOS::set_screen_keyboard`
sets (its `UIKeyboardType`, Done for its return key, no capitals or corrections for an address or a
password, and secure entry for a password or a PIN), read again with `reloadInputViews` when it
changes while shown; a bar with the system's Done is the view's `inputAccessoryView` above a number,
decimal, phone or PIN pad, which has no return key, and a view of no height above another keyboard;
where the bar comes or goes while the keyboard is shown, the keyboard is closed and shown again
rather than reloaded, as a shown keyboard that loses its bar otherwise leaves UIKit's host of the bar
over the window once it closes, taking every touch (iOS 26.1, the iPhone 16e simulator; the view of
no height and the closing each alone did not prevent it); the return key and that Done are Enter
with no key under it, where upstream gives a line break typed; and
`WindowExtIOS::screen_keyboard_height` is how far up the keyboard reaches, from
`UIKeyboardWillChangeFrameNotification`'s end frame in the view's coordinates. It adds `NSDictionary`,
`NSNotification` and `NSValue` among objc2-foundation's features and `UIBarButtonItem`, `UIBarCommon`,
`UIBarItem` and `UIToolbar` among objc2-ui-kit's. The engine's side is
`abyss-core/src/ui/keyboard/ios.rs`. Nothing else of the crate changed.

Only a game built for iOS uses it, as its player's manifest is given `dotnet/build/player/ios-patch.toml`
after the rest; the editor and every other build use winit as published. A winit 0.30 release
that carries #4723 still lacks the keyboard: the patch is then that release with the keyboard's
changes and the window's order applied, until winit can set the keyboard itself, when the folder, that
file and the line of `dotnet/build/Abyss.Game.targets` that writes it go.
