//! A game's shaders compiled ahead of time, one variant at a time, so a built game ships no WGSL of
//! its own.
//!
//! # A variant
//!
//! Bevy does not compile a material's shader once: it composes it as each pipeline is made, from
//! the shader's text and the switches (shader defs) the mesh, camera, lights and pass request
//! (bevy_pbr 0.20.1, `src/render/mesh.rs:3390`, `MeshPipeline::specialize`), and each set of
//! switches is its own program. A [`Variant`] is one such set, as a material's main pass requests
//! it. Which sets a game will need is Bevy's decision as it draws, so every set a draw requests
//! from a game shader is recorded ([`DrawnVariants`]) as the material's pipeline is made
//! ([`ShaderVariants::pick`], from `crate::shading`'s `specialize`), for the editor to collect,
//! keep in its cache and compile.
//!
//! # Compiled as the renderer would compose them
//!
//! A [`Compiler`] is Bevy's own `ShaderCache` (bevy_shader 0.20.1, `src/shader_cache.rs:148-166`,
//! `:178-354`) given every Bevy library shader the world holds, every file in the game's `shaders`
//! folder, and the switches Bevy's renderer gives every shader it composes,
//! `AVAILABLE_STORAGE_BUFFER_BINDINGS` and the rest (bevy_render 0.20.1,
//! `src/render_resource/pipeline_cache.rs:248-274`, `:958` and `:978`), so it composes what the
//! renderer would. Its module loader is its own: it validates the composed module against the
//! device's capabilities, as wgpu would, and writes SPIR-V instead of passing the module to wgpu.
//!
//! The SPIR-V carries no names: naga writes names only with its `DEBUG` flag, varyings' too (naga
//! 29.0.4, `src/back/spv/writer.rs:2878-2885`), and the flags here are those wgpu's Vulkan backend
//! uses except that one (wgpu-hal 29.0.4, `src/vulkan/adapter.rs:2621-2636`). Its coordinates are
//! WGSL's: wgpu reads SPIR-V it is given without adjusting them (wgpu 29.0.4,
//! `src/backend/wgpu_core.rs:1047-1052`), and its Vulkan backend writes none in.
//!
//! # Drawn from the compiled ones
//!
//! While compiled variants are in use ([`CompiledVariants`]), a draw requesting a variant gets the
//! SPIR-V compiled for it, which wgpu reads on any backend (bevy_render 0.20.1,
//! `src/render_resource/pipeline_cache.rs:138-146`). An uncompiled one draws magenta, like its
//! pipeline's placeholder (a mesh's [`super::PLACEHOLDER`], a UI element's
//! [`super::UI_PLACEHOLDER`]), and is logged once under `shader` with how it differs from the
//! nearest compiled variant.
//!
//! A few of Bevy's switches depend on the device (binding arrays, how many storage buffers a stage
//! may bind), so a variant collected on one GPU is that GPU's; a game built for other GPUs needs
//! theirs compiled too.
//!
//! # For a browser
//!
//! A web game is drawn on WebGL2, which the editor never draws on, so none of its variants is
//! collected. But WebGL2's switches differ from a native GPU's by rule, the same on every WebGL2
//! ([`Variant::for_target`]): Bevy's renderer is built for it with its `webgl` feature and reads
//! its limits, which are the same in every browser for what decides a switch. So each collected
//! variant is converted to WebGL2's and compiled as Bevy's renderer composes there
//! ([`Device::webgl2`]).
//!
//! Not as SPIR-V, though: naga wraps each uniform buffer's struct in a struct of its own in SPIR-V,
//! since SPIR-V requires a buffer to be a struct marked as a block (naga 29.0.4,
//! `src/back/spv/writer.rs`, `global_needs_wrapper`), and reading it back for WebGL2 keeps the
//! wrapper, so Bevy's lights, four structs deep, become five, beyond what WebGL2's GLSL allows. So
//! a WebGL2 variant is WGSL that naga writes from the composed module (all imports inlined, all
//! switches decided, no comments, and no names except entry points; [`nameless`]), which wgpu reads
//! back without the extra struct.

#[cfg(test)]
mod tests;

use bevy_platform::time::Instant;
use std::collections::{HashMap, HashSet};
use std::fmt;
use std::hash::{Hash, Hasher};
use std::path::{Path, PathBuf};
use std::sync::{Arc, Mutex, PoisonError};

use bevy_asset::{AssetId, Handle};
use bevy_render::render_resource::{DownlevelFlags, WgpuFeatures};
use bevy_shader::{
    Shader, ShaderCache, ShaderCacheError, ShaderCacheSource, ShaderDefVal, ShaderImport, Source,
    ValidateShader,
};
use naga::valid::{Capabilities, ValidationFlags, Validator};

use crate::error::{AbyssError, AbyssResult};
use crate::log::Severity;

/// Changes whenever what this module writes for the same shader would: the writer's options, or
/// how a stamp is made. Part of every stamp, so a change to it compiles everything again.
pub const COMPILER_VERSION: u32 = 1;

/// One set of switches a draw asks a shader for: each switch once, by name, in name order.
///
/// Bevy hands the switches to the WESL compiler as maps, its feature flags and its constants, a
/// later one of a name over an earlier (bevy_shader 0.20.1, `src/shader_cache.rs:249-281`), so two
/// lists naming the same switches the same compose the same program in whatever order they came,
/// and so are one variant.
#[derive(Debug, Clone, PartialEq, Eq, Hash)]
pub struct Variant(Vec<ShaderDefVal>);

