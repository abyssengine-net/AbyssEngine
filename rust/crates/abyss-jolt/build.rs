//! Jolt Physics' C++, compiled with the platform's C++ compiler as `cc` finds it - MSVC's on
//! Windows, which no shell has on its path - with the engine's entry points into it
//! (shim/abyss_jolt.cpp), and linked into a shared library of its own: `jolt.dll` with MSVC's
//! linker, `libjolt.so` and `libjolt.dylib` with the compiler.
//!
//! **Which of Jolt's files** are those its own build always compiles: the first list of
//! `jolt/Jolt/Jolt.cmake`, read here, so an update of Jolt brings its own list. What that file
//! adds only when asked - GPU compute on DirectX 12, Vulkan or Metal, and its shaders, and the
//! object streams that save a scene - is left out.
//!
//! **As Jolt's own build makes it**, with the options the package picks (see Jolt.cmake and
//! Build/CMakeLists.txt of 5.6.0):
//! - `JPH_CROSS_PLATFORM_DETERMINISTIC`: the same steps give the same bodies on every platform,
//!   compiler and processor, at about 8% of its speed as Jolt measures it. Its floats are then
//!   precise, never contracted into fused multiply-adds (`/fp:precise`, `-ffp-contract=off`).
//! - On x86-64, SSE 4.2 and no more (`JPH_USE_SSE4_1`, `JPH_USE_SSE4_2`, `-msse4.2 -mpopcnt`):
//!   what every processor a supported Windows runs on has, where AVX2 would refuse to start on
//!   some older ones. ARM64 needs nothing said.
//! - No RTTI (`/GR-`, `-fno-rtti`), as Jolt's build has by default; it has its own.
//! - Jolt's assertions on in a debug build, which the shim reports rather than breaking on, and
//!   off with `NDEBUG` in a release one.
//!
//! **What it depends on**: on Windows, MSVC's C++ runtime linked in (`/MT`), so a player needs no
//! redistributable of it; on Linux, the system's libstdc++ and GCC's runtime, which every Linux with a
//! desktop has: of GCC 11's at the newest (`__throw_bad_array_new_length`). Linked in, their copies
//! asked for glibc 2.38 (C23's `strtoul`, from libstdc++'s random device, which its exceptions'
//! strings bring) and 2.35 (`_dl_find_object`, GCC's unwinder). Only the shim's entry points are
//! exported: Jolt's own C++ is hidden.
//!
//! The library goes beside cargo's own output for the profile, `target/release/jolt.dll`, where
//! the build that fills the Physics 3D package takes it from.
//!
//! **For a game in a browser** (`wasm32-wasip1`, with the WASI SDK's clang as cargo's C++ compiler
//! for it), a static library, `libjolt.a`, which a game's build links into its module with its C#:
//! a page loads no library of its own. WebAssembly against WASI's C library, as the game's C# is;
//! Jolt knows WebAssembly only under Emscripten (`Jolt/Core/Core.h:95-96`), so it is told
//! (`JPH_PLATFORM_WASM`), and then starts no threads for its jobs, which run on the game's one
//! (`Jolt/Core/JobSystemThreadPool.cpp:40`); with no exceptions, and the semaphores WASI's C library
//! declares and does not define (`shim/wasi_semaphore.cpp`).
//!
//! **On Android** (`aarch64-linux-android` and `x86_64-linux-android`, with the NDK's clang as
//! cargo's C++ compiler for each), a static library too, linked into the game's libmain.so with its
//! C# and the NDK's C++ library.
//!
//! **On iOS** (`aarch64-apple-ios` and `aarch64-apple-ios-sim`, with Xcode's clang), a static library
//! too, linked into the game's executable with its C# and the system's C++ library, as an iOS app
//! loads no library but the system's (`dotnet/build/Abyss.IOS.targets`).

use std::path::{Path, PathBuf};

