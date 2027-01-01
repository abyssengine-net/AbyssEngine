//! An FBX or OBJ file read by ufbx (`ufbx` 0.11.5, binding ufbx 0.23.1): its meshes, nodes,
//! materials and textures, and the images an FBX embeds, handed to the import as a glTF's are;
//! see [`super::source`].
//!
//! **In glTF's terms**, which ufbx converts the file into as it reads: meters, +Y up and +Z the
//! model's front, right-handed (`target_axes`, `target_unit_meters`), the units scaled in the
//! geometry itself (`SpaceConversion::ModifyGeometry`), and a node's geometric transform (a pivot
//! an FBX keeps separate from its node's) baked into the mesh it draws
//! (`GeometryTransformHandling::ModifyGeometry`). ufbx converts the axes with a rotation above
//! the file's top nodes (`ufbx.h:3630-3638`); here that rotation is applied to every node and mesh
//! instead ([`Turn`]), so a model authored +Z up, as Blender and 3ds Max author them, is upright
//! with no node rotated to make it so. An OBJ gives neither its axes nor its units, so it is read
//! as already in glTF's terms. A texture coordinate's V is flipped, since FBX and OBJ start at the
//! image's bottom where glTF starts at its top.
//!
//! **Labeled as a glTF's parts are**: each mesh's part per material is a primitive,
//! `Mesh0/Primitive0` by the mesh's index in the file and the material's index on the mesh, its
//! faces triangulated; a material is `Material0` and a texture `Texture0`, by index.
//!
//! **A material as ufbx makes it physically based**: from an FBX's Lambert or Phong, with its
//! shininess as roughness, and from an OBJ's `.mtl`, with `d` as opacity and `bump` or `norm` as a
//! normal map (ufbx 0.23.1, `ufbx.c:19488-19519` and `:19819-19838`): its base color and the
//! texture it multiplies, its roughness and metalness, its normal map, its emission and its
//! occlusion. A material with opacity below one lets what is behind it through.
//!
//! **A separate texture file is found** where the file says it is, relative to the model, where
//! it was on the exporting machine, or by its name beside the model; an embedded one is imported
//! as a glTF's is.
//!
//! **Roughness and metalness maps packed** into one image the model carries, as the standard
//! material reads them, roughness in green and metalness in blue (bevy_pbr 0.20.1,
//! `src/render/pbr_fragment.wesl:363-365`), where a file links them as images of their own, as an
//! OBJ's `map_Pr` and `map_Pm` do and an FBX of most tools does; see [`pack_maps`].
//!
//! **A skin as a glTF's**: each skin deformer is a skin, with a joint per cluster (the bone it
//! bends by, bound by the cluster's `geometry_to_bone`, from the mesh as drawn to the bone at bind
//! time, which is what a glTF inverse bind matrix is), and each vertex weighted to its four
//! strongest bones, the four normalized to sum to one. A vertex no bone holds moves with the node
//! drawing its mesh, as ufbx's own skinning moves it (`ufbx.c:31981-31987`), by one more joint:
//! that node, bound where it is. A bone that holds no vertex has no cluster, so it becomes a joint
//! of the first skin whose bones share its topmost bone, bound where it stands: a skeleton's root
//! that a clip moves, and a bone something is attached to, are joints as in a glTF.
//!
//! **A clip as a glTF's**: each animation stack is a clip, named as the file names it or
//! `Animation0` by index, baked by ufbx into linearly interpolated keys (`ufbx::bake_anim`), 30 a
//! second where the file's curves bend and its own keys where they are already straight or that
//! close together, starting at zero; each key is the node's transform at that time, rotated as
//! the nodes are. A blend channel's Deform Percent that a clip animates becomes a channel of the
//! node's weights, as a glTF's morph target weights do ([`super::animation`]).

use std::path::{Component, Path, PathBuf};

use bevy_asset::RenderAssetUsages;
use bevy_math::{Mat3, Mat4, Quat, Vec3};
use bevy_mesh::morph::MorphAttributes;
use bevy_mesh::{Indices, Mesh, PrimitiveTopology, VertexAttributeValues};
use bevy_platform::collections::{HashMap, HashSet};

use super::animation::{Interpolation, Property};
use super::gltf::refused;
use super::scene::{
    Alpha, CameraEntry, Description, Material, MeshEntry, Node, Placement, PrimitiveEntry,
    ShapeEntry, Texture,
};
use super::source::{Carried, Channel, Clip, Primitive, Shapes, Skin, Source};
use crate::error::AbyssResult;
use crate::import::{ImportColor, ImportSettings, ImportTextureType, ImportWrap};

/// Whether `source` is a kind of file this reader reads, by its extension.
pub(crate) fn reads(source: &Path) -> bool {
    source.extension().and_then(|extension| extension.to_str()).is_some_and(|extension| {
        extension.eq_ignore_ascii_case("fbx") || extension.eq_ignore_ascii_case("obj")
    })
}

/// Reads `source`, an FBX or an OBJ, whole: everything the import makes the model of.
///
/// # Errors
///
/// [`AbyssError::InvalidMesh`](crate::error::AbyssError::InvalidMesh) for a file that cannot be
/// read, saying why as ufbx does.
pub(crate) fn read(source: &Path, root: Option<&Path>) -> AbyssResult<Source> {
    let scene = open(source)?;
    let turn = Turn::of(&scene);
    let index = node_index(&scene);
    let (description, carried) = describe(source, root, &scene, &turn, &index);
    let primitives = primitives(&scene, &turn);
    let skins = skins(&scene, &turn, &index);
    let (clips, morph_channels) = clips(source, &scene, &turn, &index)?;
    Ok(Source { description, primitives, carried, skins, clips, morph_channels })
}

/// Where each node of `scene` is among the description's nodes, by ufbx's index of it: every node
/// but ufbx's own root, which is the file and not a part of it, in the file's order.
fn node_index(scene: &ufbx::Scene) -> HashMap<u32, usize> {
    scene
        .nodes
        .iter()
        .filter(|node| !node.is_root)
        .enumerate()
        .map(|(at, node)| (node.element.typed_id, at))
        .collect()
}

/// Whether `node` is at the file's top, right under ufbx's root.
fn top(node: &ufbx::Node) -> bool {
    node.parent.as_ref().is_some_and(|parent| parent.is_root)
}

/// `source` read by ufbx, in glTF's terms.
fn open(source: &Path) -> AbyssResult<ufbx::SceneRoot> {
    let path = source.to_str().ok_or_else(|| refused(source, "its path is not Unicode"))?;
    let gltf_axes = ufbx::CoordinateAxes::right_handed_y_up();
    let options = ufbx::LoadOpts {
        target_axes: gltf_axes,
        target_unit_meters: 1.0,
        space_conversion: ufbx::SpaceConversion::ModifyGeometry,
        geometry_transform_handling: ufbx::GeometryTransformHandling::ModifyGeometry,
        inherit_mode_handling: ufbx::InheritModeHandling::Compensate,
        // An OBJ says neither, so it is read as a glTF is: meters, +Y up.
        obj_axes: gltf_axes,
        obj_unit_meters: 1.0,
        // Its `.mtl`, by the name it gives or by its own; a missing one is no failure.
        load_external_files: true,
        ignore_missing_external_files: true,
        obj_search_mtl_by_filename: true,
        ..Default::default()
    };
    ufbx::load_file(path, options).map_err(|error| refused(source, &format!("{error:?}")))
}