impl Variant {
    /// The variant `defs` asks for: a later switch of a name over an earlier one.
    pub fn of(defs: &[ShaderDefVal]) -> Self {
        let mut kept: Vec<ShaderDefVal> = Vec::with_capacity(defs.len());

        for def in defs {
            match kept.iter().position(|was| name(was) == name(def)) {
                Some(at) => kept[at] = def.clone(),
                None => kept.push(def.clone()),
            }
        }

        kept.sort_by(|a, b| name(a).cmp(name(b)));
        Self(kept)
    }

    /// Its switches, in name order.
    pub fn defs(&self) -> &[ShaderDefVal] {
        &self.0
    }

    /// The variant [`Display`](fmt::Display) wrote.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidShader`] for a word that is not a switch.
    pub fn parse(text: &str) -> AbyssResult<Self> {
        let defs = text.split_whitespace().map(word).collect::<AbyssResult<Vec<_>>>()?;
        Ok(Self::of(&defs))
    }

    /// Its switches as words, as [`Display`](fmt::Display) writes them.
    fn words(&self) -> impl Iterator<Item = String> + '_ {
        self.0.iter().map(written)
    }

    /// Whether it has the switch `switch`, of any value.
    fn has(&self, switch: &str) -> bool {
        self.0.iter().any(|def| name(def) == switch)
    }

    /// Itself without any of `switches`.
    fn without(&self, switches: &[&str]) -> Variant {
        Self(self.0.iter().filter(|def| !switches.contains(&name(def))).cloned().collect())
    }

    /// The variants `target` requests from a shader where the GPU this was collected on requested
    /// this one: itself, for that GPU; for WebGL2, what Bevy's renderer requests in a browser
    /// instead (bevy_pbr 0.20.1, `src/render/mesh.rs` and `src/prepass/mod.rs`):
    ///
    /// - for a mesh's main pass or prepass, `WEBGL2`, from its `webgl` feature
    ///   (`mesh.rs:3620-3621`, `prepass/mod.rs:447-448`), and `SKINS_USE_UNIFORM_BUFFERS`, as there
    ///   are no storage buffers (`mesh.rs:3340-3342`); a sprite's pipeline and a UI element's ask
    ///   for neither (bevy_sprite_render 0.20.1, `src/mesh2d/mesh.rs`; bevy_ui_render 0.20.1), a 2D
    ///   mesh's batch being baked into its bindings instead ([`as_in_a_browser`]);
    /// - `METADATA_USE_UNIFORM_BUFFERS`, likewise for the per-mesh data used to unpack vertices, in
    ///   main passes and prepasses alike (`mesh.rs:3502-3504`, `prepass/mod.rs:591-593`;
    ///   bevy_render 0.20.1, `src/lib.rs:625-627`);
    /// - in a main pass, `PER_OBJECT_BUFFER_BATCH_SIZE`, a draw's meshes in a uniform buffer
    ///   (`mesh.rs:3748-3753`): as many as fit in 4 KB, WebGL2's limit (bevy_render 0.20.1,
    ///   `src/render_resource/batched_uniform_buffer.rs:25-31`, `:52-58`);
    /// - nothing that needs binding arrays, irradiance volumes or clustered decals
    ///   (`mesh.rs:3728-3742`, `prepass/mod.rs:578-580`);
    /// - and for an orthographic prepass, shadows included, the depth clip emulation WebGL2 lacks
    ///   (`prepass/mod.rs:429-430`, `:482-483`), where the light requested it; this variant's
    ///   switches do not say, so both are given.
    ///
    /// For WebGPU, what a browser requests (bevy_pbr 0.20.1, `src/render/mesh.rs`, built with its
    /// `webgpu` feature): the same, minus what needs binding arrays, irradiance volumes or
    /// clustered decals, which WebGPU lacks.
    ///
    /// For a desktop, itself plus what a GPU without binding arrays requests instead: itself
    /// without [`BINDING_ARRAYS`] (`src/light_probe/mod.rs:775-796`), keeping irradiance volumes,
    /// as Bevy does on every GPU but a browser's (`irradiance_volume.rs:161`). For a phone, those
    /// two and each without `MULTISAMPLED` too, since a phone's cameras draw without MSAA unless
    /// the game says so, where the editor's draw with Bevy's four samples (see
    /// `crate::render::camera_msaa`).
    pub fn for_target(&self, target: Target) -> Vec<Variant> {
        match target {
            Target::Native | Target::Mobile => {
                let mut variants = vec![self.clone()];
                variants.push(self.without(&BINDING_ARRAYS));
                if target == Target::Mobile {
                    let drawn = variants.clone();
                    variants.extend(drawn.iter().map(|variant| variant.without(&["MULTISAMPLED"])));
                }

                let mut seen = HashSet::new();
                variants.retain(|variant| seen.insert(variant.clone()));
                return variants;
            }
            Target::WebGpu => return vec![self.without(&NATIVE_ONLY)],
            Target::WebGl2 => {}
        }

        let mut defs: Vec<ShaderDefVal> =
            self.0.iter().filter(|def| !NATIVE_ONLY.contains(&name(def))).cloned().collect();
        if self.has("MESH_PIPELINE") || self.has("PREPASS_PIPELINE") {
            defs.push(ShaderDefVal::Bool("WEBGL2".into(), true));
            defs.push(ShaderDefVal::Bool("SKINS_USE_UNIFORM_BUFFERS".into(), true));
            defs.push(ShaderDefVal::Bool("METADATA_USE_UNIFORM_BUFFERS".into(), true));
        }
        if self.has("MESH_PIPELINE") {
            defs.push(ShaderDefVal::UInt(
                "PER_OBJECT_BUFFER_BATCH_SIZE".into(),
                webgl2_batch_size(),
            ));
        }

        let variant = Variant::of(&defs);
        if !(self.has("PREPASS_PIPELINE") && self.has("VIEW_PROJECTION_ORTHOGRAPHIC")) {
            return vec![variant];
        }

        defs.push(ShaderDefVal::Bool("UNCLIPPED_DEPTH_ORTHO_EMULATION".into(), true));
        defs.push(ShaderDefVal::Bool("PREPASS_FRAGMENT".into(), true));
        vec![variant, Variant::of(&defs)]
    }
}

