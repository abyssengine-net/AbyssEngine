//! The meshes particles are drawn with: each particle a square, its corners placed as it faces,
//! turns and is stretched, or a copy of its emitter's mesh; with their UVs as a sheet's tile.

use super::*;

/// Where a particle is in the world.
pub(super) fn world_place(
    particle: &Particle,
    space: ParticleSpace,
    world_from_local: &Affine3A,
) -> Vec3 {
    match space {
        ParticleSpace::World => particle.position,
        ParticleSpace::Local => world_from_local.transform_point3(particle.position),
    }
}

/// The corners of a square `size.x` wide and `size.y` tall, turned `rotation`, from its middle: as
/// right and up of it.
pub(super) fn corners(size: Vec2, rotation: f32) -> [Vec2; 4] {
    let half = size / 2.0;
    let (sin, cos) = rotation.sin_cos();
    [
        Vec2::new(-half.x, -half.y),
        Vec2::new(half.x, -half.y),
        Vec2::new(half.x, half.y),
        Vec2::new(-half.x, half.y),
    ]
    .map(|corner| {
        Vec2::new((corner.x * cos) - (corner.y * sin), (corner.x * sin) + (corner.y * cos))
    })
}

/// How fast a particle goes in the world, and which way, from how it goes in `space`.
pub(super) fn world_way(
    particle: &Particle,
    space: ParticleSpace,
    world_from_local: &Affine3A,
) -> Vec3 {
    match space {
        ParticleSpace::World => particle.moving,
        ParticleSpace::Local => world_from_local.transform_vector3(particle.moving),
    }
}

/// The corners of a square `size.x` wide and `size.y` tall, unturned: what the shader draws a
/// stretched one along its way from.
pub(super) fn upright(size: Vec2) -> [Vec2; 4] {
    corners(size, 0.0)
}

/// Where each corner's picture is for a particle: the whole texture, or with a sheet the tile it is
/// at, its life so far and its roll saying which.
pub(super) fn uvs_of(particle: &Particle, sheet: Option<&ParticleSheet>) -> [[f32; 2]; 4] {
    let Some(sheet) = sheet else {
        return UVS;
    };

    let life = (particle.age / particle.lifetime.max(f32::EPSILON)).clamp(0.0, 1.0);
    let (column, row) = sheet.tile(life, particle.age, particle.roll);
    let (across, down) = (sheet.tiles_x.max(1) as f32, sheet.tiles_y.max(1) as f32);
    UVS.map(|[u, v]| [(column as f32 + u) / across, (row as f32 + v) / down])
}

/// Two triangles for each square, its four corners from `first`.
pub(super) fn squares(count: usize) -> Indices {
    let mut indices = Vec::with_capacity(count * 6);
    for square in 0..count as u32 {
        let first = square * 4;
        indices.extend_from_slice(&[first, first + 1, first + 2, first, first + 2, first + 3]);
    }
    Indices::U32(indices)
}

