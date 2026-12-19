//! Splines: read along, their knots set and read, and their shape for the editor.

use super::*;
use abyss_core::spline::{KnotData, SplinePoint};

/// Writes where the Spline on `entity` is `distance` along, and the way it goes there, in the
/// world, to `out`: stopped at its ends where it is open, round again where it is closed; see
/// `abyss_core::spline`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be valid for writing a [`SplinePoint`].
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_splines_at(
    world: *mut AbyssWorldHandle,
    entity: u64,
    distance: f32,
    out: *mut SplinePoint,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let at = handle.world.spline_at(entity, distance)?;
        // SAFETY: forwarded to the caller's obligation on `out`.
        unsafe { write_out(out, at, "out") }
    })
}

/// Writes how long the Spline on `entity` is, in the world's units, to `out_length`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_length` must be valid for writing an `f32`.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_splines_length(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_length: *mut f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let length = handle.world.spline_length(entity)?;
        // SAFETY: forwarded to the caller's obligation on `out_length`.
        unsafe { write_out(out_length, length, "out_length") }
    })
}

/// Writes how far along the Spline on `entity` the place on it nearest `x`, `y`, `z` in the world
/// is to `out_distance`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_distance` must be valid for writing an `f32`.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_splines_nearest(
    world: *mut AbyssWorldHandle,
    entity: u64,
    x: f32,
    y: f32,
    z: f32,
    out_distance: *mut f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let distance = handle.world.spline_nearest(entity, [x, y, z])?;
        // SAFETY: forwarded to the caller's obligation on `out_distance`.
        unsafe { write_out(out_distance, distance, "out_distance") }
    })
}

/// Gives the Spline on `entity` the `count` knots at `knots`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `knots` must be valid for reading `count` knots, or null with none.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_splines_set_knots(
    world: *mut AbyssWorldHandle,
    entity: u64,
    knots: *const KnotData,
    count: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `knots` holds `count` knots.
        let given = unsafe { slice_from(knots, count, "knots") }?;
        handle.world.set_spline_knots(entity, given)
    })
}

/// Writes the knots of the Spline on `entity` into `out`, as many as `capacity` holds, and how many
/// there are to `out_count`: none for an entity with no Spline.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` knots, and
/// `out_count` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_splines_knots(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out: *mut KnotData,
    capacity: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let knots = handle.world.spline_knots(entity)?;
        // SAFETY: forwarded to the caller's obligations on `out` and `out_count`.
        unsafe { write_some(&knots, out, capacity, out_count, "out_count") }
    })
}

/// Writes the handles each of the `count` knots at `knots` is curved by, its mode applied, into
/// `out`, its In and its Out each its X, Y and Z, one pair to a knot, `closed` 1 where the spline
/// goes on from its last knot to its first: what the editor starts a knot's handles from as its
/// mode changes. No world is needed.
///
/// # Safety
///
/// `knots` must be valid for reading `count` knots, or null with none, and `out` valid for writing
/// `count` pairs of handles.
#[unsafe(no_mangle)]
#[editor_only]
pub unsafe extern "C" fn abyss_splines_handles(
    knots: *const KnotData,
    count: u32,
    closed: u32,
    out: *mut [[f32; 3]; 2],
) -> i32 {
    guard(|| {
        // SAFETY: the caller guarantees `knots` holds `count` knots.
        let given = unsafe { slice_from(knots, count, "knots") }?;
        let knots: Vec<_> = given.iter().map(KnotData::knot).collect::<AbyssResult<_>>()?;
        let handles: Vec<[[f32; 3]; 2]> = abyss_core::spline::handles_of(&knots, closed != 0)
            .iter()
            .map(|(handle_in, handle_out)| [handle_in.to_array(), handle_out.to_array()])
            .collect();
        let mut total = 0u32;
        // SAFETY: the caller guarantees `out` holds `count` pairs, as many as there are.
        unsafe { write_some(&handles, out, count, &raw mut total, "total") }
    })
}

/// Writes the points of the path the `count` knots at `knots` make, `steps` to each span, from the
/// first knot to the last - or back to the first again with `closed` 1 - into `out`, each its X, Y
/// and Z in the knots' space, as many as `capacity` holds, and how many there are to `out_count`:
/// what the editor draws and picks a spline by. No world is needed.
///
/// # Safety
///
/// `knots` must be valid for reading `count` knots, or null with none; `out` null or valid for
/// writing `capacity` points; and `out_count` valid for writing a `u32`.
#[unsafe(no_mangle)]
#[editor_only]
pub unsafe extern "C" fn abyss_splines_shape(
    knots: *const KnotData,
    count: u32,
    closed: u32,
    steps: u32,
    out: *mut [f32; 3],
    capacity: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: the caller guarantees `knots` holds `count` knots.
        let given = unsafe { slice_from(knots, count, "knots") }?;
        let knots: Vec<_> = given.iter().map(KnotData::knot).collect::<AbyssResult<_>>()?;
        let points: Vec<[f32; 3]> =
            abyss_core::spline::shape_of(&knots, closed != 0, steps.clamp(1, 256) as usize)
                .iter()
                .map(|point| point.to_array())
                .collect();
        // SAFETY: forwarded to the caller's obligations on `out` and `out_count`.
        unsafe { write_some(&points, out, capacity, out_count, "out_count") }
    })
}
