//! The game's activity on Android, `AbyssActivity` (`dotnet/build/android/AbyssActivity.java`),
//! called through JNI for what winit does not read there: the display's refresh rates
//! (`crate::display`), how the phone writes numbers (`crate::localization::system`) and its
//! on-screen keyboard (`crate::ui::keyboard`).
//!
//! The activity's static native methods are here and in `crate::display`, which every build for
//! Android has whatever modules it leaves out: one a game's library lacks throws as the activity
//! first calls it, and the game closes. So what the keyboard tells is kept here, for the interface
//! to read where it is built in.

use std::ffi::c_void;
use std::sync::atomic::{AtomicU32, AtomicU64, Ordering};

use jni::objects::JObject;
use jni::{Env, JavaVM};

/// How far up from the bottom of the game's view the keyboard reaches, in its pixels, where it is
/// sliding to and how far along, as the activity last told: kept as one value, so a frame never
/// reads one of them from a newer telling than the others ([`told`]).
static KEYBOARD: AtomicU64 = AtomicU64::new(told(0, 0, 1.0));

/// How many times the keyboard's action key has been pressed.
static EDITOR_ACTIONS: AtomicU32 = AtomicU32::new(0);

/// How far up the keyboard reaches and where it slides to, each in 16 bits, then how far along its
/// slide it is, as one value for [`KEYBOARD`].
const fn told(covered: i32, to: i32, progress: f32) -> u64 {
    (height(covered) << 48) | (height(to) << 32) | progress.to_bits() as u64
}

/// A height in pixels as 16 bits: none below none, and no more than 16 bits hold.
const fn height(pixels: i32) -> u64 {
    if pixels < 0 {
        0
    } else if pixels > 0xFFFF {
        0xFFFF
    } else {
        pixels as u64
    }
}

/// `AbyssActivity.abyssKeyboard`, its static native method: how far up from the bottom of the
/// game's view the keyboard reaches, in its pixels, 0 as it closes; where it is sliding to; and how
/// far along its slide it is, along its own curve, 1 while it is still.
#[unsafe(no_mangle)]
pub extern "system" fn Java_net_abyssengine_AbyssActivity_abyssKeyboard(
    _env: *mut c_void,
    _class: *mut c_void,
    covered: i32,
    to: i32,
    progress: f32,
) {
    KEYBOARD.store(told(covered, to, progress), Ordering::Relaxed);
}

/// `AbyssActivity.abyssEditorAction`, its static native method: the keyboard's action key pressed.
#[unsafe(no_mangle)]
pub extern "system" fn Java_net_abyssengine_AbyssActivity_abyssEditorAction(
    _env: *mut c_void,
    _class: *mut c_void,
    _action: i32,
) {
    EDITOR_ACTIONS.fetch_add(1, Ordering::Relaxed);
}

/// How far up the keyboard reaches now and where it slides to, in the game's view's pixels, and how
/// far along its slide it is, as the activity last told.
#[cfg(feature = "ui")]
pub(crate) fn keyboard() -> (f32, f32, f32) {
    let covered = KEYBOARD.load(Ordering::Relaxed);
    ((covered >> 48) as f32, ((covered >> 32) & 0xFFFF) as f32, f32::from_bits(covered as u32))
}

/// How many times the keyboard's action key has been pressed.
#[cfg(feature = "ui")]
pub(crate) fn editor_actions() -> u32 {
    EDITOR_ACTIONS.load(Ordering::Relaxed)
}

/// What `call` gives with the activity; None where there is no activity, or the call throws, the
/// exception cleared so the thread can call Java again. Called on the thread that asks, which is
/// attached to Java's VM for it.
pub(crate) fn with_activity<T>(
    call: impl FnOnce(&mut Env, &JObject) -> jni::errors::Result<T>,
) -> Option<T> {
    let app = bevy_android::ANDROID_APP.get()?;
    // SAFETY: the VM the activity was started in, which outlives the game's threads.
    let vm = unsafe { JavaVM::from_raw(app.vm_as_ptr().cast()) };
    vm.attach_current_thread(|env| -> jni::errors::Result<Option<T>> {
        // SAFETY: a global reference to the activity, which android-activity holds while the game
        // runs; a `JObject` deletes nothing as it is dropped, and this is the only one made of it.
        let activity = unsafe { JObject::from_raw(env, app.activity_as_ptr().cast()) };
        match call(env, &activity) {
            Ok(value) => Ok(Some(value)),
            Err(_) => {
                env.exception_clear();
                Ok(None)
            }
        }
    })
    .ok()
    .flatten()
}
