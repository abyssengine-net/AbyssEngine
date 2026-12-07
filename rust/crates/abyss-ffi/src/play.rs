//! A game's scripts reloaded, and the game played: its mode, its clock and its snapshots.

use super::*;

// ---------------------------------------------------------------------------------------------
// Reloading a game's scripts
// ---------------------------------------------------------------------------------------------

/// Writes how a move from one component declared from C# to another would carry each field into
/// `out`, as JSON; see `abyss_core::reload::FieldMapping::to_json`. Two calls, as for
/// [`abyss_component_choices`]; it changes nothing, so asking twice is harmless.
///
/// `renamed` is what the new component says its fields were called, a line each, the old name
/// and the new with a tab between, or null for none; see `abyss_core::reload::renames_from`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `renamed` must be null or a null-terminated UTF-8 string, `out`
/// null or valid for writing `capacity` bytes, and `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_mapping(
    world: *mut AbyssWorldHandle,
    from: u32,
    to: u32,
    renamed: *const c_char,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligation on `renamed`.
        let renamed = abyss_core::reload::renames_from(unsafe { optional_text(renamed) }?);
        let text = handle.world.component_mapping(from, to, &renamed)?.to_json();

        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

/// Moves every entity's `from` onto `to` by field name - or by the name a field had before, from
/// `renamed`, as [`abyss_component_mapping`] takes it - and takes `from` off, writing how many
/// carried it to `out_moved`. See `abyss_core::reload`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `renamed` must be null or a null-terminated UTF-8 string, and
/// `out_moved` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_move(
    world: *mut AbyssWorldHandle,
    from: u32,
    to: u32,
    renamed: *const c_char,
    out_moved: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligation on `renamed`.
        let renamed = abyss_core::reload::renames_from(unsafe { optional_text(renamed) }?);
        let moved = handle.world.move_component(from, to, &renamed)?;

        // SAFETY: forwarded to the caller's obligation on `out_moved`.
        unsafe { write_out(out_moved, moved, "out_moved") }
    })
}

/// Takes a component declared from C# off every entity that carries it, writing how many did to
/// `out_stripped`. See `abyss_core::reload`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_stripped` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_strip(
    world: *mut AbyssWorldHandle,
    component: u32,
    out_stripped: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let stripped = handle.world.strip_component(component)?;

        // SAFETY: forwarded to the caller's obligation on `out_stripped`.
        unsafe { write_out(out_stripped, stripped, "out_stripped") }
    })
}

/// Stops a component declared from C# being found by its name, and leaves it on every entity that
/// carries it with what it holds, writing how many carry it to `out_carrying`: a component the code
/// no longer declares, kept until it does again. See `abyss_core::reload`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_carrying` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_undeclare(
    world: *mut AbyssWorldHandle,
    component: u32,
    out_carrying: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let carrying = handle.world.undeclare_component(component)?;

        // SAFETY: forwarded to the caller's obligation on `out_carrying`.
        unsafe { write_out(out_carrying, carrying, "out_carrying") }
    })
}

// ---------------------------------------------------------------------------------------------
// Playing the game
// ---------------------------------------------------------------------------------------------

/// Writes which of the game's systems run on this world's frames to `out_mode`: 0 while it is
/// edited, 1 while it plays, 2 while it is paused. See `abyss_core::game::GameMode`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_mode` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_game_mode(world: *mut AbyssWorldHandle, out_mode: *mut u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let mode = handle.world.game_mode()?;

        // SAFETY: forwarded to the caller's obligation on `out_mode`.
        unsafe { write_out(out_mode, mode as u32, "out_mode") }
    })
}

/// Says which of the game's systems run on this world's frames, numbered as [`abyss_game_mode`]
/// writes them. See `abyss_core::world::AbyssWorld::set_game_mode`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_game_set_mode(world: *mut AbyssWorldHandle, mode: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let mode =
            abyss_core::game::GameMode::from_code(mode).ok_or(AbyssError::UnknownGameMode(mode))?;
        handle.world.set_game_mode(mode)
    })
}

/// Makes the next frame the game runs its first again, its startup systems before it. See
/// `abyss_core::world::AbyssWorld::restart_game`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_game_restart(world: *mut AbyssWorldHandle) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.restart_game()
    })
}

/// Lets the game have the whole of the next frame, its clock moving on by that frame, and holds
/// it again at the start of the one after. See `abyss_core::world::AbyssWorld::step_game`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_game_step(world: *mut AbyssWorldHandle) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.step_game()
    })
}

/// Gives the game's clock what a project's Time settings say: seconds between fixed steps, the
/// most seconds one frame may move the clock on, and how fast it runs. See
/// `abyss_core::world::AbyssWorld::use_time_settings`.
///
/// Fails with `InvalidTimeSettings` (-81) for numbers no clock can be given.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_time_use(
    world: *mut AbyssWorldHandle,
    fixed_step: f64,
    max_delta: f64,
    scale: f64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.use_time_settings(abyss_core::time::TimeSettings {
            fixed_step,
            max_delta,
            scale,
        })
    })
}

