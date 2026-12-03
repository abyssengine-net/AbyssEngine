//! What a shader's values are called, where each sits and what it holds, read from its WGSL.
//!
//! # The shader says what it takes
//!
//! A material running a shader is a block of numbers and four textures, and only the shader knows
//! which number is which. So the engine reads the shader: the struct its binding 0 is declared as
//! (`@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;`) and the
//! texture each odd binding from 1 to 7 is. A script then sets a value by the name the shader
//! gives it, and an editor shows a shader's values, without either being told.
//!
//! # naga lays the struct out, from the struct alone
//!
//! WGSL's layout rules (a `vec3` takes sixteen bytes, a `vec4` starts on sixteen) belong to the
//! compiler, so the offsets come from its parser rather than from rules restated here: naga,
//! which wgpu compiles every shader with. Only the struct is parsed, as a module of its own: the
//! whole file has `import` lines and `constants::MATERIAL_BIND_GROUP`, which Bevy's preprocessor
//! resolves and naga alone does not know.
//!
//! # What a value can be
//!
//! A 32-bit float, signed or unsigned integer, a vector of two, three or four of them, or a 4x4
//! matrix of floats: what a material value is in every shading language. Anything else is refused
//! with its name, as is a struct larger than [`PARAMS_BYTES`].
//!
//! A value starts as a comment after it says (`roughness: f32, // = 0.5`), and otherwise at zero,
//! except a color, which starts white: a vector of three or four floats whose name contains
//! `color` is a color, which is also how an editor knows to show a swatch.
//!
//! # What a shader draws
//!
//! A mesh's surface, taking Bevy's `VertexOutput`; a UI element, taking the `UiVertexOutput` Bevy
//! gives a UI material (bevy_ui_render 0.20.1, `src/ui_vertex_output.wesl:1-13`); or a sprite,
//! taking the `VertexOutput` of Bevy's 2D meshes, which a sprite is (bevy_sprite_render 0.20.1,
//! `src/mesh2d/vertex_output.wesl`). Each is a different pipeline, and a shader of one fails in
//! another's when the pipeline is created. A shader is a UI element's or a sprite's where it
//! imports what Bevy gives one ([`ShaderKind::of`]).
//!
//! # Where a sprite's values are
//!
//! A sprite's own material holds its bindings 0 to 2 (bevy_sprite_render 0.20.1,
//! `src/sprite_mesh/bindings.wesl`), in the group a sprite shader's material shares with it, so a
//! sprite shader's values and textures start at [`SPRITE_BINDINGS`]: its values at 20, its
//! textures at 21, 23, 25 and 27 ([`ShaderKind::first_binding`]).

use naga::{ScalarKind, TypeInner, VectorSize};

use crate::error::{AbyssError, AbyssResult};
use crate::layout::FieldKind;

/// The most bytes a shader's values may take: sixteen four-float vectors.
///
/// A fixed block, because a Bevy material type has one bind group layout for every material of it
/// (`AsBindGroup::bind_group_layout_entries` takes no material), and one type runs every shader.
/// Sixteen vectors is a color, a dozen scalars and a matrix with room to spare.
pub const PARAMS_BYTES: u32 = 256;

/// How many textures a shader may take, at bindings 1, 3, 5 and 7, each with its sampler after it.
pub const TEXTURES: usize = 4;

/// What a shader draws: a mesh's surface, a UI element or a sprite.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
pub enum ShaderKind {
    /// A mesh's surface: what it takes is Bevy's `VertexOutput`.
    #[default]
    Mesh,
    /// A UI element: what it takes is Bevy's `UiVertexOutput`.
    Ui,
    /// A sprite: what it takes is the `VertexOutput` of Bevy's 2D meshes.
    Sprite,
}

/// What a UI element's shader imports, and a mesh's does not: where its input is declared.
pub const UI_INPUT: &str = "bevy_ui_render::ui_vertex_output";

/// What a sprite's shader imports, and a mesh's does not: where its input is declared, among the
/// 2D meshes' modules, which a sprite's functions are beside (`bevy_sprite_render::sprite_mesh`).
pub const SPRITE_INPUT: &str = "bevy_sprite_render::mesh2d::vertex_output";

/// The binding a sprite shader's values are at, its textures after it; see the module docs.
pub const SPRITE_BINDINGS: u32 = 20;

/// What Bevy defines while it draws a prepass, which a shader that draws one asks for.
pub const PREPASS_SWITCH: &str = "PREPASS_PIPELINE";

/// What a shader with a vertex stage of its own says before its entry point.
pub const VERTEX_STAGE: &str = "@vertex";

