//! A material as a file of its own: a `.mat` in a game's assets, naming the shader the material
//! runs and its values.
//!
//! # What the file says
//!
//! ```json
//! {
//!   "abyssMaterial": 1,
//!   "ids": {
//!     "base_color": "6d33cf113bfc4cd183855291b38be3c0"
//!   },
//!   "shader": "standard",
//!   "textures": {
//!     "base_color": "textures/wall.png"
//!   },
//!   "values": {
//!     "base_color": [0.58, 0.04, 0.03, 1],
//!     "perceptual_roughness": 0.5
//!   }
//! }
//! ```
//!
//! `shader` is `standard` (Bevy's standard material, described by a [`MaterialSpec`]) or a file in
//! the game's `shaders` folder, `shaders/glow.wgsl`. `values` are by the names the shader gives
//! them, which for `standard` are a spec's field names, and `textures` are images by their paths
//! under the asset root. What the file does not give starts as the shader's default. A standard
//! material's `uv1_textures` lists the slots laid by a mesh's second UV set, `["occlusion"]`.
//!
//! A file named by path is also named by id, under `ids`: each texture slot's image by the slot's
//! name, and the shader under `shader`. On reading, an id the engine's [`AssetIndex`] knows wins
//! over the path beside it, so a moved or renamed image or shader is still found; the path is for
//! people to read, and is used where the id is not known. A file without `ids` names everything by
//! path.
//!
//! Values the file gives that its shader does not take are kept and written back unchanged: a
//! material switched from one shader to another and back keeps the first one's values, as a
//! script's fields survive a build that renames them. Only a value the shader takes and the file
//! gives in the wrong shape is refused.

use bevy_platform::collections::HashMap;
use serde_json::{Map, Number, Value};

use super::index::{AssetIndex, FileId};
use super::{AlphaKind, MaterialSpec};
use crate::error::{AbyssError, AbyssResult};
use crate::layout::FieldKind;
use crate::shading::ShaderParam;

/// The extension a material file has.
pub const EXTENSION: &str = "mat";

/// What `"shader"` says for Bevy's own surface.
pub const STANDARD: &str = "standard";

/// The version of the file this build writes and reads; a file of any other is refused.
pub const VERSION: u64 = 1;

/// The key under `ids` the shader's identity is kept by.
pub const SHADER_ID: &str = "shader";

/// The key that says a file is a material file, and which version.
const MARKER: &str = "abyssMaterial";

/// The names of a standard material's texture slots, in [`MaterialSpec`]'s order.
pub const STANDARD_TEXTURES: [&str; 5] =
    ["base_color", "emissive", "metallic_roughness", "normal_map", "occlusion"];

/// Whether a path names a material file, by its extension.
pub fn is_material_file(path: &str) -> bool {
    std::path::Path::new(path)
        .extension()
        .and_then(|extension| extension.to_str())
        .is_some_and(|extension| extension.eq_ignore_ascii_case(EXTENSION))
}

/// A material file, as it was read or as it will be written.
///
/// The whole document is kept, so what this build does not read is written back as it was.
#[derive(Debug, Clone, PartialEq)]
pub struct MaterialFile {
    doc: Map<String, Value>,
}

impl Default for MaterialFile {
    fn default() -> Self {
        Self::new()
    }
}

impl MaterialFile {
    /// A file saying nothing but that it is one: Bevy's own surface, as it starts.
    pub fn new() -> Self {
        let mut doc = Map::new();
        doc.insert(MARKER.to_owned(), Value::from(VERSION));
        doc.insert("shader".to_owned(), Value::from(STANDARD));
        Self { doc }
    }