/// The turn ufbx put above the file's top nodes to bring its axes to glTF's: a quarter turn or
/// two about an axis, or none.
///
/// Taken into the nodes and meshes, it is the turn applied to the whole model, which keeps every
/// node where it was in the world: each node's transform `L` becomes `R L R^-1` - its translation
/// turned, its rotation turned about, its scale along the turned axes - and each mesh's positions
/// and normals turned. A top node's transform as ufbx gives it is `R L` already, so only `R^-1` is
/// left to take. An inverse bind matrix `G` becomes `R G R^-1` the same way, and each key of a clip
/// is turned as the transform it is a value of.
struct Turn {
    /// The turn, exactly: each entry `-1`, `0` or `1`.
    matrix: Mat3,
    /// The same, as a rotation.
    rotation: Quat,
}

impl Turn {
    fn of(scene: &ufbx::Scene) -> Self {
        let turn = scene.metadata.root_rotation;
        let rotation =
            Quat::from_xyzw(turn.x as f32, turn.y as f32, turn.z as f32, turn.w as f32).normalize();
        // A turn between axes is whole quarter turns, which a matrix says exactly.
        let matrix =
            Mat3::from_cols_array(&Mat3::from_quat(rotation).to_cols_array().map(f32::round));
        Self { rotation: Quat::from_mat3(&matrix), matrix }
    }

    /// A node's transform with the turn taken into it.
    fn node(&self, node: &ufbx::Node) -> ([f32; 3], [f32; 4], [f32; 3]) {
        let transform = &node.local_transform;
        let top = top(node);
        // The rotation with its last part not below zero, the one of its two signs a file writes.
        let rotation = self.rotation(transform.rotation, top);
        let rotation = if rotation.w < 0.0 { -rotation } else { rotation };
        (
            self.translation(transform.translation, top),
            rotation.to_array(),
            self.scale(transform.scale),
        )
    }

    /// Where a node is, with the turn taken into it: as ufbx gives it for a node at the top, which
    /// has it turned already, and turned for any other.
    fn translation(&self, value: ufbx::Vec3, top: bool) -> [f32; 3] {
        let translation = Vec3::from_array(vector(value));
        positive_zero(if top { translation } else { self.matrix * translation }.to_array())
    }

    /// How a node is turned, with the turn taken into it: `q R^-1` for a node at the top, whose `q`
    /// ufbx gives as `R q` already, and `R q R^-1` for any other.
    fn rotation(&self, value: ufbx::Quat, top: bool) -> Quat {
        let rotation =
            Quat::from_xyzw(value.x as f32, value.y as f32, value.z as f32, value.w as f32);
        let undo = self.rotation.inverse();
        if top { rotation * undo } else { self.rotation * rotation * undo }.normalize()
    }

    /// How a node is scaled, along the turned axes.
    fn scale(&self, value: ufbx::Vec3) -> [f32; 3] {
        let scale = Vec3::from_array(vector(value));
        let scaled = self.matrix * Mat3::from_diagonal(scale) * self.matrix.transpose();
        [scaled.x_axis.x, scaled.y_axis.y, scaled.z_axis.z]
    }

    /// A node's camera: its field of view from foot to head as ufbx works it out from its lens -
    /// from its focal length and its film's height where ufbx gives none, as a file saying little
    /// leaves it, and Bevy's own where neither says - or the height of an orthographic one's view,
    /// and its planes, in meters as ufbx converts them;
    /// and the turn from the engine's camera to it, which looks along its node's +X with +Y up
    /// (`ufbx.c:23714-23718`) - a quarter turn about Y - in the node as the turn leaves it.
    fn camera(&self, camera: &ufbx::Camera) -> CameraEntry {
        let perspective = camera.projection_mode == ufbx::ProjectionMode::Perspective;
        let view = self.rotation * Quat::from_rotation_y(-core::f32::consts::FRAC_PI_2);
        CameraEntry {
            fov: perspective.then(|| {
                let given = (camera.field_of_view_deg.y as f32).to_radians();
                let film = camera.film_size_inch.y as f32 * 25.4;
                let lens = camera.focal_length_mm as f32;
                let worked = 2.0 * (film * 0.5 / lens).atan();
                [given, worked]
                    .into_iter()
                    .find(|fov| fov.is_finite() && *fov > 1e-3 && *fov < core::f32::consts::PI)
                    .unwrap_or(core::f32::consts::FRAC_PI_4)
            }),
            height: camera.orthographic_size.y as f32,
            near: camera.near_plane as f32,
            far: camera.far_plane as f32,
            view: view.normalize().to_array(),
        }
    }

    /// An inverse bind matrix with the turn taken into it.
    fn bind(&self, value: &ufbx::Matrix) -> Mat4 {
        let turn = Mat4::from_mat3(self.matrix);
        turn * matrix(value) * turn.transpose()
    }

    /// A position or a normal of a mesh with the turn taken into it.
    fn vector(&self, value: ufbx::Vec3) -> [f32; 3] {
        positive_zero((self.matrix * Vec3::from_array(vector(value))).to_array())
    }
}

/// Each `-0.0` a turn left in a vector made `0.0`, the zero a file writes.
fn positive_zero(value: [f32; 3]) -> [f32; 3] {
    value.map(|part| part + 0.0)
}

