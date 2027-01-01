//! Assets loaded and released - images, meshes, materials, models, clips and sprites - and how each
//! is imported.

use super::*;

/// Starts loading an image from a file and writes its future id to `out_image`.
///
/// It returns before the file is read: the id is usable at once (a material can reference it, an
/// entity can be spawned with it), and [`abyss_asset_state`] reports whether it has loaded. Bevy
/// draws a fallback texture until the bytes arrive. The same path twice returns the same id and
/// loads once. `settings` are the file's import settings (color, filtering, wrap mode); null means
/// none were set. They belong to the file, not the caller, which is what makes passing them per
/// load safe; see `abyss_core::import`.
///
/// # Safety
///
/// `path` must be a null-terminated UTF-8 string, `settings` null or valid for reading an
/// `ImportSettings`, and `out_image` valid for writing a `u64`. See also [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_asset_load_image(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    settings: *const abyss_core::import::ImportSettings,
    out_image: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        // SAFETY: forwarded to the caller's obligation on `path`.
        let path = unsafe { text_arg(path, "path") }?;

        // SAFETY: forwarded to the caller's obligation on `settings`.
        let settings = unsafe { import_settings(settings) };

        let id = handle.world.load_image_with(path, settings)?;
        // SAFETY: forwarded to the caller's obligation on `out_image`.
        unsafe { write_out(out_image, id, "out_image") }
    })
}

/// Starts loading the cubemap the image at `path` is imported as, a sky's six faces, and writes the
/// id it will be known by to `out_image`: its own, apart from the flat image the same path is. Read
/// only from an import; until one is in hand, or where the file is imported as another Texture
/// Type, nothing is in it. See `abyss_core::asset::AssetRegistry::load_cubemap`.
///
/// # Safety
///
/// `path` must be a null-terminated UTF-8 string and `out_image` valid for writing a `u64`. See
/// also [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_asset_load_cubemap(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    out_image: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        // SAFETY: forwarded to the caller's obligation on `path`.
        let path = unsafe { text_arg(path, "path") }?;

        let id = handle.world.load_cubemap(path)?;
        // SAFETY: forwarded to the caller's obligation on `out_image`.
        unsafe { write_out(out_image, id, "out_image") }
    })
}

/// Starts loading the 3D texture the image at `path` is imported as, a fog volume's density, and
/// writes the id it will be known by to `out_image`: its own, apart from the flat image the same
/// path is. Read only from an import; until one is in hand, or where the file is imported flat,
/// nothing is in it. See `abyss_core::asset::AssetRegistry::load_volume`.
///
/// # Safety
///
/// `path` must be a null-terminated UTF-8 string and `out_image` valid for writing a `u64`. See
/// also [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_asset_load_volume(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    out_image: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        // SAFETY: forwarded to the caller's obligation on `path`.
        let path = unsafe { text_arg(path, "path") }?;

        let id = handle.world.load_volume(path)?;
        // SAFETY: forwarded to the caller's obligation on `out_image`.
        unsafe { write_out(out_image, id, "out_image") }
    })
}

/// Starts loading a mesh from a file and writes the id it will be known by to `out_mesh`.
///
/// The path names a primitive inside a container, `models/pyramid.gltf#Meshes/Pyramid`, as a glTF
/// holds scenes, nodes, meshes and materials and a `Mesh3d` draws one primitive. See
/// `abyss_core::asset::AssetRegistry::load_mesh`. A loaded mesh is an ordinary mesh: the same id
/// range, attach command and `abyss_asset_state` as one built from vertex data.
///
/// `settings` is how the file is read, null for nothing said; a model's are its import's, so they
/// are only read. See `abyss_core::import`.
///
/// # Safety
///
/// `path` must be a null-terminated UTF-8 string, `settings` null or valid for reading an
/// `ImportSettings`, and `out_mesh` valid for writing a `u64`. See also [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_asset_load_mesh(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    settings: *const abyss_core::import::ImportSettings,
    out_mesh: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        // SAFETY: forwarded to the caller's obligation on `path`.
        let path = unsafe { text_arg(path, "path") }?;

        // SAFETY: forwarded to the caller's obligation on `settings`.
        let settings = unsafe { import_settings(settings) };

        let id = handle.world.load_mesh_with(path, settings)?;
        // SAFETY: forwarded to the caller's obligation on `out_mesh`.
        unsafe { write_out(out_mesh, id, "out_mesh") }
    })
}

/// Starts loading a material from a file and writes its future id to `out_material`.
///
/// The path names a material inside a container (`models/pyramid.gltf#Materials/Stone`), as a mesh's
/// path names a primitive. The id is usable at once; the surface is Bevy's default white until the
/// file arrives, and `abyss_asset_state` reports which. See
/// `abyss_core::asset::AssetRegistry::load_material`.
///
/// `settings` are the file's import settings; null means none were set. No setting affects a
/// material; they are passed so a material and a mesh from the same file are requested the same
/// way, which keeps the two agreeing about which load happened first.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string, `settings` null or
/// valid for reading an `ImportSettings`, and `out_material` valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_asset_load_material(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    settings: *const abyss_core::import::ImportSettings,
    out_material: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        // SAFETY: forwarded to the caller's obligation on `path`.
        let path = unsafe { text_arg(path, "path") }?;

        // SAFETY: forwarded to the caller's obligation on `settings`.
        let settings = unsafe { import_settings(settings) };

        let id = handle.world.load_material_with(path, settings)?;
        // SAFETY: forwarded to the caller's obligation on `out_material`.
        unsafe { write_out(out_material, id, "out_material") }
    })
}

