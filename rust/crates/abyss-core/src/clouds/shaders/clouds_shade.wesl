// The clouds' shade on what a multisampled camera drew, a pass of its own after the opaque pass:
// only the samples that show a surface are darkened, as `kept` says (`clouds_shading.wesl`), so
// its samples of the sky keep their light at an edge. The blend cannot do it for such a camera, as
// it writes one color to all of a pixel's samples, the sky's and the surface's alike.

import abyss_core::clouds::FullScreen;
import abyss_core::clouds_shading::kept;

@group(0) @binding(4) var depth: texture_depth_multisampled_2d;

struct Shaded {
    @location(0) color: vec4<f32>,
    // Which of the pixel's samples are shaded: those a surface was drawn in. A mask needs nothing
    // of the device that shading each sample on its own would (naga's MULTISAMPLED_SHADING, which
    // Vulkan gives only with sampleRateShading).
    @builtin(sample_mask) samples: u32,
}

// The pixel's nearest surface stands for all of its samples that show one: the shadow changes
// little over a pixel.
@fragment
fn fragment(in: FullScreen) -> Shaded {
    let texel = vec2<i32>(in.position.xy);
    var drawn = 0u;
    var closest = 0.0;
    for (var index = 0u; index < textureNumSamples(depth); index = index + 1u) {
        let scene = textureLoad(depth, texel, i32(index));
        if (scene > 0.0) {
            drawn = drawn | (1u << index);
            // Reversed depth: nearer is larger.
            closest = max(closest, scene);
        }
    }
    return Shaded(vec4<f32>(vec3<f32>(kept(in.position.xy, closest)), 1.0), drawn);
}
