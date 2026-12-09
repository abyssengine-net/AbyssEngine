// A video's picture drawn into its render texture, from the NV12 its decoder gave: `crate::video::
// picture`. One triangle covers the texture; the picture is stretched to fill it, filtered
// smoothly however its size differs.

@group(0) @binding(0) var luma: texture_2d<f32>;
@group(0) @binding(1) var chroma: texture_2d<f32>;
@group(0) @binding(2) var picture_sampler: sampler;

struct Over {
    @builtin(position) position: vec4<f32>,
    @location(0) uv: vec2<f32>,
}

// One triangle covering the texture, its corners from the vertex's index.
@vertex
fn over(@builtin(vertex_index) index: u32) -> Over {
    let uv = vec2<f32>(f32((index << 1u) & 2u), f32(index & 2u));
    var out: Over;
    out.position = vec4<f32>(uv * vec2<f32>(2.0, -2.0) + vec2<f32>(-1.0, 1.0), 0.0, 1.0);
    out.uv = uv;
    return out;
}

// sRGB's curve undone: what a video's numbers mean as light, which a texture of an sRGB format
// encodes again as it is written, and one of floats keeps.
fn linear(encoded: vec3<f32>) -> vec3<f32> {
    let low = encoded / 12.92;
    let high = pow((encoded + 0.055) / 1.055, vec3<f32>(2.4));
    return select(high, low, encoded <= vec3<f32>(0.04045));
}

// What the picture's two planes say at `uv`: brightness and color, out of the limited range a
// video's numbers are in - brightness from 16 to 235, color from 16 to 240 around 128, of 255.
fn yuv(uv: vec2<f32>) -> vec3<f32> {
    let y = (textureSample(luma, picture_sampler, uv).r * 255.0 - 16.0) / 219.0;
    let c = (textureSample(chroma, picture_sampler, uv).rg * 255.0 - 128.0) / 224.0;
    return vec3<f32>(y, c);
}

fn shown(rgb: vec3<f32>) -> vec4<f32> {
    return vec4<f32>(linear(clamp(rgb, vec3<f32>(0.0), vec3<f32>(1.0))), 1.0);
}

// BT.709's colors, which a picture of 720 rows or more is in.
@fragment
fn draw_709(over: Over) -> @location(0) vec4<f32> {
    let p = yuv(over.uv);
    return shown(vec3<f32>(p.x + 1.5748 * p.z, p.x - 0.1873 * p.y - 0.4681 * p.z, p.x + 1.8556 * p.y));
}

// BT.601's, which a smaller one is in.
@fragment
fn draw_601(over: Over) -> @location(0) vec4<f32> {
    let p = yuv(over.uv);
    return shown(vec3<f32>(p.x + 1.402 * p.z, p.x - 0.344136 * p.y - 0.714136 * p.z, p.x + 1.772 * p.y));
}
