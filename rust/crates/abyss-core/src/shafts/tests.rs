//! Light shafts: drawn for the brightest sun with shafts a camera sees, where on its picture that
//! sun stands and how much is left of them as it leaves the view, how many texels they are worked
//! out over, what the shader is given, how their brightness eases, how the camera's depth is read,
//! how far each pass toward the sun reads, and the shader itself, composed for each pass and each way
//! a camera maps its colors.

use bevy_color::LinearRgba;
use bevy_math::{Mat4, UVec2, Vec2, Vec3, Vec4, proj};

use super::{
    DepthUse, EASING, FADED_OUT, FINE, MEASURED, MOST_TEXELS, READS, SHADER_SOURCE, SHAFTS_SHARE,
    ShaftsLight, ShaftsUniform, easing, light_of, on_screen, shares, size_of, uniform_of,
};
use crate::sky::Glowing;
use crate::sun::Sun;

/// A camera at the world's middle looking along -Z, 90 degrees across and down.
fn looking_ahead() -> Mat4 {
    proj::perspective_infinite_reverse(std::f32::consts::FRAC_PI_2, 1.0, 0.1)
}

fn near(a: Vec2, b: Vec2) -> bool {
    a.distance(b) < 1e-5
}

/// The shafts are drawn for the brightest of the suns whose Shafts is above 0, by its light as the
/// air leaves it, at its Shafts; a light that is no sun has none.
#[test]
fn shafts_are_drawn_for_the_brightest_sun_with_shafts() {
    let glowing = |toward: Vec3, brightness: f32, shafts: Option<f32>, sunlight: f32| Glowing {
        toward,
        light: LinearRgba::WHITE * brightness,
        sun: shafts.map(|shafts| Sun { shafts, ..Sun::default() }),
        sunlight: Vec3::splat(sunlight),
    };
    let lamp = glowing(Vec3::Z, 9_000.0, None, 1.0);
    let set = glowing(Vec3::X, 5_000.0, Some(1.0), 0.1);
    let risen = glowing(Vec3::Y, 2_000.0, Some(0.5), 1.0);
    let none = glowing(Vec3::NEG_X, 7_000.0, Some(0.0), 1.0);
    assert_eq!(
        light_of(&[lamp, set, risen, none]),
        ShaftsLight { toward: Vec3::Y, light: Vec3::splat(2_000.0), strength: 0.5 },
        "500 lux left of 5000, 2000 of 2000"
    );
    assert_eq!(light_of(&[lamp, none]), ShaftsLight::NONE);
    assert_eq!(light_of(&[]), ShaftsLight::NONE);
}

/// A sun straight ahead stands at the picture's middle; one at its edge is still all there; one
/// past it fades out until it is [`FADED_OUT`] half sizes from the middle; one behind the camera,
/// or seen by an orthographic one, is on no picture.
#[test]
fn a_sun_stands_where_the_camera_sees_it() {
    let clip = looking_ahead();
    let ((middle, all), (edge, still)) = (
        on_screen(clip, Vec3::NEG_Z).unwrap(),
        on_screen(clip, Vec3::new(1.0, 0.0, -1.0).normalize()).unwrap(),
    );
    assert!(near(middle, Vec2::splat(0.5)) && all == 1.0, "{middle} {all}");
    assert!(near(edge, Vec2::new(1.0, 0.5)) && still > 0.9999, "{edge} {still}");

    let halfway = 1.0 + (FADED_OUT - 1.0) * 0.5;
    let (above, half) = on_screen(clip, Vec3::new(0.0, halfway, -1.0).normalize()).unwrap();
    assert!(near(above, Vec2::new(0.5, 0.5 - halfway * 0.5)), "{above}");
    assert!((half - 0.5).abs() < 1e-5, "{half}");

    assert_eq!(on_screen(clip, Vec3::new(FADED_OUT + 0.01, 0.0, -1.0).normalize()), None);
    assert_eq!(on_screen(clip, Vec3::Z), None, "behind");
    assert_eq!(on_screen(clip, Vec3::X), None, "beside");
    let flat = proj::orthographic(-10.0, 10.0, -10.0, 10.0, 100.0, 0.1);
    assert_eq!(on_screen(flat, Vec3::NEG_Z), None, "orthographic");
}

/// The shafts are worked out over half the camera's texels each way, and over no more than
/// [`MOST_TEXELS`] on a large screen, kept as wide as tall as the camera; never over none.
#[test]
fn shafts_are_worked_out_over_fewer_texels() {
    assert_eq!(size_of(UVec2::new(1280, 720)), UVec2::new(640, 360));
    assert_eq!(size_of(UVec2::new(1281, 721)), UVec2::new(641, 361));
    assert_eq!(size_of(UVec2::new(1, 1)), UVec2::ONE);
    assert_eq!(size_of(UVec2::ZERO), UVec2::ONE);

    let large = size_of(UVec2::new(3840, 2160));
    assert!(large.x * large.y <= MOST_TEXELS, "{large}");
    assert!(large.x * large.y > MOST_TEXELS * 99 / 100, "{large}");
    assert!((large.x as f32 / large.y as f32 - 16.0 / 9.0).abs() < 0.01, "{large}");
}

