//! Animation: clips, curves, animators and controllers, their states, blends and conditions.

use super::*;

/// Copies the events clips fired on the last frame into `out`, as many as `capacity` holds, in the
/// order they fired, and writes how many there were to `out_count`: of the clips an animator plays
/// at once, only the one drawn most fires. See `abyss_core::animation::ClipEvents`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` events, and
/// `out_count` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_animation_fired(
    world: *mut AbyssWorldHandle,
    out: *mut abyss_core::animation::FiredEvent,
    capacity: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let fired = handle.world.fired_events();
        // SAFETY: forwarded to the caller's obligations on `out` and `out_count`.
        unsafe { write_some(&fired, out, capacity, out_count, "out_count") }
    })
}

/// The events on clip `clip`, as JSON - `[{"time": seconds, "type": name, "fields": {..}}]`, in the
/// order of their times, empty until it has landed - copied into `out` as null-terminated UTF-8 if
/// it fits in `capacity`, the bytes it needs written to `out_written`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and
/// `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_clip_events(
    world: *mut AbyssWorldHandle,
    clip: u64,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let text = handle.world.clip_events(clip)?;
        // SAFETY: forwarded to the caller's obligations on the buffer and `out_written`.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

/// Holds the animator `entity` `time` seconds into clip `clip`, paused there, as an editor's
/// playhead shows it; another clip is cut to. See `abyss_core::animation::pose`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_animator_pose(
    world: *mut AbyssWorldHandle,
    entity: u64,
    clip: u64,
    time: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.pose_clip(entity, clip, time)
    })
}

/// What a curve writing `field` - `BackgroundColor.a`, `Node.width` - would start from on `entity`:
/// what is shown, the copy a UI document's canvas draws for an element of the draft among it. Its
/// number to `out_value`, the unit of a length (0 px, 1 %, 2 vw, 3 vh, 4 vmin, 5 vmax) to
/// `out_unit`, and to `out_found` zero where the entity carries no such component. See
/// `abyss_core::animation::values`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `field` must be a null-terminated UTF-8 string, `out_value` valid for
/// writing an `f32`, and `out_unit` and `out_found` for writing a `u32` each.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_curve_value(
    world: *mut AbyssWorldHandle,
    entity: u64,
    field: *const c_char,
    out_value: *mut f32,
    out_unit: *mut u32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let field = unsafe { text_arg(field, "field") }?;
        let shown = handle.world.curve_value(entity, field)?;
        let (value, unit) = shown.unwrap_or((0.0, abyss_core::model::animation::LengthUnit::Px));
        let unit = abyss_core::model::animation::LengthUnit::ALL
            .iter()
            .position(|known| *known == unit)
            .unwrap_or(0) as u32;
        // SAFETY: forwarded to the caller's obligations on the outputs.
        unsafe {
            write_out(out_value, value, "out_value")?;
            write_out(out_unit, unit, "out_unit")?;
            write_out(out_found, u32::from(shown.is_some()), "out_found")
        }
    })
}

/// Holds the copy a UI document's canvas draws for the draft's animator `entity` `time` seconds
/// into clip `clip`, as an editor's playhead shows it; zero to `out_found` where the canvas draws no
/// copy of it. See `abyss_core::world::AbyssWorld::pose_canvas`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_found` must be valid for writing a `u32`.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_canvas_pose(
    world: *mut AbyssWorldHandle,
    entity: u64,
    clip: u64,
    time: f32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let found = handle.world.pose_canvas(entity, clip, time)?;
        // SAFETY: forwarded to the caller's obligation on `out_found`.
        unsafe { write_out(out_found, u32::from(found), "out_found") }
    })
}

/// Lets go of the copy `abyss_ui_canvas_pose` held, what its clip wrote put back; zero to
/// `out_found` where the canvas draws no copy of it.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_found` must be valid for writing a `u32`.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_canvas_pose_end(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let found = handle.world.end_canvas_pose(entity)?;
        // SAFETY: forwarded to the caller's obligation on `out_found`.
        unsafe { write_out(out_found, u32::from(found), "out_found") }
    })
}

