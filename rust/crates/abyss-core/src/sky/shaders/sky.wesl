// What every part of the sky's shader reads: the view, the sky's uniform (`crate::sky::SkyUniform`)
// and the hash the stars and the moons' surfaces are made from.

import bevy_render::view::View;

// How many lights a sky glows toward, as `crate::sky::LIGHTS` says.
const LIGHTS: u32 = 4u;

struct Sky {
    top: vec4<f32>,
    horizon: vec4<f32>,
    bottom: vec4<f32>,
    glow: vec4<f32>,
    // How far the horizon reaches in radians, the glow's exponent, how many lights.
    shape: vec4<f32>,
    toward: array<vec4<f32>, LIGHTS>,
    // Each light as the air leaves it at the camera, and before the air, exposed as the camera
    // exposes it (`crate::sky::lights`).
    light: array<vec4<f32>, LIGHTS>,
    source: array<vec4<f32>, LIGHTS>,
    // How far from its middle each disk's rim is, in radians, how bright it is times its light, how
    // bright its glare is, and 1 where it goes through the air; a moon's brightness is in its color.
    disk: array<vec4<f32>, LIGHTS>,
    // Toward the sun whose air tints the colors, w 1 where one does.
    air: vec4<f32>,
    // The least the air's tint leaves of the colors: the night's.
    night: vec4<f32>,
    // How bright the stars are, in x.
    stars: vec4<f32>,
    // The columns of what turns a way in the world into the same way among the stars.
    star_turn: array<vec4<f32>, 3>,
    // Each moon's color times its Disk Brightness, w 1 where the light is a moon.
    moon: array<vec4<f32>, LIGHTS>,
    // What turns a way in the world into the same way on each moon, a quaternion.
    moon_turn: array<vec4<f32>, LIGHTS>,
    // Toward the sun that lights the moons, w 1 where there is one.
    moon_sun: vec4<f32>,
    // How the colors are tinted, row by row from straight down, each row from toward the sun to
    // away from it (`crate::air::SkyTint`).
    tint: array<vec4<f32>, 78>,
}

@group(0) @binding(0) var<uniform> view: View;
@group(0) @binding(1) var<uniform> sky: Sky;

// The tint's rows and columns, as `crate::air::SkyTint` lays them out.
const TINT_ROWS: u32 = 13u;
const TINT_COLUMNS: u32 = 6u;
const PI: f32 = 3.14159265;

// How much each of linear red, green and blue adds to how bright a color looks (Rec. 709).
const LUMINANCE: vec3<f32> = vec3<f32>(0.2126, 0.7152, 0.0722);

// Four random words from four, each bit of the input stirring each of the output (pcg4d, Jarzynski
// and Olano 2020, "Hash Functions for GPU Rendering", JCGT 9(3)).
fn pcg4d(input: vec4<u32>) -> vec4<u32> {
    var v = input * 1664525u + vec4<u32>(1013904223u);
    v.x += v.y * v.w;
    v.y += v.z * v.x;
    v.z += v.x * v.y;
    v.w += v.y * v.z;
    v = v ^ (v >> vec4<u32>(16u));
    v.x += v.y * v.w;
    v.y += v.z * v.x;
    v.z += v.x * v.y;
    v.w += v.y * v.z;
    return v;
}
