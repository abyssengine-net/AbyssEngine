//! Volumetric fog: Bevy's fog that a camera draws by marching rays through the air, lit by the sun
//! into shafts, in boxes of fog placed in the world.
//!
//! # Bevy's
//!
//! Three Bevy components, which `bevy_pbr`'s plugin draws (bevy_pbr 0.20.1,
//! `src/volumetric_fog/mod.rs:9-16`): `VolumetricFog` on a 3D camera, which draws the fog it sees;
//! `FogVolume`, a unit box of fog on its own entity, sized and rotated by its transform; and
//! `VolumetricLight` on a light, which lights the fog, in shafts where its shadows fall: a
//! directional light's through its shadow map, a point or spot light's through its own where it
//! casts shadows (`src/volumetric_fog/volumetric_fog.wesl:330-420`). The Inspector's Add
//! Component offers all three, as it offers every component Bevy reflects with a default
//! (`crate::reflect::makeable`).
//!
//! # The engine's shader
//!
//! Bevy's fog shader darkens fog the thicker it is: ambient light reaches a step only after
//! crossing the whole ray, and each light only after crossing the sphere around the whole volume,
//! so fog of any size or density shows black outside light shafts. The engine draws it with its
//! own copy of Bevy's shader, `volumetric/volumetric_fog.wesl`, which lights each step by the fog
//! actually between it and the light; see that file's notes. It goes among the embedded assets
//! where Bevy's plugin puts its own, after that plugin is built and before the renderer loads it,
//! as the Scene panel's wireframe shader does (`crate::scene_draw`).
//!
//! # Not in WebGL2
//!
//! Bevy draws volumetric fog on the web only through WebGPU (bevy_light 0.20.1,
//! `src/volumetric.rs:22`). A WebGL2 build removes it from a camera as soon as it is added, and
//! logs that once.
//!
//! # Taken off
//!
//! Bevy's renderer lets go of a fog box whose `FogVolume` is taken off, but of nothing else: a
//! camera whose `VolumetricFog` is taken off goes on drawing its fog, and a light whose
//! `VolumetricLight` is taken off goes on lighting it, the same on Bevy's main. Until Bevy lets go
//! of them itself, the engine does: it syncs the camera's fog being taken off as Bevy syncs a fog
//! box's ([`FogTakenOff`]), takes off what Bevy's preparation left beside it
//! ([`drop_fog_left_behind`]), and has Bevy take the light again ([`unlit`]). A test fails once
//! Bevy does it, and the engine's then goes.
//!
//! # A game's own
//!
//! A game sets a camera's fog through [`set_volumetric_fog`] and a fog box through
//! [`set_fog_volume`], which take numbers that cross to C#. A fog volume's density texture, a 3D
//! texture [`AssetRegistry::load_volume`] loaded, is kept among its choices at [`DENSITY_CHOICE`],
//! as a sprite's image is.

use bevy_asset::Handle;
use bevy_color::{Color, ColorToComponents};
use bevy_ecs::component::ComponentId;
use bevy_ecs::entity::Entity;
use bevy_ecs::world::World;
use bevy_light::{FogVolume, VolumetricFog};
#[cfg(feature = "3d")]
use {
    bevy_ecs::change_detection::DetectChangesMut,
    bevy_ecs::lifecycle::Remove,
    bevy_ecs::observer::On,
    bevy_ecs::query::{QueryBuilder, QueryState, Without},
    bevy_ecs::resource::Resource,
    bevy_ecs::system::Commands,
    bevy_light::{DirectionalLight, PointLight, SpotLight, VolumetricLight},
    bevy_render::RenderApp,
    bevy_render::sync_component::{SyncComponent, SyncComponentPlugin},
};

use crate::asset::{AssetRegistry, NO_ASSET};
use crate::error::{AbyssError, AbyssResult};

/// Where a scene keeps a Fog Volume's density texture among its component's choices: the field
/// Bevy names it by, which reflection does not write, a handle being no number (see
/// `crate::choice`).
pub const DENSITY_CHOICE: &str = "density_texture";