/// Reports how far along an asset's load is, as an [`abyss_core::asset::AssetState`].
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_state` must be valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_asset_state(
    world: *mut AbyssWorldHandle,
    asset: u64,
    out_state: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let state = handle.world.asset_state(asset)? as u32;
        // SAFETY: forwarded to the caller's obligation on `out_state`.
        unsafe { write_out(out_state, state, "out_state") }
    })
}

/// Writes the path an asset was loaded from into `out`, as null-terminated UTF-8.
///
/// Empty for an asset that was created rather than loaded - a material, or a mesh built from
/// vertex data a caller supplied. That is a fact rather than a failure, and it is the difference
/// a scene file needs: a path anything can resolve, or a name only the program that supplied the
/// geometry can.
///
/// Follows the same shape as [`abyss_component_name`]: `out_written` always reports the bytes
/// needed, so a caller asks once with a null buffer and again with one that fits.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_asset_path(
    world: *mut AbyssWorldHandle,
    asset: u64,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let path = handle.world.asset_path(asset)?;
        // SAFETY: forwarded to the caller's obligations on `out` and `out_written`.
        unsafe { write_text(path, out, capacity, out_written) }
    })
}

/// A mesh's colors as they crossed: four floats each, four bytes each, or none; never both.
///
/// # Safety
///
/// `colors` null or valid for `color_count` four-float values, and `colors32` null or valid for
/// `color32_count` `u32`s, for as long as what is returned is used.
unsafe fn mesh_colors<'a>(
    colors: *const f32,
    color_count: u32,
    colors32: *const u32,
    color32_count: u32,
) -> AbyssResult<Option<abyss_core::asset::MeshColors<'a>>> {
    match (colors.is_null(), colors32.is_null()) {
        (false, false) => Err(AbyssError::InvalidMesh(
            "a mesh's colors are given once: as floats or as packed bytes, not both".into(),
        )),
        // SAFETY: forwarded to the caller's obligations.
        (false, true) => Ok(Some(abyss_core::asset::MeshColors::Floats(unsafe {
            slice::from_raw_parts(colors.cast::<[f32; 4]>(), color_count as usize)
        }))),
        // SAFETY: forwarded to the caller's obligations.
        (true, false) => Ok(Some(abyss_core::asset::MeshColors::Packed(unsafe {
            slice::from_raw_parts(colors32, color32_count as usize)
        }))),
        (true, true) => Ok(None),
    }
}

/// Creates a mesh from vertex data and writes its id to `out_mesh`.
///
/// It returns an id, not a handle: a `Handle<Mesh>` is a reference-counted pointer, not `Copy`,
/// with a destructor, and dropping the last one unloads the asset, none of which survives crossing
/// a C ABI as bytes. So the engine keeps the handle and the caller a number; see
/// `abyss_core::asset`. The vertex data is plain data and crosses as spans, one call per mesh.
/// `normals`, `uvs` and the colors may be null; `positions` and `indices` may not. Colors come as
/// four floats each (`colors`) or four bytes each (`colors32`), linear, not both.
///
/// Every attribute carries its own count. With one `vertex_count` for everything, a caller passing
/// one normal for three vertices would make the engine read nine floats from a three-float array,
/// an out-of-bounds read of the caller's memory instead of an error, since the engine cannot check
/// a length it was never told. So each attribute's count crosses with it, no slice is longer than
/// what the caller supplied, and a mismatch is an ordinary rejection with a message.
///
/// # Safety
///
/// See [`abyss_world_create`]. `positions` must be valid for reading `position_count` three-float
/// values, `normals` null or valid for `normal_count` three-float values, `uvs` null or valid for
/// `uv_count` two-float values, `colors` null or valid for `color_count` four-float values,
/// `colors32` null or valid for `color32_count` `u32`s, and `indices` valid for reading
/// `index_count` `u32`s.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_mesh_create(
    world: *mut AbyssWorldHandle,
    positions: *const f32,
    position_count: u32,
    normals: *const f32,
    normal_count: u32,
    uvs: *const f32,
    uv_count: u32,
    colors: *const f32,
    color_count: u32,
    colors32: *const u32,
    color32_count: u32,
    indices: *const u32,
    index_count: u32,
    out_mesh: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        if positions.is_null() {
            return Err(AbyssError::NullArgument("positions"));
        }
        if indices.is_null() && index_count > 0 {
            return Err(AbyssError::NullArgument("indices"));
        }

        // SAFETY: forwarded to the caller's obligations on each pointer, using the count that
        // belongs to that pointer. The empty cases take the borrowed-empty path because
        // `from_raw_parts` rejects a null pointer even for a zero-length slice.
        let positions =
            unsafe { slice::from_raw_parts(positions.cast::<[f32; 3]>(), position_count as usize) };
        let normals = (!normals.is_null())
            // SAFETY: as above.
            .then(|| unsafe {
                slice::from_raw_parts(normals.cast::<[f32; 3]>(), normal_count as usize)
            });
        let uvs = (!uvs.is_null())
            // SAFETY: as above.
            .then(|| unsafe { slice::from_raw_parts(uvs.cast::<[f32; 2]>(), uv_count as usize) });
        let indices: &[u32] = if index_count == 0 {
            &[]
        } else {
            // SAFETY: as above.
            unsafe { slice::from_raw_parts(indices, index_count as usize) }
        };

        // SAFETY: forwarded to the caller's obligations on the colors.
        let colors = unsafe { mesh_colors(colors, color_count, colors32, color32_count) }?;
        let id = handle.world.create_mesh(&abyss_core::asset::MeshData {
            positions,
            normals,
            uvs,
            colors,
            indices,
        })?;

        // SAFETY: forwarded to the caller's obligation on `out_mesh`.
        unsafe { write_out(out_mesh, id, "out_mesh") }
    })
}

/// Replaces mesh `mesh`, made by code, with other vertex data, whole, under the same id: every
/// entity drawing it draws the new data from the next frame. The data crosses as
/// [`abyss_mesh_create`]'s does, each attribute with its own count. See
/// `abyss_core::asset::AssetRegistry::update_mesh` for what is refused.
///
/// # Safety
///
/// As [`abyss_mesh_create`]'s, for the same pointers and counts.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_mesh_update(
    world: *mut AbyssWorldHandle,
    mesh: u64,
    positions: *const f32,
    position_count: u32,
    normals: *const f32,
    normal_count: u32,
    uvs: *const f32,
    uv_count: u32,
    colors: *const f32,
    color_count: u32,
    colors32: *const u32,
    color32_count: u32,
    indices: *const u32,
    index_count: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        if positions.is_null() {
            return Err(AbyssError::NullArgument("positions"));
        }
        if indices.is_null() && index_count > 0 {
            return Err(AbyssError::NullArgument("indices"));
        }

        // SAFETY: forwarded to the caller's obligations on each pointer, with its own count, as in
        // `abyss_mesh_create`.
        let positions =
            unsafe { slice::from_raw_parts(positions.cast::<[f32; 3]>(), position_count as usize) };
        let normals = (!normals.is_null())
            // SAFETY: as above.
            .then(|| unsafe {
                slice::from_raw_parts(normals.cast::<[f32; 3]>(), normal_count as usize)
            });
        let uvs = (!uvs.is_null())
            // SAFETY: as above.
            .then(|| unsafe { slice::from_raw_parts(uvs.cast::<[f32; 2]>(), uv_count as usize) });
        let indices: &[u32] = if index_count == 0 {
            &[]
        } else {
            // SAFETY: as above.
            unsafe { slice::from_raw_parts(indices, index_count as usize) }
        };

        handle.world.update_mesh(
            mesh,
            &abyss_core::asset::MeshData {
                positions,
                normals,
                uvs,
                // SAFETY: forwarded to the caller's obligations on the colors.
                colors: unsafe { mesh_colors(colors, color_count, colors32, color32_count) }?,
                indices,
            },
        )
    })
}

/// Writes how many times mesh `mesh`'s data has been replaced since it was made to `out_revision`:
/// 0 for one never replaced, and for an id that names no mesh.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_revision` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_mesh_revision(
    world: *mut AbyssWorldHandle,
    mesh: u64,
    out_revision: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let revision = handle.world.mesh_revision(mesh);

        // SAFETY: forwarded to the caller's obligation on `out_revision`.
        unsafe { write_out(out_revision, revision, "out_revision") }
    })
}