/// Shows the scene's objects under the animator `entity` `time` seconds into the clip `clip`, as
/// the Animation window's playhead shows them, in what is drawn alone, from the next frame until
/// [`abyss_scene_pose_end`]; zero to `out_shows` where the clip writes nothing a pose shows. See
/// `abyss_core::animation::scene_pose`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_shows` must be valid for writing a `u32`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_scene_pose(
    world: *mut AbyssWorldHandle,
    entity: u64,
    clip: u64,
    time: f32,
    out_shows: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let shows = handle.world.pose_scene(entity, clip, time)?;
        // SAFETY: forwarded to the caller's obligation on `out_shows`.
        unsafe { write_out(out_shows, u32::from(shows), "out_shows") }
    })
}

/// Lets go of what [`abyss_scene_pose`] showed under the animator `entity`: drawn as it is from the
/// next frame. Nothing where none is shown.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_scene_pose_end(world: *mut AbyssWorldHandle, entity: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.end_scene_pose(entity)
    })
}

/// Writes the clip `clip` of the imported model `artifact` into `out` as a clip file's JSON, its
/// own copy to save beside the model: each channel as curves and orientations of its node, its
/// events, curves, sync markers and root motion, with the keys its neighbors make left out. Takes
/// no world. See `abyss_core::animation::clip_file::copied`.
///
/// Two calls, as for [`abyss_asset_path`]: `out_written` always receives the bytes needed.
///
/// # Safety
///
/// `artifact` and `clip` must be null-terminated UTF-8 strings, `out` null or valid for writing
/// `capacity` bytes, and `out_written` valid for writing a `u32`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_clip_file_of_model(
    artifact: *const c_char,
    clip: *const c_char,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let artifact = unsafe { text_arg(artifact, "artifact") }?;
        // SAFETY: forwarded to the caller's obligations.
        let clip = unsafe { text_arg(clip, "clip") }?;
        let copy = abyss_core::animation::clip_file::copied::of_model(
            std::path::Path::new(artifact),
            clip,
            abyss_core::animation::clip_file::copied::Tolerance::COPY,
        )?;

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_text(&copy.to_json(), out, capacity, out_written) }
    })
}

/// Plays clip `clip` on the animator `entity`, faded in over `fade` seconds - at once for zero -
/// and looping as `looped` says: 0 as the clip's own setting, 1 looping, 2 once; on an animator a
/// controller runs, on the layer `layer` names - `abyss_core::animation::layer_key` of its name, 0
/// for the first - at `priority`. What already plays is carried on; an entity with no animator yet
/// plays it once it has one. `out_action` receives the action's id. See
/// `abyss_core::animation::play_action`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_action` valid for writing a `u64`.
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments)]
pub unsafe extern "C" fn abyss_animator_play(
    world: *mut AbyssWorldHandle,
    entity: u64,
    clip: u64,
    fade: f32,
    looped: u32,
    layer: u64,
    priority: i32,
    out_action: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let looped = match looped {
            0 => None,
            1 => Some(true),
            2 => Some(false),
            other => {
                return Err(AbyssError::InvalidAnimation(format!(
                    "{other} is not how a clip loops: 0 as it says, 1 looping, 2 once"
                )));
            }
        };
        let action = handle.world.play_action(entity, clip, fade, looped, layer, priority)?;
        // SAFETY: forwarded to the caller's obligations on `out_action`.
        unsafe { write_out(out_action, action, "out_action") }
    })
}

/// Stops every clip the animator `entity` plays, at once; on one a controller runs, what code
/// played on the layer `layer` names, 0 for every layer's. See `abyss_core::animation::stop_layer`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_animator_stop(
    world: *mut AbyssWorldHandle,
    entity: u64,
    layer: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.stop_layer(entity, layer)
    })
}

/// Writes to `out_moved` how far the animator `entity`'s clips moved it on the last frame, in its
/// own space as it stood, to `out_turned` how far they turned it about its up axis in radians, and to
/// `out_found` zero where it has played no clip with root motion. See
/// `abyss_core::world::AbyssWorld::root_motion`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_moved` valid for writing three `f32`s, `out_turned` one, and
/// `out_found` a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_root_motion(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_moved: *mut [f32; 3],
    out_turned: *mut f32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let step = handle.world.root_motion(entity)?;
        let (moved, turned) = step.unwrap_or_default();
        // SAFETY: forwarded to the caller's obligations on the outputs.
        unsafe {
            write_out(out_moved, moved.to_array(), "out_moved")?;
            write_out(out_turned, turned, "out_turned")?;
            write_out(out_found, u32::from(step.is_some()), "out_found")
        }
    })
}

