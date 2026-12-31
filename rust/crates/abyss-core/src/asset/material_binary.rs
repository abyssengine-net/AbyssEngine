//! A material as a pack holds it: the `.abymat` file a material file becomes when a game is
//! packed.
//!
//! # Why a second form
//!
//! A `.mat` is the material's source: text a person reads, diffs and edits, saved as edited, its
//! images and shader named by path as well as id. What a built game reads is compiled from it
//! when the pack is written: numbers as the engine keeps them, every reference an id and nothing
//! else, and a game shader's values as the block the GPU is given.
//!
//! # Layout
//!
//! Every number little-endian.
//!
//! | At | What |
//! | :-- | :-- |
//! | 0 | `ABYMAT\0\0`, this layout's version, the kind - 0 Bevy's own surface, 1 a game's shader - how many references and values, how long the names are, and how a game's shader's material is drawn - its alpha mode in the low byte, as [`AlphaKind`] numbers it, 0 opaque, and 1 in the next where it is drawn from both sides; 32 bytes |
//! | 32 | Bevy's own surface: its twenty-one numbers, as a [`MaterialSpec`] holds them, 84 bytes. A game's shader: its layout's fingerprint, 16 bytes, and its value block, 256 bytes |
//! | | The references, 32 bytes each: where its slot's name is in the names and how long it is, and the file's identity |
//! | | A game's shader's values, 20 bytes each: where its name is and how long, its offset in the block, its kind and how many numbers |
//! | | The names, UTF-8 |
//!
//! A reference is a slot's name and an id: `base_color` and an image's id for Bevy's standard
//! material; a texture's name in the shader and an image's id, and [`SHADER_ID`] and the shader's
//! id, for a game's shader. An image a package's or the game's importer made of a file,
//! `rocks.vox#Atlas`, has no identity of its own: its file's is the reference's, and its label
//! follows the slot's name after `#`, `base_color#Atlas`.
//!
//! A game shader's values are its block as the GPU takes it, with its layout beside it. The block
//! is copied whole when the shader is the one it was packed with, which its layout's fingerprint
//! tells; a shader changed since (a later pack's, say) takes each value whose name, kind and size
//! it still has, as a material does when its shader is saved again ([`ShaderMaterial::carried`]),
//! and the rest start at the shader's defaults.

use super::index::{AssetIndex, FileId};
use super::material_file::{MaterialFile, SHADER_ID, STANDARD_TEXTURES};
use super::{AlphaKind, MaterialSpec};
use crate::error::{AbyssError, AbyssResult};
use crate::layout::FieldKind;
use crate::shading::{PARAMS_BYTES, ShaderLayout, ShaderMaterial, ShaderParam};

/// What the file starts with.
pub const MAGIC: [u8; 8] = *b"ABYMAT\0\0";

/// The layout's version: a file of any other is refused.
pub const VERSION: u32 = 1;

/// The extension a packed material has.
pub const EXTENSION: &str = "abymat";

const HEADER: usize = 32;
/// How many numbers Bevy's own surface is kept as.
const STANDARD_NUMBERS: usize = 22;
const STANDARD_BODY: usize = STANDARD_NUMBERS * 4;
const SHADER_BODY: usize = 16 + PARAMS_BYTES as usize;
const REFERENCE: usize = 32;
const VALUE: usize = 20;
const WORDS: usize = (PARAMS_BYTES / 4) as usize;

/// A packed material, read.
#[derive(Debug, Clone, PartialEq)]
pub enum PackedMaterial {
    /// Bevy's own surface: its numbers, its texture ids left empty, and the image each of its five
    /// slots names, in [`STANDARD_TEXTURES`]' order.
    Standard {
        /// Its numbers.
        spec: MaterialSpec,
        /// The image each slot names, by identity.
        textures: [Option<FileId>; 5],
        /// The piece of its file each slot's image is, where an importer made it: `Atlas` of
        /// `rocks.vox#Atlas`; none for an image file's.
        labels: Box<[Option<String>; 5]>,
    },
    /// A game's shader.
    Shaded {
        /// The shader, by identity.
        shader: FileId,
        /// How it is drawn over what is behind it.
        alpha: AlphaKind,
        /// Whether its back faces are drawn too.
        double_sided: bool,
        /// Its layout's fingerprint when it was packed; see [`fingerprint`].
        fingerprint: [u8; 16],
        /// Its value block, a word at a time.
        block: Vec<u32>,
        /// Each value the block holds, as the shader laid it out when it was packed: its name, its
        /// offset, its kind and how many numbers. Enough to carry it into another layout.
        params: Vec<ShaderParam>,
        /// The image each texture the shader names is given, by the texture's name, followed by
        /// `#` and the piece of its file the image is where an importer made it: `noise#Atlas`.
        textures: Vec<(String, FileId)>,
    },
}