/// The mesh of particles drawn in 3D: each square's middle where the particle is, from where the
/// mesh stands, its corners said apart for the shader to turn as the render mode says - unturned,
/// stretched - and the way it goes, in the world's space.
pub(super) fn facing_mesh(
    particles: &[Particle],
    emitter: &ParticleEmitter,
    world_from_local: &Affine3A,
    at: Vec3,
) -> Mesh {
    let space = emitter.simulation_space;
    let stretched = emitter.render_mode == ParticleRenderMode::Stretched;
    let sheet = emitter.texture_sheet.as_ref();
    let mut positions = Vec::with_capacity(particles.len() * 4);
    let mut corner_offsets = Vec::with_capacity(particles.len() * 4);
    let mut uvs = Vec::with_capacity(particles.len() * 4);
    let mut colors = Vec::with_capacity(particles.len() * 4);
    let mut ways = Vec::with_capacity(particles.len() * 4);
    let drawing = drawing_of(emitter);
    for particle in particles {
        let middle = (world_place(particle, space, world_from_local) - at).to_array();
        let way = world_way(particle, space, world_from_local).to_array();
        let square = if stretched {
            upright(particle.size.truncate())
        } else {
            corners(particle.size.truncate(), particle.rotation.z)
        };
        for (corner, uv) in square.into_iter().zip(uvs_of(particle, sheet)) {
            positions.push(middle);
            corner_offsets.push(corner.to_array());
            uvs.push(uv);
            colors.push(particle.color.to_array());
            ways.push(way);
        }
    }
    let drawn = vec![drawing; positions.len()];

    let mut mesh = Mesh::new(PrimitiveTopology::TriangleList, MOVED_TO_RENDERER);
    mesh.insert_attribute(Mesh::ATTRIBUTE_POSITION, positions);
    mesh.insert_attribute(CORNER, corner_offsets);
    mesh.insert_attribute(Mesh::ATTRIBUTE_UV_0, uvs);
    mesh.insert_attribute(Mesh::ATTRIBUTE_COLOR, colors);
    mesh.insert_attribute(MOVING, ways);
    mesh.insert_attribute(DRAWING, drawn);
    mesh.insert_indices(squares(particles.len()));
    mesh
}

/// A flat particle's corners from its middle in the XY plane: turned on its face, or, stretched and
/// going, drawn out along its way there, as wide as it is and as long as its height times
/// `length_scale` and its speed times `speed_scale`.
pub(super) fn flat_corners(particle: &Particle, way: Vec2, emitter: &ParticleEmitter) -> [Vec2; 4] {
    let speed = way.length();
    if emitter.render_mode != ParticleRenderMode::Stretched || speed <= 1e-5 {
        return corners(particle.size.truncate(), particle.rotation.z);
    }

    let along = way / speed;
    let side = Vec2::new(along.y, -along.x);
    let half = particle.size.x / 2.0;
    let drawn = (particle.size.y * emitter.length_scale) + (speed * emitter.speed_scale);
    upright(Vec2::ONE)
        .map(|corner| (side * corner.x.signum() * half) + (along * corner.y.signum() * drawn / 2.0))
}

/// The mesh of particles drawn flat: each square laid in the XY plane where the particle is, from
/// where the mesh stands, turned there or drawn out along its way.
pub(super) fn flat_mesh(
    particles: &[Particle],
    emitter: &ParticleEmitter,
    world_from_local: &Affine3A,
    at: Vec3,
) -> Mesh {
    let space = emitter.simulation_space;
    let sheet = emitter.texture_sheet.as_ref();
    let mut positions = Vec::with_capacity(particles.len() * 4);
    let mut uvs = Vec::with_capacity(particles.len() * 4);
    let mut colors = Vec::with_capacity(particles.len() * 4);
    for particle in particles {
        let middle = world_place(particle, space, world_from_local) - at;
        let way = world_way(particle, space, world_from_local).truncate();
        for (corner, uv) in
            flat_corners(particle, way, emitter).into_iter().zip(uvs_of(particle, sheet))
        {
            positions.push((middle + corner.extend(0.0)).to_array());
            uvs.push(uv);
            colors.push(particle.color.to_array());
        }
    }

    let mut mesh = Mesh::new(PrimitiveTopology::TriangleList, MOVED_TO_RENDERER);
    mesh.insert_attribute(Mesh::ATTRIBUTE_POSITION, positions);
    mesh.insert_attribute(Mesh::ATTRIBUTE_UV_0, uvs);
    mesh.insert_attribute(Mesh::ATTRIBUTE_COLOR, colors);
    mesh.insert_indices(squares(particles.len()));
    mesh
}

/// How a particle drawn as a mesh is turned in the world: its own rotation - about Z, then X, then
/// Y, as a transform's angles are - and in the emitter's space the emitter's turn too.
pub(super) fn world_turn(
    particle: &Particle,
    space: ParticleSpace,
    world_from_local: &Affine3A,
) -> Quat {
    let own = Quat::from_euler(
        EulerRot::YXZ,
        particle.rotation.y,
        particle.rotation.x,
        particle.rotation.z,
    );
    match space {
        ParticleSpace::World => own,
        ParticleSpace::Local => {
            let (_, turn, _) = world_from_local.to_scale_rotation_translation();
            turn * own
        }
    }
}

