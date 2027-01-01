//! A model imported into the project's cache: its meshes in the engine's own file, ready to copy
//! into what Bevy draws.
//!
//! # Why a cache
//!
//! Reading a glTF the way Bevy's loader does reads all of it whenever anything in it is asked
//! for: the JSON, every buffer (decoded from base64 if the file stores them as text), every
//! attribute converted, normals computed where the file has none, and MikkTSpace tangents for a
//! mesh whose material wants them, which the loader itself suggests computing ahead ("Consider
//! using a tool such as Blender to pre-compute the tangents", bevy_gltf 0.20.1,
//! `src/loader/mod.rs:848`). An import does all of that once, by the model's settings, and keeps
//! the result beside the textures in the project's `cache` folder, so a load is a copy. See
//! [`crate::texture`] for the folder.
//!
//! # Why the engine's own file
//!
//! A mesh has no standard container the way a texture has KTX2, and Bevy advises against storing
//! its `Mesh`: "storing a [`Mesh`] on disk is highly discouraged", its form "not valid across
//! different versions of Bevy" (bevy_mesh 0.20.1, `src/mesh.rs:3044-3053`). So the file is the
//! engine's; [`file`](mod@file) gives its layout, which no Bevy upgrade can renumber.
//!
//! # What is here
//!
//! - [`import`]: a model file and its settings in, an `.abymesh` file out. It depends only on
//!   files, like a texture's import, so the editor runs it on as many threads as it likes. A
//!   reader ([`gltf`] for glTF, [`fbx`] for FBX or OBJ through ufbx) hands what it read to the
//!   rest of the import in the form [`source`] defines, so everything after reading is the same
//!   for any format.
//! - [`contents`]: what an imported file holds, from its tables alone, for the Inspector.
//! - [`read_meshes`]: the requested meshes of an imported file, under their labels
//!   ([`labels`]), read by the registry on Bevy's IO threads; see
//!   `AssetRegistry::use_imported_model`. A skinned mesh comes with the box around each joint's
//!   vertices, which its bounds follow as it moves (bevy_mesh 0.20.1, `src/skinning.rs:71-87`).
//! - [`animation`]: its skins and clips, imported beside its meshes as an `.abyanim` file.

pub mod animation;
#[cfg(feature = "editor")]
mod cut;
#[cfg(feature = "editor")]
mod fbx;
pub mod file;
#[cfg(feature = "editor")]
mod gltf;
#[cfg(feature = "editor")]
pub mod labels;
#[cfg(feature = "editor")]
mod normals;
#[cfg(feature = "editor")]
pub mod root_motion;
pub mod scene;
#[cfg(feature = "editor")]
mod source;

#[cfg(test)]
mod tests;

use std::path::Path;

use bevy_asset::RenderAssetUsages;
use bevy_mesh::Mesh;
#[cfg(feature = "editor")]
use bevy_mesh::{Indices, PrimitiveTopology, VertexAttributeValues};

use crate::error::{AbyssError, AbyssResult};
#[cfg(feature = "editor")]
use crate::import::{
    ImportAxes, ImportIndexFormat, ImportNormals, ImportSettings, ImportShapeNormals,
    ImportTangents, ImportWrap, ModelImport,
};

pub use file::{Contents, Format, Row, Stream, StreamRow};
pub use scene::{Description, description_of, texture_of};

/// Imports `model`, a path under `assets`, into a cache inside them as `settings` say, and tells
/// `world` of it and of each texture it carries, as the editor does; the import's file.
#[cfg(test)]
pub(crate) fn import_for_test(
    world: &mut crate::world::AbyssWorld,
    assets: &Path,
    model: &str,
    settings: &ImportSettings,
) -> std::path::PathBuf {
    let artifact = assets.join("cache").join(model).with_extension(EXTENSION);
    import(&assets.join(model), settings, &animation::AnimationImport::default(), &artifact)
        .expect("the model imports");
    world.use_imported_model(model, &artifact).expect("the world takes its import");

    let json = std::fs::read_to_string(description_of(&artifact)).expect("its description");
    let described = Description::from_json(&json).expect("a description that reads");
    for (at, texture) in described.textures.iter().enumerate() {
        if texture.file.is_none() && texture.problem.is_none() {
            world
                .use_imported(
                    &format!("{model}#{}", texture.label),
                    &texture_of(&artifact, at),
                    texture.settings,
                )
                .expect("the world takes the texture's import");
        }
    }

    artifact
}

