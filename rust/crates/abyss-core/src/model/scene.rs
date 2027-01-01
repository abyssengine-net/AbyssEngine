//! What a model's file says besides its meshes - its nodes, its materials and its textures - for
//! the editor to make the model's prefab of; and the textures it carries inside it, imported.
//!
//! **Whatever file it was**: a reader fills the description in as Bevy's glTF loader would have
//! read a glTF ([`super::gltf`] for one), each node's transform as the file has it, and the import
//! turns and scales it ([`settle`]).
//!
//! **Its axes turned with its meshes.** The loader leaves a node's transform alone and turns the
//! scene's root instead (`src/convert_coordinates.rs:85-122`), which a prefab whose root a person
//! places cannot do. So each node's transform is turned as its meshes were - the same half turn
//! about Y on both sides of it, which moves its translation to `(-x, y, -z)` and its rotation to
//! `(-x, y, -z, w)` (`src/convert_coordinates.rs:14-31`) - and the model as a whole is turned as
//! the loader's root would turn it. The Scale Factor multiplies every translation, as it does
//! every position, so the whole model is scaled.

use std::path::{Path, PathBuf};

#[cfg(feature = "editor")]
use bevy_math::{Quat, Vec3};

use crate::import::ImportSettings;
#[cfg(feature = "editor")]
use crate::import::{ImportAxes, ModelImport};

/// What a model's file says besides its meshes.
#[derive(Debug, Clone, PartialEq)]
pub struct Description {
    /// The name of the scene it spawns, if the file gives it one.
    pub scene: Option<String>,
    /// The nodes that scene has at its top, by index into [`Self::nodes`].
    pub roots: Vec<usize>,
    /// Every node of the file, in its order.
    pub nodes: Vec<Node>,
    /// Every mesh of the file, in its order: what each of its nodes draws.
    pub meshes: Vec<MeshEntry>,
    /// Every material of the file, in its order.
    pub materials: Vec<Material>,
    /// Whether a primitive the file gives no material has vertex colors, which the default
    /// material it is drawn with is then multiplied by, as [`Material::vertex_colors`] says of
    /// each of [`Self::materials`].
    pub default_vertex_colors: bool,
    /// Every texture of the file, in its order.
    pub textures: Vec<Texture>,
    /// Its clips, once the import has read them; see [`super::animation`].
    pub clips: Vec<ClipEntry>,
    /// Its skins, once the import has read them.
    pub skins: Vec<SkinEntry>,
    /// How many of its animations' channels moved a morph target's weights, which are not imported.
    pub morph_channels: u32,
    /// Each node's path of names below the prefab's root, by its place in [`Self::nodes`], once
    /// the import has worked them out: what a clip names it by. The root's own is none.
    pub paths: Vec<Vec<String>>,
    /// The bone a clip's root motion is taken from: the one the import settings name, or the
    /// skeleton's top bone; none for a model with neither.
    pub root_bone: Option<Vec<String>>,
    /// The file's takes, which its clips are cut from, in its order.
    pub takes: Vec<TakeEntry>,
}

/// One clip, as the inspector lists it.
#[derive(Debug, Clone, PartialEq)]
pub struct ClipEntry {
    /// What the file calls it, or `Animation0`.
    pub name: String,
    /// How long it is, in seconds.
    pub duration: f32,
    /// Whether it loops when nothing says otherwise.
    pub looped: bool,
    /// How many channels it has: a node's translation, rotation or scale each.
    pub channels: u32,
    /// How many keys its longest channel has.
    pub keys: u32,
    /// What its channels move, each by its path of names below the prefab's root, once each.
    pub targets: Vec<Vec<String>>,
    /// How far its root bone travels from its first frame to its last, in the animator's space,
    /// and how far it turns about the up axis, in radians: what its root motion would take, taken or
    /// not. None where it moves no root bone.
    pub root: Option<([f32; 3], f32)>,
    /// The take it is cut from: the file's animation, by its name.
    pub take: String,
    /// Where in its take it starts, in seconds.
    pub from: f32,
    /// Where in its take it ends, in seconds.
    pub to: f32,
}

/// One of the file's animations, which the model's clips are cut from: whole, one clip each, where
/// the import settings cut none.
#[derive(Debug, Clone, PartialEq)]
pub struct TakeEntry {
    /// What the file calls it, or `Animation0`.
    pub name: String,
    /// How long it is, in seconds.
    pub duration: f32,
    /// How many frames a second it was made at, as the file says, or as its keys are spaced.
    pub rate: f32,
}

