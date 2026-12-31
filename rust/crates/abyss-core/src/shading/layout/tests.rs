//! What a shader's values say of themselves with the engine's attributes, and the text Bevy is
//! given without them.

use super::*;

/// A shader whose values say all they can.
const SAID: &str = "import bevy_pbr::render::forward_io::VertexOutput;

struct Params {
    @color tint: vec4<f32>,
    @hdr_color @default(2.0, 1.0, 0.5) glow: vec3<f32>,
    @range(0.0, 1.0) flash: f32,
    @default(0.25) @range(0.0, 1.0)
    amount: f32,
    @range(2.0, 5.0) steps: i32,
    @default(3u) count: u32,
    @size(16) @default(1.5f) spaced: f32,
    // A name alone says nothing: `color` is not a color, and starts at zero.
    color: vec4<f32>,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    return params.tint * params.flash;
}
";

fn floats(param: &ShaderParam) -> Vec<f32> {
    param.start.iter().copied().map(f32::from_bits).collect()
}

/// A value starts as `@default` says, each lane said or the last, a color's said in sRGB and held
/// linear; a color as white, a ranged number at the end of its range nearest zero, and anything
/// else at zero. `@color` makes a color and
/// `@hdr_color` an HDR one, `@range` a number's slider; a name says nothing, and naga's own
/// attributes still lay the struct out.
#[test]
fn a_value_says_what_it_starts_as_its_range_and_its_color() {
    let read = read(SAID).unwrap();
    let param = |name: &str| read.param(name).unwrap_or_else(|| panic!("{name}")).clone();

    let tint = param("tint");
    assert_eq!((tint.color, tint.hdr, tint.range), (true, false, None));
    assert_eq!(floats(&tint), [1.0; 4]);

    let glow = param("glow");
    assert_eq!((glow.color, glow.hdr), (true, true));
    let linear = crate::material_values::srgb_to_linear;
    assert_eq!(floats(&glow), [linear(2.0), 1.0, linear(0.5)]);

    let flash = param("flash");
    assert_eq!((flash.color, flash.range), (false, Some((0.0, 1.0))));
    assert_eq!(floats(&flash), [0.0]);

    let amount = param("amount");
    assert_eq!((amount.range, floats(&amount)), (Some((0.0, 1.0)), vec![0.25]), "on a line above");

    let steps = param("steps");
    assert_eq!((steps.range, steps.start.clone()), (Some((2.0, 5.0)), vec![2]), "the nearer end");
    assert_eq!(param("count").start, [3], "a whole number's suffix");

    let spaced = param("spaced");
    assert_eq!((spaced.offset, floats(&spaced)), (44, vec![1.5]));
    assert_eq!(param("color").offset, 64, "after the 16 bytes `@size` gives `spaced`");

    let color = param("color");
    assert_eq!((color.color, floats(&color)), (false, vec![0.0; 4]));

    let json: serde_json::Value = serde_json::from_str(&read.to_json()).unwrap();
    let said = |at: usize| (json["params"][at]["hdr"].clone(), json["params"][at]["range"].clone());
    assert_eq!(said(1), (serde_json::json!(true), serde_json::Value::Null));
    assert_eq!(said(2), (serde_json::json!(false), serde_json::json!([0.0, 1.0])));
}

/// An attribute that does not fit its value, or says what it cannot, is refused, saying which.
#[test]
fn an_attribute_that_does_not_fit_is_refused() {
    let refused = |member: &str| {
        let source = format!(
            "struct Params {{\n    {member}\n}}\n\
             @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;\n"
        );
        match read(&source) {
            Err(AbyssError::InvalidShader(why)) => why,
            other => panic!("{member}: {other:?}"),
        }
    };

    assert!(refused("@range(0.0, 1.0) tiling: vec2<f32>,").contains("single number"));
    assert!(refused("@color speed: f32,").contains("vec3 or vec4 of floats"));
    assert!(refused("@hdr_color steps: vec4<i32>,").contains("`@hdr_color`"));
    assert!(refused("@range(1.0, 0.0) flash: f32,").contains("the lower first"));
    assert!(refused("@range(0.5) flash: f32,").contains("its two ends"));
    assert!(refused("@default() flash: f32,").contains("in numbers"));
    assert!(refused("@default(half) flash: f32,").contains("`flash`"));
    assert!(refused("@color(1) tint: vec4<f32>,").contains("takes nothing"));
}

/// Bevy is given a shader with the engine's attributes blanked out and nothing else: every other
/// character where it was, so lines and columns keep their places, naga's own attributes kept, and
/// one written in a comment left as it is; a shader saying none of them is given as it is.
#[test]
fn bevy_is_given_the_shader_without_the_engine_s_attributes() {
    let plain = without_engine_attributes(SAID).expect("it says some");
    assert_eq!(plain.len(), SAID.len());
    assert_eq!(plain.lines().count(), SAID.lines().count());
    for attribute in ["@color", "@hdr_color", "@default", "@range"] {
        assert!(!without_comments(&plain).contains(attribute), "{attribute}: {plain}");
    }
    assert!(plain.contains("@size(16)"));
    assert!(plain.contains("@group(constants::MATERIAL_BIND_GROUP) @binding(0)"));
    assert!(plain.contains("    tint: vec4<f32>,"));
    assert_eq!(
        plain.find("fn fragment"),
        SAID.find("fn fragment"),
        "everything after where it was"
    );

    let commented = "// @range(0.0, 1.0) is how a slider is given\nstruct P { a: f32, }\n";
    assert_eq!(without_engine_attributes(commented), None);
    assert_eq!(without_engine_attributes("@colorful x: f32"), None, "another word");

    let shader = crate::shading::game_shader(SAID, "said.wesl");
    let bevy_shader::Source::Wesl(given) = &shader.source else {
        panic!("composed as WESL");
    };
    assert_eq!(given.as_ref(), plain);
}