/// Makes the component `component` one that takes the root motion of an animator on an entity
/// carrying it or under one. See `abyss_core::world::AbyssWorld::claim_root_motion`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_root_motion_claim(
    world: *mut AbyssWorldHandle,
    component: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.claim_root_motion(component)
    })
}

/// Writes to `out_moved` and `out_turned` the root motion given to `entity` since it was last
/// taken - its travel in the world and its turning about the up axis, in radians - and leaves none.
/// See `abyss_core::world::AbyssWorld::take_root_motion`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_moved` valid for writing three `f32`s and `out_turned` one.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_root_motion_take(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_moved: *mut [f32; 3],
    out_turned: *mut f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let (moved, turned) = handle.world.take_root_motion(entity)?;
        // SAFETY: forwarded to the caller's obligations on the outputs.
        unsafe {
            write_out(out_moved, moved.to_array(), "out_moved")?;
            write_out(out_turned, turned, "out_turned")
        }
    })
}

/// Writes to `out_state` how the action `action` played on the animator `entity` is getting on,
/// or how it ended, as an `abyss_core::animation::ActionState`. See
/// `abyss_core::animation::action_state`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_state` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_animator_action(
    world: *mut AbyssWorldHandle,
    entity: u64,
    action: u64,
    out_state: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let state = handle.world.action_state(entity, action)?;
        // SAFETY: forwarded to the caller's obligations on `out_state`.
        unsafe { write_out(out_state, state as u32, "out_state") }
    })
}

/// Has the layer `layer` names - `abyss_core::animation::layer_key` of its name - of the animator
/// `entity`, which a controller runs, weigh `weight`, from 0 to 1, going there over `fade`
/// seconds. See `abyss_core::animation::set_layer_weight`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_animator_layer_weight(
    world: *mut AbyssWorldHandle,
    entity: u64,
    layer: u64,
    weight: f32,
    fade: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_layer_weight(entity, layer, weight, fade)
    })
}

/// Fills `out_clips` with every clip the animator `entity` plays, the one last played first, as
/// `abyss_core::animation::ClipState`s; `out_total` receives how many there are. See
/// `abyss_core::animation::state`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_clips` null or valid for writing `capacity` `ClipState`s, and
/// both out counts valid for writing a `u32`.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_animator_state(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_clips: *mut abyss_core::animation::ClipState,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let clips = handle.world.animator_state(entity)?;
        // SAFETY: forwarded to the caller's obligations on the buffer and the out counts.
        unsafe { write_rows(&clips, out_clips, capacity, out_written, out_total) }
    })
}

/// Writes what the animator `entity` plays, layer by layer, as its controller runs it: each layer
/// to `out_layers`, all their states in order to `out_states`, and each blend space's points'
/// shares in order to `out_shares`, each with its count written and its total, as
/// [`abyss_animator_state`] writes clips. Nothing for an animator no controller runs. See
/// `abyss_core::animation::states::layers`.
///
/// # Safety
///
/// See [`abyss_world_create`]; each buffer must be null or valid for writing its capacity of rows,
/// and each count valid for writing a `u32`.
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments)]
pub unsafe extern "C" fn abyss_animator_layers(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_layers: *mut abyss_core::animation::states::LayerReport,
    layer_capacity: u32,
    out_layers_written: *mut u32,
    out_layers_total: *mut u32,
    out_states: *mut abyss_core::animation::states::StateReport,
    state_capacity: u32,
    out_states_written: *mut u32,
    out_states_total: *mut u32,
    out_shares: *mut f32,
    share_capacity: u32,
    out_shares_written: *mut u32,
    out_shares_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let (layers, states, shares) = handle.world.animator_layers(entity)?;
        // SAFETY: forwarded to the caller's obligations on the buffers and the out counts.
        unsafe {
            write_rows(&layers, out_layers, layer_capacity, out_layers_written, out_layers_total)?;
            write_rows(&states, out_states, state_capacity, out_states_written, out_states_total)?;
            write_rows(&shares, out_shares, share_capacity, out_shares_written, out_shares_total)
        }
    })
}

