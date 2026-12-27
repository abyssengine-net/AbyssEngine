//! Rendering: which window draws, the adapter, the clear color, viewports and projections, cameras'
//! settings - fog, sky, ambient light, bloom and depth of field - and lights.

use super::*;

/// Moves the game's camera into a window: zero for the primary, or a secondary window's id.
///
/// Where in that window is still [`abyss_render_set_viewport`]'s, in its physical pixels.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_render_set_window(world: *mut AbyssWorldHandle, id: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_camera_window(id)
    })
}

/// Switches the game's camera on (`active` non-zero) or off.
///
/// Off, nothing of the scene is drawn and every window's interface clears what is under it; where
/// the camera points and what it is confined to are kept. See
/// `abyss_core::AbyssWorld::set_camera_active`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_render_set_active(world: *mut AbyssWorldHandle, active: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_camera_active(active != 0)
    })
}

/// Writes a description of the GPU the renderer runs on into `out`.
///
/// Writes the number of bytes it needed to `out_written`, including the trailing NUL; a
/// `capacity` too small is not an error, so a caller may ask with a null buffer first. An empty
/// string means the device is not created yet.
///
/// A cleared window is weak evidence: a renderer that failed to get a device, one on a software
/// fallback, and one on the machine's real GPU all look alike from outside. Naming the adapter
/// makes "it seems to work" checkable.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and
/// `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_render_adapter(
    world: *mut AbyssWorldHandle,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let description = handle.world.adapter_description().unwrap_or_default();
        // SAFETY: forwarded to the caller's obligations on `out` and `out_written`.
        unsafe { write_text(&description, out, capacity, out_written) }
    })
}

/// Changes the color the window is cleared to, in sRGB.
///
/// Callable from inside the frame callback, which is the point: it is the smallest thing a host
/// can change per frame and see on screen.
///
/// # Safety
///
/// See [`abyss_world_create`]; `color` must be valid for reading four `f32`s.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_render_set_clear_color(
    world: *mut AbyssWorldHandle,
    color: *const f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        if color.is_null() {
            return Err(AbyssError::NullArgument("color"));
        }

        // SAFETY: forwarded to the caller's obligation on `color`.
        let color = unsafe { *color.cast::<[f32; 4]>() };
        handle.world.set_clear_color(color)
    })
}

/// Reports the shape of [`abyss_core::input::InputState`], so a caller can check its mirror.
///
/// # Why this is worth an entry point
///
/// The snapshot crosses by value, so a managed mirror that has drifted misreads every field
/// rather than failing. The ABI version would catch a deliberate change; this catches a careless
/// one, and it also pins the key count - the enum's length is part of the ABI, and appending a
/// key on one side only is exactly the mistake worth finding at startup.
///
/// Needs no world: it is four constants.
///
/// # Safety
///
/// Each out pointer must be null or valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_layout(
    out_size: *mut u32,
    out_align: *mut u32,
    out_key_count: *mut u32,
    out_key_words: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations on each pointer.
        unsafe {
            write_out(out_size, size_of::<abyss_core::input::InputState>() as u32, "out_size")?;
            write_out(out_align, align_of::<abyss_core::input::InputState>() as u32, "out_align")?;
            write_out(out_key_count, abyss_core::input::KEY_COUNT as u32, "out_key_count")?;
            write_out(out_key_words, abyss_core::input::KEY_WORDS as u32, "out_key_words")
        }
    })
}

/// Confines the game's camera to a rectangle of the window, in physical pixels.
///
/// `enabled` of zero fills the window and ignores the rectangle. An editor uses this to put the
/// game inside the space its panels left, rather than behind them; see
/// `abyss_core::render::set_viewport` for why the rectangle is in physical pixels.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_render_set_viewport(
    world: *mut AbyssWorldHandle,
    x: u32,
    y: u32,
    width: u32,
    height: u32,
    enabled: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let rect = if enabled == 0 { None } else { Some((x, y, width, height)) };

        handle.world.set_camera_viewport(rect)
    })
}