/// How fast the game's clock runs from now on: 1 as fast as time passes, 0 held. See
/// `abyss_core::world::AbyssWorld::set_time_scale`.
///
/// Fails with `InvalidTimeSettings` (-81) for a scale below 0 or above 100.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_time_set_scale(world: *mut AbyssWorldHandle, scale: f64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_time_scale(scale)
    })
}

/// Keeps what every entity holds, except the engine's own and the `except_count` in `except`, and
/// writes a handle to it to `out_snapshot`. See `abyss_core::snapshot`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `except` must be valid for reading `except_count` ids, or null when
/// that is zero, and `out_snapshot` valid for writing a pointer.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_snapshot(
    world: *mut AbyssWorldHandle,
    except: *const u64,
    except_count: u32,
    out_snapshot: *mut *mut AbyssSnapshotHandle,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let except = unsafe { slice_from(except, except_count, "except") }?;

        let snapshot = handle.world.snapshot(except)?;
        let boxed = Box::new(AbyssSnapshotHandle { snapshot });

        // SAFETY: forwarded to the caller's obligation on `out_snapshot`.
        unsafe { write_out(out_snapshot, Box::into_raw(boxed), "out_snapshot") }
    })
}

/// [`abyss_world_snapshot`], keeping a copy of every material the world holds besides: what an
/// editor keeps as a game begins to play, so that restoring it puts back what the game did to a
/// material. See `abyss_core::world::AbyssWorld::snapshot_for_play`.
///
/// # Safety
///
/// As [`abyss_world_snapshot`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_snapshot_for_play(
    world: *mut AbyssWorldHandle,
    except: *const u64,
    except_count: u32,
    out_snapshot: *mut *mut AbyssSnapshotHandle,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let except = unsafe { slice_from(except, except_count, "except") }?;

        let snapshot = handle.world.snapshot_for_play(except)?;
        let boxed = Box::new(AbyssSnapshotHandle { snapshot });

        // SAFETY: forwarded to the caller's obligation on `out_snapshot`.
        unsafe { write_out(out_snapshot, Box::into_raw(boxed), "out_snapshot") }
    })
}

/// Puts every entity back as `snapshot` has it. What the restore did is then in
/// [`abyss_snapshot_report`].
///
/// # Safety
///
/// See [`abyss_world_create`]; `snapshot` must be a live handle from [`abyss_world_snapshot`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_snapshot_restore(
    world: *mut AbyssWorldHandle,
    snapshot: *mut AbyssSnapshotHandle,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above; null is handled here.
        let snapshot = unsafe { snapshot.as_mut() }.ok_or(AbyssError::NullArgument("snapshot"))?;

        handle.world.restore(&mut snapshot.snapshot).map(|_| ())
    })
}

/// Writes 1 into `out_changed` if the world holds anything otherwise than `snapshot` kept it, and
/// 0 if it holds the same; what first is then `changed` in [`abyss_snapshot_report`]. See
/// `abyss_core::snapshot::Snapshot::changed`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `snapshot` must be a live handle from [`abyss_world_snapshot`], and
/// `out_changed` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_snapshot_changed(
    world: *mut AbyssWorldHandle,
    snapshot: *mut AbyssSnapshotHandle,
    out_changed: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above; null is handled here.
        let snapshot = unsafe { snapshot.as_mut() }.ok_or(AbyssError::NullArgument("snapshot"))?;

        let changed = handle.world.snapshot_changed(&mut snapshot.snapshot)?;
        // SAFETY: forwarded to the caller's obligation on `out_changed`.
        unsafe { write_out(out_changed, u32::from(changed), "out_changed") }
    })
}

/// Writes what `snapshot` holds and what its last restore did into `out`, as JSON; see
/// `abyss_core::snapshot::Snapshot::report_json`. Two calls, as for [`abyss_component_choices`].
///
/// # Safety
///
/// `snapshot` must be a live handle from [`abyss_world_snapshot`]; `out` must be null or valid for
/// writing `capacity` bytes, and `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_snapshot_report(
    snapshot: *mut AbyssSnapshotHandle,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: the caller guarantees a live handle; null is handled here.
        let snapshot = unsafe { snapshot.as_ref() }.ok_or(AbyssError::NullArgument("snapshot"))?;
        let text = snapshot.snapshot.report_json();

        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

/// Destroys a snapshot. Null is a no-op.
///
/// From any thread, the world's or not: C# lets go of one an undo history dropped from its
/// finalizer's thread. Nothing it holds needs its world to go - values copied out of it and asset
/// handles, whose drop is a message to the asset server - which its type being `Send` proves.
///
/// # Safety
///
/// `snapshot` must be null, or a handle from [`abyss_world_snapshot`] that has not been destroyed.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_snapshot_destroy(snapshot: *mut AbyssSnapshotHandle) {
    const _: () = {
        const fn sent<T: Send>() {}
        sent::<AbyssSnapshotHandle>();
    };

    if snapshot.is_null() {
        return;
    }
    // SAFETY: the caller guarantees this pointer came from `Box::into_raw` in
    // `abyss_world_snapshot` and has not already been reclaimed.
    drop(unsafe { Box::from_raw(snapshot) });
}