impl ShaderKind {
    /// The kind a shader's text says it is: a UI element's where it imports [`UI_INPUT`] outside a
    /// comment, a sprite's where it imports [`SPRITE_INPUT`], and a mesh's otherwise.
    pub fn of(source: &str) -> Self {
        let bare = without_comments(source);
        if bare.contains(UI_INPUT) {
            Self::Ui
        } else if bare.contains(SPRITE_INPUT) {
            Self::Sprite
        } else {
            Self::Mesh
        }
    }

    /// What the C# side and a pack call it: `mesh`, `ui` or `sprite`.
    pub fn name(self) -> &'static str {
        match self {
            Self::Mesh => "mesh",
            Self::Ui => "ui",
            Self::Sprite => "sprite",
        }
    }

    /// The kind [`name`](Self::name) gives, or none for another word.
    pub fn named(name: &str) -> Option<Self> {
        match name {
            "mesh" => Some(Self::Mesh),
            "ui" => Some(Self::Ui),
            "sprite" => Some(Self::Sprite),
            _ => None,
        }
    }

    /// The binding its values are at, its textures at the odd ones after it: 0 for a mesh's and a
    /// UI element's, and [`SPRITE_BINDINGS`] for a sprite's; see the module docs.
    pub fn first_binding(self) -> u32 {
        match self {
            Self::Mesh | Self::Ui => 0,
            Self::Sprite => SPRITE_BINDINGS,
        }
    }
}

/// One value a shader takes.
#[derive(Debug, Clone, PartialEq)]
pub struct ShaderParam {
    /// What the shader calls it, and what a script sets it by.
    pub name: String,
    /// Bytes from the start of the block.
    pub offset: u32,
    /// What each of its numbers is.
    pub kind: FieldKind,
    /// How many numbers: one for a scalar, up to four for a vector, sixteen for a matrix.
    pub count: u32,
    /// Whether it is a color; see the module docs.
    pub color: bool,
    /// What it starts as, a 32-bit word for each of its numbers.
    pub start: Vec<u32>,
}

/// What a shader takes: its values, and the names of its textures.
#[derive(Debug, Clone, PartialEq, Default)]
pub struct ShaderLayout {
    /// Its values, in the order the struct declares them.
    pub params: Vec<ShaderParam>,
    /// The name of the texture at each of bindings 1, 3, 5 and 7, or `None` where it has none: 21,
    /// 23, 25 and 27 in a sprite's shader.
    pub textures: [Option<String>; TEXTURES],
    /// How many bytes the struct takes.
    pub size: u32,
    /// What it draws.
    pub kind: ShaderKind,
    /// Whether it draws a cut-out material's depth and shadows itself, and with a vertex stage of
    /// its own every material's: its text says [`PREPASS_SWITCH`] outside a comment, as the Lit
    /// Shader template does; see [`crate::shading`].
    pub prepass: bool,
    /// Whether it has a vertex stage of its own, which places the mesh's corners in place of
    /// Bevy's: its text says [`VERTEX_STAGE`] outside a comment; see [`crate::shading`].
    pub vertex: bool,
}

impl ShaderLayout {
    /// The value called `name`, if the shader has one.
    pub fn param(&self, name: &str) -> Option<&ShaderParam> {
        self.params.iter().find(|param| param.name == name)
    }

    /// Which texture slot is called `name`, if the shader has one.
    pub fn texture(&self, name: &str) -> Option<usize> {
        self.textures.iter().position(|texture| texture.as_deref() == Some(name))
    }

    /// What the shader takes, as the C# side reads it: `{"size", "draws", "params": [{"name",
    /// "offset", "kind", "count", "color"}], "textures": [name or null]}`, `draws` being
    /// [`ShaderKind::name`] and a param's `kind` [`FieldKind`]'s number.
    pub fn to_json(&self) -> String {
        serde_json::json!({
            "size": self.size,
            "draws": self.kind.name(),
            "params": self.params.iter().map(|param| serde_json::json!({
                "name": param.name,
                "offset": param.offset,
                "kind": param.kind as u32,
                "count": param.count,
                "color": param.color,
            })).collect::<Vec<_>>(),
            "textures": self.textures,
        })
        .to_string()
    }
}