/// Has the engine's camera project as `projection` says: in perspective, or orthographic for a
/// field of view of zero; writes nothing where it projects so already. See
/// `abyss_core::render::set_projection`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `projection` must be valid for reading an
/// `abyss_core::render::SceneProjection`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_render_set_projection(
    world: *mut AbyssWorldHandle,
    projection: *const abyss_core::render::SceneProjection,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `projection` is null or valid for a read.
        let projection =
            unsafe { projection.as_ref() }.ok_or(AbyssError::NullArgument("projection"))?;

        handle.world.set_camera_projection(projection)
    })
}

/// Has a camera of the game's - `camera` an entity with a projection, a scene's camera - project as
/// `projection` says; see `abyss_core::world::AbyssWorld::set_projection_of`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `projection` must be valid for reading an
/// `abyss_core::render::SceneProjection`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_set_projection(
    world: *mut AbyssWorldHandle,
    camera: u64,
    projection: *const abyss_core::render::SceneProjection,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `projection` is null or valid for a read.
        let projection =
            unsafe { projection.as_ref() }.ok_or(AbyssError::NullArgument("projection"))?;

        handle.world.set_projection_of(camera, projection)
    })
}

/// Fogs a camera of the game's as `fog` says - `camera` an entity with a projection - or clears it
/// of fog where `fog` is null; see `abyss_core::render::set_fog`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `fog` must be null or valid for reading an
/// `abyss_core::render::CameraFog`.
#[module("3d")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_set_fog(
    world: *mut AbyssWorldHandle,
    camera: u64,
    fog: *const abyss_core::render::CameraFog,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `fog` is null or valid for a read.
        let fog = unsafe { fog.as_ref() };

        handle.world.set_fog_of(camera, fog)
    })
}

/// Gives a light of the game's the color and strength `light` says, its kind its own; see
/// `abyss_core::lighting::set_light`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `light` must be valid for reading an
/// `abyss_core::lighting::SceneLight`.
#[module("3d")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_light_set(
    world: *mut AbyssWorldHandle,
    entity: u64,
    light: *const abyss_core::lighting::SceneLight,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `light` is valid for a read.
        let light = unsafe { light.as_ref() }.ok_or(AbyssError::NullArgument("light"))?;

        handle.world.set_light(entity, light)
    })
}

/// A light's kind, color and strength, written to `out_light`; see
/// `abyss_core::lighting::light_of`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_light` must be valid for writing an
/// `abyss_core::lighting::SceneLight`.
#[module("3d")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_light(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_light: *mut abyss_core::lighting::SceneLight,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let light = handle.world.light_of(entity)?;

        // SAFETY: forwarded to the caller's obligations on the out pointer.
        unsafe { write_out(out_light, light, "out_light") }
    })
}

/// Makes a directional light of the game's the sun `sun` says, or no sun where `sun` is null; see
/// `abyss_core::sun::set_sun`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `sun` must be null or valid for reading an
/// `abyss_core::sun::LightSun`.
#[module("3d")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_light_set_sun(
    world: *mut AbyssWorldHandle,
    light: u64,
    sun: *const abyss_core::sun::LightSun,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `sun` is null or valid for a read.
        let sun = unsafe { sun.as_ref() };

        handle.world.set_sun_of(light, sun)
    })
}

/// The sun a directional light of the game's is: it to `out_sun` and 1 to `out_is` where it is
/// one, 0 where it is none; see `abyss_core::sun::sun_of`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_sun` must be valid for writing an `abyss_core::sun::LightSun`,
/// and `out_is` a `u32`.
#[module("3d")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_light_sun(
    world: *mut AbyssWorldHandle,
    light: u64,
    out_sun: *mut abyss_core::sun::LightSun,
    out_is: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let sun = handle.world.sun_of(light)?;

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_sun, sun.unwrap_or_default(), "out_sun")?;
            write_out(out_is, u32::from(sun.is_some()), "out_is")
        }
    })
}

