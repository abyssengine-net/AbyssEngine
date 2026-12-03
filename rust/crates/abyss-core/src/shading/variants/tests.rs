//! Variants: written down once each, compiled to SPIR-V the way the renderer composes them, told
//! apart by what they are made from, and drawn from - magenta for one nobody compiled.

use std::collections::HashMap;
use std::path::{Path, PathBuf};
use std::sync::Arc;

use bevy_asset::Handle;
use bevy_shader::{Shader, ShaderDefVal};

use super::{
    CompiledVariants, Compiler, Device, DrawnVariants, SOFT_SHADOW_BRANCH, ShaderVariants, Target,
    Variant, as_in_a_browser, compiled_shader, without_soft_shadows,
};
use crate::error::AbyssError;
use crate::shading::PLACEHOLDER;

/// What stands in for Bevy's library here: a module a game's shader imports by its name,
/// `abyss_test::lighting` ([`library`]).
const LIBRARY: &str = "fn lit(color: vec3<f32>) -> vec3<f32> {
    @if(BRIGHT) {
        return color * 2.0;
    } @else {
        return color * 0.5;
    }
}
";

/// [`LIBRARY`] as a shader of a library is, a module of its package.
fn library() -> Shader {
    Shader::from_wesl(LIBRARY.to_owned(), "embedded://abyss_test/lighting.wesl")
}

/// A game's shader, importing the library and another of the game's files, with a switch of its own.
const GLOW: &str = "import abyss_test::lighting::lit;
import package::rim::rim_light;

@fragment
fn fragment(@builtin(position) at: vec4<f32>) -> @location(0) vec4<f32> {
    var secret_tint = vec3<f32>(0.2, 0.5, 1.0);
    @if(WARM)
    secret_tint = vec3<f32>(1.0, 0.5, 0.2);
    return vec4<f32>(lit(secret_tint) + vec3<f32>(rim_light(at.x)), 1.0);
}
";

const RIM: &str = "fn rim_light(x: f32) -> f32 {
    return fract(x * 0.01);
}
";

const ALONE: &str = "@fragment
fn fragment() -> @location(0) vec4<f32> {
    return vec4<f32>(1.0, 0.0, 0.0, 1.0);
}
";

fn defs(words: &str) -> Vec<ShaderDefVal> {
    Variant::parse(words).unwrap().defs().to_vec()
}