/// The importer's version: a cache holding a model imported by any other is imported again.
///
/// Raised whenever what [`import`] makes from the same source and settings changes.
pub const IMPORTER_VERSION: u32 = 1;

/// The extension an imported model's file has.
pub const EXTENSION: &str = "abymesh";

/// What an import made, as the cache records it and the inspector says it.
#[repr(C)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct ImportedModel {
    /// How many meshes it has: a glTF primitive each, or an FBX's or an OBJ's mesh's part of one
    /// material.
    pub meshes: u32,
    /// How many of its meshes of triangles have no tangents although they were asked for: a
    /// mesh with no texture coordinates, which MikkTSpace has nothing to work from.
    pub without_tangents: u32,
    /// How many vertices all its meshes have.
    pub vertices: u64,
    /// How many triangles all its meshes of triangles have.
    pub triangles: u64,
    /// How many bytes all its meshes' vertices and indices take.
    pub bytes: u64,
    /// How many textures it carries inside it were imported beside its meshes.
    pub textures: u32,
    /// How many textures it carries inside it could not be, each one's reason in its description.
    pub textures_refused: u32,
    /// How many blend shapes all its meshes keep.
    pub shapes: u32,
}

/// Imports the meshes of `source`, a model file, into `artifact` as `settings` say, and its skins
/// and clips beside it as `clips` say.
///
/// 1. Read by the reader for its format ([`read`]): a glTF as Bevy's glTF loader would read it,
///    an FBX or OBJ through ufbx into glTF terms; then every node, mesh, skin and clip converted
///    to the engine's axes where the settings say.
/// 2. Scaled by the Scale Factor.
/// 3. Normals imported, computed by the smoothing angle where a mesh has none or the settings say
///    ([`normals`]), or left out.
/// 4. Tangents imported (where normals were too), computed with MikkTSpace through Bevy's
///    `generate_tangents`, or left out.
/// 5. Indices two bytes each where a mesh's vertices fit, otherwise, or where the settings say,
///    four.
/// 6. Written as an `.abymesh` file beside `artifact` that then replaces it, so a reader never
///    finds half of one.
/// 7. The rest of the file (its nodes, materials and textures, which the editor makes the model's
///    prefab from; [`scene`]) described as JSON beside it ([`description_of`]), and each texture
///    embedded in the model imported beside it too ([`texture_of`]), as its use and sampler say.
///    A texture that cannot be imported is left out, with the reason in the description; the
///    model is imported anyway.
/// 8. Its skins and clips written beside it as an `.abyanim` file ([`animation`]) and listed in
///    its description; a model with neither gets none, and one an earlier import wrote is
///    removed.
///
/// # Errors
///
/// [`AbyssError::InvalidImportSettings`] for settings this build does not know, and
/// [`AbyssError::InvalidMesh`] for a source that cannot be read or an artifact that cannot be
/// written, naming the file and the reason.
#[cfg(feature = "editor")]
pub fn import(
    source: &Path,
    settings: &ImportSettings,
    clips: &animation::AnimationImport,
    artifact: &Path,
) -> AbyssResult<ImportedModel> {
    import_under(None, source, settings, clips, artifact)
}

