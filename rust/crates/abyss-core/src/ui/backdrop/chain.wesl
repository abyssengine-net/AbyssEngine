// A camera's picture copied, then halved again and again, for the elements whose backdrop filter
// reads it: `crate::ui::backdrop::draw`. Each pass draws one triangle over the picture it makes.

@group(0) @binding(0) var source: texture_2d<f32>;
@group(0) @binding(1) var source_sampler: sampler;

struct Over {
    @builtin(position) position: vec4<f32>,
    @location(0) uv: vec2<f32>,
}

// One triangle covering the picture, its corners from the vertex's index.
@vertex
fn over(@builtin(vertex_index) index: u32) -> Over {
    let uv = vec2<f32>(f32((index << 1u) & 2u), f32(index & 2u));
    var out: Over;
    out.position = vec4<f32>(uv * vec2<f32>(2.0, -2.0) + vec2<f32>(-1.0, 1.0), 0.0, 1.0);
    out.uv = uv;
    return out;
}

// The camera's picture as it is, the chain's first: what the sharpest element reads, and what
// liquid glass bends.
@fragment
fn copy(over: Over) -> @location(0) vec4<f32> {
    return textureSampleLevel(source, source_sampler, over.uv, 0.0);
}

// The picture before at half its size, each pixel thirteen reads of it weighed so that a pixel's
// neighbors count as much as it does: no stairs as the chain shrinks, and no flicker as what is
// behind moves. Jorge Jimenez's downsample, "Next Generation Post Processing in Call of Duty:
// Advanced Warfare" (SIGGRAPH 2014), as Bevy's bloom reads it (bevy_post_process 0.20.1,
// `src/bloom/bloom.wesl`).
@fragment
fn halve(over: Over) -> @location(0) vec4<f32> {
    let texel = 1.0 / vec2<f32>(textureDimensions(source));
    let uv = over.uv;
    let a = textureSampleLevel(source, source_sampler, uv + texel * vec2<f32>(-2.0, 2.0), 0.0);
    let b = textureSampleLevel(source, source_sampler, uv + texel * vec2<f32>(0.0, 2.0), 0.0);
    let c = textureSampleLevel(source, source_sampler, uv + texel * vec2<f32>(2.0, 2.0), 0.0);
    let d = textureSampleLevel(source, source_sampler, uv + texel * vec2<f32>(-2.0, 0.0), 0.0);
    let e = textureSampleLevel(source, source_sampler, uv, 0.0);
    let f = textureSampleLevel(source, source_sampler, uv + texel * vec2<f32>(2.0, 0.0), 0.0);
    let g = textureSampleLevel(source, source_sampler, uv + texel * vec2<f32>(-2.0, -2.0), 0.0);
    let h = textureSampleLevel(source, source_sampler, uv + texel * vec2<f32>(0.0, -2.0), 0.0);
    let i = textureSampleLevel(source, source_sampler, uv + texel * vec2<f32>(2.0, -2.0), 0.0);
    let j = textureSampleLevel(source, source_sampler, uv + texel * vec2<f32>(-1.0, 1.0), 0.0);
    let k = textureSampleLevel(source, source_sampler, uv + texel * vec2<f32>(1.0, 1.0), 0.0);
    let l = textureSampleLevel(source, source_sampler, uv + texel * vec2<f32>(-1.0, -1.0), 0.0);
    let m = textureSampleLevel(source, source_sampler, uv + texel * vec2<f32>(1.0, -1.0), 0.0);
    return e * 0.125 + (a + c + g + i) * 0.03125 + (b + d + f + h) * 0.0625 + (j + k + l + m) * 0.125;
}
