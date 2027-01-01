//! A glTF file read as Bevy's glTF loader reads one: its meshes, nodes, materials and textures,
//! the images it embeds, its skins and its clips, handed to the import as they are in the file;
//! see [`super::source`].
//!
//! **The same meshes the loader makes**, so a model drawn from its import is drawn as Bevy's
//! loader would draw its file: each attribute converted by the loader's own public
//! `convert_attribute` (bevy_gltf 0.20.1, `src/vertex_attributes.rs:280`), byte indices widened
//! to two bytes, joint attributes kept only for a mesh a skinned node uses, and each primitive
//! labeled as the loader labels it (`src/loader/mod.rs:712-795`). Buffers are found as the loader
//! finds them: the file's own binary chunk, a `data:` URI, or a file beside it
//! (`src/loader/mod.rs:1917-1995`). What the loader then does to a mesh (flat normals where the
//! file has none, tangents where its material wants them; `src/loader/mod.rs:823-860`) the import
//! does by its own settings instead; see [`super::shape`].
//!
//! **The rest of the file as the loader reads it**, so a prefab made from an import is the scene
//! the loader would have spawned: a node named as the loader names it, `GltfNode{i}` where the
//! file names none (`src/loader/gltf_ext/scene.rs:15-21`), with its transform as the loader takes
//! it (`:29-45`); the file's default scene (`src/loader/mod.rs:1152-1155`), or its first where it
//! names none; a primitive named `Mesh.Material` (`src/loader/gltf_ext/mesh.rs:10-19`); a
//! material's values converted as the loader converts them to Bevy's
//! (`src/loader/mod.rs:1270-1520`), its emissive color times the strength the file gives; a
//! texture labeled `Texture{i}` and read as linear data rather than color where a normal,
//! occlusion or metallic-roughness map uses it (`src/loader/gltf_ext/mod.rs:53-91`), and sampled
//! as its sampler says (`src/loader/gltf_ext/texture.rs:7-57`).
//!
//! **Its skins and clips as the loader reads them**: each animation a clip, named as the file
//! names it (`Animation0` where it names none; `src/label.rs:43-44`), each channel a node's
//! translation, rotation or scale; each skin its joints and their inverse bind matrices, an
//! identity for each where the file gives none (`src/loader/mod.rs:917-939`). A channel of morph
//! target weights becomes a channel of the node's weights ([`super::animation`]); one whose
//! values cannot be read is counted and left out.

use std::path::Path;

use bevy_asset::RenderAssetUsages;
use bevy_gltf::GltfAssetLabel;
use bevy_math::{Mat4, Vec3};
use bevy_mesh::morph::MorphAttributes;
use bevy_mesh::{Indices, Mesh, PrimitiveTopology};
use bevy_platform::collections::{HashMap, HashSet};

use super::animation::{Interpolation, Property};
use super::scene::{
    Alpha, CameraEntry, Description, Material, MeshEntry, Node, Placement, PrimitiveEntry,
    ShapeEntry, Texture,
};
use super::source::{Channel, Clip, Primitive, Shapes, Skin, Source};
use crate::error::{AbyssError, AbyssResult};
use crate::import::{ImportColor, ImportFilter, ImportSettings, ImportTextureType, ImportWrap};

/// A glTF file read: its document and each of its buffers.
pub(crate) struct Opened {
    /// What the file says.
    pub gltf: gltf::Gltf,
    /// Each of its buffers, in its order.
    pub buffers: Vec<Vec<u8>>,
}

/// Reads `source`, a glTF file, whole: everything the import makes the model of.
///
/// # Errors
///
/// [`AbyssError::InvalidMesh`] for a file that cannot be read or is not glTF, a buffer that cannot
/// be found, a node reached twice from the scene's top, or a primitive whose mode Bevy does not
/// draw.
pub(crate) fn read(source: &Path) -> AbyssResult<Source> {
    let opened = open(source)?;
    let description = describe(source, &opened)?;
    let primitives = primitives(source, &opened)?;
    let carried = carried(&opened, &description);
    let (skins, clips, morph_channels) = animation(&opened);
    Ok(Source { description, primitives, carried, skins, clips, morph_channels })
}

