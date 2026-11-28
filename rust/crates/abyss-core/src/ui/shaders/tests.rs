use super::*;

/// A module of a package, as WESL names one.
fn module(package: &str, path: &[&str]) -> wesl::syntax::ModulePath {
    wesl::syntax::ModulePath::new(
        wesl::syntax::PathOrigin::Package(package.to_owned()),
        path.iter().map(|part| (*part).to_owned()).collect(),
    )
}

/// Modules by their package's name alone, as Bevy's shader cache finds them: WESL names a package
/// imported from inside another by both, `bevy_ui_render/bevy_render` (bevy_shader 0.20.1,
/// `src/shader_cache.rs:509-522`).
struct ByPackage<'a>(wesl::resolver::VirtualResolver<'a>);

impl wesl::Resolver for ByPackage<'_> {
    fn resolve_source<'a>(
        &'a self,
        path: &wesl::syntax::ModulePath,
    ) -> Result<std::borrow::Cow<'a, str>, wesl::error::ResolveError> {
        self.0.resolve_source(&self.canonical_path(path))
    }

    fn canonical_path(&self, path: &wesl::syntax::ModulePath) -> wesl::syntax::ModulePath {
        match &path.origin {
            wesl::syntax::PathOrigin::Package(package) if package.contains('/') => module(
                package.rsplit('/').next().unwrap_or(package),
                &path.components.iter().map(String::as_str).collect::<Vec<_>>(),
            ),
            _ => path.clone(),
        }
    }
}

/// One of the engine's interface shaders, `name`, composed as Bevy's shader cache composes it
/// (bevy_shader 0.20.1, `src/shader_cache.rs:219-300`): `flags` on and every other off, the
/// numbers `constants` holds read as `constants::`, its imports of the other replaced shader
/// resolved to the engine's, and of Bevy's own to stand-ins that declare what it reads of them.
fn composed(name: &str, flags: &[&str], constants: &str) -> String {
    let mut resolver = wesl::resolver::VirtualResolver::new();
    resolver.add_module(module("bevy_ui_render", &["ui"]), REPLACED[0].1.into());
    resolver.add_module(module("bevy_ui_render", &["box_shadow"]), REPLACED[1].1.into());
    resolver.add_module(
        module("bevy_render", &["view"]),
        "struct View { clip_from_world: mat4x4<f32> }".into(),
    );
    resolver.add_module(module("bevy_render", &["globals"]), "struct Globals { time: f32 }".into());
    resolver.add_module(module("constants", &[]), constants.to_owned().into());
    let mut options = wesl::CompileOptions {
        imports: true,
        condcomp: true,
        visibility: false,
        ..Default::default()
    };
    for flag in flags {
        options.features.flags.insert((*flag).to_owned(), true.into());
    }
    wesl::compile(&module("bevy_ui_render", &[name]), &options, &ByPackage(resolver))
        .unwrap_or_else(|error| panic!("{name} {flags:?}: {error}"))
        .to_string()
}

/// Parses and validates `source`, saying where it fails, and returns its entry points' names.
fn valid(source: &str, label: &str) -> Vec<String> {
    let module = naga::front::wgsl::parse_str(source)
        .unwrap_or_else(|error| panic!("{label}: {}", error.emit_to_string(source)));
    naga::valid::Validator::new(
        naga::valid::ValidationFlags::all(),
        naga::valid::Capabilities::empty(),
    )
    .validate(&module)
    .unwrap_or_else(|error| panic!("{label}: {error:?}"));
    module.entry_points.iter().map(|point| point.name.clone()).collect()
}

/// The engine's interface shaders compose and are valid WGSL as Bevy's pipelines compile them, with
/// and without anti-aliasing and at the sample counts a shadow is drawn with, with the vertex and
/// fragment entry points Bevy's pipelines name.
#[test]
fn the_engines_interface_shaders_are_valid() {
    for flags in [&[][..], &["ANTI_ALIAS"]] {
        let points = valid(&composed("ui", flags, ""), &format!("ui.wesl {flags:?}"));
        assert_eq!(points, ["vertex", "fragment"], "ui.wesl {flags:?}");
    }

    for samples in ["1", "4", "6"] {
        let source = composed("box_shadow", &[], &format!("const SHADOW_SAMPLES = {samples}u;\n"));
        let points = valid(&source, &format!("box_shadow.wesl {samples} samples"));
        assert_eq!(points, ["vertex", "fragment"], "box_shadow.wesl");
    }
}

