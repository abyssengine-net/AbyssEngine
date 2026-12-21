// What every terrain shader reads: the terrain's material, where a point of a patch lies, and the
// surface its layers make there. How and why: `crate::terrain::draw` and `crate::terrain::lod`.

import bevy_pbr::render::{mesh_bindings::mesh, mesh_functions};
import bevy_render::maths::mat2x4_f32_to_mat3x3_unpack;

// How many squares a side a patch's grid has (`lod::PATCH`).
const PATCH: f32 = 16.0;

// Where along its range a level begins to slide toward the next (`lod::MORPH`).
const MORPH: f32 = 0.8;

// A terrain as its material holds it (`TerrainUniform`).
struct Terrain {
    // Its width along X, its full height, its length along Z, and how many cells a side it has.
    size: vec4<f32>,
    // How many layers it has, places it is drawn finely around, and levels of detail.
    counts: vec4<u32>,
    // Which of its layers have a color map, a normal map and a mask, a bit each, the first lowest.
    maps: vec4<u32>,
    // The places, in its own space.
    centers: array<vec4<f32>, 4>,
    // How far each level is drawn, in its own lengths, four levels a vector, the finest first.
    ranges: array<vec4<f32>, 4>,
    // Each layer's 1 / its tile's width and 1 / its length, its metallic and its roughness.
    layers: array<vec4<f32>, 8>,
    // Each layer's tint, linear.
    tints: array<vec4<f32>, 8>,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> terrain: Terrain;
// Each sample's height, 0 to 65535, read whole.
@group(constants::MATERIAL_BIND_GROUP) @binding(1) var heights: texture_2d<u32>;
// Each sample's slope along X and along Z, in heights from 0 to 1 a sample.
@group(constants::MATERIAL_BIND_GROUP) @binding(2) var slopes: texture_2d<f32>;
@group(constants::MATERIAL_BIND_GROUP) @binding(3) var ground_sampler: sampler;
// Layers 1 to 4's weights at each sample, and 5 to 8's.
@group(constants::MATERIAL_BIND_GROUP) @binding(4) var weights: texture_2d<f32>;
@group(constants::MATERIAL_BIND_GROUP) @binding(5) var more_weights: texture_2d<f32>;
// The layers' maps, a layer each.
@group(constants::MATERIAL_BIND_GROUP) @binding(6) var color_maps: texture_2d_array<f32>;
@group(constants::MATERIAL_BIND_GROUP) @binding(7) var layer_sampler: sampler;
@group(constants::MATERIAL_BIND_GROUP) @binding(8) var normal_maps: texture_2d_array<f32>;
@group(constants::MATERIAL_BIND_GROUP) @binding(9) var mask_maps: texture_2d_array<f32>;

// A point of a patch, placed: where it is in the terrain's own space, and where across the
// terrain, 0 to 1 along X and along Z.
struct Placed {
    local: vec3<f32>,
    across: vec2<f32>,
}

// The height at `at`, in cells from the terrain's (0, 0) corner, 0 to 1: its four samples
// blended, so a point sliding between two grids rises and falls smoothly, and one on a sample
// stands on it.
fn height_at(at: vec2<f32>) -> f32 {
    let cells = terrain.size.w;
    let kept = clamp(at, vec2(0.0), vec2(cells));
    let corner = min(floor(kept), vec2(cells - 1.0));
    let f = kept - corner;
    let i = vec2<i32>(corner);
    let near = mix(
        f32(textureLoad(heights, i, 0).r),
        f32(textureLoad(heights, i + vec2(1, 0), 0).r),
        f.x,
    );
    let far = mix(
        f32(textureLoad(heights, i + vec2(0, 1), 0).r),
        f32(textureLoad(heights, i + vec2(1, 1), 0).r),
        f.x,
    );
    return mix(near, far, f.y) / 65535.0;
}

// Where `at`, in cells from the (0, 0) corner, is in the terrain's own space, `height` 0 to 1.
fn local_at(at: vec2<f32>, height: f32) -> vec3<f32> {
    let flat = (at / terrain.size.w - 0.5) * terrain.size.xz;
    return vec3(flat.x, height * terrain.size.y, flat.y);
}

// How far a point of a patch of `level`, at `point` in the terrain's space, has slid toward its
// parent's grid: none nearer the nearest place than MORPH of its level's range, all of the way at
// its end, where the next level is drawn. The coarsest level has no parent to slide toward.
fn slide(point: vec3<f32>, level: u32) -> f32 {
    if level + 1u >= terrain.counts.z {
        return 0.0;
    }
    var nearest = 3.4e38;
    for (var center = 0u; center < terrain.counts.y; center += 1u) {
        nearest = min(nearest, distance(point, terrain.centers[center].xyz));
    }
    let end = terrain.ranges[level / 4u][level % 4u];
    let start = end * MORPH;
    return clamp((nearest - start) / (end - start), 0.0, 1.0);
}

// Where the point `grid` of a patch's grid, in its squares from its corner, lies: the patch its
// entity's tag says (`lod::Patch::tag`), its odd points slid toward the even ones before them as
// far as `slide` says, so that all of the way along they are the parent's grid, as a coarser
// neighbor draws it.
fn placed(grid: vec2<f32>, tag: u32) -> Placed {
    let level = tag & 0xFu;
    let square = vec2(f32((tag >> 4u) & 0xFFFu), f32((tag >> 16u) & 0xFFFu));
    let step = f32(1u << level);
    let first = (square * PATCH + grid) * step;
    let k = slide(local_at(first, height_at(first)), level);
    let at = (square * PATCH + grid - fract(grid * 0.5) * 2.0 * k) * step;
    var out: Placed;
    out.local = local_at(at, height_at(at));
    out.across = at / terrain.size.w;
    return out;
}

// Where `across` is on the textures holding a value a sample: a sample at the middle of its texel.
fn sample_uv(across: vec2<f32>) -> vec2<f32> {
    let cells = terrain.size.w;
    return (across * cells + 0.5) / (cells + 1.0);
}

// Which way is up from the ground, in the terrain's own space, from its slopes: rising `slope`
// heights a sample is rising that much of its full height over a cell's width.
fn up_from(slope: vec2<f32>) -> vec3<f32> {
    let rise = slope * terrain.size.y * terrain.size.w / terrain.size.xz;
    return normalize(vec3(-rise.x, 1.0, -rise.y));
}

// Which way is up from the ground at `across`, in the terrain's own space, read at the vertex
// stage, which has no derivatives to pick a mipmap by.
fn up_at_vertex(across: vec2<f32>) -> vec3<f32> {
    return up_from(textureSampleLevel(slopes, ground_sampler, sample_uv(across), 0.0).rg);
}

// Where `world` is in the space of the terrain the mesh `instance_index` draws: its affine
// transform undone, by the inverse its normals are turned with.
fn local_of(world: vec3<f32>, instance_index: u32) -> vec3<f32> {
    let world_from_local = mesh_functions::get_world_from_local(instance_index);
    let local_from_world_transpose = mat2x4_f32_to_mat3x3_unpack(
        mesh[instance_index].local_from_world_transpose_a,
        mesh[instance_index].local_from_world_transpose_b,
    );
    return transpose(local_from_world_transpose) * (world - world_from_local[3].xyz);
}

// What the layers make of the ground at a point: its color, which way it faces as its normal maps
// bend it and as the ground alone does, in the terrain's own space, and how occluded, rough and
// metallic it is.
struct Surface {
    color: vec3<f32>,
    normal: vec3<f32>,
    ground: vec3<f32>,
    occlusion: f32,
    roughness: f32,
    metallic: f32,
}

// The surface at `local`, in the terrain's own space: each layer's weight there, and of those
// with any, their maps where they have them and their numbers where not, blended by weight. A
// layer is read with the derivatives of the whole fragment, as a branch only some pixels of a
// quad take has none of its own.
fn surface(local: vec3<f32>) -> Surface {
    let across = local.xz / terrain.size.xz + 0.5;
    let uv = sample_uv(across);
    let ground = up_from(textureSample(slopes, ground_sampler, uv).rg);
    let first = textureSample(weights, ground_sampler, uv);
    @if(TERRAIN_SECOND_WEIGHTS)
    let second = textureSample(more_weights, ground_sampler, uv);
    @else
    let second = vec4(0.0);
    let dx = dpdx(local.xz);
    let dy = dpdy(local.xz);

    // A normal map's X is along the ground's X and its Y up the image, toward -Z, as glTF's
    // tangents have them for a texture laid with U along X and V along Z.
    let tangent = normalize(vec3(1.0, 0.0, 0.0) - ground * ground.x);
    let bitangent = cross(ground, tangent);

    var color = vec3(0.0);
    var bent = vec3(0.0);
    var orm = vec3(0.0);
    var total = 0.0;
    for (var layer = 0u; layer < terrain.counts.x; layer += 1u) {
        var weight = 0.0;
        if layer < 4u {
            weight = first[layer];
        } else {
            weight = second[layer - 4u];
        }
        if weight <= 0.0 {
            continue;
        }
        let numbers = terrain.layers[layer];
        let at = local.xz * numbers.xy;
        let ddx = dx * numbers.xy;
        let ddy = dy * numbers.xy;
        let bit = 1u << layer;

        var tinted = terrain.tints[layer].rgb;
        @if(TERRAIN_COLOR_MAPS) {
            if (terrain.maps.x & bit) != 0u {
                tinted *= textureSampleGrad(color_maps, layer_sampler, at, layer, ddx, ddy).rgb;
            }
        }
        var facing = vec3(0.0, 0.0, 1.0);
        @if(TERRAIN_NORMAL_MAPS) {
            if (terrain.maps.y & bit) != 0u {
                let xy = textureSampleGrad(normal_maps, layer_sampler, at, layer, ddx, ddy).rg * 2.0 - 1.0;
                facing = vec3(xy, sqrt(max(1.0 - dot(xy, xy), 0.0)));
            }
        }
        var masked = vec3(1.0, numbers.w, numbers.z);
        @if(TERRAIN_MASK_MAPS) {
            if (terrain.maps.z & bit) != 0u {
                masked = textureSampleGrad(mask_maps, layer_sampler, at, layer, ddx, ddy).rgb;
            }
        }
        color += tinted * weight;
        bent += facing * weight;
        orm += masked * weight;
        total += weight;
    }

    var out: Surface;
    out.ground = ground;
    if total > 0.0 {
        out.color = color / total;
        let blended = normalize(bent);
        out.normal = normalize(tangent * blended.x + bitangent * blended.y + ground * blended.z);
        out.occlusion = orm.x / total;
        out.roughness = orm.y / total;
        out.metallic = orm.z / total;
    } else {
        // No layer has weight here: a terrain whose layers were all taken away.
        out.color = vec3(0.5);
        out.normal = ground;
        out.occlusion = 1.0;
        out.roughness = 0.85;
        out.metallic = 0.0;
    }
    return out;
}
