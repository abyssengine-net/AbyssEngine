//! Scenes and their entities: made, opened, loaded and unloaded, and each entity's name, place and
//! sprite.

use super::*;

/// Writes the image an entity's sprite draws to `out_image` — 0 for one the engine did not make or
/// load, or none — and whether it carries a `Sprite` to `out_found`. See
/// `abyss_core::asset::sprite_image`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_image` must be valid for writing a `u64`, and `out_found` for a
/// `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_sprite_image(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_image: *mut u64,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let found = handle.world.sprite_image(entity);

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_image, found.unwrap_or(abyss_core::asset::NO_ASSET), "out_image")?;
            write_out(out_found, u32::from(found.is_some()), "out_found")
        }
    })
}

/// Writes the size an entity's sprite takes from its image, in pixels — its rectangle of the
/// image, its cell of an atlas, or the whole image; zero for one not read yet — to `out_size`, and
/// whether it carries a `Sprite` to `out_found`. See `abyss_core::sprite::natural_size`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_size` must be valid for writing two `f32`s, and `out_found` for
/// a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_sprite_size(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_size: *mut [f32; 2],
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let found = handle.world.sprite_natural_size(entity);

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_size, found.unwrap_or_default(), "out_size")?;
            write_out(out_found, u32::from(found.is_some()), "out_found")
        }
    })
}

/// Has an entity's sprite draw an image — 0 for none, which draws Bevy's default — giving it a
/// `Sprite` drawing it if it carries none; zero to `out_found` where the entity is gone. See
/// `abyss_core::asset::set_sprite_image`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_found` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_set_sprite_image(
    world: *mut AbyssWorldHandle,
    entity: u64,
    image: u64,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let found = handle.world.set_sprite_image(entity, image)?;

        // SAFETY: forwarded to the caller's obligation on `out_found`.
        unsafe { write_out(out_found, u32::from(found), "out_found") }
    })
}

/// Has an entity's sprite draw the slice called `name` of `image`, an image cut into slices, giving
/// it a `Sprite` if it carries none; zero to `out_found` where the entity is gone. See
/// `abyss_core::sprite::sheet::show_named`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a null-terminated UTF-8 string and `out_found` valid
/// for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_set_sprite_slice(
    world: *mut AbyssWorldHandle,
    entity: u64,
    image: u64,
    name: *const c_char,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;

        let found = handle.world.set_sprite_slice(entity, image, name)?;

        // SAFETY: forwarded to the caller's obligation on `out_found`.
        unsafe { write_out(out_found, u32::from(found), "out_found") }
    })
}

/// Has an entity's sprite drawn at another frame — the image at `path`, and the slice of identity
/// `slice` of it, or the whole image for 0 — by a stand-in that is never saved; zero to `out_found`
/// where the entity is gone. See `abyss_core::sprite::preview`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string and `out_found` valid
/// for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_sprite_preview_frame(
    world: *mut AbyssWorldHandle,
    entity: u64,
    path: *const c_char,
    slice: u64,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;

        let found =
            handle.world.preview_sprite_frame(entity, path, (slice != 0).then_some(slice))?;

        // SAFETY: forwarded to the caller's obligation on `out_found`.
        unsafe { write_out(out_found, u32::from(found), "out_found") }
    })
}

/// Stops drawing an entity's sprite at another frame; zero to `out_found` where it was not. See
/// `abyss_core::sprite::preview::end`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_found` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_sprite_preview_end(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let found = handle.world.end_sprite_preview(entity)?;

        // SAFETY: forwarded to the caller's obligation on `out_found`.
        unsafe { write_out(out_found, u32::from(found), "out_found") }
    })
}

