// How a line of the Scene panel's grid is drawn over what is behind it, by the editor's grid and by
// a terrain's: dark where what is behind is bright, its gray where it is dark. A gray line alone
// shows on the dark sky but is lost on sunlit ground of about its own brightness. How and why:
// `crate::scene_grid`.

import bevy_pbr::render::{
    pbr_functions::main_pass_post_lighting_processing,
    pbr_types::pbr_input_new,
};

// The picture drawn before the grid, the opaque surfaces and the sky: a camera with
// `ScreenSpaceTransmission` copies it for the materials that read it, before drawing them.
@if(VIEW_TRANSMISSION_TEXTURE)
import bevy_pbr::render::mesh_view_bindings::view_transmission_texture;

// The brightness behind a line, in linear light, at which it starts turning dark and at which it
// is wholly dark: the editor's sky (0.10, 0.12, 0.17) is about 0.12, sunlit grass about 0.4.
const DARK_FROM: f32 = 0.16;
const DARK_AT: f32 = 0.3;

// How much more of a dark line shows than of a gray one: a step down from bright ground looks
// smaller than the same step up from dark ground.
const DARKER: f32 = 0.6;

// The weights of red, green and blue in a color's brightness (Rec. 709).
const LUMINANCE: vec3<f32> = vec3<f32>(0.2126, 0.7152, 0.0722);

// A line of `gray`, `alpha` of it showing, at `frag_coord` and `world` in the world: what the
// fragment stage returns. Gray, as before, where the camera copies nothing.
fn line(frag_coord: vec4<f32>, world: vec3<f32>, gray: f32, alpha: f32) -> vec4<f32> {
    var dark = 0.0;
    @if(VIEW_TRANSMISSION_TEXTURE) {
        let behind = textureLoad(view_transmission_texture, vec2<i32>(frag_coord.xy), 0).rgb;
        dark = smoothstep(DARK_FROM, DARK_AT, dot(behind, LUMINANCE));
    }

    var pbr_input = pbr_input_new();
    pbr_input.frag_coord = frag_coord;
    pbr_input.world_position = vec4(world, 1.0);
    let color = vec3(gray * (1.0 - dark));
    return main_pass_post_lighting_processing(
        pbr_input,
        vec4(color, min(alpha * (1.0 + DARKER * dark), 1.0)),
    );
}
