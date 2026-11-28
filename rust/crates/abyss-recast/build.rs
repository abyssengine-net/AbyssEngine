//! Recast's, Detour's, DetourCrowd's and DetourTileCache's C++, compiled with the platform's
//! C++ compiler as `cc` finds it - MSVC's on Windows, which no shell has on its path - with the
//! engine's entry points into them (shim/abyss_recast.cpp), and linked into a shared library of its
//! own: `recast.dll` with MSVC's linker, `librecast.so` and `librecast.dylib` with the compiler.
//!
//! **Which files**: every C++ file of each part's `Source`, as its own CMake build compiles them
//! (`Recast/CMakeLists.txt` and its neighbors of 1.6.0, each a `file(GLOB SOURCES Source/*.cpp)`);
//! the demo and the debug drawing are left out.
//!
//! **No RTTI, and no exceptions where the compiler is told** (`/GR-`; `-fno-rtti -fno-exceptions`):
//! nothing in 1.6.0's sources throws, catches or asks a type, nor in the shim, where running out of
//! memory ends the program as Recast's own `new` would. Its assertions on in a debug build and off
//! with `NDEBUG` in a release one.
//!
//! **What it depends on**: on Windows, MSVC's C++ runtime linked in (`/MT`), so a player needs no
//! redistributable of it; on Linux, the system's libstdc++, which every Linux with a desktop has, and
//! which asks for no newer glibc than the shim's `new` does. Linked in, its copy asked for glibc 2.38
//! (C23's `strtoul`, from its random device, which its exceptions' strings bring). Only the shim's
//! entry points are exported: Recast's own C++ is hidden.
//!
//! The library goes beside cargo's own output for the profile, `target/release/recast.dll`, where
//! the build that fills the Navigation package takes it from.
//!
//! **For a game in a browser** (`wasm32-wasip1`, with the WASI SDK's clang as cargo's C++ compiler
//! for it), a static library, `librecast.a`, which a game's build links into its module with its
//! C#: a page loads no library of its own. Recast and Detour start no threads, so nothing more is
//! asked. **On Android** (`aarch64-linux-android` and `x86_64-linux-android`, with the NDK's
//! clang as cargo's C++ compiler for each), a static library too, linked into the game's libmain.so
//! with its C# and the NDK's C++ library. **On iOS** (`aarch64-apple-ios` and
//! `aarch64-apple-ios-sim`, with Xcode's clang), a static library too, linked into the game's
//! executable with its C# and the system's C++ library, as an iOS app loads no library but the
//! system's.

use std::path::{Path, PathBuf};

fn main() {
    let manifest = PathBuf::from(
        std::env::var_os("CARGO_MANIFEST_DIR").expect("cargo says where the crate is"),
    );
    let out =
        PathBuf::from(std::env::var_os("OUT_DIR").expect("cargo says where a build script writes"));
    let target = std::env::var("TARGET").expect("cargo says the target");
    let recast = manifest.join("recast");
    let parts = ["Recast", "Detour", "DetourCrowd", "DetourTileCache"];

    let mut sources: Vec<PathBuf> =
        parts.iter().flat_map(|part| cpp_files(&recast.join(part).join("Source"))).collect();
    sources.push(manifest.join("shim").join("abyss_recast.cpp"));

    let wasm = target.starts_with("wasm32");
    let mut build = cc::Build::new();
    build.cpp(true).files(&sources).std("c++17").static_crt(true).warnings(false);
    for part in parts {
        build.include(recast.join(part).join("Include"));
    }

    if std::env::var("DEBUG").as_deref() != Ok("true") {
        build.define("NDEBUG", None);
    }

    let compiler = build.get_compiler();
    if compiler.is_like_msvc() {
        build.flag("/GR-");
    } else {
        build
            .flag("-fno-rtti")
            .flag("-fno-exceptions")
            .flag("-fvisibility=hidden")
            .flag("-fvisibility-inlines-hidden");
        if !wasm {
            build.pic(true);
        }
    }

    // On Linux, built to load with the oldest glibc and C++ library the engine runs with (glibc 2.34,
    // GCC 11's), whatever glibc and GCC build it: see abyss-core/native/glibc_floor.h.
    let floor = manifest.join("..").join("abyss-core").join("native").join("glibc_floor.h");
    if target.contains("linux-gnu") {
        build.flag("-include").flag(floor.to_str().expect("a path cargo gives is text"));
    }
    println!("cargo:rerun-if-changed={}", floor.display());

    // OUT_DIR is under target/<profile>/build: build/abyss-recast-<hash>/out, or
    // build/abyss-recast/<hash>/out as cargo 1.100 lays it out. The profile's folder holds `build`.
    let profile = out
        .ancestors()
        .find(|folder| folder.file_name().is_some_and(|name| name == "build"))
        .and_then(Path::parent)
        .expect("OUT_DIR is under cargo's output for the profile");

    println!("cargo:rerun-if-changed=recast");
    println!("cargo:rerun-if-changed=shim");
    println!("cargo:rerun-if-changed=build.rs");

    if wasm || target.contains("android") || target.contains("apple-ios") {
        build.cargo_metadata(false).compile("recast");
        copy(&out.join("librecast.a"), &profile.join("librecast.a"));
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
    assert!(status.success(), "Recast's library could not be linked: {link:?}");

    copy(&library, &profile.join(name));
}

/// Every C++ file in a part's `Source`, as its CMake build globs them, in the order of their names.
fn cpp_files(folder: &Path) -> Vec<PathBuf> {
    let mut files: Vec<PathBuf> = std::fs::read_dir(folder)
        .unwrap_or_else(|error| panic!("{} could not be read: {error}", folder.display()))
        .filter_map(|entry| entry.ok().map(|entry| entry.path()))
        .filter(|path| path.extension().is_some_and(|extension| extension == "cpp"))
        .collect();
    files.sort();
    assert!(!files.is_empty(), "{} has no C++ files", folder.display());
    files
}

/// What each platform calls Recast's shared library, as .NET looks for one named `recast`.
fn library_name(target: &str) -> &'static str {
    if target.contains("windows") {
        "recast.dll"
    } else if target.contains("apple") {
        "librecast.dylib"
    } else {
        "librecast.so"
    }
}

fn copy(from: &Path, to: &Path) {
    std::fs::copy(from, to).unwrap_or_else(|error| {
        panic!("{} could not be copied to {}: {error}", from.display(), to.display())
    });
}
