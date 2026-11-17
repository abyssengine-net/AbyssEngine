//! A camera's bloom and depth of field: told and read back as a game gives them, bloom bringing HDR,
//! nothing written where they are so already, refused where Bevy's effect cannot draw them; and
//! every effect of Bevy's offered by Add Component is one the renderer installs.

use bevy_camera::{Camera3d, Hdr};
use bevy_ecs::change_detection::DetectChanges;
use bevy_ecs::entity::Entity;
use bevy_post_process::bloom::Bloom;
use bevy_post_process::dof::DepthOfField;
use bevy_transform::components::Transform;

use super::{
    BLOOM_ADDITIVE, BLOOM_ENERGY_CONSERVING, CameraBloom, CameraDepthOfField, DEPTH_OF_FIELD_BOKEH,
    DEPTH_OF_FIELD_GAUSSIAN, bloom_of, depth_of_field_of, set_bloom, set_depth_of_field,
};
use crate::error::AbyssError;
use crate::world::{AbyssWorld, WorldSetup};

fn world() -> AbyssWorld {
    AbyssWorld::with(&WorldSetup::assets(None)).unwrap()
}

fn camera(world: &mut AbyssWorld) -> Entity {
    world.bevy_world_mut().spawn(Camera3d::default()).id()
}

/// A glow over what is brighter than white alone, added.
fn glow() -> CameraBloom {
    CameraBloom {
        intensity: 0.2,
        low_frequency_boost: 0.7,
        low_frequency_boost_curvature: 0.95,
        high_pass_frequency: 1.0,
        threshold: 1.0,
        threshold_softness: 0.5,
        composite: BLOOM_ADDITIVE,
        max_mip_dimension: 512,
        scale: [1.0, 1.0],
    }
}

/// Focused on what is four meters away, bokeh, as far as the sky at 300.
fn focus() -> CameraDepthOfField {
    CameraDepthOfField {
        mode: DEPTH_OF_FIELD_BOKEH,
        focal_distance: 4.0,
        sensor_height: 0.01866,
        aperture_f_stops: 2.8,
        max_circle_of_confusion_diameter: 24.0,
        max_depth: 300.0,
    }
}

/// A camera starts with no bloom; told one it has it in HDR, read back as told; told it again
/// nothing is written; taken away it has none and is still in HDR.
#[test]
fn a_camera_blooms_as_it_is_told_in_hdr() {
    let mut world = world();
    let camera = camera(&mut world);
    let bevy = world.bevy_world_mut();
    assert_eq!(bloom_of(bevy, camera).unwrap(), None);
    assert!(bevy.get::<Hdr>(camera).is_none());

    set_bloom(bevy, camera, Some(&glow())).unwrap();
    assert_eq!(bloom_of(bevy, camera).unwrap(), Some(glow()));
    assert!(bevy.get::<Hdr>(camera).is_some(), "bloom brings HDR");
    let bloom = bevy.get::<Bloom>(camera).unwrap();
    assert_eq!((bloom.prefilter.threshold, bloom.prefilter.threshold_softness), (1.0, 0.5));

    let told = bevy.entity(camera).get_ref::<Bloom>().unwrap().last_changed();
    bevy.increment_change_tick();
    set_bloom(bevy, camera, Some(&glow())).unwrap();
    assert_eq!(bevy.entity(camera).get_ref::<Bloom>().unwrap().last_changed(), told);

    let natural = CameraBloom {
        intensity: 0.15,
        threshold: 0.0,
        threshold_softness: 0.0,
        composite: BLOOM_ENERGY_CONSERVING,
        scale: [4.0, 1.0],
        ..glow()
    };
    set_bloom(bevy, camera, Some(&natural)).unwrap();
    assert_eq!(bloom_of(bevy, camera).unwrap(), Some(natural));

    set_bloom(bevy, camera, None).unwrap();
    assert_eq!(bloom_of(bevy, camera).unwrap(), None);
    assert!(bevy.get::<Hdr>(camera).is_some(), "still in HDR");
}

/// A bloom of a strength, boost or threshold below nothing, a high pass or softness outside 0 to 1,
/// a composite there is none of, no pixels, no spread or a number that is not one is refused, the
/// bloom left as it was; and an entity that is no camera has none and is given none.
#[test]
fn a_bloom_that_cannot_be_drawn_is_refused() {
    let mut world = world();
    let camera = camera(&mut world);
    let bevy = world.bevy_world_mut();
    set_bloom(bevy, camera, Some(&glow())).unwrap();

    let refused = [
        CameraBloom { intensity: -0.1, ..glow() },
        CameraBloom { low_frequency_boost: -1.0, ..glow() },
        CameraBloom { threshold: -1.0, ..glow() },
        CameraBloom { high_pass_frequency: 1.5, ..glow() },
        CameraBloom { threshold_softness: -0.5, ..glow() },
        CameraBloom { composite: 2, ..glow() },
        CameraBloom { max_mip_dimension: 0, ..glow() },
        CameraBloom { scale: [0.0, 1.0], ..glow() },
        CameraBloom { intensity: f32::NAN, ..glow() },
    ];
    for bloom in refused {
        let result = set_bloom(bevy, camera, Some(&bloom));
        assert!(matches!(result, Err(AbyssError::InvalidCameraEffect(_))), "{bloom:?}: {result:?}");
    }
    assert_eq!(bloom_of(bevy, camera).unwrap(), Some(glow()), "left as it was");

    let plain = bevy.spawn(Transform::default()).id();
    assert!(matches!(bloom_of(bevy, plain), Err(AbyssError::InvalidCameraEffect(_))));
    assert!(matches!(
        set_bloom(bevy, plain, Some(&glow())),
        Err(AbyssError::InvalidCameraEffect(_))
    ));
    assert!(bevy.get::<Bloom>(plain).is_none());
}