/// Makes a directional light of the game's the moon `moon` says, or no moon where `moon` is null;
/// see `abyss_core::moon::set_moon`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `moon` must be null or valid for reading an
/// `abyss_core::moon::LightMoon`.
#[module("3d")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_light_set_moon(
    world: *mut AbyssWorldHandle,
    light: u64,
    moon: *const abyss_core::moon::LightMoon,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `moon` is null or valid for a read.
        let moon = unsafe { moon.as_ref() };

        handle.world.set_moon_of(light, moon)
    })
}

/// The moon a directional light of the game's is: it to `out_moon` and 1 to `out_is` where it is
/// one, 0 where it is none; see `abyss_core::moon::moon_of`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_moon` must be valid for writing an
/// `abyss_core::moon::LightMoon`, and `out_is` a `u32`.
#[module("3d")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_light_moon(
    world: *mut AbyssWorldHandle,
    light: u64,
    out_moon: *mut abyss_core::moon::LightMoon,
    out_is: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let moon = handle.world.moon_of(light)?;

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_moon, moon.unwrap_or_default(), "out_moon")?;
            write_out(out_is, u32::from(moon.is_some()), "out_is")
        }
    })
}

/// Lights what a camera of the game's sees by `ambient`, or by the world's ambient light for null;
/// see `abyss_core::lighting::set_ambient`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `ambient` must be null or valid for reading an
/// `abyss_core::lighting::AmbientLighting`.
#[module("3d")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_set_ambient(
    world: *mut AbyssWorldHandle,
    camera: u64,
    ambient: *const abyss_core::lighting::AmbientLighting,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `ambient` is null or valid for a read.
        let ambient = unsafe { ambient.as_ref() };

        handle.world.set_ambient_of(camera, ambient)
    })
}

/// The ambient light a camera of the game's sees by as its own: it to `out_ambient` and 1 to
/// `out_own` where it has one, 0 where it sees by the world's; see
/// `abyss_core::lighting::ambient_of`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_ambient` must be valid for writing an
/// `abyss_core::lighting::AmbientLighting`, and `out_own` a `u32`.
#[module("3d")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_ambient(
    world: *mut AbyssWorldHandle,
    camera: u64,
    out_ambient: *mut abyss_core::lighting::AmbientLighting,
    out_own: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let ambient = handle.world.ambient_of(camera)?;

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_ambient, ambient.unwrap_or_default(), "out_ambient")?;
            write_out(out_own, u32::from(ambient.is_some()), "out_own")
        }
    })
}

/// How a camera of the game's is fogged: its fog to `out_fog` and 1 to `out_fogged` where it is,
/// 0 where it is not; see `abyss_core::render::fog_of`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_fog` must be valid for writing an
/// `abyss_core::render::CameraFog`, and `out_fogged` a `u32`.
#[module("3d")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_fog(
    world: *mut AbyssWorldHandle,
    camera: u64,
    out_fog: *mut abyss_core::render::CameraFog,
    out_fogged: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let fog = handle.world.fog_of(camera)?;

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_fog, fog.unwrap_or_default(), "out_fog")?;
            write_out(out_fogged, u32::from(fog.is_some()), "out_fogged")
        }
    })
}

/// Gives a 3D camera of the game's volumetric fog as `fog` says, or takes it off where `fog` is
/// null; see `abyss_core::volumetric::set_volumetric_fog`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `fog` must be null or valid for reading an
/// `abyss_core::volumetric::CameraVolumetricFog`.
#[module("3d")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_set_volumetric_fog(
    world: *mut AbyssWorldHandle,
    camera: u64,
    fog: *const abyss_core::volumetric::CameraVolumetricFog,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `fog` is null or valid for a read.
        let fog = unsafe { fog.as_ref() };

        handle.world.set_volumetric_fog_of(camera, fog)
    })
}