/// As [`import`], an image whose maps are packed found under `root`, the asset root, by its name
/// nearest the model where it is neither where the file says nor beside the model, as the editor
/// finds an image a model names; none looks for none.
///
/// # Errors
///
/// As [`import`].
#[cfg(feature = "editor")]
pub fn import_under(
    root: Option<&Path>,
    source: &Path,
    settings: &ImportSettings,
    clips: &animation::AnimationImport,
    artifact: &Path,
) -> AbyssResult<ImportedModel> {
    let wanted = settings.model()?;
    let source::Source {
        description: mut described,
        mut primitives,
        carried,
        skins,
        clips: read_clips,
        morph_channels,
    } = read(source, root)?;
    scene::settle(&mut described, &wanted);

    // Blend shapes left out where the settings say, and past the most Bevy draws: whole shapes, a
    // target for each frame of one.
    for mesh in &mut described.meshes {
        if !wanted.blend_shapes {
            mesh.shapes.clear();
        }
        let fitting = primitives
            .iter()
            .filter(|primitive| mesh.primitives.iter().any(|of| of.label == primitive.label))
            .map(|primitive| fitting(&primitive.shapes))
            .min()
            .unwrap_or(MAX_SHAPES);
        if mesh.shapes.len() > fitting {
            made_shapes_dropped(&mut mesh.shapes, fitting);
        }
    }

    let mut made = ImportedModel { meshes: primitives.len() as u32, ..Default::default() };
    for primitive in &mut primitives {
        let names = shape_names(&described, &primitive.label);
        keep(&mut primitive.shapes, names.len(), primitive.mesh.count_vertices());

        turn(&mut primitive.mesh, &mut primitive.shapes, &wanted);
        if !shape(&mut primitive.mesh, &mut primitive.shapes, &wanted) {
            made.without_tangents += 1;
        }
        split(&mut primitive.shapes, primitive.mesh.count_vertices(), &names);
        made.vertices += primitive.mesh.count_vertices() as u64;
        made.triangles += triangles(&primitive.mesh);
    }

    made.shapes = described.meshes.iter().map(|mesh| mesh.shapes.len() as u32).sum();

    let written: Vec<file::Written<'_>> = primitives
        .iter()
        .map(|primitive| file::Written {
            label: &primitive.label,
            name: &primitive.name,
            mesh: &primitive.mesh,
            shapes: &primitive.shapes,
            shape_names: primitive.shapes.names.iter().map(String::as_str).collect(),
        })
        .collect();
    let bytes = file::write(IMPORTER_VERSION, &written)?;
    made.bytes = Contents::read(&bytes, bytes.len())?.meshes.iter().map(Row::bytes).sum();

    let written = |path: &Path, bytes: &[u8]| {
        crate::texture::write_whole(path, bytes).map_err(|why| {
            AbyssError::InvalidMesh(format!("`{}` could not be imported: {why}", path.display()))
        })
    };
    written(artifact, &bytes)?;

    (made.textures, made.textures_refused) = scene::import_textures(
        source,
        carried,
        &mut described,
        &crate::import::ImportTarget::DESKTOP,
        artifact,
    );

    let animated =
        animation::assemble(&described, &skins, &read_clips, morph_channels, &wanted, clips);
    described.morph_channels = animated.morph_channels;
    described.paths = animation::node_paths(&described, wanted.preserve_hierarchy);
    described.skins = animated
        .file
        .skins
        .iter()
        .map(|skin| scene::SkinEntry {
            joints: skin.joints.len() as u32,
            meshes: skin.meshes.clone(),
        })
        .collect();
    described.root_bone = animated.root_bone.clone();
    described.clips = animated
        .file
        .clips
        .iter()
        .enumerate()
        .map(|(at, clip)| scene::ClipEntry {
            name: clip.name.clone(),
            duration: clip.duration,
            looped: clip.looped,
            channels: clip.channels.len() as u32,
            keys: clip.channels.iter().map(|channel| channel.times.len() as u32).max().unwrap_or(0),
            targets: {
                let mut targets: Vec<Vec<String>> = Vec::new();
                for channel in &clip.channels {
                    if !targets.contains(&channel.target) {
                        targets.push(channel.target.clone());
                    }
                }
                targets
            },
            root: animated.roots.get(at).copied().flatten(),
            take: animated
                .cuts
                .get(at)
                .map_or_else(|| clip.name.clone(), |(take, _, _)| take.clone()),
            from: animated.cuts.get(at).map_or(0.0, |&(_, from, _)| from),
            to: animated.cuts.get(at).map_or(clip.duration, |&(_, _, to)| to),
        })
        .collect();
    described.takes = animated.takes.clone();
    let beside = animation::animation_of(artifact);
    if animated.file.skins.is_empty() && animated.file.clips.is_empty() {
        if beside.exists() {
            std::fs::remove_file(&beside).map_err(|error| {
                AbyssError::InvalidMesh(format!(
                    "`{}` could not be taken away: {error}",
                    beside.display()
                ))
            })?;
        }
    } else {
        written(&beside, &animation::write(IMPORTER_VERSION, &animated.file))?;
    }

    written(&description_of(artifact), described.to_json().as_bytes())?;
    Ok(made)
}

/// Imports each texture `source`, a model's file, carries inside it again for the GPUs `target`
/// names, each where [`texture_of`] puts it beside `artifact`, read and sampled as its own import
/// reads them ([`import`]'s step 7): the textures a game built for a phone ships of a model, kept
/// in that platform's cache beside no mesh, a model's meshes being the same for every GPU. An image
/// whose maps are packed is found under `root` as [`import_under`] finds it. How many were
/// imported, and how many could not be.
///
/// # Errors
///
/// [`AbyssError::InvalidImportSettings`] for a target this build does not name, and as
/// [`import`]'s reading.
#[cfg(feature = "editor")]
pub fn import_textures_for(
    root: Option<&Path>,
    source: &Path,
    target: &crate::import::ImportTarget,
    artifact: &Path,
) -> AbyssResult<(u32, u32)> {
    target.target()?;
    let source::Source { mut description, carried, .. } = read(source, root)?;
    Ok(scene::import_textures(source, carried, &mut description, target, artifact))
}

