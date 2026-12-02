//! Shaders and their variants, materials, and textures.

use super::*;

/// Reads a shader file out of the world's `shaders` folder - the one beside its asset root - and
/// writes its id to `out_shader`. See `abyss_core::shading`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string, and `out_shader` valid
/// for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_shader_load(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    out_shader: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;

        let shader = handle.world.load_shader(path)?;
        // SAFETY: forwarded to the caller's obligation on `out_shader`.
        unsafe { write_out(out_shader, shader, "out_shader") }
    })
}

/// Reads a shader file again if it has been read, carrying every material's values by name, and
/// writes whether it had been to `out_reloaded`. See
/// `abyss_core::asset::AssetRegistry::reload_shader`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string, and `out_reloaded`
/// valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_shader_reload(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    out_reloaded: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;

        let reloaded = handle.world.reload_shader(path)?;
        // SAFETY: forwarded to the caller's obligation on `out_reloaded`.
        unsafe { write_out(out_reloaded, u32::from(reloaded), "out_reloaded") }
    })
}

/// Writes what a shader takes - or the shader a material runs - into `out` as JSON; see
/// `abyss_core::shading::ShaderLayout::to_json`. Two calls, as for [`abyss_asset_path`].
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and
/// `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_shader_layout(
    world: *mut AbyssWorldHandle,
    id: u64,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let json = handle.world.shader_layout_json(id)?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_text(&json, out, capacity, out_written) }
    })
}

/// Writes every variant drawing has asked a shader for since they were last read into `out`, a line
/// each - the shader's path, a tab, its switches - and marks them read once they fit. Two calls, as
/// for [`abyss_asset_path`]: one that does not fit keeps them for the next. See
/// `abyss_core::asset::AssetRegistry::drawn_variants`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and
/// `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_shader_variants_drawn(
    world: *mut AbyssWorldHandle,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let text = handle.world.drawn_variants().to_owned();
        let fits = !out.is_null() && capacity as usize > text.len();

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_text(&text, out, capacity, out_written) }?;
        if fits {
            handle.world.drawn_variants_read();
        }
        Ok(())
    })
}

/// Forgets which variants of the shader at `path` drawing has asked for, so the next draw of each
/// is written down again. See `abyss_core::asset::AssetRegistry::forget_variants`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_shader_variants_forget(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;

        handle.world.forget_variants(path);
        Ok(())
    })
}

/// Draws every game shader from its compiled variants, `on` non-zero, or from its text again. See
/// `abyss_core::asset::AssetRegistry::use_compiled_shaders`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_shader_use_compiled(world: *mut AbyssWorldHandle, on: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.use_compiled_shaders(on != 0)
    })
}

/// Gives the shader at `path` the compiled variants it is drawn from while compiled ones are used:
/// `variants` a line each, the variant's switches, a tab, and its SPIR-V file. Writes to `out_used`
/// whether they are; while shaders are drawn from their text nothing is read. See
/// `abyss_core::asset::AssetRegistry::use_compiled_variants`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` and `variants` must be null-terminated UTF-8 strings, and
/// `out_used` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_shader_compiled_variants(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    variants: *const c_char,
    out_used: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        // SAFETY: as above.
        let lines = unsafe { text_arg(variants, "variants") }?;

        let variants = lines
            .lines()
            .filter(|line| !line.is_empty())
            .map(|line| {
                let (switches, artifact) = line.split_once('\t').ok_or_else(|| {
                    AbyssError::InvalidShader(format!(
                        "`{line}` is not a variant's switches, a tab, and its file"
                    ))
                })?;
                Ok((Variant::parse(switches)?, std::path::PathBuf::from(artifact)))
            })
            .collect::<AbyssResult<Vec<_>>>()?;

        let used = handle.world.use_compiled_variants(path, &variants)?;
        // SAFETY: forwarded to the caller's obligation on `out_used`.
        unsafe { write_out(out_used, u32::from(used), "out_used") }
    })
}