/// The switches a native GPU's variant has only where the GPU has binding arrays, which Bevy turns
/// on together (bevy_pbr 0.20.1, `src/render/mesh.rs:3728-3742`; `src/decal/clustered.rs:575-584`):
/// a GPU without, the iOS Simulator's for one, asks for a variant with none of them, its irradiance
/// volumes kept. See [`Variant::for_target`].
const BINDING_ARRAYS: [&str; 4] = [
    "MULTIPLE_LIGHT_PROBES_IN_ARRAY",
    "MULTIPLE_LIGHTMAPS_IN_ARRAY",
    "CLUSTERED_DECALS_ARE_USABLE",
    "LIGHT_TEXTURES",
];

/// The switches a native GPU's variant may have that a browser's never does: what needs binding
/// arrays, irradiance volumes or clustered decals; see [`Variant::for_target`].
const NATIVE_ONLY: [&str; 5] = [
    "MULTIPLE_LIGHT_PROBES_IN_ARRAY",
    "MULTIPLE_LIGHTMAPS_IN_ARRAY",
    "IRRADIANCE_VOLUMES_ARE_USABLE",
    "CLUSTERED_DECALS_ARE_USABLE",
    "LIGHT_TEXTURES",
];

/// How many meshes a draw on WebGL2 holds in its uniform buffer: as many as fit in the 4 KB Bevy
/// gives one there; see [`Variant::for_target`].
fn webgl2_batch_size() -> u32 {
    webgl2_batch::<bevy_pbr::MeshUniform>()
}

/// How many of `T` fit in the 4 KB of a uniform buffer Bevy gives a batch on WebGL2
/// (bevy_render 0.20.1, `src/render_resource/batched_uniform_buffer.rs:25-31`, `:52-58`).
fn webgl2_batch<T: bevy_render::render_resource::ShaderType>() -> u32 {
    u32::try_from(4096 / T::min_size()).unwrap_or(u32::MAX)
}

/// A module of Bevy's library as Bevy loads it in a browser: its shadows without soft ones
/// ([`without_soft_shadows`]); and on WebGL2 three bake in switches that Bevy works out from the
/// device as it loads them, which the editor's world holds as its own GPU has them: how many
/// directional lights and shadow cascades a view holds, one each on WebGL2 (bevy_pbr 0.20.1,
/// `src/render/mesh.rs:152-165`, `src/render/light.rs:227-244`), and how many meshes a draw's
/// uniform buffer holds, there being no storage buffers (`src/render/mesh.rs:312-334`) - a 2D
/// mesh's, its metadata in a uniform buffer too (bevy_sprite_render 0.20.1,
/// `src/mesh2d/mesh.rs:185-215`).
fn as_in_a_browser(shader: &mut Shader, webgl2: bool) {
    let ShaderImport::Custom(path) = &shader.import_path else {
        return;
    };

    if let Some(text) = without_soft_shadows(path, &shader.source) {
        shader.source = Source::Wesl(text.into());
    }
    if !webgl2 {
        return;
    }

    let baked = match path.as_str() {
        "bevy_pbr::render::mesh_view_types" => vec![
            ShaderDefVal::UInt("MAX_DIRECTIONAL_LIGHTS".into(), 1),
            ShaderDefVal::UInt("MAX_CASCADES_PER_LIGHT".into(), 1),
        ],
        "bevy_pbr::render::mesh_bindings" => vec![ShaderDefVal::UInt(
            "PER_OBJECT_BUFFER_BATCH_SIZE".into(),
            webgl2_batch::<bevy_pbr::MeshUniform>(),
        )],
        "bevy_sprite_render::mesh2d::bindings" => vec![
            ShaderDefVal::UInt(
                "PER_OBJECT_BUFFER_BATCH_SIZE".into(),
                webgl2_batch::<bevy_sprite_render::Mesh2dUniform>(),
            ),
            ShaderDefVal::Bool("METADATA_USE_UNIFORM_BUFFERS".into(), true),
        ],
        _ => return,
    };

    for def in baked {
        shader.shader_defs.retain(|kept| name(kept) != name(&def));
        shader.shader_defs.push(def);
    }
}

/// Where Bevy's shadows' module asks whether a light's shadow is soft, before each of its three
/// lookups (bevy_pbr 0.20.1, `src/render/shadows.wesl:53`, `:114`, `:202`).
const SOFT_SHADOW_BRANCH: &str = "if ((*light).soft_shadow_size > 0.0) {";

/// The text of `bevy_pbr::render::shadows` without soft shadows, each of its branches into them
/// `if (false)`;
/// none for any other module, or for one whose text no longer asks as [`SOFT_SHADOW_BRANCH`] says.
///
/// For WebGL2. Chrome on Windows draws WebGL through Direct3D 11, whose shader compiler takes
/// seconds over each pipeline of Bevy's lighting the first time a browser draws it, the game frozen
/// until it has, and lights' shadows are most of that: soft shadows' sampling as much again as the
/// rest of it, inlined into every loop over lights. None is ever soft here, as a light has a soft
/// shadow only with Bevy's `experimental_pbr_pcss` (bevy_light 0.20.1,
/// `src/directional_light.rs:115-116`, `src/point_light.rs:93-94`, `src/spot_light.rs:87-88`),
/// which the engine leaves off; and the compiler drops an `if (false)` whole, the soft shadows'
/// functions with it. A pipeline of Bevy's surface compiled there in 4.4 s, and in 2.4 s so.
pub(crate) fn without_soft_shadows(import_path: &str, source: &Source) -> Option<String> {
    let (Source::Wesl(text) | Source::Wgsl(text)) = source else {
        return None;
    };

    (import_path == "bevy_pbr::render::shadows" && text.contains(SOFT_SHADOW_BRANCH))
        .then(|| text.replace(SOFT_SHADOW_BRANCH, "if (false) {"))
}