/// Writes each image `source`, a model's file, carries inside it into `folder`, as it carries it -
/// a PNG as a PNG, a JPEG as a JPEG, a TGA an FBX carries as the PNG it is read as - named by its
/// texture's place, `Texture0.png`, as its import keeps it ([`texture_of`]); and says how many it
/// wrote. What the editor's Extract Materials
/// writes out beside the material files it makes. One whose kind cannot be told is left out. Maps
/// the import packs are packed and written too, their images found under `root` as
/// [`import_under`] finds them.
///
/// # Errors
///
/// As [`import`]'s reading, and [`AbyssError::InvalidMesh`] for a folder or an image that cannot be
/// written.
#[cfg(feature = "editor")]
pub fn extract_images(root: Option<&Path>, source: &Path, folder: &Path) -> AbyssResult<u32> {
    let read = read(source, root)?;
    let failed = |error: std::io::Error| {
        AbyssError::InvalidMesh(format!(
            "`{}`'s images could not be written to `{}`: {error}",
            source.display(),
            folder.display()
        ))
    };
    std::fs::create_dir_all(folder).map_err(failed)?;

    let mut written = 0;
    for (at, carried) in read.carried.into_iter().enumerate() {
        let Some(Ok(bytes)) = carried else {
            continue;
        };
        let Some(extension) = image::guess_format(&bytes)
            .ok()
            .and_then(|format| format.extensions_str().first().copied())
        else {
            continue;
        };
        std::fs::write(folder.join(format!("Texture{at}.{extension}")), &bytes).map_err(failed)?;
        written += 1;
    }
    Ok(written)
}

/// Reads `source` with the reader its kind of file takes: an FBX or an OBJ through ufbx, and a
/// glTF, `.gltf` or `.glb`, otherwise; then each of its parts labeled by its names, whatever
/// the reader labeled it by ([`labels`]).
///
/// # Errors
///
/// As the reader's; see [`fbx::read`] and [`gltf::read`].
#[cfg(feature = "editor")]
fn read(source: &Path, root: Option<&Path>) -> AbyssResult<source::Source> {
    let mut read = if fbx::reads(source) { fbx::read(source, root)? } else { gltf::read(source)? };
    labels::name(&mut read);
    Ok(read)
}

/// The most blend shapes a mesh keeps: as many as Bevy draws (bevy_mesh 0.20.1,
/// `src/morph.rs:15`, `MAX_MORPH_WEIGHTS`).
pub const MAX_SHAPES: usize = bevy_mesh::morph::MAX_MORPH_WEIGHTS;

/// A mesh's shapes past the first `fitting` left out, the import saying so.
#[cfg(feature = "editor")]
fn made_shapes_dropped(shapes: &mut Vec<scene::ShapeEntry>, fitting: usize) {
    bevy_log::warn!(
        "a mesh has {} blend shapes, and the first {fitting} are kept: Bevy draws no more than \
         {MAX_SHAPES} targets, and a shape of in-betweens is drawn by one for each of its frames",
        shapes.len()
    );
    shapes.truncate(fitting);
}

/// How many of a primitive's shapes Bevy draws whole: those whose frames are the first
/// [`MAX_SHAPES`] or fewer.
#[cfg(feature = "editor")]
fn fitting(shapes: &source::Shapes) -> usize {
    match shapes.frames.get(MAX_SHAPES) {
        _ if shapes.frames.is_empty() => MAX_SHAPES,
        Some(&(cut, _)) => cut,
        None => usize::MAX,
    }
}

/// A primitive's shapes, or frames of them, of the first `kept` shapes of its mesh alone.
#[cfg(feature = "editor")]
fn keep(shapes: &mut source::Shapes, kept: usize, vertices: usize) {
    let frames = if shapes.frames.is_empty() {
        shapes.count.min(kept)
    } else {
        shapes.frames.iter().take_while(|&&(of, _)| of < kept).count()
    };
    shapes.changes.truncate(frames * vertices);
    shapes.normals.resize(frames, false);
    shapes.frames.truncate(frames);
    shapes.count = frames;
}