/// One skin, as the inspector lists it.
#[derive(Debug, Clone, PartialEq)]
pub struct SkinEntry {
    /// How many joints it has.
    pub joints: u32,
    /// The meshes drawn with it, by their labels.
    pub meshes: Vec<String>,
}

/// One node: an entity of the prefab.
#[derive(Debug, Clone, PartialEq)]
pub struct Node {
    /// What the file calls it, or `GltfNode{i}`.
    pub name: String,
    /// Where it is in its parent, turned and scaled as the import's settings say.
    pub translation: [f32; 3],
    /// How it is turned in its parent, `x, y, z, w`.
    pub rotation: [f32; 4],
    /// How it is scaled in its parent.
    pub scale: [f32; 3],
    /// The mesh it draws, by index into [`Description::meshes`].
    pub mesh: Option<usize>,
    /// Its children, by index into [`Description::nodes`].
    pub children: Vec<usize>,
    /// The camera it carries, where it is one and Import Cameras is on.
    pub camera: Option<CameraEntry>,
}

/// A camera a node carries: how it projects and what it clips, in meters.
#[derive(Debug, Clone, PartialEq)]
pub struct CameraEntry {
    /// The angle from the foot of its view to its head, in radians, for a camera seen in
    /// perspective; none for one seen orthographically.
    pub fov: Option<f32>,
    /// How tall an orthographic camera's view is.
    pub height: f32,
    /// The nearest it draws.
    pub near: f32,
    /// The farthest it draws.
    pub far: f32,
    /// The turn from a camera as the engine has one, looking down -Z with +Y up, to how the file's
    /// looks in its node: none for a glTF's, which looks so already; for an FBX's, which looks
    /// along +X, a quarter turn about Y. Taken into the node by [`settle`], and never written.
    pub view: [f32; 4],
}

/// One mesh of the file: one primitive or several, each drawn with a material of its own.
#[derive(Debug, Clone, PartialEq)]
pub struct MeshEntry {
    /// What the file calls it.
    pub name: Option<String>,
    /// Its primitives, in its order.
    pub primitives: Vec<PrimitiveEntry>,
    /// Its blend shapes, glTF's morph targets, which every primitive of it shares: none where it
    /// has none.
    pub shapes: Vec<ShapeEntry>,
}

/// One blend shape of a mesh: what it is called, and the weight the file starts it at.
#[derive(Debug, Clone, PartialEq)]
pub struct ShapeEntry {
    /// Its name: the file's, or `Shape0` and on for one it names not.
    pub name: String,
    /// The weight it starts at, 0 its mesh as it is and 1 the shape whole.
    pub weight: f32,
}

/// One primitive: a mesh of the import, and what it is drawn with.
#[derive(Debug, Clone, PartialEq)]
pub struct PrimitiveEntry {
    /// `Meshes/Frame`, by its mesh's name and, where the mesh has several parts, its material's,
    /// as the import labels it (`model::labels`).
    pub label: String,
    /// What the loader names the entity it spawns for it: `Mesh.Material`, the mesh's name and
    /// its material's, or the mesh's alone.
    pub name: String,
    /// Its material, by index into [`Description::materials`], or none for the default.
    pub material: Option<usize>,
}

/// How a material lets what is behind it through.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Alpha {
    /// Not at all.
    Opaque,
    /// Where its alpha is below the cutoff, entirely; elsewhere not at all.
    Mask,
    /// By its alpha.
    Blend,
}

