//! What a camera draws after its scene: Bevy's post-processing, every effect a component of Bevy's
//! on the camera - Bloom, Depth Of Field, Motion Blur, Chromatic Aberration, Vignette and Auto
//! Exposure.
//!
//! # Bevy's, installed whole
//!
//! `bevy_post_process`'s plugin (bevy_post_process 0.19.1, `src/lib.rs:27-38`) and its auto
//! exposure, which that plugin leaves out (`src/auto_exposure/mod.rs:47-91`), so every effect the
//! inspector's Add Component offers of the crate - which is every one it reflects with a default,
//! whether or not its plugin is installed (`crate::reflect::makeable`) - draws. Its lens distortion
//! is drawn too, and not offered: Bevy reflects no default for it
//! (`src/effect_stack/lens_distortion.rs`), so a game's Rust puts it on. Auto exposure counts the picture
//! in a compute shader, which WebGL2 has none of (`src/auto_exposure/settings.rs:26`), so a game
//! built for WebGL2 is built without it; and Bevy draws no depth of field there, where it cannot
//! read the depth it needs (`src/dof/mod.rs:667-672`).
//!
//! # HDR, and what bloom asks of it
//!
//! Bloom, Auto Exposure and what spreads light draw only on a camera in HDR - Bevy's `Hdr`, which
//! they bring as they are put on (`src/bloom/settings.rs:32`) - since what glows is what is brighter
//! than white, and a picture of eight bits a channel holds nothing brighter. Taken off again, they
//! leave it: the camera goes on drawing in HDR until `Hdr` is taken off too.
//!
//! # A camera drawing over another
//!
//! The plugin brings Bevy's MSAA writeback (`src/msaa_writeback.rs:22-35`): a multisampled camera
//! drawing over what another drew into the same picture first copies that picture into its samples,
//! which held the first camera's samples from before its effects (bevy_camera 0.19.1,
//! `src/clear_color.rs:26-42`). Without it, a camera drawing an overlay over one with bloom drew the
//! picture without its bloom. The Scene panel's 2D camera, which draws its sprites over the 3D
//! camera's picture, has none (`crate::sprite::spawn_camera`): that camera draws no effects, and the
//! copy would be a full picture's draw at every frame for nothing.
//!
//! # A game's own
//!
//! A game sets Bloom and Depth Of Field through [`set_bloom`] and [`set_depth_of_field`], which take
//! numbers that cross to C#; the rest it sets as any component.

use bevy_app::App;
use bevy_ecs::entity::Entity;
use bevy_ecs::world::World;
use bevy_math::Vec2;
use bevy_post_process::bloom::{Bloom, BloomCompositeMode, BloomPrefilter};
use bevy_post_process::dof::{DepthOfField, DepthOfFieldMode};

use crate::error::{AbyssError, AbyssResult};

/// Installs Bevy's post-processing; see the module's notes. The renderer's, and after it.
pub(crate) fn install_rendering(app: &mut App) {
    app.add_plugins(bevy_post_process::PostProcessPlugin);
    #[cfg(not(feature = "webgl2"))]
    app.add_plugins(bevy_post_process::auto_exposure::AutoExposurePlugin);
}

/// [`BloomCompositeMode::EnergyConserving`] across the boundary.
pub const BLOOM_ENERGY_CONSERVING: u32 = 0;
/// [`BloomCompositeMode::Additive`] across the boundary.
pub const BLOOM_ADDITIVE: u32 = 1;

/// A camera's bloom as a game gives it: Bevy's `Bloom`, field for field. `#[repr(C)]`, 40 bytes,
/// mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct CameraBloom {
    /// How much of the glow is added: 0.15 is Bevy's natural bloom.
    pub intensity: f32,
    /// How much more the widest of the glow is added.
    pub low_frequency_boost: f32,
    /// How fast that boost falls off toward the narrowest.
    pub low_frequency_boost_curvature: f32,
    /// How much of the narrowest is kept, from 0 to 1.
    pub high_pass_frequency: f32,
    /// How bright a pixel is before it glows; 0 for every one.
    pub threshold: f32,
    /// How softly a pixel near the threshold starts to glow, from 0 to 1.
    pub threshold_softness: f32,
    /// [`BLOOM_ENERGY_CONSERVING`] or [`BLOOM_ADDITIVE`].
    pub composite: u32,
    /// The largest of the pictures the glow is spread over, in pixels.
    pub max_mip_dimension: u32,
    /// How far the glow spreads across and up; 1 and 1 round.
    pub scale: [f32; 2],
}