/// What `scene` says besides its meshes, and the bytes of each image it carries, by texture.
fn describe(
    source: &Path,
    root: Option<&Path>,
    scene: &ufbx::Scene,
    turn: &Turn,
    index: &HashMap<u32, usize>,
) -> (Description, Vec<Carried>) {
    let kept: Vec<&ufbx::Node> =
        scene.nodes.iter().map(|node| &**node).filter(|node| !node.is_root).collect();

    let nodes = kept
        .iter()
        .enumerate()
        .map(|(at, node)| {
            let (translation, rotation, scale) = turn.node(node);
            Node {
                name: if node.element.name.is_empty() {
                    format!("Node{at}")
                } else {
                    node.element.name.to_string()
                },
                translation,
                rotation,
                scale,
                mesh: node.mesh.as_ref().map(|mesh| mesh.element.typed_id as usize),
                children: node
                    .children
                    .iter()
                    .filter_map(|child| index.get(&child.element.typed_id).copied())
                    .collect(),
                camera: node.camera.as_ref().map(|camera| turn.camera(camera)),
            }
        })
        .collect();

    let roots = scene
        .root_node
        .children
        .iter()
        .filter_map(|child| index.get(&child.element.typed_id).copied())
        .collect();

    let meshes = scene
        .meshes
        .iter()
        .map(|mesh| {
            let name = mesh_name(mesh);
            MeshEntry {
                name: (!name.is_empty()).then(|| name.clone()),
                primitives: parts(mesh)
                    .map(|(part, material)| PrimitiveEntry {
                        label: label(mesh, part),
                        name: match material {
                            Some(material) if !material.element.name.is_empty() => {
                                format!("{}.{}", mesh_label(&name), material.element.name)
                            }
                            _ => mesh_label(&name).to_owned(),
                        },
                        material: material.map(|material| material.element.typed_id as usize),
                    })
                    .collect(),
                shapes: blend_channels(mesh)
                    .map(|(channel, _)| ShapeEntry {
                        name: channel.element.name.to_string(),
                        weight: channel.weight as f32,
                    })
                    .collect(),
            }
        })
        .collect();

    // The materials drawing a part of a mesh with vertex colors, by index, and none for the
    // default.
    let colored: std::collections::HashSet<Option<usize>> = scene
        .meshes
        .iter()
        .filter(|mesh| mesh.vertex_color.exists)
        .flat_map(|mesh| {
            parts(mesh)
                .map(|(_, material)| material.map(|material| material.element.typed_id as usize))
                .collect::<Vec<_>>()
        })
        .collect();
    let mut materials: Vec<Material> = scene
        .materials
        .iter()
        .map(|material| {
            describe_material(material, colored.contains(&Some(material.element.typed_id as usize)))
        })
        .collect();

    // What each texture is used as, which is what it is read as.
    let mut normal = std::collections::HashSet::<u32>::new();
    let mut linear = std::collections::HashSet::<u32>::new();
    for material in &scene.materials {
        if let Some(texture) = &material.pbr.normal_map.texture {
            normal.insert(texture.element.typed_id);
        }
        if let Some(texture) = &material.pbr.ambient_occlusion.texture {
            linear.insert(texture.element.typed_id);
        }
    }

    let folder = source.parent().unwrap_or(Path::new(""));
    let (mut textures, mut carried): (Vec<Texture>, Vec<Carried>) = scene
        .textures
        .iter()
        .map(|texture| {
            let at = texture.element.typed_id;
            let mut settings = ImportSettings::NOTHING_SAID;
            if normal.contains(&at) {
                settings.texture_type = ImportTextureType::NormalMap as u32;
            }
            if linear.contains(&at) {
                settings.color = ImportColor::Linear as u32;
            }
            let wrap = |mode| match mode {
                ufbx::WrapMode::Clamp => ImportWrap::Clamp,
                ufbx::WrapMode::Repeat => ImportWrap::Repeat,
            };
            (settings.wrap, settings.wrap_v) =
                super::said_wraps(wrap(texture.wrap_u), wrap(texture.wrap_v));
            let label = format!("Texture{at}");
            let name = Some(texture.element.name.to_string())
                .filter(|name| !name.is_empty())
                .or_else(|| {
                    [&texture.relative_filename, &texture.filename]
                        .into_iter()
                        .find_map(|file| super::labels::file_name(file))
                });

            if texture.type_ != ufbx::TextureType::File {
                let entry = Texture {
                    name,
                    label,
                    file: None,
                    settings,
                    problem: Some(format!(
                        "it is a {:?} texture, which is not read: only an image is",
                        texture.type_
                    )),
                    packed_from: Vec::new(),
                };
                return (entry, None);
            }

            // Carried inside the file, as an FBX may: imported as a glTF's is.
            let content = carried_bytes(texture);
            if !content.is_empty() {
                let entry = Texture {
                    name,
                    label,
                    file: None,
                    settings,
                    problem: None,
                    packed_from: Vec::new(),
                };
                return (entry, Some(signed(content, texture)));
            }

            let (file, problem) = found(folder, texture);
            (Texture { name, label, file, settings, problem, packed_from: Vec::new() }, None)
        })
        .unzip();

    pack_maps(scene, folder, root, &mut materials, &mut textures, &mut carried);

    let description = Description {
        scene: None,
        roots,
        nodes,
        meshes,
        materials,
        default_vertex_colors: colored.contains(&None),
        textures,
        clips: Vec::new(),
        paths: Vec::new(),
        root_bone: None,
        takes: Vec::new(),
        skins: Vec::new(),
        morph_channels: 0,
    };
    (description, carried)
}

/// A mesh's name: its own, or that of the first node drawing it, or nothing.
fn mesh_name(mesh: &ufbx::Mesh) -> String {
    if !mesh.element.name.is_empty() {
        return mesh.element.name.to_string();
    }
    mesh.element
        .instances
        .iter()
        .next()
        .map(|node| node.element.name.to_string())
        .unwrap_or_default()
}

/// What a primitive's name starts with, as a glTF loader names one: its mesh's name, or `Mesh`.
fn mesh_label(name: &str) -> &str {
    if name.is_empty() { "Mesh" } else { name }
}

/// `Mesh0/Primitive0`: the mesh's place in the file and the part's place on the mesh.
fn label(mesh: &ufbx::Mesh, part: usize) -> String {
    format!("Mesh{}/Primitive{part}", mesh.element.typed_id)
}

/// Each part of a mesh that has a triangle to draw, by its place, with the material it is drawn
/// with.
fn parts(mesh: &ufbx::Mesh) -> impl Iterator<Item = (usize, Option<&ufbx::Material>)> {
    mesh.material_parts
        .iter()
        .enumerate()
        .filter(|(_, part)| part.num_triangles > 0)
        .map(|(at, _)| (at, mesh.materials.get(at).map(|material| &**material)))
}

/// One material's numbers, as ufbx makes a physically based material of it.
fn describe_material(material: &ufbx::Material, vertex_colors: bool) -> Material {
    let pbr = &material.pbr;
    let value = |map: &ufbx::MaterialMap, otherwise: f32| {
        if map.has_value { map.value_vec4.x as f32 } else { otherwise }
    };

    // A color nothing said is white, as a material with no color is drawn.
    let color = if pbr.base_color.has_value {
        let factor = value(&pbr.base_factor, 1.0);
        let [red, green, blue] =
            [pbr.base_color.value_vec4.x, pbr.base_color.value_vec4.y, pbr.base_color.value_vec4.z];
        [red as f32 * factor, green as f32 * factor, blue as f32 * factor]
    } else {
        [1.0, 1.0, 1.0]
    };
    let opacity = value(&pbr.opacity, 1.0).clamp(0.0, 1.0);
    // An image linked to what the surface lets through, as an exporter links the base color's to
    // `TransparentColor` for a face painted on with its alpha: blended, as the alpha says.
    let see_through =
        [&material.fbx.transparency_color, &material.fbx.transparency_factor, &pbr.opacity]
            .iter()
            .any(|map| map.texture.is_some());
    let emissive = if pbr.emission_color.has_value {
        let factor = value(&pbr.emission_factor, 1.0);
        let light = &pbr.emission_color.value_vec4;
        [light.x as f32 * factor, light.y as f32 * factor, light.z as f32 * factor]
    } else {
        [0.0, 0.0, 0.0]
    };
    let placed = |map: &ufbx::MaterialMap| {
        map.texture.as_ref().filter(|texture| texture.has_uv_transform).map(|texture| {
            let m = &texture.uv_to_texture;
            placement_of([m.m00, m.m01, m.m03, m.m10, m.m11, m.m13])
        })
    };

    let label = format!("Material{}", material.element.typed_id);
    let named = material.element.name.to_string();
    let placement = Placement::of(
        if named.is_empty() { &label } else { &named },
        &[
            placed(&pbr.base_color),
            placed(&pbr.normal_map),
            placed(&pbr.emission_color),
            placed(&pbr.ambient_occlusion),
            placed(&pbr.roughness),
            placed(&pbr.glossiness),
            placed(&pbr.metalness),
        ],
    );

    // A material that says glossiness rather than roughness, as 3ds Max's may, has its roughness
    // emptied and its glossiness said instead (ufbx 0.23.1, `ufbx.c:20200-20212`).
    let roughness = if material.features.roughness_as_glossiness.enabled {
        1.0 - value(&pbr.glossiness, 0.0)
    } else {
        // A surface that says nothing of its shine, as a Lambert says nothing, is matte.
        value(&pbr.roughness, 1.0)
    };

    Material {
        name: (!material.element.name.is_empty()).then(|| material.element.name.to_string()),
        label,
        base_color: [color[0], color[1], color[2], opacity],
        base_color_texture: linked(&pbr.base_color),
        metallic: value(&pbr.metalness, 0.0),
        roughness: roughness.clamp(0.0, 1.0),
        // Packed from the maps it links, once the textures are known; see [`pack_maps`].
        metallic_roughness_texture: None,
        normal_texture: linked(&pbr.normal_map),
        occlusion_texture: linked(&pbr.ambient_occlusion),
        emissive,
        emissive_texture: linked(&pbr.emission_color),
        alpha: if opacity < 1.0 || see_through { Alpha::Blend } else { Alpha::Opaque },
        alpha_cutoff: 0.5,
        double_sided: material.features.double_sided.enabled,
        unlit: material.features.unlit.enabled,
        vertex_colors,
        tiling: placement.tiling,
        offset: placement.offset,
        // An FBX mesh's first UV set is the one read.
        uv1_textures: 0,
    }
}