/// What a game's shaders are compiled for.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
pub enum Target {
    /// A desktop's GPU, as a game built for Windows, macOS or Linux is drawn, and as the editor
    /// draws.
    Native = 0,
    /// WebGL2, in a browser, as a game built for the web is drawn where the browser has no WebGPU.
    WebGl2 = 1,
    /// WebGPU, in a browser, as a game built for the web is drawn where the browser has it.
    WebGpu = 2,
    /// A phone's GPU, as a game built for Android is drawn.
    Mobile = 3,
}

impl Target {
    /// The target numbered `value`, as the ABI says one.
    pub fn from_u32(value: u32) -> Option<Self> {
        match value {
            0 => Some(Self::Native),
            1 => Some(Self::WebGl2),
            2 => Some(Self::WebGpu),
            3 => Some(Self::Mobile),
            _ => None,
        }
    }

    /// Whether this build of the engine draws variants compiled for the target: a browser's build
    /// for WebGL2 or for WebGPU only its own, which a web game's pack holds side by side; any other
    /// build those of a desktop's GPU or a phone's, one of which its pack holds.
    pub fn drawn_here(self) -> bool {
        if cfg!(all(target_arch = "wasm32", feature = "webgl2")) {
            self == Self::WebGl2
        } else if cfg!(target_arch = "wasm32") {
            self == Self::WebGpu
        } else {
            matches!(self, Self::Native | Self::Mobile)
        }
    }
}

/// Its switches as words, a space between: `NAME` for one that is on, `NAME=false` for one that is
/// off, `NAME=-3` for a signed number and `NAME=3u` for an unsigned one, as WGSL writes them.
impl fmt::Display for Variant {
    fn fmt(&self, out: &mut fmt::Formatter<'_>) -> fmt::Result {
        for (at, def) in self.0.iter().enumerate() {
            if at > 0 {
                out.write_str(" ")?;
            }
            out.write_str(&written(def))?;
        }
        Ok(())
    }
}

fn name(def: &ShaderDefVal) -> &str {
    match def {
        ShaderDefVal::Bool(name, _) | ShaderDefVal::Int(name, _) | ShaderDefVal::UInt(name, _) => {
            name
        }
    }
}

fn written(def: &ShaderDefVal) -> String {
    match def {
        ShaderDefVal::Bool(name, true) => name.to_string(),
        ShaderDefVal::Bool(name, false) => format!("{name}=false"),
        ShaderDefVal::Int(name, value) => format!("{name}={value}"),
        ShaderDefVal::UInt(name, value) => format!("{name}={value}u"),
    }
}

fn word(text: &str) -> AbyssResult<ShaderDefVal> {
    let refused = || AbyssError::InvalidShader(format!("`{text}` is not a shader switch"));

    let Some((name, value)) = text.split_once('=') else {
        return Ok(ShaderDefVal::Bool(text.to_owned().into(), true));
    };

    if name.is_empty() {
        return Err(refused());
    }

    let name: std::borrow::Cow<'static, str> = name.to_owned().into();
    match value {
        "true" => Ok(ShaderDefVal::Bool(name, true)),
        "false" => Ok(ShaderDefVal::Bool(name, false)),
        _ => match value.strip_suffix('u') {
            Some(unsigned) => unsigned.parse().map(|value| ShaderDefVal::UInt(name, value)),
            None => value.parse().map(|value| ShaderDefVal::Int(name, value)),
        }
        .map_err(|_| refused()),
    }
}

/// Every variant of one shader drawing has asked for, and those nobody has taken yet.
///
/// Written from the render world as pipelines are made, taken from the main world; so behind a
/// lock, and shared through an `Arc` by every material running the shader.
#[derive(Debug, Default)]
pub struct DrawnVariants {
    drawn: Mutex<Drawn>,
}

#[derive(Debug, Default)]
struct Drawn {
    seen: HashSet<Variant>,
    unread: Vec<Variant>,
}

impl DrawnVariants {
    /// Writes down that a draw asked for `variant`, unless one already did.
    pub fn record(&self, variant: &Variant) {
        let mut drawn = self.drawn.lock().unwrap_or_else(PoisonError::into_inner);

        if drawn.seen.insert(variant.clone()) {
            drawn.unread.push(variant.clone());
        }
    }

    /// The variants drawn since the last take, in the order they first were.
    pub fn take(&self) -> Vec<Variant> {
        std::mem::take(&mut self.drawn.lock().unwrap_or_else(PoisonError::into_inner).unread)
    }

    /// Forgets every variant drawn, so the next draw of each is written down again: what the
    /// editor does when somebody clears a shader's variants.
    pub fn forget(&self) {
        let mut drawn = self.drawn.lock().unwrap_or_else(PoisonError::into_inner);
        drawn.seen.clear();
        drawn.unread.clear();
    }
}

/// One shader's compiled variants, each the SPIR-V shader a draw asking for it is given.
#[derive(Debug)]
pub struct CompiledVariants {
    path: String,
    shaders: HashMap<Variant, Handle<Shader>>,
    missed: Mutex<HashSet<Variant>>,
}

impl CompiledVariants {
    /// The variants compiled of the shader at `path`, in the `shaders` folder.
    pub fn new(path: &str, shaders: HashMap<Variant, Handle<Shader>>) -> Self {
        Self { path: path.to_owned(), shaders, missed: Mutex::default() }
    }

