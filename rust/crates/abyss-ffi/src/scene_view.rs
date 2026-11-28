//! What the Scene panel asks of the world: rays cast into it, what is drawn and how, outlines,
//! bones, placements, gizmos and what is picked.

use super::*;

/// Fills `out_hits` with the entities whose drawn meshes and sprites a ray passes through, topmost
/// first: the ray from `ox`, `oy`, `oz` along `dx`, `dy`, `dz`, in world space. What a click in the
/// editor's Scene panel picks from; see `abyss_core::pick::cast_ray`.
///
/// `out_total` receives how many there are, so a caller can size its buffer by asking with a null
/// one, as with [`abyss_monitors`]. None in a world with no meshes, or for a ray going nowhere.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_hits` must be null or valid for writing `capacity`
/// `abyss_core::pick::RayHit`s, and both out counts valid for writing a `u32`.
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments)]
pub unsafe extern "C" fn abyss_world_cast_ray(
    world: *mut AbyssWorldHandle,
    ox: f32,
    oy: f32,
    oz: f32,
    dx: f32,
    dy: f32,
    dz: f32,
    out_hits: *mut abyss_core::pick::RayHit,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let hits = handle.world.cast_ray([ox, oy, oz], [dx, dy, dz]);

        let written = if out_hits.is_null() { 0 } else { (hits.len() as u32).min(capacity) };
        for (i, hit) in hits.iter().take(written as usize).enumerate() {
            // SAFETY: `i < written <= capacity`, and the caller guarantees `out_hits` is valid for
            // that many rows.
            unsafe { out_hits.add(i).write(*hit) };
        }

        // SAFETY: forwarded to the caller's obligations on the out counts.
        unsafe {
            write_out(out_written, written, "out_written")?;
            write_out(out_total, hits.len() as u32, "out_total")
        }
    })
}

/// Fills `out_entities` with the entities seen in the rectangle from `from_x`, `from_y` to `to_x`,
/// `to_y` of the view `lens` sees, from its top-left corner in the lens's units: every entity a
/// pixel there shows, nearer than anything else drawn at it, each once. What a rectangle dragged in
/// the editor's Scene panel picks from; see `abyss_core::seen::seen_in`.
///
/// `out_total` receives how many there are, so a caller can size its buffer by asking with a null
/// one, as with [`abyss_monitors`]. None for a lens that sees nothing, or a rectangle off the view.
///
/// # Safety
///
/// See [`abyss_world_create`]; `lens` must be valid for reading an `abyss_core::gizmo::Lens`,
/// `out_entities` null or valid for writing `capacity` `u64`s, and both out counts valid for
/// writing a `u32`.
#[editor_only]
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments)]
pub unsafe extern "C" fn abyss_world_seen_in(
    world: *mut AbyssWorldHandle,
    lens: *const abyss_core::gizmo::Lens,
    from_x: f32,
    from_y: f32,
    to_x: f32,
    to_y: f32,
    out_entities: *mut u64,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `lens` is null or valid for a read.
        let lens = unsafe { lens.as_ref() }.ok_or(AbyssError::NullArgument("lens"))?;
        let seen = handle.world.seen_in(lens, [from_x, from_y], [to_x, to_y]);

        // SAFETY: forwarded to the caller's obligations on the buffer and the out counts.
        unsafe { write_rows(&seen, out_entities, capacity, out_written, out_total) }
    })
}

/// Has the editor's Scene panel draw the scene as `draw` says - 0 shaded, 1 wireframe, 2 shaded
/// wireframe - and writes how it is drawn to `out_drawn`: shaded where the GPU draws no lines,
/// before the renderer has its device, and in a world with no renderer. Asked again the same, it
/// writes nothing, so a host may ask every frame. See `abyss_core::scene_draw`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_drawn` must be valid for writing a `u32`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_set_scene_draw(
    world: *mut AbyssWorldHandle,
    draw: u32,
    out_drawn: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let wanted = abyss_core::scene_draw::SceneDraw::from_code(draw)
            .ok_or(AbyssError::UnknownSceneDraw(draw))?;
        let drawn = handle.world.set_scene_draw(wanted);

        // SAFETY: forwarded to the caller's obligation on the out pointer.
        unsafe { write_out(out_drawn, drawn.code(), "out_drawn") }
    })
}