/// The texture a material links to `map`, by its index, where it uses it: a texture enabled, or
/// one linked to a property with no value of its own.
fn linked(map: &ufbx::MaterialMap) -> Option<usize> {
    map.texture
        .as_ref()
        .filter(|_| map.texture_enabled || !map.has_value)
        .map(|texture| texture.element.typed_id as usize)
}

/// The maps a material links that a metallic-roughness texture is packed from, each by its
/// texture's index: its roughness, and whether it is read turned over, and its metalness.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
struct Maps {
    rough: Option<(usize, bool)>,
    metal: Option<usize>,
}

impl Maps {
    /// What `material` links: its roughness map as it is; or, where it links none, a map of its
    /// shininess or glossiness, turned over - lighter the shinier, as a Phong's shininess map of an
    /// FBX or an OBJ's `map_Ns` is, and a glossiness map of 3ds Max - and its metalness map. None
    /// where it links neither.
    fn of(material: &ufbx::Material) -> Option<Self> {
        let pbr = &material.pbr;
        // ufbx reads a Phong's shininess as roughness, its map too (`ufbx.c:19509-19510` and
        // `:19823`), where Blender writes its roughness map, as it is, into the same property and
        // is told apart by its own shader (`:19813-19814`).
        let rough = linked(&pbr.roughness)
            .map(|at| {
                let shininess = material.shader_type != ufbx::ShaderType::BlenderPhong
                    && linked(&material.fbx.specular_exponent) == Some(at);
                (at, shininess)
            })
            .or_else(|| linked(&pbr.glossiness).map(|at| (at, true)));
        let metal = linked(&pbr.metalness);
        (rough.is_some() || metal.is_some()).then_some(Self { rough, metal })
    }
}

/// Each material's roughness and metalness maps, where it links either, packed into one image the
/// model carries as a texture of its own, listed after the file's, which its metallic-roughness
/// texture is: roughness in green, metalness in blue, both read as gray, one where a map is not
/// linked or cannot be read, and red and alpha one (see [`crate::texture::packed`]). Materials
/// that link the same maps share one. A map linked is the property's value, so the material's
/// number for it is one and the map says it all; one not linked keeps the material's number. One
/// image linked as both, roughness as it is, is packed already, as an exporter writes an image
/// with occlusion, roughness and metalness, and is the texture as it is.
///
/// A map is read from the image the model carries, or from its file; and one in a file found
/// neither where the file says nor beside the model, by its name nearest the model under `root`,
/// the asset root, as the editor finds an image a model names ([`nearest`]), its texture then
/// naming where. One that cannot be read is left out, and the log says so; where neither can be,
/// the texture is listed with why and the model carries no image for it.
fn pack_maps(
    scene: &ufbx::Scene,
    folder: &Path,
    root: Option<&Path>,
    materials: &mut [Material],
    textures: &mut Vec<Texture>,
    carried: &mut Vec<Carried>,
) {
    use crate::texture::packed::{ChannelSource, Fill};

    let mut decoded: HashMap<usize, Option<image::Rgba32FImage>> = HashMap::default();
    let mut made: HashMap<Maps, usize> = HashMap::default();
    let mut images: Option<Vec<String>> = None;

    for (material, described) in scene.materials.iter().zip(materials.iter_mut()) {
        let Some(maps) = Maps::of(material) else {
            continue;
        };
        if let Maps { rough: Some((rough, false)), metal: Some(metal) } = maps
            && rough == metal
        {
            described.metallic_roughness_texture = Some(rough);
            described.roughness = 1.0;
            described.metallic = 1.0;
            continue;
        }

        let mut readable = |at: usize| {
            decoded
                .entry(at)
                .or_insert_with(|| {
                    let read = read_map(at, folder, root, textures, carried, &mut images);
                    if let Err(why) = &read {
                        bevy_log::warn!(
                            "The material `{}` is drawn without its map `{}`: {why}",
                            described.name.as_deref().unwrap_or(&described.label),
                            textures.get(at).map_or("?", |texture| texture.label.as_str())
                        );
                    }
                    read.ok()
                })
                .is_some()
        };
        let read = Maps {
            rough: maps.rough.filter(|&(at, _)| readable(at)),
            metal: maps.metal.filter(|&at| readable(at)),
        };

        // Listed whether or not its maps could be read, so the editor knows to import the model
        // again when one that was not found is put in the project.
        let at = *made.entry(maps).or_insert_with(|| {
            let first = maps.rough.map_or(maps.metal, |(at, _)| Some(at)).unwrap_or_default();
            let mut settings = ImportSettings::NOTHING_SAID;
            settings.color = ImportColor::Linear as u32;
            settings.wrap = textures[first].settings.wrap;
            settings.wrap_v = textures[first].settings.wrap_v;
            let at = textures.len();
            let unread = read.rough.is_none() && read.metal.is_none();
            textures.push(Texture {
                name: None,
                label: format!("Texture{at}"),
                file: None,
                settings,
                problem: unread
                    .then(|| "none of the maps it is packed from could be read".to_owned()),
                packed_from: maps.rough.map(|(at, _)| at).into_iter().chain(maps.metal).collect(),
            });
            if unread {
                carried.push(None);
                return at;
            }

            let fill =
                |at: Option<usize>, invert: bool| match at.and_then(|at| decoded[&at].as_ref()) {
                    Some(image) => Fill::Read { image, from: ChannelSource::Gray, invert },
                    None => Fill::Value(1.0),
                };
            let packed = crate::texture::packed::pack(&[
                Fill::Value(1.0),
                fill(read.rough.map(|(at, _)| at), read.rough.is_some_and(|(_, invert)| invert)),
                fill(read.metal, false),
                Fill::Value(1.0),
            ]);
            carried.push(Some(crate::texture::packed::png(&packed)));
            at
        });
        if read.rough.is_none() && read.metal.is_none() {
            continue;
        }

        described.metallic_roughness_texture = Some(at);
        if read.rough.is_some() {
            described.roughness = 1.0;
        }
        if read.metal.is_some() {
            described.metallic = 1.0;
        }
    }
}