/// Creates a material and writes the id it is known by to `out_material`.
///
/// `spec` points at an [`abyss_core::asset::MaterialSpec`], or is null for the engine's default -
/// which is Bevy's own default material rather than a zeroed one, because a zeroed material is
/// black and fully transparent.
///
/// # Safety
///
/// See [`abyss_world_create`]; `spec` must be null or valid for reading a `MaterialSpec`, each of
/// its switches 0 or 1, as a C# `bool` is.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_create(
    world: *mut AbyssWorldHandle,
    spec: *const abyss_core::asset::MaterialSpec,
    out_material: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let spec = if spec.is_null() {
            abyss_core::asset::MaterialSpec::default()
        } else {
            // SAFETY: forwarded to the caller's obligation on `spec`.
            unsafe { *spec }
        };

        let id = handle.world.create_material(&spec)?;

        // SAFETY: forwarded to the caller's obligation on `out_material`.
        unsafe { write_out(out_material, id, "out_material") }
    })
}

/// Writes what mesh and material an entity is drawn with, as the ids the caller holds.
///
/// `out_found` receives zero when the entity has no mesh, or has one the engine did not create -
/// which is a fact rather than an error, and the case an inspector will meet constantly once
/// plugins are spawning their own entities.
///
/// # Safety
///
/// See [`abyss_world_create`]; the three out pointers must be valid for writing a `u64` each.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_mesh(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_mesh: *mut u64,
    out_material: *mut u64,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let found = handle.world.mesh_of_bits(entity);
        let (mesh, material) = found.unwrap_or((0, 0));

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_mesh, mesh, "out_mesh")?;
            write_out(out_material, material, "out_material")?;
            write_out(out_found, u32::from(found.is_some()), "out_found")
        }
    })
}

/// Writes what a material was created from to `out_spec`.
///
/// The counterpart of [`abyss_material_create`], and what lets anything write a material down
/// again: every field of a `MaterialSpec` is a number, a switch or an asset id, so the whole of it
/// crosses as one plain-data struct.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_spec` must be valid for writing a `MaterialSpec`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_spec(
    world: *mut AbyssWorldHandle,
    material: u64,
    out_spec: *mut abyss_core::asset::MaterialSpec,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let spec = handle.world.material_spec(material)?;

        if out_spec.is_null() {
            return Err(AbyssError::NullArgument("out_spec"));
        }

        // SAFETY: forwarded to the caller's obligation on `out_spec`.
        unsafe { out_spec.write(spec) };
        Ok(())
    })
}

/// Changes a material that already exists, for everything drawn with it at once.
///
/// The counterpart of [`abyss_material_spec`]: `spec` replaces the material's description in full,
/// one call for the whole plain-data struct.
///
/// **A material read out of a file stops being that file's**, which is the point: see
/// `abyss_core::asset::AssetRegistry::update_material`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `spec` must be valid for reading a `MaterialSpec`, each of its
/// switches 0 or 1, as a C# `bool` is.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_update(
    world: *mut AbyssWorldHandle,
    material: u64,
    spec: *const abyss_core::asset::MaterialSpec,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        if spec.is_null() {
            return Err(AbyssError::NullArgument("spec"));
        }

        // SAFETY: forwarded to the caller's obligation on `spec`.
        let spec = unsafe { *spec };

        handle.world.update_material(material, &spec)
    })
}