/// Each replaces the shader of Bevy's it is written from, at the path Bevy loads it by, and so is
/// the module other shaders of Bevy's import; and keeps what they and Bevy's pipeline rely on: what
/// its gradient and box shadow shaders import from the interface's (bevy_ui_render 0.20.1,
/// `src/gradient.wesl:2-5`, `src/box_shadow.wesl:3-5`), and the shadow's sample count, a shader
/// def Bevy's pipeline sets.
#[test]
fn each_keeps_what_bevys_pipeline_relies_on() {
    let (ui_path, ui) = REPLACED[0];
    let (shadow_path, shadow) = REPLACED[1];
    assert_eq!(ui_path, "embedded://bevy_ui_render/ui.wesl");
    assert_eq!(shadow_path, "embedded://bevy_ui_render/box_shadow.wesl");
    for name in ["draw_uinode_background", "draw_uinode_border", "select_corner_radius"] {
        assert!(ui.contains(&format!("fn {name}(")), "{name} is kept");
    }
    assert!(shadow.contains("constants::SHADOW_SAMPLES"));
}

/// What Bevy's gradient shader imports from the interface's, `draw_uinode_background` and
/// `draw_uinode_border` (bevy_ui_render 0.20.1, `src/gradient.wesl:2-5`), works out the box inside
/// the border at each pixel, as Bevy's does: the gradient's own vertex shader makes no such box, so
/// a gradient under a border would fill beneath it. Read with its lines ended as Git checks it out
/// on Windows or anywhere else.
#[test]
fn what_other_shaders_import_insets_at_each_pixel() {
    let ui = REPLACED[0].1.replace("\r\n", "\n");
    for name in ["draw_uinode_background", "draw_uinode_border"] {
        let start = ui.find(&format!("fn {name}(")).unwrap_or_else(|| panic!("{name} is kept"));
        let body = &ui[start..];
        let body = &body[..body.find("\n}\n").expect("its end")];
        assert!(body.contains("sd_inset_rounded_box("), "{name} insets at each pixel");
    }
}

/// Bevy's shaders loaded, each is put in place of Bevy's by the same handle, once; and nothing more
/// is done, as the engine's are already there, frames after.
#[test]
fn bevys_shaders_are_replaced_once_loaded() {
    let app = replacing(true, |app, source| {
        REPLACED.iter().all(|(path, engine)| source(app, path).as_deref() == Some(*engine))
    });
    for (path, engine) in REPLACED {
        assert_eq!(source(&app, path).as_deref(), Some(engine), "{path}");
    }
}

/// With no renderer's world - no GPU - only the boxes' shader is put in place, which a game's
/// interface shaders import; the box shadows', which Bevy adds only with one, is not asked for.
#[test]
fn with_no_renderer_s_world_only_the_boxes_are_replaced() {
    let (boxes, boxes_engine) = REPLACED[0];
    let (shadows, shadows_engine) = REPLACED[1];
    let app = replacing(false, |app, source| source(app, boxes).as_deref() == Some(boxes_engine));

    assert_eq!(source(&app, boxes).as_deref(), Some(boxes_engine));
    assert_ne!(source(&app, shadows).as_deref(), Some(shadows_engine));
}

/// A shader's source as the app's assets hold it, at `path`.
fn source(app: &bevy_app::App, path: &str) -> Option<String> {
    let server = app.world().resource::<AssetServer>();
    let handle: Handle<Shader> = server.load(path.to_owned());
    app.world()
        .resource::<Assets<Shader>>()
        .get(&handle)
        .map(|shader| shader.source.as_str().to_owned())
}

/// An app with Bevy's shaders among its embedded assets and the engine's put in place, with a
/// renderer's world or none, run until `done` says so.
fn replacing(
    render_world: bool,
    done: impl Fn(&bevy_app::App, &dyn Fn(&bevy_app::App, &str) -> Option<String>) -> bool,
) -> bevy_app::App {
    let mut app = bevy_app::App::new();
    app.add_plugins((bevy_app::TaskPoolPlugin::default(), bevy_asset::AssetPlugin::default()));
    if render_world {
        app.insert_sub_app(bevy_render::RenderApp, bevy_app::SubApp::new());
    }
    {
        use bevy_asset::AssetApp;
        // What Bevy's renderer registers for shaders (bevy_render 0.19.1, `src/lib.rs:353-354`).
        app.init_asset::<Shader>().init_asset_loader::<bevy_shader::ShaderLoader>();
    }
    let embedded = app.world().resource::<bevy_asset::io::embedded::EmbeddedAssetRegistry>();
    for (path, _) in REPLACED {
        let path = path.trim_start_matches("embedded://");
        embedded.insert_asset(
            std::path::PathBuf::from(path),
            std::path::Path::new(path),
            "// Bevy's own\n@fragment fn fragment() -> @location(0) vec4<f32> { return vec4(1.0); }\n"
                .as_bytes(),
        );
    }
    install_rendering(&mut app);

    for _ in 0..200 {
        app.update();
        if done(&app, &source) {
            break;
        }
        std::thread::sleep(std::time::Duration::from_millis(5));
    }
    app
}
