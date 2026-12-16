//! Models imported, the asset index, and packs written, opened and mounted; packages put in and
//! taken out.

use super::*;

/// Imports the meshes of the model file `source` (glTF, FBX or OBJ) into the `.abymesh` file
/// `artifact` as `settings` say, and writes what it made to `out`; beside it, the file's nodes,
/// materials and textures as JSON (`<id>.json`), each embedded texture as KTX2
/// (`<id>.Texture0.ktx2`), and its skins and clips as `clips` say (`<id>.abyanim`). Takes no world,
/// so it may be called from any thread, as many at once as there are threads. See
/// `abyss_core::model::import`.
///
/// `clips` is JSON (`{"import": false}` to leave its clips out, `"loop": [names]` for the clips
/// that loop) or null for the defaults. See `abyss_core::model::animation::AnimationImport`.
/// `root` is the asset root, which an image whose maps are packed is found under by its name where
/// it is not where the file says, or null to look nowhere else; see
/// `abyss_core::model::import_under`.
///
/// # Safety
///
/// `source` and `artifact` must be null-terminated UTF-8 strings, `root` null or one,
/// `settings` null (the defaults) or valid for reading an `ImportSettings`, `clips` null or a
/// null-terminated UTF-8 string, and `out` valid for writing an `ImportedModel`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_model_import(
    root: *const c_char,
    source: *const c_char,
    settings: *const abyss_core::import::ImportSettings,
    clips: *const c_char,
    artifact: *const c_char,
    out: *mut abyss_core::model::ImportedModel,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on `root`.
        let root = unsafe { optional_text(root) }?;
        // SAFETY: forwarded to the caller's obligations.
        let source = unsafe { text_arg(source, "source") }?;
        // SAFETY: as above.
        let artifact = unsafe { text_arg(artifact, "artifact") }?;
        // SAFETY: forwarded to the caller's obligation on `settings`.
        let settings = unsafe { import_settings(settings) };
        // SAFETY: forwarded to the caller's obligation on `clips`.
        let clips = abyss_core::model::animation::AnimationImport::parse(Some(unsafe {
            optional_text(clips)
        }?))?;

        let made = abyss_core::model::import_under(
            (!root.is_empty()).then(|| std::path::Path::new(root)),
            std::path::Path::new(source),
            &settings,
            &clips,
            std::path::Path::new(artifact),
        )?;
        // SAFETY: forwarded to the caller's obligation on `out`.
        unsafe { write_out(out, made, "out") }
    })
}

/// Imports each texture the model's file `source` carries inside it again, for the GPUs `target`
/// names, beside `artifact` as its own import puts them - `<id>.Texture0.ktx2` - and writes how
/// many were imported to `out_made` and how many could not be to `out_refused`: a model's textures
/// as a game built for a phone ships them. Takes no world. See
/// `abyss_core::model::import_textures_for`; `root` as for [`abyss_model_import`].
///
/// # Safety
///
/// `source` and `artifact` must be null-terminated UTF-8 strings, `root` null or one, `target`
/// null - a desktop's - or valid for reading an `ImportTarget`, and the outs valid for writing a
/// `u32` each.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_model_import_textures(
    root: *const c_char,
    source: *const c_char,
    target: *const abyss_core::import::ImportTarget,
    artifact: *const c_char,
    out_made: *mut u32,
    out_refused: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let source = unsafe { text_arg(source, "source") }?;
        // SAFETY: as above.
        let artifact = unsafe { text_arg(artifact, "artifact") }?;
        // SAFETY: forwarded to the caller's obligation on `target`.
        let target = unsafe { import_target(target) };
        // SAFETY: forwarded to the caller's obligation on `root`.
        let root = unsafe { optional_text(root) }?;

        let (made, refused) = abyss_core::model::import_textures_for(
            (!root.is_empty()).then(|| std::path::Path::new(root)),
            std::path::Path::new(source),
            &target,
            std::path::Path::new(artifact),
        )?;
        // SAFETY: forwarded to the caller's obligations on the outs.
        unsafe {
            write_out(out_made, made, "out_made")?;
            write_out(out_refused, refused, "out_refused")
        }
    })
}