    /// Reads a material file's text.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMaterial`], naming `path`, for text that is not JSON, not a material
    /// file, of a version this build does not read, or whose shader, values or textures are not
    /// the shapes they are written in.
    pub fn parse(path: &str, text: &str) -> AbyssResult<Self> {
        let refused = |why: String| AbyssError::InvalidMaterial(format!("`{path}` {why}"));

        let doc = match serde_json::from_str::<Value>(text) {
            Ok(Value::Object(doc)) => doc,
            Ok(_) => return Err(refused("is not a material file: it is not a JSON object".into())),
            Err(error) => return Err(refused(format!("is not JSON: {error}"))),
        };

        match doc.get(MARKER).and_then(Value::as_u64) {
            Some(VERSION) => {}
            Some(other) => {
                return Err(refused(format!(
                    "is a material file of version {other}, and this build reads version {VERSION} alone"
                )));
            }
            None => {
                return Err(refused(format!(
                    "is not a material file: it does not say `\"{MARKER}\": {VERSION}`"
                )));
            }
        }

        let file = Self { doc };

        match file.doc.get("shader") {
            None => {}
            Some(Value::String(shader))
                if shader == STANDARD || crate::packages::shader_in(shader).is_some() => {}
            Some(other) => {
                return Err(refused(format!(
                    "names the shader {other}, which is neither `{STANDARD}` nor a file of a `shaders` folder"
                )));
            }
        }

        for key in ["values", "textures", "ids"] {
            if let Some(found) = file.doc.get(key)
                && !found.is_object()
            {
                return Err(refused(format!("has `{key}` that is not an object")));
            }
        }

        for (name, texture) in file.section("textures") {
            if !texture.is_string() {
                return Err(refused(format!(
                    "names the texture `{name}` as {texture}, not a path"
                )));
            }
        }

        for (name, id) in file.section("ids") {
            if id.as_str().and_then(FileId::parse).is_none() {
                return Err(refused(format!(
                    "gives `{name}` the identity {id}, which is not thirty-two hexadecimal digits"
                )));
            }
        }

        Ok(file)
    }

    /// The identity the file gives a texture slot's image, or the shader under [`SHADER_ID`].
    pub fn id(&self, name: &str) -> Option<FileId> {
        self.doc
            .get("ids")
            .and_then(Value::as_object)
            .and_then(|ids| ids.get(name))
            .and_then(Value::as_str)
            .and_then(FileId::parse)
    }

    /// The shader the material runs, as a path in the `shaders` folder: where `index` says the
    /// file's identity for it is, or the path the file writes where the index does not know it.
    /// `None` for Bevy's own surface.
    pub fn shader_in(&self, index: &AssetIndex) -> Option<String> {
        let written = self.shader()?;
        Some(
            self.id(SHADER_ID)
                .and_then(|id| index.path_of(id))
                .and_then(crate::packages::shader_in)
                .unwrap_or(written),
        )
    }

    /// The image a texture slot is given, by its path under the asset root: where `index` says the
    /// file's identity for it is, or the path the file writes where the index does not know it.
    pub fn texture_in(&self, name: &str, index: &AssetIndex) -> Option<String> {
        let written = self.texture(name)?;
        Some(index.placed(self.id(name), written))
    }

    /// Names every file the file names by its identity as well, where `index` knows one, and
    /// forgets the identity of a slot that names nothing now; what the index does not know keeps
    /// the identity it had, so a file read where its images are not all known loses none. The
    /// file is this build's version from then on.
    pub fn name_by_id(&mut self, index: &AssetIndex) {
        self.doc.insert(MARKER.to_owned(), Value::from(VERSION));
        let mut named: Vec<(String, Option<FileId>)> = self
            .section("textures")
            .map(|(name, path)| (name.clone(), path.as_str().and_then(|path| index.id_of(path))))
            .collect();
        if let Some(shader) = self.shader() {
            named
                .push((SHADER_ID.to_owned(), index.id_of(&crate::packages::shader_named(&shader))));
        }

        let kept: Vec<String> = named.iter().map(|(name, _)| name.clone()).collect();
        let ids = self.object("ids");
        ids.retain(|name, _| kept.contains(name));
        for (name, id) in named {
            if let Some(id) = id {
                ids.insert(name, Value::from(id.text()));
            }
        }
        if ids.is_empty() {
            self.doc.remove("ids");
        }
    }

    /// The shader the file says the material runs, as a path in the `shaders` folder, or `None`
    /// for Bevy's own surface.
    pub fn shader(&self) -> Option<String> {
        self.doc.get("shader").and_then(Value::as_str).and_then(crate::packages::shader_in)
    }

