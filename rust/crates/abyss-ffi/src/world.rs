//! The world: its setup, made, ticked and destroyed; the primary window's handle, size and icon;
//! and the engine's version.

use super::*;

// ---------------------------------------------------------------------------------------------
// World
// ---------------------------------------------------------------------------------------------

/// What a world is made with, read by [`abyss_world_create`].
///
/// Which parts the world has is `parts`, as `ABYSS_SETUP_*` bits; each field is read only when the
/// bit it belongs to is set. Crosses the boundary by pointer, so its layout is part of the ABI.
#[repr(C)]
#[derive(Debug, Clone, Copy)]
pub struct AbyssWorldSetup {
    /// The window's title, a null-terminated UTF-8 string, or null for the engine's default. Read
    /// with [`ABYSS_SETUP_WINDOW`].
    pub title: *const c_char,
    /// The directory every loaded path is resolved against, a null-terminated UTF-8 string, or null
    /// for Bevy's own default of `assets` beside the executable. **It is the only boundary between
    /// a path and the disk**, so a host that lets a person or a script name files should set it to
    /// the project it means. Read with [`ABYSS_SETUP_ASSETS`].
    pub asset_root: *const c_char,
    /// The linear RGBA, 0 to 1, the renderer clears to. Read with [`ABYSS_SETUP_CLEAR_COLOR`];
    /// without it, the engine's default.
    pub clear_color: [f32; 4],
    /// Which parts the world has: `ABYSS_SETUP_*` bits.
    pub parts: u32,
    /// The window's width in logical pixels. Read with [`ABYSS_SETUP_WINDOW`].
    pub width: u32,
    /// The window's height in logical pixels. Read with [`ABYSS_SETUP_WINDOW`].
    pub height: u32,
    /// Where the window's client area's top left corner goes on the desktop, in physical pixels,
    /// across. Read with [`ABYSS_SETUP_PLACED`].
    pub x: i32,
    /// The same, down.
    pub y: i32,
    /// How many samples a 2D or 3D camera draws with where it says none of its own: 1 for no MSAA,
    /// 2, 4 or 8. Read with [`ABYSS_SETUP_CAMERA_MSAA`]; without it, Bevy's four. See
    /// `abyss_core::render::camera_msaa`.
    pub camera_msaa: u32,
}

/// A window, and Bevy's input with it.
pub const ABYSS_SETUP_WINDOW: u32 = 1 << 0;
/// The window waits for vertical blank when it presents.
pub const ABYSS_SETUP_VSYNC: u32 = 1 << 1;
/// The window is going to be docked in another application's; see
/// `abyss_core::window::WindowSpec::embedded`.
pub const ABYSS_SETUP_EMBEDDED: u32 = 1 << 2;
/// The asset server and the asset types, from `asset_root`.
pub const ABYSS_SETUP_ASSETS: u32 = 1 << 3;
/// The renderer, which needs the window, and brings the assets if they were not asked for.
pub const ABYSS_SETUP_RENDERING: u32 = 1 << 4;
/// The renderer clears to `clear_color`.
pub const ABYSS_SETUP_CLEAR_COLOR: u32 = 1 << 5;
/// The window fills the screen it opens on without a border; see
/// `abyss_core::window::WindowSpec::borderless`.
pub const ABYSS_SETUP_BORDERLESS: u32 = 1 << 6;
/// The window cannot be resized.
pub const ABYSS_SETUP_FIXED_SIZE: u32 = 1 << 7;
/// Sound is heard: played to the platform's output rather than to nothing. See
/// `abyss_core::audio`.
pub const ABYSS_SETUP_AUDIO: u32 = 1 << 8;
/// The window opens with its client area at `x` and `y`; see
/// `abyss_core::window::WindowSpec::position`.
pub const ABYSS_SETUP_PLACED: u32 = 1 << 9;
/// The window opens maximized; see `abyss_core::window::WindowSpec::maximized`.
pub const ABYSS_SETUP_MAXIMIZED: u32 = 1 << 10;
/// The renderer's cameras draw with `camera_msaa` samples where they say none of their own.
pub const ABYSS_SETUP_CAMERA_MSAA: u32 = 1 << 11;
/// The renderer has no GPU: Bevy's is built, its shader library loaded, and nothing is drawn, so it
/// needs no window. See `abyss_core::render::RenderSpec::gpu`.
pub const ABYSS_SETUP_NO_GPU: u32 = 1 << 12;