/// Writes each image the model's file `source` carries inside it into the folder `folder`, as it
/// carries it, named by its texture's label - `Texture0.png` - and how many it wrote to `out`: what
/// the editor's Extract Materials writes out. Takes no world. See
/// `abyss_core::model::extract_images`; `root` as for [`abyss_model_import`].
///
/// # Safety
///
/// `source` and `folder` must be null-terminated UTF-8 strings, `root` null or one, and `out`
/// valid for writing a `u32`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_model_extract_images(
    root: *const c_char,
    source: *const c_char,
    folder: *const c_char,
    out: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on `root`.
        let root = unsafe { optional_text(root) }?;
        // SAFETY: forwarded to the caller's obligations.
        let source = unsafe { text_arg(source, "source") }?;
        // SAFETY: as above.
        let folder = unsafe { text_arg(folder, "folder") }?;

        let written = abyss_core::model::extract_images(
            (!root.is_empty()).then(|| std::path::Path::new(root)),
            std::path::Path::new(source),
            std::path::Path::new(folder),
        )?;
        // SAFETY: forwarded to the caller's obligation on `out`.
        unsafe { write_out(out, written, "out") }
    })
}

/// Writes what the imported model `artifact` holds into `out`, as JSON, from its tables alone:
/// `{"importer", "meshes"}`, each mesh `{"label", "name", "topology", "vertices", "indices",
/// "indexBytes", "streams", "bytes", "min", "max"}`, its streams named as the inspector says them.
/// Takes no world. See `abyss_core::model::contents`.
///
/// Two calls, as for [`abyss_asset_path`]: `out_written` always receives the bytes needed.
///
/// # Safety
///
/// `artifact` must be a null-terminated UTF-8 string, `out` null or valid for writing `capacity`
/// bytes, and `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_model_contents(
    artifact: *const c_char,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let artifact = unsafe { text_arg(artifact, "artifact") }?;
        let text = abyss_core::model::contents(std::path::Path::new(artifact))?.to_json();

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

/// Copies the corners and triangles of the mesh labeled `label` in the imported model `artifact`
/// to the buffers, as [`abyss_mesh_geometry`] does a loaded mesh's, and whether it is a list of
/// triangles to `out_found`. Takes no world: what a package bakes of a model as the editor imports
/// it. See `abyss_core::model::geometry_of`.
///
/// Pass null with a capacity of 0 to ask how many there are.
///
/// # Safety
///
/// `artifact` and `label` must be null-terminated UTF-8 strings; the buffers and out counts as for
/// [`abyss_mesh_geometry`].
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments)]
pub unsafe extern "C" fn abyss_model_geometry(
    artifact: *const c_char,
    label: *const c_char,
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
        let artifact = unsafe { text_arg(artifact, "artifact") }?;
        // SAFETY: as above.
        let label = unsafe { text_arg(label, "label") }?;
        let geometry = abyss_core::model::geometry_of(std::path::Path::new(artifact), label)?;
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

/// Says where every file the engine may be asked for by its identity is now, replacing what it
/// was told before: `index` holds a line for each, its identity's thirty-two hexadecimal digits, a
/// tab, and its path - under the asset root, or under `shaders/` for a game's shader. A material
/// file's references by identity are found through it. See `abyss_core::asset::index`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `index` must be a null-terminated UTF-8 string.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_asset_index_set(
    world: *mut AbyssWorldHandle,
    index: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let index = unsafe { text_arg(index, "index") }?;

        handle.world.use_asset_index(abyss_core::asset::index::AssetIndex::parse(index)?);
        Ok(())
    })
}

/// Says that the model at `path` has been imported into the `.abymesh` file `artifact`, so every
/// mesh of it is read out of the import, and each already loaded is too, in place. See
/// `abyss_core::asset::AssetRegistry::use_imported_model`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` and `artifact` must be null-terminated UTF-8 strings.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_model_use_imported(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    artifact: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        // SAFETY: as above.
        let artifact = unsafe { text_arg(artifact, "artifact") }?;

        handle.world.use_imported_model(path, std::path::Path::new(artifact))
    })
}

/// Says the mesh a package's or the game's importer made, loaded by `path` - `rocks.vox#Rock`, or
/// the file's own path for its first - is kept in the `.abymesh` file `artifact` under `label`,
/// and read out of it from now on, in place where it is loaded. See
/// `abyss_core::asset::AssetRegistry::use_imported_mesh`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path`, `artifact` and `label` must be null-terminated UTF-8 strings.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_mesh_use_imported(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    artifact: *const c_char,
    label: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        // SAFETY: as above.
        let artifact = unsafe { text_arg(artifact, "artifact") }?;
        // SAFETY: as above.
        let label = unsafe { text_arg(label, "label") }?;

        handle.world.use_imported_mesh(path, std::path::Path::new(artifact), label)
    })
}