    /// How many there are.
    pub fn len(&self) -> usize {
        self.shaders.len()
    }

    /// Whether there are none, so that every draw of the shader is magenta.
    pub fn is_empty(&self) -> bool {
        self.shaders.is_empty()
    }

    /// The shader a draw asking for `variant` runs: its compiled one, or `fallback` - the
    /// placeholder of the pipeline it is drawn in - said in the log the first time.
    fn get(&self, variant: &Variant, fallback: &Handle<Shader>) -> Handle<Shader> {
        if let Some(shader) = self.shaders.get(variant) {
            return shader.clone();
        }

        if self.missed.lock().unwrap_or_else(PoisonError::into_inner).insert(variant.clone()) {
            crate::log::write(
                Severity::Error,
                "shader",
                &format!(
                    "{} has no compiled variant {}, so what runs it there draws magenta",
                    self.path,
                    self.unlike(variant)
                ),
            );
        }

        fallback.clone()
    }

    /// How `variant` differs from the compiled one nearest it: `with A and B, without C`.
    fn unlike(&self, variant: &Variant) -> String {
        let asked: HashSet<String> = variant.words().collect();

        let nearest = self
            .shaders
            .keys()
            .map(|compiled| compiled.words().collect::<HashSet<String>>())
            .min_by_key(|compiled| compiled.symmetric_difference(&asked).count());

        let Some(nearest) = nearest else {
            return "at all".to_owned();
        };

        let mut with: Vec<&String> = asked.difference(&nearest).collect();
        let mut without: Vec<&String> = nearest.difference(&asked).collect();
        with.sort();
        without.sort();

        let listed =
            |words: Vec<&String>| crate::asset::listed(words.into_iter().map(String::as_str));
        match (with.is_empty(), without.is_empty()) {
            (false, true) => format!("with {}", listed(with)),
            (true, false) => format!("without {}", listed(without)),
            _ => format!("with {}, without {}", listed(with), listed(without)),
        }
    }
}

/// What a material running a game's shader draws its variants with: where the variants it is
/// drawn with are written down, and, while compiled ones are used, the compiled ones.
///
/// Part of the material's pipeline key, told apart by which collections it holds rather than by
/// what they hold: a shader's compiled variants replaced is a new collection, and the materials
/// running it are given it, so their pipelines are made again with what it holds.
#[derive(Debug, Clone, Default)]
pub struct ShaderVariants {
    drawn: Option<Arc<DrawnVariants>>,
    compiled: Option<Arc<CompiledVariants>>,
}

impl ShaderVariants {
    /// Variants written down in `drawn`, and drawn from `compiled`, or from the text with none.
    pub fn new(drawn: Option<Arc<DrawnVariants>>, compiled: Option<Arc<CompiledVariants>>) -> Self {
        Self { drawn, compiled }
    }

    /// The compiled variants the material is drawn with, if compiled ones are used.
    pub fn compiled(&self) -> Option<&Arc<CompiledVariants>> {
        self.compiled.as_ref()
    }

    /// The shader a draw asking for the switches `defs` runs, `text` being the shader's own: its
    /// compiled variant while compiled ones are used - `fallback`, the placeholder of the pipeline
    /// it is drawn in, where none was compiled - and `text` otherwise. Writes the variant down
    /// either way.
    pub fn pick(
        &self,
        text: &Handle<Shader>,
        defs: &[ShaderDefVal],
        fallback: &Handle<Shader>,
    ) -> Handle<Shader> {
        if self.drawn.is_none() && self.compiled.is_none() {
            return text.clone();
        }

        let variant = Variant::of(defs);

        if let Some(drawn) = &self.drawn {
            drawn.record(&variant);
        }

        match &self.compiled {
            Some(compiled) => compiled.get(&variant, fallback),
            None => text.clone(),
        }
    }
}

impl PartialEq for ShaderVariants {
    fn eq(&self, other: &Self) -> bool {
        fn same<T>(a: Option<&Arc<T>>, b: Option<&Arc<T>>) -> bool {
            match (a, b) {
                (Some(a), Some(b)) => Arc::ptr_eq(a, b),
                (None, None) => true,
                _ => false,
            }
        }

        same(self.drawn.as_ref(), other.drawn.as_ref())
            && same(self.compiled.as_ref(), other.compiled.as_ref())
    }
}

impl Eq for ShaderVariants {}

impl Hash for ShaderVariants {
    fn hash<H: Hasher>(&self, state: &mut H) {
        self.drawn.as_ref().map(Arc::as_ptr).hash(state);
        self.compiled.as_ref().map(Arc::as_ptr).hash(state);
    }
}

/// What a variant is composed and checked for: the device's features and the limit Bevy's
/// renderer makes a switch of.
#[derive(Debug, Clone, Copy)]
pub struct Device {
    /// The device's features, which say what naga_oil may compose and naga accept.
    pub features: WgpuFeatures,
    /// What the adapter cannot do that WebGPU can.
    pub downlevel: DownlevelFlags,
    /// How many storage buffers a shader stage may bind: `AVAILABLE_STORAGE_BUFFER_BINDINGS`.
    pub storage_buffers: u32,
    /// Whether it is WebGL2, in a browser, as Bevy's renderer is built for it there.
    pub webgl2: bool,
    /// Whether it is in a browser, which takes WGSL rather than SPIR-V.
    pub wgsl: bool,
}

impl Device {
    /// A desktop's GPU or a phone's, whichever draws the game: every feature, so each variant some
    /// GPU asks for is checked as that GPU checks it, and the storage buffers WebGPU's are, eight,
    /// as [`Self::webgpu`] says why. So what is compiled is the same on whatever computer compiles
    /// it, with a GPU or none; the variants a GPU without binding arrays asks for are
    /// [`Variant::for_target`]'s.
    pub fn native() -> Self {
        Self {
            features: WgpuFeatures::all(),
            downlevel: DownlevelFlags::all(),
            storage_buffers: 8,
            webgl2: false,
            wgsl: false,
        }
    }

