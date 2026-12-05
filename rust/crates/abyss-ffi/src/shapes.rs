//! Blend shapes: the weights a model's meshes are drawn with each of their shapes by. See
//! [`abyss_core::shapes`].

use super::*;

/// Sets the weight of the shape `name` on every node at or under `entity` whose mesh has one,
/// looked for at `hint` first, -1 for nowhere; writes how many it set to `out_set`, none where no
/// mesh there has it.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a live, null-terminated UTF-8 string, and `out_set`
/// valid for writing a `u32`.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_blend_shape_set(
    world: *mut AbyssWorldHandle,
    entity: u64,
    name: *const c_char,
    hint: i32,
    weight: f32,
    out_set: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligation on `name`.
        let name = unsafe { text_arg(name, "name") }?;
        let set = handle.world.set_blend_shape(entity, name, hint, weight)?;
        // SAFETY: forwarded to the caller's obligation on `out_set`.
        unsafe { write_out(out_set, set, "out_set") }
    })
}

/// Writes the weight of the shape `name` on the first node at or under `entity` whose mesh has
/// one to `out_weight`, and 1 to `out_found`; 0 to `out_found` where no mesh there has it.
///
/// # Safety
///
/// See [`abyss_blend_shape_set`]; `out_weight` valid for writing an `f32`, and `out_found` a `u32`.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_blend_shape_get(
    world: *mut AbyssWorldHandle,
    entity: u64,
    name: *const c_char,
    hint: i32,
    out_weight: *mut f32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligation on `name`.
        let name = unsafe { text_arg(name, "name") }?;
        let weight = handle.world.blend_shape(entity, name, hint)?;
        // SAFETY: forwarded to the caller's obligations on the out values.
        unsafe {
            write_out(out_weight, weight.unwrap_or(0.0), "out_weight")?;
            write_out(out_found, u32::from(weight.is_some()), "out_found")
        }
    })
}

/// Shows the weights the clip `clip`'s curves give the blend shapes of the meshes under the
/// animator `entity` `time` seconds in, in what is drawn alone, as the Animation window's
/// playhead shows them; zero to `out_shown` where the clip sets none. See
/// `abyss_core::shapes::pose`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_shown` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_blend_shapes_pose(
    world: *mut AbyssWorldHandle,
    entity: u64,
    clip: u64,
    time: f32,
    out_shown: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let shown = handle.world.pose_blend_shapes(entity, clip, time)?;
        // SAFETY: forwarded to the caller's obligation on `out_shown`.
        unsafe { write_out(out_shown, u32::from(shown), "out_shown") }
    })
}

/// Lets go of what `abyss_blend_shapes_pose` showed under the animator `entity`: each mesh drawn
/// with its list's weights again.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_blend_shapes_pose_end(
    world: *mut AbyssWorldHandle,
    entity: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.end_blend_shape_pose(entity)
    })
}

/// Writes the names of the shapes of the mesh a node is drawn with, each ended by a null byte, to
/// `out` where they fit in `capacity`, and how many bytes they take to `out_written`: none for an
/// entity carrying no list, or whose mesh is not there yet.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and
/// `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_blend_shape_names(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out: *mut u8,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let mut bytes = Vec::new();
        for name in handle.world.blend_shape_names(entity)? {
            bytes.extend_from_slice(name.as_bytes());
            bytes.push(0);
        }
        // SAFETY: forwarded to the caller's obligations on `out` and `out_written`.
        unsafe { write_bytes(&bytes, out, capacity, out_written) }
    })
}

/// Writes the weights each shape of the mesh a node is drawn with reaches from and to, two `f32`s
/// a shape in their order, to `out` where they fit in `capacity` bytes, and how many bytes they
/// take to `out_written`: 0 to 1 for a shape of its own, -1 to 1 for one with a frame at each.
/// None as `abyss_blend_shape_names` writes none. See `abyss_core::shapes::Targets::ranges`.
///
/// # Safety
///
/// See [`abyss_blend_shape_names`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_blend_shape_ranges(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out: *mut u8,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let mut bytes = Vec::new();
        for (low, high) in handle.world.blend_shape_ranges(entity)? {
            bytes.extend_from_slice(&low.to_ne_bytes());
            bytes.extend_from_slice(&high.to_ne_bytes());
        }
        // SAFETY: forwarded to the caller's obligations on `out` and `out_written`.
        unsafe { write_bytes(&bytes, out, capacity, out_written) }
    })
}