/// Makes a material that starts as `material` is, and writes its id to `out_material`.
///
/// How one of many entities drawn with a surface gets one of its own: copy it, put the copy on
/// that entity, change the copy. See `abyss_core::asset::AssetRegistry::copy_material`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_material` must be valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_copy(
    world: *mut AbyssWorldHandle,
    material: u64,
    out_material: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let copy = handle.world.copy_material(material)?;
        // SAFETY: forwarded to the caller's obligation on `out_material`.
        unsafe { write_out(out_material, copy, "out_material") }
    })
}

/// Writes to `out_material` the material standing for the material file at `path`, which is not
/// there: drawn magenta, and known by the file's path until the file is back. See
/// `abyss_core::asset::AssetRegistry::missing_material`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a live, null-terminated UTF-8 string, and
/// `out_material` valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_missing(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    out_material: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligation on `path`.
        let path = unsafe { text_arg(path, "path") }?;
        let material = handle.world.missing_material(path)?;
        // SAFETY: forwarded to the caller's obligation on `out_material`.
        unsafe { write_out(out_material, material, "out_material") }
    })
}

/// Has what was read from the material file at `path`, or every one in a folder there, drawn as
/// missing, the file deleted, and writes how many to `out_marked`. See
/// `abyss_core::asset::AssetRegistry::mark_missing`.
///
/// # Safety
///
/// See [`abyss_material_missing`]; `out_marked` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_materials_mark_missing(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    out_marked: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligation on `path`.
        let path = unsafe { text_arg(path, "path") }?;
        let marked = handle.world.mark_materials_missing(path);
        // SAFETY: forwarded to the caller's obligation on `out_marked`.
        unsafe { write_out(out_marked, marked, "out_marked") }
    })
}

/// Has what was loaded from `from`, a file or a folder under the asset root renamed or moved to
/// `to`, known by where it is now - a game's shaders, under their own folder, where `shaders` is
/// not 0 - and writes how many moved to `out_moved`. See
/// `abyss_core::asset::AssetRegistry::move_paths`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `from` and `to` must be live, null-terminated UTF-8 strings, and
/// `out_moved` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_asset_paths_move(
    world: *mut AbyssWorldHandle,
    from: *const c_char,
    to: *const c_char,
    shaders: u32,
    out_moved: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligations on `from` and `to`.
        let from = unsafe { text_arg(from, "from") }?;
        // SAFETY: as above.
        let to = unsafe { text_arg(to, "to") }?;
        let moved = handle.world.move_asset_paths(from, to, shaders != 0);
        // SAFETY: forwarded to the caller's obligation on `out_moved`.
        unsafe { write_out(out_moved, moved, "out_moved") }
    })
}

/// Writes the mesh an entity carries to `out_mesh`, material or no material - 0 for one the engine
/// did not make, or none - and whether it carries a `Mesh3d` to `out_found`. See
/// `abyss_core::asset::mesh_carried`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_mesh` must be valid for writing a `u64`, and `out_found` for a
/// `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_mesh_carried(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_mesh: *mut u64,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let found = handle.world.mesh_carried_bits(entity);

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_mesh, found.unwrap_or(abyss_core::asset::NO_ASSET), "out_mesh")?;
            write_out(out_found, u32::from(found.is_some()), "out_found")
        }
    })
}

/// Copies a mesh's corners, three floats each, to `out_positions` and its triangles' corners, as
/// indices into them three a triangle, to `out_indices` - as many of each as there is room for -
/// and writes how many were written and how many there are of each, and whether its data could be
/// read, loaded and a list of triangles, to `out_found`. See `abyss_core::asset::geometry`.
///
/// Pass null with a capacity of 0 to ask how many there are.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_positions` must be null or valid for writing
/// `position_capacity` rows of three `f32`s, `out_indices` null or valid for writing
/// `index_capacity` `u32`s, and the out counts valid for writing a `u32`.
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments)]
pub unsafe extern "C" fn abyss_mesh_geometry(
    world: *mut AbyssWorldHandle,
    mesh: u64,
    out_positions: *mut [f32; 3],
    position_capacity: u32,
    out_positions_written: *mut u32,
    out_positions_total: *mut u32,
    out_indices: *mut u32,
    index_capacity: u32,
    out_indices_written: *mut u32,
    out_indices_total: *mut u32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let geometry = handle.world.mesh_geometry(mesh)?;
        let (positions, indices) = geometry.as_ref().map_or((&[][..], &[][..]), |geometry| {
            (&geometry.positions[..], &geometry.indices[..])
        });

        // SAFETY: forwarded to the caller's obligations on the buffers and the out counts.
        unsafe {
            write_rows(
                positions,
                out_positions,
                position_capacity,
                out_positions_written,
                out_positions_total,
            )?;
            write_rows(
                indices,
                out_indices,
                index_capacity,
                out_indices_written,
                out_indices_total,
            )?;
            write_out(out_found, u32::from(geometry.is_some()), "out_found")
        }
    })
}

/// Writes the material an entity is drawn with to `out_material`, mesh or no mesh, and whether
/// it has one the engine made to `out_found`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_material` must be valid for writing a `u64`, and `out_found`
/// for a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_material(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_material: *mut u64,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let found = handle.world.material_of_bits(entity);

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_material, found.unwrap_or(abyss_core::asset::NO_ASSET), "out_material")?;
            write_out(out_found, u32::from(found.is_some()), "out_found")
        }
    })
}

