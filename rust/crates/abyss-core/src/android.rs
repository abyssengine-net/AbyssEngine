//! The game's activity on Android, `AbyssActivity` (`dotnet/build/android/AbyssActivity.java`),
//! called through JNI for what winit does not read there: the display's refresh rates
//! (`crate::display`), how the phone writes numbers (`crate::localization::system`) and its
//! on-screen keyboard (`crate::ui::keyboard`).

use jni::objects::JObject;
use jni::{Env, JavaVM};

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