/// A 3D camera's volumetric fog: its fog to `out_fog` and 1 to `out_fogged` where it has one, 0
/// where it has none; see `abyss_core::volumetric::volumetric_fog_of`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_fog` must be valid for writing an
/// `abyss_core::volumetric::CameraVolumetricFog`, and `out_fogged` a `u32`.
#[module("3d")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_volumetric_fog(
    world: *mut AbyssWorldHandle,
    camera: u64,
    out_fog: *mut abyss_core::volumetric::CameraVolumetricFog,
    out_fogged: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let fog = handle.world.volumetric_fog_of(camera)?;

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_fog, fog.unwrap_or_default(), "out_fog")?;
            write_out(out_fogged, u32::from(fog.is_some()), "out_fogged")
        }
    })
}

/// Makes an entity of the game's a box of fog as `volume` says, or takes its fog away where
/// `volume` is null; see `abyss_core::volumetric::set_fog_volume`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `volume` must be null or valid for reading an
/// `abyss_core::volumetric::FogVolumeSettings`.
#[module("3d")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_fog_volume_set(
    world: *mut AbyssWorldHandle,
    entity: u64,
    volume: *const abyss_core::volumetric::FogVolumeSettings,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `volume` is null or valid for a read.
        let volume = unsafe { volume.as_ref() };

        handle.world.set_fog_volume_of(entity, volume)
    })
}

/// An entity's box of fog: its fog to `out_volume` and 1 to `out_is` where it is one, 0 where it is
/// not; see `abyss_core::volumetric::fog_volume_of`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_volume` must be valid for writing an
/// `abyss_core::volumetric::FogVolumeSettings`, and `out_is` a `u32`.
#[module("3d")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_fog_volume(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_volume: *mut abyss_core::volumetric::FogVolumeSettings,
    out_is: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let volume = handle.world.fog_volume_of(entity)?;

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_volume, volume.unwrap_or_default(), "out_volume")?;
            write_out(out_is, u32::from(volume.is_some()), "out_is")
        }
    })
}

/// Gives a camera of the game's the sky `sky` says - `camera` an entity with a projection - or
/// takes its sky away where `sky` is null; see `abyss_core::sky::set_sky`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `sky` must be null or valid for reading an
/// `abyss_core::sky::CameraSky`.
#[module("3d")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_set_sky(
    world: *mut AbyssWorldHandle,
    camera: u64,
    sky: *const abyss_core::sky::CameraSky,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `sky` is null or valid for a read.
        let sky = unsafe { sky.as_ref() };

        handle.world.set_sky_of(camera, sky)
    })
}

/// The sky a camera of the game's has: it to `out_sky` and 1 to `out_has` where it has one, 0 where
/// it has none; see `abyss_core::sky::sky_of`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_sky` must be valid for writing an `abyss_core::sky::CameraSky`,
/// and `out_has` a `u32`.
#[module("3d")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_sky(
    world: *mut AbyssWorldHandle,
    camera: u64,
    out_sky: *mut abyss_core::sky::CameraSky,
    out_has: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let sky = handle.world.sky_of(camera)?;

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_sky, sky.unwrap_or_default(), "out_sky")?;
            write_out(out_has, u32::from(sky.is_some()), "out_has")
        }
    })
}

/// Gives a camera of the game's the clouds `clouds` says - `camera` an entity with a projection -
/// keeping the textures they have, or takes its clouds away where `clouds` is null; see
/// `abyss_core::clouds::set_clouds`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `clouds` must be null or valid for reading an
/// `abyss_core::clouds::CameraClouds`.
#[module("clouds")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_set_clouds(
    world: *mut AbyssWorldHandle,
    camera: u64,
    clouds: *const abyss_core::clouds::CameraClouds,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `clouds` is null or valid for a read.
        let clouds = unsafe { clouds.as_ref() };

        handle.world.set_clouds_of(camera, clouds)
    })
}

/// The clouds a camera of the game's has: them to `out_clouds` and 1 to `out_has` where it has
/// some, 0 where it has none; see `abyss_core::clouds::clouds_of`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_clouds` must be valid for writing an
/// `abyss_core::clouds::CameraClouds`, and `out_has` a `u32`.
#[module("clouds")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_clouds(
    world: *mut AbyssWorldHandle,
    camera: u64,
    out_clouds: *mut abyss_core::clouds::CameraClouds,
    out_has: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let clouds = handle.world.clouds_of(camera)?;

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_clouds, clouds.unwrap_or_default(), "out_clouds")?;
            write_out(out_has, u32::from(clouds.is_some()), "out_has")
        }
    })
}