/// The points of a blend space, `count` of them, each two numbers at `points`, or why there are
/// too many.
///
/// # Safety
///
/// `points` must be null with no count, or valid for reading `count` pairs of `f32`s.
unsafe fn blend_points<'a>(points: *const f32, count: u32) -> AbyssResult<&'a [[f32; 2]]> {
    if count as usize > abyss_core::animation::blend::MOST_POINTS {
        return Err(AbyssError::InvalidAnimation(format!(
            "a blend space has {count} points, and one has no more than {}",
            abyss_core::animation::blend::MOST_POINTS
        )));
    }
    // SAFETY: forwarded to the caller's obligations.
    unsafe { slice_from(points.cast::<[f32; 2]>(), count, "points") }
}

/// Writes the triangles a blend space on a plane joins its `count` points into, at `points` as
/// pairs of numbers, to `out_triangles` as three places each, with the count written and the total,
/// as [`abyss_animator_state`] writes clips. See `abyss_core::animation::blend::triangles`. Needs no
/// world: what the editor draws a blend space by.
///
/// # Safety
///
/// `points` must be null with no count, or valid for reading `count` pairs of `f32`s;
/// `out_triangles` null or valid for writing `capacity` triangles of three `u32`s; each count valid
/// for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_blend_triangles(
    points: *const f32,
    count: u32,
    out_triangles: *mut [u32; 3],
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let points = unsafe { blend_points(points, count) }?;
        let made: Vec<[u32; 3]> = abyss_core::animation::blend::triangles(points)
            .into_iter()
            .map(|corners| corners.map(|corner| corner as u32))
            .collect();
        // SAFETY: forwarded to the caller's obligations on the buffer and the out counts.
        unsafe { write_rows(&made, out_triangles, capacity, out_written, out_total) }
    })
}

/// Writes each of a blend space's `count` points' share of the mix where its fields are `x` and `y`
/// to `out_shares`: on a plane where `plane` is not 0, else on a line along `x`. See
/// `abyss_core::animation::blend`. Needs no world: what the editor shows a blend space's mix by
/// before the game plays.
///
/// # Safety
///
/// `points` must be null with no count, or valid for reading `count` pairs of `f32`s, and
/// `out_shares` valid for writing `count` `f32`s.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_blend_shares(
    points: *const f32,
    count: u32,
    plane: u32,
    x: f32,
    y: f32,
    out_shares: *mut f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let points = unsafe { blend_points(points, count) }?;
        if points.is_empty() {
            return Ok(());
        }
        if out_shares.is_null() {
            return Err(AbyssError::NullArgument("out_shares"));
        }
        // SAFETY: the caller guarantees `out_shares` is valid for writing `count` floats.
        let out = unsafe { slice::from_raw_parts_mut(out_shares, points.len()) };
        if plane != 0 {
            let made = abyss_core::animation::blend::triangles(points);
            abyss_core::animation::blend::shares_on_plane(points, &made, [x, y], out);
        } else {
            let line: Vec<f32> = points.iter().map(|point| point[0]).collect();
            abyss_core::animation::blend::shares_on_line(&line, x, out);
        }
        Ok(())
    })
}

/// Reads the controller at `path` again for every animator naming it. See
/// `abyss_core::asset::AssetRegistry::reload_controller`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_controller_reload(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        handle.world.reload_controller(path)
    })
}

/// Writes what a built game reads of the controller at `path` to `out`. Two calls, as for
/// [`abyss_material_pack`]. See `abyss_core::animation::controller::pack`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string, `out` null or valid
/// for writing `capacity` bytes, and `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_controller_pack(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    out: *mut u8,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        let bytes = handle.world.pack_controller(path)?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_bytes(&bytes, out, capacity, out_written) }
    })
}

/// Reads the clip file at `path` again into the clips loaded of it. See
/// `abyss_core::asset::AssetRegistry::reload_clip_file`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_clip_file_reload(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        handle.world.reload_clip_file(path)
    })
}