/// Reads `source` and every buffer it names.
///
/// # Errors
///
/// [`AbyssError::InvalidMesh`] for a file that cannot be read or is not glTF, or a buffer that
/// cannot be found.
pub(crate) fn open(source: &Path) -> AbyssResult<Opened> {
    let bytes = std::fs::read(source).map_err(|error| refused(source, &error.to_string()))?;
    let gltf =
        gltf::Gltf::from_slice(&bytes).map_err(|error| refused(source, &error.to_string()))?;
    let buffers = buffers(source, &gltf)?;
    Ok(Opened { gltf, buffers })
}

/// Every primitive of `source`, opened, in the file's order: mesh by mesh, each mesh's primitives
/// in turn, each attribute as the file has it.
///
/// # Errors
///
/// [`AbyssError::InvalidMesh`] for a primitive whose mode Bevy does not draw.
fn primitives(source: &Path, opened: &Opened) -> AbyssResult<Vec<Primitive>> {
    let Opened { gltf, buffers } = opened;

    let mut skinned = HashSet::<usize>::default();
    for node in gltf.nodes() {
        if let (Some(mesh), Some(_)) = (node.mesh(), node.skin()) {
            skinned.insert(mesh.index());
        }
    }

    let mut primitives = Vec::new();
    for gltf_mesh in gltf.meshes() {
        let on_skinned_nodes = skinned.contains(&gltf_mesh.index());
        for primitive in gltf_mesh.primitives() {
            let label =
                GltfAssetLabel::Primitive { mesh: gltf_mesh.index(), primitive: primitive.index() }
                    .to_string();
            let topology = topology(primitive.mode()).ok_or_else(|| {
                refused(
                    source,
                    &format!(
                        "{label} is drawn as {:?}, which Bevy does not draw",
                        primitive.mode()
                    ),
                )
            })?;

            let mut mesh = Mesh::new(topology, RenderAssetUsages::default());
            for (semantic, accessor) in primitive.attributes() {
                let joint =
                    matches!(semantic, gltf::Semantic::Joints(0) | gltf::Semantic::Weights(0));
                if joint && !on_skinned_nodes {
                    continue;
                }

                // As the file has them: the import turns them with everything else it turns.
                match bevy_gltf::vertex_attributes::convert_attribute(
                    semantic,
                    accessor,
                    buffers,
                    &HashMap::default(),
                    false,
                ) {
                    Ok((attribute, values)) => mesh.insert_attribute(attribute, values),
                    // As the loader does: an attribute Bevy has no place for is left out.
                    Err(why) => bevy_log::debug!("{}#{label}: {why}", source.display()),
                }
            }

            let reader = primitive.reader(|buffer| buffers.get(buffer.index()).map(Vec::as_slice));

            // Colors the file keeps as bytes stay bytes, a quarter of the floats the loader makes
            // of every color (bevy_gltf 0.20.1, `src/vertex_attributes.rs:303`).
            let bytes = match reader.read_colors(0) {
                Some(gltf::mesh::util::ReadColors::RgbaU8(colors)) => Some(colors.collect()),
                Some(gltf::mesh::util::ReadColors::RgbU8(colors)) => {
                    Some(colors.map(|[r, g, b]| [r, g, b, u8::MAX]).collect())
                }
                _ => None,
            };
            if let Some(bytes) = bytes {
                mesh.insert_attribute(
                    crate::asset::MESH_COLOR_BYTES,
                    bevy_mesh::VertexAttributeValues::Unorm8x4(bytes),
                );
            }

            if let Some(indices) = reader.read_indices() {
                mesh.insert_indices(match indices {
                    gltf::mesh::util::ReadIndices::U8(read) => {
                        Indices::U16(read.map(u16::from).collect())
                    }
                    gltf::mesh::util::ReadIndices::U16(read) => Indices::U16(read.collect()),
                    gltf::mesh::util::ReadIndices::U32(read) => Indices::U32(read.collect()),
                });
            }

            // Each morph target's changes at every vertex, a change the file leaves out none.
            let mut shapes = Shapes::default();
            let vertices = mesh.count_vertices();
            for (positions, normals, tangents) in reader.read_morph_targets() {
                shapes.normals.push(normals.is_some());
                let (mut positions, mut normals, mut tangents) = (positions, normals, tangents);
                for _ in 0..vertices {
                    let next = |values: &mut Option<gltf::accessor::Iter<'_, [f32; 3]>>| {
                        values.as_mut().and_then(Iterator::next).map_or(Vec3::ZERO, Vec3::from)
                    };
                    let position = next(&mut positions);
                    let normal = next(&mut normals);
                    let tangent = next(&mut tangents);
                    shapes.changes.push(MorphAttributes::new(position, normal, tangent));
                }
                shapes.count += 1;
            }

            primitives.push(Primitive {
                label,
                name: gltf_mesh.name().unwrap_or_default().to_owned(),
                mesh,
                shapes,
            });
        }
    }

    Ok(primitives)
}