/// Makes an image from `width` by `height` 8-bit RGBA pixels, row by row from the top left, and
/// writes its id to `out_image`. `color` is 0 for colors somebody sees (sRGB) and 1 for numbers
/// that are not colors (linear); see `abyss_core::asset::ImageColor`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `pixels` must be valid for reading `length` bytes, and `out_image`
/// for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_image_create(
    world: *mut AbyssWorldHandle,
    width: u32,
    height: u32,
    pixels: *const u8,
    length: u64,
    color: u32,
    out_image: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let color = abyss_core::asset::ImageColor::from_u32(color)?;
        // SAFETY: forwarded to the caller's obligation on `pixels`.
        let pixels = unsafe { pixel_bytes(pixels, length) }?;

        let image = handle.world.create_image(width, height, pixels, color)?;
        // SAFETY: forwarded to the caller's obligation on `out_image`.
        unsafe { write_out(out_image, image, "out_image") }
    })
}

/// Gives an image new pixels, in place, for every material using it; see
/// [`abyss_image_create`] for the pixels and `abyss_core::asset::AssetRegistry::update_image` for
/// what stays as it was.
///
/// # Safety
///
/// See [`abyss_world_create`]; `pixels` must be valid for reading `length` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_image_update(
    world: *mut AbyssWorldHandle,
    image: u64,
    width: u32,
    height: u32,
    pixels: *const u8,
    length: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligation on `pixels`.
        let pixels = unsafe { pixel_bytes(pixels, length) }?;

        handle.world.update_image(image, width, height, pixels)
    })
}

/// Makes a render texture with no file, `width` by `height` pixels, HDR where `hdr` is not zero and
/// with mipmaps where `mipmaps` is not, for a camera to draw into and a material to show, and writes
/// its image id to `out_image`. See `abyss_core::render_texture`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_image` must be valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_render_texture_create(
    world: *mut AbyssWorldHandle,
    width: u32,
    height: u32,
    hdr: u32,
    mipmaps: u32,
    out_image: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let image = handle.world.create_render_texture(width, height, hdr != 0, mipmaps != 0)?;
        // SAFETY: forwarded to the caller's obligation on `out_image`.
        unsafe { write_out(out_image, image, "out_image") }
    })
}

/// Has the camera `camera` draw into the render texture `image` in place of the screen, at every
/// frame where `every_frame` is not zero and only when asked where it is, or into the screen again
/// where `image` is zero, over its Target Texture. See
/// `abyss_core::world::AbyssWorld::set_camera_texture`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_set_texture(
    world: *mut AbyssWorldHandle,
    camera: u64,
    image: u64,
    every_frame: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_camera_texture(camera, (image != 0).then_some(image), every_frame != 0)
    })
}

/// Has the camera `camera`, drawing into its render texture only when asked, draw it again from the
/// next frame. See `abyss_core::render_texture::redraw`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_redraw(world: *mut AbyssWorldHandle, camera: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.redraw_camera(camera)
    })
}

/// Reads the render texture at `path` again, its picture made again in place for everything
/// showing it, as the editor saves its file. See
/// `abyss_core::asset::AssetRegistry::reload_render_texture`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_render_texture_reload(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        handle.world.reload_render_texture(path)
    })
}

/// Tells an image made from pixels how to be drawn: `filter`, `wrap` and `aniso` numbered as an
/// imported texture's are, and `mip_levels` its levels, its own counted - 1 for no mipmaps, 0 for
/// every level down to one texel - made of its pixels, and made again of every pixels it is given
/// after; see `abyss_core::asset::AssetRegistry::set_image_sampling`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_image_set_sampling(
    world: *mut AbyssWorldHandle,
    image: u64,
    filter: u32,
    wrap: u32,
    aniso: u32,
    mip_levels: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let sampling = abyss_core::asset::ImageSampling { filter, wrap, aniso, mip_levels };
        handle.world.set_image_sampling(image, sampling)
    })
}

/// An image's pixels, four bytes a texel row by row from the top left, of its first level, decoded
/// from blocks where it was imported compressed: its width and height to `out_width` and
/// `out_height`, its bytes to `out` where they fit in `capacity`, and how many there are to
/// `out_written` either way, so a first call with no buffer asks how big one has to be; see
/// `abyss_core::asset::AssetRegistry::image_pixels`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` null or valid for writing `capacity` bytes, and the other out
/// pointers valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_image_pixels(
    world: *mut AbyssWorldHandle,
    image: u64,
    out: *mut u8,
    capacity: u32,
    out_written: *mut u32,
    out_width: *mut u32,
    out_height: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let (width, height, pixels) = handle.world.image_pixels(image)?;

        // SAFETY: forwarded to the caller's obligations on the out pointers and the buffer.
        unsafe {
            write_out(out_width, width, "out_width")?;
            write_out(out_height, height, "out_height")?;
            write_bytes(&pixels, out, capacity, out_written)
        }
    })
}

/// The bytes a pixel pointer and length name, empty for a length of zero.
///
/// # Safety
///
/// `pixels` must be valid for reading `length` bytes when `length` is not zero.
unsafe fn pixel_bytes<'a>(pixels: *const u8, length: u64) -> AbyssResult<&'a [u8]> {
    if length == 0 {
        return Ok(&[]);
    }

    if pixels.is_null() {
        return Err(AbyssError::NullArgument("pixels"));
    }

    let length = usize::try_from(length).map_err(|_| {
        AbyssError::InvalidImage(format!("{length} bytes is more than this machine addresses"))
    })?;

    // SAFETY: forwarded to this function's own obligation.
    Ok(unsafe { core::slice::from_raw_parts(pixels, length) })
}

/// Lets go of an asset: it stays while anything else holds it - an entity drawn with it, a
/// material using it - and its id with it, and goes at the first frame's edge after nothing does.
///
/// Returns [`AbyssError::AssetReleased`] for an id already let go of. See
/// `abyss_core::asset::held`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_asset_release(world: *mut AbyssWorldHandle, asset: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.release_asset(asset)
    })
}