fn main() {
    let manifest = PathBuf::from(
        std::env::var_os("CARGO_MANIFEST_DIR").expect("cargo says where the crate is"),
    );
    let out =
        PathBuf::from(std::env::var_os("OUT_DIR").expect("cargo says where a build script writes"));
    let target = std::env::var("TARGET").expect("cargo says the target");
    let jolt = manifest.join("jolt");

    let mut sources = always_compiled(&jolt.join("Jolt"));
    sources.push(manifest.join("shim").join("abyss_jolt.cpp"));

    let x86_64 = target.starts_with("x86_64");
    let wasm = target.starts_with("wasm32");
    let mut build = cc::Build::new();
    build
        .cpp(true)
        .files(&sources)
        .include(&jolt)
        .std("c++17")
        .static_crt(true)
        .define("JPH_CROSS_PLATFORM_DETERMINISTIC", None)
        .warnings(false);
    if x86_64 {
        build.define("JPH_USE_SSE4_1", None).define("JPH_USE_SSE4_2", None);
    }
    if wasm {
        // No exceptions, as WASI's C++ library is built with none; and the semaphores its C library
        // declares and does not define (shim/wasi_semaphore.cpp).
        build
            .define("JPH_PLATFORM_WASM", None)
            .flag("-fno-exceptions")
            .file(manifest.join("shim").join("wasi_semaphore.cpp"));
    }

    if std::env::var("DEBUG").as_deref() == Ok("true") {
        build.define("JPH_ENABLE_ASSERTS", None);
    } else {
        build.define("NDEBUG", None);
    }

    let compiler = build.get_compiler();
    if compiler.is_like_msvc() {
        build.flag("/Zc:__cplusplus").flag("/fp:precise").flag("/fp:except-").flag("/GR-");
    } else {
        build
            .flag("-ffp-contract=off")
            .flag("-fno-rtti")
            .flag("-fvisibility=hidden")
            .flag("-fvisibility-inlines-hidden");
        if !wasm {
            build.flag("-pthread").pic(true);
        }
        if x86_64 {
            build.flag("-msse4.2").flag("-mpopcnt").flag("-mfpmath=sse");
        }
    }

    // On Linux, built to load with the oldest glibc and C++ library the engine runs with (glibc 2.34,
    // GCC 11's), whatever glibc and GCC build it: see abyss-core/native/glibc_floor.h.
    let floor = manifest.join("..").join("abyss-core").join("native").join("glibc_floor.h");
    if target.contains("linux-gnu") {
        build.flag("-include").flag(floor.to_str().expect("a path cargo gives is text"));
    }
    println!("cargo:rerun-if-changed={}", floor.display());

    // OUT_DIR is under target/<profile>/build: build/abyss-jolt-<hash>/out, or
    // build/abyss-jolt/<hash>/out as cargo 1.100 lays it out. The profile's folder holds `build`.
    let profile = out
        .ancestors()
        .find(|folder| folder.file_name().is_some_and(|name| name == "build"))
        .and_then(Path::parent)
        .expect("OUT_DIR is under cargo's output for the profile");

    println!("cargo:rerun-if-changed=jolt");
    println!("cargo:rerun-if-changed=shim");
    println!("cargo:rerun-if-changed=build.rs");

    if wasm || target.contains("android") || target.contains("apple-ios") {
        build.cargo_metadata(false).compile("jolt");
        copy(&out.join("libjolt.a"), &profile.join("libjolt.a"));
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
        link.args(&objects).arg("-o").arg(&library).arg("-pthread");
        if target.contains("apple") {
            link.arg("-dynamiclib").arg("-install_name").arg(format!("@rpath/{name}"));
        } else {
            link.arg("-shared").arg("-lm");
        }
        link
    };

    let status = link.status().expect("the linker could be run");
    assert!(status.success(), "Jolt's library could not be linked: {link:?}");

    copy(&library, &profile.join(name));
}

/// The C++ files of Jolt's first list in `Jolt.cmake`, `JOLT_PHYSICS_SRC_FILES` as it is first set:
/// what its build compiles whatever it is asked.
fn always_compiled(root: &Path) -> Vec<PathBuf> {
    let listing = std::fs::read_to_string(root.join("Jolt.cmake"))
        .expect("Jolt's own build, Jolt/Jolt.cmake");
    let mut lines = listing.lines().skip_while(|line| line.trim() != "set(JOLT_PHYSICS_SRC_FILES");
    assert!(lines.next().is_some(), "Jolt.cmake sets JOLT_PHYSICS_SRC_FILES");
    let sources: Vec<PathBuf> = lines
        .map(str::trim)
        .take_while(|line| *line != ")")
        .filter_map(|line| line.strip_prefix("${JOLT_PHYSICS_ROOT}/"))
        .filter(|file| file.ends_with(".cpp"))
        .map(|file| root.join(file))
        .collect();
    assert!(sources.len() > 100, "Jolt.cmake's first list names {} C++ files", sources.len());
    sources
}

/// What each platform calls Jolt's shared library, as .NET looks for one named `jolt`.
fn library_name(target: &str) -> &'static str {
    if target.contains("windows") {
        "jolt.dll"
    } else if target.contains("apple") {
        "libjolt.dylib"
    } else {
        "libjolt.so"
    }
}

fn copy(from: &Path, to: &Path) {
    std::fs::copy(from, to).unwrap_or_else(|error| {
        panic!("{} could not be copied to {}: {error}", from.display(), to.display())
    });
}