/// Writes what a built game reads of the clip file at `path` to `out`. Two calls, as for
/// [`abyss_material_pack`]. See `abyss_core::animation::clip_file::pack`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string, `out` null or valid
/// for writing `capacity` bytes, and `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_clip_file_pack(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    out: *mut u8,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        let bytes = handle.world.pack_clip_file(path)?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_bytes(&bytes, out, capacity, out_written) }
    })
}

/// Checks `text` as a controller state's condition in this world: writes the mistake in it to
/// `out` - nothing for none - and where it is, in bytes, to `out_at`. Two calls, as for
/// [`abyss_material_file`]. See `abyss_core::animation::states::check_condition`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `text` must be a null-terminated UTF-8 string, `out` null or valid
/// for writing `capacity` bytes, and `out_written` and `out_at` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_condition_check(
    world: *mut AbyssWorldHandle,
    text: *const c_char,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
    out_at: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let text = unsafe { text_arg(text, "text") }?;
        let (message, at) = match handle.world.check_condition(text)? {
            Ok(()) => (String::new(), 0),
            Err(mistake) => (mistake.message, mistake.at),
        };
        // SAFETY: forwarded to the caller's obligation on `out_at`.
        unsafe { write_out(out_at, u32::try_from(at).unwrap_or(u32::MAX), "out_at") }?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_text(&message, out, capacity, out_written) }
    })
}

/// Writes every field a controller state's condition can read in this world to `out`: a line
/// each, `Component.Field`, a tab, `1` for one true or false or `0` for a number, a tab, and how
/// long its component's name is - a game's is in full, `Abyss.Orbit.Wobble`, dots and all. Two
/// calls, as for [`abyss_material_file`]. See `abyss_core::animation::states::readable_fields`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and
/// `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_condition_fields(
    world: *mut AbyssWorldHandle,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let mut text = String::new();
        for (name, kind) in handle.world.condition_fields()? {
            let flag = u8::from(kind == abyss_core::animation::condition::Kind::Bool);
            let component = handle.world.field_component(&name)?.len();
            text.push_str(&format!("{name}\t{flag}\t{component}\n"));
        }
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

/// Starts a tween of what `fields` names on `entity` - each a clip's name of a number or a whole
/// rotation, one to a line - to the `to_count` numbers at `to`, from as many at `from`, or from
/// where each value is where it is null: one number a field, four (X, Y, Z, W) a rotation. It
/// takes `seconds` one way, waits `delay` first, eases by `ease` (an `abyss_core::tween::Ease`),
/// goes `loops` times (none: on and on), back every other time where `flags` has bit 0, by the
/// real clock where it has bit 1; a UI length goes in the unit `unit` (as [`abyss_curve_value`]
/// numbers them). Its id to `out_id`. See `abyss_core::tween::start`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `fields` must be a null-terminated UTF-8 string, `to` valid for
/// reading `to_count` floats, `from` null or valid for reading as many, and `out_id` valid for
/// writing a `u64`.
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments)]
pub unsafe extern "C" fn abyss_tween_start(
    world: *mut AbyssWorldHandle,
    entity: u64,
    fields: *const c_char,
    to: *const f32,
    to_count: u32,
    from: *const f32,
    seconds: f32,
    delay: f32,
    ease: u32,
    loops: u32,
    flags: u32,
    unit: u32,
    out_id: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let fields = unsafe { text_arg(fields, "fields") }?;
        // SAFETY: as above.
        let to = unsafe { slice_from(to, to_count, "to") }?;
        // Null for none.
        let from = if from.is_null() {
            None
        } else {
            // SAFETY: as above.
            Some(unsafe { slice_from(from, to_count, "from") }?)
        };
        let ease = abyss_core::tween::Ease::from_number(ease).ok_or_else(|| {
            AbyssError::InvalidAnimation(format!("{ease} is no ease a tween knows"))
        })?;
        let unit = abyss_core::model::animation::LengthUnit::ALL
            .get(unit as usize)
            .copied()
            .unwrap_or_default();
        let timing = abyss_core::tween::TweenTiming {
            seconds,
            delay,
            ease,
            loops,
            ping_pong: flags & 1 != 0,
            unscaled: flags & 2 != 0,
        };
        let fields: Vec<&str> = fields.split('\n').collect();
        let id = handle.world.start_tween(entity, &fields, to, from, unit, timing)?;
        // SAFETY: forwarded to the caller's obligations on `out_id`.
        unsafe { write_out(out_id, id, "out_id") }
    })
}

