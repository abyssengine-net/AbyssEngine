//! A built game on Android, started by its activity.
//!
//! Android starts a game's activity (Google's GameActivity, which the build's Gradle project
//! names), and the activity loads `libmain.so`, this player with the game's C# and Rust in one
//! library, and calls its `android_main` on a dedicated thread: the game's `main`. So the C# gets
//! the command line an executable would, with the pack named where the APK stores it
//! (`abyss_core::pack::IN_ARCHIVE`), read in place with nothing extracted, and after it what the
//! intent that started the activity gave, as Build And Run gives the address of the add-ons it
//! serves.
//!
//! The APK is found from this library's own code address: Android maps a library it loads from
//! the APK, as the build stores them, from the APK itself. Installed from an App Bundle, that APK
//! is the split holding the processor's libraries, and the pack is in the base APK beside it
//! (`crate::apk`).
//!
//! What the game writes to standard output and error goes to Android's log, since Android sends
//! them nowhere (`abyss_core::logcat`).
//!
//! .NET's cryptography and HTTPS are Android's own, reached through Java, with the certificate
//! authorities an app trusts: its library is told the Java VM once, as the game's library loads
//! (`JNI_OnLoad`), and its Java's one native method is bound to it as the game starts, before any
//! of the game runs.

use std::ffi::{CString, c_void};
use std::path::PathBuf;

use bevy_android::android_activity::AndroidApp;

/// Where the build puts the game's pack in its APK.
const PACK: &str = "assets/game.abypack";

/// The string array extra of the intent that started the game holding more of its command line,
/// as Build And Run starts it (`AndroidRunner.ArgumentsExtra` in the editor).
const ARGUMENTS: &str = "abyss.arguments";

unsafe extern "C" {
    /// .NET's cryptography's start on Android, its library's own `JNI_OnLoad` where it is a library
    /// of its own: it keeps the Java VM and looks up the Java classes and methods it calls, its own
    /// among them, which the build puts in the app.
    fn AndroidCryptoNative_InitLibraryOnLoad(vm: *mut c_void, reserved: *mut c_void) -> i32;

    /// The native method of .NET's Java that checks a server's certificate for HTTPS
    /// (`DotnetProxyTrustManager.verifyRemoteCertificate`): ART looks it up by its name in a library
    /// of its own, and in the game's library, which exports only Rust's, it is not seen.
    fn Java_net_dot_android_crypto_DotnetProxyTrustManager_verifyRemoteCertificate(
        env: *mut c_void,
        class: *mut c_void,
        stream: i64,
    ) -> u8;
}

/// What ART calls as the activity loads the game's library, on the activity's thread: .NET's
/// cryptography started there, where the app's class loader finds its Java, as a thread of the
/// game's own would not. Its answer is the version of JNI the library needs.
#[unsafe(no_mangle)]
extern "system" fn JNI_OnLoad(vm: *mut c_void, reserved: *mut c_void) -> i32 {
    // SAFETY: the Java VM and the word ART gives a library's JNI_OnLoad, as the start expects them.
    unsafe { AndroidCryptoNative_InitLibraryOnLoad(vm, reserved) }
}

/// Plays the game, as its activity starts it: the app given to Bevy's window, the app's own folder
/// made the home .NET and the engine keep a player's data in, .NET's Java's native method bound,
/// and the game's C# handed the pack.
#[unsafe(no_mangle)]
fn android_main(app: AndroidApp) {
    abyss_core::logcat::take_standard_streams();
    if let Some(files) = app.internal_data_path() {
        // SAFETY: as the game starts, before anything of it runs on another thread.
        unsafe { std::env::set_var("HOME", &files) };
    }
    let _ = bevy_android::ANDROID_APP.set(app);

    // SAFETY: the method's own function, taking what its Java declares, `(J)Z`.
    let bound = unsafe {
        abyss_core::java::register(
            "net.dot.android.crypto.DotnetProxyTrustManager",
            "verifyRemoteCertificate",
            "(J)Z",
            Java_net_dot_android_crypto_DotnetProxyTrustManager_verifyRemoteCertificate
                as *mut c_void,
        )
    };
    if let Err(error) = bound {
        eprintln!("player: .NET's HTTPS cannot check a server's certificate: {error:?}");
    }

    let Some(apk) = apk() else {
        eprintln!(
            "player: the APK this game was loaded from is not found, so there is no pack to play"
        );
        return;
    };
    let apk = crate::apk::holding_assets(&apk);
    let pack = format!("{}{}{PACK}", apk.display(), abyss_core::pack::IN_ARCHIVE);
    let given = abyss_core::java::intent_strings(ARGUMENTS).unwrap_or_else(|error| {
        eprintln!("player: what the game was started with is not read: {error:?}");
        Vec::new()
    });
    let arguments: Vec<CString> = ["game".to_owned(), "--pack".to_owned(), pack]
        .into_iter()
        .chain(given)
        .filter_map(|argument| CString::new(argument).ok())
        .collect();
    let code = crate::call_game(&arguments);
    println!("player: the game ended with {code}");
}

/// The APK this library was loaded from: the file the code of this function is mapped from, or,
/// where Android copied the library out of it, the APK the app's process has mapped.
fn apk() -> Option<PathBuf> {
    let maps = std::fs::read_to_string("/proc/self/maps").ok()?;
    let here = apk as *const () as usize;
    let mut mapped = None;
    for line in maps.lines() {
        let mut fields = line.split_whitespace();
        let Some((from, to)) = fields.next().and_then(|range| range.split_once('-')) else {
            continue;
        };
        let Some(path) = fields.nth(4).filter(|path| path.ends_with(".apk")) else {
            continue;
        };
        let (Ok(from), Ok(to)) = (usize::from_str_radix(from, 16), usize::from_str_radix(to, 16))
        else {
            continue;
        };
        if (from..to).contains(&here) {
            return Some(PathBuf::from(path));
        }
        if path.ends_with("/base.apk") {
            mapped.get_or_insert_with(|| PathBuf::from(path));
        }
    }
    mapped
}