/// A primitive's shapes made the targets Bevy draws them by, each named as
/// [`crate::shapes::Targets`] reads them, `names` its mesh's: a shape of its own, a frame at 1
/// alone, by its name; and each frame of a shape of in-betweens by its name,
/// [`crate::shapes::FRAME`] and its weight, the change from the frame before it on its side of 0,
/// or from the mesh itself. Taken once the normals are, so that a frame's are worked out from
/// the whole of it.
#[cfg(feature = "editor")]
fn split(shapes: &mut source::Shapes, vertices: usize, names: &[&str]) {
    let name = |of: usize| names.get(of).copied().unwrap_or_default();
    if shapes.frames.is_empty() {
        shapes.names = names.iter().take(shapes.count).map(|&name| name.to_owned()).collect();
        return;
    }

    let frames = &shapes.frames;
    let whole = shapes.changes.clone();
    shapes.names = Vec::with_capacity(frames.len());
    for (at, &(of, weight)) in frames.iter().enumerate() {
        let alone = frames.iter().filter(|&&(other, _)| other == of).count() == 1;
        shapes.names.push(if alone && weight == 1.0 {
            name(of).to_owned()
        } else {
            format!("{}{}{weight}", name(of), crate::shapes::FRAME)
        });
        let before = at
            .checked_sub(1)
            .filter(|&before| frames[before].0 == of && (frames[before].1 > 0.0) == (weight > 0.0));
        let Some(before) = before else {
            continue;
        };
        for vertex in 0..vertices {
            let (was, now) = (whole[before * vertices + vertex], whole[at * vertices + vertex]);
            shapes.changes[at * vertices + vertex] = bevy_mesh::morph::MorphAttributes::new(
                now.position - was.position,
                now.normal - was.normal,
                now.tangent - was.tangent,
            );
        }
    }
}

/// The names of the blend shapes of the mesh `label` is a primitive of.
#[cfg(feature = "editor")]
fn shape_names<'a>(described: &'a Description, label: &str) -> Vec<&'a str> {
    described
        .meshes
        .iter()
        .find(|mesh| mesh.primitives.iter().any(|primitive| primitive.label == label))
        .map(|mesh| mesh.shapes.iter().map(|shape| shape.name.as_str()).collect())
        .unwrap_or_default()
}

/// A mesh's positions, normals and tangents turned as the axes say: the half turn about Y that
/// Bevy's glTF loader gives them (bevy_gltf 0.20.1, `src/convert_coordinates.rs:14-31`), `x` and
/// `z` the other way, a tangent's handedness kept; and its blend shapes' changes with them.
#[cfg(feature = "editor")]
fn turn(mesh: &mut Mesh, shapes: &mut source::Shapes, wanted: &ModelImport) {
    if wanted.axes != ImportAxes::Convert {
        return;
    }

    let turned = |value: bevy_math::Vec3| bevy_math::Vec3::new(-value.x, value.y, -value.z);
    for change in &mut shapes.changes {
        change.position = turned(change.position);
        change.normal = turned(change.normal);
        change.tangent = turned(change.tangent);
    }

    for attribute in [Mesh::ATTRIBUTE_POSITION, Mesh::ATTRIBUTE_NORMAL] {
        if let Some(VertexAttributeValues::Float32x3(values)) = mesh.attribute_mut(attribute) {
            for value in values {
                *value = [-value[0], value[1], -value[2]];
            }
        }
    }

    if let Some(VertexAttributeValues::Float32x4(values)) =
        mesh.attribute_mut(Mesh::ATTRIBUTE_TANGENT)
    {
        for value in values {
            *value = [-value[0], value[1], -value[2], value[3]];
        }
    }
}