/// Reads what a shader takes out of its WGSL.
///
/// A shader with no values - no binding 0, or 20 for a sprite's - takes none, which is not a
/// mistake. A sprite's shader is read from [`SPRITE_BINDINGS`], and what it declares below that is
/// the sprite's own, which it imports rather than declares.
///
/// # Errors
///
/// [`AbyssError::InvalidShader`] for a binding 0 (20) that is not a uniform struct the file
/// declares, a struct naga cannot read, a value that is not a number, a vector or a 4x4 matrix, or
/// a struct larger than [`PARAMS_BYTES`].
pub fn read(source: &str) -> AbyssResult<ShaderLayout> {
    let bare = without_comments(source);
    let declarations = declarations(&bare);

    let mut layout = ShaderLayout {
        kind: ShaderKind::of(source),
        prepass: bare.contains(PREPASS_SWITCH),
        vertex: bare.contains(VERTEX_STAGE),
        ..ShaderLayout::default()
    };
    let first = layout.kind.first_binding();

    for declaration in &declarations {
        if !declaration.material {
            continue;
        }
        let Some(binding) = declaration.binding.checked_sub(first) else {
            continue;
        };

        match binding {
            0 => {
                if declaration.space != "uniform" {
                    return Err(invalid(format!(
                        "binding {first} is `{}`, and a shader's values are a `var<uniform>` struct",
                        declaration.name
                    )));
                }

                (layout.params, layout.size) = params(source, &bare, &declaration.ty, first)?;
            }
            binding
                if binding % 2 == 1
                    && binding < 2 * TEXTURES as u32
                    && declaration.ty.starts_with("texture_2d") =>
            {
                layout.textures[(binding as usize - 1) / 2] = Some(declaration.name.clone());
            }
            _ => {}
        }
    }

    Ok(layout)
}

fn invalid(why: String) -> AbyssError {
    AbyssError::InvalidShader(why)
}

/// A `var` the file declares, with the attributes before it.
#[derive(Debug)]
struct Declaration {
    /// Whether its group is the material's.
    material: bool,
    binding: u32,
    /// What is between `var<` and `>`, empty for a texture or a sampler.
    space: String,
    name: String,
    ty: String,
}

/// Every `@group(..) @binding(..) var` in the file, comments already gone.
///
/// Read by hand rather than by naga, because the file is not WGSL until Bevy's preprocessor has
/// been over it: `constants::MATERIAL_BIND_GROUP` is not a number naga can read. A declaration ends
/// at a semicolon, and what a group is is read from the text between its parentheses - the
/// material's is `constants::MATERIAL_BIND_GROUP`, or the number it stands for.
fn declarations(bare: &str) -> Vec<Declaration> {
    let mut found = Vec::new();

    for statement in bare.split(';') {
        let Some(start) = statement.rfind("@group") else {
            continue;
        };
        let statement = &statement[start..];

        let (Some(group), Some(binding)) =
            (attribute(statement, "@group"), attribute(statement, "@binding"))
        else {
            continue;
        };
        let Ok(binding) = binding.trim().parse::<u32>() else {
            continue;
        };
        let Some(var) = statement.find("var") else {
            continue;
        };

        let rest = statement[var + 3..].trim_start();
        let (space, rest) = match rest.strip_prefix('<') {
            Some(after) => match after.find('>') {
                Some(end) => (after[..end].trim().to_owned(), &after[end + 1..]),
                None => continue,
            },
            None => (String::new(), rest),
        };

        let Some((name, ty)) = rest.split_once(':') else {
            continue;
        };

        let group = group.trim();
        found.push(Declaration {
            material: group == "constants::MATERIAL_BIND_GROUP"
                || group.parse::<u32>().is_ok_and(|group| group == MATERIAL_GROUP),
            binding,
            space,
            name: name.trim().to_owned(),
            ty: ty.split_whitespace().collect(),
        });
    }

    found
}

/// The material's bind group, which `constants::MATERIAL_BIND_GROUP` stands for (bevy_pbr 0.20.1,
/// `src/material.rs:75`).
const MATERIAL_GROUP: u32 = bevy_pbr::MATERIAL_BIND_GROUP_INDEX as u32;

/// What is between the parentheses after `name`.
fn attribute<'a>(statement: &'a str, name: &str) -> Option<&'a str> {
    let after = &statement[statement.find(name)? + name.len()..];
    let open = after.find('(')?;
    let close = after.find(')')?;
    (open < close).then(|| &after[open + 1..close])
}