/// Gives a camera the bloom `bloom` says, in HDR, or takes its bloom away for none; nothing is
/// written where it has that bloom already, so a game may ask every frame.
///
/// # Errors
///
/// [`AbyssError::InvalidCameraEffect`] for an entity that is no camera, a strength, a boost or a
/// threshold below nothing, a high pass or a softness outside 0 to 1, a composite there is none of,
/// a largest picture of no pixels, a spread of nothing, or a number that is not one.
pub fn set_bloom(
    world: &mut World,
    camera: Entity,
    bloom: Option<&CameraBloom>,
) -> AbyssResult<()> {
    if crate::render::projection_of(world, camera).is_err() {
        return Err(no_camera(camera));
    }

    let Some(bloom) = bloom else {
        world.entity_mut(camera).remove::<Bloom>();
        return Ok(());
    };

    let numbers = [
        bloom.intensity,
        bloom.low_frequency_boost,
        bloom.low_frequency_boost_curvature,
        bloom.high_pass_frequency,
        bloom.threshold,
        bloom.threshold_softness,
        bloom.scale[0],
        bloom.scale[1],
    ];
    let why = if !numbers.iter().all(|number| number.is_finite()) {
        Some("a number that is not one".to_owned())
    } else if bloom.intensity < 0.0 || bloom.low_frequency_boost < 0.0 || bloom.threshold < 0.0 {
        Some("a bloom's intensity, boost and threshold are nothing or more".to_owned())
    } else if !(0.0..=1.0).contains(&bloom.high_pass_frequency)
        || !(0.0..=1.0).contains(&bloom.threshold_softness)
    {
        Some("a bloom's high pass and softness are from 0 to 1".to_owned())
    } else if bloom.composite > BLOOM_ADDITIVE {
        Some(format!("{} is no composite: 0 energy-conserving, 1 additive", bloom.composite))
    } else if bloom.max_mip_dimension == 0 {
        Some("a bloom's largest picture is a pixel or more".to_owned())
    } else if bloom.scale[0] <= 0.0 || bloom.scale[1] <= 0.0 {
        Some("a bloom spreads more than nothing each way".to_owned())
    } else {
        None
    };
    if let Some(why) = why {
        return Err(AbyssError::InvalidCameraEffect(why));
    }

    let wanted = Bloom {
        intensity: bloom.intensity,
        low_frequency_boost: bloom.low_frequency_boost,
        low_frequency_boost_curvature: bloom.low_frequency_boost_curvature,
        high_pass_frequency: bloom.high_pass_frequency,
        prefilter: BloomPrefilter {
            threshold: bloom.threshold,
            threshold_softness: bloom.threshold_softness,
        },
        composite_mode: if bloom.composite == BLOOM_ADDITIVE {
            BloomCompositeMode::Additive
        } else {
            BloomCompositeMode::EnergyConserving
        },
        max_mip_dimension: bloom.max_mip_dimension,
        scale: Vec2::from(bloom.scale),
    };

    let mut entity = world.entity_mut(camera);
    match entity.get_mut::<Bloom>() {
        Some(now) if bloom_as(&now) == *bloom => {}
        Some(mut now) => *now = wanted,
        None => {
            entity.insert(wanted);
        }
    }

    Ok(())
}

/// A camera's bloom, as [`set_bloom`] takes it; none where it has none.
///
/// # Errors
///
/// [`AbyssError::InvalidCameraEffect`] for an entity that is no camera.
pub fn bloom_of(world: &World, camera: Entity) -> AbyssResult<Option<CameraBloom>> {
    if crate::render::projection_of(world, camera).is_err() {
        return Err(no_camera(camera));
    }

    Ok(world.get::<Bloom>(camera).map(bloom_as))
}

fn bloom_as(bloom: &Bloom) -> CameraBloom {
    CameraBloom {
        intensity: bloom.intensity,
        low_frequency_boost: bloom.low_frequency_boost,
        low_frequency_boost_curvature: bloom.low_frequency_boost_curvature,
        high_pass_frequency: bloom.high_pass_frequency,
        threshold: bloom.prefilter.threshold,
        threshold_softness: bloom.prefilter.threshold_softness,
        composite: match bloom.composite_mode {
            BloomCompositeMode::EnergyConserving => BLOOM_ENERGY_CONSERVING,
            BloomCompositeMode::Additive => BLOOM_ADDITIVE,
        },
        max_mip_dimension: bloom.max_mip_dimension,
        scale: bloom.scale.to_array(),
    }
}

/// [`DepthOfFieldMode::Gaussian`] across the boundary.
pub const DEPTH_OF_FIELD_GAUSSIAN: u32 = 0;
/// [`DepthOfFieldMode::Bokeh`] across the boundary.
pub const DEPTH_OF_FIELD_BOKEH: u32 = 1;