/// One material, as Bevy's `StandardMaterial` says it.
#[derive(Debug, Clone, PartialEq)]
pub struct Material {
    /// What the file calls it.
    pub name: Option<String>,
    /// `Materials/Stone`, by its name, as the import labels it (`model::labels`).
    pub label: String,
    /// Its color, linear, with its alpha.
    pub base_color: [f32; 4],
    /// The texture its color is multiplied by.
    pub base_color_texture: Option<usize>,
    /// 0 for a dielectric, 1 for a metal.
    pub metallic: f32,
    /// 0 for a mirror, 1 for chalk.
    pub roughness: f32,
    /// The texture its roughness (green) and metalness (blue) are multiplied by.
    pub metallic_roughness_texture: Option<usize>,
    /// Its normal map.
    pub normal_texture: Option<usize>,
    /// The texture whose red darkens its ambient light.
    pub occlusion_texture: Option<usize>,
    /// The light it gives off, linear, its strength multiplied in.
    pub emissive: [f32; 3],
    /// The texture that light is multiplied by.
    pub emissive_texture: Option<usize>,
    /// How it lets what is behind it through.
    pub alpha: Alpha,
    /// The alpha below which a masked material is not drawn.
    pub alpha_cutoff: f32,
    /// Whether both faces of its triangles are drawn.
    pub double_sided: bool,
    /// Whether it ignores lighting.
    pub unlit: bool,
    /// Whether a primitive drawn with it has vertex colors, which glTF multiplies a material's
    /// color by: the import ticks its Vertex Colors for them.
    pub vertex_colors: bool,
    /// How many times its textures repeat along U and V, as its file lays them; 1 and 1 where it
    /// says nothing ([`Placement`]).
    pub tiling: [f32; 2],
    /// How far its textures are moved along U and V, in whole textures.
    pub offset: [f32; 2],
    /// The textures its file lays by a mesh's second UV set, a bit each as
    /// [`MaterialSpec::uv1_textures`](crate::asset::MaterialSpec::uv1_textures) holds them.
    pub uv1_textures: u32,
}

/// Where a model's file lays a material's textures, as one tiling and offset for all of them, as
/// the engine's surface has them ([`crate::asset::MaterialSpec`]).
///
/// A file can say one for each texture, and turn one too; a material has one for all and no turn.
/// So the base color's is taken, as Bevy's glTF loader takes it (bevy_gltf 0.20.1, `src/lib.rs:131`),
/// or where it has none the first other's that does, and a turn is said and left out.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Placement {
    /// How many times the textures repeat along U and V.
    pub tiling: [f32; 2],
    /// How far they are moved along U and V.
    pub offset: [f32; 2],
    /// How far the file turns them, in degrees, which a material cannot.
    pub turn: f32,
}

impl Placement {
    /// Each texture laid once, where the mesh's UVs put it.
    pub const NONE: Self = Self { tiling: [1.0, 1.0], offset: [0.0, 0.0], turn: 0.0 };

    /// The first of `placements` that lays its texture anywhere but once, where the mesh's UVs
    /// put it - the base color's first - or [`Self::NONE`]; where any lays its texture elsewhere
    /// than that one, or it turns, said in the log as the material named `material` cannot hold it.
    #[cfg(feature = "editor")]
    pub(crate) fn of(material: &str, placements: &[Option<Self>]) -> Self {
        let laid: Vec<Self> =
            placements.iter().flatten().copied().filter(|placed| *placed != Self::NONE).collect();
        let Some(&first) = laid.first() else {
            return Self::NONE;
        };

        if laid.iter().any(|placed| placed.tiling != first.tiling || placed.offset != first.offset)
        {
            bevy_log::warn!(
                "The material `{material}` lays its textures in different places; a material has one Tiling and Offset for all, so its base color's are taken"
            );
        }

        if first.turn.abs() > 0.01 {
            bevy_log::warn!(
                "The material `{material}` turns its textures by {:.1}°, which a material's Tiling and Offset cannot say; they are drawn unturned",
                first.turn
            );
        }

        first
    }
}

/// One texture: an image, and how it is sampled.
#[derive(Debug, Clone, PartialEq)]
pub struct Texture {
    /// What the file calls it, or its image's file without its extension; none where it says
    /// neither, and for one the import packs, which is labeled by the maps it is packed from.
    pub name: Option<String>,
    /// `Textures/Bark`, by its name, as the import labels it (`model::labels`).
    pub label: String,
    /// Where its image is, relative to the model, when that is a file of its own; none when the
    /// model carries it, and it is imported beside the model's meshes.
    pub file: Option<String>,
    /// How the import reads and samples it: its color, its type, its filter and its wrap.
    pub settings: ImportSettings,
    /// Why one the model carries could not be imported.
    pub problem: Option<String>,
    /// The textures, by index into [`Description::textures`], whose maps the import packed into
    /// this one, which the model then carries: its roughness map and its metalness map, either
    /// left out where it is not; none for a texture of the file.
    pub packed_from: Vec<usize>,
}