/// Says the material a package's or the game's importer made, loaded by `path`, is kept as the
/// material file `file`, and read as it says from now on, in place where it is loaded. See
/// `abyss_core::asset::AssetRegistry::use_imported_material`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` and `file` must be null-terminated UTF-8 strings.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_use_imported(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    file: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        // SAFETY: as above.
        let file = unsafe { text_arg(file, "file") }?;

        handle.world.use_imported_material(path, std::path::Path::new(file))
    })
}

/// Says the clip a package's or the game's importer made, loaded by `path`, is kept as the clip
/// file `file`, and read from it from now on, in place where it is loaded. See
/// `abyss_core::asset::AssetRegistry::use_imported_clip`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` and `file` must be null-terminated UTF-8 strings.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_clip_use_imported(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    file: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        // SAFETY: as above.
        let file = unsafe { text_arg(file, "file") }?;

        handle.world.use_imported_clip(path, std::path::Path::new(file))
    })
}

/// Mounts the pack at `path` over any mounted already, so every load looks in it before the
/// world's folder, and writes how many entries it holds to `out_entries`. See
/// `abyss_core::asset::AssetRegistry::mount_pack`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string and `out_entries`
/// valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_pack_mount(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    out_entries: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;

        let entries = handle.world.mount_pack(std::path::Path::new(path))?;
        // SAFETY: forwarded to the caller's obligation on `out_entries`.
        unsafe { write_out(out_entries, u32::try_from(entries).unwrap_or(u32::MAX), "out_entries") }
    })
}

/// Takes away the pack mounted on `world` from `path`, writing 1 to `out_unmounted` if one was and
/// 0 if none was. See `abyss_core::asset::AssetRegistry::unmount_pack`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string and `out_unmounted`
/// valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_pack_unmount(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    out_unmounted: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;

        let unmounted = handle.world.unmount_pack(std::path::Path::new(path));
        // SAFETY: forwarded to the caller's obligation on `out_unmounted`.
        unsafe { write_out(out_unmounted, u32::from(unmounted), "out_unmounted") }
    })
}

/// Says the package `id` is the folder `folder`, holding its `assets` and `shaders`, so a path in
/// it - `acme.physics://models/rock.glb` - is read from there from now on. See
/// `abyss_core::packages`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `id` and `folder` must be null-terminated UTF-8 strings.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_package_put(
    world: *mut AbyssWorldHandle,
    id: *const c_char,
    folder: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let id = unsafe { text_arg(id, "id") }?;
        // SAFETY: as above.
        let folder = unsafe { text_arg(folder, "folder") }?;

        handle.world.put_package(id, std::path::Path::new(folder))
    })
}

/// Takes the package `id` out of `world`, writing 1 to `out_taken` if there was one and 0 if there
/// was none. See `abyss_core::packages`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `id` must be a null-terminated UTF-8 string and `out_taken` valid
/// for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_package_take_out(
    world: *mut AbyssWorldHandle,
    id: *const c_char,
    out_taken: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let id = unsafe { text_arg(id, "id") }?;

        let taken = handle.world.take_out_package(id);
        // SAFETY: forwarded to the caller's obligation on `out_taken`.
        unsafe { write_out(out_taken, u32::from(taken), "out_taken") }
    })
}

/// Opens the pack at `path` for reading from any thread, and writes a handle to it to `out_pack`;
/// destroyed with [`abyss_pack_destroy`]. See `abyss_core::pack::Pack`.
///
/// # Safety
///
/// `path` must be a null-terminated UTF-8 string and `out_pack` valid for writing a pointer.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_pack_open(
    path: *const c_char,
    out_pack: *mut *mut AbyssPackHandle,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let path = unsafe { text_arg(path, "path") }?;
        let pack = abyss_core::pack::Pack::open(std::path::Path::new(path))?;
        let boxed = Box::new(AbyssPackHandle { pack });

        // SAFETY: forwarded to the caller's obligation on `out_pack`.
        unsafe { write_out(out_pack, Box::into_raw(boxed), "out_pack") }
    })
}