/// Gives a camera of the game's the skybox `sky` says - `camera` an entity with a projection,
/// `sky`'s image a cubemap `abyss_asset_load_cubemap` gave - or takes its skybox away where `sky`
/// is null; see `abyss_core::skybox::set_skybox`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `sky` must be null or valid for reading an
/// `abyss_core::skybox::CameraSkybox`.
#[module("3d")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_set_skybox(
    world: *mut AbyssWorldHandle,
    camera: u64,
    sky: *const abyss_core::skybox::CameraSkybox,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `sky` is null or valid for a read.
        let sky = unsafe { sky.as_ref() };

        handle.world.set_skybox_of(camera, sky)
    })
}

/// The skybox a camera of the game's has: it to `out_sky` and 1 to `out_has` where it has one, 0
/// where it has none; see `abyss_core::skybox::skybox_of`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_sky` must be valid for writing an
/// `abyss_core::skybox::CameraSkybox`, and `out_has` a `u32`.
#[module("3d")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_skybox(
    world: *mut AbyssWorldHandle,
    camera: u64,
    out_sky: *mut abyss_core::skybox::CameraSkybox,
    out_has: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let sky = handle.world.skybox_of(camera)?;

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_sky, sky.unwrap_or_default(), "out_sky")?;
            write_out(out_has, u32::from(sky.is_some()), "out_has")
        }
    })
}

/// Gives a camera of the game's the bloom `bloom` says, in HDR, or takes its bloom away where
/// `bloom` is null; see `abyss_core::post::set_bloom`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `bloom` must be null or valid for reading an
/// `abyss_core::post::CameraBloom`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_set_bloom(
    world: *mut AbyssWorldHandle,
    camera: u64,
    bloom: *const abyss_core::post::CameraBloom,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `bloom` is null or valid for a read.
        let bloom = unsafe { bloom.as_ref() };

        handle.world.set_bloom_of(camera, bloom)
    })
}

/// A camera of the game's bloom: it to `out_bloom` and 1 to `out_has` where it has one, 0 where it
/// has none; see `abyss_core::post::bloom_of`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_bloom` must be valid for writing an
/// `abyss_core::post::CameraBloom`, and `out_has` a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_bloom(
    world: *mut AbyssWorldHandle,
    camera: u64,
    out_bloom: *mut abyss_core::post::CameraBloom,
    out_has: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let bloom = handle.world.bloom_of(camera)?;

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_bloom, bloom.unwrap_or_default(), "out_bloom")?;
            write_out(out_has, u32::from(bloom.is_some()), "out_has")
        }
    })
}

/// Gives a camera of the game's the depth of field `depth` says, or takes it away where `depth` is
/// null; see `abyss_core::post::set_depth_of_field`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `depth` must be null or valid for reading an
/// `abyss_core::post::CameraDepthOfField`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_set_depth_of_field(
    world: *mut AbyssWorldHandle,
    camera: u64,
    depth: *const abyss_core::post::CameraDepthOfField,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `depth` is null or valid for a read.
        let depth = unsafe { depth.as_ref() };

        handle.world.set_depth_of_field_of(camera, depth)
    })
}

/// A camera of the game's depth of field: it to `out_depth` and 1 to `out_has` where it has one, 0
/// where it has none; see `abyss_core::post::depth_of_field_of`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_depth` must be valid for writing an
/// `abyss_core::post::CameraDepthOfField`, and `out_has` a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_depth_of_field(
    world: *mut AbyssWorldHandle,
    camera: u64,
    out_depth: *mut abyss_core::post::CameraDepthOfField,
    out_has: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let depth = handle.world.depth_of_field_of(camera)?;

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_depth, depth.unwrap_or_default(), "out_depth")?;
            write_out(out_has, u32::from(depth.is_some()), "out_has")
        }
    })
}