/// A shader's layout, as sixteen bytes that differ whenever where its values are does: each value's
/// name, offset, kind and size, and each texture's name.
pub fn fingerprint(layout: &ShaderLayout) -> [u8; 16] {
    let mut hasher = blake3::Hasher::new();
    hasher.update(&layout.size.to_le_bytes());
    for param in &layout.params {
        hasher.update(param.name.as_bytes());
        hasher.update(&[0]);
        for number in [param.offset, param.kind as u32, param.count] {
            hasher.update(&number.to_le_bytes());
        }
    }
    for texture in &layout.textures {
        hasher.update(texture.as_deref().unwrap_or("").as_bytes());
        hasher.update(&[0]);
    }

    let mut bytes = [0u8; 16];
    bytes.copy_from_slice(&hasher.finalize().as_bytes()[..16]);
    bytes
}

/// The `.abymat` a material file at `path` packs into: every image and its shader by the identity
/// `index` gives it, and a game's shader's values laid out as `layout` - the shader's, as it is
/// now - says.
///
/// # Errors
///
/// [`AbyssError::InvalidMaterial`], naming `path`, for a value given in a shape its shader does not
/// take, a file it names that `index` has no identity for - a pack finds a file by nothing else -
/// or a game's shader with no `layout` given.
pub fn pack(
    file: &MaterialFile,
    path: &str,
    index: &AssetIndex,
    layout: Option<&ShaderLayout>,
) -> AbyssResult<Vec<u8>> {
    let id_of = |slot: &str, named: Option<String>| -> AbyssResult<Option<(String, FileId)>> {
        let Some(named) = named else {
            return Ok(None);
        };
        // A piece of a file an importer made, `rocks.vox#Atlas`, is its file's identity with its
        // label after the slot's name.
        let (file, slot) = match named.split_once('#') {
            Some((file, label)) => (file, format!("{slot}#{label}")),
            None => (named.as_str(), slot.to_owned()),
        };
        // Where the file is now, which its identity has found already: what it was given by is
        // known to the index by that path.
        index.id_of(file).map(|id| Some((slot, id))).ok_or_else(|| {
            AbyssError::InvalidMaterial(format!(
                "`{path}` names `{named}`, which has no identity to be packed by"
            ))
        })
    };

    let mut references: Vec<(String, FileId)> = Vec::new();
    let mut values: Vec<ShaderParam> = Vec::new();
    let mut body = Vec::new();
    let mut alpha = AlphaKind::Opaque;
    let mut double_sided = false;

    let kind = match file.shader_in(index) {
        None => {
            let (spec, textures) = file.standard(path, index)?;
            for (slot, named) in STANDARD_TEXTURES.into_iter().zip(textures) {
                if let Some(reference) = id_of(slot, named)? {
                    references.push(reference);
                }
            }
            for number in spec_numbers(&spec) {
                body.extend_from_slice(&number.to_le_bytes());
            }
            0u32
        }
        Some(shader) => {
            let layout = layout.ok_or_else(|| {
                AbyssError::InvalidMaterial(format!(
                    "`{path}` runs `{shader}`, whose layout was not given to pack it with"
                ))
            })?;
            let shader_id = id_of(SHADER_ID, Some(crate::packages::shader_named(&shader)))?
                .expect("a shader named is a reference");
            references.push(shader_id);

            let given = file.shader_values(path, &layout.params)?;
            alpha = file.shader_alpha(path)?;
            double_sided = file.shader_double_sided(path)?;
            let mut block = ShaderMaterial::new(Default::default(), layout);
            for param in &layout.params {
                if let Some(words) = given.get(&param.name) {
                    block.write(param, words);
                }
            }
            for name in layout.textures.iter().flatten() {
                if let Some(reference) = id_of(name, file.texture_in(name, index))? {
                    references.push(reference);
                }
            }

            body.extend_from_slice(&fingerprint(layout));
            for vector in &block.values {
                for word in vector.to_array() {
                    body.extend_from_slice(&word.to_le_bytes());
                }
            }
            values = layout.params.clone();
            1u32
        }
    };

    let mut names = Vec::new();
    let mut name = |text: &str| {
        let at = names.len() as u32;
        names.extend_from_slice(text.as_bytes());
        (at, text.len() as u32)
    };

    let mut file_bytes = Vec::with_capacity(
        HEADER + body.len() + references.len() * REFERENCE + values.len() * VALUE,
    );
    file_bytes.extend_from_slice(&MAGIC);
    for number in [VERSION, kind, references.len() as u32, values.len() as u32] {
        file_bytes.extend_from_slice(&number.to_le_bytes());
    }
    let names_length_at = file_bytes.len();
    file_bytes.extend_from_slice(&[0; 4]);
    file_bytes.extend_from_slice(&(alpha as u32 | (u32::from(double_sided) << 8)).to_le_bytes());
    file_bytes.extend_from_slice(&body);

    for (slot, id) in &references {
        let (at, len) = name(slot);
        file_bytes.extend_from_slice(&at.to_le_bytes());
        file_bytes.extend_from_slice(&len.to_le_bytes());
        file_bytes.extend_from_slice(&id.0);
        file_bytes.extend_from_slice(&[0; 8]);
    }
    for param in &values {
        let (at, len) = name(&param.name);
        for number in [at, len, param.offset, param.kind as u32, param.count] {
            file_bytes.extend_from_slice(&number.to_le_bytes());
        }
    }

    let length = names.len() as u32;
    file_bytes[names_length_at..names_length_at + 4].copy_from_slice(&length.to_le_bytes());
    file_bytes.extend_from_slice(&names);
    Ok(file_bytes)
}