/// Writes to `out_state` how the tween `id` is getting on, or how it ended, as an
/// `abyss_core::tween::TweenState`. See `abyss_core::tween::state`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_state` valid for writing a `u32`.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_tween_state(
    world: *mut AbyssWorldHandle,
    id: u64,
    out_state: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let state = handle.world.tween_state(id)?;
        // SAFETY: forwarded to the caller's obligations on `out_state`.
        unsafe { write_out(out_state, state as u32, "out_state") }
    })
}

/// Stops the tween `id` where it is, or where it goes where `complete` is not zero; to
/// `out_stopped` 1 where it was running, else 0. See `abyss_core::tween::stop`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_stopped` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_tween_stop(
    world: *mut AbyssWorldHandle,
    id: u64,
    complete: u32,
    out_stopped: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let stopped = handle.world.stop_tween(id, complete != 0)?;
        // SAFETY: forwarded to the caller's obligations on `out_stopped`.
        unsafe { write_out(out_stopped, u32::from(stopped), "out_stopped") }
    })
}

/// Stops every tween of `entity` where each is; how many there were to `out_count`. See
/// `abyss_core::tween::stop_all`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_count` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_tween_stop_all(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let count = handle.world.stop_tweens(entity)?;
        // SAFETY: forwarded to the caller's obligations on `out_count`.
        unsafe { write_out(out_count, u32::try_from(count).unwrap_or(u32::MAX), "out_count") }
    })
}

/// Starts a tween of `material`'s value `name` - one of the shader's it runs, or of Bevy's own
/// surface - to the `to_count` numbers at `to`, from as many at `from`, or from what it holds where
/// that is null; timed as [`abyss_tween_start`] says. The material itself is changed, for
/// everything drawn with it. Its id to `out_id`, which [`abyss_tween_state`] and
/// [`abyss_tween_stop`] take as an entity's tween's. See `abyss_core::tween::start_material`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a null-terminated UTF-8 string, `to` valid for
/// reading `to_count` floats, `from` null or valid for reading as many, and `out_id` valid for
/// writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_tween_start(
    world: *mut AbyssWorldHandle,
    material: u64,
    name: *const c_char,
    to: *const f32,
    to_count: u32,
    from: *const f32,
    seconds: f32,
    delay: f32,
    ease: u32,
    loops: u32,
    flags: u32,
    out_id: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        // SAFETY: as above.
        let to = unsafe { slice_from(to, to_count, "to") }?;
        // Null for none.
        let from = if from.is_null() {
            None
        } else {
            // SAFETY: as above.
            Some(unsafe { slice_from(from, to_count, "from") }?)
        };
        let ease = abyss_core::tween::Ease::from_number(ease).ok_or_else(|| {
            AbyssError::InvalidAnimation(format!("{ease} is no ease a tween knows"))
        })?;
        let timing = abyss_core::tween::TweenTiming {
            seconds,
            delay,
            ease,
            loops,
            ping_pong: flags & 1 != 0,
            unscaled: flags & 2 != 0,
        };
        let id = handle.world.start_material_tween(material, name, to, from, timing)?;
        // SAFETY: forwarded to the caller's obligations on `out_id`.
        unsafe { write_out(out_id, id, "out_id") }
    })
}

/// Stops every tween of `material`'s values where each is, and writes how many there were to
/// `out_count`. See `abyss_core::tween::stop_all_material`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_count` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_tweens_stop(
    world: *mut AbyssWorldHandle,
    material: u64,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let count = handle.world.stop_material_tweens(material)?;
        // SAFETY: forwarded to the caller's obligations on `out_count`.
        unsafe { write_out(out_count, u32::try_from(count).unwrap_or(u32::MAX), "out_count") }
    })
}