/// The most steps a camera's volumetric fog may march each ray in: Bevy's 64 sixteen times over,
/// past which a frame is spent on fog alone.
pub const MOST_FOG_STEPS: u32 = 1024;

/// Where Bevy's fog plugin keeps its shader among the embedded assets, which the engine's takes the
/// place of: the path `embedded_asset!` gives `volumetric_fog.wesl` beside
/// `bevy_pbr/src/volumetric_fog/mod.rs` (bevy_pbr 0.20.1, `src/volumetric_fog/mod.rs:65`).
pub const FOG_SHADER: &str = "bevy_pbr/volumetric_fog/volumetric_fog.wesl";

/// Puts the engine's fog shader where Bevy's plugin put its own, leaves volumetric fog out of a
/// build for WebGL2, and has the renderer let go of fog taken off; see the module's notes. After
/// `bevy_pbr`'s plugin is built, and before the renderer starts.
#[cfg(feature = "3d")]
pub(crate) fn install_rendering(app: &mut bevy_app::App) {
    if let Some(embedded) =
        app.world().get_resource::<bevy_asset::io::embedded::EmbeddedAssetRegistry>()
    {
        embedded.insert_asset(
            std::path::PathBuf::from(file!()).with_file_name("volumetric/volumetric_fog.wesl"),
            std::path::Path::new(FOG_SHADER),
            include_bytes!("volumetric/volumetric_fog.wesl").as_slice(),
        );
    }
    #[cfg(feature = "webgl2")]
    install_webgl2(app);
    forget_what_is_taken_off(app);
}

/// Bevy's names for what its fog preparation puts beside a camera's `VolumetricFog` on its render
/// entity each frame, the pipelines and the boxes its fog pass draws by (bevy_pbr 0.20.1,
/// `src/volumetric_fog/render.rs:97` and `:165`). They are private to bevy_pbr, so they are found
/// by name, which bevy_ecs keeps only with its `debug` feature, on in every build of the engine
/// (`rust/Cargo.toml`, `bevy_ecs`).
#[cfg(feature = "3d")]
pub(crate) const FOG_LEFT_BEHIND: [&str; 2] = [
    "bevy_pbr::volumetric_fog::render::ViewVolumetricFogPipelines",
    "bevy_pbr::volumetric_fog::render::ViewVolumetricFog",
];

/// Has the renderer let go of a camera's volumetric fog, and of a light's part in it, as each is
/// taken off; see the module's notes. Nothing where there is no renderer.
#[cfg(feature = "3d")]
pub(crate) fn forget_what_is_taken_off(app: &mut bevy_app::App) {
    let Some(render) = app.get_sub_app_mut(RenderApp) else {
        return;
    };
    render.insert_resource(FogLeftBehind::named(&FOG_LEFT_BEHIND));
    render.add_systems(bevy_render::ExtractSchedule, drop_fog_left_behind);
    app.add_plugins(SyncComponentPlugin::<VolumetricFog, FogTakenOff>::default());
    app.add_observer(unlit);
}

/// The engine's mark on syncing a camera's `VolumetricFog` being taken off to the render world,
/// which Bevy's fog plugin syncs for a `FogVolume` alone (bevy_pbr 0.20.1,
/// `src/volumetric_fog/mod.rs:71`): Bevy's fog extraction puts the camera's fog on its render
/// entity each frame it has one and never takes it off (`src/volumetric_fog/render.rs:241-281`),
/// so its preparation goes on and the camera goes on drawing it. Once Bevy syncs it too, adding
/// both panics, as a component made to require another twice does.
#[cfg(feature = "3d")]
pub(crate) struct FogTakenOff;

#[cfg(feature = "3d")]
impl SyncComponent<RenderApp, FogTakenOff> for VolumetricFog {
    type Target = VolumetricFog;
}

/// What of a camera's fog the render world holds once its `VolumetricFog` is gone there: each of
/// [`FOG_LEFT_BEHIND`] found so far, with a query for the render entities that hold it without
/// fog.
#[cfg(feature = "3d")]
#[derive(Resource)]
pub(crate) struct FogLeftBehind {
    /// The names to look for.
    names: Vec<&'static str>,
    /// How many components the render world had when it was last looked through for them.
    looked: usize,
    /// Each found: its id, and the render entities holding it without `VolumetricFog`.
    found: Vec<(ComponentId, QueryState<Entity, Without<VolumetricFog>>)>,
    /// The entities to take one off, kept from frame to frame to spare an allocation.
    stale: Vec<Entity>,
}