/// Makes a compiler of the game's shaders as their files are now, against Bevy's shader library as
/// the world holds it, for `target` - 0 a desktop's GPU, 1 WebGL2 and 2 WebGPU, as a game built for
/// the web is drawn, 3 a phone's GPU (`abyss_core::shading::variants::Target`) - and writes a
/// handle to it to `out_compiler`; see `abyss_core::shading::variants::Compiler`. Made on the
/// world's thread, used on any - one at a time - and destroyed with
/// [`abyss_shader_compiler_destroy`].
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_compiler` must be valid for writing a pointer.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_shader_compiler_create_for(
    world: *mut AbyssWorldHandle,
    target: u32,
    out_compiler: *mut *mut AbyssShaderCompilerHandle,
) -> i32 {
    guard(|| {
        let target = Target::from_u32(target)
            .ok_or_else(|| AbyssError::InvalidShader(format!("{target} is no shader target")))?;
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let compiler = handle.world.shader_compiler(target)?;
        let boxed = Box::new(AbyssShaderCompilerHandle { compiler });

        // SAFETY: forwarded to the caller's obligation on `out_compiler`.
        unsafe { write_out(out_compiler, Box::into_raw(boxed), "out_compiler") }
    })
}

/// Writes what the variants of the shader at `path` are compiled from, as one hash, into `out`.
/// Two calls, as for [`abyss_asset_path`]. See `abyss_core::shading::variants::Compiler::stamp`.
///
/// # Safety
///
/// `compiler` must be a live handle from [`abyss_shader_compiler_create_for`] nothing else is using,
/// `path` a null-terminated UTF-8 string, `out` null or valid for writing `capacity` bytes, and
/// `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_shader_compiler_stamp(
    compiler: *mut AbyssShaderCompilerHandle,
    path: *const c_char,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations; null is handled here.
        let compiler = unsafe { compiler.as_mut() }.ok_or(AbyssError::NullArgument("compiler"))?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;

        let stamp = compiler.compiler.stamp(path)?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_text(&stamp, out, capacity, out_written) }
    })
}

/// Writes the variants `target` asks a shader for where the GPU `variant` was collected on asked
/// for `variant`, one a line, into `out`: `variant` itself and its twin for a GPU with no binding
/// arrays for a desktop, a phone's those without MSAA too, WebGL2's or WebGPU's for a browser.
/// Two calls, as for [`abyss_asset_path`]. See
/// `abyss_core::shading::variants::Variant::for_target`.
///
/// # Safety
///
/// `variant` must be a null-terminated UTF-8 string, `out` null or valid for writing `capacity`
/// bytes, and `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_shader_variants_for(
    target: u32,
    variant: *const c_char,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        let target = Target::from_u32(target)
            .ok_or_else(|| AbyssError::InvalidShader(format!("{target} is no shader target")))?;
        // SAFETY: forwarded to the caller's obligations.
        let variant = Variant::parse(unsafe { text_arg(variant, "variant") }?)?;
        let lines: Vec<String> =
            variant.for_target(target).iter().map(ToString::to_string).collect();
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_text(&lines.join("\n"), out, capacity, out_written) }
    })
}

/// Compiles the variant whose switches are `variant` of the shader at `path` into the SPIR-V file
/// `artifact`, and writes how big it is to `out`. See
/// `abyss_core::shading::variants::Compiler::compile_to`.
///
/// # Safety
///
/// `compiler` must be a live handle from [`abyss_shader_compiler_create_for`] nothing else is using,
/// `path`, `variant` and `artifact` null-terminated UTF-8 strings, and `out` valid for writing a
/// `CompiledShader`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_shader_compile(
    compiler: *mut AbyssShaderCompilerHandle,
    path: *const c_char,
    variant: *const c_char,
    artifact: *const c_char,
    out: *mut abyss_core::shading::variants::CompiledShader,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations; null is handled here.
        let compiler = unsafe { compiler.as_mut() }.ok_or(AbyssError::NullArgument("compiler"))?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        // SAFETY: as above.
        let variant = Variant::parse(unsafe { text_arg(variant, "variant") }?)?;
        // SAFETY: as above.
        let artifact = unsafe { text_arg(artifact, "artifact") }?;

        let made = compiler.compiler.compile_to(path, &variant, std::path::Path::new(artifact))?;
        // SAFETY: forwarded to the caller's obligation on `out`.
        unsafe { write_out(out, made, "out") }
    })
}

