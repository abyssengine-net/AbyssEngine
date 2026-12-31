//! A camera's clouds: told and read back as a game gives them, nothing written where they are so
//! already, refused where they cannot be drawn, their textures kept by their files; what their
//! shaders are given - the band, the wind within one repeat, the sun the brightest light, where
//! each frame's march starts and which texels it marches, the projection last frame's clouds are
//! looked for through, how dark their shadow is as the sun stands and where it lies - the shaders
//! themselves, composed for every way they are drawn, and what the gather keeps.

use bevy_asset::{Assets, Handle};
use bevy_camera::Camera3d;
use bevy_color::{Color, LinearRgba};
use bevy_ecs::change_detection::DetectChanges;
use bevy_ecs::entity::Entity;
use bevy_image::Image;
use bevy_math::{Quat, Vec2, Vec3, Vec4};
use bevy_transform::components::Transform;

use super::{
    Around, CameraClouds, CloudQuality, Clouds, DETAIL_CHOICE, EXTINCTION, SHAPE_CHOICE,
    WEATHER_CHOICE, WORLD_RADIUS, clouds_of, drifted, set_clouds, sun_of, worked,
};
use crate::error::AbyssError;
use crate::import::{ImportSettings, ImportShape};
use crate::moon::Moon;
use crate::sky::lights::{Body, SeenLight};
use crate::sun::Sun;
use crate::world::{AbyssWorld, WorldSetup};

fn world() -> AbyssWorld {
    AbyssWorld::with(&WorldSetup::assets(None)).unwrap()
}

fn camera(world: &mut AbyssWorld) -> Entity {
    world.bevy_world_mut().spawn(Camera3d::default()).id()
}

/// A morning's clouds, low and flat, blown east.
fn morning() -> CameraClouds {
    CameraClouds {
        coverage: 0.3,
        density: 0.8,
        cloud_type: 0.2,
        bottom: 1200.0,
        top: 2500.0,
        wind: [12.0, 0.0],
        shape_size: 8000.0,
        detail_size: 600.0,
        erosion: 0.5,
        weather_size: 30000.0,
        color: [1.0, 0.95, 0.9, 1.0],
        silver_lining: 0.4,
        shadow_strength: 0.35,
        fade_distance: 35000.0,
        quality: CloudQuality::High as u32,
    }
}

/// The layout C# mirrors, `CameraClouds` in `Abyss.Core/Clouds.cs`: 76 bytes of 4-byte numbers.
#[test]
fn a_cameras_clouds_are_laid_out_as_csharp_reads_them() {
    assert_eq!(std::mem::size_of::<CameraClouds>(), 76);
    assert_eq!(std::mem::align_of::<CameraClouds>(), 4);
    assert_eq!(std::mem::offset_of!(CameraClouds, wind), 20);
    assert_eq!(std::mem::offset_of!(CameraClouds, color), 44);
    assert_eq!(std::mem::offset_of!(CameraClouds, shadow_strength), 64);
    assert_eq!(std::mem::offset_of!(CameraClouds, quality), 72);
}

/// A camera starts with no clouds; told some it has them, read back as told; told them again
/// nothing is written; told others it keeps the textures it has; and taken away, it has none.
#[test]
fn a_camera_has_the_clouds_it_is_told() {
    const OWN: Handle<Image> = bevy_asset::uuid_handle!("5f0c6a2e-1b7d-4e93-a8c4-2d6e9f1b3a57");
    let mut world = world();
    let camera = camera(&mut world);
    let bevy = world.bevy_world_mut();
    assert_eq!(clouds_of(bevy, camera).unwrap(), None);

    set_clouds(bevy, camera, Some(&morning())).unwrap();
    assert_eq!(clouds_of(bevy, camera).unwrap(), Some(morning()));
    let clouds = bevy.get::<Clouds>(camera).unwrap();
    assert_eq!(clouds.quality, CloudQuality::High);
    assert_eq!(clouds.wind, Vec2::new(12.0, 0.0));
    assert_eq!(clouds.color, Color::srgb(1.0, 0.95, 0.9));

    bevy.get_mut::<Clouds>(camera).unwrap().weather_texture = OWN;
    let told = bevy.entity(camera).get_ref::<Clouds>().unwrap().last_changed();
    bevy.increment_change_tick();
    set_clouds(bevy, camera, Some(&morning())).unwrap();
    assert_eq!(bevy.entity(camera).get_ref::<Clouds>().unwrap().last_changed(), told, "told again");

    let overcast = CameraClouds { coverage: 0.9, ..morning() };
    set_clouds(bevy, camera, Some(&overcast)).unwrap();
    assert_eq!(clouds_of(bevy, camera).unwrap(), Some(overcast));
    assert_eq!(bevy.get::<Clouds>(camera).unwrap().weather_texture, OWN, "its texture kept");

    set_clouds(bevy, camera, None).unwrap();
    assert_eq!(clouds_of(bevy, camera).unwrap(), None);
    assert!(bevy.get::<Clouds>(camera).is_none());
}