/// A mesh's blend shapes: as many as its primitives have morph targets, each named as Blender and
/// other exporters name them in the mesh's extras, `targetNames` (as Bevy's loader reads them,
/// bevy_gltf 0.20.1 `src/loader/mod.rs:2105-2112`); where it names none, as its first primitive's
/// target names its changes, as some exporters name a target only so; or `Shape0` and on. And the
/// weights the mesh starts them at, 0 where it says none.
fn shapes_of(mesh: &gltf::Mesh<'_>) -> Vec<ShapeEntry> {
    let count = mesh.primitives().next().map_or(0, |primitive| primitive.morph_targets().count());
    let names: Vec<String> = mesh
        .extras()
        .as_ref()
        .and_then(|extras| serde_json::from_str::<serde_json::Value>(extras.get()).ok())
        .and_then(|extras| {
            extras["targetNames"].as_array().map(|names| {
                names.iter().map(|name| name.as_str().unwrap_or_default().to_owned()).collect()
            })
        })
        .unwrap_or_default();
    let changes: Vec<Option<String>> = mesh
        .primitives()
        .next()
        .map(|primitive| {
            primitive
                .morph_targets()
                .map(|target| {
                    [target.positions(), target.normals(), target.tangents()]
                        .into_iter()
                        .flatten()
                        .find_map(|changes| {
                            changes.name().filter(|name| !name.is_empty()).map(str::to_owned)
                        })
                })
                .collect()
        })
        .unwrap_or_default();
    let weights = mesh.weights().unwrap_or_default();
    (0..count)
        .map(|at| ShapeEntry {
            name: names
                .get(at)
                .filter(|name| !name.is_empty())
                .cloned()
                .or_else(|| changes.get(at).cloned().flatten())
                .unwrap_or_else(|| format!("Shape{at}")),
            weight: weights.get(at).copied().unwrap_or(0.0),
        })
        .collect()
}

/// A node's camera, as the loader reads one (bevy_gltf 0.20.1, `src/loader/mod.rs:1580-1611`): a
/// perspective one's field of view from foot to head and the planes it clips at, one with no far
/// plane, which glTF says is infinite, at Bevy's own far; an orthographic one's height twice its
/// `ymag`, which the glTF specification says is half of it, where the loader takes `xmag` for the
/// whole width. It looks down -Z, as the engine's does.
fn camera_of(camera: &gltf::Camera<'_>) -> CameraEntry {
    match camera.projection() {
        gltf::camera::Projection::Perspective(lens) => CameraEntry {
            fov: Some(lens.yfov()),
            height: 0.0,
            near: lens.znear(),
            far: lens.zfar().unwrap_or(1000.0),
            view: [0.0, 0.0, 0.0, 1.0],
        },
        gltf::camera::Projection::Orthographic(lens) => CameraEntry {
            fov: None,
            height: lens.ymag() * 2.0,
            near: lens.znear(),
            far: lens.zfar(),
            view: [0.0, 0.0, 0.0, 1.0],
        },
    }
}

/// The topology a primitive's mode is drawn with, as the loader maps it (bevy_gltf 0.20.1,
/// `src/loader/gltf_ext/mesh.rs:21-30`), or none for a line loop or a fan, which Bevy does not
/// draw.
fn topology(mode: gltf::mesh::Mode) -> Option<PrimitiveTopology> {
    Some(match mode {
        gltf::mesh::Mode::Points => PrimitiveTopology::PointList,
        gltf::mesh::Mode::Lines => PrimitiveTopology::LineList,
        gltf::mesh::Mode::LineStrip => PrimitiveTopology::LineStrip,
        gltf::mesh::Mode::Triangles => PrimitiveTopology::TriangleList,
        gltf::mesh::Mode::TriangleStrip => PrimitiveTopology::TriangleStrip,
        _ => return None,
    })
}