/// Destroys a shader compiler. Null is a no-op.
///
/// # Safety
///
/// `compiler` must be null, or a handle from [`abyss_shader_compiler_create_for`] that has not been
/// destroyed and that nothing else is using.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_shader_compiler_destroy(compiler: *mut AbyssShaderCompilerHandle) {
    if compiler.is_null() {
        return;
    }
    // SAFETY: the caller guarantees this pointer came from `Box::into_raw` in
    // `abyss_shader_compiler_create_for` and has not already been reclaimed.
    drop(unsafe { Box::from_raw(compiler) });
}

/// Makes a material that runs `shader`, its values what the shader says they start as, and writes
/// its id to `out_material`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_material` must be valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_create_shaded(
    world: *mut AbyssWorldHandle,
    shader: u64,
    out_material: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let material = handle.world.create_shader_material(shader)?;
        // SAFETY: forwarded to the caller's obligation on `out_material`.
        unsafe { write_out(out_material, material, "out_material") }
    })
}

/// Gives the value called `name` of a material running a shader `count` new 32-bit words, one for
/// each of its numbers: a float's bits, or an integer's.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a null-terminated UTF-8 string, and `words` valid for
/// reading `count` `u32`s.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_set_value(
    world: *mut AbyssWorldHandle,
    material: u64,
    name: *const c_char,
    words: *const u32,
    count: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        // SAFETY: forwarded to the caller's obligation on `words`.
        let words = unsafe { slice_from(words, count, "words") }?;

        handle.world.set_value(material, name, words)
    })
}

/// Writes the words the value called `name` holds into `out_words`, if `capacity` is enough, and
/// how many it holds to `out_count`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a null-terminated UTF-8 string, `out_words` null or
/// valid for writing `capacity` `u32`s, and `out_count` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_value(
    world: *mut AbyssWorldHandle,
    material: u64,
    name: *const c_char,
    out_words: *mut u32,
    capacity: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;

        let words = handle.world.get_value(material, name)?;

        if !out_words.is_null() && capacity as usize >= words.len() {
            // SAFETY: checked against `capacity` immediately above, and the caller guarantees the
            // buffer is valid for that many words.
            unsafe { ptr::copy_nonoverlapping(words.as_ptr(), out_words, words.len()) };
        }

        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, words.len() as u32, "out_count") }
    })
}

/// Says how a material running a shader is drawn over what is behind it: `alpha` one of the
/// alpha modes a material spec's `alpha_mode` numbers, refused where it names none. See
/// `abyss_core::shading`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_set_alpha_mode(
    world: *mut AbyssWorldHandle,
    material: u64,
    alpha: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let alpha = abyss_core::asset::AlphaKind::from_u32(alpha)?;
        handle.world.set_shader_alpha(material, alpha)
    })
}

/// Writes how a material running a shader is drawn over what is behind it into `out_alpha`, as
/// [`abyss_material_set_alpha_mode`] numbers it.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_alpha` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_alpha_mode(
    world: *mut AbyssWorldHandle,
    material: u64,
    out_alpha: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let alpha = handle.world.shader_alpha(material)?;
        // SAFETY: forwarded to the caller's obligation on `out_alpha`.
        unsafe { write_out(out_alpha, alpha as u32, "out_alpha") }
    })
}

/// Says whether a material running a shader is drawn from both sides: `on` nonzero for its back
/// faces drawn too.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_set_double_sided(
    world: *mut AbyssWorldHandle,
    material: u64,
    on: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_shader_double_sided(material, on != 0)
    })
}

/// Writes 1 into `out_on` where a material running a shader is drawn from both sides, 0 where not.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_on` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_double_sided(
    world: *mut AbyssWorldHandle,
    material: u64,
    out_on: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let on = handle.world.shader_double_sided(material)?;
        // SAFETY: forwarded to the caller's obligation on `out_on`.
        unsafe { write_out(out_on, u32::from(on), "out_on") }
    })
}

/// Gives the texture slot called `name` of a material running a shader the image `image`, or
/// empties it for zero.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a null-terminated UTF-8 string.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_set_texture(
    world: *mut AbyssWorldHandle,
    material: u64,
    name: *const c_char,
    image: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;

        handle.world.set_texture(material, name, image)
    })
}