/// A `shaders` folder of its own holding `files`.
fn folder(name: &str, files: &[(&str, &str)]) -> PathBuf {
    let root = std::env::temp_dir().join(format!("abyss-variants-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(&root).expect("a temp directory");

    for (file, text) in files {
        let path = root.join(file);
        std::fs::create_dir_all(path.parent().unwrap()).expect("a temp directory");
        std::fs::write(path, text).expect("the fixture");
    }

    root
}

fn device() -> Device {
    Device {
        features: bevy_render::render_resource::WgpuFeatures::empty(),
        downlevel: bevy_render::render_resource::DownlevelFlags::all(),
        storage_buffers: 8,
        webgl2: false,
        wgsl: false,
    }
}

/// The game's own `shaders` folder alone, named from as it is.
fn own(folder: &Path) -> Vec<(String, PathBuf)> {
    vec![(String::new(), folder.to_path_buf())]
}

fn compiler(folder: &Path, library: &str) -> Compiler {
    Compiler::new(
        [Shader::from_wesl(library.to_owned(), "embedded://abyss_test/lighting.wesl")],
        device(),
        &own(folder),
    )
    .expect("a compiler")
}

/// The module wgpu makes of SPIR-V it is handed: read as it reads it, and validated.
fn read_back(bytes: &[u8]) -> naga::Module {
    let options = naga::front::spv::Options {
        adjust_coordinate_space: false,
        strict_capabilities: true,
        block_ctx_dump_prefix: None,
    };
    let module = naga::front::spv::parse_u8_slice(bytes, &options).expect("SPIR-V naga reads");
    naga::valid::Validator::new(
        naga::valid::ValidationFlags::all(),
        naga::valid::Capabilities::all(),
    )
    .validate(&module)
    .expect("a module that validates");
    module
}

/// What the log said as `shader` since `from`.
fn shader_log_since(from: u64) -> Vec<String> {
    let mut found = Vec::new();
    let mut after = from;

    while let Some((sequence, target, message)) = crate::log::read_after(after, |entry, _| {
        (entry.sequence, entry.target.clone(), entry.message.clone())
    }) {
        after = sequence;
        if target == "shader" {
            found.push(message);
        }
    }

    found
}

/// Bevy hands naga_oil a map, a later switch of a name over an earlier one, so the order a list
/// came in, and a name it repeats, make no other program.
#[test]
fn a_variant_is_its_switches_once_each_in_name_order() {
    let one = Variant::of(&[
        "MULTISAMPLED".into(),
        ShaderDefVal::UInt("MATERIAL_BIND_GROUP".into(), 2),
        "VERTEX_UVS".into(),
        ShaderDefVal::UInt("MATERIAL_BIND_GROUP".into(), 3),
    ]);
    let other = Variant::of(&[
        "VERTEX_UVS".into(),
        ShaderDefVal::UInt("MATERIAL_BIND_GROUP".into(), 3),
        "MULTISAMPLED".into(),
    ]);

    assert_eq!(one, other);
    assert_eq!(one.to_string(), "MATERIAL_BIND_GROUP=3u MULTISAMPLED VERTEX_UVS");
    assert_ne!(one, Variant::of(&["VERTEX_UVS".into(), "MULTISAMPLED".into()]));
}

#[test]
fn a_variant_is_written_as_words_and_read_back() {
    let variant = Variant::of(&[
        "ON".into(),
        ShaderDefVal::Bool("OFF".into(), false),
        ShaderDefVal::Int("SIGNED".into(), -4),
        ShaderDefVal::UInt("UNSIGNED".into(), 7),
    ]);

    let written = variant.to_string();
    assert_eq!(written, "OFF=false ON SIGNED=-4 UNSIGNED=7u");
    assert_eq!(Variant::parse(&written).unwrap(), variant);
    assert_eq!(Variant::parse("ON=true").unwrap(), Variant::of(&["ON".into()]));
    assert_eq!(Variant::parse("").unwrap(), Variant::of(&[]));
}

#[test]
fn a_word_that_is_not_a_switch_is_refused() {
    for word in ["=3", "COUNT=three", "COUNT=3x", "COUNT=-3u"] {
        assert!(
            matches!(Variant::parse(word), Err(AbyssError::InvalidShader(said)) if said.contains(word)),
            "{word}"
        );
    }
}

/// Every pipeline made of a variant writes it down; the editor is told it once.
#[test]
fn a_drawn_variant_is_told_once() {
    let drawn = DrawnVariants::default();
    let warm = Variant::parse("WARM").unwrap();
    let cold = Variant::parse("COLD").unwrap();

    drawn.record(&warm);
    drawn.record(&cold);
    drawn.record(&warm);
    assert_eq!(drawn.take(), vec![warm.clone(), cold]);
    assert!(drawn.take().is_empty());

    drawn.record(&warm);
    assert!(drawn.take().is_empty(), "drawn before, so not told again");

    drawn.forget();
    drawn.record(&warm);
    assert_eq!(drawn.take(), vec![warm], "told again once forgotten");
}

/// Composed with the library and the game's own file it imports, switched as the variant says,
/// into SPIR-V wgpu reads and validates.
#[test]
fn a_variant_compiles_to_spirv_wgpu_reads() {
    let shaders = folder("compiles", &[("glow.wgsl", GLOW), ("rim.wgsl", RIM)]);
    let mut compiler = compiler(&shaders, LIBRARY);

    let warm = compiler.compile("glow.wgsl", &Variant::parse("WARM").unwrap()).unwrap();
    let cold = compiler.compile("glow.wgsl", &Variant::parse("").unwrap()).unwrap();
    let bright = compiler.compile("glow.wgsl", &Variant::parse("BRIGHT WARM").unwrap()).unwrap();

    let module = read_back(&warm);
    assert_eq!(module.entry_points.len(), 1);
    assert_eq!(module.entry_points[0].name, "fragment");
    assert_eq!(module.entry_points[0].stage, naga::ShaderStage::Fragment);
    read_back(&cold);
    read_back(&bright);

    assert_ne!(warm, cold, "the game's own switch");
    assert_ne!(warm, bright, "a switch the library reads");
}

/// No name a developer wrote is in what ships but the entry point's, which the pipeline names.
#[test]
fn compiled_spirv_keeps_no_names() {
    let shaders = folder("names", &[("glow.wgsl", GLOW), ("rim.wgsl", RIM)]);
    let bytes =
        compiler(&shaders, LIBRARY).compile("glow.wgsl", &Variant::parse("WARM").unwrap()).unwrap();

    let holds = |name: &str| bytes.windows(name.len()).any(|window| window == name.as_bytes());
    for name in ["secret_tint", "rim_light", "lit", "abyss_test", "glow.wgsl"] {
        assert!(!holds(name), "`{name}` is in the SPIR-V");
    }
    assert!(holds("fragment"));
}

/// A mistake is said on one line in the file it is in: where in it for one found as the shader
/// composes, and for one found in what it composed into, what is wrong and why.
#[test]
fn a_mistake_is_said_where_it_is() {
    let said = |broken: &str| {
        let shaders = folder("mistake", &[("glow.wgsl", broken), ("rim.wgsl", RIM)]);
        let Err(AbyssError::InvalidShader(said)) =
            compiler(&shaders, LIBRARY).compile("glow.wgsl", &Variant::parse("").unwrap())
        else {
            panic!("a shader with a mistake compiled");
        };
        assert!(!said.contains('\n'), "{said}");
        said
    };

    let unwritten = said(&GLOW.replace("rim_light(at.x)", "rim_light(at.x +)"));
    assert!(unwritten.starts_with("glow.wgsl:9:"), "{unwritten}");
    assert!(unwritten.ends_with("— unexpected token `)`"), "{unwritten}");

    let unknown = said(&GLOW.replace("rim_light(at.x)", "rimm_light(at.x)"));
    assert!(unknown.starts_with("glow.wgsl: "), "{unknown}");
    assert!(unknown.contains("rimm_light"), "{unknown}");
    assert!(!unknown.contains("wgsl:4:"), "{unknown}");

    let miscalled = said(&GLOW.replace("lit(secret_tint)", "lit(secret_tint, 1.0)"));
    assert!(miscalled.starts_with("glow.wgsl: "), "{miscalled}");
    assert!(miscalled.contains("is invalid: "), "{miscalled}");
}

#[test]
fn a_file_not_in_the_folder_is_refused() {
    let shaders = folder("missing", &[("alone.wgsl", ALONE)]);
    let mut compiler = compiler(&shaders, LIBRARY);

    for asked in [
        compiler.compile("gone.wgsl", &Variant::parse("").unwrap()).err(),
        compiler.stamp("gone.wgsl").err(),
    ] {
        assert!(
            matches!(asked, Some(AbyssError::InvalidShader(said)) if said.contains("gone.wgsl"))
        );
    }
}

/// A shader's stamp follows what its variants are made of: its file, what of the game's it
/// imports, and the library - and not a file it does not import.
#[test]
fn a_stamp_follows_what_the_shader_is_made_of() {
    let files = [("glow.wgsl", GLOW), ("rim.wgsl", RIM), ("alone.wgsl", ALONE)];
    let stamp = |name: &str, files: &[(&str, &str)], library: &str| {
        compiler(&folder(name, files), library).stamp("glow.wgsl").unwrap()
    };

    let first = stamp("stamp-a", &files, LIBRARY);
    assert_eq!(first, stamp("stamp-b", &files, LIBRARY), "the same files, the same stamp");

    let rim = RIM.replace("0.01", "0.02");
    let glow = GLOW.replace("0.2, 0.5, 1.0", "0.3, 0.5, 1.0");
    let alone = ALONE.replace("1.0, 0.0", "0.0, 1.0");
    let library = LIBRARY.replace("* 2.0", "* 3.0");

    assert_ne!(
        first,
        stamp(
            "stamp-c",
            &[("glow.wgsl", &glow), ("rim.wgsl", RIM), ("alone.wgsl", ALONE)],
            LIBRARY
        )
    );
    assert_ne!(
        first,
        stamp(
            "stamp-d",
            &[("glow.wgsl", GLOW), ("rim.wgsl", &rim), ("alone.wgsl", ALONE)],
            LIBRARY
        )
    );
    assert_ne!(first, stamp("stamp-e", &files, &library));
    assert_eq!(
        first,
        stamp(
            "stamp-f",
            &[("glow.wgsl", GLOW), ("rim.wgsl", RIM), ("alone.wgsl", &alone)],
            LIBRARY
        )
    );
}

/// A GPU that binds more storage buffers is given another switch, so another program.
#[test]
fn a_stamp_follows_the_device() {
    let shaders = folder("device", &[("alone.wgsl", ALONE)]);
    let wider = Device { storage_buffers: 16, ..device() };

    assert_ne!(
        compiler(&shaders, LIBRARY).stamp("alone.wgsl").unwrap(),
        Compiler::new([library()], wider, &own(&shaders)).unwrap().stamp("alone.wgsl").unwrap()
    );
}

/// The switch Bevy's renderer gives every shader it composes is given here too, its value the
/// GPU's: a shader reading it composes as the renderer would compose it on that GPU.
#[test]
fn the_gpu_s_switch_is_given_to_the_shader() {
    let reads = "@fragment
fn fragment() -> @location(0) vec4<f32> {
    if constants::AVAILABLE_STORAGE_BUFFER_BINDINGS >= 12u {
        return vec4<f32>(1.0, 1.0, 1.0, 1.0);
    }
    return vec4<f32>(0.0, 0.0, 0.0, 1.0);
}
";
    let shaders = folder("switch", &[("reads.wgsl", reads)]);
    let library = || [library()];
    let none = Variant::parse("").unwrap();

    let narrow = Compiler::new(library(), device(), &own(&shaders))
        .unwrap()
        .compile("reads.wgsl", &none)
        .unwrap();
    let wide = Compiler::new(library(), Device { storage_buffers: 16, ..device() }, &own(&shaders))
        .unwrap()
        .compile("reads.wgsl", &none)
        .unwrap();

    assert_ne!(narrow, wide);
}

/// The file holds exactly the SPIR-V, and what it says of itself is its size and its size packed.
#[test]
fn a_variant_compiled_to_a_file_says_how_big_it_is() {
    let shaders = folder("file", &[("glow.wgsl", GLOW), ("rim.wgsl", RIM)]);
    let artifact = shaders.join("out").join("glow-warm.spv");
    let warm = Variant::parse("WARM").unwrap();
    let mut compiler = compiler(&shaders, LIBRARY);

    let made = compiler.compile_to("glow.wgsl", &warm, &artifact).unwrap();
    let written = std::fs::read(&artifact).unwrap();
    let compiled = compiler.compile("glow.wgsl", &warm).unwrap();

    assert_eq!(written, compiled);
    assert_eq!(made.bytes as usize, written.len());
    assert_eq!(made.packed as usize, lz4_flex::block::compress(&written).len());
    assert!(made.packed > 0 && made.packed < made.bytes);
    assert!(!artifact.with_extension("spv.partial").exists());
}

/// While compiled variants are drawn from, a variant compiled is given its SPIR-V, and one nobody
/// compiled the placeholder - said once, with how it differs from the nearest compiled.
#[test]
fn a_variant_nobody_compiled_draws_magenta_and_is_said_once() {
    crate::log::install();
    let from = crate::log::latest();

    let text: Handle<Shader> = bevy_asset::uuid_handle!("6a1f8e2c-3b4d-4e5f-8a9b-0c1d2e3f4a5b");
    let compiled: Handle<Shader> = bevy_asset::uuid_handle!("7b2a9f3d-4c5e-4f6a-9b0c-1d2e3f4a5b6c");
    let drawn = Arc::new(DrawnVariants::default());
    let variants = ShaderVariants::new(
        Some(drawn.clone()),
        Some(Arc::new(CompiledVariants::new(
            "glow-test-magenta.wgsl",
            HashMap::from([(Variant::parse("MULTISAMPLED WARM").unwrap(), compiled.clone())]),
        ))),
    );

    assert_eq!(variants.pick(&text, &defs("WARM MULTISAMPLED"), &PLACEHOLDER), compiled);
    assert_eq!(variants.pick(&text, &defs("WARM VERTEX_COLORS"), &PLACEHOLDER), PLACEHOLDER);
    assert_eq!(variants.pick(&text, &defs("WARM VERTEX_COLORS"), &PLACEHOLDER), PLACEHOLDER);

    let said = shader_log_since(from);
    let missed: Vec<&String> =
        said.iter().filter(|line| line.contains("glow-test-magenta.wgsl")).collect();
    assert_eq!(missed.len(), 1, "{said:?}");
    assert!(missed[0].contains("with `VERTEX_COLORS`, without `MULTISAMPLED`"), "{}", missed[0]);
    assert!(missed[0].contains("magenta"), "{}", missed[0]);

    assert_eq!(
        drawn.take(),
        vec![
            Variant::parse("MULTISAMPLED WARM").unwrap(),
            Variant::parse("VERTEX_COLORS WARM").unwrap()
        ],
        "a miss is written down too, to be compiled"
    );
}

/// A variant that only adds switches to the nearest compiled one is said by what it adds, and one
/// that only takes some away by what it takes.
#[test]
fn a_miss_is_said_by_what_it_adds_or_takes_away() {
    crate::log::install();
    let from = crate::log::latest();

    let text: Handle<Shader> = bevy_asset::uuid_handle!("4f5a6b7c-8d9e-4f0a-1b2c-3d4e5f6a7b8c");
    let compiled: Handle<Shader> = bevy_asset::uuid_handle!("5a6b7c8d-9e0f-4a1b-2c3d-4e5f6a7b8c9d");
    let variants = ShaderVariants::new(
        None,
        Some(Arc::new(CompiledVariants::new(
            "glow-test-only.wgsl",
            HashMap::from([(Variant::parse("MULTISAMPLED WARM").unwrap(), compiled)]),
        ))),
    );

    variants.pick(&text, &defs("MULTISAMPLED WARM HDR"), &PLACEHOLDER);
    variants.pick(&text, &defs("WARM"), &PLACEHOLDER);

    let said: Vec<String> = shader_log_since(from)
        .into_iter()
        .filter(|line| line.contains("glow-test-only.wgsl"))
        .collect();
    assert!(
        said.iter().any(|line| line.contains("no compiled variant with `HDR`, so")),
        "{said:?}"
    );
    assert!(
        said.iter().any(|line| line.contains("no compiled variant without `MULTISAMPLED`, so")),
        "{said:?}"
    );
}

#[test]
fn a_shader_with_nothing_compiled_says_so() {
    crate::log::install();
    let from = crate::log::latest();

    let text: Handle<Shader> = bevy_asset::uuid_handle!("8c3b0a4e-5d6f-4a7b-8c9d-2e3f4a5b6c7d");
    let variants = ShaderVariants::new(
        None,
        Some(Arc::new(CompiledVariants::new("glow-test-none.wgsl", HashMap::new()))),
    );

    assert_eq!(variants.pick(&text, &defs("WARM"), &PLACEHOLDER), PLACEHOLDER);
    assert!(
        shader_log_since(from)
            .iter()
            .any(|line| line.contains("glow-test-none.wgsl has no compiled variant at all")),
        "{:?}",
        shader_log_since(from)
    );
}

/// From the text with nothing compiled, written down or not.
#[test]
fn a_shader_drawn_from_its_text_is_given_its_text() {
    let text: Handle<Shader> = bevy_asset::uuid_handle!("9d4c1b5f-6e7a-4b8c-9d0e-3f4a5b6c7d8e");
    let drawn = Arc::new(DrawnVariants::default());

    assert_eq!(ShaderVariants::default().pick(&text, &defs("WARM"), &PLACEHOLDER), text);
    assert_eq!(
        ShaderVariants::new(Some(drawn.clone()), None).pick(&text, &defs("WARM"), &PLACEHOLDER),
        text
    );
    assert_eq!(drawn.take(), vec![Variant::parse("WARM").unwrap()]);
}

/// Told apart by which collections they hold, so a shader's compiled variants replaced are a new
/// pipeline key, and the same ones the same key.
#[test]
fn variants_are_told_apart_by_which_collections_they_hold() {
    let drawn = Arc::new(DrawnVariants::default());
    let compiled = Arc::new(CompiledVariants::new("glow.wgsl", HashMap::new()));
    let again = Arc::new(CompiledVariants::new("glow.wgsl", HashMap::new()));

    let one = ShaderVariants::new(Some(drawn.clone()), Some(compiled.clone()));
    assert_eq!(one, ShaderVariants::new(Some(drawn.clone()), Some(compiled)));
    assert_ne!(one, ShaderVariants::new(Some(drawn.clone()), Some(again)));
    assert_ne!(one, ShaderVariants::new(Some(drawn), None));
    assert_eq!(ShaderVariants::default(), ShaderVariants::default());
}

/// A package's noise, imported by another of its shaders by its path in the package.
const NOISE: &str = "fn noise(x: f32) -> f32 {
    return fract(x * 0.5);
}
";

const CLOUD: &str = "import package::noise::noise;

@fragment
fn fragment(@builtin(position) at: vec4<f32>) -> @location(0) vec4<f32> {
    return vec4<f32>(noise(at.x), 0.0, 0.0, 1.0);
}
";

/// A game's shader taking a package's noise, by the package's id with `_` for each `.`.
const STORM: &str = "import acme_physics::noise::noise;

@fragment
fn fragment(@builtin(position) at: vec4<f32>) -> @location(0) vec4<f32> {
    return vec4<f32>(0.0, noise(at.y), 0.0, 1.0);
}
";

/// A package's shaders are named after its id, beside the game's named as they are, and one
/// imports another of its own by that name: it compiles, and its stamp follows the file it imports.
/// A game's shader imports a package's by the package's id, and compiles.
#[test]
fn a_package_s_shaders_are_named_after_it_and_import_by_that_name() {
    let game = folder("package-game", &[("alone.wgsl", ALONE), ("storm.wesl", STORM)]);
    let package = folder("package-acme", &[("noise.wgsl", NOISE), ("cloud.wgsl", CLOUD)]);
    let folders = vec![(String::new(), game), ("acme.physics://".to_owned(), package.clone())];
    let library = || [library()];
    let none = Variant::parse("").unwrap();

    let mut compiler = Compiler::new(library(), device(), &folders).unwrap();
    assert!(compiler.compile("acme.physics://cloud.wgsl", &none).is_ok());
    compiler.compile("storm.wesl", &none).unwrap();
    assert!(compiler.stamp("alone.wgsl").is_ok());
    assert!(compiler.stamp("cloud.wgsl").is_err(), "a package's shader is named after its package");

    let before = compiler.stamp("acme.physics://cloud.wgsl").unwrap();
    std::fs::write(package.join("noise.wgsl"), NOISE.replace("0.5", "0.25")).unwrap();
    let after = Compiler::new(library(), device(), &folders)
        .unwrap()
        .stamp("acme.physics://cloud.wgsl")
        .unwrap();
    assert_ne!(before, after, "the stamp follows the package's file it imports");
}

/// What a native GPU asked a lit shader's main pass for, collected in the editor.
const NATIVE_MAIN: &str = "DEBAND_DITHER DISTANCE_FOG IRRADIANCE_VOLUMES_ARE_USABLE MATERIAL_BIND_GROUP=3u \
    MESH_PIPELINE MULTIPLE_LIGHTMAPS_IN_ARRAY MULTIPLE_LIGHT_PROBES_IN_ARRAY \
    SCREEN_SPACE_SPECULAR_TRANSMISSION_BLUR_TAPS=8 SHADOW_FILTER_METHOD_GAUSSIAN \
    TONEMAPPING_LUT_SAMPLER_BINDING_INDEX=19u TONEMAPPING_LUT_TEXTURE_BINDING_INDEX=18u TONEMAP_IN_SHADER \
    TONEMAP_METHOD_NONE VERTEX_COLORS VERTEX_NORMALS VERTEX_OUTPUT_INSTANCE_INDEX VERTEX_POSITIONS VERTEX_UVS \
    VERTEX_UVS_A VIEW_PROJECTION_PERSPECTIVE";

/// A variant collected on a native GPU is, for the web, the one a browser's WebGL2 asked the same
/// shader for, word for word.
#[test]
fn a_variant_is_turned_into_the_one_webgl2_asks_for() {
    let native = Variant::parse(NATIVE_MAIN).unwrap();
    let asked = Variant::parse(
        "DEBAND_DITHER DISTANCE_FOG MATERIAL_BIND_GROUP=3u MESH_PIPELINE METADATA_USE_UNIFORM_BUFFERS PER_OBJECT_BUFFER_BATCH_SIZE=23u \
         SCREEN_SPACE_SPECULAR_TRANSMISSION_BLUR_TAPS=8 SHADOW_FILTER_METHOD_GAUSSIAN SKINS_USE_UNIFORM_BUFFERS \
         TONEMAPPING_LUT_SAMPLER_BINDING_INDEX=19u TONEMAPPING_LUT_TEXTURE_BINDING_INDEX=18u TONEMAP_IN_SHADER \
         TONEMAP_METHOD_NONE VERTEX_COLORS VERTEX_NORMALS VERTEX_OUTPUT_INSTANCE_INDEX VERTEX_POSITIONS VERTEX_UVS \
         VERTEX_UVS_A VIEW_PROJECTION_PERSPECTIVE WEBGL2",
    )
    .unwrap();

    assert_eq!(native.for_target(Target::WebGl2), vec![asked]);
}

/// A sprite's variant and a UI element's are, for WebGL2, the ones collected: Bevy's pipelines for
/// them say nothing of a browser, a 2D mesh's batch being baked into its bindings instead.
#[test]
fn a_sprite_s_and_a_ui_element_s_variants_are_as_webgl2_asks_for_them() {
    for collected in [
        "MATERIAL_BIND_GROUP=2u MAY_DISCARD TONEMAP_IN_SHADER TONEMAP_METHOD_TONY_MC_MAPFACE \
         VERTEX_POSITIONS VERTEX_POSITIONS_COMPRESSED VERTEX_UVS VERTEX_UVS_COMPRESSED",
        "MATERIAL_BIND_GROUP=1u",
    ] {
        let native = Variant::parse(collected).unwrap();
        assert_eq!(native.for_target(Target::WebGl2), vec![native.clone()], "{collected}");
    }
}

/// The variant `words` names, without any of `dropped`.
fn without(words: &str, dropped: &[&str]) -> Variant {
    Variant::parse(
        &words
            .split_whitespace()
            .filter(|word| !dropped.contains(word))
            .collect::<Vec<_>>()
            .join(" "),
    )
    .unwrap()
}

/// For a desktop, a variant is itself, as the GPU it was drawn on asked for it, and what a GPU
/// with no binding arrays asks for instead: itself without them, its irradiance volumes kept, as
/// Bevy keeps them on any GPU but a browser's. The iOS Simulator's asked for that one, and Orbit's
/// glow drew magenta where the twin had lost its irradiance volumes too.
#[test]
fn a_desktop_is_given_a_variant_and_its_twin_without_binding_arrays() {
    let native = Variant::parse(NATIVE_MAIN).unwrap();

    let given = native.for_target(Target::Native);

    assert_eq!(given, vec![native.clone(), without(NATIVE_MAIN, &super::BINDING_ARRAYS)]);
    assert!(given[1].has("IRRADIANCE_VOLUMES_ARE_USABLE"));
    assert!(
        !given[1].has("MULTIPLE_LIGHTMAPS_IN_ARRAY")
            && !given[1].has("MULTIPLE_LIGHT_PROBES_IN_ARRAY")
    );
}

/// One with nothing that needs binding arrays is one variant for a desktop, not the same twice.
#[test]
fn a_variant_with_nothing_to_drop_is_given_once() {
    let plain = Variant::parse("MESH_PIPELINE MULTISAMPLED VERTEX_UVS").unwrap();

    assert_eq!(plain.for_target(Target::Native), vec![plain.clone()]);
}

/// For a phone, those two and each without MSAA as well: a phone's cameras draw with none unless
/// the game says so, where the editor's draw with four samples.
#[test]
fn a_phone_is_given_each_variant_without_msaa_too() {
    let words = format!("{NATIVE_MAIN} MULTISAMPLED");
    let drawn = Variant::parse(&words).unwrap();
    let lesser = without(&words, &super::BINDING_ARRAYS);

    let given = drawn.for_target(Target::Mobile);

    assert_eq!(
        given,
        vec![
            drawn.clone(),
            lesser.clone(),
            without(&words, &["MULTISAMPLED"]),
            without(&words, &[&super::BINDING_ARRAYS[..], &["MULTISAMPLED"]].concat()),
        ]
    );
    assert!(
        given.iter().all(|variant| given.iter().filter(|other| *other == variant).count() == 1)
    );

    let flat = Variant::parse("MESH_PIPELINE VERTEX_UVS").unwrap();
    assert_eq!(flat.for_target(Target::Mobile), vec![flat.clone()], "nothing to drop, given once");
}

/// A desktop's and a phone's GPU are compiled for as one device, whatever the computer compiling
/// has or has not: every feature, so what any GPU asks for is checked, and eight storage buffers.
#[test]
fn a_desktop_and_a_phone_are_compiled_for_alike_on_any_computer() {
    let desktop = Device::for_target(Target::Native);
    let phone = Device::for_target(Target::Mobile);

    for device in [desktop, phone] {
        assert_eq!(device.features, bevy_render::render_resource::WgpuFeatures::all());
        assert_eq!(device.storage_buffers, 8);
        assert!(!device.wgsl && !device.webgl2);
    }
}

/// A variant collected on a native GPU is, for WebGPU, what a browser's asked the same shader for:
/// itself, but what needs binding arrays, irradiance volumes or clustered decals, which WebGPU has
/// none of; nothing of WebGL2's.
#[test]
fn a_variant_is_turned_into_the_one_webgpu_asks_for() {
    let native = Variant::parse(NATIVE_MAIN).unwrap();
    let asked = Variant::parse(
        &NATIVE_MAIN
            .split_whitespace()
            .filter(|word| !super::NATIVE_ONLY.contains(word))
            .collect::<Vec<_>>()
            .join(" "),
    )
    .unwrap();

    assert!(
        NATIVE_MAIN.contains("MULTIPLE_LIGHTMAPS_IN_ARRAY"),
        "the native variant has some to drop"
    );
    assert_eq!(native.for_target(Target::WebGpu), vec![asked]);
}

/// What WebGPU is given is WGSL, as a browser takes no SPIR-V, with no name of the source's.
#[test]
fn a_webgpu_variant_is_wgsl_with_no_name_of_the_source_s() {
    let shaders = folder("webgpu-names", &[("glow.wgsl", GLOW), ("rim.wgsl", RIM)]);
    let library = [library()];
    let mut compiler = Compiler::new(library, Device::webgpu(), &own(&shaders)).unwrap();
    let variant = Variant::parse("WARM").unwrap().for_target(Target::WebGpu).remove(0);

    let text = String::from_utf8(compiler.compile("glow.wgsl", &variant).unwrap()).unwrap();
    let module = naga::front::wgsl::parse_str(&text).unwrap();

    assert_eq!(module.entry_points[0].name, "fragment");
    for name in ["secret_tint", "rim_light", "glow.wgsl"] {
        assert!(!text.contains(name), "`{name}` is in what WebGPU is given:\n{text}");
    }
}

/// Bevy's modules are loaded for WebGL2 as a browser loads them: a view's one directional light and
/// one cascade, a draw's meshes in a uniform buffer as many as fit, and a 2D mesh's metadata in one
/// too, over what the editor's own GPU loaded them with; for WebGPU as they were, and any other
/// module as it was.
#[test]
fn bevy_s_modules_are_loaded_as_a_browser_loads_them() {
    let loaded = |path: &str, webgl2: bool| {
        let mut shader = Shader::from_wesl("", format!("embedded://{path}.wesl"));
        shader.shader_defs = vec![
            ShaderDefVal::UInt("MAX_DIRECTIONAL_LIGHTS".into(), 10),
            ShaderDefVal::UInt("PER_OBJECT_BUFFER_BATCH_SIZE".into(), 512),
        ];
        as_in_a_browser(&mut shader, webgl2);
        let mut defs: Vec<String> = shader
            .shader_defs
            .iter()
            .map(|def| match def {
                ShaderDefVal::Bool(name, on) => format!("{name}={on}"),
                ShaderDefVal::Int(name, value) => format!("{name}={value}"),
                ShaderDefVal::UInt(name, value) => format!("{name}={value}u"),
            })
            .collect();
        defs.sort();
        defs
    };
    let batch = |defs: &[String]| {
        defs.iter()
            .find_map(|def| def.strip_prefix("PER_OBJECT_BUFFER_BATCH_SIZE="))
            .unwrap()
            .to_owned()
    };

    let view = loaded("bevy_pbr/render/mesh_view_types", true);
    assert!(view.contains(&"MAX_DIRECTIONAL_LIGHTS=1u".to_owned()), "{view:?}");
    assert!(view.contains(&"MAX_CASCADES_PER_LIGHT=1u".to_owned()), "{view:?}");
    assert_ne!(batch(&loaded("bevy_pbr/render/mesh_bindings", true)), "512u");
    let flat = loaded("bevy_sprite_render/mesh2d/bindings", true);
    assert!(flat.contains(&"METADATA_USE_UNIFORM_BUFFERS=true".to_owned()), "{flat:?}");
    assert_ne!(batch(&flat), "512u");

    assert_eq!(
        loaded("bevy_sprite_render/mesh2d/bindings", false),
        ["MAX_DIRECTIONAL_LIGHTS=10u", "PER_OBJECT_BUFFER_BATCH_SIZE=512u"]
    );
    assert_eq!(
        loaded("bevy_pbr/render/pbr_functions", true),
        ["MAX_DIRECTIONAL_LIGHTS=10u", "PER_OBJECT_BUFFER_BATCH_SIZE=512u"]
    );
}

/// A shadow's prepass, seen orthographically, is given with the depth clip WebGL2 emulates and
/// without, since what was collected does not say which the light asked for; the one a browser asked
/// for is among them.
#[test]
fn a_shadow_prepass_is_given_both_ways_of_clipping_depth() {
    let native = Variant::parse(
        "DEPTH_PREPASS MATERIAL_BIND_GROUP=3u MAY_DISCARD MULTIPLE_LIGHTMAPS_IN_ARRAY PREPASS_PIPELINE \
         VERTEX_COLORS VERTEX_OUTPUT_INSTANCE_INDEX VERTEX_POSITIONS VERTEX_UVS VERTEX_UVS_A \
         VIEW_PROJECTION_ORTHOGRAPHIC",
    )
    .unwrap();
    let asked = Variant::parse(
        "DEPTH_PREPASS MATERIAL_BIND_GROUP=3u MAY_DISCARD METADATA_USE_UNIFORM_BUFFERS PREPASS_FRAGMENT PREPASS_PIPELINE \
         SKINS_USE_UNIFORM_BUFFERS UNCLIPPED_DEPTH_ORTHO_EMULATION VERTEX_COLORS VERTEX_OUTPUT_INSTANCE_INDEX \
         VERTEX_POSITIONS VERTEX_UVS VERTEX_UVS_A VIEW_PROJECTION_ORTHOGRAPHIC WEBGL2",
    )
    .unwrap();

    let derived = native.for_target(Target::WebGl2);
    assert_eq!(derived.len(), 2);
    assert!(derived.contains(&asked), "{derived:?}");
}

/// WebGL2 is given the switches Bevy's renderer gives every shader in a browser, so what reads one
/// composes as it would there, and its variants compile against what WebGL2 can do.
#[test]
fn webgl2_is_given_the_switches_a_browser_gives() {
    let reads = "@fragment
fn fragment() -> @location(0) vec4<f32> {
    @if(SIXTEEN_BYTE_ALIGNMENT) {
        return vec4<f32>(1.0, 1.0, 1.0, 1.0);
    } @else {
        return vec4<f32>(0.0, 0.0, 0.0, 1.0);
    }
}
";
    let shaders = folder("webgl2", &[("reads.wgsl", reads)]);
    let library = || [library()];
    let variant = Variant::parse("").unwrap().for_target(Target::WebGl2).remove(0);

    let native = Compiler::new(library(), device(), &own(&shaders))
        .unwrap()
        .compile("reads.wgsl", &variant)
        .unwrap();
    let webgl2 = Compiler::new(library(), Device::webgl2(), &own(&shaders))
        .unwrap()
        .compile("reads.wgsl", &variant)
        .unwrap();

    assert_ne!(native, webgl2);
}

/// What WebGL2 is given is WGSL that reads back, its entry point by its name, and no other name a
/// developer wrote in it: the game's, the library's, nor where they came from.
#[test]
fn a_webgl2_variant_is_wgsl_with_no_name_of_the_source_s() {
    let shaders = folder("webgl2-names", &[("glow.wgsl", GLOW), ("rim.wgsl", RIM)]);
    let library = [library()];
    let mut compiler = Compiler::new(library, Device::webgl2(), &own(&shaders)).unwrap();
    let variant = Variant::parse("WARM").unwrap().for_target(Target::WebGl2).remove(0);

    let text = String::from_utf8(compiler.compile("glow.wgsl", &variant).unwrap()).unwrap();
    let module = naga::front::wgsl::parse_str(&text).unwrap();

    assert_eq!(module.entry_points.len(), 1);
    assert_eq!(module.entry_points[0].name, "fragment");
    for name in ["secret_tint", "rim_light", "lit(", "abyss_test", "glow.wgsl"] {
        assert!(!text.contains(name), "`{name}` is in what WebGL2 is given:\n{text}");
    }
}

/// A compiled variant is given to a pipeline as what it is: SPIR-V by the number it starts with,
/// and WGSL otherwise.
#[test]
fn a_compiled_variant_is_read_as_what_it_is() {
    let shaders = folder("either", &[("glow.wgsl", GLOW), ("rim.wgsl", RIM)]);
    let spirv =
        compiler(&shaders, LIBRARY).compile("glow.wgsl", &Variant::parse("").unwrap()).unwrap();

    let native = compiled_shader(spirv, "glow.wgsl#compiled/1".into());
    let web =
        compiled_shader(b"@fragment fn fragment() {}".to_vec(), "glow.wgsl#compiled/2".into());

    assert!(matches!(native.source, bevy_shader::Source::SpirV(_)));
    assert!(matches!(web.source, bevy_shader::Source::Wgsl(_)));
}

/// Bevy's shadows' module asks thrice whether a light's shadow is soft, as WebGL2 looks for to take
/// soft shadows out; taken out, it asks no more, and no other module is touched. Fails when Bevy asks
/// some other way, which would bring a browser's seconds back. The module is read where Cargo unpacks
/// the bevy_pbr the lock file names, as a world without a renderer holds no shaders of Bevy's.
#[test]
fn webgl2_s_shadows_are_never_soft() {
    let lock = include_str!("../../../../../Cargo.lock");
    let version = lock
        .split("[[package]]")
        .find(|package| package.contains("name = \"bevy_pbr\""))
        .and_then(|package| package.lines().find_map(|line| line.strip_prefix("version = \"")))
        .map(|version| version.trim_end_matches('"'))
        .expect("bevy_pbr in the lock file");
    let cargo = std::env::var_os("CARGO_HOME").map(PathBuf::from).unwrap_or_else(|| {
        PathBuf::from(std::env::var_os("USERPROFILE").or_else(|| std::env::var_os("HOME")).unwrap())
            .join(".cargo")
    });
    let path = std::fs::read_dir(cargo.join("registry").join("src"))
        .expect("Cargo's registry")
        .filter_map(Result::ok)
        .map(|index| {
            index.path().join(format!("bevy_pbr-{version}")).join("src/render/shadows.wesl")
        })
        .find(|path| path.exists())
        .expect("bevy_pbr's source in Cargo's registry");
    let text = std::fs::read_to_string(&path).unwrap();
    let bevy = bevy_shader::Source::Wesl(text.clone().into());

    assert_eq!(
        text.matches(SOFT_SHADOW_BRANCH).count(),
        3,
        "Bevy asks so thrice in {}",
        path.display()
    );
    let hard = without_soft_shadows("bevy_pbr::render::shadows", &bevy).unwrap();
    assert!(!hard.contains("soft_shadow_size > 0.0"), "{hard}");
    assert_eq!(hard.matches("if (false) {").count(), text.matches("if (false) {").count() + 3);
    assert!(without_soft_shadows("bevy_pbr::shadow_sampling", &bevy).is_none());
}