/// The mesh of particles drawn as `source`: a copy of it for each particle, sized, turned and
/// placed where the particle is, from where the mesh stands, its normals turned with it, its UVs
/// those of the particle's tile where there is a sheet, and the particle's color at every point; or
/// none for a source with no points read yet.
pub(super) fn mesh_particles(
    particles: &[Particle],
    emitter: &ParticleEmitter,
    source: &Mesh,
    world_from_local: &Affine3A,
    at: Vec3,
) -> Option<Mesh> {
    let Some(bevy_mesh::VertexAttributeValues::Float32x3(points)) =
        source.try_attribute(Mesh::ATTRIBUTE_POSITION).ok()
    else {
        return None;
    };
    let normals = match source.try_attribute(Mesh::ATTRIBUTE_NORMAL).ok() {
        Some(bevy_mesh::VertexAttributeValues::Float32x3(normals)) => Some(normals),
        _ => None,
    };
    let pictured = match source.try_attribute(Mesh::ATTRIBUTE_UV_0).ok() {
        Some(bevy_mesh::VertexAttributeValues::Float32x2(uvs)) => Some(uvs),
        _ => None,
    };
    let order: Vec<u32> = match source.try_indices().ok() {
        Some(indices) => indices.iter().map(|index| index as u32).collect(),
        None => (0..points.len() as u32).collect(),
    };

    let space = emitter.simulation_space;
    let sheet = emitter.texture_sheet.as_ref();
    let count = particles.len() * points.len();
    let mut positions = Vec::with_capacity(count);
    let mut turned = Vec::with_capacity(count);
    let mut uvs = Vec::with_capacity(count);
    let mut colors = Vec::with_capacity(count);
    let mut ways = Vec::with_capacity(count);
    let mut indices = Vec::with_capacity(particles.len() * order.len());
    let drawing = drawing_of(emitter);
    for particle in particles {
        let middle = world_place(particle, space, world_from_local) - at;
        let way = world_way(particle, space, world_from_local).to_array();
        let turn = world_turn(particle, space, world_from_local);
        let size = particle.size.max(Vec3::splat(1e-6));
        let tile = uvs_of(particle, sheet);
        let (low, high) = (Vec2::from(tile[3]), Vec2::from(tile[1]));
        let first = positions.len() as u32;
        for (index, point) in points.iter().enumerate() {
            positions.push((middle + (turn * (Vec3::from_array(*point) * size))).to_array());
            let normal = normals.map_or(Vec3::Z, |normals| Vec3::from_array(normals[index]));
            turned.push((turn * (normal / size)).normalize_or_zero().to_array());
            let uv = pictured.map_or(Vec2::ZERO, |uvs| Vec2::from(uvs[index]));
            uvs.push((low + ((high - low) * uv)).to_array());
            colors.push(particle.color.to_array());
            ways.push(way);
        }
        indices.extend(order.iter().map(|index| first + index));
    }
    let drawn = vec![drawing; positions.len()];
    let unplaced = vec![[0.0f32; 2]; positions.len()];

    let mut mesh = Mesh::new(PrimitiveTopology::TriangleList, MOVED_TO_RENDERER);
    mesh.insert_attribute(Mesh::ATTRIBUTE_POSITION, positions);
    mesh.insert_attribute(Mesh::ATTRIBUTE_NORMAL, turned);
    mesh.insert_attribute(CORNER, unplaced);
    mesh.insert_attribute(Mesh::ATTRIBUTE_UV_0, uvs);
    mesh.insert_attribute(Mesh::ATTRIBUTE_COLOR, colors);
    mesh.insert_attribute(MOVING, ways);
    mesh.insert_attribute(DRAWING, drawn);
    mesh.insert_indices(Indices::U32(indices));
    Some(mesh)
}
