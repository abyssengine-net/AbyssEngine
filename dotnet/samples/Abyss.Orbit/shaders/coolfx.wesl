// A UI shader: draws a UI element with a material, above its background and image and below
// its text. Given to an element by a material file running it, in the element's Material.
//
// What a material running it holds is the struct at binding 0. The engine reads the names
// from here, and a script sets each by its key: world.Set(material, Shaders.Coolfx.Fill, ...). @default says
// what a value starts as. Textures go at bindings 1, 3, 5 and 7, each with its sampler after
// it; one nothing is given to samples white.
//
// in.uv runs from 0, 0 at the element's top left to 1, 1 at its bottom right; in.size is its
// size in pixels; in.border_radius_x and in.border_radius_y its corners' radii across and
// down, top left, top right, bottom right and bottom left, in pixels.
import bevy_ui_render::ui_vertex_output::UiVertexOutput;

struct Params {
    @color @default(1, 1, 1, 1) color: vec4<f32>,
    @default(1) @range(0.0, 1.0) fill: f32,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;
@group(constants::MATERIAL_BIND_GROUP) @binding(1) var color_texture: texture_2d<f32>;
@group(constants::MATERIAL_BIND_GROUP) @binding(2) var color_sampler: sampler;

// How far outside the element a pixel is, its corners rounded as the element's are: below
// zero inside.
fn outside(in: UiVertexOutput) -> f32 {
    let point = (in.uv - 0.5) * in.size;
    let right = point.x > 0.0;
    let below = point.y > 0.0;
    let top = vec2<f32>(
        select(in.border_radius_x.x, in.border_radius_x.y, right),
        select(in.border_radius_y.x, in.border_radius_y.y, right),
    );
    let bottom = vec2<f32>(
        select(in.border_radius_x.w, in.border_radius_x.z, right),
        select(in.border_radius_y.w, in.border_radius_y.z, right),
    );
    let radius = select(top, bottom, below);
    // From the middle of the nearest corner's curve: in the curve where past it both ways.
    let corner = abs(point) - 0.5 * in.size + radius;
    if corner.x <= 0.0 || corner.y <= 0.0 || min(radius.x, radius.y) <= 0.0 {
        return max(corner.x - radius.x, corner.y - radius.y);
    }
    return (length(corner / radius) - 1.0) * min(radius.x, radius.y);
}

@fragment
fn fragment(in: UiVertexOutput) -> @location(0) vec4<f32> {
    var color = params.color * textureSample(color_texture, color_sampler, in.uv);

    // Filled from the left as far as `fill` says: a bar at 0.5 is half full.
    if in.uv.x > params.fill {
        color.a = 0.0;
    }

    color.a *= clamp(0.5 - outside(in), 0.0, 1.0);
    return color;
}