impl Description {
    /// The description as JSON, as the editor reads it.
    #[must_use]
    pub fn to_json(&self) -> String {
        let index = |index: Option<usize>| index.map_or(serde_json::Value::Null, Into::into);

        let nodes: Vec<serde_json::Value> = self
            .nodes
            .iter()
            .map(|node| {
                serde_json::json!({
                    "name": node.name,
                    "translation": node.translation,
                    "rotation": node.rotation,
                    "scale": node.scale,
                    "mesh": index(node.mesh),
                    "children": node.children,
                    "camera": node.camera.as_ref().map(|camera| serde_json::json!({
                        "fov": camera.fov,
                        "height": camera.height,
                        "near": camera.near,
                        "far": camera.far,
                    })),
                })
            })
            .collect();
        let meshes: Vec<serde_json::Value> = self
            .meshes
            .iter()
            .map(|mesh| {
                let primitives: Vec<serde_json::Value> = mesh
                    .primitives
                    .iter()
                    .map(|primitive| {
                        serde_json::json!({
                            "label": primitive.label,
                            "name": primitive.name,
                            "material": index(primitive.material),
                        })
                    })
                    .collect();
                let mut entry = serde_json::json!({ "name": mesh.name, "primitives": primitives });
                if !mesh.shapes.is_empty() {
                    entry["shapes"] = mesh
                        .shapes
                        .iter()
                        .map(|shape| serde_json::json!({ "name": shape.name, "weight": shape.weight }))
                        .collect();
                }
                entry
            })
            .collect();
        let materials: Vec<serde_json::Value> = self
            .materials
            .iter()
            .map(|material| {
                let mut said = serde_json::json!({
                    "name": material.name,
                    "label": material.label,
                    "baseColor": material.base_color,
                    "baseColorTexture": index(material.base_color_texture),
                    "metallic": material.metallic,
                    "roughness": material.roughness,
                    "metallicRoughnessTexture": index(material.metallic_roughness_texture),
                    "normalTexture": index(material.normal_texture),
                    "occlusionTexture": index(material.occlusion_texture),
                    "emissive": material.emissive,
                    "emissiveTexture": index(material.emissive_texture),
                    "alpha": match material.alpha {
                        Alpha::Opaque => "opaque",
                        Alpha::Mask => "mask",
                        Alpha::Blend => "blend",
                    },
                    "alphaCutoff": material.alpha_cutoff,
                    "doubleSided": material.double_sided,
                    "unlit": material.unlit,
                    "vertexColors": material.vertex_colors,
                });
                // Only where the file moves its textures, as a scene writes what a material changes.
                if (material.tiling, material.offset)
                    != (Placement::NONE.tiling, Placement::NONE.offset)
                {
                    said["tiling"] = material.tiling.into();
                    said["offset"] = material.offset.into();
                }
                if material.uv1_textures != 0 {
                    said["uv1Textures"] = material.uv1_textures.into();
                }
                said
            })
            .collect();
        let textures: Vec<serde_json::Value> = self
            .textures
            .iter()
            .map(|texture| {
                let mut said = serde_json::json!({
                    "name": texture.name,
                    "label": texture.label,
                    "file": texture.file,
                    "color": texture.settings.color,
                    "filter": texture.settings.filter,
                    "wrap": texture.settings.wrap,
                    "wrapV": texture.settings.wrap_v,
                    "textureType": texture.settings.texture_type,
                    "problem": texture.problem,
                });
                if !texture.packed_from.is_empty() {
                    said["packedFrom"] = texture.packed_from.clone().into();
                }
                said
            })
            .collect();

        let clips: Vec<serde_json::Value> = self
            .clips
            .iter()
            .map(|clip| {
                serde_json::json!({
                    "name": clip.name,
                    "duration": clip.duration,
                    "loop": clip.looped,
                    "channels": clip.channels,
                    "keys": clip.keys,
                    "targets": clip.targets,
                    "rootTravel": clip.root.map(|(travel, _)| travel),
                    "rootTurn": clip.root.map(|(_, turn)| turn),
                    "take": clip.take,
                    "from": clip.from,
                    "to": clip.to,
                })
            })
            .collect();
        let skins: Vec<serde_json::Value> = self
            .skins
            .iter()
            .map(|skin| serde_json::json!({ "joints": skin.joints, "meshes": skin.meshes }))
            .collect();

        serde_json::json!({
            "importer": super::IMPORTER_VERSION,
            "scene": self.scene,
            "roots": self.roots,
            "nodes": nodes,
            "meshes": meshes,
            "materials": materials,
            "defaultVertexColors": self.default_vertex_colors,
            "textures": textures,
            "clips": clips,
            "takes": self
                .takes
                .iter()
                .map(|take| serde_json::json!({ "name": take.name, "duration": take.duration, "rate": take.rate }))
                .collect::<Vec<_>>(),
            "skins": skins,
            "morphChannels": self.morph_channels,
            "paths": self.paths,
            "rootBone": self.root_bone,
        })
        .to_string()
    }
}