/// Reads a setup into the engine's.
///
/// # Safety
///
/// `setup` must be null or valid for reading an [`AbyssWorldSetup`], whose strings are null or
/// live and null-terminated.
pub(crate) unsafe fn setup_from(
    setup: *const AbyssWorldSetup,
) -> AbyssResult<abyss_core::WorldSetup> {
    if setup.is_null() {
        return Ok(abyss_core::WorldSetup::default());
    }

    // SAFETY: the caller guarantees `setup` is valid for reading one.
    let setup = unsafe { *setup };
    let has = |part: u32| setup.parts & part != 0;

    // SAFETY: forwarded to the caller's obligation on the strings.
    let text = |text: *const c_char| -> AbyssResult<Option<String>> {
        if text.is_null() {
            return Ok(None);
        }
        // SAFETY: as above.
        let text = unsafe { CStr::from_ptr(text) }.to_str().map_err(|_| AbyssError::InvalidUtf8)?;
        Ok(Some(text.to_owned()))
    };

    let window = if has(ABYSS_SETUP_WINDOW) {
        Some(abyss_core::window::WindowSpec {
            title: text(setup.title)?
                .unwrap_or_else(|| abyss_core::window::WindowSpec::default().title),
            width: setup.width,
            height: setup.height,
            vsync: has(ABYSS_SETUP_VSYNC),
            embedded: has(ABYSS_SETUP_EMBEDDED),
            borderless: has(ABYSS_SETUP_BORDERLESS),
            resizable: !has(ABYSS_SETUP_FIXED_SIZE),
            position: has(ABYSS_SETUP_PLACED).then_some((setup.x, setup.y)),
            maximized: has(ABYSS_SETUP_MAXIMIZED),
        })
    } else {
        None
    };

    let assets = if has(ABYSS_SETUP_ASSETS) {
        Some(abyss_core::AssetSpec { root: text(setup.asset_root)? })
    } else {
        None
    };

    let camera_msaa = if has(ABYSS_SETUP_CAMERA_MSAA) {
        use abyss_core::render::Msaa;
        Some(match setup.camera_msaa {
            1 => Msaa::Off,
            2 => Msaa::Sample2,
            4 => Msaa::Sample4,
            8 => Msaa::Sample8,
            other => {
                return Err(AbyssError::InvalidChoice(format!(
                    "a camera draws with 1, 2, 4 or 8 samples, not {other}"
                )));
            }
        })
    } else {
        None
    };
    let rendering = has(ABYSS_SETUP_RENDERING).then(|| {
        let mut spec = abyss_core::render::RenderSpec::default();
        if has(ABYSS_SETUP_CLEAR_COLOR) {
            spec.clear_color = setup.clear_color;
        }
        spec.camera_msaa = camera_msaa;
        spec.gpu = !has(ABYSS_SETUP_NO_GPU);
        spec
    });

    Ok(abyss_core::WorldSetup { window, assets, rendering, audio: has(ABYSS_SETUP_AUDIO) })
}

/// Creates a world with what `setup` names, then the game's plugins, writing its handle to
/// `out_world`. A null `setup` is a world with none of them: no window, no assets, no renderer.
///
/// # Why everything is named here
///
/// A game's plugins are installed last and find what is there, as a Bevy game's plugins find
/// `DefaultPlugins`; see `abyss_core::WorldSetup`. Nothing adds a window, the asset server or the
/// renderer to a world afterwards.
///
/// # A window hands the loop to the platform
///
/// `winit` builds its event loop when the window is set up and claims the app's runner, so from
/// then on [`abyss_app_run`] is the only way to advance the app: [`abyss_bevy_update`] would run
/// Bevy's schedules without pumping the platform's message queue, and the window would stop
/// responding. `winit` requires the process's main thread on every desktop platform and panics
/// otherwise, which here is a failure with the reason in its message; a managed host must create
/// a world with a window from its main thread.
///
/// # The renderer's first frames may not run
///
/// The GPU device is created asynchronously, so [`abyss_bevy_update`] writes zero to `out_ran`
/// until it is ready. Under [`abyss_app_run`] the runner waits and the host never sees it.
///
/// # Errors
///
/// `NoWindow` for a renderer with a GPU and no window, since it presents into a window's surface.
///
/// # Safety
///
/// `setup` must be null or valid for reading an [`AbyssWorldSetup`], whose strings are null or
/// live and null-terminated; `out_world` must be valid for writing one pointer.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_create(
    setup: *const AbyssWorldSetup,
    out_world: *mut *mut AbyssWorldHandle,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on `setup`.
        let setup = unsafe { setup_from(setup) }?;

        let handle = Box::new(AbyssWorldHandle {
            world: AbyssWorld::with(&setup)?,
            poisoned: None,
            conflicts: Vec::new(),
            conflict_components: Vec::new(),
            ui_wanted: Vec::new(),
            ui_parts: Vec::new(),
            #[cfg(feature = "editor")]
            terrain_bytes: Vec::new(),
            terrain_ground: None,
        });
        // SAFETY: forwarded to the caller's obligation on `out_world`.
        unsafe { write_out(out_world, Box::into_raw(handle), "out_world") }
    })
}