    /// Says the material runs `shader`, a path in the `shaders` folder, or Bevy's own surface.
    pub fn set_shader(&mut self, shader: Option<&str>) {
        let said = shader.map_or_else(|| STANDARD.to_owned(), crate::packages::shader_named);
        self.doc.insert("shader".to_owned(), Value::from(said));
    }

    /// What the file says a value is, by name.
    pub fn value(&self, name: &str) -> Option<&Value> {
        self.doc.get("values").and_then(Value::as_object).and_then(|values| values.get(name))
    }

    /// The image a texture slot is given, by its path under the asset root.
    pub fn texture(&self, name: &str) -> Option<&str> {
        self.doc
            .get("textures")
            .and_then(Value::as_object)
            .and_then(|textures| textures.get(name))
            .and_then(Value::as_str)
    }

    /// Says a value is `value`.
    pub fn set_value(&mut self, name: &str, value: Value) {
        self.object("values").insert(name.to_owned(), value);
    }

    /// Gives a texture slot the image at `path`, or takes the one it has away.
    pub fn set_texture(&mut self, name: &str, path: Option<&str>) {
        match path {
            Some(path) => {
                self.object("textures").insert(name.to_owned(), Value::from(path));
            }
            None => {
                if let Some(Value::Object(textures)) = self.doc.get_mut("textures") {
                    textures.remove(name);
                }
            }
        }
    }

    /// The entries of one of the file's objects, none where it has none.
    fn section(&self, key: &str) -> impl Iterator<Item = (&String, &Value)> {
        self.doc.get(key).and_then(Value::as_object).into_iter().flatten()
    }

    /// One of the file's objects, made if it has none.
    fn object(&mut self, key: &str) -> &mut Map<String, Value> {
        let slot = self.doc.entry(key.to_owned()).or_insert_with(|| Value::Object(Map::new()));
        if !slot.is_object() {
            *slot = Value::Object(Map::new());
        }

        match slot {
            Value::Object(map) => map,
            _ => unreachable!("made an object just above"),
        }
    }

    /// The file's text: two spaces a level, a key a line, and a value's numbers on one line, so
    /// a color reads as one and a change to it is one line of a diff.
    ///
    /// Written as this build's version, whatever version it was read as.
    pub fn to_text(&self) -> String {
        let mut doc = self.doc.clone();
        doc.insert(MARKER.to_owned(), Value::from(VERSION));
        let mut text = String::new();
        write(&mut text, &Value::Object(doc), 0);
        text.push('\n');
        text
    }

    /// Bevy's own surface as the file describes it, and the paths of the images its five texture
    /// slots name, in [`STANDARD_TEXTURES`]' order: where `index` finds each by its identity, or as
    /// the file writes it.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMaterial`], naming `path`, for a value a spec has given in the wrong
    /// shape, or a transparency rule this build does not name.
    pub fn standard(
        &self,
        path: &str,
        index: &AssetIndex,
    ) -> AbyssResult<(MaterialSpec, [Option<String>; 5])> {
        let mut spec = MaterialSpec::default();
        let refused = |name: &str, why: &str| {
            AbyssError::InvalidMaterial(format!("`{path}` gives `{name}` {why}"))
        };

        let floats = |name: &str, into: &mut [f32]| -> AbyssResult<()> {
            match self.value(name) {
                None => Ok(()),
                Some(value) => {
                    let numbers = numbers(value, into.len())
                        .ok_or_else(|| refused(name, &shape(into.len())))?;
                    for (slot, number) in into.iter_mut().zip(numbers) {
                        *slot = number as f32;
                    }
                    Ok(())
                }
            }
        };

        floats("base_color", &mut spec.base_color)?;
        floats("emissive", &mut spec.emissive)?;
        floats("metallic", std::slice::from_mut(&mut spec.metallic))?;
        floats("perceptual_roughness", std::slice::from_mut(&mut spec.perceptual_roughness))?;
        floats("reflectance", std::slice::from_mut(&mut spec.reflectance))?;
        floats("alpha_cutoff", std::slice::from_mut(&mut spec.alpha_cutoff))?;
        floats("tiling", &mut spec.tiling)?;
        floats("offset", &mut spec.offset)?;

        for (name, slot) in [
            ("unlit", &mut spec.unlit),
            ("double_sided", &mut spec.double_sided),
            ("flip_normal_map_y", &mut spec.flip_normal_map_y),
            ("vertex_colors", &mut spec.vertex_colors),
        ] {
            match self.value(name) {
                None => {}
                Some(Value::Bool(on)) => *slot = u32::from(*on),
                Some(_) => return Err(refused(name, "as something other than true or false")),
            }
        }

        match self.value("alpha_mode") {
            None => {}
            Some(Value::String(rule)) => {
                spec.alpha_mode = alpha_named(rule).ok_or_else(|| {
                    refused(
                        "alpha_mode",
                        &format!("as `{rule}`, which is not one of {}", listed_rules()),
                    )
                })? as u32;
            }
            Some(_) => return Err(refused("alpha_mode", "as something other than a rule's name")),
        }

        match self.value("uv1_textures") {
            None => {}
            Some(Value::Array(slots)) => {
                for slot in slots {
                    let at = slot
                        .as_str()
                        .and_then(|named| STANDARD_TEXTURES.iter().position(|name| *name == named))
                        .ok_or_else(|| {
                            refused(
                                "uv1_textures",
                                &format!(
                                    "naming {slot}, which is not one of {}",
                                    listed(&STANDARD_TEXTURES)
                                ),
                            )
                        })?;
                    spec.uv1_textures |= 1 << at;
                }
            }
            Some(_) => {
                return Err(refused("uv1_textures", "as something other than a list of slots"));
            }
        }

        let textures = STANDARD_TEXTURES.map(|name| self.texture_in(name, index));
        Ok((spec, textures))
    }