#[cfg(feature = "3d")]
impl FogLeftBehind {
    /// Looks for the components named `names`.
    pub(crate) fn named(names: &[&'static str]) -> Self {
        Self { names: names.to_vec(), looked: 0, found: Vec::new(), stale: Vec::new() }
    }
}

/// Takes what Bevy's fog preparation left off each render entity whose `VolumetricFog` is gone,
/// in the extraction right after [`FogTakenOff`] took that off; Bevy prepares it only beside fog
/// (bevy_pbr 0.20.1, `src/volumetric_fog/render.rs:566-694`), so it is not put back, and the fog
/// pass, which needs it, skips the camera. The render world is looked through for the names only
/// on a frame it gained components, as each is registered before it is first put on an entity.
#[cfg(feature = "3d")]
pub(crate) fn drop_fog_left_behind(world: &mut World) {
    world.resource_scope(|world, mut left: bevy_ecs::change_detection::Mut<FogLeftBehind>| {
        let FogLeftBehind { names, looked, found, stale } = &mut *left;
        let registered = world.components().len();
        if found.len() < names.len() && *looked != registered {
            *looked = registered;
            let new: Vec<ComponentId> = world
                .components()
                .iter_registered()
                .filter(|(id, info)| {
                    let name = info.name();
                    names.iter().any(|wanted| *wanted == &*name)
                        && found.iter().all(|(had, _)| had != id)
                })
                .map(|(id, _)| id)
                .collect();
            for id in new {
                let query =
                    QueryBuilder::<Entity, Without<VolumetricFog>>::new(world).with_id(id).build();
                found.push((id, query));
            }
        }
        for (id, query) in found.iter_mut() {
            stale.extend(query.iter(world));
            for entity in stale.drain(..) {
                world.entity_mut(entity).remove_by_id(*id);
            }
        }
    });
}

/// Has the renderer take a light again once its `VolumetricLight` is taken off, so it stops
/// lighting fog. Bevy takes a light into the render world only on a frame one of its components
/// changed, and a component taken off is no change (bevy_pbr 0.20.1, `src/render/light.rs:337-421`),
/// so a light that does not move lit the fog as before while another light was still volumetric.
/// As the commands run: nothing for a light despawned since.
#[cfg(feature = "3d")]
fn unlit(event: On<Remove<VolumetricLight>>, mut commands: Commands) {
    let light = event.entity;
    commands.queue(move |world: &mut World| {
        let Ok(mut entity) = world.get_entity_mut(light) else {
            return;
        };
        if let Some(mut directional) = entity.get_mut::<DirectionalLight>() {
            directional.set_changed();
        }
        if let Some(mut point) = entity.get_mut::<PointLight>() {
            point.set_changed();
        }
        if let Some(mut spot) = entity.get_mut::<SpotLight>() {
            spot.set_changed();
        }
    });
}

/// A camera's volumetric fog as a game gives it: Bevy's `VolumetricFog`, field for field.
/// `#[repr(C)]`, 28 bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct CameraVolumetricFog {
    /// The color of the light the fog is lit by all round, sRGB with alpha.
    pub ambient_color: [f32; 4],
    /// How bright that light is; 0 where an environment map lights the scene alone.
    pub ambient_intensity: f32,
    /// How far, in meters, each ray starts off from where it would, at random, which bands the fog
    /// less under temporal antialiasing.
    pub jitter: f32,
    /// How many steps each ray takes through the fog, from 1 to [`MOST_FOG_STEPS`]: more, smoother
    /// and slower.
    pub step_count: u32,
}