/// Writes what the pack holds under the path `name` - its kind, or zero for nothing, and how many
/// bytes it holds - to `out_kind` and `out_length`.
///
/// # Safety
///
/// `pack` must be a live handle from [`abyss_pack_open`], `name` a null-terminated UTF-8 string,
/// `out_kind` valid for writing a `u32` and `out_length` for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_pack_find(
    pack: *const AbyssPackHandle,
    name: *const c_char,
    out_kind: *mut u32,
    out_length: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations; null is handled here.
        let pack = unsafe { pack.as_ref() }.ok_or(AbyssError::NullArgument("pack"))?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;

        let (kind, length) =
            pack.pack.named(name).map_or((0, 0), |entry| (entry.kind as u32, entry.length));
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_kind, kind, "out_kind")?;
            write_out(out_length, length, "out_length")
        }
    })
}

/// Reads the entry under the path `name` into `out`, made whole and checked: `capacity` bytes,
/// which must hold all it says it holds; see [`abyss_pack_find`].
///
/// # Safety
///
/// `pack` must be a live handle from [`abyss_pack_open`], `name` a null-terminated UTF-8 string,
/// and `out` valid for writing `capacity` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_pack_read(
    pack: *const AbyssPackHandle,
    name: *const c_char,
    out: *mut u8,
    capacity: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations; null is handled here.
        let pack = unsafe { pack.as_ref() }.ok_or(AbyssError::NullArgument("pack"))?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        let entry = pack.pack.named(name).ok_or_else(|| {
            AbyssError::InvalidPack(format!(
                "{} holds nothing called {name}",
                pack.pack.path().display()
            ))
        })?;

        if out.is_null() || capacity < entry.length {
            return Err(AbyssError::InvalidPack(format!(
                "{name} is {} bytes, and {capacity} were given for it",
                entry.length
            )));
        }

        let bytes = pack.pack.read(entry)?;
        // SAFETY: `bytes` is `entry.length` long, checked against `capacity` above, and the caller
        // guarantees `out` is valid for that many bytes.
        unsafe { core::ptr::copy_nonoverlapping(bytes.as_ptr(), out, bytes.len()) };
        Ok(())
    })
}

/// Closes a pack. Null is a no-op.
///
/// # Safety
///
/// `pack` must be null, or a handle from [`abyss_pack_open`] that has not been destroyed and that
/// nothing else is using.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_pack_destroy(pack: *mut AbyssPackHandle) {
    if pack.is_null() {
        return;
    }
    // SAFETY: the caller guarantees this pointer came from `Box::into_raw` in `abyss_pack_open` and
    // has not already been reclaimed.
    drop(unsafe { Box::from_raw(pack) });
}

/// Starts a pack at `path`, which it replaces, its entries compressed with `codec` where that makes
/// them smaller - `abyss_core::pack::Codec`'s numbers: 1 LZ4, 2 Zstd, 0 none - and writes a handle
/// to its writer to `out_writer`. See `abyss_core::pack::PackWriter`.
///
/// # Safety
///
/// `path` must be a null-terminated UTF-8 string, and `out_writer` valid for writing a pointer.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_pack_writer_create(
    path: *const c_char,
    codec: u32,
    out_writer: *mut *mut AbyssPackWriterHandle,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let path = unsafe { text_arg(path, "path") }?;
        let codec = u8::try_from(codec)
            .map_or(abyss_core::pack::Codec::Unknown(u8::MAX), abyss_core::pack::Codec::from_u8);
        let writer = abyss_core::pack::PackWriter::create(std::path::Path::new(path), codec)?;
        let boxed = Box::new(AbyssPackWriterHandle { writer: Some(writer) });

        // SAFETY: forwarded to the caller's obligation on `out_writer`.
        unsafe { write_out(out_writer, Box::into_raw(boxed), "out_writer") }
    })
}

