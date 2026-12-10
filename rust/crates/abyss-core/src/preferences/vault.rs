//! Where each platform keeps a game's protected preferences' key safe ([`super::protected`]): what
//! only the player's own account on their own device opens.
//!
//! - Windows: the key wrapped by DPAPI (`CryptProtectData`), which only the same user on the same
//!   machine unwraps, kept in the player's folder.
//! - macOS and iOS: the key itself in the Keychain, as a generic password of the game's, kept on
//!   this device alone (`kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly`), never synced. On macOS
//!   only for a game signed by an Apple Developer team: the login keychain trusts the app that kept
//!   an item by its designated requirement, for an app signed ad hoc its code's hash, which each
//!   new version has another of, so every update would ask the player for their login password,
//!   the game waiting meanwhile. A game signed ad hoc keeps its key as a Linux does.
//! - Android: the key wrapped by an AES key of Android's keystore, which never leaves it, kept in
//!   the player's folder (`AbyssActivity.abyssWrapKey`, `dotnet/build/android/AbyssActivity.java`).
//!   A backup restored on another phone has the wrapping but not the keystore's key, so it opens
//!   nothing there.
//! - Elsewhere, a Linux and a browser: none, and the key is kept in the player's folder as it is,
//!   which a browser's page keeps sealed in its storage (`protected`).

use crate::encryption::KEY;

/// How a key was kept.
#[allow(
    dead_code,
    reason = "each platform keeps a key one way: Windows and Android wrap it, Apple's store it, the rest keep it nowhere"
)]
pub(super) enum Kept {
    /// In the platform's own store, which gives it back by [`kept`].
    InStore,
    /// Wrapped by the platform, the wrapping to keep in the player's folder and give [`unwrap`].
    Wrapped(Vec<u8>),
    /// Nowhere: this platform has no safe place, and the key is kept as it is.
    Nowhere,
}

/// The game a key is the key of, as the platform's store names it: its company and its product.
pub(super) fn service(company: &str, product: &str) -> String {
    format!("AbyssEngine/{company}/{product}")
}

#[cfg(target_os = "windows")]
pub(super) use windows::{keep, kept, unwrap};

#[cfg(any(target_os = "macos", target_os = "ios"))]
pub(super) use apple::{keep, kept, unwrap};

#[cfg(all(test, target_os = "macos"))]
pub(super) use apple::signed_by_a_team;

#[cfg(target_os = "android")]
pub(super) use android::{keep, kept, unwrap};

#[cfg(not(any(
    target_os = "windows",
    target_os = "macos",
    target_os = "ios",
    target_os = "android"
)))]
pub(super) use none::{keep, kept, unwrap};

/// A key of [`KEY`] bytes, or why `bytes` are none: what a platform's own store gave back.
#[cfg(any(target_os = "windows", target_os = "macos", target_os = "ios", target_os = "android"))]
fn key_of(bytes: &[u8]) -> Result<[u8; KEY], String> {
    bytes
        .try_into()
        .map_err(|_| format!("what was kept is {} bytes long, not a key's {KEY}", bytes.len()))
}

#[cfg(target_os = "windows")]
mod windows {
    use windows_sys::Win32::Foundation::LocalFree;
    use windows_sys::Win32::Security::Cryptography::{
        CRYPT_INTEGER_BLOB, CRYPTPROTECT_UI_FORBIDDEN, CryptProtectData, CryptUnprotectData,
    };

    use super::{KEY, Kept, key_of};

    /// What DPAPI mixes in beside the user's own secret, so a key wrapped for something else of
    /// theirs is never unwrapped as this.
    const ENTROPY: &[u8] = b"AbyssEngine protected preferences";

    /// A blob of `bytes`, which DPAPI reads and does not write.
    fn blob(bytes: &[u8]) -> CRYPT_INTEGER_BLOB {
        CRYPT_INTEGER_BLOB { cbData: bytes.len() as u32, pbData: bytes.as_ptr().cast_mut() }
    }

    /// The bytes DPAPI wrote to `out`, freed as it asks (`LocalFree`).
    fn taken(out: CRYPT_INTEGER_BLOB) -> Vec<u8> {
        // SAFETY: DPAPI wrote `cbData` bytes at `pbData`, allocated with `LocalAlloc`, which nothing
        // else holds.
        let bytes = unsafe { std::slice::from_raw_parts(out.pbData, out.cbData as usize) }.to_vec();
        // SAFETY: as above, freed once, here.
        unsafe { LocalFree(out.pbData.cast()) };
        bytes
    }

