// The Scene panel's wireframe, in place of the shader Bevy's wireframe pipeline is given
// (bevy_pbr 0.20.1, `src/wireframe.rs:89` and `:728`); see `crate::scene_draw`. It is the engine's
// own, written to the same interface: the bindings, the immediates and the shader defs that
// pipeline sets (`src/wireframe.rs:345`, `:396` and `:769-797`).
//
// A line over a pixel wide is drawn by filling each triangle and keeping, of its pixels, those near
// one of its edges. How near is measured here in each pixel, from the edge's line on the screen,
// rather than worked out at the triangle's corners and carried across it: a corner behind the
// camera has no place on the screen to measure from, and a triangle reaching past the camera, as a
// floor does under it, was drawn whole. An edge's line is the line through its two corners as
// homogeneous points of the screen, which a corner behind the camera is as well, so the line is
// right whichever side of the camera the corners are on. Measuring each pixel from the edges'
// lines, for a triangle reaching behind the viewer, is what Bærentzen, Nielsen, Gjøl and Larsen
// propose in "Two Methods for Antialiased Wireframe Drawing with Hidden Line Removal" (2008).

@if(WIREFRAME_WIDE) import bevy_pbr::render::{
    mesh_bindings::mesh,
    mesh_view_bindings::view,
    view_transformations::position_world_to_clip,
};
@if(WIREFRAME_WIDE) import bevy_render::maths::affine3_to_square;
@if(!WIREFRAME_WIDE) import bevy_pbr::render::forward_io::VertexOutput;