/// Adds an entry to a pack: `length` bytes at `bytes` of kind `kind`, under the identity at `id`
/// and `part`, at the path `name`, needing the `needed_count` identities at `needed`.
///
/// # Safety
///
/// `writer` must be a live handle from [`abyss_pack_writer_create`] nothing else is using, `id`
/// valid for reading sixteen bytes, `name` a null-terminated UTF-8 string, `bytes` valid for
/// reading `length` bytes, and `needed` valid for reading `needed_count` times sixteen bytes.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_pack_writer_add(
    writer: *mut AbyssPackWriterHandle,
    id: *const u8,
    part: u32,
    kind: u32,
    name: *const c_char,
    bytes: *const u8,
    length: u64,
    needed: *const u8,
    needed_count: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let writer = unsafe { writer_arg(writer) }?;
        // SAFETY: as above.
        let id = unsafe { identity_arg(id, "id") }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        // SAFETY: as above.
        let bytes = unsafe { bytes_arg(bytes, length, "bytes") }?;
        // SAFETY: as above.
        let needed = unsafe { bytes_arg(needed, u64::from(needed_count) * 16, "needed") }?;
        let kind = abyss_core::pack::EntryKind::from_u32(kind)
            .ok_or_else(|| AbyssError::InvalidPack(format!("{kind} is no kind of entry")))?;

        let needed: Vec<FileId> =
            needed.as_chunks::<16>().0.iter().map(|chunk| FileId(*chunk)).collect();
        writer.add(id, part, kind, name, bytes, &needed)
    })
}

/// Adds the file at `path` to a pack as it is, never compressed, of kind `kind`, under the identity
/// at `id` and `part`, at the path `name`: copied a piece at a time, so a file of any size is never
/// held whole; a video, which its decoder reads from where it is in the pack.
///
/// # Safety
///
/// `writer` must be a live handle from [`abyss_pack_writer_create`] nothing else is using, `id`
/// valid for reading sixteen bytes, and `name` and `path` null-terminated UTF-8 strings.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_pack_writer_add_file(
    writer: *mut AbyssPackWriterHandle,
    id: *const u8,
    part: u32,
    kind: u32,
    name: *const c_char,
    path: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let writer = unsafe { writer_arg(writer) }?;
        // SAFETY: as above.
        let id = unsafe { identity_arg(id, "id") }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        let kind = abyss_core::pack::EntryKind::from_u32(kind)
            .ok_or_else(|| AbyssError::InvalidPack(format!("{kind} is no kind of entry")))?;
        writer.add_file(id, part, kind, name, std::path::Path::new(path), &[])
    })
}

/// Adds an image to a pack: its KTX2 import, `length` bytes at `ktx2`, with the settings it was
/// imported with; see `abyss_core::pack::image_entry`.
///
/// # Safety
///
/// As [`abyss_pack_writer_add`], and `settings` valid for reading an `ImportSettings`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_pack_writer_add_image(
    writer: *mut AbyssPackWriterHandle,
    id: *const u8,
    part: u32,
    name: *const c_char,
    settings: *const abyss_core::import::ImportSettings,
    ktx2: *const u8,
    length: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let writer = unsafe { writer_arg(writer) }?;
        // SAFETY: as above.
        let id = unsafe { identity_arg(id, "id") }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        // SAFETY: as above.
        let settings = unsafe { import_settings(settings) };
        // SAFETY: as above.
        let ktx2 = unsafe { bytes_arg(ktx2, length, "ktx2") }?;

        let bytes = abyss_core::pack::image_entry(settings, ktx2)?;
        writer.add(id, part, abyss_core::pack::EntryKind::Image, name, &bytes, &[])
    })
}

/// Adds a sound clip to a pack: its file's bytes, `length` at `sound`, with the settings it is
/// played with, never compressed; see `abyss_core::pack::audio_entry`.
///
/// # Safety
///
/// As [`abyss_pack_writer_add`], and `settings` valid for reading an
/// `abyss_core::audio::AudioSettings`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_pack_writer_add_audio(
    writer: *mut AbyssPackWriterHandle,
    id: *const u8,
    name: *const c_char,
    settings: *const abyss_core::audio::AudioSettings,
    sound: *const u8,
    length: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let writer = unsafe { writer_arg(writer) }?;
        // SAFETY: as above.
        let id = unsafe { identity_arg(id, "id") }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        if settings.is_null() {
            return Err(AbyssError::NullArgument("settings"));
        }
        // SAFETY: the caller guarantees `settings` is valid for reading one.
        let settings = unsafe { *settings };
        // SAFETY: as above.
        let sound = unsafe { bytes_arg(sound, length, "sound") }?;

        let bytes = abyss_core::pack::audio_entry(settings, sound)?;
        writer.add_stored(id, 0, abyss_core::pack::EntryKind::Audio, name, &bytes, &[])
    })
}