/// How a camera of the game's projects, written to `out_projection`; see
/// `abyss_core::world::AbyssWorld::projection_of`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_projection` must be valid for writing an
/// `abyss_core::render::SceneProjection`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_camera_projection(
    world: *mut AbyssWorldHandle,
    camera: u64,
    out_projection: *mut abyss_core::render::SceneProjection,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let projection = handle.world.projection_of(camera)?;

        // SAFETY: forwarded to the caller's obligation on `out_projection`.
        unsafe { write_out(out_projection, projection, "out_projection") }
    })
}

/// Writes the ids of the camera and the light the renderer spawned.
///
/// `out_found` receives zero when rendering is not enabled. They are ordinary entities with
/// ordinary transforms, so a game moves its camera the same way it moves anything else - nothing
/// new crosses the boundary for it.
///
/// # Safety
///
/// See [`abyss_world_create`]; the out pointers must be valid for writing.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_render_entities(
    world: *mut AbyssWorldHandle,
    out_camera: *mut u64,
    out_light: *mut u64,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let found = handle.world.render_entities();

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_camera, found.map_or(0, |e| e.camera.to_bits()), "out_camera")?;
            write_out(out_light, found.map_or(0, |e| e.light.to_bits()), "out_light")?;
            write_out(out_found, u32::from(found.is_some()), "out_found")
        }
    })
}

/// Draws the game's cameras into paint texture `texture`, `width` by `height` physical pixels at
/// `scale`, rather than into a window: an editor's Game view, painted like any other texture.
///
/// Every camera that is not the engine's draws there from the next frame on; saying the same again
/// changes nothing. See `abyss_core::render::GameView`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_render_show_game(
    world: *mut AbyssWorldHandle,
    texture: u32,
    width: u32,
    height: u32,
    scale: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.show_game_in(texture, width, height, scale)
    })
}

/// Has preview `stage`'s camera draw into paint texture `texture`, `width` by `height` physical
/// pixels at `scale`: an editor's picture of one model, its camera and light made the first time.
/// Saying the same again changes nothing. See `abyss_core::preview`; `stage` is the preview: 0 the Inspector's, 1 the Package Manager's; see
/// `abyss_core::preview::Stage`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_preview_show(
    world: *mut AbyssWorldHandle,
    stage: u32,
    texture: u32,
    width: u32,
    height: u32,
    scale: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let stage = abyss_core::preview::Stage::numbered(stage)?;
        handle.world.show_preview_in(stage, texture, width, height, scale)
    })
}

/// Stops preview `stage`'s camera drawing, while nothing shows it. See
/// `abyss_core::preview::hide`; `stage` is the preview: 0 the Inspector's, 1 the Package Manager's; see
/// `abyss_core::preview::Stage`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_preview_hide(world: *mut AbyssWorldHandle, stage: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.hide_preview(abyss_core::preview::Stage::numbered(stage)?)
    })
}

/// Makes the entity `root`, and everything under it, the model preview `stage` shows - the
/// engine's, and on the stage's layer, so nothing else lists, keeps or draws it - or none for `0`.
/// See `abyss_core::preview::adopt`; `stage` is the preview: 0 the Inspector's, 1 the Package Manager's; see
/// `abyss_core::preview::Stage`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_preview_adopt(
    world: *mut AbyssWorldHandle,
    stage: u32,
    root: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.adopt_preview(abyss_core::preview::Stage::numbered(stage)?, root)
    })
}

/// Turns preview `stage`'s camera `yaw` degrees round its model from in front, `pitch` degrees
/// above it, and `zoom` times as far as it takes to see all of it. See
/// `abyss_core::preview::Orbit`; `stage` is the preview: 0 the Inspector's, 1 the Package Manager's; see
/// `abyss_core::preview::Stage`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_preview_orbit(
    world: *mut AbyssWorldHandle,
    stage: u32,
    yaw: f32,
    pitch: f32,
    zoom: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.orbit_preview(abyss_core::preview::Stage::numbered(stage)?, yaw, pitch, zoom)
    })
}

