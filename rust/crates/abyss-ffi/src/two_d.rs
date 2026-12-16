//! Tilemaps, the 2D camera's shake and screen, and 2D lights.

use super::*;

/// Puts each of the `count` cells at `cells` in its cell of the Tilemap on `entity` - its slice, 0
/// for none, flipped as its flags say - writing its tiles' text once; see `abyss_core::tilemap`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `cells` must be valid for reading `count` cells, or null with none.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_tilemaps_set_tiles(
    world: *mut AbyssWorldHandle,
    entity: u64,
    cells: *const TileCell,
    count: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let given: &[TileCell] = if count == 0 {
            &[]
        } else if cells.is_null() {
            return Err(AbyssError::NullArgument("cells"));
        } else {
            // SAFETY: the caller guarantees `cells` holds `count` cells.
            unsafe { core::slice::from_raw_parts(cells, count as usize) }
        };
        handle.world.set_tiles(entity, given)
    })
}

/// Writes what the cell at `x`, `y` of the Tilemap on `entity` holds to `out`: its slice, 0 for
/// none, and its flips.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be valid for writing a cell.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_tilemaps_tile(
    world: *mut AbyssWorldHandle,
    entity: u64,
    x: i32,
    y: i32,
    out: *mut TileCell,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let cell = handle.world.tile_at(entity, x, y)?;
        // SAFETY: forwarded to the caller's obligation on `out`.
        unsafe { write_out(out, cell, "out") }
    })
}

/// Writes every cell of the Tilemap on `entity` holding a tile to `out`, as many as `capacity` holds,
/// and how many there are to `out_count`: called first with no room to learn how many.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` cells, and
/// `out_count` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_tilemaps_tiles(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out: *mut TileCell,
    capacity: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let cells = handle.world.tiles(entity)?;
        // SAFETY: forwarded to the caller's obligations on `out` and `out_count`.
        unsafe { write_some(&cells, out, capacity, out_count, "out_count") }
    })
}

/// Fills the cells of the Tilemap on `entity` joined by their sides to the cell `cell` says, holding
/// what it holds, with its slice - 0 empties them - flipped as its flags say, and writes how many
/// changed to `out_count`; see `abyss_core::tilemap::fill_tiles`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `cell` must be valid for reading a cell and `out_count` for writing a
/// `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_tilemaps_fill(
    world: *mut AbyssWorldHandle,
    entity: u64,
    cell: *const TileCell,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        if cell.is_null() {
            return Err(AbyssError::NullArgument("cell"));
        }
        // SAFETY: checked non-null, and the caller guarantees it holds a cell.
        let cell = unsafe { cell.read() };
        let count = handle.world.fill_tiles(entity, cell)?;
        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, count, "out_count") }
    })
}

/// Writes the version of the outline of the Tilemap on `entity` as Physics 2D meets it to
/// `out_version`, the outline made again first where it is stale: what changes only as the outline
/// does. See `abyss_core::tilemap::outlines`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_version` must be valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_tilemaps_outline_version(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_version: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let version = handle.world.tilemap_outline_version(entity)?;
        // SAFETY: forwarded to the caller's obligation on `out_version`.
        unsafe { write_out(out_version, version, "out_version") }
    })
}

/// Shakes the camera on `camera` as far as `strength` units at most, fading over `seconds`: a
/// stronger shake than the one going on takes over, and a weaker one does nothing. See
/// `abyss_core::camera_follow::shake`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_shake(
    world: *mut AbyssWorldHandle,
    camera: u64,
    strength: f32,
    seconds: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.shake_camera(camera, strength, seconds)
    })
}

/// Writes the shot the camera on `director` shows now, by its bits, to `out_shot`: 0 where it shows
/// none. See `abyss_core::camera_shots::live_shot`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_shot` must be valid for writing a `u64`.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_camera_live_shot(
    world: *mut AbyssWorldHandle,
    director: u64,
    out_shot: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let shot = handle.world.live_shot(director)?;
        // SAFETY: forwarded to the caller's obligation on `out_shot`.
        unsafe { write_out(out_shot, shot, "out_shot") }
    })
}

/// Writes the yaw and pitch of the Look Control on `shot`, in degrees, to `out_look`. See
/// `abyss_core::camera_shots::look_of`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_look` must be valid for writing two `f32`s.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_camera_look(
    world: *mut AbyssWorldHandle,
    shot: u64,
    out_look: *mut [f32; 2],
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let look = handle.world.camera_look(shot)?;
        // SAFETY: forwarded to the caller's obligation on `out_look`.
        unsafe { write_out(out_look, look, "out_look") }
    })
}