/// The shader is given where the sun stands, toward it, its light's color, its brightest channel 1,
/// times Shafts, how bright a shaft is and how much is left as it leaves the view, the texels the
/// shafts are worked out over, and how their brightness eases; nothing where none are drawn.
#[test]
fn the_shader_is_given_the_sun_and_its_shafts() {
    let clip = looking_ahead();
    let ahead = ShaftsLight { toward: Vec3::NEG_Z, light: Vec3::new(2.0, 4.0, 8.0), strength: 0.5 };
    let size = UVec2::new(640, 360);
    let eased = Vec4::new(0.25, 0.5, 0.0, 0.0);
    assert_eq!(
        uniform_of(&ahead, clip, size, eased),
        Some(ShaftsUniform {
            sun: Vec4::new(0.5, 0.5, 0.0, 0.0),
            toward: Vec4::new(0.0, 0.0, -1.0, 0.0),
            light: (Vec3::new(0.25, 0.5, 1.0) * 0.5 * SHAFTS_SHARE).extend(0.0),
            size: Vec4::new(640.0, 360.0, 1.0 / 640.0, 1.0 / 360.0),
            easing: eased,
        })
    );

    let halfway = 1.0 + (FADED_OUT - 1.0) * 0.5;
    let fading = ShaftsLight { toward: Vec3::new(halfway, 0.0, -1.0).normalize(), ..ahead };
    let light = uniform_of(&fading, clip, size, eased).unwrap().light;
    assert!((light.z - 0.5 * SHAFTS_SHARE * 0.5).abs() < 1e-5, "{light}");

    let none = |light: ShaftsLight| uniform_of(&light, clip, size, eased);
    assert_eq!(none(ShaftsLight { strength: 0.0, ..ahead }), None);
    assert_eq!(none(ShaftsLight { light: Vec3::ZERO, ..ahead }), None);
    assert_eq!(none(ShaftsLight { toward: Vec3::Z, ..ahead }), None);
    assert_eq!(none(ShaftsLight::NONE), None);
}

/// The shafts' brightness eases toward how bright they are, frame by frame, about two thirds of the
/// way in [`EASING`] seconds whatever the frame rate; what it had eased to fades over the frames
/// they were not drawn in, so a sun swung back into view after a while is taken in afresh; and a
/// first frame takes them as they are.
#[test]
fn the_shafts_brightness_is_taken_in_over_time() {
    // What a frame eases to, as the shader works it out.
    let eased = |before: f32, now: f32, easing: Vec4| {
        if easing.z > 0.5 { now } else { now + (before * easing.x - now) * easing.y }
    };
    let first = easing(None, 1.0 / 60.0);
    assert_eq!(eased(0.7, 0.4, first), 0.4, "a first frame takes them as they are");

    // A sun swung into view: none, then 1 for EASING seconds, at 60 and at 144 frames a second.
    for rate in [60.0, 144.0] {
        let frame = 1.0 / rate;
        let mut to = 0.0;
        for _ in 0..(EASING * rate).round() as u32 {
            to = eased(to, 1.0, easing(Some(frame), frame));
        }
        let expected = 1.0 - (-1.0f32).exp();
        assert!((to - expected).abs() < 0.02, "{to} at {rate} frames a second");
    }
    let frame = 1.0 / 60.0;
    assert_eq!(easing(Some(frame), frame).x, 1.0, "nothing lost between frames in a row");

    // Out of view for a second, what it had eased to is nearly gone.
    let back = easing(Some(1.0 + frame), frame);
    assert!(back.x < 0.04 && back.x > 0.0, "{back}");
    assert!(eased(1.0, 1.0, back) < 0.1, "a sun back in view brightens again");
}

/// One sample's depth is read as a float texture and a multisampled one's first sample, but a
/// WebGL2 build's multisampled depth not at all, as GLSL ES cannot read it.
#[test]
fn a_cameras_depth_is_read_where_it_can_be() {
    assert_eq!(DepthUse::of(1), Some(DepthUse::Single));
    let multisampled = DepthUse::of(4);
    if cfg!(feature = "webgl2") {
        assert_eq!(multisampled, None);
    } else {
        assert_eq!(multisampled, Some(DepthUse::Multisampled));
    }
}

