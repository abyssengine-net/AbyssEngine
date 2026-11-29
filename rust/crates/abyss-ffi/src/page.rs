//! The web page's bridge: calls between a game's C# and its page's script, and the texts they
//! carry each way.

use super::*;

thread_local! {
    /// What the page last said, for [`abyss_page_text`] to hand out: a call's answer or a settled
    /// call's text in the first, and in a call from the page its arguments, class and method.
    static PAGE_TEXT: RefCell<[String; 3]> = RefCell::new(Default::default());
}

fn keep_page_text(texts: [String; 3]) {
    PAGE_TEXT.with(|kept| *kept.borrow_mut() = texts);
}

/// Calls `function` of the game's `web/<script>.js` with `args`, `args_len` bytes of UTF-8 holding a
/// JSON array, as call `call`. Writes to `out_kind` what the page said: 0 a value, its JSON kept for
/// [`abyss_page_text`]; 1 a promise, whose answer [`abyss_page_take_settled`] takes later; 2 an
/// error, its message kept. Fails with the code for [`AbyssError::NoPage`] outside a browser. Needs
/// no world. See `abyss_core::page`.
///
/// # Safety
///
/// `script` and `function` must be valid null-terminated UTF-8 strings, `args` valid for reading
/// `args_len` bytes, and `out_kind` valid for writing an `i32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_page_call(
    script: *const c_char,
    function: *const c_char,
    args: *const u8,
    args_len: u32,
    call: u32,
    out_kind: *mut i32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on `script`.
        let script = unsafe { text_arg(script, "script") }?;
        // SAFETY: forwarded to the caller's obligation on `function`.
        let function = unsafe { text_arg(function, "function") }?;
        // SAFETY: forwarded to the caller's obligation on `args`, `args_len` bytes long.
        let args = core::str::from_utf8(unsafe { slice_from(args, args_len, "args") }?)
            .map_err(|_| AbyssError::InvalidUtf8)?;
        let (kind, text) = match abyss_core::page::call(script, function, args, call)? {
            abyss_core::page::Answer::Value(json) => (0, json),
            abyss_core::page::Answer::Waiting => (1, String::new()),
            abyss_core::page::Answer::Failed(why) => (2, why),
        };
        keep_page_text([text, String::new(), String::new()]);
        // SAFETY: forwarded to the caller's obligation on `out_kind`.
        unsafe { write_out(out_kind, kind, "out_kind") }
    })
}

/// Takes the oldest call to the page that has settled: its number into `out_call`, whether it was
/// kept into `out_ok`, its text kept for [`abyss_page_text`], and 1 into `out_taken`; or 0 into
/// `out_taken` where none has. Needs no world.
///
/// # Safety
///
/// Each `out_` pointer must be valid for writing its value.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_page_take_settled(
    out_call: *mut u32,
    out_ok: *mut i32,
    out_taken: *mut i32,
) -> i32 {
    guard(|| {
        let Some(settled) = abyss_core::page::take_settled() else {
            // SAFETY: forwarded to the caller's obligation on `out_taken`.
            return unsafe { write_out(out_taken, 0, "out_taken") };
        };
        keep_page_text([settled.text, String::new(), String::new()]);
        // SAFETY: forwarded to the caller's obligations on each pointer.
        unsafe {
            write_out(out_call, settled.call, "out_call")?;
            write_out(out_ok, i32::from(settled.ok), "out_ok")?;
            write_out(out_taken, 1, "out_taken")
        }
    })
}

/// Takes the oldest call from the page to one of the game's `[JSExport]` methods: its number into
/// `out_call`, its arguments, class and method kept for [`abyss_page_text`] as 0, 1 and 2, and 1
/// into `out_taken`; or 0 into `out_taken` where there is none. Needs no world.
///
/// # Safety
///
/// Each `out_` pointer must be valid for writing its value.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_page_take_call(out_call: *mut u32, out_taken: *mut i32) -> i32 {
    guard(|| {
        let Some(taken) = abyss_core::page::take_call() else {
            // SAFETY: forwarded to the caller's obligation on `out_taken`.
            return unsafe { write_out(out_taken, 0, "out_taken") };
        };
        keep_page_text([taken.args, taken.type_name, taken.function]);
        // SAFETY: forwarded to the caller's obligations on each pointer.
        unsafe {
            write_out(out_call, taken.call, "out_call")?;
            write_out(out_taken, 1, "out_taken")
        }
    })
}

/// Writes the page's text `which` of the last call, settled call or call taken (see each) into
/// `out` as null-terminated UTF-8, in the two-call shape: the bytes it needs, with the null, always
/// go to `out_written`. A `which` past 2 is empty. Needs no world.
///
/// # Safety
///
/// `out` must be null or valid for writing `capacity` bytes, and `out_written` valid for writing a
/// `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_page_text(
    which: u32,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        PAGE_TEXT.with(|kept| {
            let kept = kept.borrow();
            let text = kept.get(which as usize).map_or("", String::as_str);
            // SAFETY: forwarded to the caller's obligations on `out` and `out_written`.
            unsafe { write_text(text, out, capacity, out_written) }
        })
    })
}

/// Answers the page's call `call` to one of the game's methods with `text`, `text_len` bytes of
/// UTF-8: what it gave as JSON where `ok` is not 0, or why it failed. Fails with the code for
/// [`AbyssError::NoPage`] outside a browser. Needs no world.
///
/// # Safety
///
/// `text` must be valid for reading `text_len` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_page_resolve(
    call: u32,
    ok: i32,
    text: *const u8,
    text_len: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on `text`.
        let text = core::str::from_utf8(unsafe { slice_from(text, text_len, "text") }?)
            .map_err(|_| AbyssError::InvalidUtf8)?;
        abyss_core::page::resolve(call, ok != 0, text)
    })
}