/// Turns the Look Control on `shot` to `yaw` and `pitch`, in degrees, at once. See
/// `abyss_core::camera_shots::set_look`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_camera_set_look(
    world: *mut AbyssWorldHandle,
    shot: u64,
    yaw: f32,
    pitch: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_camera_look(shot, yaw, pitch)
    })
}

/// Has the shot `shot` follow `target`, or nothing for 0: the Target of its First Person and of its
/// Third Person. See `abyss_core::camera_shots::set_target`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_camera_set_target(
    world: *mut AbyssWorldHandle,
    shot: u64,
    target: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_camera_target(shot, target)
    })
}

/// Has the Look At Target on the shot `shot` turn toward `target`, or nothing for 0. See
/// `abyss_core::camera_shots::set_look_at_target`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_camera_set_look_at_target(
    world: *mut AbyssWorldHandle,
    shot: u64,
    target: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_camera_look_at_target(shot, target)
    })
}

/// Has every camera with a Camera Director look through the shot `shot` while the game is edited,
/// as it would as play starts, from the next frame until another or 0 is named: what the editor
/// does for the shot it has selected. See `abyss_core::camera_shots::look_through`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_camera_look_through(world: *mut AbyssWorldHandle, shot: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.look_through_shot(shot)
    })
}

/// Writes the point of the world on the XY plane under `x`, `y` - logical pixels from the top left
/// of where the camera on `camera` draws, through a Pixel Perfect Camera's enlargement - to
/// `out_point`, and to `out_found` one where it sees one there and zero where not. See
/// `abyss_core::pixel_camera::screen_to_world`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_point` must be valid for writing two `f32`s and `out_found`
/// a `u32`.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_camera_screen_to_world(
    world: *mut AbyssWorldHandle,
    camera: u64,
    x: f32,
    y: f32,
    out_point: *mut [f32; 2],
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let found = handle.world.screen_to_world(camera, [x, y])?;
        // SAFETY: forwarded to the caller's obligations on the outs.
        unsafe {
            write_out(out_point, found.unwrap_or_default(), "out_point")?;
            write_out(out_found, u32::from(found.is_some()), "out_found")
        }
    })
}

/// Writes the ray the camera on `camera` sees along through the point `x`, `y` - logical pixels
/// from the top left of where it draws, through a Pixel Perfect Camera's enlargement - where it
/// starts to `out_origin` and the way it goes, a unit long, to `out_direction`, and to `out_found`
/// one where it sees anything through it and zero where not. What is under the pointer in a 3D
/// world is what the ray meets first. See `abyss_core::pixel_camera::screen_ray`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_origin` and `out_direction` must be valid for writing three
/// `f32`s each and `out_found` a `u32`.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_camera_screen_ray(
    world: *mut AbyssWorldHandle,
    camera: u64,
    x: f32,
    y: f32,
    out_origin: *mut [f32; 3],
    out_direction: *mut [f32; 3],
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let found = handle.world.screen_ray(camera, [x, y])?;
        let (origin, direction) = found.unwrap_or_default();
        // SAFETY: forwarded to the caller's obligations on the outs.
        unsafe {
            write_out(out_origin, origin, "out_origin")?;
            write_out(out_direction, direction, "out_direction")?;
            write_out(out_found, u32::from(found.is_some()), "out_found")
        }
    })
}

/// Writes where the world's `point` is drawn - logical pixels from the top left of where the
/// camera on `camera` draws, through a Pixel Perfect Camera's enlargement - to `out_at`, and to
/// `out_found` one where it sees it and zero where not. See
/// `abyss_core::pixel_camera::world_to_screen`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `point` must be valid for reading three `f32`s, `out_at` for
/// writing two and `out_found` a `u32`.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_camera_world_to_screen(
    world: *mut AbyssWorldHandle,
    camera: u64,
    point: *const [f32; 3],
    out_at: *mut [f32; 2],
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        if point.is_null() {
            return Err(AbyssError::NullArgument("point"));
        }
        // SAFETY: checked non-null, and the caller guarantees three `f32`s.
        let point = unsafe { *point };
        let found = handle.world.world_to_screen(camera, point)?;
        // SAFETY: forwarded to the caller's obligations on the outs.
        unsafe {
            write_out(out_at, found.unwrap_or_default(), "out_at")?;
            write_out(out_found, u32::from(found.is_some()), "out_found")
        }
    })
}

/// Writes how lit the world's point `x`, `y` is by its 2D lights to `out_light`, linear red, green
/// and blue: what multiplies what is drawn there, one as drawn. See `abyss_core::light2d::light_at`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_light` must be valid for writing three `f32`s.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_lights2d_light_at(
    world: *mut AbyssWorldHandle,
    x: f32,
    y: f32,
    out_light: *mut [f32; 3],
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let light = handle.world.light_2d_at([x, y])?;
        // SAFETY: forwarded to the caller's obligation on `out_light`.
        unsafe { write_out(out_light, light, "out_light") }
    })
}