/// What `source`, opened, says besides its meshes, each node's transform as the file has it.
///
/// # Errors
///
/// [`AbyssError::InvalidMesh`] for a node reached twice from the scene's top - one with two
/// parents, or its own ancestor - which glTF forbids and Bevy's loader refuses.
pub(crate) fn describe(source: &Path, opened: &Opened) -> AbyssResult<Description> {
    let gltf = &opened.gltf;

    let nodes: Vec<Node> = gltf
        .nodes()
        .map(|node| {
            let (translation, rotation, scale) = transform(&node);
            Node {
                name: node
                    .name()
                    .map_or_else(|| format!("GltfNode{}", node.index()), ToOwned::to_owned),
                translation,
                rotation,
                scale,
                mesh: node.mesh().map(|mesh| mesh.index()),
                children: node.children().map(|child| child.index()).collect(),
                camera: node.camera().map(|camera| camera_of(&camera)),
            }
        })
        .collect();

    let scene = gltf.default_scene().or_else(|| gltf.scenes().next());
    let roots: Vec<usize> = match &scene {
        Some(scene) => scene.nodes().map(|node| node.index()).collect(),
        None => {
            let children: HashSet<usize> =
                nodes.iter().flat_map(|node| node.children.iter().copied()).collect();
            (0..nodes.len()).filter(|index| !children.contains(index)).collect()
        }
    };

    // Each node once: a tree, which is what a prefab's entities are.
    let mut seen = HashSet::<usize>::default();
    let mut waiting = roots.clone();
    while let Some(index) = waiting.pop() {
        if !seen.insert(index) {
            return Err(refused(
                source,
                &format!(
                    "its node {index} is reached twice, so it has two parents or is its own ancestor"
                ),
            ));
        }
        waiting.extend(nodes[index].children.iter().copied());
    }

    let meshes = gltf
        .meshes()
        .map(|mesh| MeshEntry {
            name: mesh.name().map(ToOwned::to_owned),
            primitives: mesh
                .primitives()
                .map(|primitive| {
                    let material = primitive.material();
                    let mesh_name = mesh.name().unwrap_or("Mesh");
                    PrimitiveEntry {
                        label: GltfAssetLabel::Primitive {
                            mesh: mesh.index(),
                            primitive: primitive.index(),
                        }
                        .to_string(),
                        name: match material.name() {
                            Some(material) => format!("{mesh_name}.{material}"),
                            None => mesh_name.to_owned(),
                        },
                        material: material.index(),
                    }
                })
                .collect(),
            shapes: shapes_of(&mesh),
        })
        .collect();

    // The materials drawing a primitive with vertex colors, by index, and none for the default:
    // glTF multiplies a material's color by them (Bevy reads the first set,
    // `Mesh::ATTRIBUTE_COLOR`; bevy_gltf 0.20.1, `src/vertex_attributes.rs:280`).
    let colored: HashSet<Option<usize>> = gltf
        .meshes()
        .flat_map(|mesh| mesh.primitives().collect::<Vec<_>>())
        .filter(|primitive| primitive.get(&gltf::Semantic::Colors(0)).is_some())
        .map(|primitive| primitive.material().index())
        .collect();
    let materials = gltf
        .materials()
        .map(|material| describe_material(&material, colored.contains(&material.index())))
        .collect();

    // What each texture is used as, which is what it is read as.
    let mut normal = HashSet::<usize>::default();
    let mut linear = HashSet::<usize>::default();
    for material in gltf.materials() {
        if let Some(texture) = material.normal_texture() {
            normal.insert(texture.texture().index());
        }
        if let Some(texture) = material.occlusion_texture() {
            linear.insert(texture.texture().index());
        }
        if let Some(texture) = material.pbr_metallic_roughness().metallic_roughness_texture() {
            linear.insert(texture.texture().index());
        }
    }

    let textures = gltf
        .textures()
        .map(|texture| {
            let index = texture.index();
            let file = match texture.source().source() {
                gltf::image::Source::Uri { uri, .. } if !uri.starts_with("data:") => {
                    Some(percent_encoding::percent_decode_str(uri).decode_utf8_lossy().into_owned())
                }
                _ => None,
            };
            let sampler = texture.sampler();
            let mut settings = ImportSettings::NOTHING_SAID;
            settings.texture_type = if normal.contains(&index) {
                ImportTextureType::NormalMap as u32
            } else {
                ImportTextureType::Default as u32
            };
            if linear.contains(&index) {
                settings.color = ImportColor::Linear as u32;
            }
            settings.filter = filter(sampler.mag_filter(), sampler.min_filter()) as u32;
            let wrap = |mode| match mode {
                gltf::texture::WrappingMode::ClampToEdge => ImportWrap::Clamp,
                gltf::texture::WrappingMode::MirroredRepeat => ImportWrap::Mirror,
                gltf::texture::WrappingMode::Repeat => ImportWrap::Repeat,
            };
            (settings.wrap, settings.wrap_v) =
                super::said_wraps(wrap(sampler.wrap_s()), wrap(sampler.wrap_t()));
            // The texture's name, or its image's, or the image's file's.
            let name = [texture.name(), texture.source().name()]
                .into_iter()
                .flatten()
                .find(|name| !name.is_empty())
                .map(ToOwned::to_owned)
                .or_else(|| file.as_deref().and_then(super::labels::file_name));
            Texture {
                name,
                label: GltfAssetLabel::Texture(index).to_string(),
                file,
                settings,
                problem: None,
                packed_from: Vec::new(),
            }
        })
        .collect();

    Ok(Description {
        scene: scene.and_then(|scene| scene.name().map(ToOwned::to_owned)),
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
    })
}