/// The struct `ty` names, declared at binding `binding`, laid out by naga, with what each value
/// starts as.
fn params(
    source: &str,
    bare: &str,
    ty: &str,
    binding: u32,
) -> AbyssResult<(Vec<ShaderParam>, u32)> {
    let body = struct_body(bare, ty).ok_or_else(|| {
        invalid(format!(
            "binding {binding} is a `{ty}`, and the file declares no struct of that name"
        ))
    })?;
    let starts = struct_body(source, ty).map(starts).unwrap_or_default();

    let alone =
        format!("struct {ty} {{{body}}}\n@group(0) @binding(0) var<uniform> abyss_params: {ty};\n");
    let module = naga::front::wgsl::parse_str(&alone).map_err(|error| {
        invalid(format!("the struct `{ty}` cannot be read: {}", error.message()))
    })?;

    let (members, span) = module
        .types
        .iter()
        .find_map(|(_, found)| match &found.inner {
            TypeInner::Struct { members, span } if found.name.as_deref() == Some(ty) => {
                Some((members.clone(), *span))
            }
            _ => None,
        })
        .ok_or_else(|| invalid(format!("the struct `{ty}` cannot be read")))?;

    if span > PARAMS_BYTES {
        return Err(invalid(format!(
            "the struct `{ty}` takes {span} bytes, and a shader's values may take {PARAMS_BYTES}"
        )));
    }

    let mut params = Vec::with_capacity(members.len());

    for member in members {
        let name = member.name.unwrap_or_default();
        let (kind, count, floats) = match &module.types[member.ty].inner {
            TypeInner::Scalar(scalar) => {
                (kind_of(scalar.kind, scalar.width), 1, scalar.kind == ScalarKind::Float)
            }
            TypeInner::Vector { size, scalar } => {
                (kind_of(scalar.kind, scalar.width), lanes(*size), scalar.kind == ScalarKind::Float)
            }
            TypeInner::Matrix { columns: VectorSize::Quad, rows: VectorSize::Quad, scalar } => {
                (kind_of(scalar.kind, scalar.width), 16, true)
            }
            _ => (None, 0, false),
        };

        let Some(kind) = kind else {
            return Err(invalid(format!(
                "`{name}` is not a value a shader takes: those are 32-bit numbers, vectors of two \
                 to four of them, and 4x4 matrices of floats"
            )));
        };

        let lower = name.to_ascii_lowercase();
        let color = floats && (count == 3 || count == 4) && lower.contains("color");

        let start = match starts.iter().find(|(said, _)| *said == name) {
            Some((_, numbers)) => words(kind, count, numbers),
            None if color => vec![1.0f32.to_bits(); count as usize],
            None => vec![0; count as usize],
        };

        params.push(ShaderParam { name, offset: member.offset, kind, count, color, start });
    }

    Ok((params, span))
}

fn kind_of(kind: ScalarKind, width: u8) -> Option<FieldKind> {
    match (kind, width) {
        (ScalarKind::Float, 4) => Some(FieldKind::F32),
        (ScalarKind::Sint, 4) => Some(FieldKind::I32),
        (ScalarKind::Uint, 4) => Some(FieldKind::U32),
        _ => None,
    }
}

fn lanes(size: VectorSize) -> u32 {
    match size {
        VectorSize::Bi => 2,
        VectorSize::Tri => 3,
        VectorSize::Quad => 4,
    }
}

/// What a value said it starts as, as words of its kind: one number for every lane, the last said
/// filling any not said.
fn words(kind: FieldKind, count: u32, numbers: &[f64]) -> Vec<u32> {
    (0..count as usize)
        .map(|lane| {
            let number = numbers.get(lane).or(numbers.last()).copied().unwrap_or(0.0);
            match kind {
                FieldKind::I32 => (number as i32) as u32,
                FieldKind::U32 => number as u32,
                _ => (number as f32).to_bits(),
            }
        })
        .collect()
}

/// What is between the braces of `struct ty`.
fn struct_body<'a>(text: &'a str, ty: &str) -> Option<&'a str> {
    let mut from = 0;

    while let Some(at) = text[from..].find("struct") {
        let start = from + at;
        let after = &text[start + "struct".len()..];
        let name_end =
            after.find(|c: char| !(c.is_alphanumeric() || c == '_' || c.is_whitespace()))?;

        if after[..name_end].trim() == ty && after[name_end..].starts_with('{') {
            let body = &after[name_end + 1..];
            return Some(&body[..body.find('}')?]);
        }

        from = start + "struct".len();
    }

    None
}

/// What each member of a struct body says it starts as: `name: type, // = 1, 0.5`.
fn starts(body: &str) -> Vec<(String, Vec<f64>)> {
    body.lines()
        .filter_map(|line| {
            let (code, comment) = line.split_once("//")?;
            let said = comment.trim().strip_prefix('=')?;
            let name = code.split(':').next()?.trim();
            let numbers = said
                .split(',')
                .filter_map(|number| number.trim().parse().ok())
                .collect::<Vec<f64>>();
            (!name.is_empty() && !numbers.is_empty()).then(|| (name.to_owned(), numbers))
        })
        .collect()
}

/// The file with its comments taken out, line breaks kept.
pub(crate) fn without_comments(source: &str) -> String {
    let mut out = String::with_capacity(source.len());
    let mut chars = source.chars().peekable();
    let mut depth = 0u32;

    while let Some(c) = chars.next() {
        match (c, chars.peek()) {
            ('/', Some('*')) => {
                chars.next();
                depth += 1;
            }
            ('*', Some('/')) if depth > 0 => {
                chars.next();
                depth -= 1;
            }
            ('/', Some('/')) if depth == 0 => {
                for skipped in chars.by_ref() {
                    if skipped == '\n' {
                        out.push('\n');
                        break;
                    }
                }
            }
            ('\n', _) => out.push('\n'),
            (_, _) if depth > 0 => {}
            (c, _) => out.push(c),
        }
    }

    out
}