/// A box of fog as a game gives it: Bevy's `FogVolume`, its density texture by the id
/// [`AssetRegistry::load_volume`] gives. `#[repr(C)]`, 72 bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct FogVolumeSettings {
    /// The fog's color, sRGB with alpha, which it shows only where light falls on it.
    pub color: [f32; 4],
    /// How thick it is, from 0.
    pub density: f32,
    /// How much of the light it absorbs at each step, from 0 to 1: more, darker.
    pub absorption: f32,
    /// How much of the light it scatters, from 0 to 1.
    pub scattering: f32,
    /// How much of what it scatters goes on toward the camera rather than back, from -1 to 1, both
    /// left out: more, shafts brighter looking toward the light and fainter looking away.
    pub asymmetry: f32,
    /// A color the light is tinted, sRGB with alpha.
    pub light_tint: [f32; 4],
    /// How much brighter or darker the light is made, from 0; 1 as it is.
    pub light_intensity: f32,
    /// How far the density texture is moved through the box, in the box's own units, a side one
    /// across: what a game changes each frame for fog drifting on the wind.
    pub density_texture_offset: [f32; 3],
    /// The 3D texture whose red scales the density at each point of the box, stretched across it,
    /// by the id [`AssetRegistry::load_volume`] gives; [`NO_ASSET`] for none, the fog as thick
    /// everywhere.
    pub density_texture: u64,
}

/// Gives a 3D camera volumetric fog as `fog` says, or takes it off for none; nothing is written
/// where it has that fog already, so a game may ask every frame.
///
/// # Errors
///
/// [`AbyssError::InvalidFog`] for an entity that is no 3D camera, or a fog that draws nothing: a
/// step count of 0 or past [`MOST_FOG_STEPS`], an ambient intensity or jitter below 0, or a number
/// that is not one.
pub fn set_volumetric_fog(
    world: &mut World,
    camera: Entity,
    fog: Option<&CameraVolumetricFog>,
) -> AbyssResult<()> {
    let Ok(mut entity) = world.get_entity_mut(camera) else {
        return Err(no_camera(camera));
    };
    if !entity.contains::<bevy_camera::Camera3d>() {
        return Err(no_camera(camera));
    }

    let Some(fog) = fog else {
        entity.remove::<VolumetricFog>();
        return Ok(());
    };

    let numbers =
        fog.ambient_color.iter().chain(&[fog.ambient_intensity, fog.jitter]).all(|n| n.is_finite());
    if !numbers {
        return Err(AbyssError::InvalidFog("a number that is not one".into()));
    }
    if fog.ambient_intensity < 0.0 || fog.jitter < 0.0 {
        return Err(AbyssError::InvalidFog(
            "its ambient intensity and its jitter are from 0 up".into(),
        ));
    }
    if !(1..=MOST_FOG_STEPS).contains(&fog.step_count) {
        return Err(AbyssError::InvalidFog(format!(
            "its rays take from 1 to {MOST_FOG_STEPS} steps, not {}",
            fog.step_count
        )));
    }

    let [r, g, b, a] = fog.ambient_color;
    let wanted = VolumetricFog {
        ambient_color: Color::srgba(r, g, b, a),
        ambient_intensity: fog.ambient_intensity,
        jitter: fog.jitter,
        step_count: fog.step_count,
    };
    match entity.get_mut::<VolumetricFog>() {
        Some(now) if volumetric_fog_as(&now) == *fog => {}
        Some(mut now) => *now = wanted,
        None => {
            entity.insert(wanted);
        }
    }

    Ok(())
}

/// A 3D camera's volumetric fog, as [`set_volumetric_fog`] takes it; none where it has none.
///
/// # Errors
///
/// [`AbyssError::InvalidFog`] for an entity that is no 3D camera.
pub fn volumetric_fog_of(
    world: &World,
    camera: Entity,
) -> AbyssResult<Option<CameraVolumetricFog>> {
    let Ok(entity) = world.get_entity(camera) else {
        return Err(no_camera(camera));
    };
    if !entity.contains::<bevy_camera::Camera3d>() {
        return Err(no_camera(camera));
    }

    Ok(entity.get::<VolumetricFog>().map(volumetric_fog_as))
}