/// Writes the outline of the Tilemap on `entity` as Physics 2D meets it: its version to
/// `out_version`, the corners of every line to `points` and where each line is among them to
/// `paths`, as many as each holds, and how many there are of each to `out_point_count` and
/// `out_path_count`. See `abyss_core::tilemap::outlines`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `points` and `paths` must be null or valid for writing
/// `points_capacity` corners and `paths_capacity` lines, and the three outs valid for writing.
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments, reason = "two buffers, each with its capacity and its count")]
pub unsafe extern "C" fn abyss_tilemaps_outlines(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_version: *mut u64,
    points: *mut [f32; 2],
    points_capacity: u32,
    out_point_count: *mut u32,
    paths: *mut abyss_core::tilemap::TileOutlinePath,
    paths_capacity: u32,
    out_path_count: *mut u32,
) -> i32 {
    use abyss_core::tilemap::TileOutlinePath;

    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let (version, outlines) = handle.world.tilemap_outlines(entity)?;
        let mut corners = 0u32;
        for (at, outline) in outlines.iter().enumerate() {
            let flags = if outline.closed { TileOutlinePath::CLOSED } else { 0 }
                | if outline.one_way { TileOutlinePath::ONE_WAY } else { 0 };
            let path = TileOutlinePath {
                first: corners,
                count: outline.points.len() as u32,
                flags,
                reserved: 0,
            };
            if !paths.is_null() && (at as u32) < paths_capacity {
                // SAFETY: the caller guarantees `paths` holds `paths_capacity` lines.
                unsafe { paths.add(at).write(path) };
            }
            for point in &outline.points {
                if !points.is_null() && corners < points_capacity {
                    // SAFETY: the caller guarantees `points` holds `points_capacity` corners.
                    unsafe { points.add(corners as usize).write(point.to_array()) };
                }
                corners += 1;
            }
        }
        // SAFETY: forwarded to the caller's obligations on the outs.
        unsafe {
            write_out(out_version, version, "out_version")?;
            write_out(out_point_count, corners, "out_point_count")?;
            write_out(out_path_count, outlines.len() as u32, "out_path_count")
        }
    })
}

/// Takes every tile off the Tilemap on `entity`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_tilemaps_clear(world: *mut AbyssWorldHandle, entity: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.clear_tiles(entity)
    })
}

/// Writes how wide and tall a tile of the Tilemap on `entity` is, in units, to `out_size`: its Tile
/// Size, or its tile set's own. See `abyss_core::tilemap::cell_size`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_size` must be valid for writing two `f32`s.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_tilemaps_tile_size(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_size: *mut [f32; 2],
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let size = handle.world.tilemap_tile_size(entity)?;
        // SAFETY: forwarded to the caller's obligation on `out_size`.
        unsafe { write_out(out_size, size, "out_size") }
    })
}

/// Writes the cell of the Tilemap on `entity` the world's point `x`, `y`, `z` is over to `out_x`
/// and `out_y`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_x` and `out_y` must be valid for writing an `i32` each.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_tilemaps_cell_at(
    world: *mut AbyssWorldHandle,
    entity: u64,
    x: f32,
    y: f32,
    z: f32,
    out_x: *mut i32,
    out_y: *mut i32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let [cell_x, cell_y] = handle.world.tilemap_cell_at(entity, [x, y, z])?;
        // SAFETY: forwarded to the caller's obligations on `out_x` and `out_y`.
        unsafe {
            write_out(out_x, cell_x, "out_x")?;
            write_out(out_y, cell_y, "out_y")
        }
    })
}

/// Gives the Tilemap on `entity` the image `image` as its tile set, 0 for none.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_tilemaps_set_tileset(
    world: *mut AbyssWorldHandle,
    entity: u64,
    image: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_tileset(entity, image)
    })
}

/// Writes the image the Tilemap on `entity` takes its tiles from to `out_image`: 0 for none, and
/// for one the engine neither made nor read.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_image` must be valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_tilemaps_tileset(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_image: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let image = handle.world.tileset_of(entity)?;
        // SAFETY: forwarded to the caller's obligation on `out_image`.
        unsafe { write_out(out_image, image, "out_image") }
    })
}

/// Writes the identity of the slice called `name` of the tile set of the Tilemap on `entity` to
/// `out_slice`: what a game puts in a cell.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a null-terminated UTF-8 string and `out_slice` valid
/// for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_tilemaps_slice_named(
    world: *mut AbyssWorldHandle,
    entity: u64,
    name: *const c_char,
    out_slice: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        let slice = handle.world.tileset_slice_named(entity, name)?;
        // SAFETY: forwarded to the caller's obligation on `out_slice`.
        unsafe { write_out(out_slice, slice, "out_slice") }
    })
}
