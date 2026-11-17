//! An entity's children and its name, which C# reads where Bevy keeps them. See
//! [`abyss_core::kin`].

use super::*;

/// Copies the entities under `entity`, in the order the hierarchy lists them, into `out_children`,
/// as many as `capacity` holds, and writes how many there are to `out_count`; none for one with no
/// children. See [`AbyssWorld::children_of`].
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_children` must be null or valid for writing `capacity` `u64`s,
/// and `out_count` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_children(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_children: *mut u64,
    capacity: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let children = handle.world.children_of(entity)?;
        if !out_children.is_null() {
            let copied = children.len().min(capacity as usize);
            // SAFETY: the caller guarantees `out_children` is valid for `capacity` values, and
            // `copied` is no more than that.
            unsafe { core::ptr::copy_nonoverlapping(children.as_ptr(), out_children, copied) };
        }

        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, children.len() as u32, "out_count") }
    })
}

/// Writes where the children a `Children` value holds are, as entity ids, to `out_items`, and how
/// many to `out_count`. Takes no world: a system reads a column of them on whichever thread runs
/// it. See [`abyss_core::kin::children_at`].
///
/// # Safety
///
/// `value` must point at a `Children` in Bevy's storage, as a chunk's column of them holds one,
/// that nothing changes while the ids are read; `out_items` must be valid for writing a pointer and
/// `out_count` a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_children_at(
    value: *const u8,
    out_items: *mut *const u64,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        if value.is_null() {
            return Err(AbyssError::NullArgument("value"));
        }

        // SAFETY: forwarded to the caller's obligations.
        let children = unsafe { abyss_core::kin::children_at(value) };
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_items, children.as_ptr(), "out_items")?;
            write_out(out_count, children.len() as u32, "out_count")
        }
    })
}

/// Writes where the UTF-8 of the text a `Name` value holds is to `out_bytes`, and how many bytes to
/// `out_len`. Takes no world, as [`abyss_children_at`]. See [`abyss_core::kin::name_at`].
///
/// # Safety
///
/// `value` must point at a `Name` in Bevy's storage, as a chunk's column of them holds one, that
/// nothing changes while the text is read; `out_bytes` must be valid for writing a pointer and
/// `out_len` a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_name_at(
    value: *const u8,
    out_bytes: *mut *const u8,
    out_len: *mut u32,
) -> i32 {
    guard(|| {
        if value.is_null() {
            return Err(AbyssError::NullArgument("value"));
        }

        // SAFETY: forwarded to the caller's obligations.
        let name = unsafe { abyss_core::kin::name_at(value) };
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_bytes, name.as_ptr(), "out_bytes")?;
            write_out(out_len, name.len() as u32, "out_len")
        }
    })
}
