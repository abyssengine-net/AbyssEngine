# Crates patched until their next release

Each folder here is a crate of crates.io as it was published, with a fix applied, used in place of
the published one where that fix is needed: one its upstream has made and not yet released, or the
engine's own where upstream has none, as each section below says. Each is taken out once a release of
its own carries the fix, or no longer needs it.

## bevy_render 0.20.1

bevy_render as Bevy 0.20.1 has it, with one change of the engine's own, in
`src/renderer/render_context.rs`: on a Mali GPU (Arm's vendor id, 0x13B5) `PendingCommandBuffers`
finishes the frame's command encoders one after another on the render thread, where Bevy finishes
them in parallel on the compute task pool, and so it is made from the world (`FromWorld`, which
reads the adapter's vendor) in place of `Default`. Nothing else of it is changed.

wgpu 30 records a pass's Vulkan commands when its encoder finishes, so Bevy records each pass's
command buffer on a thread of its own, at once. Where a camera samples the main texture for a window
before another camera's passes load it, as two cameras on one window do, Arm's drivers r38p1
(Mali-G68, a Galaxy A16) and r54p3 (Mali-G715, a Pixel 8a) then sometimes show whole tiles of a pass
black for one frame, the interface's most often. Synchronization validation finds no hazard, and the
same passes recorded on one thread never show it:
[abyssengine-net/MaliGpuBug](https://github.com/abyssengine-net/MaliGpuBug), and the engine's
[issue #1](https://github.com/abyssengine-net/AbyssEngine/issues/1). Measured on the Galaxy A16 with a
two-camera 2D game, one build, the change switched off and on in turns, three 30 s screen recordings
each: in parallel 28 frames with black tiles in 5143, in order none in 5136, at the same frame rate.

Only a game built for Android uses it, as its player's crate names it
(`dotnet/build/player-android/Cargo.toml.in`). When Bevy is updated, make the same change to that
version's crate, until a Bevy release finishes them in order on Mali itself or Arm's drivers no
longer need it; then take out the folder and its line in that template.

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

The on-screen keyboard, the engine's own as well (`src/platform/ios.rs`, `ScreenKeyboard` and
`ScreenKeyboardHeight`; `src/platform_impl/ios/view.rs`, `KeyboardField`), which winit 0.30.13 shows
for any text field, by making its view of the game the first responder, but cannot set. The keyboard is
shown for a hidden `UITextField` in that view instead, whose kind, secure entry, Done,
`textContentType` and AutoFill are UIKit's own: `WindowExtIOS::set_screen_keyboard` sets its
`UIKeyboardType`, Done for its return key, no capitals or corrections for an address or a password,
secure entry for a password or a PIN, the password content type for a password, and a bar with the
system's Done as the `inputAccessoryView` of a number, decimal, phone or PIN pad, which has no return
key. Two such fields take turns: a keyboard shown changes as the other field, made the new kind,
becomes the first responder, as UIKit changes the keyboard between two of an app's text fields; a
responder's own keyboard reloaded while shown (`reloadInputViews`), or closed and shown again, left
UIKit's host of the keyboard over the window once it closed, taking every touch (iOS 26.1 in the
simulator, iOS 26.7 on an iPhone 16e), when the game's view took the keys itself (`UIKeyInput`). That view is never the first responder now:
allowed, UIKit made it one as soon as a field in it resigned, and it showed a keyboard of its own. A
key typed into a field is told as the key winit tells for the view (`insertText:`, `deleteBackward`),
and a change made otherwise, a suggestion, a word composed, dictation or AutoFill, as what it takes
away and adds; the return key and Done are Enter with no key under it, where upstream gives a line
break typed. `WindowExtIOS::screen_keyboard_height` is how far up the keyboard reaches now, where it
is sliding to and how far along its slide it is: `UIKeyboardWillChangeFrameNotification`'s end frame
in the view's coordinates, and the slide followed by an unseen view of the patch's that UIKit animates
with the keyboard's own duration and curve (a private curve, 7, given only as a number), read from
its presentation layer each frame. It adds `NSDictionary`, `NSNotification` and `NSValue` among
objc2-foundation's features and `UIBarButtonItem`, `UIBarCommon`, `UIBarItem`, `UIControl`,
`UITextField` and `UIToolbar` among objc2-ui-kit's. The engine's side is
`abyss-core/src/ui/keyboard/ios.rs`.

Whether the game's view is shown (`src/platform/ios.rs` and `src/platform_impl/ios/window.rs`,
`WindowExtIOS::is_view_shown`): in its window, with no view controller presented over it full
screen or over its context, as an ad is; UIKit takes the presenting view out of its window for such
a one once it has slid in. The engine draws nothing to a window whose view is not shown, and wakes
its frames by time meanwhile (`abyss-core/src/display/covered.rs`). And a view out of its window is
redrawn by the event loop (`src/platform_impl/ios/window.rs`, `request_redraw`;
`src/platform_impl/ios/app_state.rs`, `queue_out_of_window_redraw`), with the redraws of views
backed by a Metal layer at the end of the next pass of the run loop: UIKit calls `drawRect:` only on a
view in a window, and winit 0.30.13 asks the view itself whether it is a Metal layer, which a view
never is, so Bevy's view, whose Metal layer is wgpu's sublayer, was redrawn by UIKit alone, and the
game had no frames while an ad covered it. Kept in a list apart from winit's queue of those, as Bevy
asks for the next redraw while redraws are being made, which that queue refuses ("redraw queued while
processing redraws").

The application's delegate (`src/platform/ios.rs` and `src/platform_impl/ios/event_loop.rs`,
`use_application_delegate`): the name of a class UIKit makes the application's delegate of, given to
`UIApplicationMain` where the app has a class of that name. winit 0.30.13 sets no delegate, as it
follows the app by notifications, so what UIKit tells only a delegate, such as a push device token,
reached no code. The engine names the delegate a game's build writes where a package's Swift asks for
UIKit's callbacks (`abyss-core/src/window.rs`, `dotnet/build/ios/AbyssDelegates.swift`). Nothing else
of the crate changed.

Only a game built for iOS uses it, as its player's manifest is given `dotnet/build/player/ios-patch.toml`
after the rest; the editor and every other build use winit as published. A winit 0.30 release
that carries #4723 still lacks the keyboard, `is_view_shown`, the redraw of a view out of its
window and the application's delegate: the patch is then that release with those and the window's order applied, until winit can set the keyboard itself, when the folder, that
file and the line of `dotnet/build/Abyss.Game.targets` that writes it go.
