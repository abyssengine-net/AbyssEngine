//! Normals calculated by a smoothing angle: smooth across an edge whose two faces meet flatter than
//! the angle, sharp across one that does not.
//!
//! # Why the engine's own
//!
//! Bevy calculates a normal for each vertex as the file shares it: averaged over the faces that
//! share it, or one face's own where nothing does (bevy_mesh 0.20.1, `src/mesh.rs:1696-1810`).
//! Whether two faces are smoothed together is then the exporter's choice, made by whether it
//! shared a vertex between them - and a cube exported with its corners shared comes out round.
//! Decided by the angle instead, an edge is smooth where
//! its faces meet flatter than the angle, however the file shared its vertices. CREDITS.md cites
//! where the rule and its weighting come from.
//!
//! # How
//!
//! 1. Each triangle's own normal, and how much each of its corners counts: the triangle's area
//!    times the corner's angle, so that neither a sliver nor a fan of many small triangles counts
//!    for more than it covers.
//! 2. Corners grouped by where they are, whichever vertex the file gave each, so that two faces
//!    meeting at a seam the file split for its texture are smoothed together if they meet flat
//!    enough.
//! 3. Each corner's normal: the weighted sum of the faces at its place whose own normal is within
//!    the angle of its face's.
//! 4. A vertex for each of the file's vertices and each different normal its corners were given:
//!    one where every corner agrees, more where an edge was sharp. Nothing the file had is merged.
//!
//! # A blend shape's normals
//!
//! A shape turns each normal by as much as the mesh's normals, calculated so, turn between the
//! mesh as it is and the mesh as the shape moves it ([`shapes`]): the same corners grouped at the
//! same places, smoothed across the same edges, as the mesh's own were decided, so that a seam the
//! mesh is smooth across stays smooth as the shape moves it, and a sharp edge sharp. Only each face's
//! own normal and how much its corners count follow the shape. Taken as a change, it is added to
//! whatever normal the mesh has - the file's, or calculated here.

use bevy_math::Vec3;
use bevy_mesh::{Indices, Mesh, VertexAttributeValues};
use bevy_platform::collections::HashMap;

/// Calculates `mesh`'s normals with every edge flatter than `angle` degrees smoothed, its
/// vertices split where an edge is not; a list of triangles, with or without indices. Every other
/// attribute follows its vertex, and the indices become four bytes each, which
/// [`super::shape`] narrows again where they fit. Which of the mesh's vertices each of its new
/// ones is, for what else follows them, a blend shape's changes; none for a mesh without positions,
/// left as it was.
pub(crate) fn calculate(mesh: &mut Mesh, angle: u32) -> Option<Vec<u32>> {
    let Some(VertexAttributeValues::Float32x3(positions)) =
        mesh.attribute(Mesh::ATTRIBUTE_POSITION)
    else {
        return None;
    };
    let positions: Vec<Vec3> = positions.iter().copied().map(Vec3::from).collect();
    let corners = corners_of(mesh, positions.len());
    let triangles = corners.len() / 3;

    // 1. Each triangle's normal and area, and each corner's angle.
    let (faces, weights) = faces_of(&positions, &corners);

    // 2 and 3. Each corner's normal from the faces at its place within the angle of its own.
    let smoothed = smoothed(&positions, &corners, &faces, angle);
    let normals = corner_normals(&smoothed, &faces, &weights);

    // 4. A vertex for each of the file's and each normal its corners were given.
    let mut made: HashMap<(u32, [u32; 3]), u32> = HashMap::default();
    let mut sources = Vec::new();
    let mut calculated = Vec::new();
    let mut indices = Vec::with_capacity(triangles * 3);
    for (&vertex, normal) in corners.iter().zip(&normals) {
        let normal = normal.to_array();
        let index = *made.entry((vertex, normal.map(f32::to_bits))).or_insert_with(|| {
            sources.push(vertex);
            calculated.push(normal);
            sources.len() as u32 - 1
        });
        indices.push(index);
    }

    let mut rebuilt = Mesh::new(mesh.primitive_topology(), mesh.asset_usage);
    for (attribute, values) in mesh.attributes() {
        if attribute.id != Mesh::ATTRIBUTE_NORMAL.id {
            rebuilt.insert_attribute(*attribute, gather(values, &sources));
        }
    }
    rebuilt.insert_attribute(Mesh::ATTRIBUTE_NORMAL, calculated);
    rebuilt.insert_indices(Indices::U32(indices));
    *mesh = rebuilt;
    Some(sources)
}

