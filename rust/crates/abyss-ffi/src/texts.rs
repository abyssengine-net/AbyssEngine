//! Texts: strings a component holds by a handle, the engine keeping them. See [`abyss_core::text`].
//!
//! A text is made and read through the world's store rather than the world: each call takes the
//! store's own lock and nothing else, so systems running on several threads make and read texts
//! with no world to borrow and nothing in Bevy's storage moved.

use std::sync::{Arc, Mutex};

use abyss_core::text::{Store, lock};

use super::*;

/// The store a pointer from [`abyss_text_store`] names.
///
/// # Safety
///
/// `store` must be null or a pointer from [`abyss_text_store`] not yet given to
/// [`abyss_text_store_release`].
unsafe fn store_ref<'a>(store: *const Mutex<Store>) -> AbyssResult<&'a Mutex<Store>> {
    // SAFETY: forwarded to the caller's obligations; null is refused here.
    unsafe { store.as_ref() }.ok_or(AbyssError::NullArgument("store"))
}

/// Writes to `out_store` the world's store of texts, which the caller holds until it gives it to
/// [`abyss_text_store_release`]; the store outlives the world while it is held.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_store` must be valid for writing a pointer.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_text_store(
    world: *mut AbyssWorldHandle,
    out_store: *mut *const Mutex<Store>,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let store = Arc::into_raw(handle.world.text_store());
        // SAFETY: forwarded to the caller's obligation on `out_store`.
        unsafe { write_out(out_store, store, "out_store") }
    })
}

/// Lets go of a store [`abyss_text_store`] gave.
///
/// # Safety
///
/// `store` must be null or a pointer from [`abyss_text_store`], given here once.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_text_store_release(store: *const Mutex<Store>) -> i32 {
    guard(|| {
        if !store.is_null() {
            // SAFETY: the caller guarantees it came from `Arc::into_raw` in `abyss_text_store`
            // and is given back once.
            drop(unsafe { Arc::from_raw(store) });
        }

        Ok(())
    })
}

/// Writes to `out_text` the handle of the `len` bytes of UTF-8 at `text`: the one it has if it is
/// held, or a new one; zero for an empty text. See [`AbyssWorld::make_text`].
///
/// # Safety
///
/// `store` as [`abyss_text_store_release`] takes it, not yet released; `text` must be valid for
/// reading `len` bytes, and `out_text` valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_text_make(
    store: *const Mutex<Store>,
    text: *const u8,
    len: u32,
    out_text: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let store = unsafe { store_ref(store) }?;
        // SAFETY: forwarded to the caller's obligation on `text`.
        let bytes = unsafe { slice_from(text, len, "text") }?;
        let text = core::str::from_utf8(bytes).map_err(|_| AbyssError::InvalidUtf8)?;
        let made = lock(store).make(text);
        // SAFETY: forwarded to the caller's obligation on `out_text`.
        unsafe { write_out(out_text, made, "out_text") }
    })
}

/// Writes to `out_swept` how many sweeps have let go of a text, which a caller remembering texts
/// by handle watches: a handle read before the last of them may name none now.
///
/// # Safety
///
/// `store` as [`abyss_text_make`] takes it; `out_swept` must be valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_text_swept(store: *const Mutex<Store>, out_swept: *mut u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let swept = lock(unsafe { store_ref(store) }?).swept();
        // SAFETY: forwarded to the caller's obligation on `out_swept`.
        unsafe { write_out(out_swept, swept, "out_swept") }
    })
}

/// Copies the UTF-8 of the text a handle names into `out_bytes`, as much as `capacity` holds, and
/// writes how many bytes it is to `out_len`; an empty text for zero.
///
/// # Safety
///
/// `store` as [`abyss_text_make`] takes it; `out_bytes` must be null or valid for writing
/// `capacity` bytes, and `out_len` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_text_read(
    store: *const Mutex<Store>,
    text: u64,
    out_bytes: *mut u8,
    capacity: u32,
    out_len: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let store = lock(unsafe { store_ref(store) }?);
        let read = store.read(text).ok_or(AbyssError::TextGone(text))?;
        if !out_bytes.is_null() {
            let copied = read.len().min(capacity as usize);
            // SAFETY: the caller guarantees `out_bytes` is valid for `capacity` bytes, and `copied`
            // is no more than that.
            unsafe { core::ptr::copy_nonoverlapping(read.as_ptr(), out_bytes, copied) };
        }

        // SAFETY: forwarded to the caller's obligation on `out_len`.
        unsafe { write_out(out_len, read.len() as u32, "out_len") }
    })
}