/// Switches preview `stage`'s light on, for a nonzero `on`, or off, which leaves its studio alone
/// lighting what it shows. See `abyss_core::preview::light`; `stage` is the preview: 0 the Inspector's, 1 the Package Manager's; see
/// `abyss_core::preview::Stage`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_preview_light(
    world: *mut AbyssWorldHandle,
    stage: u32,
    on: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.light_preview(abyss_core::preview::Stage::numbered(stage)?, on != 0)
    })
}

/// Frames preview `stage`'s model afresh, from its meshes' bounds as they are now: a camera
/// reset. See `abyss_core::preview::reframe`; `stage` is the preview: 0 the Inspector's, 1 the Package Manager's; see
/// `abyss_core::preview::Stage`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_preview_reframe(world: *mut AbyssWorldHandle, stage: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.reframe_preview(abyss_core::preview::Stage::numbered(stage)?)
    })
}

/// Asks for the picture of entity `root`, and what is under it - a sphere drawn with a material -
/// to be drawn and written to the PNG `file`, its folder made, once those asked for before it are
/// done: the engine's from then on, hidden until its turn. [`abyss_thumbnail_finished`] says when it
/// is done, after which the caller despawns it. See `abyss_core::thumbnail`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `file` must be a valid null-terminated UTF-8 string.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_thumbnail_take(
    world: *mut AbyssWorldHandle,
    root: u64,
    file: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let file = unsafe { text_arg(file, "file") }?;
        handle.world.take_thumbnail(root, std::path::Path::new(file))
    })
}

/// Takes the oldest thumbnail done with since this was last asked: its sphere into `out_root`, 1
/// into `out_written` where its PNG was written and 0 where it was given up on - the log says why -
/// and 1 into `out_taken`; or 0 into `out_taken` where none has been.
///
/// # Safety
///
/// See [`abyss_world_create`]; each `out_` pointer must be valid for writing its value.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_thumbnail_finished(
    world: *mut AbyssWorldHandle,
    out_root: *mut u64,
    out_written: *mut i32,
    out_taken: *mut i32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations on `world`.
        let handle = unsafe { world_mut(world) }?;
        let Some(finished) = handle.world.finished_thumbnail()? else {
            // SAFETY: forwarded to the caller's obligation on `out_taken`.
            return unsafe { write_out(out_taken, 0, "out_taken") };
        };
        // SAFETY: forwarded to the caller's obligations on each pointer.
        unsafe {
            write_out(out_root, finished.root.to_bits(), "out_root")?;
            write_out(out_written, i32::from(finished.written), "out_written")?;
            write_out(out_taken, 1, "out_taken")
        }
    })
}

/// How many of the game's cameras are drawing: active, and not the engine's. Zero without
/// rendering. What a Game view says "no cameras rendering" by; see
/// `abyss_core::render::game_cameras`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_count` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_render_game_cameras(
    world: *mut AbyssWorldHandle,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let count = handle.world.game_cameras();

        // SAFETY: forwarded to the caller's obligation on the out pointer.
        unsafe { write_out(out_count, count, "out_count") }
    })
}

/// How many of the game's sprites none of its cameras draws: every one shown, where no 2D camera of
/// the game's is drawing; none where one is. Zero without rendering. What a Game view says a 2D
/// camera is wanted by; see `abyss_core::sprite::unseen`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_count` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_render_unseen_sprites(
    world: *mut AbyssWorldHandle,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let count = handle.world.unseen_sprites();

        // SAFETY: forwarded to the caller's obligation on the out pointer.
        unsafe { write_out(out_count, count, "out_count") }
    })
}

/// How many entities the renderer decided to draw on the last frame.
///
/// Zero without rendering. This is the renderer's own answer rather than a proxy for it: Bevy's
/// `check_visibility` sets `ViewVisibility` for entities that passed frustum culling, and only
/// those are submitted. See `abyss_core::render::visible_count`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_count` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_render_visible_count(
    world: *mut AbyssWorldHandle,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let count = handle.world.visible_count();

        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, count, "out_count") }
    })
}
