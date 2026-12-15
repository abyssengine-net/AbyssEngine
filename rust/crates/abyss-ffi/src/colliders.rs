//! The physics packages' colliders, which particles and cameras cast against.

use super::*;

/// The version of the colliders' contract this engine reads, which a provider registers with; see
/// `abyss_core::colliders`. Needs no world.
#[unsafe(no_mangle)]
pub extern "C" fn abyss_colliders_version() -> u32 {
    abyss_core::colliders::COLLIDERS_VERSION
}

/// Registers a physics package's colliders for particles and cameras to meet: its id, `id_len`
/// bytes of UTF-8, its name to show, `name_len` bytes, whether it is 2D, `flat` not zero, the
/// version of the contract it was written against, and its function with its context; in place of
/// one with the same id. See `abyss_core::colliders`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `id` and `name` must be readable for as many bytes as they say,
/// and `cast` callable with `context` from the engine's thread until the provider is unregistered
/// or another takes its place.
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments)]
pub unsafe extern "C" fn abyss_colliders_register(
    world: *mut AbyssWorldHandle,
    id: *const u8,
    id_len: u32,
    name: *const u8,
    name_len: u32,
    flat: u32,
    version: u32,
    cast: Option<abyss_core::colliders::ColliderCastFn>,
    context: *mut core::ffi::c_void,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligations on the text.
        let id = unsafe { slice_from(id, id_len, "id") }?;
        // SAFETY: as above.
        let name = unsafe { slice_from(name, name_len, "name") }?;
        let id = core::str::from_utf8(id).map_err(|_| AbyssError::InvalidUtf8)?;
        let name = core::str::from_utf8(name).map_err(|_| AbyssError::InvalidUtf8)?;
        let cast = cast.ok_or(AbyssError::NullArgument("cast"))?;
        // SAFETY: forwarded to the caller's obligation on `cast` and `context`.
        unsafe { handle.world.register_colliders(id, name, flat != 0, version, cast, context) }
    })
}

/// Unregisters the provider of colliders `id`, `id_len` bytes of UTF-8; writes whether there was
/// one to `out_found`, 1 or 0.
///
/// # Safety
///
/// See [`abyss_world_create`]; `id` must be readable for `id_len` bytes, and `out_found` valid for
/// writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_colliders_unregister(
    world: *mut AbyssWorldHandle,
    id: *const u8,
    id_len: u32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligation on the text.
        let id = unsafe { slice_from(id, id_len, "id") }?;
        let id = core::str::from_utf8(id).map_err(|_| AbyssError::InvalidUtf8)?;
        let found = handle.world.unregister_colliders(id);
        // SAFETY: forwarded to the caller's obligation on `out_found`.
        unsafe { write_out(out_found, u32::from(found), "out_found") }
    })
}

/// Writes the providers of colliders registered into `out`, as JSON: an array of `{"id", "name",
/// "flat"}`. Two calls, as for [`abyss_component_choices`]: `out_written` always receives the
/// bytes needed.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and
/// `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_colliders(
    world: *mut AbyssWorldHandle,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let text = handle.world.colliders_json();
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}