/// Clouds with a share outside 0 to 1, a density or size not above 0, a band upside down, below
/// the world's zero or out of reach, a quality that names none, or a number that is not one are
/// refused, and the clouds left as they were; and an entity that is no camera has none and is
/// given none.
#[test]
fn clouds_that_cannot_be_drawn_are_refused() {
    let mut world = world();
    let camera = camera(&mut world);
    let bevy = world.bevy_world_mut();
    set_clouds(bevy, camera, Some(&morning())).unwrap();

    let refused = [
        CameraClouds { coverage: 1.5, ..morning() },
        CameraClouds { cloud_type: -0.1, ..morning() },
        CameraClouds { erosion: 2.0, ..morning() },
        CameraClouds { silver_lining: -1.0, ..morning() },
        CameraClouds { shadow_strength: 1.2, ..morning() },
        CameraClouds { shadow_strength: -0.1, ..morning() },
        CameraClouds { density: 0.0, ..morning() },
        CameraClouds { shape_size: -5.0, ..morning() },
        CameraClouds { detail_size: 0.0, ..morning() },
        CameraClouds { weather_size: 0.0, ..morning() },
        CameraClouds { fade_distance: 0.0, ..morning() },
        CameraClouds { bottom: 3000.0, top: 2000.0, ..morning() },
        CameraClouds { bottom: 2000.0, top: 2000.0, ..morning() },
        CameraClouds { bottom: -10.0, ..morning() },
        CameraClouds { top: 200_000.0, ..morning() },
        CameraClouds { quality: 3, ..morning() },
        CameraClouds { wind: [f32::NAN, 0.0], ..morning() },
        CameraClouds { color: [1.0, f32::INFINITY, 1.0, 1.0], ..morning() },
        CameraClouds { coverage: f32::NAN, ..morning() },
    ];
    for clouds in refused {
        let result = set_clouds(bevy, camera, Some(&clouds));
        assert!(matches!(result, Err(AbyssError::InvalidClouds(_))), "{clouds:?}: {result:?}");
    }
    assert_eq!(clouds_of(bevy, camera).unwrap(), Some(morning()), "left as they were");

    let plain = bevy.spawn(Transform::default()).id();
    assert!(matches!(clouds_of(bevy, plain), Err(AbyssError::InvalidClouds(_))));
    assert!(matches!(set_clouds(bevy, plain, Some(&morning())), Err(AbyssError::InvalidClouds(_))));
    assert!(bevy.get::<Clouds>(plain).is_none());
}

/// The inspector's Add Component offers clouds, and ones put on start as fair weather, drawn at
/// Medium with the engine's own noise.
#[test]
fn clouds_are_offered_and_start_as_fair_weather() {
    let mut world = world();
    assert!(world.addable_components().unwrap().iter().any(|(name, _)| name == "Clouds"));

    let camera = camera(&mut world);
    let clouds = world.component_by_name("Clouds").unwrap();
    assert!(world.add_component(camera.to_bits(), clouds).unwrap());
    let added = world.bevy_world().get::<Clouds>(camera).unwrap();
    assert_eq!(added, &Clouds::default());
    assert_eq!(added.quality, CloudQuality::Medium);
    assert_eq!(added.shape_texture, Handle::default());
    assert!(added.bottom < added.top);
}