/// Adds a compiled variant of a game's shader to a pack: the variant compiled for the GPU
/// `target` (`abyss_core::shading::variants::Target`'s numbers) whose switches are `switches`,
/// its SPIR-V `length` bytes at `spirv`, as part `part` of the shader's identity; see
/// `abyss_core::pack::variant_entry`. A target the engine has none of is refused.
///
/// # Safety
///
/// As [`abyss_pack_writer_add`], and `switches` a null-terminated UTF-8 string.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_pack_writer_add_variant(
    writer: *mut AbyssPackWriterHandle,
    id: *const u8,
    part: u32,
    name: *const c_char,
    target: u32,
    switches: *const c_char,
    spirv: *const u8,
    length: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let writer = unsafe { writer_arg(writer) }?;
        // SAFETY: as above.
        let id = unsafe { identity_arg(id, "id") }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        // SAFETY: as above.
        let switches = unsafe { text_arg(switches, "switches") }?;
        // SAFETY: as above.
        let spirv = unsafe { bytes_arg(spirv, length, "spirv") }?;

        let target = abyss_core::shading::variants::Target::from_u32(target).ok_or_else(|| {
            abyss_core::AbyssError::InvalidPack(format!(
                "{target} is no GPU a variant is compiled for"
            ))
        })?;

        let bytes = abyss_core::pack::variant_entry(target, switches, spirv)?;
        writer.add(id, part, abyss_core::pack::EntryKind::Shader, name, &bytes, &[id])
    })
}

/// Writes a pack's table, dependencies, names and header, so it is whole, and writes how many
/// entries it holds, how many bytes they hold and how many the pack is to the three outs. The
/// writer writes nothing more; it is still destroyed with [`abyss_pack_writer_destroy`].
///
/// # Safety
///
/// `writer` must be a live handle from [`abyss_pack_writer_create`] nothing else is using,
/// `out_entries` valid for writing a `u32`, and `out_length` and `out_stored` each a `u64`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_pack_writer_finish(
    writer: *mut AbyssPackWriterHandle,
    out_entries: *mut u32,
    out_length: *mut u64,
    out_stored: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations; null is handled here.
        let handle = unsafe { writer.as_mut() }.ok_or(AbyssError::NullArgument("writer"))?;
        let written = handle
            .writer
            .take()
            .ok_or_else(|| AbyssError::InvalidPack("the pack is whole already".to_owned()))?
            .finish()?;

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(
                out_entries,
                u32::try_from(written.entries).unwrap_or(u32::MAX),
                "out_entries",
            )?;
            write_out(out_length, written.length, "out_length")?;
            write_out(out_stored, written.stored, "out_stored")
        }
    })
}

/// Destroys a pack writer; a pack not made whole is left as far as it got. Null is a no-op.
///
/// # Safety
///
/// `writer` must be null, or a handle from [`abyss_pack_writer_create`] that has not been
/// destroyed and that nothing else is using.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_pack_writer_destroy(writer: *mut AbyssPackWriterHandle) {
    if writer.is_null() {
        return;
    }
    // SAFETY: the caller guarantees this pointer came from `Box::into_raw` in
    // `abyss_pack_writer_create` and has not already been reclaimed.
    drop(unsafe { Box::from_raw(writer) });
}

/// Writes the `.abymat` the material file at `path` packs into to `out`. Two calls, as for
/// [`abyss_component_choices`]: `out_written` always receives the bytes needed. See
/// `abyss_core::asset::AssetRegistry::pack_material`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string, `out` null or valid
/// for writing `capacity` bytes, and `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_pack(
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

        let bytes = handle.world.pack_material(path)?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_bytes(&bytes, out, capacity, out_written) }
    })
}

/// Writes what a pack holds of the shader `shader` as its part 0 - its layout, what each value
/// starts as included - to `out`. Two calls, as for [`abyss_material_pack`]. See
/// `abyss_core::pack::layout_entry`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and
/// `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_shader_packed_layout(
    world: *mut AbyssWorldHandle,
    shader: u64,
    out: *mut u8,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let bytes = handle.world.packed_shader_layout(shader)?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_bytes(&bytes, out, capacity, out_written) }
    })
}