/// Steps 2 to 5 of [`import`] for one mesh: whether it has tangents, or was not asked for them.
/// Its blend shapes' changes follow: moved as far as its positions are scaled, gathered as its
/// vertices are where normals calculated split them, their turns of the normals as Blend Shape
/// Normals says ([`shape_normals`]), and with no turn of a tangent the file's did not come with.
#[cfg(feature = "editor")]
fn shape(mesh: &mut Mesh, shapes: &mut source::Shapes, wanted: &ModelImport) -> bool {
    if wanted.scale != 1.0
        && let Some(VertexAttributeValues::Float32x3(positions)) =
            mesh.attribute_mut(Mesh::ATTRIBUTE_POSITION)
    {
        for position in positions {
            *position = position.map(|value| value * wanted.scale);
        }
    }
    for change in &mut shapes.changes {
        change.position *= wanted.scale;
    }

    let triangles = mesh.primitive_topology() == PrimitiveTopology::TriangleList;
    let imported = mesh.attribute(Mesh::ATTRIBUTE_NORMAL).is_some();
    let calculated = match wanted.normals {
        ImportNormals::None => {
            mesh.remove_attribute(Mesh::ATTRIBUTE_NORMAL);
            false
        }
        ImportNormals::Import | ImportNormals::Default if imported => false,
        _ if triangles => {
            let before = mesh.count_vertices();
            if let Some(sources) = normals::calculate(mesh, wanted.smoothing_angle) {
                gather_shapes(shapes, before, &sources);
            }
            true
        }
        _ => false,
    };

    shape_normals(mesh, shapes, wanted, calculated && triangles);

    // A file's tangents go with its normals: against normals worked out here they are wrong.
    let wants_tangents =
        wanted.tangents != ImportTangents::None && wanted.normals != ImportNormals::None;
    let keeps_tangents =
        matches!(wanted.tangents, ImportTangents::Import | ImportTangents::Default)
            && !calculated
            && mesh.attribute(Mesh::ATTRIBUTE_TANGENT).is_some();
    if !keeps_tangents {
        for change in &mut shapes.changes {
            change.tangent = bevy_math::Vec3::ZERO;
        }
        mesh.remove_attribute(Mesh::ATTRIBUTE_TANGENT);
        let can = triangles
            && mesh.attribute(Mesh::ATTRIBUTE_NORMAL).is_some()
            && mesh.attribute(Mesh::ATTRIBUTE_UV_0).is_some();
        if wants_tangents
            && can
            && let Err(why) = mesh.generate_tangents()
        {
            bevy_log::debug!("tangents could not be calculated: {why}");
        }
    }

    narrow(mesh, wanted.index_format);
    !wants_tangents || !triangles || mesh.attribute(Mesh::ATTRIBUTE_TANGENT).is_some()
}

/// A mesh's blend shapes' turns of its normals, as Blend Shape Normals says: the file's for a shape
/// it gives them for, where the mesh's normals are the file's, and otherwise calculated
/// ([`normals::shapes`]); all calculated for Calculate; none for None, or a mesh with no normals,
/// and none for a shape the file gave none on a mesh that is no list of triangles.
#[cfg(feature = "editor")]
fn shape_normals(
    mesh: &Mesh,
    shapes: &mut source::Shapes,
    wanted: &ModelImport,
    normals_calculated: bool,
) {
    let vertices = mesh.count_vertices();
    let given = |shape: usize| shapes.normals.get(shape).copied().unwrap_or(false);
    let calculate: Vec<usize> = match wanted.shape_normals {
        _ if mesh.attribute(Mesh::ATTRIBUTE_NORMAL).is_none() => Vec::new(),
        ImportShapeNormals::None => Vec::new(),
        ImportShapeNormals::Calculate => (0..shapes.count).collect(),
        _ if normals_calculated => (0..shapes.count).collect(),
        _ => (0..shapes.count).filter(|&shape| !given(shape)).collect(),
    };
    let keep = |shape: usize| {
        mesh.attribute(Mesh::ATTRIBUTE_NORMAL).is_some()
            && !normals_calculated
            && matches!(
                wanted.shape_normals,
                ImportShapeNormals::Import | ImportShapeNormals::Default
            )
            && given(shape)
    };
    for shape in 0..shapes.count {
        if !keep(shape) {
            for change in shapes.changes.iter_mut().skip(shape * vertices).take(vertices) {
                change.normal = bevy_math::Vec3::ZERO;
            }
        }
    }
    if mesh.primitive_topology() == PrimitiveTopology::TriangleList {
        normals::shapes(mesh, shapes, &calculate, wanted.smoothing_angle);
    }
}

/// Each blend shape's changes taken at `sources`, the vertex of the `before` a mesh had that
/// each of its new ones is, shape after shape.
#[cfg(feature = "editor")]
fn gather_shapes(shapes: &mut source::Shapes, before: usize, sources: &[u32]) {
    if shapes.count == 0 {
        return;
    }
    let mut gathered = Vec::with_capacity(shapes.count * sources.len());
    for shape in shapes.changes.chunks_exact(before) {
        gathered.extend(sources.iter().map(|&source| shape[source as usize]));
    }
    shapes.changes = gathered;
}