/// A packed material, from its bytes.
///
/// # Errors
///
/// [`AbyssError::InvalidMaterial`] for bytes that are not an `.abymat` this build writes, of
/// another layout, of a kind it does not name, or shorter than they say.
pub fn read(bytes: &[u8]) -> AbyssResult<PackedMaterial> {
    let broken = |why: &str| AbyssError::InvalidMaterial(format!("a broken .abymat: {why}"));
    if bytes.len() < HEADER || bytes[..8] != MAGIC {
        return Err(AbyssError::InvalidMaterial("not an .abymat".into()));
    }
    let version = u32_at(bytes, 8);
    if version != VERSION {
        return Err(AbyssError::InvalidMaterial(format!(
            "an .abymat of layout {version}, which this build does not read: it reads {VERSION}"
        )));
    }

    let kind = u32_at(bytes, 12);
    let reference_count = u32_at(bytes, 16) as usize;
    let value_count = u32_at(bytes, 20) as usize;
    let names_length = u32_at(bytes, 24) as usize;
    let body = match kind {
        0 => STANDARD_BODY,
        1 => SHADER_BODY,
        other => return Err(broken(&format!("of kind {other}, which this build does not name"))),
    };

    let references_at = HEADER + body;
    let values_at = references_at + reference_count * REFERENCE;
    let names_at = values_at + value_count * VALUE;
    if bytes.len() != names_at + names_length {
        return Err(broken("not as long as its counts say"));
    }
    let names = &bytes[names_at..];
    let text = |at: usize| -> AbyssResult<String> {
        let (start, len) = (u32_at(bytes, at) as usize, u32_at(bytes, at + 4) as usize);
        names
            .get(start..start.saturating_add(len))
            .and_then(|found| std::str::from_utf8(found).ok())
            .map(str::to_owned)
            .ok_or_else(|| broken("a name outside its names"))
    };

    let mut references = Vec::with_capacity(reference_count);
    for at in (0..reference_count).map(|index| references_at + index * REFERENCE) {
        let mut id = [0u8; 16];
        id.copy_from_slice(&bytes[at + 8..at + 24]);
        references.push((text(at)?, FileId(id)));
    }

    if kind == 0 {
        let numbers: Vec<u32> =
            (0..STANDARD_NUMBERS).map(|lane| u32_at(bytes, HEADER + lane * 4)).collect();
        let mut textures = [None; 5];
        let mut labels: [Option<String>; 5] = Default::default();
        for (slot, id) in references {
            let (named, label) = match slot.split_once('#') {
                Some((named, label)) => (named, Some(label.to_owned())),
                None => (slot.as_str(), None),
            };
            let at = STANDARD_TEXTURES.iter().position(|name| *name == named).ok_or_else(|| {
                broken(&format!("a slot `{named}` Bevy's own surface does not have"))
            })?;
            textures[at] = Some(id);
            labels[at] = label;
        }
        return Ok(PackedMaterial::Standard {
            spec: spec_of(&numbers),
            textures,
            labels: Box::new(labels),
        });
    }

    let mut fingerprint = [0u8; 16];
    fingerprint.copy_from_slice(&bytes[HEADER..HEADER + 16]);
    let block = (0..WORDS).map(|word| u32_at(bytes, HEADER + 16 + word * 4)).collect();

    let mut params = Vec::with_capacity(value_count);
    for at in (0..value_count).map(|index| values_at + index * VALUE) {
        let kind = FieldKind::from_u32(u32_at(bytes, at + 12))
            .filter(|kind| *kind != FieldKind::Entity)
            .ok_or_else(|| broken("a value of a kind this build does not name"))?;
        params.push(ShaderParam {
            name: text(at)?,
            offset: u32_at(bytes, at + 8),
            kind,
            count: u32_at(bytes, at + 16),
            color: false,
            hdr: false,
            range: None,
            start: Vec::new(),
        });
    }

    let mut shader = None;
    let mut textures = Vec::new();
    for (slot, id) in references {
        if slot == SHADER_ID {
            shader = Some(id);
        } else {
            textures.push((slot, id));
        }
    }
    let shader = shader.ok_or_else(|| broken("a game's shader's material that names no shader"))?;
    let drawn = u32_at(bytes, 28);
    let alpha = AlphaKind::from_u32(drawn & 0xFF)
        .map_err(|_| broken("an alpha mode this build does not name"))?;
    if drawn >> 9 != 0 {
        return Err(broken("a way of drawing this build does not name"));
    }
    let double_sided = drawn & 0x100 != 0;
    Ok(PackedMaterial::Shaded { shader, alpha, double_sided, fingerprint, block, params, textures })
}