/// A camera starts with no depth of field; told one it has it, read back as told, an infinite depth
/// among what it takes; told it again nothing is written; taken away it has none.
#[test]
fn a_camera_focuses_as_it_is_told() {
    let mut world = world();
    let camera = camera(&mut world);
    let bevy = world.bevy_world_mut();
    assert_eq!(depth_of_field_of(bevy, camera).unwrap(), None);

    set_depth_of_field(bevy, camera, Some(&focus())).unwrap();
    assert_eq!(depth_of_field_of(bevy, camera).unwrap(), Some(focus()));

    let told = bevy.entity(camera).get_ref::<DepthOfField>().unwrap().last_changed();
    bevy.increment_change_tick();
    set_depth_of_field(bevy, camera, Some(&focus())).unwrap();
    assert_eq!(bevy.entity(camera).get_ref::<DepthOfField>().unwrap().last_changed(), told);

    let endless =
        CameraDepthOfField { mode: DEPTH_OF_FIELD_GAUSSIAN, max_depth: f32::INFINITY, ..focus() };
    set_depth_of_field(bevy, camera, Some(&endless)).unwrap();
    assert_eq!(depth_of_field_of(bevy, camera).unwrap(), Some(endless));

    set_depth_of_field(bevy, camera, None).unwrap();
    assert_eq!(depth_of_field_of(bevy, camera).unwrap(), None);
    assert!(bevy.get::<DepthOfField>(camera).is_none());
}

/// A depth of field of a mode there is none of, a focal distance, sensor, f-number or depth of
/// nothing, a widest blur below nothing or a number that is not one is refused, left as it was; and
/// an entity that is no camera has none and is given none.
#[test]
fn a_depth_of_field_that_cannot_be_drawn_is_refused() {
    let mut world = world();
    let camera = camera(&mut world);
    let bevy = world.bevy_world_mut();
    set_depth_of_field(bevy, camera, Some(&focus())).unwrap();

    let refused = [
        CameraDepthOfField { mode: 2, ..focus() },
        CameraDepthOfField { focal_distance: 0.0, ..focus() },
        CameraDepthOfField { sensor_height: -0.01, ..focus() },
        CameraDepthOfField { aperture_f_stops: 0.0, ..focus() },
        CameraDepthOfField { max_depth: 0.0, ..focus() },
        CameraDepthOfField { max_circle_of_confusion_diameter: -1.0, ..focus() },
        CameraDepthOfField { focal_distance: f32::INFINITY, ..focus() },
        CameraDepthOfField { max_depth: f32::NAN, ..focus() },
    ];
    for depth in refused {
        let result = set_depth_of_field(bevy, camera, Some(&depth));
        assert!(matches!(result, Err(AbyssError::InvalidCameraEffect(_))), "{depth:?}: {result:?}");
    }
    assert_eq!(depth_of_field_of(bevy, camera).unwrap(), Some(focus()), "left as it was");

    let plain = bevy.spawn(Transform::default()).id();
    assert!(matches!(depth_of_field_of(bevy, plain), Err(AbyssError::InvalidCameraEffect(_))));
    assert!(matches!(
        set_depth_of_field(bevy, plain, Some(&focus())),
        Err(AbyssError::InvalidCameraEffect(_))
    ));
}

/// Every effect of Bevy's post-processing that Add Component offers is one the renderer installs:
/// the crate's plugin and its auto exposure, each an effect's plugin, are what installing it adds.
#[test]
fn every_effect_add_component_offers_is_installed() {
    use bevy_post_process::auto_exposure::AutoExposurePlugin;
    use bevy_post_process::bloom::BloomPlugin;
    use bevy_post_process::dof::DepthOfFieldPlugin;
    use bevy_post_process::effect_stack::EffectStackPlugin;
    use bevy_post_process::motion_blur::MotionBlurPlugin;

    let world = world();
    let offered: Vec<String> = world
        .addable_components()
        .unwrap()
        .into_iter()
        .filter(|(_, module)| module == "bevy_post_process")
        .map(|(name, _)| name)
        .collect();
    let mut expected =
        ["AutoExposure", "Bloom", "ChromaticAberration", "DepthOfField", "MotionBlur", "Vignette"];
    expected.sort_unstable();
    assert_eq!(offered, expected);

    let mut app = bevy_app::App::new();
    crate::render::enable_assets(&mut app, None);
    super::install_rendering(&mut app);
    assert!(app.is_plugin_added::<BloomPlugin>());
    assert!(app.is_plugin_added::<DepthOfFieldPlugin>());
    assert!(app.is_plugin_added::<MotionBlurPlugin>());
    assert!(app.is_plugin_added::<EffectStackPlugin>());
    assert!(app.is_plugin_added::<AutoExposurePlugin>());
}
