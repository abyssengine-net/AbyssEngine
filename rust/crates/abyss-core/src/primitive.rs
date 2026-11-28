//! The meshes the engine makes itself - six 3D objects - which a scene finds by name in any world
//! with assets.
//!
//! # What this makes
//!
//! A Cube, a Sphere, a Capsule, a Cylinder, a Plane and a Quad, each named as its type:
//!
//! - a cube with six sides, each 1 x 1 units;
//! - a sphere one unit across, a radius of 0.5;
//! - a capsule one unit across and two high: a body one unit long, and a cap of 0.5 at each end;
//! - a cylinder one unit across and two high;
//! - a plane, a square with edges ten units long, divided into 200 triangles, flat on X and Z;
//! - a quad, a square with edges one unit long, divided into two triangles, flat on X and Y.
//!
//! Each is made here at those sizes with Bevy's own mesh builders (bevy_mesh 0.19.1,
//! `src/primitives/dim3/*.rs` and `src/primitives/dim2.rs`), so the vertices, normals and texture
//! coordinates are Bevy's. The plane is split nine times each way, which is ten squares a side and
//! two hundred triangles; the sphere is Bevy's UV sphere, whose texture wraps around it and pinches
//! at the poles. The quad faces +Z, towards a camera looking along -Z at it, which is how a camera
//! looks at things in this engine's world.
//!
//! # Why the engine's, and found by name
//!
//! A mesh somebody generated can be referred to from outside its world only by a name
//! ([`crate::asset::AssetRegistry::name_mesh`]), and a scene saved in the editor is opened by a
//! built game whose world nobody gave a cube. So the engine answers for these six names itself: the
//! first time a world is asked for one ([`crate::world::AbyssWorld::mesh_by_name`]) it makes it,
//! names it and keeps it, and every cube in that world is drawn with that one mesh. The names are
//! the engine's, and naming another mesh with one of them is refused, so a scene that names one
//! always means the engine's.

use bevy_mesh::{Mesh, MeshBuilder, Meshable};
use bevy_shape::{Capsule3d, Cuboid, Cylinder, Plane3d, Rectangle, Sphere};

/// One of the six 3D objects the engine makes itself; see the module documentation.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum Primitive {
    /// One unit along each side.
    Cube,
    /// One unit across.
    Sphere,
    /// One unit across and two high.
    Capsule,
    /// One unit across and two high.
    Cylinder,
    /// Ten units along each side, flat on X and Z, facing +Y.
    Plane,
    /// One unit along each side, flat on X and Y, facing +Z.
    Quad,
}

impl Primitive {
    /// All six, in the order the editor's 3D Object menu lists them.
    pub const ALL: [Self; 6] =
        [Self::Cube, Self::Sphere, Self::Capsule, Self::Cylinder, Self::Plane, Self::Quad];

    /// What a scene calls its mesh: the name of its type.
    pub const fn name(self) -> &'static str {
        match self {
            Self::Cube => "Cube",
            Self::Sphere => "Sphere",
            Self::Capsule => "Capsule",
            Self::Cylinder => "Cylinder",
            Self::Plane => "Plane",
            Self::Quad => "Quad",
        }
    }

    /// The primitive a name is the engine's for, if it is one; names are matched exactly.
    pub fn named(name: &str) -> Option<Self> {
        Self::ALL.into_iter().find(|primitive| primitive.name() == name)
    }

    /// Its mesh, built by Bevy at the size the module documentation gives.
    pub fn mesh(self) -> Mesh {
        match self {
            Self::Cube => Cuboid::new(1.0, 1.0, 1.0).mesh().build(),
            Self::Sphere => Sphere::new(0.5).mesh().uv(32, 18),
            Self::Capsule => Capsule3d::new(0.5, 1.0).mesh().build(),
            Self::Cylinder => Cylinder::new(0.5, 2.0).mesh().build(),
            Self::Plane => Plane3d::default().mesh().size(10.0, 10.0).subdivisions(9).build(),
            Self::Quad => Rectangle::new(1.0, 1.0).mesh().build(),
        }
    }
}

#[cfg(test)]
mod tests {
    use bevy_mesh::VertexAttributeValues;

    use super::*;

    /// The smallest and largest corner of every position in a mesh.
    fn bounds(mesh: &Mesh) -> ([f32; 3], [f32; 3]) {
        let Some(VertexAttributeValues::Float32x3(positions)) =
            mesh.attribute(Mesh::ATTRIBUTE_POSITION)
        else {
            panic!("a mesh with no positions");
        };

        positions.iter().fold(([f32::MAX; 3], [f32::MIN; 3]), |(mut low, mut high), point| {
            for axis in 0..3 {
                low[axis] = low[axis].min(point[axis]);
                high[axis] = high[axis].max(point[axis]);
            }
            (low, high)
        })
    }

    fn triangles(mesh: &Mesh) -> usize {
        mesh.indices().map_or(0, |indices| indices.len() / 3)
    }

    fn near(actual: [f32; 3], expected: [f32; 3]) -> bool {
        actual.iter().zip(expected).all(|(a, e)| (a - e).abs() < 1e-4)
    }

    /// Each is its size, centered on the origin, and the plane is two hundred triangles; each has
    /// normals and texture coordinates for a surface to be lit and textured by.
    #[test]
    fn each_is_its_size_centered_on_the_origin() {
        let sizes = [
            (Primitive::Cube, [-0.5, -0.5, -0.5], [0.5, 0.5, 0.5]),
            (Primitive::Sphere, [-0.5, -0.5, -0.5], [0.5, 0.5, 0.5]),
            (Primitive::Capsule, [-0.5, -1.0, -0.5], [0.5, 1.0, 0.5]),
            (Primitive::Cylinder, [-0.5, -1.0, -0.5], [0.5, 1.0, 0.5]),
            (Primitive::Plane, [-5.0, 0.0, -5.0], [5.0, 0.0, 5.0]),
            (Primitive::Quad, [-0.5, -0.5, 0.0], [0.5, 0.5, 0.0]),
        ];

        for (primitive, low, high) in sizes {
            let mesh = primitive.mesh();
            let (found_low, found_high) = bounds(&mesh);
            assert!(
                near(found_low, low) && near(found_high, high),
                "{primitive:?} spans {found_low:?} to {found_high:?}"
            );
            assert!(mesh.attribute(Mesh::ATTRIBUTE_NORMAL).is_some(), "{primitive:?} normals");
            assert!(mesh.attribute(Mesh::ATTRIBUTE_UV_0).is_some(), "{primitive:?} uvs");
        }

        assert_eq!(triangles(&Primitive::Plane.mesh()), 200);
        assert_eq!(triangles(&Primitive::Quad.mesh()), 2);
    }

    /// Each is found by its own name and only by it: the names are matched exactly.
    #[test]
    fn each_is_found_by_its_name() {
        for primitive in Primitive::ALL {
            assert_eq!(Primitive::named(primitive.name()), Some(primitive));
        }

        assert_eq!(Primitive::named("cube"), None, "the demo's own cube is another mesh");
        assert_eq!(Primitive::named("Cone"), None);
    }
}