/// The image of the texture at `at`, its numbers as stored: the one the model carries, or the one
/// in its file, found by its name under `root` where it is not where the file says (its texture
/// then naming where it is); or why it cannot be had.
fn read_map(
    at: usize,
    folder: &Path,
    root: Option<&Path>,
    textures: &mut [Texture],
    carried: &[Carried],
    images: &mut Option<Vec<String>>,
) -> Result<image::Rgba32FImage, String> {
    use crate::texture::packed::{decode_bytes, decode_file};

    match carried.get(at) {
        Some(Some(Ok(bytes))) => return decode_bytes(bytes),
        Some(Some(Err(why))) => return Err(why.clone()),
        _ => {}
    }
    let texture = textures.get_mut(at).ok_or("the file names no such texture")?;
    let file = texture
        .file
        .clone()
        .ok_or_else(|| texture.problem.clone().unwrap_or_else(|| "it names no image".to_owned()))?;
    if texture.problem.is_none() {
        return decode_file(&folder.join(&file));
    }

    let found = root.and_then(|root| nearest(root, folder, &file, images));
    let Some(found) = found else {
        return Err(texture.problem.clone().unwrap_or_default());
    };
    texture.file = Some(relative(folder, &found));
    texture.problem = None;
    decode_file(&found)
}

/// The image named as `said` names one nearest `folder` under `root`, its whole path, as the editor
/// finds an image a model names that is not where it says (`ModelImages.Find`, in `Abyss.Core`):
/// of that name, or of its name with another image's extension where none has it; then the one
/// fewest folders up from the model's, then fewest down, then the first by its path. None where
/// `folder` is not under `root`, or no image is named so. The images under `root` are listed the
/// first time, into `images`, and kept for the next.
fn nearest(
    root: &Path,
    folder: &Path,
    said: &str,
    images: &mut Option<Vec<String>>,
) -> Option<PathBuf> {
    let name = file_name(said)?;
    let stem = name.rsplit_once('.').map_or(name.as_str(), |(stem, _)| stem);
    let from: Vec<String> = folder
        .strip_prefix(root)
        .ok()?
        .components()
        .map(|part| part.as_os_str().to_string_lossy().to_lowercase())
        .collect();

    let listed = images.get_or_insert_with(|| images_under(root));
    let mut best: Option<((usize, usize, usize), &String)> = None;
    for path in listed.iter() {
        let (parent, found) = path.rsplit_once('/').unwrap_or(("", path));
        let ending = if found.eq_ignore_ascii_case(&name) {
            0
        } else if found.rsplit_once('.').is_some_and(|(other, _)| other.eq_ignore_ascii_case(stem))
        {
            1
        } else {
            continue;
        };
        let to: Vec<String> =
            parent.split('/').filter(|part| !part.is_empty()).map(str::to_lowercase).collect();
        let shared = from.iter().zip(&to).take_while(|(a, b)| a == b).count();
        let rank = (ending, from.len() - shared, to.len() - shared);
        if best.is_none_or(|(held, by)| rank < held || (rank == held && path < by)) {
            best = Some((rank, path));
        }
    }
    best.map(|(_, path)| root.join(path))
}

/// Every image file under `root`, by its path from it with `/` between its folders, the folders
/// whose names start with a dot left out.
fn images_under(root: &Path) -> Vec<String> {
    const IMAGES: [&str; 8] = ["png", "jpg", "jpeg", "bmp", "tga", "webp", "hdr", "exr"];

    let mut found = Vec::new();
    let mut waiting = vec![(root.to_path_buf(), String::new())];
    while let Some((folder, under)) = waiting.pop() {
        let Ok(entries) = std::fs::read_dir(&folder) else {
            continue;
        };
        for entry in entries.flatten() {
            let name = entry.file_name().to_string_lossy().into_owned();
            let path = if under.is_empty() { name.clone() } else { format!("{under}/{name}") };
            match entry.file_type() {
                Ok(kind) if kind.is_dir() && !name.starts_with('.') => {
                    waiting.push((entry.path(), path));
                }
                Ok(kind)
                    if kind.is_file()
                        && name.rsplit_once('.').is_some_and(|(_, extension)| {
                            IMAGES.iter().any(|image| extension.eq_ignore_ascii_case(image))
                        }) =>
                {
                    found.push(path);
                }
                _ => {}
            }
        }
    }
    found
}

/// Where an FBX texture's UV transform lays it in the engine's UVs, from ufbx's `uv_to_texture`
/// (`m00`, `m01`, `m03`, `m10`, `m11`, `m13`): a mesh's UV to where its texture is read, V up
/// from the bottom in both as FBX keeps them. The import turns V over as it reads a mesh
/// (`1 - v`, in [`primitives`]), and an image is read top down, so V's scale stays and
/// its move becomes `1 - m11 - m13`, which keeps the texture's top where the file has it. A turn
/// is measured and left to [`Placement::of`] to say; its scale is then each column's length.
pub(crate) fn placement_of([m00, m01, m03, m10, m11, m13]: [f64; 6]) -> Placement {
    let turn = m10.atan2(m00).to_degrees();
    let (across, down) =
        if turn.abs() > 0.01 { (m00.hypot(m10), m01.hypot(m11)) } else { (m00, m11) };
    Placement {
        tiling: [across as f32, down as f32],
        offset: [m03 as f32, (1.0 - down - m13) as f32],
        turn: turn as f32,
    }
}

/// The bytes of an image a file carries, as the importer can tell what kind of image it is: as they
/// are, or - for a TGA, whose bytes begin with nothing that says so - written again as a PNG.
fn signed(content: &[u8], texture: &ufbx::Texture) -> Result<Vec<u8>, String> {
    let named = [&texture.filename, &texture.relative_filename, &texture.absolute_filename];
    let tga = named.iter().any(|name| name.to_ascii_lowercase().ends_with(".tga"));
    if !tga || image::guess_format(content).is_ok() {
        return Ok(content.to_vec());
    }

    let decoded = image::load_from_memory_with_format(content, image::ImageFormat::Tga)
        .map_err(|error| format!("its TGA: {error}"))?;
    let mut png = Vec::new();
    decoded
        .write_to(&mut std::io::Cursor::new(&mut png), image::ImageFormat::Png)
        .map_err(|error| format!("its TGA, written again: {error}"))?;
    Ok(png)
}

/// The bytes of an image a texture's file carries inside it, or none.
fn carried_bytes(texture: &ufbx::Texture) -> &[u8] {
    if !texture.content.is_empty() {
        return &texture.content;
    }
    texture.video.as_ref().map_or(&[], |video| &video.content)
}