/// Gives an entity a name, or takes its name away when `name` is null.
///
/// # Why a name is not a component write
///
/// Every other piece of per-entity data crosses this boundary as bytes at an offset. A name is a
/// `String`: it owns a heap allocation and has a destructor, so copying one into a table row
/// would produce two owners of one buffer — the same problem `Handle<Mesh>` has, with the same
/// answer. The engine owns the value; the boundary carries the text.
///
/// `out_found` receives zero when the entity has died, which is the rule every call naming an
/// entity somebody found already follows.
///
/// # Safety
///
/// `name` must be null or a null-terminated UTF-8 string, and `out_found` valid for writing a
/// `u32`. See also [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_set_name(
    world: *mut AbyssWorldHandle,
    entity: u64,
    name: *const c_char,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let name = if name.is_null() {
            None
        } else {
            // SAFETY: the caller guarantees a live, null-terminated string when not null.
            Some(unsafe { CStr::from_ptr(name) }.to_str().map_err(|_| AbyssError::InvalidUtf8)?)
        };

        let found = handle.world.set_entity_name(entity, name)?;
        // SAFETY: forwarded to the caller's obligation on `out_found`.
        unsafe { write_out(out_found, u32::from(found), "out_found") }
    })
}

/// Puts an entity somewhere else in the hierarchy: under `parent`, or among the entities with no
/// parent for zero, before its sibling `before`, or last for zero. With `keep_world` not zero it
/// keeps where it is in the world, its transform worked out against its new parent's; see
/// `abyss_core::order`.
///
/// Where it was goes to `out_parent` and `out_before`, zero for none, which is what puts it back.
///
/// Returns [`AbyssError::InvalidPlacement`] for a place it cannot go — under itself or anything
/// under it, before itself or an entity that is not a sibling there, or the engine's own — and
/// [`AbyssError::EntityNotFound`] for an entity, a parent or a sibling that is not there. Nothing
/// moves then.
///
/// Structural: every chunk pointer is stale after.
///
/// # Safety
///
/// `out_parent` and `out_before` must be valid for writing a `u64`. See also
/// [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_place(
    world: *mut AbyssWorldHandle,
    entity: u64,
    parent: u64,
    before: u64,
    keep_world: u32,
    out_parent: *mut u64,
    out_before: *mut u64,
) -> i32 {
    guard(|| {
        if out_parent.is_null() {
            return Err(AbyssError::NullArgument("out_parent"));
        }
        if out_before.is_null() {
            return Err(AbyssError::NullArgument("out_before"));
        }

        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let (was_parent, was_before) =
            handle.world.place_entity(entity, parent, before, keep_world != 0)?;

        // SAFETY: both checked non-null above, and the caller guarantees they are writable.
        unsafe {
            write_out(out_parent, was_parent, "out_parent")?;
            write_out(out_before, was_before, "out_before")
        }
    })
}

/// Puts `entities`, each with no parent, after every other entity with no parent, in the order
/// given: what a load does with a scene's, in the order its file lists them. See
/// `abyss_core::order::order_roots`.
///
/// Returns [`AbyssError::InvalidPlacement`] for one with a parent, or the engine's own, and
/// [`AbyssError::EntityNotFound`] for one that is not there; nothing is ordered then.
///
/// # Safety
///
/// `entities` must be valid for reading `count` ids. See also [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entities_order_roots(
    world: *mut AbyssWorldHandle,
    entities: *const u64,
    count: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `entities` holds `count` ids.
        let entities = unsafe { slice_from(entities, count, "entities") }?;
        handle.world.order_roots(entities)
    })
}

/// Sorts `entities` in place into the order a hierarchy lists them: depth first, each entity's
/// children after it in their order, from the entities with no parent in theirs. See
/// `abyss_core::order::depth_first`.
///
/// # Safety
///
/// `entities` must be valid for reading and writing `count` ids. See also [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entities_sort_as_hierarchy(
    world: *mut AbyssWorldHandle,
    entities: *mut u64,
    count: u32,
) -> i32 {
    guard(|| {
        if count == 0 {
            return Ok(());
        }
        if entities.is_null() {
            return Err(AbyssError::NullArgument("entities"));
        }

        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `entities` holds `count` ids it lets this write.
        let entities = unsafe { slice::from_raw_parts_mut(entities, count as usize) };
        handle.world.sort_as_hierarchy(entities)
    })
}