/// The size of the picture file at `path`, read from what it says before its pixels: what a
/// package's importer of files asks before [`abyss_picture_pixels`]. Takes no world, so it may be
/// called from any thread. See `abyss_core::asset::pictures::size`.
///
/// # Safety
///
/// `path` must be a null-terminated UTF-8 string, and the outs valid for writing a `u32` each.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_picture_size(
    path: *const c_char,
    out_width: *mut u32,
    out_height: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let path = unsafe { text_arg(path, "path") }?;
        let (width, height) = abyss_core::asset::pictures::size(std::path::Path::new(path))?;
        // SAFETY: forwarded to the caller's obligations on the outs.
        unsafe { write_out(out_width, width, "out_width") }?;
        // SAFETY: as above.
        unsafe { write_out(out_height, height, "out_height") }
    })
}

/// The picture file at `path` as its pixels, four bytes each, written to `out`, which must hold
/// exactly as many as [`abyss_picture_size`] says it has. See `abyss_core::asset::pictures::pixels`.
///
/// # Safety
///
/// `path` must be a null-terminated UTF-8 string, and `out` valid for writing `capacity` bytes.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_picture_pixels(
    path: *const c_char,
    out: *mut u8,
    capacity: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let path = unsafe { text_arg(path, "path") }?;
        let (width, height, pixels) =
            abyss_core::asset::pictures::pixels(std::path::Path::new(path))?;
        if out.is_null() || capacity != pixels.len() as u64 {
            return Err(AbyssError::InvalidImage(format!(
                "{path} is {width} x {height} pixels, {} bytes, and the buffer holds {capacity}",
                pixels.len()
            )));
        }
        // SAFETY: checked against `capacity` immediately above, and the caller guarantees the
        // buffer is valid for that many bytes.
        unsafe { core::ptr::copy_nonoverlapping(pixels.as_ptr(), out, pixels.len()) };
        Ok(())
    })
}

/// Writes `pixels`, `width` by `height` as [`abyss_picture_pixels`] gives them, to the file `path`
/// as a PNG: what an image a package's importer of files makes is kept as before the editor imports
/// it. See `abyss_core::asset::pictures::write_png`.
///
/// # Safety
///
/// `path` must be a null-terminated UTF-8 string, and `pixels` valid for reading `length` bytes.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_picture_write_png(
    path: *const c_char,
    pixels: *const u8,
    length: u64,
    width: u32,
    height: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let path = unsafe { text_arg(path, "path") }?;
        // SAFETY: as above.
        let pixels = unsafe { bytes_arg(pixels, length, "pixels") }?;
        abyss_core::asset::pictures::write_png(std::path::Path::new(path), width, height, pixels)
    })
}

/// Writes the mesh a package's importer of files made, its vertex data crossing as
/// [`abyss_mesh_create`]'s does, to the file `artifact` as a mesh file holding it alone under
/// `label`, its normals worked out where it gives none. Takes no world. See
/// `abyss_core::model::write_made`.
///
/// # Safety
///
/// `label` and `artifact` must be null-terminated UTF-8 strings; the vertex data as
/// [`abyss_mesh_create`]'s.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_mesh_file_write(
    label: *const c_char,
    positions: *const f32,
    position_count: u32,
    normals: *const f32,
    normal_count: u32,
    uvs: *const f32,
    uv_count: u32,
    colors: *const f32,
    color_count: u32,
    indices: *const u32,
    index_count: u32,
    artifact: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let label = unsafe { text_arg(label, "label") }?;
        // SAFETY: as above.
        let artifact = unsafe { text_arg(artifact, "artifact") }?;
        if positions.is_null() {
            return Err(AbyssError::NullArgument("positions"));
        }
        if indices.is_null() && index_count > 0 {
            return Err(AbyssError::NullArgument("indices"));
        }

        // SAFETY: forwarded to the caller's obligations on each pointer, with the count that
        // belongs to it; an empty one is the borrowed-empty slice, as `from_raw_parts` refuses null.
        let positions =
            unsafe { slice::from_raw_parts(positions.cast::<[f32; 3]>(), position_count as usize) };
        let normals = (!normals.is_null())
            // SAFETY: as above.
            .then(|| unsafe {
                slice::from_raw_parts(normals.cast::<[f32; 3]>(), normal_count as usize)
            });
        let uvs = (!uvs.is_null())
            // SAFETY: as above.
            .then(|| unsafe { slice::from_raw_parts(uvs.cast::<[f32; 2]>(), uv_count as usize) });
        let indices: &[u32] = if index_count == 0 {
            &[]
        } else {
            // SAFETY: as above.
            unsafe { slice::from_raw_parts(indices, index_count as usize) }
        };
        // SAFETY: forwarded to the caller's obligations on the colors.
        let colors = unsafe { mesh_colors(colors, color_count, std::ptr::null(), 0) }?;

        abyss_core::model::write_made(
            label,
            &abyss_core::asset::MeshData { positions, normals, uvs, colors, indices },
            std::path::Path::new(artifact),
        )
    })
}

/// Writes the rectangles round each island of the image file `source` that is not clear - none
/// narrower and shorter than `least` pixels - to `rects`, four `u32`s each, x, y, width and height
/// from its top left corner, as many as `capacity` rectangles; how many there are to `out_count`,
/// which may be more, and the image's size to `out_width` and `out_height`. Takes no world. See
/// `abyss_core::sprite::sheet::islands`.
///
/// # Safety
///
/// `source` must be a null-terminated UTF-8 string, `rects` null or valid for writing `capacity`
/// times four `u32`s, and the outs valid for writing a `u32` each.
#[allow(
    clippy::too_many_arguments,
    reason = "a file, the least kept, where the rectangles go, and the image's size"
)]
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_sprite_islands(
    source: *const c_char,
    least: u32,
    rects: *mut u32,
    capacity: u32,
    out_count: *mut u32,
    out_width: *mut u32,
    out_height: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let source = unsafe { text_arg(source, "source") }?;
        let (found, size) =
            abyss_core::sprite::sheet::islands(std::path::Path::new(source), least)?;

        if !rects.is_null() {
            for (at, rect) in found.iter().take(capacity as usize).enumerate() {
                let quad = [rect.min.x, rect.min.y, rect.width(), rect.height()];
                // SAFETY: `at` is below `capacity`, and the caller guarantees `rects` holds that
                // many quads.
                unsafe { core::ptr::copy_nonoverlapping(quad.as_ptr(), rects.add(at * 4), 4) };
            }
        }

        let count = u32::try_from(found.len()).unwrap_or(u32::MAX);
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_count, count, "out_count")?;
            write_out(out_width, size.x, "out_width")?;
            write_out(out_height, size.y, "out_height")
        }
    })
}