/// Where a texture's image is, relative to the model's folder - where the file says it is
/// relative to the model, where it says it was, or its name beside the model - and why, for one
/// found nowhere, which is named beside the model all the same, so an image put there later is
/// found.
fn found(folder: &Path, texture: &ufbx::Texture) -> (Option<String>, Option<String>) {
    let said = [&texture.filename, &texture.absolute_filename, &texture.relative_filename]
        .into_iter()
        .map(|name| name.to_string())
        .filter(|name| !name.is_empty())
        .collect::<Vec<_>>();
    let Some(name) = said.iter().find_map(|name| file_name(name)) else {
        return (None, Some("a texture names no image".to_owned()));
    };

    let mut candidates: Vec<PathBuf> = said.iter().map(|name| folder.join(name)).collect();
    candidates.push(folder.join(&name));
    match candidates.iter().find(|candidate| candidate.is_file()) {
        Some(file) => (Some(relative(folder, file)), None),
        None => (
            Some(name.clone()),
            Some(format!("its image {name} is neither where the file says nor beside the model")),
        ),
    }
}

/// The last part of a path written on any machine, by either separator.
fn file_name(name: &str) -> Option<String> {
    name.rsplit(['/', '\\']).next().filter(|last| !last.is_empty()).map(ToOwned::to_owned)
}

/// `file` relative to `folder`, with `/` between its parts, going up with `..` where it must.
fn relative(folder: &Path, file: &Path) -> String {
    let parts = |path: &Path| -> Vec<String> {
        let whole = std::path::absolute(path).unwrap_or_else(|_| path.to_path_buf());
        let mut parts: Vec<String> = Vec::new();
        for component in whole.components() {
            match component {
                Component::ParentDir => {
                    parts.pop();
                }
                Component::CurDir => {}
                other => parts.push(other.as_os_str().to_string_lossy().into_owned()),
            }
        }
        parts
    };
    let (from, to) = (parts(folder), parts(file));
    let shared = from.iter().zip(&to).take_while(|(a, b)| a.eq_ignore_ascii_case(b)).count();
    std::iter::repeat_n("..".to_owned(), from.len() - shared)
        .chain(to[shared..].iter().cloned())
        .collect::<Vec<_>>()
        .join("/")
}

/// Every primitive of `scene`, mesh by mesh, each part a mesh of triangles: a vertex for each
/// corner that differs from every other in its position, normal, texture coordinate or color - the
/// bones holding it going with its position - and, for a skinned mesh, the joints each vertex is
/// held by and how much each holds it.
fn primitives(scene: &ufbx::Scene, turn: &Turn) -> Vec<Primitive> {
    let mut made = Vec::new();
    let mut corners = Vec::new();

    for mesh in &scene.meshes {
        let name = mesh_name(mesh);
        let skin = skin_of(mesh);
        for (at, _) in parts(mesh) {
            let part = &mesh.material_parts[at];
            let mut vertices = HashMap::<[u32; 4], u32>::default();
            let mut positions = Vec::<[f32; 3]>::new();
            let mut normals = Vec::<[f32; 3]>::new();
            let mut uvs = Vec::<[f32; 2]>::new();
            let mut colors = Vec::<[f32; 4]>::new();
            let mut joints = Vec::<[u16; 4]>::new();
            let mut weights = Vec::<[f32; 4]>::new();
            let mut indices = Vec::<u32>::new();
            // The file's vertex each made one is of, which a blend shape's offsets are by.
            let mut sources = Vec::<u32>::new();

            for &face in part.face_indices.iter() {
                let face = mesh.faces[face as usize];
                if face.num_indices < 3 {
                    continue;
                }
                corners.clear();
                ufbx::triangulate_face_vec(&mut corners, mesh, face);
                for &corner in &corners {
                    let corner = corner as usize;
                    let of = |attribute: &ufbx::VertexVec3| {
                        if attribute.exists { attribute.indices[corner] } else { u32::MAX }
                    };
                    let key = [
                        mesh.vertex_position.indices[corner],
                        of(&mesh.vertex_normal),
                        if mesh.vertex_uv.exists {
                            mesh.vertex_uv.indices[corner]
                        } else {
                            u32::MAX
                        },
                        if mesh.vertex_color.exists {
                            mesh.vertex_color.indices[corner]
                        } else {
                            u32::MAX
                        },
                    ];
                    let next = positions.len() as u32;
                    let index = *vertices.entry(key).or_insert_with(|| {
                        sources.push(key[0]);
                        positions.push(turn.vector(mesh.vertex_position[corner]));
                        if mesh.vertex_normal.exists {
                            normals.push(turn.vector(mesh.vertex_normal[corner]));
                        }
                        if mesh.vertex_uv.exists {
                            let uv = mesh.vertex_uv[corner];
                            uvs.push([uv.x as f32, 1.0 - uv.y as f32]);
                        }
                        if mesh.vertex_color.exists {
                            let color = mesh.vertex_color[corner];
                            colors.push([
                                color.x as f32,
                                color.y as f32,
                                color.z as f32,
                                color.w as f32,
                            ]);
                        }
                        if let Some(skin) = skin {
                            // Held by no bone: by the joint after its clusters, its mesh's node.
                            let (joint, weight) = influences(skin, key[0] as usize).unwrap_or((
                                [skin.clusters.len() as u16, 0, 0, 0],
                                [1.0, 0.0, 0.0, 0.0],
                            ));
                            joints.push(joint);
                            weights.push(weight);
                        }
                        next
                    });
                    indices.push(index);
                }
            }

            let mut primitive =
                Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::default());
            primitive.insert_attribute(
                Mesh::ATTRIBUTE_POSITION,
                VertexAttributeValues::Float32x3(positions),
            );
            if mesh.vertex_normal.exists {
                primitive.insert_attribute(Mesh::ATTRIBUTE_NORMAL, normals);
            }
            if mesh.vertex_uv.exists {
                primitive.insert_attribute(Mesh::ATTRIBUTE_UV_0, uvs);
            }
            if mesh.vertex_color.exists {
                primitive.insert_attribute(Mesh::ATTRIBUTE_COLOR, colors);
            }
            if skin.is_some() {
                primitive.insert_attribute(
                    Mesh::ATTRIBUTE_JOINT_INDEX,
                    VertexAttributeValues::Uint16x4(joints),
                );
                primitive.insert_attribute(Mesh::ATTRIBUTE_JOINT_WEIGHT, weights);
            }
            primitive.insert_indices(Indices::U32(indices));

            // Each blend shape's frames' offsets at the file's vertex each vertex is of, turned as
            // it is: each frame whole, made the change from the one before it once the normals
            // are (see `super::split`).
            let mut shapes = Shapes::default();
            for (of, (_, frames)) in blend_channels(mesh).enumerate() {
                for (weight, shape) in frames {
                    shapes.normals.push(!shape.normal_offsets.is_empty());
                    shapes.frames.push((of, weight));
                    for &vertex in &sources {
                        let offset = ufbx::get_blend_shape_offset_index(shape, vertex as usize);
                        let at = |offsets: &ufbx::List<ufbx::Vec3>| {
                            offsets
                                .get(offset as usize)
                                .map_or(Vec3::ZERO, |value| Vec3::from(turn.vector(*value)))
                        };
                        shapes.changes.push(if offset == u32::MAX {
                            MorphAttributes::default()
                        } else {
                            MorphAttributes::new(
                                at(&shape.position_offsets),
                                at(&shape.normal_offsets),
                                Vec3::ZERO,
                            )
                        });
                    }
                    shapes.count += 1;
                }
            }

            made.push(Primitive {
                label: label(mesh, at),
                name: name.clone(),
                mesh: primitive,
                shapes,
            });
        }
    }

    made
}

