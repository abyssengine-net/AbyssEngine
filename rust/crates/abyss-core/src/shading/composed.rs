//! The engine's own WESL shaders composed as Bevy's shader cache composes one, for its tests: a
//! module named by its package and path, the modules it imports beside it - the engine's own, or
//! stand-ins declaring what it reads of Bevy's - `flags` on and every other off, and numbers read
//! as `constants::` (bevy_shader 0.20.1, `src/shader_cache.rs:219-300`).

use std::borrow::Cow;

/// A module of a package, as WESL names one: `module("bevy_render", &["view"])`.
pub(crate) fn module(package: &str, path: &[&str]) -> wesl::syntax::ModulePath {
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
    ) -> Result<Cow<'a, str>, wesl::error::ResolveError> {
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

/// `main`, among `modules`, composed into the WGSL Bevy hands the GPU: `flags` on, every other off,
/// and the numbers `constants` holds - `const NAME = 3u;` lines - read as `constants::NAME`. Panics,
/// saying where, where it does not compose.
pub(crate) fn composed(
    main: &wesl::syntax::ModulePath,
    modules: &[(wesl::syntax::ModulePath, &str)],
    flags: &[&str],
    constants: &str,
) -> String {
    let mut resolver = wesl::resolver::VirtualResolver::new();
    for (path, source) in modules {
        resolver.add_module(path.clone(), (*source).into());
    }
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
    wesl::compile(main, &options, &ByPackage(resolver))
        .unwrap_or_else(|error| panic!("{main} {flags:?}: {error}"))
        .to_string()
}

/// Parses and validates `source` as the GPU's WGSL, saying where it fails, and returns its entry
/// points' names.
pub(crate) fn valid(source: &str, label: &str) -> Vec<String> {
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