/// A mesh's indices made the size `format` says: two bytes where they can name every vertex,
/// 65,535 vertices or fewer, unless four are asked for.
#[cfg(feature = "editor")]
fn narrow(mesh: &mut Mesh, format: ImportIndexFormat) {
    let fits =
        format != ImportIndexFormat::UInt32 && mesh.count_vertices() <= usize::from(u16::MAX);
    let Some(indices) = mesh.remove_indices() else {
        return;
    };

    mesh.insert_indices(match (indices, fits) {
        (Indices::U32(wide), true) => {
            Indices::U16(wide.into_iter().map(|index| index as u16).collect())
        }
        (Indices::U16(narrow), false) => Indices::U32(narrow.into_iter().map(u32::from).collect()),
        (kept, _) => kept,
    });
}

/// How many triangles a mesh draws.
#[cfg(feature = "editor")]
fn triangles(mesh: &Mesh) -> u64 {
    let corners = mesh.indices().map_or(mesh.count_vertices(), Indices::len) as u64;
    match mesh.primitive_topology() {
        PrimitiveTopology::TriangleList => corners / 3,
        PrimitiveTopology::TriangleStrip => corners.saturating_sub(2),
        _ => 0,
    }
}

/// What an imported file holds, read from its tables alone.
///
/// # Errors
///
/// [`AbyssError::InvalidMesh`] for a file that cannot be read, or is not one this build writes.
pub fn contents(artifact: &Path) -> AbyssResult<Contents> {
    let mut opened =
        std::fs::File::open(artifact).map_err(|error| unreadable(artifact, &error.to_string()))?;
    contents_of(artifact, &mut opened)
}

/// [`contents`], of a file already open, at its start.
fn contents_of(artifact: &Path, opened: &mut std::fs::File) -> AbyssResult<Contents> {
    let length = opened.metadata().map_err(|error| unreadable(artifact, &error.to_string()))?.len();
    contents_in(artifact, opened, length as usize)
}

/// [`contents`], of `length` bytes read from their start: a file, or an import a pack holds.
fn contents_in(
    artifact: &Path,
    opened: &mut impl std::io::Read,
    length: usize,
) -> AbyssResult<Contents> {
    let failed = |error: std::io::Error| unreadable(artifact, &error.to_string());

    // The header says where the names end; what is read is the header, then up to there.
    let mut start = vec![0u8; 64];
    if length < start.len() {
        return Err(unreadable(artifact, "it is not an .abymesh file"));
    }
    opened.read_exact(&mut start).map_err(failed)?;
    let end = Contents::tables_end(&start)?.clamp(start.len(), length);
    start.resize(end, 0);
    opened.read_exact(&mut start[64..]).map_err(failed)?;
    Contents::read(&start, length)
}

/// How flat an edge must be for an imported mesh's normals worked out here to be smoothed across
/// it, in degrees: what a model's Normals Smoothing Angle starts at.
#[cfg(feature = "editor")]
const MADE_SMOOTHING: u32 = 60;

/// Writes the mesh `data` describes, which a package's or the game's importer made, to `artifact`
/// as a mesh file holding it alone under `label`, read as a model's import is: its normals worked
/// out where it gives none, smoothed across edges flatter than 60 degrees.
///
/// # Errors
///
/// [`AbyssError::InvalidMesh`] for data that cannot describe a mesh, and for a file that cannot be
/// written, naming it and why.
#[cfg(feature = "editor")]
pub fn write_made(
    label: &str,
    data: &crate::asset::MeshData<'_>,
    artifact: &Path,
) -> AbyssResult<()> {
    data.validate()?;
    let mut mesh = data.build();
    if data.normals.is_none() {
        normals::calculate(&mut mesh, MADE_SMOOTHING);
    }

    let shapes = source::Shapes::default();
    let written =
        file::Written { label, name: label, mesh: &mesh, shapes: &shapes, shape_names: Vec::new() };
    let bytes = file::write(IMPORTER_VERSION, &[written])?;
    crate::texture::write_whole(artifact, &bytes).map_err(|why| {
        AbyssError::InvalidMesh(format!("`{}` could not be written: {why}", artifact.display()))
    })
}