/// Makes an entity a box of fog as `volume` says, or takes its fog away for none; nothing is
/// written where it is that fog already, so a game may ask every frame. A density texture that
/// `registry` did not load, one a game's Rust gave, reads as none, and is taken off by one that
/// says none.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is not there, and [`AbyssError::InvalidFog`]
/// for a fog out of its ranges: a density, light intensity, absorption or scattering below 0, an
/// absorption or scattering past 1, an asymmetry not between -1 and 1, or a number that is not one;
/// or a density texture that is no 3D texture [`AssetRegistry::load_volume`] gave.
pub fn set_fog_volume(
    world: &mut World,
    registry: &AssetRegistry,
    entity: Entity,
    volume: Option<&FogVolumeSettings>,
) -> AbyssResult<()> {
    let Ok(mut held) = world.get_entity_mut(entity) else {
        return Err(AbyssError::EntityNotFound(entity.to_bits()));
    };

    let Some(volume) = volume else {
        held.remove::<FogVolume>();
        return Ok(());
    };

    let numbers = volume
        .color
        .iter()
        .chain(&volume.light_tint)
        .chain(&[
            volume.density,
            volume.absorption,
            volume.scattering,
            volume.asymmetry,
            volume.light_intensity,
        ])
        .chain(&volume.density_texture_offset)
        .all(|n| n.is_finite());
    let why = if !numbers {
        Some("a number that is not one".to_string())
    } else if volume.density < 0.0 || volume.light_intensity < 0.0 {
        Some("its density and its light intensity are from 0 up".into())
    } else if !(0.0..=1.0).contains(&volume.absorption) || !(0.0..=1.0).contains(&volume.scattering)
    {
        Some("its absorption and its scattering are from 0 to 1".into())
    } else if volume.asymmetry <= -1.0 || volume.asymmetry >= 1.0 {
        Some(format!("its asymmetry is between -1 and 1, not {}", volume.asymmetry))
    } else {
        None
    };
    if let Some(why) = why {
        return Err(AbyssError::InvalidFog(why));
    }

    // A flat texture bound where Bevy's fog samples a 3D one stops the renderer
    // (bevy_pbr 0.20.1, `src/volumetric_fog/render.rs:221`).
    let texture = if volume.density_texture == NO_ASSET {
        None
    } else if registry.is_volume(volume.density_texture) {
        Some(registry.image(volume.density_texture)?)
    } else {
        return Err(AbyssError::InvalidFog(format!(
            "image {} is no 3D texture: a fog volume's density is the one loading a 3D texture gives",
            volume.density_texture
        )));
    };

    let [r, g, b, a] = volume.color;
    let [tr, tg, tb, ta] = volume.light_tint;
    let wanted = FogVolume {
        fog_color: Color::srgba(r, g, b, a),
        density_factor: volume.density,
        density_texture: texture,
        density_texture_offset: volume.density_texture_offset.into(),
        absorption: volume.absorption,
        scattering: volume.scattering,
        scattering_asymmetry: volume.asymmetry,
        light_tint: Color::srgba(tr, tg, tb, ta),
        light_intensity: volume.light_intensity,
    };
    match held.get_mut::<FogVolume>() {
        Some(now) if fog_volume_as(registry, &now) == *volume => {}
        Some(mut now) => *now = wanted,
        None => {
            held.insert(wanted);
        }
    }

    Ok(())
}

/// An entity's box of fog, as [`set_fog_volume`] takes it; none where it is none.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is not there.
pub fn fog_volume_of(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
) -> AbyssResult<Option<FogVolumeSettings>> {
    let Ok(held) = world.get_entity(entity) else {
        return Err(AbyssError::EntityNotFound(entity.to_bits()));
    };

    Ok(held.get::<FogVolume>().map(|volume| fog_volume_as(registry, volume)))
}

/// Whether `component` is Bevy's `FogVolume`.
pub(crate) fn is_fog_volume(world: &World, component: ComponentId) -> bool {
    crate::component::is_component::<FogVolume>(world, component)
}

/// Whether two entities' Fog Volumes take their density from the same texture, or neither has a
/// Fog Volume (`crate::implied`).
pub(crate) fn same_density(world: &World, entity: Entity, other: Entity) -> bool {
    let drawn = |entity| world.get::<FogVolume>(entity).map(|fog| &fog.density_texture);
    drawn(entity) == drawn(other)
}