    pub(in super::super) fn kept(_service: &str) -> Result<Option<[u8; KEY]>, String> {
        Ok(None)
    }

    pub(in super::super) fn keep(_service: &str, key: &[u8; KEY]) -> Result<Kept, String> {
        let mut out = CRYPT_INTEGER_BLOB { cbData: 0, pbData: std::ptr::null_mut() };
        // SAFETY: every blob is of bytes that outlive the call; no description, prompt or
        // reservation; `out` is written by DPAPI, and taken below.
        let done = unsafe {
            CryptProtectData(
                &blob(key),
                std::ptr::null(),
                &blob(ENTROPY),
                std::ptr::null(),
                std::ptr::null(),
                CRYPTPROTECT_UI_FORBIDDEN,
                &mut out,
            )
        };
        if done == 0 {
            return Err(format!("DPAPI refused to wrap it: {}", std::io::Error::last_os_error()));
        }
        Ok(Kept::Wrapped(taken(out)))
    }

    pub(in super::super) fn unwrap(wrapped: &[u8]) -> Result<[u8; KEY], String> {
        let mut out = CRYPT_INTEGER_BLOB { cbData: 0, pbData: std::ptr::null_mut() };
        // SAFETY: as in `keep`.
        let done = unsafe {
            CryptUnprotectData(
                &blob(wrapped),
                std::ptr::null_mut(),
                &blob(ENTROPY),
                std::ptr::null(),
                std::ptr::null(),
                CRYPTPROTECT_UI_FORBIDDEN,
                &mut out,
            )
        };
        if done == 0 {
            return Err(format!(
                "DPAPI refused to unwrap it, as for another user or another machine: {}",
                std::io::Error::last_os_error()
            ));
        }
        key_of(&taken(out))
    }
}

#[cfg(any(target_os = "macos", target_os = "ios"))]
mod apple {
    use core::ffi::c_void;
    use std::ptr;

    use super::{KEY, Kept, key_of};

    /// A Core Foundation object.
    type Object = *const c_void;

    // Core Foundation's and the Security framework's own declarations (CFDictionary.h,
    // CFString.h, CFData.h, SecItem.h): each object a pointer, each constant one read once.
    #[link(name = "CoreFoundation", kind = "framework")]
    unsafe extern "C" {
        static kCFTypeDictionaryKeyCallBacks: u8;
        static kCFTypeDictionaryValueCallBacks: u8;
        static kCFBooleanTrue: Object;
        fn CFDictionaryCreate(
            allocator: Object,
            keys: *const Object,
            values: *const Object,
            count: isize,
            key_callbacks: *const c_void,
            value_callbacks: *const c_void,
        ) -> Object;
        fn CFStringCreateWithBytes(
            allocator: Object,
            bytes: *const u8,
            length: isize,
            encoding: u32,
            external: u8,
        ) -> Object;
        fn CFDataCreate(allocator: Object, bytes: *const u8, length: isize) -> Object;
        fn CFDataGetLength(data: Object) -> isize;
        fn CFDataGetBytePtr(data: Object) -> *const u8;
        fn CFRelease(object: Object);
    }

    // SecCode.h, macOS's alone.
    #[cfg(target_os = "macos")]
    #[link(name = "Security", kind = "framework")]
    unsafe extern "C" {
        static kSecCodeInfoTeamIdentifier: Object;
        fn SecCodeCopySelf(flags: u32, code: *mut Object) -> i32;
        fn SecCodeCopySigningInformation(code: Object, flags: u32, information: *mut Object)
        -> i32;
    }

    #[cfg(target_os = "macos")]
    #[link(name = "CoreFoundation", kind = "framework")]
    unsafe extern "C" {
        fn CFDictionaryGetValue(dictionary: Object, key: Object) -> Object;
    }

    /// `kSecCSSigningInformation`: what a signature says of who signed it.
    #[cfg(target_os = "macos")]
    const SIGNING_INFORMATION: u32 = 1 << 1;