/// Each pass toward the sun reads where what the pass before's reads cover ends: the first's
/// reads less than a texel apart along the widest picture's diagonal, and the three together
/// reading 98% of the way.
#[test]
fn each_pass_toward_the_sun_reads_where_the_last_left_off() {
    let [fine, middle, coarse] = shares();
    assert_eq!(fine, FINE);
    let covered = |share: f32| 1.0 - (1.0 - share).powi(READS as i32);
    assert!((covered(fine) - middle).abs() < 1e-7 && (covered(middle) - coarse).abs() < 1e-7);
    assert!(covered(coarse) > 0.98, "{}", covered(coarse));
    let widest = size_of(UVec2::new(3840, 2160)).as_vec2().length();
    assert!(widest * fine < 1.0, "{} texels apart", widest * fine);
}

/// The shader reads toward the sun as many times, and by the shares, Rust says it does. The shares
/// are held to a millionth of themselves, not to their last digit: `f32::powi` rounds differently
/// on different platforms, and COARSE comes out 0.22129452 on Windows and 0.22129464 on macOS.
#[test]
fn the_shader_reads_as_rust_says() {
    for line in
        [format!("const READS: u32 = {READS}u;"), format!("const MEASURED: u32 = {MEASURED}u;")]
    {
        assert!(SHADER_SOURCE.contains(&line), "{line}");
    }
    let [fine, middle, coarse] = shares();
    for (name, share) in [("FINE", fine), ("MIDDLE", middle), ("COARSE", coarse)] {
        let start = format!("const {name}: f32 = ");
        let written: f32 = SHADER_SOURCE
            .lines()
            .find_map(|line| line.strip_prefix(start.as_str())?.strip_suffix(';'))
            .unwrap_or_else(|| panic!("no {start}"))
            .parse()
            .unwrap();
        assert!(
            (written - share).abs() <= share * 1e-6,
            "{name}: {written} in the shader, {share} in Rust"
        );
    }
}

/// Each pass toward the sun reads the pass before as nothing outside the picture: one read of it,
/// in the function that says so, never clamped to the picture's edge, which would stand for the
/// whole way out to a sun beyond it.
#[test]
fn the_way_outside_the_picture_counts_as_nothing() {
    let reads: Vec<&str> =
        SHADER_SOURCE.lines().filter(|line| line.contains("textureSampleLevel(before")).collect();
    assert_eq!(reads.len(), 1, "{reads:?}");
    let reader =
        SHADER_SOURCE.split("fn before_at(").nth(1).expect("before_at reads the pass before");
    let body = &reader[..reader.find("\n}").expect("its end")];
    assert!(body.contains(reads[0].trim()), "the one read is before_at's");
    assert!(body.contains("select(0.0,") && body.contains("inside"), "{body}");
    let toward = SHADER_SOURCE.split("fn toward_sun(").nth(1).expect("toward_sun");
    assert!(toward[..toward.find("\n}").expect("its end")].contains("before_at("));
}

/// The shader composes for each way a camera's depth is read, each way it maps its colors and its
/// picture, and is WGSL naga takes, given what it reads of Bevy's in place of Bevy's own; with no
/// depth to read it has no pass that reads it.
#[test]
fn the_shafts_shader_is_valid() {
    use crate::shading::composed::{composed, module, valid};

    let modules = [
        (
            module("bevy_render", &["view"]),
            "struct ColorGrading { exposure: f32, gamma: f32 }
            struct View {
                clip_from_view: mat4x4<f32>,
                view_from_clip: mat4x4<f32>,
                world_from_view: mat4x4<f32>,
                exposure: f32,
                viewport: vec4<f32>,
                color_grading: ColorGrading,
            }",
        ),
        (
            module("bevy_core_pipeline", &["tonemapping"]),
            "import bevy_render::view::ColorGrading;
            fn tone_mapping(in: vec4<f32>, grading: ColorGrading) -> vec4<f32> { return in * grading.exposure; }",
        ),
        (module("abyss_core", &["shafts"]), SHADER_SOURCE),
    ];
    let every = ["vertex", "shining", "fine", "middle", "coarse", "ease", "over"];
    let unread = ["vertex", "fine", "middle", "coarse", "ease", "over"];
    for (flags, points) in [
        (&["DEPTH_SINGLE"][..], &every[..]),
        (&["DEPTH_MULTISAMPLED"], &every),
        (&["DEPTH_SINGLE", "MAP_PICTURE"], &every),
        (&["DEPTH_MULTISAMPLED", "MAP_PICTURE"], &every),
        (&[], &unread),
        (&["TONEMAP_IN_SHADER"], &unread),
    ] {
        let source = composed(&module("abyss_core", &["shafts"]), &modules, flags, "");
        assert_eq!(valid(&source, &format!("shafts {flags:?}")), points);
    }
}
