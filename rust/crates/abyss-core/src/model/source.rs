//! A model's file as a reader hands it to the import, whatever kind of file it was.
//!
//! **In glTF's own terms**: meters, +Y up, a right-handed space, and everything as the file has it -
//! its nodes' transforms, its meshes' positions and normals, its skins' inverse bind matrices and
//! its clips' keys - before the import's settings touch any of it. A reader of another kind of file
//! brings what it read into those terms; [`super::import`] then turns and scales it as the settings
//! say, works out normals and tangents, and writes what the cache keeps, the same for every reader.
//!
//! **Labeled by place as a reader reads them** - `Mesh0/Primitive0`, `Material0`, `Texture0`, as
//! Bevy's glTF loader labels a glTF's parts, and a clip `Animation0` where the file names none -
//! then by their names ([`super::labels`]), so what an import writes, a prefab names and a pack
//! holds is the same whichever file it came from.

use bevy_math::Mat4;
use bevy_mesh::Mesh;
use bevy_mesh::morph::MorphAttributes;

use super::animation::{Interpolation, Property};
use super::scene::Description;

/// One primitive of a file: a mesh of the import, and what it is called.
pub(crate) struct Primitive {
    /// `Mesh0/Primitive0` as read, then `Meshes/Frame` ([`super::labels`]).
    pub label: String,
    /// The name the file gives the mesh it is part of, or nothing.
    pub name: String,
    /// Its geometry as the file has it, before normals and tangents.
    pub mesh: Mesh,
    /// Its blend shapes' changes to its vertices, as the file has them; none where it has none.
    pub shapes: Shapes,
}

/// A primitive's blend shapes, glTF's morph targets: how far each moves each vertex, and turns
/// its normal and its tangent, at its full weight. Their names and the weights the file starts
/// them at are its mesh's ([`super::scene::MeshEntry::shapes`]), which every primitive of a mesh
/// shares.
///
/// A shape of in-betweens, an FBX file's, comes as a frame for each weight it reaches a shape at,
/// each whole, and is made the targets Bevy draws it by once its normals are
/// ([`super::split`]); see [`crate::shapes`].
#[derive(Default)]
pub(crate) struct Shapes {
    /// How many shapes, or frames of shapes.
    pub count: usize,
    /// Each one's change at each vertex, one after another, as Bevy keeps them.
    pub changes: Vec<MorphAttributes>,
    /// Whether the file gives each one's turns of the normals, in their order: where it gives
    /// none, Blend Shape Normals' Import calculates them.
    pub normals: Vec<bool>,
    /// For each frame, the shape of its mesh it is of, by its place, and the weight it reaches it
    /// at, in the order [`crate::shapes::ordered`] puts a shape's; none where each is a shape of
    /// its own at 1, as glTF's are.
    pub frames: Vec<(usize, f32)>,
    /// The name of each of Bevy's targets, as [`crate::shapes::Targets`] reads them; given by
    /// [`super::split`].
    pub names: Vec<String>,
}

/// A model's file, read.
pub(crate) struct Source {
    /// Its nodes, meshes, materials and textures; each node's transform as the file has it.
    pub description: Description,
    /// Its primitives, mesh by mesh.
    pub primitives: Vec<Primitive>,
    /// For each texture of the description, in its order: the bytes of an image the model carries
    /// inside it, or why they could not be had; nothing for one in a file of its own.
    pub carried: Vec<Carried>,
    /// Its skins.
    pub skins: Vec<Skin>,
    /// Its clips.
    pub clips: Vec<Clip>,
    /// How many of its clips' channels moved a morph target's weights, which are not imported.
    pub morph_channels: u32,
}

/// The bytes of an image a model carries inside it, or why they could not be had; nothing for one
/// in a file of its own.
pub(crate) type Carried = Option<Result<Vec<u8>, String>>;

/// One skin: the joints a mesh drawn with it bends by.
pub(crate) struct Skin {
    /// Each joint, by index into the description's nodes.
    pub joints: Vec<usize>,
    /// Each joint's inverse bind matrix as the file has it.
    pub inverse_binds: Vec<Mat4>,
    /// The meshes drawn with it, by their labels.
    pub meshes: Vec<String>,
}

/// One clip: what each node it moves does over its length.
pub(crate) struct Clip {
    /// What the file calls it, or `Animation0`.
    pub name: String,
    /// How many frames a second the file says it was made at; none where the file says nothing.
    pub rate: Option<f32>,
    /// What it moves.
    pub channels: Vec<Channel>,
}

/// One channel: one part of one node's transform, over time.
pub(crate) struct Channel {
    /// The node, by index into the description's nodes.
    pub node: usize,
    /// Which part of its transform it moves.
    pub property: Property,
    /// How it moves between keys.
    pub interpolation: Interpolation,
    /// When each key is, in seconds; none where the file gives none.
    pub times: Vec<f32>,
    /// Each key's values as the file has them; see [`super::animation`]'s *Layout*.
    pub values: Vec<f32>,
}
