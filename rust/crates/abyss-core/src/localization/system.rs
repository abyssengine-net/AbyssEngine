//! How the player's system writes a number: its decimal separator and its digits, read from the
//! system's own settings, where the player may have changed them by hand, not guessed from its
//! language. A number field writes a number the game gives it this way (`crate::ui::entry`).
//!
//! Each system is asked once, as the first field needs it: Windows' region settings, macOS's and
//! iOS's Language and Region, Linux's `LC_NUMERIC` (which the desktop's Formats setting sets for
//! the session), Android's `DecimalFormatSymbols` and the browser's `Intl.NumberFormat`. A system
//! that says nothing usable gives `.` and Latin digits.

use std::sync::OnceLock;

use bevy_ecs::resource::Resource;

/// How the player's system writes a number.
#[derive(Resource, Clone, Copy, Debug, PartialEq, Eq)]
pub struct SystemNumbers {
    /// What stands between a number's whole part and its fraction: `.`, `,` or U+066B.
    pub separator: char,
    /// Its digit zero, the other nine after it: `0`, or U+0660 where the system writes Arabic
    /// digits.
    pub zero: char,
}

impl Default for SystemNumbers {
    fn default() -> Self {
        Self { separator: '.', zero: '0' }
    }
}

impl SystemNumbers {
    /// What a system said, where it is one a field can write: a separator a keyboard types, and the
    /// zero of a script's ten digits.
    pub(super) fn told(separator: Option<char>, zero: Option<char>) -> Self {
        let fallback = Self::default();
        Self {
            separator: separator
                .filter(|separator| crate::ui::entry::SEPARATORS.contains(separator))
                .unwrap_or(fallback.separator),
            zero: zero
                .filter(|&zero| crate::ui::entry::digit_value(zero) == Some(0))
                .unwrap_or(fallback.zero),
        }
    }
}

/// How the player's system writes a number, asked once.
pub fn system_numbers() -> SystemNumbers {
    static READ: OnceLock<SystemNumbers> = OnceLock::new();
    *READ.get_or_init(|| {
        let (separator, zero) = read();
        SystemNumbers::told(separator, zero)
    })
}

/// Windows' region settings: `LOCALE_SDECIMAL`, and the native digits where the player has digit
/// substitution set to them (`LOCALE_IDIGITSUBSTITUTION` 2), Latin ones otherwise, as Windows
/// itself writes numbers.
#[cfg(windows)]
fn read() -> (Option<char>, Option<char>) {
    use windows_sys::Win32::Globalization::{
        GetLocaleInfoEx, LOCALE_IDIGITSUBSTITUTION, LOCALE_SDECIMAL, LOCALE_SNATIVEDIGITS,
    };

    let info = |kind: u32| {
        let mut buffer = [0u16; 16];
        // SAFETY: a null name is the user's own locale (LOCALE_NAME_USER_DEFAULT), with what they
        // changed of it; the buffer's length is given in characters, and what is written ends in a
        // nul, counted in what is returned.
        let written = unsafe {
            GetLocaleInfoEx(std::ptr::null(), kind, buffer.as_mut_ptr(), buffer.len() as i32)
        };
        (written > 0).then(|| String::from_utf16_lossy(&buffer[..written as usize - 1]))
    };
    let separator = info(LOCALE_SDECIMAL).and_then(|text| text.chars().next());
    let native = info(LOCALE_IDIGITSUBSTITUTION).is_some_and(|text| text == "2");
    let zero = native.then(|| info(LOCALE_SNATIVEDIGITS)).flatten().and_then(|t| t.chars().next());
    (separator, zero)
}