    /// WebGL2, as Bevy's renderer has it in a browser: none of the features past WebGPU's, none of
    /// what a GPU does past WebGL2 (wgpu's `DownlevelFlags` empty), and no storage buffers.
    pub fn webgl2() -> Self {
        Self {
            features: WgpuFeatures::empty(),
            downlevel: DownlevelFlags::empty(),
            storage_buffers: 0,
            webgl2: true,
            wgsl: true,
        }
    }

    /// WebGPU, as Bevy's renderer has it in a browser: none of the features past WebGPU's, all it
    /// does, and the storage buffers every WebGPU device has, eight (the WebGPU specification's
    /// `maxStorageBuffersPerShaderStage`). A device with more composes the same shaders, as Bevy's
    /// switch on them asks only for three or for six.
    pub fn webgpu() -> Self {
        Self {
            features: WgpuFeatures::empty(),
            downlevel: DownlevelFlags::all(),
            storage_buffers: 8,
            webgl2: false,
            wgsl: true,
        }
    }

    /// The device `target` is: a desktop's or a phone's GPU, WebGL2 or WebGPU.
    pub fn for_target(target: Target) -> Self {
        match target {
            Target::Native | Target::Mobile => Self::native(),
            Target::WebGl2 => Self::webgl2(),
            Target::WebGpu => Self::webgpu(),
        }
    }

    /// The switches Bevy's renderer gives every shader it composes on this device: on WebGL2 those
    /// its `webgl` feature adds, and on any the storage buffers a stage may bind, with whether they
    /// are 3 or more and 6 or more, as WESL's switches are on or off; the simulator's is for a
    /// target the engine has none of (bevy_render 0.20.1,
    /// `src/render_resource/pipeline_cache.rs:247-273`).
    fn switches(&self) -> Vec<ShaderDefVal> {
        let mut switches = Vec::new();
        if self.webgl2 {
            for switch in [
                "NO_ARRAY_TEXTURES_SUPPORT",
                "NO_CUBE_ARRAY_TEXTURES_SUPPORT",
                "SIXTEEN_BYTE_ALIGNMENT",
            ] {
                switches.push(ShaderDefVal::Bool(switch.into(), true));
            }
        }
        switches.push(ShaderDefVal::UInt(
            "AVAILABLE_STORAGE_BUFFER_BINDINGS".into(),
            self.storage_buffers,
        ));
        switches.push(ShaderDefVal::Bool(
            "AVAILABLE_STORAGE_BUFFER_BINDINGS__GE_3".into(),
            self.storage_buffers >= 3,
        ));
        switches.push(ShaderDefVal::Bool(
            "AVAILABLE_STORAGE_BUFFER_BINDINGS__GE_6".into(),
            self.storage_buffers >= 6,
        ));
        switches
    }
}

/// What one variant compiled to.
#[repr(C)]
#[derive(Debug, Clone, Copy, Default, PartialEq)]
pub struct CompiledShader {
    /// How long its SPIR-V is, in bytes.
    pub bytes: u32,
    /// How long it is packed with LZ4, as a built game's pack will hold it.
    pub packed: u32,
    /// How long composing, checking and writing it took, in milliseconds.
    pub milliseconds: f32,
}

/// A game's shaders and Bevy's library as they are now, ready to compile variants of the game's
/// from: any thread, one at a time.
pub struct Compiler {
    cache: ShaderCache<Vec<u8>, Writer>,
    files: HashMap<String, GameFile>,
    /// Who imports what among the game's files: each file's id by the import path naming it.
    imported: HashMap<ShaderImport, String>,
    library: blake3::Hash,
}

struct GameFile {
    id: AssetId<Shader>,
    text: String,
    imports: Vec<ShaderImport>,
}