/// The texture a Fog Volume takes its density from, as a scene keeps it: `null` for none, and a
/// file as a sprite's image is written, by its path and its identity. `None` for an entity with no
/// Fog Volume, and for a texture the engine did not read from a file.
pub(crate) fn density_choice(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let fog = world.get_entity(entity).ok()?.get::<FogVolume>()?;
    let texture = fog.density_texture.clone().unwrap_or_default();
    crate::sprite::image_written(registry, &texture, &Handle::default())
        .map(|written| written.to_string())
}

/// Gives a Fog Volume the density texture `json` names, as [`density_choice`] writes one, read as
/// the 3D texture it is imported as.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no file that way, or one of the engine's shapes,
/// which are flat; and what loading the file refuses.
pub(crate) fn choose_density(
    world: &mut World,
    registry: &mut AssetRegistry,
    entity: Entity,
    json: &str,
) -> AbyssResult<()> {
    let invalid = |why: &str| {
        AbyssError::InvalidChoice(format!("a Fog Volume's density texture {why}: {json}"))
    };
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("is not JSON"))?;
    let texture = match &value {
        serde_json::Value::Null => None,
        serde_json::Value::Object(named) if !named.contains_key("shape") => {
            let known = named
                .get("guid")
                .and_then(serde_json::Value::as_str)
                .and_then(crate::asset::index::FileId::parse)
                .and_then(|id| registry.asset_index().path_of(id).map(str::to_owned));
            let path = known
                .or_else(|| {
                    named.get("image").and_then(serde_json::Value::as_str).map(str::to_owned)
                })
                .ok_or_else(|| invalid("names no file"))?;
            let id = registry.load_volume(world, &path)?;
            Some(registry.image(id)?)
        }
        _ => return Err(invalid("is neither none nor a file: it is a 3D texture's")),
    };

    let mut entity = world.get_entity_mut(entity).map_err(|_| invalid("is on no entity"))?;
    let mut fog = entity.get_mut::<FogVolume>().ok_or_else(|| invalid("is on no Fog Volume"))?;
    if fog.density_texture != texture {
        fog.density_texture = texture;
    }
    Ok(())
}

/// Takes volumetric fog off a camera as it is put on, in a game built for WebGL2, which Bevy draws
/// none in; see the module's notes.
#[cfg(feature = "webgl2")]
fn install_webgl2(app: &mut bevy_app::App) {
    use bevy_ecs::lifecycle::Add;
    use bevy_ecs::observer::On;
    use bevy_ecs::system::{Commands, Local};

    app.add_observer(|added: On<Add<VolumetricFog>>, mut commands: Commands, mut said: Local<bool>| {
        commands.entity(added.entity).remove::<VolumetricFog>();
        if !std::mem::replace(&mut *said, true) {
            bevy_log::warn!("Volumetric fog is drawn on the web only through WebGPU: this WebGL2 build draws none");
        }
    });
}

fn no_camera(camera: Entity) -> AbyssError {
    AbyssError::InvalidFog(format!("entity {} is no 3D camera", camera.to_bits()))
}

fn volumetric_fog_as(fog: &VolumetricFog) -> CameraVolumetricFog {
    CameraVolumetricFog {
        ambient_color: fog.ambient_color.to_srgba().to_f32_array(),
        ambient_intensity: fog.ambient_intensity,
        jitter: fog.jitter,
        step_count: fog.step_count,
    }
}

fn fog_volume_as(registry: &AssetRegistry, volume: &FogVolume) -> FogVolumeSettings {
    FogVolumeSettings {
        color: volume.fog_color.to_srgba().to_f32_array(),
        density: volume.density_factor,
        absorption: volume.absorption,
        scattering: volume.scattering,
        asymmetry: volume.scattering_asymmetry,
        light_tint: volume.light_tint.to_srgba().to_f32_array(),
        light_intensity: volume.light_intensity,
        density_texture_offset: volume.density_texture_offset.to_array(),
        density_texture: volume
            .density_texture
            .as_ref()
            .and_then(|texture| registry.image_id(texture))
            .unwrap_or(NO_ASSET),
    }
}

#[cfg(test)]
mod tests;