/// Has the editor's Scene panel draw its grid, or not - `shown` 1 or 0 - upright on the XY plane
/// for its 2D view where `upright` is 1, else on the ground. Asked again the same, it writes nothing,
/// so a host may ask every frame; nothing in a world with no renderer. See
/// `abyss_core::scene_grid`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_set_scene_grid(
    world: *mut AbyssWorldHandle,
    shown: u32,
    upright: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_scene_grid(shown != 0, upright != 0);
        Ok(())
    })
}

/// Draws `triangle_corners` corners at `triangles` - three floats each, three corners a triangle -
/// in `fill`, and `line_corners` at `lines` - two corners a line - in `line_color`, each color four
/// floats, sRGB red, green, blue and alpha, in the editor's Scene panel under `name`, replacing what
/// was drawn under it. Nothing in a world with no renderer. See `abyss_core::scene_drawing`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a live, null-terminated string; `triangles` and
/// `lines` valid for reading their corners' floats, or null where there are none; `fill` and
/// `line_color` valid for reading four floats.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_set_scene_drawing(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    triangles: *const f32,
    triangle_corners: u32,
    fill: *const f32,
    lines: *const f32,
    line_corners: u32,
    line_color: *const f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        // SAFETY: as above, a corner three floats.
        let triangles =
            unsafe { slice_from(triangles, triangle_corners.saturating_mul(3), "triangles") }?;
        // SAFETY: as above.
        let lines = unsafe { slice_from(lines, line_corners.saturating_mul(3), "lines") }?;
        // SAFETY: as above, four floats each.
        let fill = unsafe { slice_from(fill, 4, "fill") }?;
        // SAFETY: as above.
        let line_color = unsafe { slice_from(line_color, 4, "line_color") }?;

        let corners = |floats: &[f32]| -> Vec<[f32; 3]> { floats.as_chunks::<3>().0.to_vec() };
        let color = |floats: &[f32]| [floats[0], floats[1], floats[2], floats[3]];
        handle.world.set_scene_drawing(
            name,
            &corners(triangles),
            color(fill),
            &corners(lines),
            color(line_color),
        );
        Ok(())
    })
}

/// Draws as [`abyss_world_set_scene_drawing`] does, but flat: each corner two floats, on the XY
/// plane at `depth` along Z, over what a scene draws in 2D. See
/// `abyss_core::scene_drawing::set_scene_drawing_2d`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a live, null-terminated string; `triangles` and
/// `lines` valid for reading their corners' floats, or null where there are none; `fill` and
/// `line_color` valid for reading four floats.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_set_scene_drawing_2d(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    triangles: *const f32,
    triangle_corners: u32,
    fill: *const f32,
    lines: *const f32,
    line_corners: u32,
    line_color: *const f32,
    depth: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        // SAFETY: as above, a corner two floats.
        let triangles =
            unsafe { slice_from(triangles, triangle_corners.saturating_mul(2), "triangles") }?;
        // SAFETY: as above.
        let lines = unsafe { slice_from(lines, line_corners.saturating_mul(2), "lines") }?;
        // SAFETY: as above, four floats each.
        let fill = unsafe { slice_from(fill, 4, "fill") }?;
        // SAFETY: as above.
        let line_color = unsafe { slice_from(line_color, 4, "line_color") }?;
        let corners = |floats: &[f32]| -> Vec<[f32; 2]> { floats.as_chunks::<2>().0.to_vec() };
        let color = |floats: &[f32]| [floats[0], floats[1], floats[2], floats[3]];
        handle.world.set_scene_drawing_2d(
            name,
            &corners(triangles),
            color(fill),
            &corners(lines),
            color(line_color),
            depth,
        );
        Ok(())
    })
}

/// Takes away what was drawn in the editor's Scene panel under `name`; nothing where nothing was.
/// See `abyss_core::scene_drawing`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a live, null-terminated string.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_forget_scene_drawing(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        handle.world.forget_scene_drawing(name);
        Ok(())
    })
}

/// Has the editor's Scene panel lit by the scene's own lights, 2D lights included - `shown` 1 - or by
/// the editor's, its art drawn as it is, 0. Asked again the same, it writes nothing, so a host may
/// ask every frame. See `abyss_core::scene_lighting`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_set_scene_lighting(
    world: *mut AbyssWorldHandle,
    shown: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_scene_lighting(shown != 0);
        Ok(())
    })
}

