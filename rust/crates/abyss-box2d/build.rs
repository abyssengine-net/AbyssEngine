//! Box2D's C, compiled with the platform's C compiler as `cc` finds it - MSVC's on Windows, which no
//! shell has on its path - and linked into a shared library of its own: `box2d.dll` with MSVC's
//! linker, `libbox2d.so` and `libbox2d.dylib` with the compiler. `box2d_EXPORTS` is what Box2D's
//! own build defines for one (see box2d/include/box2d/base.h): exported from a DLL, visible from a
//! shared object. Without the engine's debug, as cargo's profile says, with `NDEBUG`, so Box2D's
//! assertions are only in a debug build.
//!
//! Floats are precise, never contracted into fused multiply-adds (`/fp:precise`,
//! `-ffp-contract=off`), so the same steps give the same bodies on every processor, which Box2D's
//! solver is written for (its own trigonometry, the same SIMD width on SSE2, NEON and wasm): Clang
//! contracts by default on ARM64, where a release build of Box2D otherwise has over a thousand
//! fused multiply-adds, and x86-64 builds, with no FMA, have none. A networked game's player then
//! predicts what its server computes, whatever either runs on.
//!
//! **Dependencies**: on Windows, MSVC's C runtime linked statically (`/MT`), so a player needs no
//! redistributable: vcruntime140.dll is not part of Windows. Elsewhere the system's C library.
//!
//! The library goes beside cargo's own output for the profile, `target/release/box2d.dll`, where
//! the build that fills the Physics 2D package takes it from.

use std::path::{Path, PathBuf};

fn main() {
    let manifest = PathBuf::from(
        std::env::var_os("CARGO_MANIFEST_DIR").expect("cargo says where the crate is"),
    );
    let out =
        PathBuf::from(std::env::var_os("OUT_DIR").expect("cargo says where a build script writes"));
    let target = std::env::var("TARGET").expect("cargo says the target");
    let box2d = manifest.join("box2d");

    let mut sources: Vec<PathBuf> = std::fs::read_dir(box2d.join("src"))
        .expect("Box2D's sources are in box2d/src")
        .map(|entry| entry.expect("a file of box2d/src").path())
        .filter(|path| path.extension().is_some_and(|extension| extension == "c"))
        .collect();
    sources.sort();

    // And the engine's own entry points into it, which fill Box2D's definitions from its defaults so the
    // package's C# never mirrors one; see shim/abyss_box2d.c.
    sources.push(manifest.join("shim").join("abyss_box2d.c"));

    let mut build = cc::Build::new();
    build
        .files(&sources)
        .include(box2d.join("include"))
        .define("box2d_EXPORTS", None)
        .static_crt(true)
        .warnings(false);
    // C17 with the compiler's extensions, as Box2D's own build asks (its src/CMakeLists.txt,
    // C_EXTENSIONS YES): GCC's and Clang's gnu17, without which glibc's time.h hides the POSIX
    // clock timer.c reads on Linux. MSVC has no such mode.
    build.std(if target.contains("msvc") { "c17" } else { "gnu17" });
    build.flag(if target.contains("msvc") { "/fp:precise" } else { "-ffp-contract=off" });
    if std::env::var("DEBUG").as_deref() != Ok("true") {
        build.define("NDEBUG", None);
    }

    // On Linux, built to load with the oldest glibc and C++ library the engine runs with (glibc 2.34,
    // GCC 11's), whatever glibc and GCC build it: see abyss-core/native/glibc_floor.h.
    let floor = manifest.join("..").join("abyss-core").join("native").join("glibc_floor.h");
    if target.contains("linux-gnu") {
        build.flag("-include").flag(floor.to_str().expect("a path cargo gives is text"));
    }
    println!("cargo:rerun-if-changed={}", floor.display());

    // OUT_DIR is under target/<profile>/build: build/abyss-box2d-<hash>/out, or
    // build/abyss-box2d/<hash>/out as cargo 1.100 lays it out. The profile's folder holds `build`.
    let profile = out
        .ancestors()
        .find(|folder| folder.file_name().is_some_and(|name| name == "build"))
        .and_then(Path::parent)
        .expect("OUT_DIR is under cargo's output for the profile");

    println!("cargo:rerun-if-changed=box2d");
    println!("cargo:rerun-if-changed=shim");
    println!("cargo:rerun-if-changed=build.rs");

    // For a game in a browser (`wasm32-wasip1`, with the WASI SDK's clang as cargo's C compiler for
    // it), a static library, `libbox2d.a`, which a game's build links into its module with its C#:
    // a page loads no library of its own. And so on Android (`aarch64-linux-android` and
    // `x86_64-linux-android`, with the NDK's clang), linked into the game's libmain.so with its C#;
    // and on iOS (`aarch64-apple-ios` and `aarch64-apple-ios-sim`, with Xcode's clang), linked into
    // the game's executable, as an iOS app loads no library but the system's.
    if target.starts_with("wasm32") || target.contains("android") || target.contains("apple-ios") {
        build.cargo_metadata(false).compile("box2d");
        copy(&out.join("libbox2d.a"), &profile.join("libbox2d.a"));
        return;
    }

    let objects = build.compile_intermediates();
    let name = library_name(&target);
    let library = out.join(name);

    let compiler = build.get_compiler();
    let mut link = if compiler.is_like_msvc() {
        let mut link = cc::windows_registry::find(&target, "link.exe")
            .expect("MSVC's link.exe, beside the compiler cc found");
        link.arg("/NOLOGO").arg("/DLL").arg(format!("/OUT:{}", library.display())).args(&objects);
        link
    } else {
        let mut link = compiler.to_command();
        link.args(&objects).arg("-o").arg(&library);
        if target.contains("apple") {
            link.arg("-dynamiclib").arg("-install_name").arg(format!("@rpath/{name}"));
        } else {
            link.arg("-shared").arg("-lm");
        }
        link
    };

    let status = link.status().expect("the linker could be run");
    assert!(status.success(), "Box2D's library could not be linked: {link:?}");

    copy(&library, &profile.join(name));
}

/// What each platform calls Box2D's shared library, as .NET looks for one named `box2d`.
fn library_name(target: &str) -> &'static str {
    if target.contains("windows") {
        "box2d.dll"
    } else if target.contains("apple") {
        "libbox2d.dylib"
    } else {
        "libbox2d.so"
    }
}

fn copy(from: &Path, to: &Path) {
    std::fs::copy(from, to).unwrap_or_else(|error| {
        panic!("{} could not be copied to {}: {error}", from.display(), to.display())
    });
}
