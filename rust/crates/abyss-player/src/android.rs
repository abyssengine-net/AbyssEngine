//! A built game on Android, started by its activity.
//!
//! Android starts a game's activity — Google's GameActivity, which the build's Gradle project names
//! — and the activity loads `libmain.so`, this player with the game's C# and its Rust in one
//! library, and calls its `android_main` on a thread of its own: the game's `main`. So the C# is
//! handed the command line an executable would have, the pack named as where the APK keeps it, as
//! it is (`abyss_core::pack::IN_ARCHIVE`), read in place with nothing copied out.
//!
//! The APK is found from where this library's own code is: Android maps a library it reads out of
//! the APK, as the build keeps them, from the APK itself.
//!
//! What the game writes to its standard output and error goes to Android's log, as Android gives
//! them to nothing (`abyss_core::logcat`).
//!
//! .NET's HTTPS and certificate checks trust the certificate authorities in the folders
//! `SSL_CERT_DIR` names, as OpenSSL's do on Linux, and Android has none of a Linux's: they are
//! Android's own, as an app trusts them — Conscrypt's module, which Google updates, from Android 14,
//! and the system's — not those a phone's owner added, which an app trusts only where it says so.

use std::ffi::{CString, c_char};
use std::path::PathBuf;

use bevy_android::android_activity::AndroidApp;

/// Where the build puts the game's pack in its APK.
const PACK: &str = "assets/game.abypack";

/// Where Android keeps the certificate authorities an app trusts: Conscrypt's module from Android
/// 14, the system's before and since.
const CERTIFICATES: [&str; 2] =
    ["/apex/com.android.conscrypt/cacerts", "/system/etc/security/cacerts"];

/// Plays the game, as its activity starts it: the app given to Bevy's window, the app's own folder
/// made the home .NET and the engine keep a player's data in, Android's certificate authorities
/// those .NET trusts, and the game's C# handed the pack.
#[unsafe(no_mangle)]
fn android_main(app: AndroidApp) {
    abyss_core::logcat::take_standard_streams();
    if let Some(files) = app.internal_data_path() {
        // SAFETY: as the game starts, before anything of it runs on another thread.
        unsafe { std::env::set_var("HOME", &files) };
    }
    if std::env::var_os("SSL_CERT_DIR").is_none() {
        let folders: Vec<&str> = CERTIFICATES
            .into_iter()
            .filter(|folder| std::path::Path::new(folder).is_dir())
            .collect();
        if !folders.is_empty() {
            // SAFETY: as above.
            unsafe { std::env::set_var("SSL_CERT_DIR", folders.join(":")) };
        }
    }
    let _ = bevy_android::ANDROID_APP.set(app);

    let Some(apk) = apk() else {
        eprintln!(
            "player: the APK this game was loaded from is not found, so there is no pack to play"
        );
        return;
    };
    let pack = format!("{}{}{PACK}", apk.display(), abyss_core::pack::IN_ARCHIVE);
    let arguments: Vec<CString> = ["game", "--pack", &pack]
        .iter()
        .map(|argument| CString::new(*argument).expect("no zero in it"))
        .collect();
    let pointers: Vec<*const c_char> = arguments.iter().map(|argument| argument.as_ptr()).collect();

    // SAFETY: as in `crate::run`.
    let code = unsafe { crate::abyss_game_main(pointers.len() as i32, pointers.as_ptr()) };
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