/// A node's transform as Bevy's loader takes it: a matrix decomposed by Bevy's own arithmetic.
fn transform(node: &gltf::Node<'_>) -> ([f32; 3], [f32; 4], [f32; 3]) {
    match node.transform() {
        gltf::scene::Transform::Matrix { matrix } => {
            let taken = bevy_transform::components::Transform::from_matrix(
                bevy_math::Mat4::from_cols_array_2d(&matrix),
            );
            (taken.translation.to_array(), taken.rotation.to_array(), taken.scale.to_array())
        }
        gltf::scene::Transform::Decomposed { translation, rotation, scale } => {
            (translation, rotation, scale)
        }
    }
}

/// One material's numbers, as Bevy's loader turns them into its own.
fn describe_material(material: &gltf::Material<'_>, vertex_colors: bool) -> Material {
    let pbr = material.pbr_metallic_roughness();
    let strength = material.emissive_strength().unwrap_or(1.0);
    let label = match material.index() {
        Some(index) => GltfAssetLabel::Material { index, is_scale_inverted: false }.to_string(),
        None => GltfAssetLabel::DefaultMaterial.to_string(),
    };

    // KHR_texture_transform: a UV scaled, turned, then moved - glTF's UV and the engine's run the
    // same way, so its scale is the tiling and its offset the offset. A normal or occlusion map's
    // is not read, as the gltf crate gives only these three theirs.
    let placed = |info: Option<gltf::texture::Info<'_>>| {
        info.and_then(|info| info.texture_transform()).map(|moved| Placement {
            tiling: moved.scale(),
            offset: moved.offset(),
            turn: moved.rotation().to_degrees(),
        })
    };
    let placement = Placement::of(
        material.name().unwrap_or(&label),
        &[
            placed(pbr.base_color_texture()),
            placed(pbr.metallic_roughness_texture()),
            placed(material.emissive_texture()),
        ],
    );

    // Each texture's set of UVs, of which Bevy's loader reads the first two and lays a texture
    // naming any other by the first (bevy_gltf 0.20.1, `src/loader/gltf_ext/material.rs:57`).
    let sets = [
        pbr.base_color_texture().map(|info| info.tex_coord()),
        material.emissive_texture().map(|info| info.tex_coord()),
        pbr.metallic_roughness_texture().map(|info| info.tex_coord()),
        material.normal_texture().map(|info| info.tex_coord()),
        material.occlusion_texture().map(|info| info.tex_coord()),
    ];
    if let Some(set) = sets.iter().flatten().find(|set| **set > 1) {
        bevy_log::warn!(
            "The material `{}` lays a texture by UV set {set}; a material reads the first two, so it is laid by the first",
            material.name().unwrap_or(&label)
        );
    }
    let uv1_textures =
        (0..sets.len()).filter(|at| sets[*at] == Some(1)).fold(0, |bits, at| bits | 1 << at);

    Material {
        name: material.name().map(ToOwned::to_owned),
        label,
        base_color: pbr.base_color_factor(),
        base_color_texture: pbr.base_color_texture().map(|info| info.texture().index()),
        metallic: pbr.metallic_factor(),
        roughness: pbr.roughness_factor(),
        metallic_roughness_texture: pbr
            .metallic_roughness_texture()
            .map(|info| info.texture().index()),
        normal_texture: material.normal_texture().map(|info| info.texture().index()),
        occlusion_texture: material.occlusion_texture().map(|info| info.texture().index()),
        emissive: material.emissive_factor().map(|value| value * strength),
        emissive_texture: material.emissive_texture().map(|info| info.texture().index()),
        alpha: match material.alpha_mode() {
            gltf::material::AlphaMode::Opaque => Alpha::Opaque,
            gltf::material::AlphaMode::Mask => Alpha::Mask,
            gltf::material::AlphaMode::Blend => Alpha::Blend,
        },
        alpha_cutoff: material.alpha_cutoff().unwrap_or(0.5),
        double_sided: material.double_sided(),
        unlit: material.unlit(),
        vertex_colors,
        tiling: placement.tiling,
        offset: placement.offset,
        uv1_textures,
    }
}