/// Destroys a world. Null is a no-op; double-free is not.
///
/// # Safety
///
/// `world` must be null, or a handle from [`abyss_world_create`] that has not been destroyed.
/// Every chunk pointer obtained from it becomes dangling.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_destroy(world: *mut AbyssWorldHandle) {
    if world.is_null() {
        return;
    }
    // SAFETY: the caller guarantees this pointer came from `Box::into_raw` in
    // `abyss_world_create` and has not already been reclaimed.
    drop(unsafe { Box::from_raw(world) });
}

/// Writes the world's structural version to `out_version`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_version` must be valid for writing a `u64`.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_world_version(
    world: *mut AbyssWorldHandle,
    out_version: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        unsafe { write_out(out_version, handle.world.version(), "out_version") }
    })
}

/// Writes the live entity count to `out_count`.
///
/// This walks entity metadata, so it is a diagnostic, not a per-frame call.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_count` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_entity_count(
    world: *mut AbyssWorldHandle,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        unsafe { write_out(out_count, handle.world.entity_count(), "out_count") }
    })
}

/// Advances the world's change tick, delimiting a frame, and drops every asset let go of that
/// nothing holds any more; see `abyss_core::asset::held`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_tick(world: *mut AbyssWorldHandle) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.tick();
        Ok(())
    })
}

/// Runs one frame of Bevy's own schedule, writing whether it ran to `out_ran`.
///
/// This advances Bevy's schedules (everything a Bevy plugin installs) and none of the managed
/// ones. A host that wants both runs its own systems and calls this, in whatever order it likes,
/// since a frame is the host's to define.
///
/// Every outstanding chunk pointer is stale afterwards: a plugin's systems may spawn, despawn or
/// move entities between tables, so the world's version is stamped unconditionally.
///
/// `out_ran` is zero when a plugin is still initializing and no frame ran: the renderer's device
/// is created asynchronously, and running a frame against a half-built app would be worse than
/// skipping one. It is not a failure; try again next frame.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_ran` must be valid for writing an `i32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_bevy_update(world: *mut AbyssWorldHandle, out_ran: *mut i32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let ran = handle.world.update_bevy()?;
        // SAFETY: forwarded to the caller's obligation on `out_ran`.
        unsafe { write_out(out_ran, i32::from(ran), "out_ran") }
    })
}

/// Reports the operating system's handle for the engine's window, and which kind it is.
///
/// `out_kind` receives one of `abyss_core::window::handle_kind`; zero means there is no window
/// yet, or none this platform can name. **The window does not exist until the loop has run at
/// least one frame** (`bevy_winit` creates it when it first runs, not when the plugin is added),
/// so a host asks from inside its frame callback. For a host that reparents the window into
/// itself; see `abyss_core::window`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_kind` must be valid for writing a `u32` and `out_handle` for
/// writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_handle(
    world: *mut AbyssWorldHandle,
    out_kind: *mut u32,
    out_handle: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let found = handle.world.window_handle();

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_kind, found.map_or(0, |(kind, _)| kind), "out_kind")?;
            write_out(out_handle, found.map_or(0, |(_, value)| value), "out_handle")
        }
    })
}