impl Description {
    /// The description [`Self::to_json`] wrote, read back; none for JSON that is not one.
    #[must_use]
    pub fn from_json(json: &str) -> Option<Self> {
        let value: serde_json::Value = serde_json::from_str(json).ok()?;
        let floats = |value: &serde_json::Value| -> Option<Vec<f32>> {
            value.as_array()?.iter().map(|number| number.as_f64().map(|n| n as f32)).collect()
        };
        let two = |value: &serde_json::Value| floats(value)?.try_into().ok();
        let three = |value: &serde_json::Value| floats(value)?.try_into().ok();
        let four = |value: &serde_json::Value| floats(value)?.try_into().ok();
        let index = |value: &serde_json::Value| value.as_u64().map(|index| index as usize);
        let indices = |value: &serde_json::Value| -> Option<Vec<usize>> {
            value.as_array()?.iter().map(index).collect()
        };
        let text = |value: &serde_json::Value| value.as_str().map(ToOwned::to_owned);
        let number = |value: &serde_json::Value| value.as_u64().map(|n| n as u32);
        let list = |key: &str| value[key].as_array().cloned().unwrap_or_default();
        // Paths of names, none where a description from before them has none.
        let paths = |value: &serde_json::Value| -> Vec<Vec<String>> {
            value.as_array().map_or_else(Vec::new, |paths| {
                paths
                    .iter()
                    .map(|path| {
                        path.as_array().map_or_else(Vec::new, |names| {
                            names
                                .iter()
                                .filter_map(|name| name.as_str().map(ToOwned::to_owned))
                                .collect()
                        })
                    })
                    .collect()
            })
        };

        let nodes = list("nodes")
            .iter()
            .map(|node| {
                Some(Node {
                    name: text(&node["name"])?,
                    translation: three(&node["translation"])?,
                    rotation: four(&node["rotation"])?,
                    scale: three(&node["scale"])?,
                    mesh: index(&node["mesh"]),
                    children: indices(&node["children"])?,
                    camera: node["camera"].as_object().map(|camera| CameraEntry {
                        fov: camera
                            .get("fov")
                            .and_then(serde_json::Value::as_f64)
                            .map(|fov| fov as f32),
                        height: camera
                            .get("height")
                            .and_then(serde_json::Value::as_f64)
                            .unwrap_or(0.0) as f32,
                        near: camera.get("near").and_then(serde_json::Value::as_f64).unwrap_or(0.1)
                            as f32,
                        far: camera.get("far").and_then(serde_json::Value::as_f64).unwrap_or(1000.0)
                            as f32,
                        view: [0.0, 0.0, 0.0, 1.0],
                    }),
                })
            })
            .collect::<Option<Vec<_>>>()?;
        let meshes = list("meshes")
            .iter()
            .map(|mesh| {
                Some(MeshEntry {
                    name: text(&mesh["name"]),
                    primitives: mesh["primitives"]
                        .as_array()?
                        .iter()
                        .map(|primitive| {
                            Some(PrimitiveEntry {
                                label: text(&primitive["label"])?,
                                name: text(&primitive["name"])?,
                                material: index(&primitive["material"]),
                            })
                        })
                        .collect::<Option<Vec<_>>>()?,
                    shapes: mesh["shapes"]
                        .as_array()
                        .map(Vec::as_slice)
                        .unwrap_or_default()
                        .iter()
                        .map(|shape| {
                            Some(ShapeEntry {
                                name: text(&shape["name"])?,
                                weight: shape["weight"].as_f64().unwrap_or(0.0) as f32,
                            })
                        })
                        .collect::<Option<Vec<_>>>()?,
                })
            })
            .collect::<Option<Vec<_>>>()?;
        let materials = list("materials")
            .iter()
            .map(|material| {
                Some(Material {
                    name: text(&material["name"]),
                    label: text(&material["label"])?,
                    base_color: four(&material["baseColor"])?,
                    base_color_texture: index(&material["baseColorTexture"]),
                    metallic: material["metallic"].as_f64()? as f32,
                    roughness: material["roughness"].as_f64()? as f32,
                    metallic_roughness_texture: index(&material["metallicRoughnessTexture"]),
                    normal_texture: index(&material["normalTexture"]),
                    occlusion_texture: index(&material["occlusionTexture"]),
                    emissive: three(&material["emissive"])?,
                    emissive_texture: index(&material["emissiveTexture"]),
                    alpha: match material["alpha"].as_str()? {
                        "mask" => Alpha::Mask,
                        "blend" => Alpha::Blend,
                        _ => Alpha::Opaque,
                    },
                    alpha_cutoff: material["alphaCutoff"].as_f64()? as f32,
                    double_sided: material["doubleSided"].as_bool()?,
                    unlit: material["unlit"].as_bool()?,
                    vertex_colors: material["vertexColors"].as_bool()?,
                    // Said only where the file moves its textures.
                    tiling: two(&material["tiling"]).unwrap_or(Placement::NONE.tiling),
                    offset: two(&material["offset"]).unwrap_or(Placement::NONE.offset),
                    // Said only where a texture is laid by the second UV set.
                    uv1_textures: number(&material["uv1Textures"]).unwrap_or(0),
                })
            })
            .collect::<Option<Vec<_>>>()?;
        let textures = list("textures")
            .iter()
            .map(|texture| {
                let mut settings = ImportSettings::NOTHING_SAID;
                settings.color = number(&texture["color"])?;
                settings.filter = number(&texture["filter"])?;
                settings.wrap = number(&texture["wrap"])?;
                settings.wrap_v = number(&texture["wrapV"])?;
                settings.texture_type = number(&texture["textureType"])?;
                Some(Texture {
                    name: text(&texture["name"]),
                    label: text(&texture["label"])?,
                    file: text(&texture["file"]),
                    settings,
                    problem: text(&texture["problem"]),
                    packed_from: indices(&texture["packedFrom"]).unwrap_or_default(),
                })
            })
            .collect::<Option<Vec<_>>>()?;
        let clips = list("clips")
            .iter()
            .map(|clip| {
                Some(ClipEntry {
                    name: text(&clip["name"])?,
                    duration: clip["duration"].as_f64()? as f32,
                    looped: clip["loop"].as_bool()?,
                    channels: number(&clip["channels"])?,
                    keys: number(&clip["keys"])?,
                    targets: paths(&clip["targets"]),
                    root: clip["rootTravel"]
                        .as_array()
                        .and_then(|travel| {
                            let at = |index: usize| {
                                travel.get(index)?.as_f64().map(|value| value as f32)
                            };
                            Some([at(0)?, at(1)?, at(2)?])
                        })
                        .zip(clip["rootTurn"].as_f64().map(|turn| turn as f32)),
                    take: text(&clip["take"])?,
                    from: clip["from"].as_f64()? as f32,
                    to: clip["to"].as_f64()? as f32,
                })
            })
            .collect::<Option<Vec<_>>>()?;
        let skins = list("skins")
            .iter()
            .map(|skin| {
                Some(SkinEntry {
                    joints: number(&skin["joints"])?,
                    meshes: skin["meshes"].as_array()?.iter().map(text).collect::<Option<_>>()?,
                })
            })
            .collect::<Option<Vec<_>>>()?;

        Some(Self {
            scene: text(&value["scene"]),
            roots: indices(&value["roots"])?,
            nodes,
            meshes,
            materials,
            default_vertex_colors: value["defaultVertexColors"].as_bool()?,
            textures,
            clips,
            skins,
            morph_channels: number(&value["morphChannels"]).unwrap_or(0),
            paths: paths(&value["paths"]),
            root_bone: value["rootBone"].as_array().map(|names| {
                names.iter().filter_map(|name| name.as_str().map(ToOwned::to_owned)).collect()
            }),
            takes: list("takes")
                .iter()
                .filter_map(|take| {
                    Some(TakeEntry {
                        name: text(&take["name"])?,
                        duration: take["duration"].as_f64()? as f32,
                        rate: take["rate"].as_f64()? as f32,
                    })
                })
                .collect(),
        })
    }
}

