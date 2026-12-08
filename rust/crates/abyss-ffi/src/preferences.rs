//! A game's preferences: where they are kept, read, written and deleted.

use super::*;

/// Keeps the player's data in `folder`, or nowhere for null: what an editor says of a game it plays.
/// See `abyss_core::preferences`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `folder` must be null or a null-terminated UTF-8 string.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_preferences_use_folder(
    world: *mut AbyssWorldHandle,
    folder: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let folder = if folder.is_null() {
            None
        } else {
            // SAFETY: as above, checked non-null.
            Some(std::path::PathBuf::from(unsafe { text_arg(folder, "folder") }?))
        };
        handle.world.player_folder()?.use_folder(folder);
        Ok(())
    })
}

/// Keeps the player's data where a game called `product`, made by `company`, keeps it on this
/// platform. See `abyss_core::preferences::folder_for`.
///
/// # Safety
///
/// See [`abyss_world_create`]; both strings must be null-terminated UTF-8.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_preferences_use_game(
    world: *mut AbyssWorldHandle,
    company: *const c_char,
    product: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let (company, product) =
            unsafe { (text_arg(company, "company")?, text_arg(product, "product")?) };
        handle.world.player_folder()?.use_game(company, product)
    })
}

/// Writes the folder the player's data is kept in as UTF-8 into `out`, where `capacity` holds it,
/// how many bytes it is into `out_written`, and one into `out_has` where there is a folder.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and the
/// other out pointers valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_preferences_folder(
    world: *mut AbyssWorldHandle,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
    out_has: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let folder =
            handle.world.player_folder()?.folder().map(|at| at.to_string_lossy().into_owned());
        let text = folder.as_deref().unwrap_or_default();
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_bytes(text.as_bytes(), out.cast::<u8>(), capacity, out_written)?;
            write_out(out_has, u32::from(folder.is_some()), "out_has")
        }
    })
}

/// Writes `len` bytes from `bytes` as the player's file `name`, whole or not at all.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a null-terminated UTF-8 string and `bytes` valid for
/// reading `len` bytes, or null with `len` zero.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_preferences_write(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    bytes: *const u8,
    len: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        let bytes = if len == 0 {
            &[][..]
        } else if bytes.is_null() {
            return Err(AbyssError::NullArgument("bytes"));
        } else {
            // SAFETY: the caller guarantees `bytes` is valid for `len` bytes.
            unsafe { core::slice::from_raw_parts(bytes, len as usize) }
        };
        handle.world.player_folder()?.write(name, bytes)
    })
}

/// Reads the player's file `name`: `out_found` one and `out_bytes` pointing at its `out_len` bytes,
/// kept by the world until the next read; or `out_found` zero where there is no such file.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a null-terminated UTF-8 string and every out pointer
/// valid for writing its type.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_preferences_read(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    out_bytes: *mut *const u8,
    out_len: *mut u32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        let (pointer, len, found) = match handle.world.player_folder()?.read(name)? {
            Some(bytes) => (bytes.as_ptr(), bytes.len() as u32, 1),
            None => (core::ptr::null(), 0, 0),
        };
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_bytes, pointer, "out_bytes")?;
            write_out(out_len, len, "out_len")?;
            write_out(out_found, found, "out_found")
        }
    })
}

/// Writes `len` bytes from `bytes` as the player's protected file `name`, encrypted with the key
/// the platform keeps safe where it can; see `abyss_core::preferences::protected`.
///
/// # Safety
///
/// As [`abyss_preferences_write`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_preferences_write_protected(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    bytes: *const u8,
    len: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        // SAFETY: as above.
        let bytes = unsafe { slice_from(bytes, len, "bytes") }?;
        handle.world.player_folder()?.write_protected(name, bytes)
    })
}

/// Reads the player's protected file `name`, decrypted, as [`abyss_preferences_read`] reads a file:
/// `out_found` zero where there is none, or it cannot be opened.
///
/// # Safety
///
/// As [`abyss_preferences_read`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_preferences_read_protected(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    out_bytes: *mut *const u8,
    out_len: *mut u32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        let (pointer, len, found) = match handle.world.player_folder()?.read_protected(name)? {
            Some(bytes) => (bytes.as_ptr(), bytes.len() as u32, 1),
            None => (core::ptr::null(), 0, 0),
        };
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_bytes, pointer, "out_bytes")?;
            write_out(out_len, len, "out_len")?;
            write_out(out_found, found, "out_found")
        }
    })
}

/// Writes one into `out_protected` where the platform keeps the key of the player's protected files
/// safe, zero where it is kept in their folder; see `abyss_core::preferences::protected`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_protected` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_preferences_protected(
    world: *mut AbyssWorldHandle,
    out_protected: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let protected = handle.world.player_folder()?.is_protected()?;
        // SAFETY: as above.
        unsafe { write_out(out_protected, u32::from(protected), "out_protected") }
    })
}

/// Deletes the player's file `name`, writing one into `out_existed` where there was one.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a null-terminated UTF-8 string and `out_existed`
/// valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_preferences_delete(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    out_existed: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        let existed = handle.world.player_folder()?.delete(name)?;
        // SAFETY: forwarded to the caller's obligation on `out_existed`.
        unsafe { write_out(out_existed, u32::from(existed), "out_existed") }
    })
}