    #[link(name = "Security", kind = "framework")]
    unsafe extern "C" {
        static kSecClass: Object;
        static kSecClassGenericPassword: Object;
        static kSecAttrService: Object;
        static kSecAttrAccount: Object;
        static kSecAttrAccessible: Object;
        static kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly: Object;
        static kSecValueData: Object;
        static kSecReturnData: Object;
        static kSecMatchLimit: Object;
        static kSecMatchLimitOne: Object;
        fn SecItemAdd(attributes: Object, result: *mut Object) -> i32;
        fn SecItemCopyMatching(query: Object, result: *mut Object) -> i32;
    }

    /// `kCFStringEncodingUTF8`.
    const UTF8: u32 = 0x0800_0100;

    /// `errSecItemNotFound`.
    const NOT_FOUND: i32 = -25300;

    /// The item's account, under the game's service: the one key it keeps.
    const ACCOUNT: &str = "protected preferences";

    /// An object this holds, released as it is dropped.
    struct Owned(Object);

    impl Drop for Owned {
        fn drop(&mut self) {
            if !self.0.is_null() {
                // SAFETY: an object made or copied for this, released once.
                unsafe { CFRelease(self.0) };
            }
        }
    }

    fn text(text: &str) -> Owned {
        // SAFETY: `text.len()` bytes of UTF-8, copied by the call.
        Owned(unsafe {
            CFStringCreateWithBytes(ptr::null(), text.as_ptr(), text.len() as isize, UTF8, 0)
        })
    }

    /// A dictionary of `pairs`, retaining what it holds.
    fn dictionary(pairs: &[(Object, Object)]) -> Owned {
        let keys: Vec<Object> = pairs.iter().map(|pair| pair.0).collect();
        let values: Vec<Object> = pairs.iter().map(|pair| pair.1).collect();
        // SAFETY: as many keys as values, each an object; the callbacks Core Foundation gives for
        // objects, which retain what the dictionary holds.
        Owned(unsafe {
            CFDictionaryCreate(
                ptr::null(),
                keys.as_ptr(),
                values.as_ptr(),
                pairs.len() as isize,
                (&raw const kCFTypeDictionaryKeyCallBacks).cast(),
                (&raw const kCFTypeDictionaryValueCallBacks).cast(),
            )
        })
    }

    /// Whether the game runs signed by an Apple Developer team, as its own signature says: on macOS
    /// what the Keychain keeps the key for (the module's notes); asked once.
    #[cfg(target_os = "macos")]
    pub(in super::super) fn signed_by_a_team() -> bool {
        static SIGNED: std::sync::OnceLock<bool> = std::sync::OnceLock::new();
        *SIGNED.get_or_init(|| {
            let mut code: Object = ptr::null();
            // SAFETY: `code` is the running code's, released by `Owned`.
            if unsafe { SecCodeCopySelf(0, &mut code) } != 0 {
                return false;
            }
            let code = Owned(code);
            let mut information: Object = ptr::null();
            // SAFETY: a running code's object, which the call takes for its static code; what it
            // gives is a dictionary, released by `Owned`.
            if unsafe {
                SecCodeCopySigningInformation(code.0, SIGNING_INFORMATION, &mut information)
            } != 0
            {
                return false;
            }
            let information = Owned(information);
            // SAFETY: a key of the dictionary's, read while it is held; the value is not retained.
            !unsafe { CFDictionaryGetValue(information.0, kSecCodeInfoTeamIdentifier) }.is_null()
        })
    }

    /// Whether the Keychain keeps the key: on iOS always; on macOS for a game signed by a team.
    fn keychain() -> bool {
        #[cfg(target_os = "macos")]
        return signed_by_a_team();
        #[cfg(not(target_os = "macos"))]
        true
    }

    pub(in super::super) fn kept(service: &str) -> Result<Option<[u8; KEY]>, String> {
        if !keychain() {
            return Ok(None);
        }
        let (service, account) = (text(service), text(ACCOUNT));
        // SAFETY: the framework's constants, read as they are.
        let query = unsafe {
            dictionary(&[
                (kSecClass, kSecClassGenericPassword),
                (kSecAttrService, service.0),
                (kSecAttrAccount, account.0),
                (kSecReturnData, kCFBooleanTrue),
                (kSecMatchLimit, kSecMatchLimitOne),
            ])
        };
        let mut found: Object = ptr::null();
        // SAFETY: a query of the keys SecItem.h names; `found` is a copy, released by `Owned`.
        match unsafe { SecItemCopyMatching(query.0, &mut found) } {
            0 => {
                let data = Owned(found);
                // SAFETY: what a query returning its data finds is a CFData, read while held.
                let bytes = unsafe {
                    std::slice::from_raw_parts(
                        CFDataGetBytePtr(data.0),
                        CFDataGetLength(data.0) as usize,
                    )
                };
                key_of(bytes).map(Some)
            }
            NOT_FOUND => Ok(None),
            status => Err(format!("the Keychain refused to read it ({status})")),
        }
    }