/// Has the editor's Scene panel draw the sky the game's camera draws behind the scene - `shown` 1 -
/// or its clear color, 0. Asked again the same, it writes nothing, so a host may ask every frame.
/// See `abyss_core::scene_sky`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_set_scene_sky(
    world: *mut AbyssWorldHandle,
    shown: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_scene_sky(shown != 0);
        Ok(())
    })
}

/// Fills `out_markers` with every light and camera the editor's Scene panel marks, where it is and
/// what it is; see `abyss_core::gizmo::scene_markers`.
///
/// `out_total` receives how many there are, so a caller can size its buffer by asking with a null
/// one, as with [`abyss_monitors`].
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_markers` must be null or valid for writing `capacity`
/// `abyss_core::gizmo::SceneMarker`s, and both out counts valid for writing a `u32`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_scene_markers(
    world: *mut AbyssWorldHandle,
    out_markers: *mut abyss_core::gizmo::SceneMarker,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let markers = handle.world.scene_markers();

        // SAFETY: forwarded to the caller's obligations on the buffer and the out counts.
        unsafe { write_rows(&markers, out_markers, capacity, out_written, out_total) }
    })
}

/// Fills `out_bones` with every joint of every skin the editor's Scene panel draws the bones of,
/// where it is and the joint its bone starts from; see `abyss_core::gizmo::scene_bones`.
///
/// `out_total` receives how many there are, so a caller can size its buffer by asking with a null
/// one, as with [`abyss_monitors`].
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_bones` must be null or valid for writing `capacity`
/// `abyss_core::gizmo::SceneBone`s, and both out counts valid for writing a `u32`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_scene_bones(
    world: *mut AbyssWorldHandle,
    out_bones: *mut abyss_core::gizmo::SceneBone,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let bones = handle.world.scene_bones();

        // SAFETY: forwarded to the caller's obligations on the buffer and the out counts.
        unsafe { write_rows(&bones, out_bones, capacity, out_written, out_total) }
    })
}

/// Fills `out_edges` with the outline of what the `picked_count` entities at `picked` draw, and of
/// what is under them, seen through `lens`: what the editor's Scene panel outlines what is picked
/// with. See `abyss_core::gizmo::outline`.
///
/// `out_total` receives how many edges there are, so a caller can size its buffer by asking with a
/// null one, as with [`abyss_monitors`]. None for a lens that sees nothing.
///
/// # Safety
///
/// See [`abyss_world_create`]; `picked` must be null or valid for reading `picked_count` `u64`s,
/// `lens` valid for reading an `abyss_core::gizmo::Lens`, `out_edges` null or valid for writing
/// `capacity` `abyss_core::gizmo::OutlineEdge`s, and both out counts valid for writing a `u32`.
#[editor_only]
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments)]
pub unsafe extern "C" fn abyss_world_outline(
    world: *mut AbyssWorldHandle,
    picked: *const u64,
    picked_count: u32,
    lens: *const abyss_core::gizmo::Lens,
    out_edges: *mut abyss_core::gizmo::OutlineEdge,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligations on `picked`.
        let picked = unsafe { slice_from(picked, picked_count, "picked") }?;
        // SAFETY: the caller guarantees `lens` is null or valid for a read.
        let lens = unsafe { lens.as_ref() }.ok_or(AbyssError::NullArgument("lens"))?;
        let edges = handle.world.outline(picked, lens)?;

        // SAFETY: forwarded to the caller's obligations on the buffer and the out counts.
        unsafe { write_rows(&edges, out_edges, capacity, out_written, out_total) }
    })
}

/// Fills `out_placements` with each of the `picked_count` entities at `picked` that the editor's
/// move, rotate and scale handles can move, as they move it. See `abyss_core::handle::placements`.
///
/// There are never more than `picked_count`, so a buffer that long holds them all; `out_total`
/// receives how many there are.
///
/// # Safety
///
/// See [`abyss_world_create`]; `picked` must be null or valid for reading `picked_count` `u64`s,
/// `out_placements` null or valid for writing `capacity` `abyss_core::handle::Placement`s, and both
/// out counts valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_placements(
    world: *mut AbyssWorldHandle,
    picked: *const u64,
    picked_count: u32,
    out_placements: *mut abyss_core::handle::Placement,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligations on `picked`.
        let picked = unsafe { slice_from(picked, picked_count, "picked") }?;
        let placements = handle.world.placements(picked)?;

        // SAFETY: forwarded to the caller's obligations on the buffer and the out counts.
        unsafe { write_rows(&placements, out_placements, capacity, out_written, out_total) }
    })
}

