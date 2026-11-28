//! astcenc's C++ and the engine's shim into it, compiled with the platform's C++ compiler as `cc`
//! finds it - MSVC's on Windows - into a static library cargo links into whatever depends on this
//! crate, the editor's library, with the C++ runtime it needs.
//!
//! **The instructions astcenc is built for** are the ones its own build names for each processor
//! (astcenc/Source/cmake_core.cmake, `ASTCENC_ISA_SIMD`): on x86-64 SSE 4.1 and POPCNT, its `sse4.1`
//! build, which every x86-64 processor of the last fifteen years has and Windows 11 requires; on
//! 64-bit ARM NEON, which every one has; on anything else none, its portable `none` build. Not its
//! `avx2` build, which a processor without AVX2 could not run at all.
//!
//! **Always optimized**, as cargo's release profile would: unoptimized, astcenc takes many times as
//! long, and an editor built for debugging imports textures as one built for release does.

use std::path::PathBuf;

fn main() {
    let manifest = PathBuf::from(
        std::env::var_os("CARGO_MANIFEST_DIR").expect("cargo says where the crate is"),
    );
    let architecture =
        std::env::var("CARGO_CFG_TARGET_ARCH").expect("cargo says the target's architecture");
    let target = std::env::var("TARGET").expect("cargo says the target");
    let source = manifest.join("astcenc").join("Source");

    let mut sources: Vec<PathBuf> = std::fs::read_dir(&source)
        .expect("astcenc's sources are in astcenc/Source")
        .map(|entry| entry.expect("a file of astcenc/Source").path())
        .filter(|path| path.extension().is_some_and(|extension| extension == "cpp"))
        .collect();
    sources.sort();
    sources.push(manifest.join("shim").join("abyss_astcenc.cpp"));

    let mut build = cc::Build::new();
    build.cpp(true).std("c++14").files(&sources).include(&source).opt_level(2).warnings(false);

    // What astcenc's own build defines and asks of MSVC (cmake_core.cmake, astcenc_set_properties).
    if build.get_compiler().is_like_msvc() {
        build.flag("/EHsc").define("_CRT_SECURE_NO_WARNINGS", None);
    }

    let (neon, sse, popcnt) = match architecture.as_str() {
        "x86_64" => ("0", "41", "1"),
        "aarch64" => ("1", "0", "0"),
        _ => ("0", "0", "0"),
    };
    build
        .define("ASTCENC_NEON", neon)
        .define("ASTCENC_SVE", "0")
        .define("ASTCENC_SSE", sse)
        .define("ASTCENC_AVX", "0")
        .define("ASTCENC_POPCNT", popcnt)
        .define("ASTCENC_F16C", "0")
        .define("ASTCENC_X86_GATHERS", "0");
    if architecture == "x86_64" && !build.get_compiler().is_like_msvc() {
        build.flag("-msse4.1").flag("-mpopcnt");
    }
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

    println!("cargo:rerun-if-changed=astcenc");
    println!("cargo:rerun-if-changed=shim");
    println!("cargo:rerun-if-changed=build.rs");

    build.compile("abyss_astcenc");
}