/// The wind carries each noise within one repeat however long the game has run, a month's worth of
/// seconds as exactly as the first: a second more moves it by the wind over the repeat.
#[test]
fn the_wind_carries_the_noise_within_one_repeat() {
    let wind = Vec2::new(8.0, -3.0);
    let month = 30.0 * 24.0 * 3600.0;
    for seconds in [0.0, 1.0, 12.5, month, month + 1.0] {
        let moved = drifted(wind, seconds, 9000.0);
        assert!(
            (0.0..1.0).contains(&moved.x) && (0.0..1.0).contains(&moved.y),
            "{seconds}: {moved}"
        );
    }
    let step = |seconds: f64| {
        let now = drifted(wind, seconds, 9000.0);
        let next = drifted(wind, seconds + 1.0, 9000.0);
        ((next - now) + Vec2::ONE).fract_gl()
    };
    let expected = (wind / 9000.0 + Vec2::ONE).fract_gl();
    for seconds in [0.0, month] {
        assert!(
            (step(seconds) - expected).abs().max_element() < 1e-5,
            "{seconds}: {}",
            step(seconds)
        );
    }
}

/// What the shaders are given: the band over a world the Earth's size, coverage and the density's
/// extinction, one over each size, the sun toward it and its light, marked where it goes through
/// the air by its disk's width, the light around them in linear light, the color with its silver
/// lining, the quality's steps, and the shadow's strength, texels and steps; with no sun, none.
#[test]
fn the_shaders_are_given_the_band_the_sun_and_the_light_around() {
    let clouds = Clouds { density: 2.0, silver_lining: 0.3, ..Clouds::default() };
    let around =
        Around { top: LinearRgba::rgb(0.1, 0.2, 0.6), bottom: LinearRgba::rgb(0.5, 0.5, 0.6) };
    let sun = (Vec3::new(0.0, 2.0, 0.0), Vec3::new(3.0, 2.0, 1.0), None);
    let given = worked(&clouds, 0.0, Some(sun), around);

    assert_eq!(given.band, Vec4::new(1500.0, 4000.0, WORLD_RADIUS, 40000.0));
    assert_eq!(given.shape, Vec4::new(0.45, 2.0 * EXTINCTION, 0.75, 0.45));
    assert!(
        (given.scale.x - 1.0 / 9000.0).abs() < 1e-9
            && (given.scale.z - 1.0 / 40000.0).abs() < 1e-10
    );
    assert_eq!(given.toward, Vec4::new(0.0, 1.0, 0.0, 1.0), "toward the sun, there being one");
    assert_eq!(given.sun, Vec4::new(3.0, 2.0, 1.0, 0.0));
    assert_eq!(given.ambient_top, Vec4::new(0.1, 0.2, 0.6, 1.0));
    assert_eq!(given.ambient_bottom, Vec4::new(0.5, 0.5, 0.6, 1.0));
    assert_eq!(given.color, Vec4::new(1.0, 1.0, 1.0, 0.3));
    assert_eq!(given.steps, CloudQuality::Medium.steps());
    assert_eq!(given.shadow, (0.6, 512, 24), "Shadow Strength, and Medium's texels and steps");
    assert_eq!(given.shape_offset, Vec4::ZERO, "nothing moved at the start");
    let aired = worked(&clouds, 0.0, Some((sun.0, sun.1, Some(0.02))), around);
    assert_eq!(aired.sun, Vec4::new(3.0, 2.0, 1.0, 0.02), "its light through the air, so wide");

    let dark = worked(&clouds, 0.0, None, around);
    assert_eq!(dark.toward.w, 0.0, "no sun");
    assert_eq!(dark.sun, Vec4::ZERO);
}

/// The clouds' sun is the key light seen from their band, given with its light before the air,
/// exposed, and its disk's width where that goes through the air, a sun's or a moon's, no narrower
/// than the real sun; none for none.
#[test]
fn the_clouds_are_lit_by_the_key_light() {
    let light = |body: Body| SeenLight {
        toward: Vec3::Y,
        turn: Quat::IDENTITY,
        body,
        source: Vec3::new(8.0, 7.0, 6.0),
        air: Vec3::splat(0.5),
    };
    let wide = Some(crate::sun::disk_radius(&Sun::default()));
    let sun = light(Body::Sun(Sun::default()));
    assert_eq!(
        sun_of(Some(&sun)),
        Some((Vec3::Y, Vec3::new(8.0, 7.0, 6.0), wide)),
        "before the air"
    );
    let dot = light(Body::Sun(Sun { disk_size: 0.0, ..Sun::default() }));
    assert_eq!(sun_of(Some(&dot)).unwrap().2, Some(crate::air::SUN_RADIUS), "drawn as no disk");
    let moon = light(Body::Moon(Moon { disk_size: 2.0, ..Moon::default() }));
    assert_eq!(sun_of(Some(&moon)).unwrap().2, Some(1f32.to_radians()));
    let airless = light(Body::Moon(Moon { through_the_air: false, ..Moon::default() }));
    assert_eq!(sun_of(Some(&airless)).unwrap().2, None, "a moon not through the air");
    assert_eq!(sun_of(Some(&light(Body::Plain))).unwrap().2, None);
    assert_eq!(sun_of(None), None);
}