/// Writes what an entity is called into `out`, as null-terminated UTF-8.
///
/// The same shape as [`abyss_component_name`]: `out_written` always reports the bytes needed, so
/// a caller asks once with a null buffer and again with one that fits. `out_found` is zero when
/// nothing named the entity, which an empty name would otherwise be indistinguishable from.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_name(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let found = handle.world.entity_name(entity)?;
        let bytes = found.unwrap_or_default().as_bytes();
        let needed = bytes.len() + 1;

        if !out.is_null() && capacity as usize >= needed {
            // SAFETY: checked against `capacity` immediately above, and the caller guarantees the
            // buffer is valid for that many bytes.
            unsafe {
                core::ptr::copy_nonoverlapping(bytes.as_ptr(), out.cast::<u8>(), bytes.len());
                out.add(bytes.len()).write(0);
            }
        }

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_written, needed as u32, "out_written")?;
            write_out(out_found, u32::from(found.is_some()), "out_found")
        }
    })
}

/// Makes a scene called `name`, read from or to be written to `path` — empty for one never saved —
/// with nothing in it, and writes its entity to `out_scene`. See `abyss_core::scene` for what one
/// is.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` and `path` must be live, null-terminated UTF-8 strings, and
/// `out_scene` valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_scene_create(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    path: *const c_char,
    out_scene: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees both are live, null-terminated strings.
        let (name, path) = unsafe { (text_arg(name, "name")?, text_arg(path, "path")?) };

        let scene = handle.world.create_scene(name, path)?;
        // SAFETY: forwarded to the caller's obligation on `out_scene`.
        unsafe { write_out(out_scene, scene, "out_scene") }
    })
}

/// Writes the scene `entity` is in to `out_scene`: zero for none, and for an entity that is gone.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_scene` must be valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_scene_of(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_scene: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let scene = handle.world.scene_of(entity)?;
        // SAFETY: forwarded to the caller's obligation on `out_scene`.
        unsafe { write_out(out_scene, scene, "out_scene") }
    })
}

/// Fills `out_entities` with everything in a scene, children included, in the order each joined
/// it; `out_total` receives how many there are, so a caller can size its buffer by asking with a
/// null one. Returns [`AbyssError::NotAScene`] for an entity that is not a scene.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_entities` must be null or valid for writing `capacity` `u64`s,
/// and both out counts valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_scene_entities(
    world: *mut AbyssWorldHandle,
    scene: u64,
    out_entities: *mut u64,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let entities = handle.world.scene_entities(scene)?;

        // SAFETY: forwarded to the caller's obligations on the buffer and the out counts.
        unsafe { write_rows(&entities, out_entities, capacity, out_written, out_total) }
    })
}

/// Fills `out_scenes` with every scene there is, in the order they were made; `out_total` receives
/// how many there are, as with [`abyss_scene_entities`].
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_scenes` must be null or valid for writing `capacity` `u64`s,
/// and both out counts valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_scenes(
    world: *mut AbyssWorldHandle,
    out_scenes: *mut u64,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let scenes = handle.world.scenes()?;

        // SAFETY: forwarded to the caller's obligations on the buffer and the out counts.
        unsafe { write_rows(&scenes, out_scenes, capacity, out_written, out_total) }
    })
}

/// Writes the file a scene was read from or last written to into `out`, as null-terminated UTF-8:
/// empty for one never saved. `out_written` always receives the bytes needed, as with
/// [`abyss_entity_name`]. Returns [`AbyssError::NotAScene`] for an entity that is not a scene.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and
/// `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_scene_path(
    world: *mut AbyssWorldHandle,
    scene: u64,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let path = handle.world.scene_path(scene)?;

        // SAFETY: forwarded to the caller's obligations on `out` and `out_written`.
        unsafe { write_text(path, out, capacity, out_written) }
    })
}