/// Writes the shader a material runs to `out_shader`, and whether it runs one - rather than being
/// Bevy's own surface - to `out_found`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_shader` must be valid for writing a `u64`, and `out_found` for a
/// `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_shader(
    world: *mut AbyssWorldHandle,
    material: u64,
    out_shader: *mut u64,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let shader = handle.world.shader_of(material)?;

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_shader, shader.unwrap_or(abyss_core::asset::NO_ASSET), "out_shader")?;
            write_out(out_found, u32::from(shader.is_some()), "out_found")
        }
    })
}

/// Reads a material file again if it has been read, and writes the id its material is known by
/// now to `out_material` - [`abyss_core::asset::NO_ASSET`] for a file not read. See
/// `abyss_core::asset::AssetRegistry::reload_material`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string, and `out_material`
/// valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_reload(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    out_material: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;

        let material = handle.world.reload_material(path)?;
        // SAFETY: forwarded to the caller's obligation on `out_material`.
        unsafe {
            write_out(out_material, material.unwrap_or(abyss_core::asset::NO_ASSET), "out_material")
        }
    })
}

/// Writes a material as a material file says it into `out`; see
/// `abyss_core::asset::AssetRegistry::material_file_text`. Two calls, as for
/// [`abyss_asset_path`].
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and
/// `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_material_file(
    world: *mut AbyssWorldHandle,
    material: u64,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let text = handle.world.material_file_text(material)?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

/// Writes the texture importer's version to `out_version`: a cache holding a texture imported by
/// any other imports it again. See `abyss_core::texture::IMPORTER_VERSION`.
///
/// # Safety
///
/// `out_version` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_texture_importer_version(out_version: *mut u32) -> i32 {
    // SAFETY: forwarded to the caller's obligation on `out_version`.
    guard(|| unsafe {
        write_out(out_version, abyss_core::texture::IMPORTER_VERSION, "out_version")
    })
}

/// Imports the image file `source` as `settings` say, for the GPUs `target` names, into the KTX2
/// file `artifact`, and writes what it made to `out`. Takes no world, so it may be called from any
/// thread, as many at once as there are threads. See `abyss_core::texture::import_for`.
///
/// # Safety
///
/// `source` and `artifact` must be null-terminated UTF-8 strings, `settings` null - nothing said -
/// or valid for reading an `ImportSettings`, `target` null - a desktop's - or valid for reading an
/// `ImportTarget`, and `out` valid for writing an `ImportedTexture`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_texture_import(
    source: *const c_char,
    settings: *const abyss_core::import::ImportSettings,
    target: *const abyss_core::import::ImportTarget,
    artifact: *const c_char,
    out: *mut abyss_core::texture::ImportedTexture,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let source = unsafe { text_arg(source, "source") }?;
        // SAFETY: as above.
        let artifact = unsafe { text_arg(artifact, "artifact") }?;
        // SAFETY: forwarded to the caller's obligation on `settings`.
        let settings = unsafe { import_settings(settings) };
        // SAFETY: forwarded to the caller's obligation on `target`.
        let target = unsafe { import_target(target) };

        let made = abyss_core::texture::import_for(
            std::path::Path::new(source),
            &settings,
            &target,
            std::path::Path::new(artifact),
        )?;
        // SAFETY: forwarded to the caller's obligation on `out`.
        unsafe { write_out(out, made, "out") }
    })
}

/// Imports the packed texture `name` - its four channels as the JSON list `channels` says them,
/// each image by its whole path - as `settings` say, for the GPUs `target` names, into the KTX2
/// file `artifact`, and writes what it made to `out`. Takes no world, as `abyss_texture_import`.
/// See `abyss_core::texture::import_packed_for`.
///
/// # Safety
///
/// `channels`, `name` and `artifact` must be null-terminated UTF-8 strings, `settings` null -
/// nothing said - or valid for reading an `ImportSettings`, `target` null - a desktop's - or valid
/// for reading an `ImportTarget`, and `out` valid for writing an `ImportedTexture`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_texture_import_packed(
    channels: *const c_char,
    name: *const c_char,
    settings: *const abyss_core::import::ImportSettings,
    target: *const abyss_core::import::ImportTarget,
    artifact: *const c_char,
    out: *mut abyss_core::texture::ImportedTexture,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let channels = unsafe { text_arg(channels, "channels") }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        // SAFETY: as above.
        let artifact = unsafe { text_arg(artifact, "artifact") }?;
        // SAFETY: forwarded to the caller's obligation on `settings`.
        let settings = unsafe { import_settings(settings) };
        // SAFETY: forwarded to the caller's obligation on `target`.
        let target = unsafe { import_target(target) };

        let made = abyss_core::texture::import_packed_for(
            channels,
            std::path::Path::new(name),
            &settings,
            &target,
            std::path::Path::new(artifact),
        )?;
        // SAFETY: forwarded to the caller's obligation on `out`.
        unsafe { write_out(out, made, "out") }
    })
}

