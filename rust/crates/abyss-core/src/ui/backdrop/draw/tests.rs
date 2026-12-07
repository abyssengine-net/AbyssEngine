//! Which picture of a camera's chain an element's blur reads, and how many pictures a chain holds.

use super::*;

/// No blur reads the camera's own picture; up to the first half's spread, a mix of it and the
/// first half; past it, one picture more each time the spread doubles.
#[test]
fn a_blur_reads_the_picture_its_spread_falls_in() {
    assert_eq!(level(0.0), 0.0);
    assert_eq!(level(0.75), 0.5);
    assert_eq!(level(1.5), 1.0);
    assert!((level(3.0) - 2.0).abs() < 1e-6);
    assert!((level(12.0) - 4.0).abs() < 1e-6);
    assert!((level(96.0) - 7.0).abs() < 1e-6);
    assert_eq!(level(-4.0), 0.0, "no blur below none");
    let mut before = level(0.0);
    for tenth in 1..1000 {
        let now = level(tenth as f32 * 0.1);
        assert!(now > before, "more blur reads further down the chain, with no jump back");
        before = now;
    }
}

/// A chain holds the picture past the one a blur reads, so it can mix the two; the copy alone for
/// none, and no more than [`LEVELS`].
#[test]
fn a_chain_holds_one_past_what_its_blur_reads() {
    assert_eq!(needed(0.0), 1, "the copy alone, for a filter with no blur");
    assert_eq!(needed(0.5), 2);
    assert_eq!(needed(1.0), 2);
    assert_eq!(needed(4.2), 6);
    assert_eq!(needed(40.0), LEVELS);
}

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

/// Both shaders are valid WGSL as Bevy's pipelines compile them, the glass's import of the
/// interface's rounded box resolved to the engine's own, with the entry points the pipelines name.
#[test]
fn the_backdrop_shaders_are_valid() {
    let chain = valid(include_str!("../chain.wesl"), "chain.wesl");
    assert_eq!(chain, ["over", "copy", "halve"]);

    let mut resolver = wesl::resolver::VirtualResolver::new();
    resolver.add_module(
        module("abyss_core", &["backdrop_glass"]),
        include_str!("../glass.wesl").into(),
    );
    resolver.add_module(
        module("bevy_ui_render", &["ui"]),
        include_str!("../../shaders/ui.wesl").into(),
    );
    resolver.add_module(
        module("bevy_render", &["view"]),
        "struct View { clip_from_world: mat4x4<f32> }".into(),
    );
    resolver.add_module(module("bevy_render", &["globals"]), "struct Globals { time: f32 }".into());
    let options = wesl::CompileOptions {
        imports: true,
        condcomp: true,
        visibility: false,
        ..Default::default()
    };
    let glass =
        wesl::compile(&module("abyss_core", &["backdrop_glass"]), &options, &ByPackage(resolver))
            .unwrap_or_else(|error| panic!("glass.wesl: {error}"))
            .to_string();
    assert_eq!(valid(&glass, "glass.wesl"), ["glass_vertex", "glass_fragment"]);
}

/// A chain stops halving before a half would be smaller than two pixels either way.
#[test]
fn a_chain_halves_while_a_half_is_two_pixels_across() {
    assert_eq!(fits(1920, 1080), LEVELS);
    assert_eq!(fits(8, 8), 3, "8, then 4, then 2");
    assert_eq!(fits(64, 3), 1, "a half of 3 pixels down would be 1");
    assert_eq!(fits(1, 1), 1);
}