/// The meshes labeled `labels` out of an imported file, each as Bevy keeps it, or why it could
/// not be read; its tables read first, then only those meshes' streams and indices, each straight
/// into the array Bevy keeps.
///
/// Run on Bevy's IO threads; see `AssetRegistry::use_imported_model`.
///
/// # Errors
///
/// [`AbyssError::InvalidMesh`] for a file that cannot be read or is not one this build writes;
/// each mesh it does not have, or that cannot be read, is its own error beside its label.
pub fn read_meshes(
    artifact: &Path,
    labels: &[String],
) -> AbyssResult<Vec<(String, AbyssResult<Mesh>)>> {
    let mut opened =
        std::fs::File::open(artifact).map_err(|error| unreadable(artifact, &error.to_string()))?;
    let length = opened.metadata().map_err(|error| unreadable(artifact, &error.to_string()))?.len();
    meshes_in(artifact, &mut opened, length as usize, labels)
}

/// The corners and triangles of the mesh labeled `label` in an imported file, as
/// [`crate::asset::geometry`] reads a mesh: what a package bakes of a model as the editor imports
/// it. `None` for a mesh that is not a list of triangles.
///
/// # Errors
///
/// As [`read_meshes`], and the mesh's own error where it has no such mesh or it cannot be read.
pub fn geometry_of(artifact: &Path, label: &str) -> AbyssResult<Option<crate::asset::Geometry>> {
    let (_, read) = read_meshes(artifact, &[label.to_owned()])?
        .pop()
        .ok_or_else(|| unreadable(artifact, &format!("it has no mesh {label}")))?;
    Ok(crate::asset::geometry(&read?))
}

/// [`read_meshes`], out of an import's bytes already in hand: a model a pack holds, `artifact`
/// naming it in what is said of it.
///
/// # Errors
///
/// As [`read_meshes`].
pub fn read_meshes_from(
    artifact: &Path,
    bytes: Vec<u8>,
    labels: &[String],
) -> AbyssResult<Vec<(String, AbyssResult<Mesh>)>> {
    let length = bytes.len();
    meshes_in(artifact, &mut std::io::Cursor::new(bytes), length, labels)
}

/// The meshes labeled `labels` out of `length` bytes of an import, from their start.
fn meshes_in(
    artifact: &Path,
    opened: &mut (impl std::io::Read + std::io::Seek),
    length: usize,
    labels: &[String],
) -> AbyssResult<Vec<(String, AbyssResult<Mesh>)>> {
    opened
        .seek(std::io::SeekFrom::Start(0))
        .map_err(|error| unreadable(artifact, &error.to_string()))?;
    let contents = contents_in(artifact, opened, length)?;
    let rows: bevy_platform::collections::HashMap<&str, &Row> =
        contents.meshes.iter().map(|row| (row.label.as_str(), row)).collect();

    Ok(labels
        .iter()
        .map(|label| {
            let read = match rows.get(label.as_str()) {
                Some(row) => file::mesh(opened, row, RenderAssetUsages::default())
                    .map(skin_bounds)
                    .map_err(|error| unreadable(artifact, &format!("{label}: {error}"))),
                None => Err(unreadable(artifact, &format!("it has no mesh {label}"))),
            };
            (label.clone(), read)
        })
        .collect())
}

/// A skinned mesh with the box round each of its joints' vertices, which Bevy moves its bounds by
/// as its joints move, as its glTF loader makes one by default (bevy_gltf 0.20.1,
/// `src/loader/mod.rs:863-868`); any other mesh as it is. A mesh whose joints Bevy cannot box keeps
/// the box of its bind pose.
fn skin_bounds(mut mesh: Mesh) -> Mesh {
    if mesh.attribute(Mesh::ATTRIBUTE_JOINT_INDEX).is_some()
        && let Err(why) = mesh.generate_skinned_mesh_bounds()
    {
        bevy_log::debug!("a skinned mesh's bounds could not be made: {why}");
    }
    mesh
}

fn unreadable(artifact: &Path, why: &str) -> AbyssError {
    AbyssError::InvalidMesh(format!(
        "`{}` could not be read as an imported model: {why}",
        artifact.display()
    ))
}

/// A texture's wraps across and down as its settings say them: Repeat across is nothing said, and
/// down nothing said where it wraps as across does.
#[cfg(feature = "editor")]
fn said_wraps(across: ImportWrap, down: ImportWrap) -> (u32, u32) {
    let wrap = if across == ImportWrap::Repeat { ImportWrap::Default } else { across };
    let wrap_v = if down == across { ImportWrap::Default } else { down };
    (wrap as u32, wrap_v as u32)
}