    pub(in super::super) fn keep(service: &str, key: &[u8; KEY]) -> Result<Kept, String> {
        if !keychain() {
            return Ok(Kept::Nowhere);
        }
        let (service, account) = (text(service), text(ACCOUNT));
        // SAFETY: the key's bytes, copied by the call.
        let data = Owned(unsafe { CFDataCreate(ptr::null(), key.as_ptr(), KEY as isize) });
        // SAFETY: the framework's constants, read as they are.
        let attributes = unsafe {
            dictionary(&[
                (kSecClass, kSecClassGenericPassword),
                (kSecAttrService, service.0),
                (kSecAttrAccount, account.0),
                (kSecValueData, data.0),
                (kSecAttrAccessible, kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly),
            ])
        };
        // SAFETY: attributes of the keys SecItem.h names; nothing returned.
        match unsafe { SecItemAdd(attributes.0, ptr::null_mut()) } {
            0 => Ok(Kept::InStore),
            status => Err(format!("the Keychain refused to keep it ({status})")),
        }
    }

    pub(in super::super) fn unwrap(_wrapped: &[u8]) -> Result<[u8; KEY], String> {
        Err("the Keychain keeps a key whole, never wrapped in a file".to_owned())
    }
}

#[cfg(target_os = "android")]
mod android {
    use jni::objects::{JByteArray, JObject, JValue};
    use jni::{jni_sig, jni_str};

    use super::{KEY, Kept, key_of};
    use crate::android::with_activity;

    /// What the activity's method gives `bytes`: `abyssWrapKey` or `abyssUnwrapKey`.
    fn call(method: &'static jni::strings::JNIStr, bytes: &[u8]) -> Option<Vec<u8>> {
        with_activity(|env, activity| {
            let given = JObject::from(env.byte_array_from_slice(bytes)?);
            let out = env
                .call_method(activity, method, jni_sig!("([B)[B"), &[JValue::Object(&given)])?
                .l()?;
            if out.is_null() {
                return Ok(None);
            }
            // SAFETY: what the method returns is a byte[], a local reference of this frame's that
            // nothing else holds.
            let out = unsafe { JByteArray::from_raw(env, out.into_raw()) };
            Ok(Some(env.convert_byte_array(&out)?))
        })
        .flatten()
    }

    pub(in super::super) fn kept(_service: &str) -> Result<Option<[u8; KEY]>, String> {
        Ok(None)
    }

    pub(in super::super) fn keep(_service: &str, key: &[u8; KEY]) -> Result<Kept, String> {
        call(jni_str!("abyssWrapKey"), key)
            .map(Kept::Wrapped)
            .ok_or_else(|| "Android's keystore refused to wrap it".to_owned())
    }

    pub(in super::super) fn unwrap(wrapped: &[u8]) -> Result<[u8; KEY], String> {
        let key = call(jni_str!("abyssUnwrapKey"), wrapped).ok_or_else(|| {
            "Android's keystore refused to unwrap it, as on another phone".to_owned()
        })?;
        key_of(&key)
    }
}

#[cfg(not(any(
    target_os = "windows",
    target_os = "macos",
    target_os = "ios",
    target_os = "android"
)))]
mod none {
    use super::{KEY, Kept};

    pub(in super::super) fn kept(_service: &str) -> Result<Option<[u8; KEY]>, String> {
        Ok(None)
    }

    pub(in super::super) fn keep(_service: &str, _key: &[u8; KEY]) -> Result<Kept, String> {
        Ok(Kept::Nowhere)
    }

    pub(in super::super) fn unwrap(_wrapped: &[u8]) -> Result<[u8; KEY], String> {
        Err("this platform wraps no key".to_owned())
    }
}