/// A camera's clouds keep each of their textures by its file, as a sprite keeps its image: the
/// shape's read as the 3D texture it is imported as, the weather's as a flat image, written by its
/// file and read back on other clouds; none takes one away, and one of the engine's shapes is
/// refused.
#[test]
fn the_clouds_textures_are_kept_by_their_files() {
    const NOISE: &str = "clouds/billows.png";
    const WEATHER: &str = "clouds/weather.png";
    let root = std::env::temp_dir().join("abyss-clouds-textures-kept");
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets/clouds")).unwrap();
    let assets = root.join("assets");
    for file in [NOISE, WEATHER] {
        image::RgbaImage::from_fn(8, 8, |x, y| {
            image::Rgba([(x * 30) as u8, (y * 30) as u8, 0, 255])
        })
        .save(assets.join(file))
        .unwrap();
    }
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    let settings = ImportSettings {
        shape: ImportShape::Volume as u32,
        columns: 2,
        rows: 2,
        ..Default::default()
    };
    let artifact = root.join("cache/billows.ktx2");
    crate::texture::import(&assets.join(NOISE), &settings, &artifact).unwrap();
    world.use_imported(NOISE, &artifact, settings).unwrap();

    let component = world.component_by_name("Clouds").unwrap();
    let offered = world.component_choices(component).unwrap();
    for path in [SHAPE_CHOICE, DETAIL_CHOICE, WEATHER_CHOICE] {
        assert!(offered.iter().any(|choice| choice.path == path), "{path} offered");
    }

    let camera = camera(&mut world);
    world.bevy_world_mut().entity_mut(camera).insert(Clouds::default());
    for (path, file) in [(SHAPE_CHOICE, NOISE), (WEATHER_CHOICE, WEATHER)] {
        let named = format!(r#"{{"image":"{file}"}}"#);
        world.write_choice(camera.to_bits(), component, path, &named).unwrap();
    }
    let held =
        |world: &AbyssWorld, entity| world.bevy_world().get::<Clouds>(entity).unwrap().clone();
    let clouds = held(&world, camera);
    let images = world.bevy_world().resource::<Assets<Image>>();
    assert!(crate::texture::is_volume(images.get(&clouds.shape_texture).unwrap()), "a 3D texture");
    // Loaded as a flat image, which arrives later, where a 3D texture is read whole at once.
    assert_ne!(clouds.weather_texture, Handle::default(), "given its weather");
    assert_eq!(clouds.detail_texture, Handle::default(), "the engine's own");

    let choices = world.read_choices(camera.to_bits(), component).unwrap();
    let written = |path: &str| -> serde_json::Value {
        let (_, json) = choices.iter().find(|(named, _)| named == path).unwrap();
        serde_json::from_str(json).unwrap()
    };
    assert_eq!(written(SHAPE_CHOICE)["image"], NOISE);
    assert_eq!(written(WEATHER_CHOICE)["image"], WEATHER);
    assert_eq!(written(DETAIL_CHOICE), serde_json::Value::Null);

    let other = world.bevy_world_mut().spawn((Camera3d::default(), Clouds::default())).id();
    for (path, json) in &choices {
        if [SHAPE_CHOICE, DETAIL_CHOICE, WEATHER_CHOICE].contains(&path.as_str()) {
            world.write_choice(other.to_bits(), component, path, json).unwrap();
        }
    }
    assert_eq!(held(&world, other), clouds, "read back on other clouds");
    world.write_choice(other.to_bits(), component, SHAPE_CHOICE, "null").unwrap();
    assert_eq!(held(&world, other).shape_texture, Handle::default());
    match world.write_choice(other.to_bits(), component, DETAIL_CHOICE, r#"{"shape":"Circle"}"#) {
        Err(AbyssError::InvalidChoice(why)) => assert!(why.contains("texture"), "{why}"),
        other => panic!("refused, not {other:?}"),
    }
}

/// The clouds' shaders by their modules' names, and stand-ins for what they read of Bevy's.
#[cfg(feature = "clouds")]
fn clouds_modules() -> Vec<(wesl::syntax::ModulePath, &'static str)> {
    use super::draw::{
        BLEND_SOURCE, COMMON_SOURCE, DENSITY_SOURCE, GATHER_SOURCE, MARCH_SOURCE, NOISE_SOURCE,
        SCENE_SOURCE, SHADE_SOURCE, SHADING_SOURCE, SHADOW_SOURCE,
    };
    use crate::shading::composed::module;

    vec![
        (
            module("bevy_render", &["view"]),
            "struct ColorGrading { exposure: f32, gamma: f32 }
            struct View {
                clip_from_world: mat4x4<f32>,
                world_from_clip: mat4x4<f32>,
                clip_from_view: mat4x4<f32>,
                view_from_clip: mat4x4<f32>,
                world_from_view: mat4x4<f32>,
                world_position: vec3<f32>,
                exposure: f32,
                viewport: vec4<f32>,
                color_grading: ColorGrading,
            }",
        ),
        (
            module("bevy_render", &["maths"]),
            "fn powsafe(color: vec3<f32>, power: f32) -> vec3<f32> { return pow(abs(color), vec3<f32>(power)) * sign(color); }",
        ),
        (
            module("bevy_core_pipeline", &["tonemapping"]),
            "import bevy_render::view::ColorGrading;
            fn tone_mapping(in: vec4<f32>, grading: ColorGrading) -> vec4<f32> { return in * grading.exposure; }
            fn screen_space_dither(at: vec2<f32>) -> vec3<f32> { return vec3<f32>(at.x * 0.0); }",
        ),
        (module("abyss_core", &["clouds"]), COMMON_SOURCE),
        (module("abyss_core", &["clouds_march"]), MARCH_SOURCE),
        (module("abyss_core", &["clouds_gather"]), GATHER_SOURCE),
        (module("abyss_core", &["clouds_blend"]), BLEND_SOURCE),
        (module("abyss_core", &["clouds_noise"]), NOISE_SOURCE),
        (module("abyss_core", &["clouds_density"]), DENSITY_SOURCE),
        (module("abyss_core", &["clouds_shadow"]), SHADOW_SOURCE),
        (module("abyss_core", &["clouds_shading"]), SHADING_SOURCE),
        (module("abyss_core", &["clouds_shade"]), SHADE_SOURCE),
        (module("abyss_core", &["clouds_scene"]), SCENE_SOURCE),
        (module("abyss_core", &["air"]), crate::air::SHADER_SOURCE),
    ]
}

/// The clouds' shaders compose for every way they are drawn - the march, the gather and the blend
/// reading no depth, one sample's or a multisampled texture's, the blend mapping colors or not and
/// shading by the shadow for one sample, the shade for a multisampled camera, the shadow - and the
/// noise for both its textures, and are WGSL naga takes, given what they read of Bevy's in place of
/// Bevy's own.
#[cfg(feature = "clouds")]
#[test]
fn the_clouds_shaders_are_valid() {
    use crate::shading::composed::{composed, module, valid};

    let modules = clouds_modules();
    let shader = |name: &str, flags: &[&str]| -> Vec<String> {
        let source = composed(&module("abyss_core", &[name]), &modules, flags, "");
        valid(&source, &format!("{name} {flags:?}"))
    };

    assert_eq!(shader("clouds", &[]), ["vertex"]);
    for depth in [&[][..], &["DEPTH_SINGLE"], &["DEPTH_MULTISAMPLED"], &["DEPTH_SINGLE", "SHADED"]]
    {
        if !depth.contains(&"SHADED") {
            assert_eq!(shader("clouds_march", depth), ["fragment"]);
            assert_eq!(shader("clouds_gather", depth), ["fragment"]);
        }
        for mapped in [&[][..], &["TONEMAP_IN_SHADER"], &["TONEMAP_IN_SHADER", "DEBAND_DITHER"]] {
            let flags: Vec<&str> = depth.iter().chain(mapped).copied().collect();
            assert_eq!(shader("clouds_blend", &flags), ["fragment"]);
        }
    }
    assert_eq!(shader("clouds_shade", &["DEPTH_MULTISAMPLED"]), ["fragment"]);
    assert_eq!(shader("clouds_shadow", &[]), ["fragment"]);
    assert_eq!(shader("clouds_noise", &[]), ["vertex", "fragment"]);
    assert_eq!(shader("clouds_noise", &["SHAPE"]), ["vertex", "fragment"]);
}

/// The gather keeps three numbers as 32-bit floats: how far away the clouds are times how much of
/// what is behind they hide, in meters, how far each ray went, and that share; and the march and
/// the gather write every channel their targets keep. The blend tests the clouds' distance only
/// where the share says some were found: a distance gathered alone, mixed over the frames from
/// texels that found clouds in front of a far object and texels that found none, flickers over it
/// as a checker.
#[cfg(feature = "clouds")]
#[test]
fn the_gather_keeps_how_much_the_clouds_hide_beside_their_distance() {
    use super::draw::{DISTANCE_FORMAT, GATHERED_DISTANCE_FORMAT, LIGHT_FORMAT};
    use crate::shading::composed::{composed, module};

    let modules = clouds_modules();
    for (name, targets) in [
        ("clouds_march", [LIGHT_FORMAT, DISTANCE_FORMAT]),
        ("clouds_gather", [LIGHT_FORMAT, GATHERED_DISTANCE_FORMAT]),
    ] {
        let source = composed(&module("abyss_core", &[name]), &modules, &[], "");
        let shader = naga::front::wgsl::parse_str(&source).expect(name);
        let fragment = shader.entry_points.iter().find(|point| point.name == "fragment");
        let written = fragment.and_then(|point| point.function.result.as_ref()).expect(name);
        let naga::TypeInner::Struct { members, .. } = &shader.types[written.ty].inner else {
            panic!("{name} writes its targets as a struct");
        };
        for (location, format) in (0u32..).zip(targets) {
            let member = members
                .iter()
                .find(|member| match member.binding {
                    Some(naga::Binding::Location { location: at, .. }) => at == location,
                    _ => false,
                })
                .unwrap_or_else(|| panic!("{name} writes target {location}"));
            let channels = match shader.types[member.ty].inner {
                naga::TypeInner::Vector { size, .. } => size as u32,
                naga::TypeInner::Scalar(_) => 1,
                ref other => panic!("{name} writes {other:?} to target {location}"),
            };
            assert!(channels >= u32::from(format.components()), "{name} target {location}");
        }
    }
    assert!(GATHERED_DISTANCE_FORMAT.components() >= 3, "{GATHERED_DISTANCE_FORMAT:?}");
    for format in [DISTANCE_FORMAT, GATHERED_DISTANCE_FORMAT] {
        assert_eq!(format.block_copy_size(None), Some(4 * u32::from(format.components())));
    }
}

/// Each frame's march starts the golden ratio's fraction further along its step, so any frames in
/// a row a texel is gathered from start spread evenly over it - no gap between them wider than
/// twice an even share - from the first frame to where the frame's number wraps. Numbers drawn
/// afresh each frame leave gaps several shares wide, which the frames gathered show as flicker.
#[cfg(feature = "clouds")]
#[test]
fn each_frame_starts_the_march_where_the_frames_before_left_a_gap() {
    use super::draw::march_start;

    for first in [0u32, 1, 7, 1000, 123_456, u32::MAX - 70] {
        for count in 2..=64u32 {
            let mut starts: Vec<f32> = (0..count).map(|i| march_start(first + i)).collect();
            assert!(starts.iter().all(|start| (0.0..1.0).contains(start)), "{starts:?}");
            starts.sort_by(f32::total_cmp);
            let widest = starts
                .windows(2)
                .map(|pair| pair[1] - pair[0])
                .fold(starts[0] + 1.0 - starts[count as usize - 1], f32::max);
            assert!(
                widest * count as f32 <= 2.0,
                "{count} frames from {first} leave a gap of {widest}"
            );
        }
    }
}

/// The march works out each texel of a block once in as many frames as the block has texels, from
/// any frame on and across the frame's number wrapping, and every texel each frame where its
/// blocks are one texel. Two by two, the first two frames march one corner and the one across from
/// it, as a Bayer matrix orders them, so what a few frames found is spread over the block.
#[cfg(feature = "clouds")]
#[test]
fn the_march_works_out_each_texel_of_a_block_in_turn() {
    use super::draw::turn_of;
    use bevy_math::UVec2;

    for quality in [CloudQuality::Low, CloudQuality::Medium, CloudQuality::High] {
        let side = quality.interleave();
        let turns = side * side;
        for first in [0u32, 1, 2, 3, 1000, u32::MAX - 1, u32::MAX] {
            let mut marched: Vec<UVec2> =
                (0..turns).map(|i| turn_of(first.wrapping_add(i), side)).collect();
            assert!(marched.iter().all(|turn| turn.x < side && turn.y < side), "{marched:?}");
            marched.sort_by_key(|turn| (turn.x, turn.y));
            marched.dedup();
            assert_eq!(marched.len(), turns as usize, "{quality:?} from {first}");
        }
    }
    assert_eq!(CloudQuality::Low.interleave(), 2);
    assert_eq!(turn_of(0, 2), UVec2::ZERO);
    assert_eq!(turn_of(1, 2), UVec2::ONE);
    assert_eq!(turn_of(4, 2), UVec2::ZERO);
}

/// A texel with nothing gathered before it takes the texels marched around it where the march
/// works out a block in turn, as the rest of its block does: its own march alone, noisier than
/// their average, stood out of them as a grid of dots over clouds coming into view. Where every
/// texel is marched each frame, it takes its own.
#[cfg(feature = "clouds")]
#[test]
fn clouds_coming_into_view_take_what_was_marched_around_them() {
    use super::draw::GATHER_SOURCE;

    let found = GATHER_SOURCE.split("fn found(").nth(1).expect("the gather's found");
    let body = &found[..found.find("\n}").expect("its end")];
    let own = body.find("return marched_at(marching);").expect("a texel's own march");
    assert!(body[..own].contains("if (own && clouds.turn.z < 1.5) {"), "{body}");
    assert!(body[own..].contains("return marched_around(marching);"), "{body}");
}

/// Last frame's clouds are looked for through the projection they are drawn with: a perspective
/// camera's own, and for an orthographic camera the perspective one of 90 degrees its clouds look
/// through, where a direction one up and `aspect` across is the view's corner. Through the
/// orthographic projection itself, a cloud kilometers away lands far off the view, and no frame
/// is gathered.
#[cfg(feature = "clouds")]
#[test]
fn clouds_are_looked_for_again_through_the_projection_they_are_drawn_with() {
    use bevy_math::proj;

    use super::draw::{cloud_projection, texels_per_radian};

    let perspective = proj::perspective_infinite_reverse(0.8, 1.5, 0.1);
    assert_eq!(cloud_projection(perspective, 1.5), perspective);

    let orthographic = proj::orthographic(-12.0, 12.0, -8.0, 8.0, 1000.0, 0.1);
    let projection = cloud_projection(orthographic, 1.5);
    for (ndc_x, ndc_y) in [(1.0f32, 1.0f32), (-0.5, 0.25), (0.0, 0.0)] {
        // `looking` in shaders/clouds.wesl: across by the aspect, up by one, forward by one.
        let ray = Vec3::new(ndc_x * 1.5, ndc_y, -1.0).normalize();
        let clip = projection * (ray * 4000.0).extend(1.0);
        let ndc = clip.truncate().truncate() / clip.w;
        assert!((ndc - Vec2::new(ndc_x, ndc_y)).length() < 1e-4, "{ndc} for {ndc_x}, {ndc_y}");
    }

    // A march 200 texels high spans the 90 degrees, the tangent's -1 to 1, at 100 a unit of
    // tangent: 100 a radian at the middle.
    assert!((texels_per_radian(projection, 200) - 100.0).abs() < 1e-3);
    // A 45-degree field of view is as many texels over less than half the angle.
    let narrow = proj::perspective_infinite_reverse(std::f32::consts::FRAC_PI_4, 1.5, 0.1);
    let expected = 100.0 / (std::f32::consts::FRAC_PI_8).tan();
    assert!((texels_per_radian(narrow, 200) - expected).abs() < 1e-2);
}

/// The shadow is as dark as Shadow Strength with the sun high, fades out as the sun sinks toward
/// the horizon, where each cloud's shadow would stretch for kilometers, and there is none with no
/// sun or one below the horizon.
#[cfg(feature = "clouds")]
#[test]
fn the_clouds_shadow_fades_as_the_sun_sinks() {
    use super::draw::{LOWEST_SHADOW_SUN, shadow_strength};

    let sun = |rise: f32| Vec3::new((1.0 - rise * rise).sqrt(), rise, 0.0).extend(1.0);
    assert_eq!(shadow_strength(0.6, sun(1.0)), 0.6);
    assert_eq!(shadow_strength(0.6, sun(0.5)), 0.6);
    assert_eq!(shadow_strength(0.6, sun(LOWEST_SHADOW_SUN)), 0.0);
    assert_eq!(shadow_strength(0.6, sun(-0.2)), 0.0, "below the horizon");
    let halfway = shadow_strength(0.6, sun(LOWEST_SHADOW_SUN + 0.05));
    assert!((halfway - 0.3).abs() < 1e-5, "{halfway}");
    // The shaders step the shadow no lower, from the one number they share.
    let lowest = format!("const LOWEST_SUN: f32 = {LOWEST_SHADOW_SUN:?};");
    assert!(super::draw::COMMON_SOURCE.contains(&lowest), "{lowest}");
    for source in [super::draw::SHADOW_SOURCE, super::draw::SHADING_SOURCE] {
        assert!(!source.contains("const LOWEST_SUN"), "a copy of its own");
    }
    let mut lower = 1.0;
    for step in (0..=100).rev() {
        let now = shadow_strength(1.0, sun(step as f32 / 100.0));
        assert!(now <= lower, "darker as the sun sinks, at {step}");
        lower = now;
    }

    assert_eq!(shadow_strength(0.6, Vec4::new(0.0, 1.0, 0.0, 0.0)), 0.0, "no sun");
    assert_eq!(shadow_strength(0.0, sun(1.0)), 0.0, "no Shadow Strength");
}

/// The shadow's middle is where the ray toward the sun from the ground under the camera leaves
/// the band's bottom - straight over the camera with the sun overhead, toward the sun with it low,
/// over the camera itself in or above the band - so the ground around the camera is in its middle
/// however the sun stands; and it is kept on whole texels, so it stays put as the camera moves
/// within one, and its texels stay on the same ground.
#[cfg(feature = "clouds")]
#[test]
fn the_clouds_shadow_lies_around_the_ground_the_camera_sees() {
    use super::draw::{LOWEST_SHADOW_SUN, SHADOW_REACH, shadow_middle};

    let texel = 2.0 * SHADOW_REACH / 512.0;
    let bottom = 1500.0;
    let high = Vec3::Y;
    let low = Vec3::new(1.0, 1.0, 0.0).normalize();
    let setting = Vec3::new(0.0, 0.01, -1.0).normalize();
    for (camera, toward, expected) in [
        (Vec3::new(100.0, 50.0, -200.0), high, Vec2::new(100.0, -200.0)),
        (Vec3::new(100.0, 50.0, -200.0), low, Vec2::new(100.0 + 1450.0, -200.0)),
        (Vec3::new(0.0, 0.0, 0.0), setting, Vec2::new(0.0, setting.z * 1500.0 / LOWEST_SHADOW_SUN)),
        (Vec3::new(-3000.0, 2500.0, 40.0), low, Vec2::new(-3000.0, 40.0)),
        (Vec3::new(-3000.0, 9000.0, 40.0), low, Vec2::new(-3000.0, 40.0)),
    ] {
        let middle = shadow_middle(camera, toward, bottom, texel);
        assert!(
            (middle - expected).abs().max_element() <= texel / 2.0 + 1e-3,
            "{middle} for a camera at {camera} toward {toward}, where {expected}"
        );
        let whole = middle / texel;
        assert!((whole - whole.round()).abs().max_element() < 1e-3, "{middle} on whole texels");
    }

    let camera = Vec3::new(1234.5, 80.0, 678.9);
    let kept = shadow_middle(camera, low, bottom, texel);
    let mut moves = 0;
    for step in 1..=200 {
        let moved = shadow_middle(camera + Vec3::X * step as f32, low, bottom, texel);
        let by = (moved - kept) / texel;
        assert!((by - by.round()).abs().max_element() < 1e-3, "moved by whole texels: {by}");
        moves += usize::from(
            moved != shadow_middle(camera + Vec3::X * (step - 1) as f32, low, bottom, texel),
        );
    }
    assert!((4..=6).contains(&moves), "200 meters is about five texels, moved {moves} times");
}