/// Writes mipmap `level` of the imported texture `artifact` - slice `slice` of a 3D texture's, 0
/// of any other - as `channel`, 0 for its color, 1 to 4 for red, green, blue and alpha as gray,
/// and no wider or taller than `largest`, to `pixels` as four bytes a pixel, its size to
/// `out_width` and `out_height`. Takes no world. See `abyss_core::texture::preview`.
///
/// `capacity` bytes are what `pixels` holds; `largest` squared, four times over, always suffices.
///
/// # Safety
///
/// `artifact` must be a null-terminated UTF-8 string, `pixels` valid for writing `capacity`
/// bytes, and the out sizes valid for writing a `u32` each.
#[allow(
    clippy::too_many_arguments,
    reason = "a file, which of it, how large, and where the pixels go"
)]
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_texture_preview(
    artifact: *const c_char,
    level: u32,
    slice: u32,
    channel: u32,
    largest: u32,
    pixels: *mut u8,
    capacity: u32,
    out_width: *mut u32,
    out_height: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let artifact = unsafe { text_arg(artifact, "artifact") }?;
        let channel = abyss_core::texture::PreviewChannel::from_u32(channel)?;
        let shown = abyss_core::texture::preview(
            std::path::Path::new(artifact),
            level,
            slice,
            channel,
            largest,
        )?;

        if pixels.is_null() || (capacity as usize) < shown.pixels.len() {
            return Err(AbyssError::InvalidImage(format!(
                "a preview {} by {} is {} bytes, and the buffer holds {capacity}",
                shown.width,
                shown.height,
                shown.pixels.len()
            )));
        }

        // SAFETY: checked against `capacity` immediately above, and the caller guarantees the
        // buffer is valid for that many bytes.
        unsafe {
            core::ptr::copy_nonoverlapping(shown.pixels.as_ptr(), pixels, shown.pixels.len());
            write_out(out_width, shown.width, "out_width")?;
            write_out(out_height, shown.height, "out_height")
        }
    })
}

/// Writes the imported 3D texture `artifact` seen as a cube of smoke, from `yaw` degrees round its
/// up axis and `pitch` degrees above it, its `channel` how thick it is as for
/// [`abyss_texture_preview`], `largest` pixels square, to `pixels` as four bytes a pixel, its
/// size to `out_width` and `out_height`. Takes no world. See `abyss_core::texture::preview_volume`.
///
/// # Safety
///
/// As [`abyss_texture_preview`].
#[allow(
    clippy::too_many_arguments,
    reason = "a file, how it is seen, how large, and where the pixels go"
)]
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_texture_preview_volume(
    artifact: *const c_char,
    channel: u32,
    yaw: f32,
    pitch: f32,
    largest: u32,
    pixels: *mut u8,
    capacity: u32,
    out_width: *mut u32,
    out_height: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let artifact = unsafe { text_arg(artifact, "artifact") }?;
        let channel = abyss_core::texture::PreviewChannel::from_u32(channel)?;
        let shown = abyss_core::texture::preview_volume(
            std::path::Path::new(artifact),
            channel,
            yaw,
            pitch,
            largest,
        )?;

        if pixels.is_null() || (capacity as usize) < shown.pixels.len() {
            return Err(AbyssError::InvalidImage(format!(
                "a preview {} by {} is {} bytes, and the buffer holds {capacity}",
                shown.width,
                shown.height,
                shown.pixels.len()
            )));
        }

        // SAFETY: checked against `capacity` immediately above, and the caller guarantees the
        // buffer is valid for that many bytes.
        unsafe {
            core::ptr::copy_nonoverlapping(shown.pixels.as_ptr(), pixels, shown.pixels.len());
            write_out(out_width, shown.width, "out_width")?;
            write_out(out_height, shown.height, "out_height")
        }
    })
}