/// Writes the outlines of the visible part of a picture's slice, as a Traced tile of the slice is
/// collided (`abyss_core::tilemap::trace_picture`). Takes no world.
///
/// Inputs: the picture's `pixels`, four bytes each, rows from the top; `sizes`, four `u32`s (the
/// picture's width and height and its source's); the slice's `rect`, four `u32`s (x, y, width and
/// height in source pixels from the top left); and `smoothing`, in pixels. Each outline's corners
/// go to `points`, two `f32`s each in slice pixels from its top-left corner down, one outline
/// after another, up to `point_capacity`; each outline's corner count goes to `counts`, up to
/// `count_capacity`; and the total corners and outlines go to `out_points` and `out_loops`, which
/// may exceed the capacities.
///
/// # Safety
///
/// `pixels` must be valid for reading four bytes for each of the picture's pixels, `sizes` and
/// `rect` for reading four `u32`s each, `points` null or valid for writing `point_capacity`
/// pairs of `f32`s, `counts` null or valid for writing `count_capacity` `u32`s, and the outs
/// valid for writing a `u32` each.
#[allow(
    clippy::too_many_arguments,
    reason = "the picture, its sizes, the slice, the smoothing, and where the loops and their counts go"
)]
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_sprite_trace(
    pixels: *const u8,
    sizes: *const [u32; 4],
    rect: *const [u32; 4],
    smoothing: f32,
    points: *mut [f32; 2],
    point_capacity: u32,
    counts: *mut u32,
    count_capacity: u32,
    out_points: *mut u32,
    out_loops: *mut u32,
) -> i32 {
    guard(|| {
        if sizes.is_null() {
            return Err(AbyssError::NullArgument("sizes"));
        }
        if rect.is_null() {
            return Err(AbyssError::NullArgument("rect"));
        }
        // SAFETY: checked non-null, and the caller guarantees four `u32`s each.
        let (sizes, rect) = unsafe { (*sizes, *rect) };
        let length = u64::from(sizes[0]) * u64::from(sizes[1]) * 4;
        // SAFETY: forwarded to the caller's obligation on `pixels`.
        let pixels = unsafe { pixel_bytes(pixels, length) }?;
        let loops = abyss_core::tilemap::trace_picture(pixels, sizes, rect, smoothing)?;

        let corners: Vec<[f32; 2]> =
            loops.iter().flatten().map(|corner| corner.to_array()).collect();
        let lengths: Vec<u32> = loops.iter().map(|corners| corners.len() as u32).collect();
        let (mut written_points, mut written_loops) = (0, 0);
        // SAFETY: forwarded to the caller's obligations on the lists and the outs.
        unsafe {
            write_rows(&corners, points, point_capacity, &mut written_points, out_points)?;
            write_rows(&lengths, counts, count_capacity, &mut written_loops, out_loops)
        }
    })
}

/// Says how the project's image at `path` is read, as its import settings `settings` say: every
/// load of it from its source from now on reads it so, whoever asks. See
/// `abyss_core::asset::AssetRegistry::use_image_settings`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string, and `settings` null -
/// nothing said - or valid for reading an `ImportSettings`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_image_use_settings(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    settings: *const abyss_core::import::ImportSettings,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        // SAFETY: forwarded to the caller's obligation on `settings`.
        let settings = unsafe { import_settings(settings) };

        handle.world.use_image_settings(path, settings)
    })
}

/// Says that the image at `path` has been imported into the KTX2 file `artifact` with
/// `settings`, so every load of the path reads the import, and an image already loaded from it
/// is the import from now on. See `abyss_core::asset::AssetRegistry::use_imported`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` and `artifact` must be null-terminated UTF-8 strings, and
/// `settings` null - nothing said - or valid for reading an `ImportSettings`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_image_use_imported(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    artifact: *const c_char,
    settings: *const abyss_core::import::ImportSettings,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        // SAFETY: as above.
        let artifact = unsafe { text_arg(artifact, "artifact") }?;
        // SAFETY: forwarded to the caller's obligation on `settings`.
        let settings = unsafe { import_settings(settings) };

        handle.world.use_imported(path, std::path::Path::new(artifact), settings)
    })
}

/// Writes the model importer's version to `out_version`: a cache holding a model imported by any
/// other imports it again. See `abyss_core::model::IMPORTER_VERSION`.
///
/// # Safety
///
/// `out_version` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_model_importer_version(out_version: *mut u32) -> i32 {
    // SAFETY: forwarded to the caller's obligation on `out_version`.
    guard(|| unsafe { write_out(out_version, abyss_core::model::IMPORTER_VERSION, "out_version") })
}

/// Starts loading a model's clip - `models/fox.gltf#Walk` - and writes the id it is known by to
/// `out_clip`: an asset id like any other, released with `abyss_asset_release` and asked after with
/// `abyss_asset_state`. See `abyss_core::asset::AssetRegistry::load_clip`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string and `out_clip` valid
/// for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_clip_load(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    out_clip: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        let id = handle.world.load_clip(path)?;
        // SAFETY: forwarded to the caller's obligation on `out_clip`.
        unsafe { write_out(out_clip, id, "out_clip") }
    })
}