/// The pack writer a handle holds, while it is not whole.
///
/// # Safety
///
/// `writer` must be null or a live handle from [`abyss_pack_writer_create`] nothing else is using.
#[cfg(feature = "editor")]
unsafe fn writer_arg<'a>(
    writer: *mut AbyssPackWriterHandle,
) -> AbyssResult<&'a mut abyss_core::pack::PackWriter> {
    // SAFETY: forwarded to this function's own obligation.
    let handle = unsafe { writer.as_mut() }.ok_or(AbyssError::NullArgument("writer"))?;
    handle
        .writer
        .as_mut()
        .ok_or_else(|| AbyssError::InvalidPack("the pack is whole already".to_owned()))
}

/// Sixteen bytes at `id` as an identity.
///
/// # Safety
///
/// `id` must be null or valid for reading sixteen bytes.
#[cfg(feature = "editor")]
unsafe fn identity_arg(id: *const u8, name: &'static str) -> AbyssResult<FileId> {
    if id.is_null() {
        return Err(AbyssError::NullArgument(name));
    }

    let mut bytes = [0; 16];
    // SAFETY: forwarded to this function's own obligation.
    unsafe { core::ptr::copy_nonoverlapping(id, bytes.as_mut_ptr(), 16) };
    Ok(FileId(bytes))
}

/// Gives a mesh a name, so something written to a file can refer to it.
///
/// See `abyss_core::asset::AssetRegistry::name_mesh` for why this exists for meshes and not for
/// the other two kinds of asset. The names of the engine's primitives - `Cube`, `Sphere`,
/// `Capsule`, `Cylinder`, `Plane`, `Quad` - are refused with [`AbyssError::InvalidAssetName`]; see
/// `abyss_core::primitive`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a null-terminated UTF-8 string.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_mesh_set_name(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    mesh: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        // SAFETY: forwarded to the caller's obligation on `name`.
        let name = unsafe { text_arg(name, "name") }?;

        handle.world.name_mesh(name, mesh)
    })
}

/// Writes the mesh a name refers to to `out_mesh`, and zero to `out_found` if nothing named one.
///
/// A name nobody supplied is not an error: a scene naming a mesh this world has never been given
/// is a thing to report to whoever is loading it, not a reason to fail the call. The name of one
/// of the engine's primitives is always supplied in a world with assets: the engine makes it the
/// first time it is asked for (`abyss_core::primitive`).
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a null-terminated UTF-8 string and both out
/// pointers valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_mesh_by_name(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    out_mesh: *mut u64,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        // SAFETY: forwarded to the caller's obligation on `name`.
        let name = unsafe { text_arg(name, "name") }?;

        let found = handle.world.mesh_by_name(name);

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_mesh, found.unwrap_or_default(), "out_mesh")?;
            write_out(out_found, u32::from(found.is_some()), "out_found")
        }
    })
}

/// Writes what a mesh is called into `out`, as null-terminated UTF-8.
///
/// The same shape as [`abyss_asset_path`]: `out_written` always reports the bytes needed, so a
/// caller asks once with a null buffer and again with one that fits. A mesh nobody named reports
/// one byte, which is the terminator of an empty name.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_mesh_name(
    world: *mut AbyssWorldHandle,
    mesh: u64,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let name = handle.world.mesh_name(mesh).unwrap_or_default();
        // SAFETY: forwarded to the caller's obligations on `out` and `out_written`.
        unsafe { write_text(name, out, capacity, out_written) }
    })
}

/// Writes the image of one of the engine's shapes a name is the type of - Square, Circle, Capsule,
/// Triangle or Hexagon - to `out_image`, made the first time it is asked for, and zero to
/// `out_found` for any other name or a world with no assets. See `abyss_core::sprite::Shape`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a null-terminated UTF-8 string, `out_image` valid for
/// writing a `u64` and `out_found` for a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_image_by_name(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    out_image: *mut u64,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        // SAFETY: forwarded to the caller's obligation on `name`.
        let name = unsafe { text_arg(name, "name") }?;

        let found = handle.world.image_by_name(name);

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_image, found.unwrap_or_default(), "out_image")?;
            write_out(out_found, u32::from(found.is_some()), "out_found")
        }
    })
}

/// Writes what an image is called into `out`, as null-terminated UTF-8: the name of the engine's
/// shape it is, or an empty name. The same shape as [`abyss_mesh_name`].
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_image_name(
    world: *mut AbyssWorldHandle,
    image: u64,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let name = handle.world.image_name(image).unwrap_or_default();
        // SAFETY: forwarded to the caller's obligations on `out` and `out_written`.
        unsafe { write_text(name, out, capacity, out_written) }
    })
}