/// Says a scene was written to `path`, and calls it `name` from now on. Returns
/// [`AbyssError::NotAScene`] for an entity that is not a scene.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` and `path` must be live, null-terminated UTF-8 strings.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_scene_saved_as(
    world: *mut AbyssWorldHandle,
    scene: u64,
    name: *const c_char,
    path: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees both are live, null-terminated strings.
        let (name, path) = unsafe { (text_arg(name, "name")?, text_arg(path, "path")?) };

        handle.world.scene_saved_as(scene, name, path)
    })
}

/// Unloads a scene: despawns it, and with it everything in it, and writes how many entities were in
/// it to `out_count`. Returns [`AbyssError::NotAScene`] for an entity that is not a scene.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_count` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_scene_unload(
    world: *mut AbyssWorldHandle,
    scene: u64,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let count = handle.world.unload_scene(scene)?;

        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, count as u32, "out_count") }
    })
}

/// Makes a scene at an id reserved for it with `abyss_entities_reserve`, loading if `loading` is
/// not zero; see `abyss_core::scene::create_at`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` and `path` must be live, null-terminated UTF-8 strings.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_scene_create_at(
    world: *mut AbyssWorldHandle,
    scene: u64,
    name: *const c_char,
    path: *const c_char,
    loading: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees both are live, null-terminated strings.
        let (name, path) = unsafe { (text_arg(name, "name")?, text_arg(path, "path")?) };

        handle.world.create_scene_at(scene, name, path, loading != 0)
    })
}

/// Writes one to `out_loading` if a scene is loading, and zero if it is shown. Returns
/// [`AbyssError::NotAScene`] for an entity that is not a scene.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_loading` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_scene_is_loading(
    world: *mut AbyssWorldHandle,
    scene: u64,
    out_loading: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let loading = u32::from(handle.world.scene_is_loading(scene)?);

        // SAFETY: forwarded to the caller's obligation on `out_loading`.
        unsafe { write_out(out_loading, loading, "out_loading") }
    })
}

/// Switches a scene to loading, if `loading` is not zero, or shows it, and writes how many entities
/// are in it to `out_count`; see `abyss_core::scene::set_loading`. Returns
/// [`AbyssError::NotAScene`] for an entity that is not a scene.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_count` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_scene_set_loading(
    world: *mut AbyssWorldHandle,
    scene: u64,
    loading: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let count = handle.world.set_scene_loading(scene, loading != 0)?;

        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, count as u32, "out_count") }
    })
}

/// Shows some entities of a loading scene ahead of the rest, with whatever above them is still
/// loading, and writes how many were shown to `out_count`; see `abyss_core::scene::show`. What is
/// gone or shown already is passed over.
///
/// # Safety
///
/// See [`abyss_world_create`]; `entities` must be valid for reading `count` ids, and `out_count`
/// valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_scene_show(
    world: *mut AbyssWorldHandle,
    entities: *const u64,
    count: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `entities` holds `count` ids.
        let entities = unsafe { slice_from(entities, count, "entities") }?;
        let shown = handle.world.show_scene_entities(entities)?;

        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, shown as u32, "out_count") }
    })
}

/// Puts a scene's list of what is in it — what [`abyss_scene_entities`] gives — in tree order, each
/// entity before everything under it, so that it can be despawned from the end; see
/// `abyss_core::scene::sort_by_tree`. Returns [`AbyssError::NotAScene`] for an entity that is not a
/// scene.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_scene_sort_by_tree(world: *mut AbyssWorldHandle, scene: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.sort_scene_by_tree(scene)
    })
}

/// Writes which entity `entity` is a child of, and zero to `out_found` if it is a root.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_parent` must be valid for writing a `u64` and `out_found` a
/// `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_parent(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_parent: *mut u64,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let found = handle.world.parent_of(entity)?;

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_parent, found.unwrap_or_default(), "out_parent")?;
            write_out(out_found, u32::from(found.is_some()), "out_found")
        }
    })
}