    /// Writes Bevy's own surface into the file, every value of it - its UV1 textures only where
    /// it has some - and the images its slots name by their paths; a slot with no path is left
    /// empty, since a file can name only a file.
    pub fn write_standard(&mut self, spec: &MaterialSpec, textures: [Option<String>; 5]) {
        self.set_shader(None);
        self.set_value("base_color", floats(&spec.base_color));
        self.set_value("emissive", floats(&spec.emissive));
        self.set_value("metallic", float(spec.metallic));
        self.set_value("perceptual_roughness", float(spec.perceptual_roughness));
        self.set_value("reflectance", float(spec.reflectance));
        self.set_value("alpha_cutoff", float(spec.alpha_cutoff));
        self.set_value("tiling", floats(&spec.tiling));
        self.set_value("offset", floats(&spec.offset));
        self.set_value("unlit", Value::Bool(spec.unlit != 0));
        self.set_value("double_sided", Value::Bool(spec.double_sided != 0));
        self.set_value("flip_normal_map_y", Value::Bool(spec.flip_normal_map_y != 0));
        self.set_value("vertex_colors", Value::Bool(spec.vertex_colors != 0));

        let rule = AlphaKind::from_u32(spec.alpha_mode).unwrap_or_default();
        self.set_value("alpha_mode", Value::from(rule_name(rule)));

        let uv1: Vec<Value> = STANDARD_TEXTURES
            .iter()
            .enumerate()
            .filter(|(at, _)| spec.uv1_textures & (1 << at) != 0)
            .map(|(_, name)| Value::from(*name))
            .collect();
        if uv1.is_empty() {
            if let Some(Value::Object(values)) = self.doc.get_mut("values") {
                values.remove("uv1_textures");
            }
        } else {
            self.set_value("uv1_textures", Value::Array(uv1));
        }

        for (name, path) in STANDARD_TEXTURES.into_iter().zip(textures) {
            self.set_texture(name, path.as_deref());
        }
    }

    /// How a game's shader's material is drawn over what is behind it, as `alpha_mode` says: one
    /// of the rules Bevy's own surface names, opaque where it says none; see [`crate::shading`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMaterial`], naming `path`, for a rule it does not name.
    pub fn shader_alpha(&self, path: &str) -> AbyssResult<AlphaKind> {
        match self.value("alpha_mode") {
            None => Ok(AlphaKind::Opaque),
            Some(Value::String(rule)) => alpha_named(rule).ok_or_else(|| {
                AbyssError::InvalidMaterial(format!(
                    "`{path}` gives `alpha_mode` as `{rule}`, which is not one of {}",
                    listed_rules()
                ))
            }),
            Some(other) => Err(AbyssError::InvalidMaterial(format!(
                "`{path}` gives `alpha_mode` as {other}, which is not a rule's name"
            ))),
        }
    }