/// How much each blend shape of `which` turns `mesh`'s normals, worked out as the module's notes
/// say and written into each one's changes; `shapes` holds a change for each vertex of `mesh`,
/// shape after shape. A mesh without positions is left as it was.
pub(crate) fn shapes(mesh: &Mesh, shapes: &mut super::source::Shapes, which: &[usize], angle: u32) {
    let Some(VertexAttributeValues::Float32x3(positions)) =
        mesh.attribute(Mesh::ATTRIBUTE_POSITION)
    else {
        return;
    };
    let positions: Vec<Vec3> = positions.iter().copied().map(Vec3::from).collect();
    let vertices = positions.len();
    if which.is_empty() || shapes.changes.len() < shapes.count * vertices {
        return;
    }
    let corners = corners_of(mesh, vertices);
    let (faces, weights) = faces_of(&positions, &corners);
    let smoothed = smoothed(&positions, &corners, &faces, angle);
    let before = vertex_normals(&corners, &corner_normals(&smoothed, &faces, &weights), vertices);

    for &shape in which {
        let changes = &mut shapes.changes[shape * vertices..(shape + 1) * vertices];
        let moved: Vec<Vec3> = positions
            .iter()
            .zip(changes.iter())
            .map(|(at, change)| *at + change.position)
            .collect();
        let (faces, weights) = faces_of(&moved, &corners);
        let after =
            vertex_normals(&corners, &corner_normals(&smoothed, &faces, &weights), vertices);
        for ((change, before), after) in changes.iter_mut().zip(&before).zip(&after) {
            change.normal = *after - *before;
        }
    }
}

/// The vertex of each of a mesh's corners, three to a triangle, as its indices say or in order.
fn corners_of(mesh: &Mesh, vertices: usize) -> Vec<u32> {
    let mut corners: Vec<u32> = match mesh.indices() {
        Some(indices) => indices.iter().map(|index| index as u32).collect(),
        None => (0..vertices as u32).collect(),
    };
    corners.truncate(corners.len() / 3 * 3);
    corners
}

/// Each triangle's own normal, and how much each of its corners counts: its area times the
/// corner's angle.
fn faces_of(positions: &[Vec3], corners: &[u32]) -> (Vec<Vec3>, Vec<f32>) {
    let triangles = corners.len() / 3;
    let mut faces = Vec::with_capacity(triangles);
    let mut weights = Vec::with_capacity(triangles * 3);
    for triangle in corners.as_chunks::<3>().0 {
        let [a, b, c] = [0, 1, 2].map(|k| positions[triangle[k] as usize]);
        let cross = (b - a).cross(c - a);
        let length = cross.length();
        let unit = if length > f32::MIN_POSITIVE { cross / length } else { Vec3::ZERO };
        faces.push(unit);
        let area = length * 0.5;
        weights
            .extend([corner(a, b, c), corner(b, c, a), corner(c, a, b)].map(|angle| area * angle));
    }
    (faces, weights)
}