/// Puts an icon on the window, from an image file: a PNG, a JPEG, a BMP or a TGA.
///
/// `out_applied` receives zero when there is no window yet, which is every call before the first
/// frame - so a host calls this each frame until it reports one.
///
/// An executable's icon and its window's icon are two different things; see
/// `abyss_core::window::set_icon`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a valid null-terminated UTF-8 string and
/// `out_applied` must be null or valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_set_icon(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    out_applied: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        // SAFETY: forwarded to the caller's obligation on `path`.
        let path = unsafe { text_arg(path, "path") }?;

        let applied = handle.world.set_window_icon(path)?;

        // SAFETY: forwarded to the caller's obligation on the out pointer.
        unsafe { write_out(out_applied, u32::from(applied), "out_applied") }
    })
}

/// Sets the window's icon from the executable's own, the icon group a build writes into a built
/// game: see `abyss_core::window::set_icon_from_executable`. `out_applied` receives zero before
/// the window exists, so it is asked again on a later frame; elsewhere than Windows there is
/// nothing to set, and it receives one.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_applied` must be null or valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_set_icon_from_executable(
    world: *mut AbyssWorldHandle,
    out_applied: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let applied = abyss_core::window::set_icon_from_executable(handle.world.try_bevy_world()?)?;

        // SAFETY: forwarded to the caller's obligation on the out pointer.
        unsafe { write_out(out_applied, u32::from(applied), "out_applied") }
    })
}

/// Makes a game's icon at one size, as a PNG - the image at `path`, a PNG, a JPEG, a BMP or a TGA,
/// as it is where it is that size, and scaled to fit a transparent square of `size` pixels
/// otherwise; see `abyss_core::icon::png`.
/// Its bytes go to `out` where they fit in `capacity`, and how many there are to `out_written`
/// either way, so a first call with no buffer asks how big one has to be.
///
/// # Safety
///
/// `path` must be a valid null-terminated UTF-8 string, `out` null or valid for writing `capacity`
/// bytes, and `out_written` valid for writing a `u32`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_icon_png(
    path: *const c_char,
    size: u32,
    out: *mut u8,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on `path`.
        let path = unsafe { text_arg(path, "path") }?;
        let bytes = abyss_core::icon::png(std::path::Path::new(path), size)?;

        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_bytes(&bytes, out, capacity, out_written) }
    })
}

/// Makes a game's icon at one size, as [`abyss_icon_png`] does, as its pixels: `size` by `size`,
/// four bytes each, written to `out`, which must hold all of them - what the editor shows it with.
///
/// # Safety
///
/// `path` must be a valid null-terminated UTF-8 string, and `out` valid for writing `capacity`
/// bytes.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_icon_pixels(
    path: *const c_char,
    size: u32,
    out: *mut u8,
    capacity: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on `path`.
        let path = unsafe { text_arg(path, "path") }?;
        let pixels = abyss_core::icon::pixels(std::path::Path::new(path), size)?;
        if out.is_null() || (capacity as usize) < pixels.len() {
            return Err(AbyssError::InvalidWindowIcon(format!(
                "an icon {size} pixels square is {} bytes, and the buffer holds {capacity}",
                pixels.len()
            )));
        }

        // SAFETY: checked against `capacity` immediately above, and the caller guarantees the
        // buffer is valid for that many bytes.
        unsafe { core::ptr::copy_nonoverlapping(pixels.as_ptr(), out, pixels.len()) };
        Ok(())
    })
}

/// What a layer under an icon's others is: the image at `image` where it is not null, otherwise
/// `color`, `0xRRGGBBAA`.
///
/// # Safety
///
/// `image` must be null or a valid null-terminated UTF-8 string.
#[cfg(feature = "editor")]
unsafe fn icon_background<'a>(
    image: *const c_char,
    color: u32,
) -> AbyssResult<abyss_core::icon::layers::Background<'a>> {
    if image.is_null() {
        return Ok(abyss_core::icon::layers::Background::Color(color.to_be_bytes()));
    }
    // SAFETY: forwarded to the caller's obligation on `image`.
    let path = unsafe { text_arg(image, "image") }?;
    Ok(abyss_core::icon::layers::Background::Image(std::path::Path::new(path)))
}

/// An optional path: null for none.
///
/// # Safety
///
/// `path` must be null or a valid null-terminated UTF-8 string.
#[cfg(feature = "editor")]
unsafe fn icon_layer<'a>(path: *const c_char) -> AbyssResult<Option<&'a std::path::Path>> {
    if path.is_null() {
        return Ok(None);
    }
    // SAFETY: forwarded to the caller's obligation on `path`.
    Ok(Some(std::path::Path::new(unsafe { text_arg(path, "foreground") }?)))
}