    /// Whether a game's shader's material is drawn from both sides, as `double_sided` says, as
    /// Bevy's own surface's does; one side where it says nothing.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMaterial`], naming `path`, for anything but true or false.
    pub fn shader_double_sided(&self, path: &str) -> AbyssResult<bool> {
        match self.value("double_sided") {
            None => Ok(false),
            Some(Value::Bool(on)) => Ok(*on),
            Some(other) => Err(AbyssError::InvalidMaterial(format!(
                "`{path}` gives `double_sided` as {other}, which is not true or false"
            ))),
        }
    }

    /// Says whether a game's shader's material is drawn from both sides. One side, which a file
    /// that says nothing means, is written as nothing, as opaque is.
    pub fn set_shader_double_sided(&mut self, on: bool) {
        if on {
            self.set_value("double_sided", Value::Bool(true));
        } else if let Some(values) = self.doc.get_mut("values").and_then(Value::as_object_mut) {
            values.remove("double_sided");
        }
    }

    /// Says how a game's shader's material is drawn over what is behind it. Opaque, which a file
    /// that says nothing means, is written as nothing, so a material that never said keeps the
    /// text it had.
    pub fn set_shader_alpha(&mut self, alpha: AlphaKind) {
        if alpha == AlphaKind::Opaque {
            if let Some(values) = self.doc.get_mut("values").and_then(Value::as_object_mut) {
                values.remove("alpha_mode");
            }
        } else {
            self.set_value("alpha_mode", Value::from(rule_name(alpha)));
        }
    }

    /// The words each value a shader takes is given, by the value; those the file does not give
    /// are not listed, and start as the shader says.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMaterial`], naming `path`, for a value given in a shape its shader
    /// does not take.
    pub fn shader_values(
        &self,
        path: &str,
        params: &[ShaderParam],
    ) -> AbyssResult<HashMap<String, Vec<u32>>> {
        let mut given = HashMap::default();

        for param in params {
            if let Some(value) = self.value(&param.name) {
                let words = words(param, value).ok_or_else(|| {
                    AbyssError::InvalidMaterial(format!(
                        "`{path}` gives `{}` as {value}, and its shader takes {}",
                        param.name,
                        described(param)
                    ))
                })?;
                given.insert(param.name.clone(), words);
            }
        }

        Ok(given)
    }
}

/// The words a value is, for a shader value of `param`'s kind and size; `None` for a value of
/// another shape. One number is a value of one; more are an array of exactly as many.
pub fn words(param: &ShaderParam, value: &Value) -> Option<Vec<u32>> {
    let count = param.count as usize;
    let lanes: Vec<&Value> = match value {
        // A color of three may be written with its alpha, as C#'s `Color` is.
        Value::Array(lanes)
            if lanes.len() == count || (param.color && count == 3 && lanes.len() == 4) =>
        {
            lanes.iter().take(count).collect()
        }
        Value::Number(_) if count == 1 => vec![value],
        _ => return None,
    };

    lanes
        .into_iter()
        .enumerate()
        .map(|(at, lane)| match param.kind {
            FieldKind::I32 => lane
                .as_i64()
                .and_then(|number| i32::try_from(number).ok())
                .map(|number| number as u32),
            FieldKind::U32 => lane.as_u64().and_then(|number| u32::try_from(number).ok()),
            // A file says a color in sRGB, and the shader reads it linear.
            _ if param.color && at < 3 => lane
                .as_f64()
                .map(|number| crate::material_values::srgb_to_linear(number as f32).to_bits()),
            _ => lane.as_f64().map(|number| (number as f32).to_bits()),
        })
        .collect()
}

/// What a file says for a shader value holding `words`: a number, or an array of them.
pub fn value_of(param: &ShaderParam, words: &[u32]) -> Value {
    let lanes: Vec<Value> = words
        .iter()
        .enumerate()
        .map(|(at, &word)| match param.kind {
            FieldKind::I32 => Value::from(i64::from(word as i32)),
            FieldKind::U32 => Value::from(u64::from(word)),
            _ if param.color && at < 3 => {
                float(crate::material_values::linear_to_srgb(f32::from_bits(word)))
            }
            _ => float(f32::from_bits(word)),
        })
        .collect();

    match <[Value; 1]>::try_from(lanes) {
        Ok([one]) => one,
        Err(lanes) => Value::Array(lanes),
    }
}

