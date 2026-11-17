//! Particles, lines and trails, and the colliders particles hit.

use super::*;

/// Asks the emitter on `entity` to do something on the next frame the game plays: `what` 0 plays
/// it, 1 stops it, its particles taken away too for a `count` that is not zero, and 2 sends `count`
/// particles out at once. Returns [`AbyssError::UnknownParticleRequest`] for another `what`; see
/// `abyss_core::particles`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_particles_ask(
    world: *mut AbyssWorldHandle,
    entity: u64,
    what: u32,
    count: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let request = match what {
            0 => abyss_core::particles::ParticleRequest::Play,
            1 => abyss_core::particles::ParticleRequest::Stop { clear: count != 0 },
            2 => abyss_core::particles::ParticleRequest::Emit(count),
            _ => return Err(AbyssError::UnknownParticleRequest(what)),
        };
        handle.world.ask_particles(entity, request)
    })
}

/// Writes how many particles the emitter on `entity` had as of the last frame to `out_count`, and
/// whether it was playing to `out_playing`, 1 or 0.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_count` and `out_playing` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_particles_state(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_count: *mut u32,
    out_playing: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let state = handle.world.particle_state(entity)?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_count, state.count, "out_count")?;
            write_out(out_playing, u32::from(state.playing), "out_playing")
        }
    })
}

/// Has the editor play the emitters on and under the `count` entities at `picked` while the game
/// is edited, held where they are while `paused` is not zero; see
/// `abyss_core::particles::ParticlePreview`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `picked` must hold `count` ids, or be null for none.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_particles_preview(
    world: *mut AbyssWorldHandle,
    picked: *const u64,
    count: u32,
    paused: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `picked` holds `count` ids.
        let picked = unsafe { slice_from(picked, count, "picked") }?;
        handle.world.preview_particles(picked, paused != 0)
    })
}

/// Starts what the editor plays again from nothing on the next frame; see
/// [`abyss_particles_preview`].
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_particles_preview_restart(world: *mut AbyssWorldHandle) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.restart_particle_preview();
        Ok(())
    })
}

/// Writes how what the editor plays was on the last frame: how long it has played to
/// `out_seconds`, how many emitters play to `out_emitters`, how many particles they have out to
/// `out_count`, and whether any is in a cycle to `out_playing`, 1 or 0.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_seconds` must be valid for writing an `f32`, and the others a
/// `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_particles_preview_state(
    world: *mut AbyssWorldHandle,
    out_seconds: *mut f32,
    out_emitters: *mut u32,
    out_count: *mut u32,
    out_playing: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let state = handle.world.particle_preview();
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_seconds, state.seconds, "out_seconds")?;
            write_out(out_emitters, state.emitters, "out_emitters")?;
            write_out(out_count, state.count, "out_count")?;
            write_out(out_playing, u32::from(state.playing), "out_playing")
        }
    })
}

/// Writes the particles of the emitter on `entity` as of the last frame into `out`, as many as
/// `capacity` holds, and how many there are to `out_count`: none for one with none out. Each in the
/// world; see `abyss_core::particles::ParticleView`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` particles, and
/// `out_count` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_particles_read(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out: *mut abyss_core::particles::ParticleView,
    capacity: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let particles = handle.world.particles_of(entity)?;
        if !out.is_null() {
            let written = particles.len().min(capacity as usize);
            // SAFETY: the caller guarantees `out` holds `capacity` particles, and no more are written.
            unsafe { core::ptr::copy_nonoverlapping(particles.as_ptr(), out, written) };
        }
        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, particles.len() as u32, "out_count") }
    })
}

/// Gives the Line on `entity` the `count` points at `points`, each its X, Y and Z, in its entity's
/// space or the world's as it says; see `abyss_core::line`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `points` must be valid for reading `count` points, or null with none.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_lines_set_points(
    world: *mut AbyssWorldHandle,
    entity: u64,
    points: *const [f32; 3],
    count: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let given: &[[f32; 3]] = if count == 0 {
            &[]
        } else if points.is_null() {
            return Err(AbyssError::NullArgument("points"));
        } else {
            // SAFETY: the caller guarantees `points` holds `count` points.
            unsafe { core::slice::from_raw_parts(points, count as usize) }
        };
        handle.world.set_line_points(entity, given)
    })
}

/// Moves the Line on `entity`'s point `index` to `x`, `y`, `z`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_lines_set_point(
    world: *mut AbyssWorldHandle,
    entity: u64,
    index: u32,
    x: f32,
    y: f32,
    z: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_line_point(entity, index, [x, y, z])
    })
}

/// Writes the points of the Line on `entity` into `out`, each its X, Y and Z, as many as `capacity`
/// holds, and how many there are to `out_count`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` points, and
/// `out_count` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_lines_points(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out: *mut [f32; 3],
    capacity: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let points = handle.world.line_points(entity)?;
        if !out.is_null() {
            let written = points.len().min(capacity as usize);
            // SAFETY: the caller guarantees `out` holds `capacity` points, and no more are written.
            unsafe { core::ptr::copy_nonoverlapping(points.as_ptr(), out, written) };
        }
        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, points.len() as u32, "out_count") }
    })
}

