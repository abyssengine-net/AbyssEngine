// Outlines and glows around letters: each letter's tile, which says how far each pixel around the
// letter is from its edge, drawn under the letter; see `crate::ui::text_outline`.

import bevy_render::view::View;

@group(0) @binding(0) var<uniform> view: View;

// A page of tiles: a byte a pixel, 1 as far inside a letter as its tile reaches, about a half on
// its edge, and 0 as far outside.
@group(1) @binding(0) var page_texture: texture_2d<f32>;
@group(1) @binding(1) var page_sampler: sampler;

struct OutlineVertexOutput {
    @builtin(position) position: vec4<f32>,
    // Where the pixel is in the page.
    @location(0) uv: vec2<f32>,
    // The outline's color and the glow's, linear.
    @location(1) @interpolate(flat) outline_color: vec4<f32>,
    @location(2) @interpolate(flat) glow_color: vec4<f32>,
    // How far the outline reaches past the letter's edge and the glow past the outline, how far
    // the tile reaches, in the atlas's pixels, and how faded the letter is.
    @location(3) @interpolate(flat) reach: vec4<f32>,
    // How opaque the letter's own color is: as far as the outline and glow fill its inside.
    @location(4) @interpolate(flat) fill: f32,
}

@vertex
fn vertex(
    @location(0) position: vec3<f32>,
    @location(1) uv: vec2<f32>,
    @location(2) outline_color: vec4<f32>,
    @location(3) glow_color: vec4<f32>,
    @location(4) reach: vec4<f32>,
    @location(5) fill: f32,
) -> OutlineVertexOutput {
    var out: OutlineVertexOutput;
    out.position = view.clip_from_world * vec4<f32>(position, 1.0);
    out.uv = uv;
    out.outline_color = outline_color;
    out.glow_color = glow_color;
    out.reach = reach;
    out.fill = fill;
    return out;
}

@fragment
fn fragment(in: OutlineVertexOutput) -> @location(0) vec4<f32> {
    let outline = in.reach.x;
    let glow = in.reach.y;
    let spread = in.reach.z;
    // How far outside the letter's edge the pixel is, in the atlas's pixels: below 0 inside it.
    let outside = (0.5 - textureSample(page_texture, page_sampler, in.uv).r) * 2.0 * spread;
    // How far that changes across one of the screen's pixels: the outline's edge is smoothed over
    // one, whatever size the letter is drawn at.
    let across = max(fwidth(outside), 0.0001);

    // The outline covers the letter and as far past it as it reaches, under the letter: so no
    // gap shows at the letter's own smoothed edge. None where it reaches nowhere, which would
    // darken that edge.
    var covered = 0.0;
    if outline > 0.0 {
        covered = clamp((outline - outside) / across + 0.5, 0.0, 1.0);
    }
    // The glow fades from the outline's edge to as far as it reaches.
    var lit = 0.0;
    if glow > 0.0 {
        let past = clamp((outside - outline) / glow, 0.0, 1.0);
        lit = (1.0 - past) * (1.0 - past);
    }

    // Inside a see-through letter, as far as it is see-through, neither: only the ring around it.
    let inside = clamp(0.5 - outside / across, 0.0, 1.0);
    let open = 1.0 - inside * (1.0 - in.fill);
    covered *= open;
    lit *= open;

    // The outline over the glow.
    let over = in.outline_color.a * covered;
    let under = in.glow_color.a * lit * (1.0 - over);
    let alpha = over + under;
    if alpha <= 0.0 {
        return vec4<f32>(0.0);
    }
    let color = (in.outline_color.rgb * over + in.glow_color.rgb * under) / alpha;
    return vec4<f32>(color, alpha * in.reach.w);
}