/// Where an import keeps its description: beside its meshes, `<id>.json`.
#[must_use]
pub fn description_of(artifact: &Path) -> PathBuf {
    artifact.with_extension("json")
}

/// Where an import keeps a texture the model carries: beside its meshes, `<id>.Texture0.ktx2`, by
/// its place among [`Description::textures`]. Not by its label, which is the file's name for it
/// and may hold what a file's name cannot, `/` among them.
#[must_use]
pub fn texture_of(artifact: &Path, at: usize) -> PathBuf {
    let stem = artifact.file_stem().map(|stem| stem.to_string_lossy()).unwrap_or_default();
    artifact.with_file_name(format!("{stem}.Texture{at}.ktx2"))
}

/// Each node's transform turned and scaled as `wanted` says: its translation times the Scale
/// Factor, then, where the axes are turned, its translation `(-x, y, -z)` and its rotation
/// `(-x, y, -z, w)`. And each camera, left out where Import Cameras is off: its planes and its
/// height scaled with the model, and its node turned by [`camera_turns`], its children back.
#[cfg(feature = "editor")]
pub(crate) fn settle(described: &mut Description, wanted: &ModelImport) {
    let convert = wanted.axes == ImportAxes::Convert;
    for node in &mut described.nodes {
        node.translation = node.translation.map(|value| value * wanted.scale);
        if convert {
            let [x, y, z] = node.translation;
            node.translation = [-x, y, -z];
            let [x, y, z, w] = node.rotation;
            node.rotation = [-x, y, -z, w];
        }
        if !wanted.cameras {
            node.camera = None;
        }
        if let Some(camera) = &mut node.camera {
            camera.near *= wanted.scale;
            camera.far *= wanted.scale;
            camera.height *= wanted.scale;
        }
    }

    for (at, turn) in camera_turns(described, wanted) {
        let node = &mut described.nodes[at];
        node.rotation = (Quat::from_array(node.rotation) * turn).normalize().to_array();
        let back = turn.inverse();
        for child in node.children.clone() {
            let child = &mut described.nodes[child];
            child.translation = (back * Vec3::from_array(child.translation)).to_array();
            child.rotation = (back * Quat::from_array(child.rotation)).normalize().to_array();
        }
    }
}