/// Pixels of an icon into `out`, four bytes each, which must hold all of them.
#[cfg(feature = "editor")]
unsafe fn write_pixels(pixels: &[u8], out: *mut u8, capacity: u32, side: u32) -> AbyssResult<()> {
    if out.is_null() || (capacity as usize) < pixels.len() {
        return Err(AbyssError::InvalidWindowIcon(format!(
            "an icon {side} pixels square is {} bytes, and the buffer holds {capacity}",
            pixels.len()
        )));
    }
    // SAFETY: checked against `capacity` above; the caller guarantees the buffer holds that many.
    unsafe { core::ptr::copy_nonoverlapping(pixels.as_ptr(), out, pixels.len()) };
    Ok(())
}

/// Makes a Mac app's icon at one size, as a PNG: the background - the image `background`, or
/// `color`, `0xRRGGBBAA`, where it is null - and the image `foreground` over it, or none, on
/// Apple's plate with its shadow; see `abyss_core::icon::layers::mac`. Its bytes go to `out` as
/// [`abyss_icon_png`]'s do.
///
/// # Safety
///
/// `background` and `foreground` must be null or valid null-terminated UTF-8 strings, `out` null or
/// valid for writing `capacity` bytes, and `out_written` valid for writing a `u32`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_icon_mac_png(
    background: *const c_char,
    color: u32,
    foreground: *const c_char,
    size: u32,
    out: *mut u8,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations on the paths.
        let (under, over) =
            unsafe { (icon_background(background, color)?, icon_layer(foreground)?) };
        let bytes = abyss_core::icon::layers::mac(under, over, size)?;
        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_bytes(&bytes, out, capacity, out_written) }
    })
}

/// The same icon as [`abyss_icon_mac_png`] makes, as its pixels, `size` by `size`, four bytes each,
/// to `out`, which must hold all of them: what the editor shows it with.
///
/// # Safety
///
/// As [`abyss_icon_mac_png`]'s paths, and `out` valid for writing `capacity` bytes.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_icon_mac_pixels(
    background: *const c_char,
    color: u32,
    foreground: *const c_char,
    size: u32,
    out: *mut u8,
    capacity: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations on the paths.
        let (under, over) =
            unsafe { (icon_background(background, color)?, icon_layer(foreground)?) };
        let pixels = abyss_core::icon::layers::mac_pixels(under, over, size)?;
        // SAFETY: forwarded to the caller's obligation on the buffer.
        unsafe { write_pixels(pixels.as_raw(), out, capacity, size) }
    })
}

/// Makes an iOS app's icon, `size` pixels square, as a PNG: the background - the image
/// `background`, or `color`, `0xRRGGBBAA`, where it is null - filling it and the image
/// `foreground` over it, or none, opaque, as iOS cuts it to its own shape; see
/// `abyss_core::icon::layers::ios`. Its bytes go to `out` as [`abyss_icon_png`]'s do.
///
/// # Safety
///
/// As [`abyss_icon_mac_png`].
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_icon_ios_png(
    background: *const c_char,
    color: u32,
    foreground: *const c_char,
    size: u32,
    out: *mut u8,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations on the paths.
        let (under, over) =
            unsafe { (icon_background(background, color)?, icon_layer(foreground)?) };
        let bytes = abyss_core::icon::layers::ios(under, over, size)?;
        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_bytes(&bytes, out, capacity, out_written) }
    })
}

/// The icon [`abyss_icon_ios_png`] makes as a home screen shows it, cut by its rounded shape, as
/// its pixels, `size` by `size`, four bytes each, to `out`, which must hold all of them: what the
/// editor shows it with.
///
/// # Safety
///
/// As [`abyss_icon_mac_pixels`].
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_icon_ios_pixels(
    background: *const c_char,
    color: u32,
    foreground: *const c_char,
    size: u32,
    out: *mut u8,
    capacity: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations on the paths.
        let (under, over) =
            unsafe { (icon_background(background, color)?, icon_layer(foreground)?) };
        let pixels = abyss_core::icon::layers::ios_preview(under, over, size)?;
        // SAFETY: forwarded to the caller's obligation on the buffer.
        unsafe { write_pixels(pixels.as_raw(), out, capacity, size) }
    })
}