/// The corners each corner is smoothed with: those at its place - whichever vertex the file gave
/// each - whose face's normal is within `angle` degrees of its own's, itself among them.
fn smoothed(positions: &[Vec3], corners: &[u32], faces: &[Vec3], angle: u32) -> Vec<Vec<u32>> {
    // Corners by where they are. Adding zero makes a negative zero positive, so that the two zeros
    // IEEE has are one place.
    let mut places: HashMap<[u32; 3], Vec<u32>> = HashMap::default();
    for (at, &vertex) in corners.iter().enumerate() {
        let place = positions[vertex as usize].to_array().map(|value| (value + 0.0).to_bits());
        places.entry(place).or_default().push(at as u32);
    }

    // A hair of tolerance so that faces exactly at the angle, or coplanar at 0 degrees, are smoothed.
    let flattest = (angle as f32).to_radians().cos() - 1e-5;
    let mut smoothed = vec![Vec::new(); corners.len()];
    for at_place in places.values() {
        for &corner in at_place {
            let own = faces[corner as usize / 3];
            smoothed[corner as usize] = at_place
                .iter()
                .copied()
                .filter(|&other| own.dot(faces[other as usize / 3]) >= flattest)
                .collect();
        }
    }
    smoothed
}

/// Each corner's normal: the weighted sum of the faces it is smoothed with, or its own face's.
fn corner_normals(smoothed: &[Vec<u32>], faces: &[Vec3], weights: &[f32]) -> Vec<Vec3> {
    smoothed
        .iter()
        .enumerate()
        .map(|(corner, with)| {
            let sum: Vec3 =
                with.iter().map(|&other| faces[other as usize / 3] * weights[other as usize]).sum();
            sum.try_normalize().or(faces[corner / 3].try_normalize()).unwrap_or(Vec3::Y)
        })
        .collect()
}

/// Each vertex's normal: its corners', together; up for a vertex no triangle has.
fn vertex_normals(corners: &[u32], normals: &[Vec3], vertices: usize) -> Vec<Vec3> {
    let mut sums = vec![Vec3::ZERO; vertices];
    for (&vertex, normal) in corners.iter().zip(normals) {
        sums[vertex as usize] += *normal;
    }
    sums.into_iter().map(|sum| sum.try_normalize().unwrap_or(Vec3::Y)).collect()
}

/// The angle at `at` between the edges to `next` and `last`, in radians; none at a corner with an
/// edge of no length.
fn corner(at: Vec3, next: Vec3, last: Vec3) -> f32 {
    let (one, two) = (next - at, last - at);
    let lengths = one.length() * two.length();
    if lengths <= f32::MIN_POSITIVE {
        return 0.0;
    }
    (one.dot(two) / lengths).clamp(-1.0, 1.0).acos()
}

/// `values` taken at `sources`, in that order.
fn gather(values: &VertexAttributeValues, sources: &[u32]) -> VertexAttributeValues {
    macro_rules! gather {
        ($($variant:ident),* $(,)?) => {
            match values {
                $(VertexAttributeValues::$variant(kept) => VertexAttributeValues::$variant(
                    sources.iter().map(|&source| kept[source as usize]).collect(),
                ),)*
            }
        };
    }

    gather!(
        Uint8,
        Uint8x2,
        Uint8x4,
        Sint8,
        Sint8x2,
        Sint8x4,
        Unorm8,
        Unorm8x2,
        Unorm8x4,
        Snorm8,
        Snorm8x2,
        Snorm8x4,
        Uint16,
        Uint16x2,
        Uint16x4,
        Sint16,
        Sint16x2,
        Sint16x4,
        Unorm16,
        Unorm16x2,
        Unorm16x4,
        Snorm16,
        Snorm16x2,
        Snorm16x4,
        Float16,
        Float16x2,
        Float16x4,
        Float32,
        Float32x2,
        Float32x3,
        Float32x4,
        Uint32,
        Uint32x2,
        Uint32x3,
        Uint32x4,
        Sint32,
        Sint32x2,
        Sint32x3,
        Sint32x4,
        Float64,
        Float64x2,
        Float64x3,
        Float64x4,
        Unorm10_10_10_2,
        Unorm8x4Bgra,
    )
}