/// Gives each of the `count` entities at `moves` its transform, and works out at once where it and
/// what is under it are in the world: what a handle dragged in the editor's Scene panel writes. All
/// of them or none. See `abyss_core::handle::place`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `moves` must be null or valid for reading `count`
/// `abyss_core::handle::Placed`s.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_place(
    world: *mut AbyssWorldHandle,
    moves: *const abyss_core::handle::Placed,
    count: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligations on `moves`.
        let moves = unsafe { slice_from(moves, count, "moves") }?;
        handle.world.place(moves)
    })
}

/// Starts preparing what a game will draw: mesh `meshes[i]` with material `materials[i]` for each
/// of `draw_count`, and the instance under each of `roots`, drawn once where nobody sees it so the
/// pipelines they take are compiled before they are seen. The batch goes to `out_batch`, which
/// [`abyss_prepared`] asks after. See `abyss_core::prepare`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `meshes` and `materials` must be null or valid for reading
/// `draw_count` ids each, `roots` null or valid for reading `root_count`, and `out_batch` valid
/// for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_prepare(
    world: *mut AbyssWorldHandle,
    meshes: *const u64,
    materials: *const u64,
    draw_count: u32,
    roots: *const u64,
    root_count: u32,
    out_batch: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligations on the three lists.
        let meshes = unsafe { slice_from(meshes, draw_count, "meshes") }?;
        // SAFETY: as above.
        let materials = unsafe { slice_from(materials, draw_count, "materials") }?;
        // SAFETY: as above.
        let roots = unsafe { slice_from(roots, root_count, "roots") }?;

        let draws: Vec<(u64, u64)> =
            meshes.iter().copied().zip(materials.iter().copied()).collect();
        let batch = handle.world.prepare(&draws, roots)?;
        // SAFETY: forwarded to the caller's obligations on `out_batch`.
        unsafe { write_out(out_batch, batch, "out_batch") }
    })
}

/// Writes 1 to `out_done` once batch `batch` of [`abyss_prepare`] is done, or for one never begun,
/// and 0 while it is being prepared. See `abyss_core::prepare::done`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_done` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_prepared(
    world: *mut AbyssWorldHandle,
    batch: u64,
    out_done: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let done = u32::from(handle.world.prepared(batch));
        // SAFETY: forwarded to the caller's obligations on `out_done`.
        unsafe { write_out(out_done, done, "out_done") }
    })
}

/// Fills `out_segments` with the lines a game's gizmos last drew, for the editor's Scene panel. See
/// `abyss_core::game_gizmos::segments`.
///
/// Pass null with a capacity of 0 to ask how many there are; `out_total` receives that either way.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_segments` must be null or valid for writing `capacity`
/// `abyss_core::game_gizmos::GizmoSegment`s, and both out counts valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_game_gizmos(
    world: *mut AbyssWorldHandle,
    out_segments: *mut abyss_core::game_gizmos::GizmoSegment,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let segments = handle.world.game_gizmos()?;

        // SAFETY: forwarded to the caller's obligations on the buffer and the out counts.
        unsafe { write_rows(&segments, out_segments, capacity, out_written, out_total) }
    })
}

/// Says that the `picked_count` entities at `picked` are what the editor has picked, for a game's
/// systems to read as `EditorSelection`, and writes those of them in the world, each once, in order,
/// to `out_kept` and how many to `out_kept_count`. See `abyss_core::game_gizmos::select`.
///
/// There are never more than `picked_count`, so a buffer that long holds them all.
///
/// # Safety
///
/// See [`abyss_world_create`]; `picked` must be null or valid for reading `picked_count` `u64`s,
/// `out_kept` null or valid for writing `picked_count` `u64`s, and `out_kept_count` valid for
/// writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_select(
    world: *mut AbyssWorldHandle,
    picked: *const u64,
    picked_count: u32,
    out_kept: *mut u64,
    out_kept_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligations on `picked`.
        let picked = unsafe { slice_from(picked, picked_count, "picked") }?;
        // Asked first, so nothing is said when there is nowhere to say how much.
        if out_kept_count.is_null() {
            return Err(AbyssError::NullArgument("out_kept_count"));
        }
        let kept = handle.world.select(picked)?;
        let mut written = 0;
        // SAFETY: forwarded to the caller's obligations on `out_kept` and `out_kept_count`.
        unsafe { write_rows(&kept, out_kept, picked_count, &mut written, out_kept_count) }
    })
}