/// Makes one layer of a Mac app's icon of Apple's newer layers, `size` pixels square, as a PNG: the
/// image at `path` filling it, or, `foreground` not 0, fitted in it, its shape kept; see
/// `abyss_core::icon::layers::mac_layer`. Its bytes go to `out` as [`abyss_icon_png`]'s do.
///
/// # Safety
///
/// `path` must be a valid null-terminated UTF-8 string, `out` null or valid for writing `capacity`
/// bytes, and `out_written` valid for writing a `u32`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_icon_mac_layer_png(
    path: *const c_char,
    size: u32,
    foreground: u32,
    out: *mut u8,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on `path`.
        let path = unsafe { text_arg(path, "path") }?;
        let bytes =
            abyss_core::icon::layers::mac_layer(std::path::Path::new(path), size, foreground != 0)?;
        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_bytes(&bytes, out, capacity, out_written) }
    })
}

/// Makes one layer of an Android app's adaptive icon at one density's size, as a PNG: the image at
/// `path` filling it, or, `inset` not 0, filling the middle 72 dp a launcher shows; see
/// `abyss_core::icon::layers::android_layer`. Its bytes go to `out` as [`abyss_icon_png`]'s do.
///
/// # Safety
///
/// `path` must be a valid null-terminated UTF-8 string, `out` null or valid for writing `capacity`
/// bytes, and `out_written` valid for writing a `u32`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_icon_android_layer_png(
    path: *const c_char,
    size: u32,
    inset: u32,
    out: *mut u8,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on `path`.
        let path = unsafe { text_arg(path, "path") }?;
        let bytes =
            abyss_core::icon::layers::android_layer(std::path::Path::new(path), size, inset != 0)?;
        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_bytes(&bytes, out, capacity, out_written) }
    })
}

/// An Android app's adaptive icon as a launcher shows it, cut by a circle, `size` pixels square, as
/// its pixels to `out`, which must hold all of them: the background, the image `background` - inset
/// to the middle 72 dp where `inset` is not 0 - or `color`, with `foreground` over it; see
/// `abyss_core::icon::layers::android_preview`.
///
/// # Safety
///
/// As [`abyss_icon_mac_png`]'s paths, and `out` valid for writing `capacity` bytes.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_icon_android_pixels(
    background: *const c_char,
    color: u32,
    inset: u32,
    foreground: *const c_char,
    size: u32,
    out: *mut u8,
    capacity: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations on the paths.
        let (under, over) =
            unsafe { (icon_background(background, color)?, icon_layer(foreground)?) };
        let pixels = abyss_core::icon::layers::android_preview(under, inset != 0, over, size)?;
        // SAFETY: forwarded to the caller's obligation on the buffer.
        unsafe { write_pixels(pixels.as_raw(), out, capacity, size) }
    })
}

/// The engine's version, `0.1.0`, as UTF-8 to `out` where it fits in `capacity`, and how many bytes
/// it is to `out_written` either way: what C# holds its own version to.
///
/// # Safety
///
/// `out` must be null or valid for writing `capacity` bytes, and `out_written` valid for writing a
/// `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_engine_version(
    out: *mut u8,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        unsafe { write_bytes(abyss_core::VERSION.as_bytes(), out, capacity, out_written) }
    })
}

/// Reports the window's size in logical pixels and its scale factor.
///
/// `out_found` receives zero before the window exists, which is every call before the first frame.
///
/// An interface is laid out in logical pixels and rasterized at physical ones; see
/// `abyss_core::window::window_size` for why reporting either alone is not enough.
///
/// # Safety
///
/// See [`abyss_world_create`]; each out pointer must be null or valid for writing its type.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_size(
    world: *mut AbyssWorldHandle,
    out_width: *mut f32,
    out_height: *mut f32,
    out_scale: *mut f32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let found = handle.world.window_size();

        let (width, height, scale) = found.unwrap_or((0.0, 0.0, 1.0));

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            if !out_width.is_null() {
                write_out(out_width, width, "out_width")?;
            }
            if !out_height.is_null() {
                write_out(out_height, height, "out_height")?;
            }
            if !out_scale.is_null() {
                write_out(out_scale, scale, "out_scale")?;
            }

            write_out(out_found, u32::from(found.is_some()), "out_found")
        }
    })
}