/// Writes the image file `source` as it is - not its import - no wider or taller than `largest`, to
/// `pixels` as four bytes a pixel, its alpha not multiplied in; the size drawn to `out_width` and
/// `out_height`, and the source's own to `out_source_width` and `out_source_height`. Takes no
/// world. See `abyss_core::texture::source`.
///
/// `capacity` bytes are what `pixels` holds; `largest` squared, four times over, always suffices.
///
/// # Safety
///
/// `source` must be a null-terminated UTF-8 string, `pixels` valid for writing `capacity` bytes,
/// and the out sizes valid for writing a `u32` each.
#[allow(
    clippy::too_many_arguments,
    reason = "a file, how large, where the pixels go, and both sizes"
)]
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_texture_source(
    source: *const c_char,
    largest: u32,
    pixels: *mut u8,
    capacity: u32,
    out_width: *mut u32,
    out_height: *mut u32,
    out_source_width: *mut u32,
    out_source_height: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let source = unsafe { text_arg(source, "source") }?;
        let shown = abyss_core::texture::source(std::path::Path::new(source), largest)?;
        // SAFETY: forwarded to the caller's obligations on the buffer and the outs.
        unsafe {
            write_source(
                &shown,
                pixels,
                capacity,
                [out_width, out_height, out_source_width, out_source_height],
            )
        }
    })
}

/// Writes the image the packed texture `name`'s channels make - `channels`, JSON as for
/// [`abyss_texture_import_packed`] - as [`abyss_texture_source`] writes an image file's: no wider or
/// taller than `largest`, to `pixels` as four bytes a pixel, the size drawn to `out_width` and
/// `out_height` and its own to `out_source_width` and `out_source_height`. Takes no world. See
/// `abyss_core::texture::packed_source`.
///
/// # Safety
///
/// As [`abyss_texture_source`]; `channels` and `name` must be null-terminated UTF-8 strings.
#[allow(
    clippy::too_many_arguments,
    reason = "its channels and name, how large, where the pixels go, and both sizes"
)]
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_texture_source_packed(
    channels: *const c_char,
    name: *const c_char,
    largest: u32,
    pixels: *mut u8,
    capacity: u32,
    out_width: *mut u32,
    out_height: *mut u32,
    out_source_width: *mut u32,
    out_source_height: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let channels = unsafe { text_arg(channels, "channels") }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        let shown =
            abyss_core::texture::packed_source(channels, std::path::Path::new(name), largest)?;
        // SAFETY: forwarded to the caller's obligations on the buffer and the outs.
        unsafe {
            write_source(
                &shown,
                pixels,
                capacity,
                [out_width, out_height, out_source_width, out_source_height],
            )
        }
    })
}

/// Copies `shown`'s pixels into `pixels` and its sizes into `outs`: width, height, and the
/// source's own width and height.
///
/// # Safety
///
/// `pixels` must be valid for writing `capacity` bytes, and each of `outs` for writing a `u32`.
#[cfg(feature = "editor")]
unsafe fn write_source(
    shown: &abyss_core::texture::Source,
    pixels: *mut u8,
    capacity: u32,
    [width, height, source_width, source_height]: [*mut u32; 4],
) -> AbyssResult<()> {
    if pixels.is_null() || (capacity as usize) < shown.pixels.len() {
        return Err(AbyssError::InvalidImage(format!(
            "a picture {} by {} is {} bytes, and the buffer holds {capacity}",
            shown.width,
            shown.height,
            shown.pixels.len()
        )));
    }

    // SAFETY: checked against `capacity` immediately above, and the caller guarantees the buffer
    // is valid for that many bytes and each out for a `u32`.
    unsafe {
        core::ptr::copy_nonoverlapping(shown.pixels.as_ptr(), pixels, shown.pixels.len());
        write_out(width, shown.width, "out_width")?;
        write_out(height, shown.height, "out_height")?;
        write_out(source_width, shown.source_width, "out_source_width")?;
        write_out(source_height, shown.source_height, "out_source_height")
    }
}