/// The filter a sampler's two filters come to: point where it magnifies to the nearest texel,
/// trilinear where it blends between mipmaps, bilinear otherwise, and nothing said where it says
/// nothing.
fn filter(
    mag: Option<gltf::texture::MagFilter>,
    min: Option<gltf::texture::MinFilter>,
) -> ImportFilter {
    use gltf::texture::{MagFilter, MinFilter};

    match (mag, min) {
        (Some(MagFilter::Nearest), _) => ImportFilter::Point,
        (_, Some(MinFilter::LinearMipmapLinear | MinFilter::NearestMipmapLinear)) => {
            ImportFilter::Trilinear
        }
        (None, None) => ImportFilter::Default,
        _ => ImportFilter::Bilinear,
    }
}

/// The bytes of each image `opened` carries inside it - in a buffer or as a data URI - by its
/// texture, as its description lists them; nothing for one in a file of its own.
fn carried(opened: &Opened, described: &Description) -> Vec<Option<Result<Vec<u8>, String>>> {
    opened
        .gltf
        .textures()
        .zip(described.textures.iter())
        .map(|(texture, entry)| {
            if entry.file.is_some() {
                return None;
            }

            Some(match texture.source().source() {
                gltf::image::Source::View { view, .. } => opened
                    .buffers
                    .get(view.buffer().index())
                    .and_then(|buffer| buffer.get(view.offset()..view.offset() + view.length()))
                    .map(<[u8]>::to_vec)
                    .ok_or_else(|| "its buffer view is past the end of its buffer".to_owned()),
                gltf::image::Source::Uri { uri, .. } => data_uri(uri),
            })
        })
        .collect()
}

/// The bytes of a `data:` URI, base64 or not.
fn data_uri(uri: &str) -> Result<Vec<u8>, String> {
    let Some((kind, data)) = uri.strip_prefix("data:").and_then(|data| data.split_once(',')) else {
        return Err("its image is neither in a buffer nor a data URI".to_owned());
    };
    if kind.ends_with(";base64") {
        base64::Engine::decode(&base64::engine::general_purpose::STANDARD, data)
            .map_err(|error| format!("its image's base64: {error}"))
    } else {
        Ok(percent_encoding::percent_decode_str(data).collect())
    }
}