impl PackedMaterial {
    /// A game's shader's material as `now` - the shader's layout as it is - lays it out: its block
    /// as it was packed when `now` is the layout it was packed with, and otherwise each value whose
    /// name, kind and size `now` still has carried into it, the rest as `now` says they start.
    /// `None` for Bevy's own surface.
    pub fn values_for(&self, now: &ShaderLayout) -> Option<Vec<u32>> {
        let PackedMaterial::Shaded { fingerprint: packed, block, params, .. } = self else {
            return None;
        };
        if *packed == fingerprint(now) {
            return Some(block.clone());
        }

        let mut was = ShaderMaterial::new(Default::default(), &ShaderLayout::default());
        for (vector, words) in was.values.iter_mut().zip(block.chunks(4)) {
            *vector = bevy_math::UVec4::new(words[0], words[1], words[2], words[3]);
        }
        let then = ShaderLayout { params: params.clone(), ..ShaderLayout::default() };
        let carried = was.carried(&then, now);
        Some(carried.values.iter().flat_map(|vector| vector.to_array()).collect())
    }
}

/// A spec's numbers, as the file keeps them: its colors and floats as their bits, its switches as
/// 0 or 1, its transparency rule and UV1 textures as they are.
fn spec_numbers(spec: &MaterialSpec) -> [u32; STANDARD_NUMBERS] {
    let f = f32::to_bits;
    [
        f(spec.base_color[0]),
        f(spec.base_color[1]),
        f(spec.base_color[2]),
        f(spec.base_color[3]),
        f(spec.emissive[0]),
        f(spec.emissive[1]),
        f(spec.emissive[2]),
        f(spec.emissive[3]),
        f(spec.metallic),
        f(spec.perceptual_roughness),
        f(spec.reflectance),
        f(spec.alpha_cutoff),
        f(spec.tiling[0]),
        f(spec.tiling[1]),
        f(spec.offset[0]),
        f(spec.offset[1]),
        u32::from(spec.unlit),
        u32::from(spec.double_sided),
        u32::from(spec.flip_normal_map_y),
        spec.alpha_mode,
        spec.uv1_textures,
        u32::from(spec.vertex_colors),
    ]
}

fn spec_of(numbers: &[u32]) -> MaterialSpec {
    let f = |at: usize| f32::from_bits(numbers[at]);
    MaterialSpec {
        base_color: [f(0), f(1), f(2), f(3)],
        emissive: [f(4), f(5), f(6), f(7)],
        metallic: f(8),
        perceptual_roughness: f(9),
        reflectance: f(10),
        alpha_cutoff: f(11),
        tiling: [f(12), f(13)],
        offset: [f(14), f(15)],
        unlit: numbers[16] != 0,
        double_sided: numbers[17] != 0,
        flip_normal_map_y: numbers[18] != 0,
        alpha_mode: numbers[19],
        uv1_textures: numbers[20],
        vertex_colors: numbers[21] != 0,
        ..MaterialSpec::default()
    }
}

fn u32_at(bytes: &[u8], at: usize) -> u32 {
    u32::from_le_bytes(bytes[at..at + 4].try_into().unwrap())
}
