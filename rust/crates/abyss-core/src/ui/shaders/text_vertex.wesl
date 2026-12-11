// The vertex stage of letters drawn by a material: each corner of a letter, placed as the engine
// placed it on the screen, with what the material's shader is given; see `abyss::text`.

import package::text::{TextVertexOutput, view};

@vertex
fn vertex(
    @location(0) position: vec3<f32>,
    @location(1) uv: vec2<f32>,
    @location(2) color: vec4<f32>,
    @location(3) point: vec2<f32>,
    @location(4) size: vec2<f32>,
    @location(5) index: u32,
) -> TextVertexOutput {
    var out: TextVertexOutput;
    out.position = view.clip_from_world * vec4<f32>(position, 1.0);
    out.uv = uv;
    out.color = color;
    out.point = point;
    out.size = size;
    out.index = index;
    return out;
}