/// The skins and clips of `opened`, each node they move by its index, each value as the file has
/// it; and how many channels moved a morph target's weights.
fn animation(opened: &Opened) -> (Vec<Skin>, Vec<Clip>, u32) {
    let Opened { gltf, buffers } = opened;
    let buffer = |buffer: gltf::Buffer<'_>| buffers.get(buffer.index()).map(Vec::as_slice);

    // A mesh is drawn with the skin of the first node that draws it with one.
    let mut skinned_meshes = HashMap::<usize, usize>::default();
    for node in gltf.nodes() {
        if let (Some(mesh), Some(skin)) = (node.mesh(), node.skin()) {
            skinned_meshes.entry(mesh.index()).or_insert(skin.index());
        }
    }

    let skins = gltf
        .skins()
        .map(|skin| {
            let count = skin.joints().count();
            Skin {
                joints: skin.joints().map(|joint| joint.index()).collect(),
                inverse_binds: skin.reader(buffer).read_inverse_bind_matrices().map_or_else(
                    || vec![Mat4::IDENTITY; count],
                    |read| read.map(|matrix| Mat4::from_cols_array_2d(&matrix)).collect(),
                ),
                meshes: gltf
                    .meshes()
                    .filter(|mesh| skinned_meshes.get(&mesh.index()) == Some(&skin.index()))
                    .flat_map(|mesh| {
                        mesh.primitives().map(move |primitive| {
                            GltfAssetLabel::Primitive {
                                mesh: mesh.index(),
                                primitive: primitive.index(),
                            }
                            .to_string()
                        })
                    })
                    .collect(),
            }
        })
        .collect();

    let mut morph_channels = 0;
    let clips = gltf
        .animations()
        .map(|animation| {
            let name = animation.name().map_or_else(
                || GltfAssetLabel::Animation(animation.index()).to_string(),
                ToOwned::to_owned,
            );

            let mut channels = Vec::new();
            for channel in animation.channels() {
                let reader = channel.reader(buffer);
                let (property, values): (Property, Vec<f32>) = match reader.read_outputs() {
                    Some(gltf::animation::util::ReadOutputs::Translations(read)) => {
                        (Property::Translation, read.flatten().collect())
                    }
                    Some(gltf::animation::util::ReadOutputs::Rotations(read)) => {
                        (Property::Rotation, read.into_f32().flatten().collect())
                    }
                    Some(gltf::animation::util::ReadOutputs::Scales(read)) => {
                        (Property::Scale, read.flatten().collect())
                    }
                    Some(gltf::animation::util::ReadOutputs::MorphTargetWeights(read)) => {
                        (Property::Weights, read.into_f32().collect())
                    }
                    None => {
                        morph_channels += 1;
                        continue;
                    }
                };

                channels.push(Channel {
                    node: channel.target().node().index(),
                    property,
                    interpolation: match channel.sampler().interpolation() {
                        gltf::animation::Interpolation::Step => Interpolation::Step,
                        gltf::animation::Interpolation::Linear => Interpolation::Linear,
                        gltf::animation::Interpolation::CubicSpline => Interpolation::CubicSpline,
                    },
                    times: reader.read_inputs().map(Iterator::collect).unwrap_or_default(),
                    values,
                });
            }

            Clip { name, rate: None, channels }
        })
        .collect();

    (skins, clips, morph_channels)
}

/// Each of a file's buffers, as the loader reads them: its binary chunk, a `data:` URI of the two
/// types glTF names, or a file at a path relative to the glTF's own.
fn buffers(source: &Path, gltf: &gltf::Gltf) -> AbyssResult<Vec<Vec<u8>>> {
    const BUFFER_TYPES: &[&str] = &["application/octet-stream", "application/gltf-buffer"];

    let mut read = Vec::new();
    for buffer in gltf.buffers() {
        read.push(match buffer.source() {
            gltf::buffer::Source::Bin => gltf
                .blob
                .clone()
                .ok_or_else(|| refused(source, "it names a binary chunk it does not have"))?,
            gltf::buffer::Source::Uri(uri) => {
                let uri = percent_encoding::percent_decode_str(uri)
                    .decode_utf8()
                    .map_err(|_| refused(source, &format!("a buffer's URI is not UTF-8: {uri}")))?;

                match uri.strip_prefix("data:").and_then(|data| data.split_once(',')) {
                    Some((kind, data)) => {
                        let (kind, base64) = match kind.strip_suffix(";base64") {
                            Some(kind) => (kind, true),
                            None => (kind, false),
                        };
                        if !BUFFER_TYPES.contains(&kind) {
                            return Err(refused(source, &format!("a buffer of type {kind}")));
                        }
                        if base64 {
                            base64::Engine::decode(&base64::engine::general_purpose::STANDARD, data)
                                .map_err(|error| {
                                    refused(source, &format!("a buffer's base64: {error}"))
                                })?
                        } else {
                            data.as_bytes().to_owned()
                        }
                    }
                    None => {
                        let beside = source.parent().unwrap_or(Path::new("")).join(uri.as_ref());
                        std::fs::read(&beside).map_err(|error| {
                            refused(source, &format!("its buffer {}: {error}", beside.display()))
                        })?
                    }
                }
            }
        });
    }

    Ok(read)
}

pub(crate) fn refused(path: &Path, why: &str) -> AbyssError {
    AbyssError::InvalidMesh(format!("`{}` could not be imported: {why}", path.display()))
}