impl Compiler {
    /// A compiler for `device` of the shaders in `library` - Bevy's own, as the world holds them -
    /// and every `.wgsl` file under each of `folders`, read now: the game's `shaders` folder and
    /// each package's, each file named by its path there after the folder's prefix - nothing for
    /// the game's, `acme.physics://` for a package's (see [`crate::packages`]).
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidShader`] for a file in a folder that cannot be read.
    pub fn new(
        library: impl IntoIterator<Item = Shader>,
        device: Device,
        folders: &[(String, PathBuf)],
    ) -> AbyssResult<Self> {
        let capabilities =
            wgpu_naga_bridge::features_to_naga_capabilities(device.features, device.downlevel);
        let writer = Writer { capabilities, wgsl: device.wgsl };
        let mut cache = ShaderCache::new(writer, write_module);
        let switches = device.switches();

        let mut library: Vec<Shader> = library.into_iter().collect();
        library.sort_by(|a, b| a.path.cmp(&b.path));
        if device.wgsl {
            library.iter_mut().for_each(|shader| as_in_a_browser(shader, device.webgl2));
        }

        let mut fingerprint = blake3::Hasher::new();
        fingerprint.update(&COMPILER_VERSION.to_le_bytes());
        fingerprint.update(
            format!("{:?} {:?} {switches:?}", device.features, device.downlevel).as_bytes(),
        );

        let mut next = 0_u128;
        let mut id = || {
            next += 1;
            AssetId::<Shader>::Uuid { uuid: bevy_asset::uuid::Uuid::from_u128(next) }
        };

        for mut shader in library {
            fingerprint.update(shader.path.as_bytes());
            fingerprint
                .update(format!("{:?} {:?}", shader.import_path, shader.shader_defs).as_bytes());
            if let Source::Wesl(text) | Source::Wgsl(text) = &shader.source {
                fingerprint.update(text.as_bytes());
            }

            shader.shader_defs.extend(switches.iter().cloned());
            cache.set_shader(id(), shader);
        }

        let mut files = HashMap::new();
        let mut imported = HashMap::new();

        for (prefix, folder) in folders {
            for under in shader_files_under(folder) {
                let text = super::read_file(folder, &under)?;
                let path = format!("{prefix}{under}");
                let mut shader = super::game_shader(text.clone(), &path);
                let file = GameFile { id: id(), text, imports: shader.imports.clone() };

                imported.insert(shader.import_path.clone(), path.clone());
                shader.shader_defs.extend(switches.iter().cloned());
                cache.set_shader(file.id, shader);
                files.insert(path, file);
            }
        }

        Ok(Self { cache, files, imported, library: fingerprint.finalize() })
    }

    /// What the variants of the shader at `path` are compiled from, as one hash in hexadecimal:
    /// this compiler, the device, Bevy's library, the file and every file of the game's it imports.
    /// Compiled variants whose stamp is not this one are out of date.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidShader`] for a path that names no file in the folder.
    pub fn stamp(&self, path: &str) -> AbyssResult<String> {
        self.file(path)?;

        let mut reached = vec![path.to_owned()];
        let mut at = 0;
        while let Some(path) = reached.get(at).cloned() {
            at += 1;
            for import in &self.files[&path].imports {
                if let Some(next) = self.imported.get(import)
                    && !reached.contains(next)
                {
                    reached.push(next.clone());
                }
            }
        }
        reached.sort();

        let mut stamp = blake3::Hasher::new();
        stamp.update(self.library.as_bytes());
        for path in reached {
            stamp.update(path.as_bytes());
            stamp.update(&[0]);
            stamp.update(self.files[&path].text.as_bytes());
            stamp.update(&[0]);
        }

        Ok(stamp.finalize().to_hex().to_string())
    }

    /// `variant` of the shader at `path`, compiled: its SPIR-V, or for WebGL2 its WGSL with no
    /// name of the source's (see the module's notes).
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidShader`] for a path that names no file in the folder, and for one that
    /// does not compose, does not validate or cannot be written - on one line, saying in which
    /// file, and where in it for a mistake found as it composes.
    pub fn compile(&mut self, path: &str, variant: &Variant) -> AbyssResult<Vec<u8>> {
        let id = self.file(path)?.id;

        match self.cache.get(0, id, variant.defs()) {
            Ok(bytes) => Ok(bytes.as_ref().clone()),
            Err(ShaderCacheError::ProcessShaderError(error)) => {
                Err(AbyssError::InvalidShader(compact(&error)))
            }
            // Found in the module composed of the file and its imports, whose lines are not the
            // file's: the file alone is said.
            Err(ShaderCacheError::CreateShaderModule(what)) => {
                Err(AbyssError::InvalidShader(format!("{path}: {what}")))
            }
            Err(error) => Err(AbyssError::InvalidShader(format!("{path}: {error}"))),
        }
    }

    /// Compiles `variant` of the shader at `path` into the file `artifact`, and says how big it is.
    ///
    /// The file is written beside itself and then moved over, so a half-written one is never read.
    ///
    /// # Errors
    ///
    /// As [`compile`](Self::compile), and [`AbyssError::InvalidShader`] for a file that cannot be
    /// written.
    pub fn compile_to(
        &mut self,
        path: &str,
        variant: &Variant,
        artifact: &Path,
    ) -> AbyssResult<CompiledShader> {
        let started = Instant::now();
        let bytes = self.compile(path, variant)?;
        let packed = lz4_flex::block::compress(&bytes).len();
        let milliseconds = started.elapsed().as_secs_f32() * 1000.0;

        let written = |error: std::io::Error| {
            AbyssError::InvalidShader(format!(
                "`{}` cannot be written: {error}",
                artifact.display()
            ))
        };
        if let Some(folder) = artifact.parent() {
            std::fs::create_dir_all(folder).map_err(written)?;
        }
        let partial = PathBuf::from(format!("{}.partial", artifact.display()));
        std::fs::write(&partial, &bytes).map_err(written)?;
        std::fs::rename(&partial, artifact).map_err(written)?;

        Ok(CompiledShader {
            bytes: u32::try_from(bytes.len()).unwrap_or(u32::MAX),
            packed: u32::try_from(packed).unwrap_or(u32::MAX),
            milliseconds,
        })
    }

    fn file(&self, path: &str) -> AbyssResult<&GameFile> {
        self.files.get(path).ok_or_else(|| {
            AbyssError::InvalidShader(format!("`{path}` is not a file in the shaders folder"))
        })
    }
}

// Made on the main world's thread and used on another.
const _: fn() = || {
    fn sent<T: Send>() {}
    sent::<Compiler>();
};

/// What a [`Compiler`]'s cache writes a composed module as: the device's capabilities it is
/// checked against, and whether it is WGSL for a browser rather than SPIR-V.
struct Writer {
    capabilities: Capabilities,
    wgsl: bool,
}

/// The module loader a [`Compiler`]'s cache runs where the renderer's hands a module to wgpu: it
/// validates the module as wgpu would, against the device's capabilities, and writes it as SPIR-V,
/// or for a browser as WGSL with no name of the source's.
fn write_module(
    writer: &Writer,
    source: ShaderCacheSource,
    _: &ValidateShader,
) -> Result<Vec<u8>, ShaderCacheError> {
    let ShaderCacheSource::Wgsl(composed) = source else {
        return Err(ShaderCacheError::CreateShaderModule(
            "only a shader composed from WGSL can be compiled ahead".into(),
        ));
    };
    let refused = |error: String| ShaderCacheError::CreateShaderModule(error);
    let mut module = naga::front::wgsl::parse_str(&composed)
        .map_err(|error| refused(error.message().to_owned()))?;
    let validate = |module: &naga::Module| {
        Validator::new(ValidationFlags::all(), writer.capabilities)
            .validate(module)
            .map_err(|error| refused(with_causes(&error.into_inner())))
    };

    let info = validate(&module)?;
    if writer.wgsl {
        nameless(&mut module);
        let info = validate(&module)?;
        let text =
            naga::back::wgsl::write_string(&module, &info, naga::back::wgsl::WriterFlags::empty())
                .map_err(|error| refused(error.to_string()))?;
        return Ok(text.into_bytes());
    }

    let options = naga::back::spv::Options {
        flags: naga::back::spv::WriterFlags::LABEL_VARYINGS
            | naga::back::spv::WriterFlags::FORCE_POINT_SIZE,
        ..naga::back::spv::Options::default()
    };

    let words = naga::back::spv::write_vec(&module, &info, &options, None)
        .map_err(|error| refused(error.to_string()))?;
    Ok(words.iter().flat_map(|word| word.to_le_bytes()).collect())
}

/// A composed module with every name its source gave taken off but its entry points', which the
/// pipeline asks for by name: its types', their fields', its functions', their arguments' and
/// locals', its globals' and constants'. naga writes a numbered one in each place (`type_3`,
/// `member_1`, `function_12`). A type is given a numbered name rather than none, as two types
/// told apart by their names alone would be one type without them.
fn nameless(module: &mut naga::Module) {
    let mut types = naga::UniqueArena::new();
    for (at, (handle, ty)) in module.types.iter().enumerate() {
        let mut inner = ty.inner.clone();
        if let naga::TypeInner::Struct { members, .. } = &mut inner {
            for member in members {
                member.name = None;
            }
        }
        let span = module.types.get_span(handle);
        types.insert(naga::Type { name: Some(format!("type_{at}")), inner }, span);
    }
    module.types = types;

    let unnamed = |function: &mut naga::Function| {
        for argument in &mut function.arguments {
            argument.name = None;
        }
        for (_, local) in function.local_variables.iter_mut() {
            local.name = None;
        }
        function.named_expressions.clear();
    };
    for (_, function) in module.functions.iter_mut() {
        function.name = None;
        unnamed(function);
    }
    for entry in &mut module.entry_points {
        unnamed(&mut entry.function);
    }
    for (_, global) in module.global_variables.iter_mut() {
        global.name = None;
    }
    for (_, constant) in module.constants.iter_mut() {
        constant.name = None;
    }
}

/// A compiled variant as the shader a pipeline is given: SPIR-V, by the number every SPIR-V module
/// starts with, or WebGL2's WGSL (see the module's notes).
pub(crate) fn compiled_shader(bytes: Vec<u8>, path: String) -> Shader {
    const SPIRV: [u8; 4] = 0x0723_0203_u32.to_le_bytes();
    if bytes.starts_with(&SPIRV) {
        return Shader::from_spirv(bytes, path);
    }
    Shader::from_wgsl(String::from_utf8_lossy(&bytes).into_owned(), path)
}

/// What WESL says of a mistake as a shader composes, on one line: `glow.wgsl:31:20 - what is
/// wrong`.
///
/// It writes a report of several lines, the first `error: what is wrong`, at times after where in
/// the text it is, `chars 323..324: `, and a later one `--> glow.wgsl:31:20`; one without both
/// is kept whole, its lines joined. A token found where WESL lists every one it would take there,
/// forty and more, is said alone: the place says the rest.
fn compact(report: &str) -> String {
    let what = report.lines().find_map(|line| line.trim().strip_prefix("error:")).map(|what| {
        let what = what.trim();
        let what = what
            .strip_prefix("chars ")
            .and_then(|rest| rest.split_once(": "))
            .filter(|(span, _)| span.split("..").all(|end| end.parse::<usize>().is_ok()))
            .map_or(what, |(_, what)| what);
        match what.split_once(", expected ") {
            Some((found, expected)) if expected.len() > 80 => found,
            _ => what,
        }
    });
    let place = report.lines().find_map(|line| line.trim().strip_prefix("-->")).map(str::trim);

    match (place, what) {
        (Some(place), Some(what)) => format!("{place} — {what}"),
        _ => report
            .lines()
            .map(str::trim)
            .filter(|line| !line.is_empty())
            .collect::<Vec<_>>()
            .join(" "),
    }
}

