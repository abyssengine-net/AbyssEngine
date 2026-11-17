//! A phone's display, read and asked of through the game's activity, as winit reads no refresh
//! rates on Android: `AbyssActivity`'s `abyssRefreshRates`, `abyssRefreshRate` and
//! `abyssPreferRefreshRate` (`dotnet/build/android/AbyssActivity.java`), called through JNI on the
//! thread that asks, which is attached to Java's VM for it.

use jni::objects::{JFloatArray, JObject};
use jni::{Env, JValue, JavaVM, jni_sig, jni_str};

/// What `call` gives with the activity; None where there is no activity, or the call throws, the
/// exception cleared so the thread can call Java again.
fn with_activity<T>(call: impl FnOnce(&mut Env, &JObject) -> jni::errors::Result<T>) -> Option<T> {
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

/// The rates the display can show the game at, in no order and maybe twice, and the one it shows
/// now, in hertz.
pub(super) fn refresh_rates() -> Option<(Vec<f32>, f32)> {
    with_activity(|env, activity| {
        let rates =
            env.call_method(activity, jni_str!("abyssRefreshRates"), jni_sig!("()[F"), &[])?.l()?;
        // SAFETY: what `abyssRefreshRates` returns is a float[], a local reference of this frame's
        // that nothing else holds.
        let rates = unsafe { JFloatArray::from_raw(env, rates.into_raw()) };
        let mut read = vec![0.0; rates.len(env)?];
        rates.get_region(env, 0, &mut read)?;
        let now =
            env.call_method(activity, jni_str!("abyssRefreshRate"), jni_sig!("()F"), &[])?.f()?;
        Ok((read, now))
    })
}

/// Asks the display to refresh at `rate`, in hertz, while the game is shown: one it shows, or 0 for
/// the phone's own choice.
pub(super) fn prefer(rate: f32) {
    let _ = with_activity(|env, activity| {
        env.call_method(
            activity,
            jni_str!("abyssPreferRefreshRate"),
            jni_sig!("(F)V"),
            &[JValue::Float(rate)],
        )?
        .v()
    });
}