/// What each camera's node is turned by after the import's own turn and scale, so that the camera
/// the engine puts on it looks where the file's looked: the turn from the engine's camera to the
/// file's ([`CameraEntry::view`]), and where the axes are turned, half a turn about Y before it,
/// as the turn about Y that turns the model, taken into each node from both sides, turns a camera,
/// which has no vertices to be turned with it, the other way. Its children are turned back by as
/// much, and so are a clip's keys of them; see [`super::animation`].
#[cfg(feature = "editor")]
pub(crate) fn camera_turns(described: &Description, wanted: &ModelImport) -> Vec<(usize, Quat)> {
    let half = if wanted.axes == ImportAxes::Convert {
        Quat::from_rotation_y(core::f32::consts::PI)
    } else {
        Quat::IDENTITY
    };
    described
        .nodes
        .iter()
        .enumerate()
        .filter_map(|(at, node)| {
            let camera = node.camera.as_ref()?;
            let turn = (half * Quat::from_array(camera.view)).normalize();
            (!turn.abs_diff_eq(Quat::IDENTITY, 1e-6)).then_some((at, turn))
        })
        .collect()
}

/// Imports every texture `source` carries inside it - `carried`, by its texture, as the reader
/// handed them over - as its description says to read and sample it, for the GPUs `target`
/// names, each beside `artifact` ([`texture_of`]); one that cannot be is left out, why written
/// into its description. How many were imported, and how many could not be.
#[cfg(feature = "editor")]
pub(crate) fn import_textures(
    source: &Path,
    carried: Vec<Option<Result<Vec<u8>, String>>>,
    described: &mut Description,
    target: &crate::import::ImportTarget,
    artifact: &Path,
) -> (u32, u32) {
    let (mut made, mut refused) = (0, 0);

    for (at, (bytes, entry)) in carried.into_iter().zip(described.textures.iter_mut()).enumerate() {
        let Some(bytes) = bytes else {
            continue;
        };

        let named = format!("{}#{}", source.display(), entry.label);
        let imported = bytes.and_then(|bytes| {
            crate::texture::import_bytes_for(
                &bytes,
                &named,
                &entry.settings,
                target,
                &texture_of(artifact, at),
            )
            .map_err(|error| error.to_string())
        });

        match imported {
            Ok(_) => made += 1,
            Err(why) => {
                refused += 1;
                entry.problem = Some(why);
            }
        }
    }

    (made, refused)
}