/// `error` and what it was caused by, each after the one it caused: `Entry point fragment is
/// invalid: Argument 1 ...`.
fn with_causes(error: &dyn std::error::Error) -> String {
    let mut said = error.to_string();
    let mut cause = error.source();
    while let Some(error) = cause {
        said.push_str(": ");
        said.push_str(&error.to_string());
        cause = error.source();
    }
    said
}

/// Every shader file under `folder`, `.wesl` or `.wgsl`, by its path there with `/` between
/// folders, in order.
pub(crate) fn shader_files_under(folder: &Path) -> Vec<String> {
    fn walk(folder: &Path, under: &str, found: &mut Vec<String>) {
        let Ok(entries) = std::fs::read_dir(folder) else {
            return;
        };

        for entry in entries.flatten() {
            let name = entry.file_name().to_string_lossy().into_owned();
            let path = if under.is_empty() { name.clone() } else { format!("{under}/{name}") };

            if entry.file_type().is_ok_and(|kind| kind.is_dir()) {
                walk(&entry.path(), &path, found);
            } else if Path::new(&name)
                .extension()
                .is_some_and(|extension| extension == "wesl" || extension == "wgsl")
            {
                found.push(path);
            }
        }
    }

    let mut found = Vec::new();
    walk(folder, "", &mut found);
    found.sort();
    found
}