@if(WIREFRAME_WIDE) {

struct Immediates {
    color: vec4<f32>,
    line_width: f32,
    smoothing: f32,
    @if(SIXTEEN_BYTE_ALIGNMENT)
    _pad0: f32,
    @if(SIXTEEN_BYTE_ALIGNMENT)
    _pad1: f32,
}

var<immediate> immediates: Immediates;

// Where a mesh's indices and its corners' positions are in the buffers bound below.
struct Pulled {
    index_offset: u32,
    vertex_stride: u32,
    position_offset: u32,
}

@group(3) @binding(0) var<storage, read> vertex_words: array<u32>;
@group(3) @binding(1) var<storage, read> index_words: array<u32>;
@group(3) @binding(2) var<uniform> pulled: Pulled;

// Each of a triangle's corners carries the same four lines: its own edges, and for a quad the other
// triangle's two outer edges in place of the diagonal, which is not drawn. A line is scaled so that
// its value at a point of the screen, in pixels from the middle with y up, is the point's distance
// from it, give or take its sign.
struct Corner {
    @builtin(position) position: vec4<f32>,
    @location(0) @interpolate(flat) first: vec3<f32>,
    @location(1) @interpolate(flat) second: vec3<f32>,
    @location(2) @interpolate(flat) third: vec3<f32>,
    @location(3) @interpolate(flat) fourth: vec3<f32>,
}

// A line no pixel is near.
const NO_LINE: vec3<f32> = vec3<f32>(0.0, 0.0, 1e6);

// The mesh's index at `at`, of those its draw goes through.
fn index_at(at: u32) -> u32 {
    return index_words[pulled.index_offset + at];
}

// Where the mesh's corner `index` is drawn, in clip space.
fn clip_of(instance: u32, first_vertex: u32, index: u32) -> vec4<f32> {
    let word = (first_vertex + index) * pulled.vertex_stride + pulled.position_offset;
    let local = vec3<f32>(
        bitcast<f32>(vertex_words[word]),
        bitcast<f32>(vertex_words[word + 1u]),
        bitcast<f32>(vertex_words[word + 2u]),
    );
    let world = affine3_to_square(mesh[instance].world_from_local) * vec4<f32>(local, 1.0);
    return position_world_to_clip(world.xyz);
}

// A point of clip space as a homogeneous point of the screen, in pixels from the middle with y up:
// its place there is xy / z, for a point behind the camera too.
fn on_screen(clip: vec4<f32>) -> vec3<f32> {
    let half = view.viewport.zw * 0.5;
    return vec3<f32>(clip.x * half.x, clip.y * half.y, clip.w);
}

// The line through two homogeneous points of the screen, scaled as `Corner` says; none where the two
// are one point, or the line is wholly off at infinity.
fn line_through(a: vec3<f32>, b: vec3<f32>) -> vec3<f32> {
    let line = cross(a, b);
    let across = length(line.xy);
    if across <= 1e-6 * length(line) {
        return NO_LINE;
    }
    return line / across;
}

@vertex
fn vertex(
    @builtin(vertex_index) vertex_index: u32,
    @builtin(instance_index) instance_index: u32,
) -> Corner {
    let first_vertex = mesh[instance_index].first_vertex_index;
    let drawn = vertex_index - first_vertex;
    let start = drawn - drawn % 3u;

    let own = vec3<u32>(index_at(start), index_at(start + 1u), index_at(start + 2u));
    let clip0 = clip_of(instance_index, first_vertex, own.x);
    let clip1 = clip_of(instance_index, first_vertex, own.y);
    let clip2 = clip_of(instance_index, first_vertex, own.z);
    let screen0 = on_screen(clip0);
    let screen1 = on_screen(clip1);
    let screen2 = on_screen(clip2);

    var lines = array<vec3<f32>, 4>(
        line_through(screen0, screen1),
        line_through(screen1, screen2),
        line_through(screen2, screen0),
        NO_LINE,
    );

    @if(WIREFRAME_QUADS) {
    // A quad is two triangles one after the other, sharing its diagonal: the edge both of whose
    // corners the other triangle has.
    let pair = drawn / 6u * 6u;
    let other_start = select(pair, pair + 3u, start == pair);
    let other = vec3<u32>(index_at(other_start), index_at(other_start + 1u), index_at(other_start + 2u));
    let shared0 = any(other == vec3<u32>(own.x));
    let shared1 = any(other == vec3<u32>(own.y));
    let shared2 = any(other == vec3<u32>(own.z));

    // The other triangle's corner off the diagonal.
    var apart = other.x;
    if any(own == vec3<u32>(other.x)) {
        apart = select(other.z, other.y, !any(own == vec3<u32>(other.y)));
    }
    let far = on_screen(clip_of(instance_index, first_vertex, apart));

    if shared0 && shared1 {
        lines[0] = line_through(far, screen0);
        lines[3] = line_through(far, screen1);
    } else if shared1 && shared2 {
        lines[1] = line_through(far, screen1);
        lines[3] = line_through(far, screen2);
    } else if shared2 && shared0 {
        lines[2] = line_through(far, screen2);
        lines[3] = line_through(far, screen0);
    }
    }

    var corner: Corner;
    let which = drawn % 3u;
    corner.position = select(select(clip2, clip1, which == 1u), clip0, which == 0u);
    corner.first = lines[0];
    corner.second = lines[1];
    corner.third = lines[2];
    corner.fourth = lines[3];
    return corner;
}

@fragment
fn fragment(corner: Corner) -> @location(0) vec4<f32> {
    let half = view.viewport.zw * 0.5;
    let pixel = vec3<f32>(
        corner.position.x - view.viewport.x - half.x,
        view.viewport.y + half.y - corner.position.y,
        1.0,
    );
    let nearest = min(
        min(abs(dot(corner.first, pixel)), abs(dot(corner.second, pixel))),
        min(abs(dot(corner.third, pixel)), abs(dot(corner.fourth, pixel))),
    );

    // A line thinner than a pixel is drawn a pixel wide and fainter; its sides fade over the
    // smoothing.
    let reach = max(immediates.line_width, 1.0) * 0.5;
    let faint = min(immediates.line_width, 1.0);
    let coverage = 1.0 - smoothstep(reach, reach + immediates.smoothing, nearest);
    let alpha = coverage * faint * immediates.color.a;
    if alpha < 0.01 {
        discard;
    }
    return vec4<f32>(immediates.color.rgb, alpha);
}

}

// A pixel wide or less, the pipeline draws the GPU's own lines through Bevy's mesh vertex shader,
// and this colors them.
@if(!WIREFRAME_WIDE) {

struct Immediates {
    color: vec4<f32>,
}

var<immediate> immediates: Immediates;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    return immediates.color;
}

}