/// Sorts sprites by the project's sorting layers `json` says - the text of
/// `settings/sorting.json` - from the next frame drawn. See `abyss_core::sprite::SortingLayers`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `json` must be a null-terminated UTF-8 string.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_sprite_use_sorting_layers(
    world: *mut AbyssWorldHandle,
    json: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let json = unsafe { text_arg(json, "json") }?;
        handle.world.use_sorting_layers(json)
    })
}

/// Gives the world the slices of the image at `path` - `json` as its sidecar keeps them - or
/// takes them away with `json` null: every sprite drawing one moved to where its slice now is, or
/// drawing the whole image where it is gone. See `abyss_core::sprite::sheet::use_sheet`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string, and `json` null or
/// one.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_sprite_use_sheet(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    json: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        let json = if json.is_null() {
            None
        } else {
            // SAFETY: as above.
            Some(unsafe { text_arg(json, "json") }?)
        };
        handle.world.use_sprite_sheet(path, json)
    })
}

/// Writes the identity of the sorting layer called `name` in the project's list to `out_layer`, and
/// one to `out_found` where there is one, zero where there is not. See
/// `abyss_core::sprite::SortingLayers::named`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a null-terminated UTF-8 string, and `out_layer` and
/// `out_found` valid for writing a `u32` and a byte.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_sprite_sorting_layer_named(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    out_layer: *mut u32,
    out_found: *mut u8,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        let found = handle.world.sorting_layer_named(name);

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_out(out_layer, found.unwrap_or_default(), "out_layer") }?;
        // SAFETY: as above.
        unsafe { write_out(out_found, u8::from(found.is_some()), "out_found") }
    })
}

/// When the file at `path` was made, as its file system keeps it. A copy on a Mac's APFS is a clone,
/// as .NET's `File.Copy` and Finder's Duplicate make one, and a clone keeps its original's birth
/// time; but it is added to its folder as it is made, which its original was before it.
fn made(path: &str) -> Option<std::time::SystemTime> {
    let born = std::fs::metadata(path).and_then(|metadata| metadata.created()).ok()?;
    #[cfg(any(target_os = "macos", target_os = "ios"))]
    if let Some(added) = added(path) {
        return Some(born.max(added));
    }
    Some(born)
}

/// When the file at `path` was added to its folder, made there or moved in, where its file system
/// keeps that (`ATTR_CMN_ADDEDTIME`, which APFS and HFS+ do).
#[cfg(any(target_os = "macos", target_os = "ios"))]
fn added(path: &str) -> Option<std::time::SystemTime> {
    // What getattrlist writes for the attributes asked: its own length, which of them it returned,
    // then the time, each packed to 4 bytes (getattrlist(2), "ATTRIBUTE BUFFER").
    #[repr(C, packed(4))]
    struct Written {
        length: u32,
        returned: libc::attribute_set_t,
        added: libc::timespec,
    }

    let path = std::ffi::CString::new(path).ok()?;
    let mut wanted = libc::attrlist {
        bitmapcount: libc::ATTR_BIT_MAP_COUNT,
        reserved: 0,
        commonattr: libc::ATTR_CMN_RETURNED_ATTRS | libc::ATTR_CMN_ADDEDTIME,
        volattr: 0,
        dirattr: 0,
        fileattr: 0,
        forkattr: 0,
    };
    let mut written = std::mem::MaybeUninit::<Written>::zeroed();
    // SAFETY: the path ends in a nul; the buffer has room for what the list asks, and its size is
    // given, so getattrlist writes no further.
    let result = unsafe {
        libc::getattrlist(
            path.as_ptr(),
            (&raw mut wanted).cast(),
            written.as_mut_ptr().cast(),
            std::mem::size_of::<Written>(),
            0,
        )
    };
    if result != 0 {
        return None;
    }
    // SAFETY: zeroed before getattrlist wrote into it, so every byte is a value of its field.
    let written = unsafe { written.assume_init() };
    let returned = written.returned;
    // A file system that keeps no such time leaves it out, and says so in what it returned.
    if returned.commonattr & libc::ATTR_CMN_ADDEDTIME == 0 {
        return None;
    }
    let added = written.added;
    let seconds = u64::try_from(added.tv_sec).ok()?;
    let nanoseconds = u32::try_from(added.tv_nsec).ok()?;
    Some(std::time::UNIX_EPOCH + std::time::Duration::new(seconds, nanoseconds))
}

/// When the file at `path` was made, in nanoseconds since the Unix epoch, as its file system keeps
/// it, to `out_unix_ns`, and `1` to `out_found`; `0` there where it keeps no such time, or there is
/// no file. The standard library reads a Linux file's birth time with `statx`, which .NET does not:
/// it gives the older of the last write and the last change, a time a copy keeping its original's
/// last write shares with it. On a Mac, the later of the birth time and when the file was added to
/// its folder; see [`made`].
///
/// # Safety
///
/// `path` must be a null-terminated UTF-8 string, and `out_unix_ns` and `out_found` valid for
/// writing an `i64` and a byte.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_file_made(
    path: *const c_char,
    out_unix_ns: *mut i64,
    out_found: *mut u8,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let path = unsafe { text_arg(path, "path") }?;
        let made = made(path)
            .and_then(|made| made.duration_since(std::time::UNIX_EPOCH).ok())
            .and_then(|since| i64::try_from(since.as_nanos()).ok());

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_out(out_unix_ns, made.unwrap_or_default(), "out_unix_ns") }?;
        // SAFETY: as above.
        unsafe { write_out(out_found, u8::from(made.is_some()), "out_found") }
    })
}
