// What a text shader is given, `abyss::text`: a pixel of a letter, where it is in the font's atlas
// and on the letter, and the atlas to read the letter from. A game's text shader imports it, and
// draws an element's letters with the material running it; see `crate::ui::text_material`.

import bevy_render::{globals::Globals, view::View};

// A pixel of a letter, as the engine's vertex stage gives it.
struct TextVertexOutput {
    @builtin(position) position: vec4<f32>,
    // Where the pixel is in the font's atlas, which `glyph` reads.
    @location(0) uv: vec2<f32>,
    // The letter's color, linear: the text's or its run's, as its effects and the element's
    // opacity left it.
    @location(1) color: vec4<f32>,
    // Where the pixel is on the letter: 0, 0 at its top left, 1, 1 at its bottom right.
    @location(2) point: vec2<f32>,
    // The letter's size in pixels.
    @location(3) @interpolate(flat) size: vec2<f32>,
    // The letter's place among the element's letters, from 0, in the order they are laid out.
    @location(4) @interpolate(flat) index: u32,
}

@group(0) @binding(0) var<uniform> view: View;
// globals.time is the seconds since the game started.
@group(0) @binding(1) var<uniform> globals: Globals;

// The font's atlas: a letter of an outline font is white, as opaque as the letter covers the
// pixel; one of a color font is its colors.
@group(2) @binding(0) var glyph_texture: texture_2d<f32>;
@group(2) @binding(1) var glyph_sampler: sampler;

// The letter's own color at the pixel, as the font's atlas holds it.
fn glyph(in: TextVertexOutput) -> vec4<f32> {
    return textureSample(glyph_texture, glyph_sampler, in.uv);
}