/// `mesh`'s blend shapes, each a channel of its blend deformers, in the order they come, with its
/// frames: the shape it reaches at each weight but 0, its full one at 1 and any in-between, -1
/// among them, in the order Bevy's targets draw them ([`crate::shapes::ordered`]). A channel of no
/// frames is left out.
fn blend_channels(
    mesh: &ufbx::Mesh,
) -> impl Iterator<Item = (&ufbx::BlendChannel, Vec<(f32, &ufbx::BlendShape)>)> {
    mesh.blend_deformers.iter().flat_map(|deformer| deformer.channels.iter()).filter_map(
        |channel| {
            let keys: Vec<(f32, &ufbx::BlendShape)> = if channel.keyframes.is_empty() {
                channel.target_shape.as_deref().map(|shape| (1.0, shape)).into_iter().collect()
            } else {
                channel
                    .keyframes
                    .iter()
                    .map(|key| (key.target_weight as f32, &*key.shape))
                    .collect()
            };
            let frames: Vec<(f32, &ufbx::BlendShape)> =
                crate::shapes::ordered(keys.iter().map(|&(weight, _)| weight))
                    .into_iter()
                    .filter_map(|weight| keys.iter().find(|&&(at, _)| at == weight).copied())
                    .collect();
            (!frames.is_empty()).then_some((&**channel, frames))
        },
    )
}

/// The weights of Bevy's targets drawing a channel whose frames are at `frames`, in their order,
/// where its weight is `weight`; see [`crate::shapes::Segment`].
fn spread(frames: &[f32], weight: f32) -> impl Iterator<Item = f32> {
    crate::shapes::segments(frames).into_iter().map(move |segment| segment.weight(weight))
}

/// A channel of blend shapes' weights for each node drawing a mesh whose shapes `percents` moves:
/// the weights of Bevy's targets drawing its shapes ([`spread`]) at every time one of them has a
/// key, or one of them passes one of its frames between two - so that a target's weight, straight
/// from one key to the next, is what its shape's makes it all the way - each shape's read off its
/// own keys, and where it has none, the weight the file sets it at.
fn weights(
    scene: &ufbx::Scene,
    index: &HashMap<u32, usize>,
    percents: &HashMap<u32, Vec<(f32, f32)>>,
) -> Vec<Channel> {
    if percents.is_empty() {
        return Vec::new();
    }

    let mut channels = Vec::new();
    for node in scene.nodes.iter() {
        let (Some(mesh), Some(&at)) = (node.mesh.as_ref(), index.get(&node.element.typed_id))
        else {
            continue;
        };
        let shapes: Vec<(&ufbx::BlendChannel, Vec<f32>)> = blend_channels(mesh)
            .map(|(channel, frames)| (channel, frames.iter().map(|&(weight, _)| weight).collect()))
            .collect();
        let keyed = |channel: &ufbx::BlendChannel| percents.get(&channel.element.element_id);
        let mut times: Vec<f32> = Vec::new();
        for (channel, frames) in &shapes {
            let Some(keys) = keyed(channel) else {
                continue;
            };
            times.extend(keys.iter().map(|&(time, _)| time));
            for pair in keys.windows(2) {
                let ((from, a), (to, b)) = (pair[0], pair[1]);
                for &frame in frames.iter().chain([&0.0]) {
                    if (a < frame && frame < b) || (b < frame && frame < a) {
                        times.push(from + (to - from) * (frame - a) / (b - a));
                    }
                }
            }
        }
        if times.is_empty() {
            continue;
        }
        times.sort_by(f32::total_cmp);
        times.dedup();

        let values = times
            .iter()
            .flat_map(|&time| {
                shapes.iter().flat_map(move |(channel, frames)| {
                    let weight = match keyed(channel) {
                        Some(keys) => sampled(keys, time),
                        None => channel.weight as f32,
                    };
                    spread(frames, weight)
                })
            })
            .collect();
        channels.push(Channel {
            node: at,
            property: Property::Weights,
            interpolation: Interpolation::Linear,
            times,
            values,
        });
    }
    channels
}

/// The value at `time` of keys in the order of their times, straight between each two and held
/// past the first and the last.
fn sampled(keys: &[(f32, f32)], time: f32) -> f32 {
    let after = keys.partition_point(|&(at, _)| at <= time);
    match (after.checked_sub(1).map(|before| keys[before]), keys.get(after)) {
        (Some((from, a)), Some(&(to, b))) if to > from => a + (b - a) * (time - from) / (to - from),
        (Some((_, value)), _) | (None, Some(&(_, value))) => value,
        (None, None) => 0.0,
    }
}

/// The skin `mesh` is drawn with: its first, as ufbx's own skinning draws one with more
/// (`ufbx.c:25126-25129`).
fn skin_of(mesh: &ufbx::Mesh) -> Option<&ufbx::SkinDeformer> {
    mesh.skin_deformers.first().map(|skin| &**skin)
}

/// The four bones of `skin` that hold `vertex` the most, by their clusters, and how much each
/// holds it, the four making a whole - ufbx lists them strongest first (`ufbx.h:1956-1959`) -
/// or none for a vertex no bone holds.
fn influences(skin: &ufbx::SkinDeformer, vertex: usize) -> Option<([u16; 4], [f32; 4])> {
    let held = skin.vertices.get(vertex)?;
    let begin = held.weight_begin as usize;
    let strongest = skin.weights.get(begin..begin + (held.num_weights as usize).min(4))?;
    let whole: f32 = strongest.iter().map(|weight| weight.weight as f32).sum();
    if whole <= 0.0 {
        return None;
    }

    let (mut joints, mut weights) = ([0; 4], [0.0; 4]);
    for (at, weight) in strongest.iter().enumerate() {
        joints[at] = weight.cluster_index as u16;
        weights[at] = weight.weight as f32 / whole;
    }
    Some((joints, weights))
}

/// Each skin of `scene`, in the file's order: a joint for each of its clusters, bound by the
/// cluster's `geometry_to_bone` turned with the model; one more, the node drawing its mesh bound
/// where it is, where a vertex is held by no bone; then each bone that is no skin's joint by then,
/// of the first skin whose bones share its topmost bone, bound where it stands; and the primitives
/// drawn with it.
fn skins(scene: &ufbx::Scene, turn: &Turn, index: &HashMap<u32, usize>) -> Vec<Skin> {
    let mut skins = clustered(scene, turn, index);

    // The topmost bone each skin's clusters' bones are under.
    let tops: Vec<HashSet<u32>> = scene
        .skin_deformers
        .iter()
        .map(|skin| {
            skin.clusters
                .iter()
                .filter_map(|cluster| cluster.bone_node.as_ref())
                .map(|bone| topmost_bone(bone))
                .collect()
        })
        .collect();

    let joined: HashSet<usize> =
        skins.iter().flat_map(|skin| skin.joints.iter().copied()).collect();
    for node in scene.nodes.iter().filter(|node| node.bone.is_some()) {
        let Some(&at) = index.get(&node.element.typed_id) else {
            continue;
        };
        if joined.contains(&at) {
            continue;
        }

        // Bound as a cluster would bind it: from the mesh as its skin's clusters say it was bound,
        // which takes the file's turn at its top as the bone's place does.
        let top = topmost_bone(node);
        let found = skins.iter_mut().zip(scene.skin_deformers.iter().zip(&tops)).find_map(
            |(skin, (deformer, tops))| {
                tops.contains(&top).then_some((skin, deformer.clusters.first()?))
            },
        );
        if let Some((skin, cluster)) = found {
            let to_bone = ufbx::matrix_mul(
                &ufbx::matrix_invert(&node.node_to_world),
                &cluster.geometry_to_world,
            );
            skin.joints.push(at);
            skin.inverse_binds.push(turn.bind(&to_bone));
        }
    }

    skins
}