/// Lets go of every point the Trail on `entity` has left; see `abyss_core::trail`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_trails_clear(world: *mut AbyssWorldHandle, entity: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.clear_trail(entity)
    })
}

/// Has the Trail on `entity` leave a point at `x`, `y`, `z`, in the world, now.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_trails_add_point(
    world: *mut AbyssWorldHandle,
    entity: u64,
    x: f32,
    y: f32,
    z: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.add_trail_point(entity, [x, y, z])
    })
}

/// Writes the points the Trail on `entity` has left into `out`, the oldest first, each its X, Y and
/// Z in the world, as many as `capacity` holds, and how many there are to `out_count`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` points, and
/// `out_count` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_trails_points(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out: *mut [f32; 3],
    capacity: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let points: Vec<[f32; 3]> =
            handle.world.trail_points(entity)?.iter().map(|point| point.to_array()).collect();
        if !out.is_null() {
            let written = points.len().min(capacity as usize);
            // SAFETY: the caller guarantees `out` holds `capacity` points, and no more are written.
            unsafe { core::ptr::copy_nonoverlapping(points.as_ptr(), out, written) };
        }
        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, points.len() as u32, "out_count") }
    })
}

/// Has the Trail on `entity` leave points as it moves, `emitting` not zero, or stop; nothing for an
/// entity with none.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_trails_set_emitting(
    world: *mut AbyssWorldHandle,
    entity: u64,
    emitting: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_trail_emitting(entity, emitting != 0)
    })
}

/// Writes whether the Trail on `entity` leaves points as it moves to `out_emitting`, 1 or 0: 0 for an
/// entity with none.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_emitting` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_trails_emitting(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_emitting: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let emitting = handle.world.trail_emitting(entity)?;
        // SAFETY: forwarded to the caller's obligation on `out_emitting`.
        unsafe { write_out(out_emitting, u32::from(emitting), "out_emitting") }
    })
}

/// The version of the particle colliders' contract this engine reads, which a provider registers
/// with; see `abyss_core::particles::colliders`. Needs no world.
#[unsafe(no_mangle)]
pub extern "C" fn abyss_particle_colliders_version() -> u32 {
    abyss_core::particles::colliders::PARTICLE_COLLIDERS_VERSION
}

/// Registers a physics package's colliders for particles to meet: its id, `id_len` bytes of UTF-8,
/// its name to show, `name_len` bytes, whether it is 2D, `flat` not zero, the version of the
/// contract it was written against, and its function with its context; in place of one with the
/// same id. See `abyss_core::particles::colliders`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `id` and `name` must be readable for as many bytes as they say,
/// and `cast` callable with `context` from the engine's thread until the provider is unregistered
/// or another takes its place.
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments)]
pub unsafe extern "C" fn abyss_particle_colliders_register(
    world: *mut AbyssWorldHandle,
    id: *const u8,
    id_len: u32,
    name: *const u8,
    name_len: u32,
    flat: u32,
    version: u32,
    cast: Option<abyss_core::particles::colliders::ParticleCastFn>,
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
        unsafe {
            handle.world.register_particle_colliders(id, name, flat != 0, version, cast, context)
        }
    })
}

/// Unregisters the provider of particle colliders `id`, `id_len` bytes of UTF-8; writes whether
/// there was one to `out_found`, 1 or 0.
///
/// # Safety
///
/// See [`abyss_world_create`]; `id` must be readable for `id_len` bytes, and `out_found` valid for
/// writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_particle_colliders_unregister(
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
        let found = handle.world.unregister_particle_colliders(id);
        // SAFETY: forwarded to the caller's obligation on `out_found`.
        unsafe { write_out(out_found, u32::from(found), "out_found") }
    })
}

/// Writes the providers of particle colliders registered into `out`, as JSON: an array of
/// `{"id", "name", "flat"}`. Two calls, as for [`abyss_component_choices`]: `out_written` always
/// receives the bytes needed.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and
/// `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_particle_colliders(
    world: *mut AbyssWorldHandle,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let text = handle.world.particle_colliders_json();
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

/// Writes what the editor's Help ▸ About says of the engine into `out`, as JSON:
/// `{"bevy", "adapter", "backend"}`, the last two null for a world that draws nothing; see
/// `abyss_core::render::about`. Two calls, as for [`abyss_component_choices`]: `out_written`
/// always receives the bytes needed.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and
/// `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_about(
    world: *mut AbyssWorldHandle,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let text = handle.world.about_json();
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

/// Writes the sub-emitters of the emitter on `entity` into `out`, as JSON: an array of
/// `{"entity", "trigger"}`, each emitter under it with a Sub Emitter module whose nearest emitter
/// above is it. Two calls, as for [`abyss_component_choices`]: `out_written` always receives the
/// bytes needed.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and
/// `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_particle_sub_emitters(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let text = handle.world.sub_emitters_json(entity)?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}