/// A camera's depth of field as a game gives it: Bevy's `DepthOfField`, field for field.
/// `#[repr(C)]`, 24 bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct CameraDepthOfField {
    /// [`DEPTH_OF_FIELD_GAUSSIAN`], a plain blur, or [`DEPTH_OF_FIELD_BOKEH`], a lens's.
    pub mode: u32,
    /// How far away what is sharp is, in meters.
    pub focal_distance: f32,
    /// The height of the camera's sensor, in meters, which with the field of view makes its focal
    /// length: 0.01866 is Bevy's, a film camera's.
    pub sensor_height: f32,
    /// The lens's f-number: the lower, the less is sharp.
    pub aperture_f_stops: f32,
    /// The widest a blur is, in pixels.
    pub max_circle_of_confusion_diameter: f32,
    /// The farthest anything counts as, in meters: where the sky is, which is farther than anything.
    pub max_depth: f32,
}

/// Gives a camera the depth of field `depth` says, or takes it away for none; nothing is written
/// where it has that depth of field already, so a game may ask every frame - to keep in focus what
/// the player looks at, say.
///
/// # Errors
///
/// [`AbyssError::InvalidCameraEffect`] for an entity that is no camera, a mode there is none of, a
/// focal distance, sensor, f-number or farthest depth of nothing or less, a widest blur below
/// nothing, or a number that is not one but the farthest depth's infinity.
pub fn set_depth_of_field(
    world: &mut World,
    camera: Entity,
    depth: Option<&CameraDepthOfField>,
) -> AbyssResult<()> {
    if crate::render::projection_of(world, camera).is_err() {
        return Err(no_camera(camera));
    }

    let Some(depth) = depth else {
        world.entity_mut(camera).remove::<DepthOfField>();
        return Ok(());
    };

    let numbers = [
        depth.focal_distance,
        depth.sensor_height,
        depth.aperture_f_stops,
        depth.max_circle_of_confusion_diameter,
    ];
    let why = if !numbers.iter().all(|number| number.is_finite()) || depth.max_depth.is_nan() {
        Some("a number that is not one".to_owned())
    } else if depth.mode > DEPTH_OF_FIELD_BOKEH {
        Some(format!("{} is no depth of field: 0 Gaussian, 1 bokeh", depth.mode))
    } else if depth.focal_distance <= 0.0
        || depth.sensor_height <= 0.0
        || depth.aperture_f_stops <= 0.0
        || depth.max_depth <= 0.0
    {
        Some(
            "a depth of field's focal distance, sensor, f-number and depth are more than nothing"
                .to_owned(),
        )
    } else if depth.max_circle_of_confusion_diameter < 0.0 {
        Some("a depth of field's widest blur is nothing or more".to_owned())
    } else {
        None
    };
    if let Some(why) = why {
        return Err(AbyssError::InvalidCameraEffect(why));
    }

    let wanted = DepthOfField {
        mode: if depth.mode == DEPTH_OF_FIELD_BOKEH {
            DepthOfFieldMode::Bokeh
        } else {
            DepthOfFieldMode::Gaussian
        },
        focal_distance: depth.focal_distance,
        sensor_height: depth.sensor_height,
        aperture_f_stops: depth.aperture_f_stops,
        max_circle_of_confusion_diameter: depth.max_circle_of_confusion_diameter,
        max_depth: depth.max_depth,
    };

    let mut entity = world.entity_mut(camera);
    match entity.get_mut::<DepthOfField>() {
        Some(now) if depth_of_field_as(&now) == *depth => {}
        Some(mut now) => *now = wanted,
        None => {
            entity.insert(wanted);
        }
    }

    Ok(())
}

/// A camera's depth of field, as [`set_depth_of_field`] takes it; none where it has none.
///
/// # Errors
///
/// [`AbyssError::InvalidCameraEffect`] for an entity that is no camera.
pub fn depth_of_field_of(world: &World, camera: Entity) -> AbyssResult<Option<CameraDepthOfField>> {
    if crate::render::projection_of(world, camera).is_err() {
        return Err(no_camera(camera));
    }

    Ok(world.get::<DepthOfField>(camera).map(depth_of_field_as))
}

fn depth_of_field_as(depth: &DepthOfField) -> CameraDepthOfField {
    CameraDepthOfField {
        mode: match depth.mode {
            DepthOfFieldMode::Gaussian => DEPTH_OF_FIELD_GAUSSIAN,
            DepthOfFieldMode::Bokeh => DEPTH_OF_FIELD_BOKEH,
        },
        focal_distance: depth.focal_distance,
        sensor_height: depth.sensor_height,
        aperture_f_stops: depth.aperture_f_stops,
        max_circle_of_confusion_diameter: depth.max_circle_of_confusion_diameter,
        max_depth: depth.max_depth,
    }
}

fn no_camera(camera: Entity) -> AbyssError {
    AbyssError::InvalidCameraEffect(format!("entity {} is no camera", camera.to_bits()))
}

#[cfg(test)]
mod tests;