/// A float as the file writes it: as short as says it exactly, a whole number without a point.
fn float(number: f32) -> Value {
    if !number.is_finite() {
        return Value::Null;
    }

    if number.fract() == 0.0 && number.abs() < 1e15 {
        return Value::from(number as i64);
    }

    // The shortest text that reads back as this f32, then that text as the f64 the file holds,
    // so 0.1 is written `0.1` and not the f64 nearest the f32 nearest a tenth.
    format!("{number}")
        .parse::<f64>()
        .ok()
        .and_then(Number::from_f64)
        .map_or(Value::Null, Value::Number)
}

fn floats(numbers: &[f32]) -> Value {
    Value::Array(numbers.iter().map(|&number| float(number)).collect())
}

/// `count` numbers out of a value: one number for one, an array of exactly that many for more.
fn numbers(value: &Value, count: usize) -> Option<Vec<f64>> {
    match value {
        Value::Number(number) if count == 1 => number.as_f64().map(|number| vec![number]),
        Value::Array(lanes) if lanes.len() == count => lanes.iter().map(Value::as_f64).collect(),
        _ => None,
    }
}

/// What a value of `count` numbers is written as, for a message.
fn shape(count: usize) -> String {
    match count {
        1 => "as something other than a number".to_owned(),
        count => format!("as something other than {count} numbers"),
    }
}

/// What a shader value takes, for a message.
fn described(param: &ShaderParam) -> String {
    let kind = match param.kind {
        FieldKind::I32 => "whole number",
        FieldKind::U32 => "whole number from zero",
        _ => "number",
    };

    match param.count {
        1 => format!("one {kind}"),
        count => format!("{count} of a {kind} each"),
    }
}

const RULES: [(AlphaKind, &str); 7] = [
    (AlphaKind::Opaque, "opaque"),
    (AlphaKind::Mask, "mask"),
    (AlphaKind::Blend, "blend"),
    (AlphaKind::Premultiplied, "premultiplied"),
    (AlphaKind::AlphaToCoverage, "alpha_to_coverage"),
    (AlphaKind::Add, "add"),
    (AlphaKind::Multiply, "multiply"),
];

fn rule_name(rule: AlphaKind) -> &'static str {
    RULES.iter().find(|(kind, _)| *kind == rule).map_or("opaque", |(_, name)| name)
}

fn alpha_named(name: &str) -> Option<AlphaKind> {
    RULES.iter().find(|(_, named)| *named == name).map(|(kind, _)| *kind)
}

fn listed_rules() -> String {
    RULES.iter().map(|(_, name)| format!("`{name}`")).collect::<Vec<_>>().join(", ")
}

fn listed(names: &[&str]) -> String {
    names.iter().map(|name| format!("`{name}`")).collect::<Vec<_>>().join(", ")
}

/// Writes a value at a nesting depth: an object a key a line in the order of its keys, an array
/// on one line.
fn write(text: &mut String, value: &Value, depth: usize) {
    match value {
        Value::Object(map) if map.is_empty() => text.push_str("{}"),
        Value::Object(map) => {
            let mut keys: Vec<&String> = map.keys().collect();
            keys.sort();

            text.push_str("{\n");
            for (at, key) in keys.iter().enumerate() {
                text.push_str(&"  ".repeat(depth + 1));
                text.push_str(&Value::from(key.as_str()).to_string());
                text.push_str(": ");
                write(text, &map[key.as_str()], depth + 1);
                if at + 1 < keys.len() {
                    text.push(',');
                }
                text.push('\n');
            }
            text.push_str(&"  ".repeat(depth));
            text.push('}');
        }
        Value::Array(lanes) => {
            text.push('[');
            for (at, lane) in lanes.iter().enumerate() {
                if at > 0 {
                    text.push_str(", ");
                }
                text.push_str(&lane.to_string());
            }
            text.push(']');
        }
        other => text.push_str(&other.to_string()),
    }
}