/// macOS's and iOS's Language and Region: the current locale's decimal separator, and the zero its
/// number formatter writes, which is Arabic's where the locale's numbers are. CoreFoundation's C
/// calls, which every app on either is linked with.
#[cfg(any(target_os = "macos", target_os = "ios"))]
fn read() -> (Option<char>, Option<char>) {
    use std::ffi::c_void;

    type CFTypeRef = *const c_void;

    #[link(name = "CoreFoundation", kind = "framework")]
    unsafe extern "C" {
        static kCFLocaleDecimalSeparator: CFTypeRef;
        fn CFLocaleCopyCurrent() -> CFTypeRef;
        fn CFLocaleGetValue(locale: CFTypeRef, key: CFTypeRef) -> CFTypeRef;
        fn CFNumberFormatterCreate(
            allocator: CFTypeRef,
            locale: CFTypeRef,
            style: isize,
        ) -> CFTypeRef;
        fn CFNumberFormatterCreateStringWithValue(
            allocator: CFTypeRef,
            formatter: CFTypeRef,
            number_type: isize,
            value: *const c_void,
        ) -> CFTypeRef;
        fn CFStringGetLength(string: CFTypeRef) -> isize;
        fn CFStringGetCharacterAtIndex(string: CFTypeRef, index: isize) -> u16;
        fn CFRelease(object: CFTypeRef);
    }

    /// `kCFNumberFormatterNoStyle`: digits alone, no grouping.
    const NO_STYLE: isize = 0;
    /// `kCFNumberSInt32Type`.
    const SINT32: isize = 3;

    // The first character of a CFString, where it has one and it is one UTF-16 unit; every
    // separator and zero digit a field writes is.
    let first = |string: CFTypeRef| {
        // SAFETY: `string` is a CFString CoreFoundation gave, still held.
        (!string.is_null() && unsafe { CFStringGetLength(string) } > 0)
            .then(|| char::from_u32(u32::from(unsafe { CFStringGetCharacterAtIndex(string, 0) })))
            .flatten()
    };
    // SAFETY: each call is given what CoreFoundation's headers ask; what a Copy or Create call
    // gives is released once, and what a Get call gives is the locale's, released with it.
    unsafe {
        let locale = CFLocaleCopyCurrent();
        if locale.is_null() {
            return (None, None);
        }
        let separator = first(CFLocaleGetValue(locale, kCFLocaleDecimalSeparator));
        let formatter = CFNumberFormatterCreate(std::ptr::null(), locale, NO_STYLE);
        let mut zero = None;
        if !formatter.is_null() {
            let nothing: i32 = 0;
            let written = CFNumberFormatterCreateStringWithValue(
                std::ptr::null(),
                formatter,
                SINT32,
                (&raw const nothing).cast(),
            );
            zero = first(written);
            if !written.is_null() {
                CFRelease(written);
            }
            CFRelease(formatter);
        }
        CFRelease(locale);
        (separator, zero)
    }
}

/// Linux's `LC_NUMERIC`, read as `setlocale(LC_NUMERIC, "")` would read it (`LC_ALL`, `LC_NUMERIC`,
/// `LANG`) into a locale of its own: `setlocale` itself would change how every C library in the
/// process writes and reads numbers. Latin digits, which glibc's locales write numbers in.
#[cfg(all(target_os = "linux", not(target_os = "android")))]
fn read() -> (Option<char>, Option<char>) {
    // SAFETY: an empty name asks for the environment's locale; a null base makes a new one, freed
    // here, and what nl_langinfo_l gives is that locale's, read before it is.
    unsafe {
        let locale = libc::newlocale(libc::LC_NUMERIC_MASK, c"".as_ptr(), std::ptr::null_mut());
        if locale.is_null() {
            return (None, None);
        }
        let radix = libc::nl_langinfo_l(libc::RADIXCHAR, locale);
        let separator = (!radix.is_null())
            .then(|| std::ffi::CStr::from_ptr(radix).to_str().ok()?.chars().next())
            .flatten();
        libc::freelocale(locale);
        (separator, None)
    }
}

/// Android's `DecimalFormatSymbols` for the phone's locale, asked of the game's activity:
/// `AbyssActivity.abyssNumberFormat`, the separator and the zero digit, in that order.
#[cfg(target_os = "android")]
fn read() -> (Option<char>, Option<char>) {
    use jni::objects::JString;
    use jni::{jni_sig, jni_str};

    let told = crate::android::with_activity(|env, activity| {
        let told = env
            .call_method(
                activity,
                jni_str!("abyssNumberFormat"),
                jni_sig!("()Ljava/lang/String;"),
                &[],
            )?
            .l()?;
        // SAFETY: what `abyssNumberFormat` returns is a String, a local reference nothing else
        // holds.
        let told = unsafe { JString::from_raw(env, told.into_raw()) };
        told.try_to_string(env)
    });
    let told = told.unwrap_or_default();
    let mut told = told.chars();
    (told.next(), told.next())
}

/// The browser's `Intl.NumberFormat`, which follows the language the browser is set to, asked of
/// the page: `abyssNumberFormat` in `abyss-web.js`, the separator and the zero digit. A page older
/// than the function says nothing.
#[cfg(all(not(test), target_arch = "wasm32"))]
fn read() -> (Option<char>, Option<char>) {
    use wasm_bindgen::prelude::{JsValue, wasm_bindgen};

    #[wasm_bindgen]
    extern "C" {
        #[wasm_bindgen(catch, js_name = abyssNumberFormat)]
        fn number_format() -> Result<String, JsValue>;
    }

    let told = number_format().unwrap_or_default();
    let mut told = told.chars();
    (told.next(), told.next())
}

#[cfg(not(any(
    windows,
    target_os = "macos",
    target_os = "ios",
    target_os = "linux",
    target_os = "android",
    all(not(test), target_arch = "wasm32"),
)))]
fn read() -> (Option<char>, Option<char>) {
    (None, None)
}