/// The topmost bone `node` is under through bones alone, by ufbx's index of it: `node` itself where
/// what it is under is no bone.
fn topmost_bone(node: &ufbx::Node) -> u32 {
    let mut at = node;
    while let Some(parent) = at.parent.as_ref()
        && parent.bone.is_some()
    {
        at = parent;
    }
    at.element.typed_id
}

/// Each skin of `scene` as its clusters make it; see [`skins`].
fn clustered(scene: &ufbx::Scene, turn: &Turn, index: &HashMap<u32, usize>) -> Vec<Skin> {
    scene
        .skin_deformers
        .iter()
        .map(|skin| {
            let drawn: Vec<&ufbx::Mesh> = scene
                .meshes
                .iter()
                .map(|mesh| &**mesh)
                .filter(|mesh| {
                    skin_of(mesh).is_some_and(|of| of.element.typed_id == skin.element.typed_id)
                })
                .collect();

            // A cluster always has its bone as ufbx reads a file here (`ufbx.h:2020-2022`).
            let mut joints: Vec<usize> = skin
                .clusters
                .iter()
                .map(|cluster| {
                    cluster
                        .bone_node
                        .as_ref()
                        .and_then(|bone| index.get(&bone.element.typed_id).copied())
                        .unwrap_or(usize::MAX)
                })
                .collect();
            let mut inverse_binds: Vec<Mat4> =
                skin.clusters.iter().map(|cluster| turn.bind(&cluster.geometry_to_bone)).collect();

            let unheld = (0..skin.vertices.len()).any(|vertex| influences(skin, vertex).is_none());
            let node = drawn
                .first()
                .and_then(|mesh| mesh.element.instances.first())
                .and_then(|node| index.get(&node.element.typed_id).copied());
            if unheld && let Some(node) = node {
                joints.push(node);
                inverse_binds.push(Mat4::IDENTITY);
            }

            Skin {
                joints,
                inverse_binds,
                meshes: drawn
                    .iter()
                    .flat_map(|mesh| parts(mesh).map(|(part, _)| label(mesh, part)))
                    .collect(),
            }
        })
        .collect()
}

/// How many frames a second `scene` says it was made at; none where it says none.
fn rate_of(scene: &ufbx::Scene) -> Option<f32> {
    let rate = scene.settings.frames_per_second as f32;
    (rate.is_finite() && rate > 0.0).then_some(rate)
}

/// Each clip of `scene` - each animation stack with something it moves - and how many of their
/// channels moved a blend shape's weight, which are not imported.
///
/// # Errors
///
/// [`AbyssError::InvalidMesh`](crate::error::AbyssError::InvalidMesh) for a stack ufbx cannot
/// bake, saying why as ufbx does.
fn clips(
    source: &Path,
    scene: &ufbx::Scene,
    turn: &Turn,
    index: &HashMap<u32, usize>,
) -> AbyssResult<(Vec<Clip>, u32)> {
    let mut clips = Vec::new();
    let mut morph_channels = 0;

    for (at, stack) in scene.anim_stacks.iter().enumerate() {
        let name = if stack.element.name.is_empty() {
            format!("Animation{at}")
        } else {
            stack.element.name.to_string()
        };
        let options = ufbx::BakeOpts {
            trim_start_time: true,
            max_keyframe_segments: 1024,
            ..Default::default()
        };
        let baked = ufbx::bake_anim(scene, &stack.anim, options)
            .map_err(|error| refused(source, &format!("its clip {name}: {error:?}")))?;

        let mut channels = Vec::new();
        for moved in baked.nodes.iter() {
            // ufbx's own root, were it moved, is not a node of the model.
            let Some(&node) = index.get(&moved.typed_id) else {
                continue;
            };
            let top = top(&scene.nodes[moved.typed_id as usize]);
            let channel = |property, times: Vec<f32>, values: Vec<f32>| Channel {
                node,
                property,
                interpolation: Interpolation::Linear,
                times,
                values,
            };
            channels.push(channel(
                Property::Translation,
                moved.translation_keys.iter().map(|key| key.time as f32).collect(),
                moved
                    .translation_keys
                    .iter()
                    .flat_map(|key| turn.translation(key.value, top))
                    .collect(),
            ));
            channels.push(channel(
                Property::Rotation,
                moved.rotation_keys.iter().map(|key| key.time as f32).collect(),
                moved
                    .rotation_keys
                    .iter()
                    .flat_map(|key| turn.rotation(key.value, top).to_array())
                    .collect(),
            ));
            channels.push(channel(
                Property::Scale,
                moved.scale_keys.iter().map(|key| key.time as f32).collect(),
                moved.scale_keys.iter().flat_map(|key| turn.scale(key.value)).collect(),
            ));
        }

        // Each blend channel's Deform Percent over the clip, by its element, as a weight.
        let mut percents: HashMap<u32, Vec<(f32, f32)>> = HashMap::default();
        for moved in baked.elements.iter() {
            if scene.elements[moved.element_id as usize].type_ != ufbx::ElementType::BlendChannel {
                continue;
            }
            match moved.props.iter().find(|prop| prop.name == "DeformPercent") {
                Some(prop) => {
                    let keys =
                        prop.keys.iter().map(|key| (key.time as f32, key.value.x as f32 / 100.0));
                    percents.insert(moved.element_id, keys.collect());
                }
                None => morph_channels += 1,
            }
        }
        channels.extend(weights(scene, index, &percents));

        if !channels.is_empty() {
            clips.push(Clip { name, rate: rate_of(scene), channels });
        }
    }

    Ok((clips, morph_channels))
}

/// A ufbx matrix, three columns and a translation, as a whole one.
fn matrix(value: &ufbx::Matrix) -> Mat4 {
    Mat4::from_cols_array(&[
        value.m00 as f32,
        value.m10 as f32,
        value.m20 as f32,
        0.0,
        value.m01 as f32,
        value.m11 as f32,
        value.m21 as f32,
        0.0,
        value.m02 as f32,
        value.m12 as f32,
        value.m22 as f32,
        0.0,
        value.m03 as f32,
        value.m13 as f32,
        value.m23 as f32,
        1.0,
    ])
}

/// A ufbx vector as the import keeps one.
fn vector(value: ufbx::Vec3) -> [f32; 3] {
    [value.x as f32, value.y as f32, value.z as f32]
}
