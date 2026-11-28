//! Dear ImGui's C++ with cimgui's C entry points into it, compiled with the platform's C++ compiler
//! as `cc` finds it - MSVC's on Windows, which no shell has on its path - and linked into a shared
//! library of its own: `cimgui.dll` with MSVC's linker, `libcimgui.so` and `libcimgui.dylib` with the
//! compiler. The editor's binding calls it (dotnet/src/Abyss.DearImGui).
//!
//! **As cimgui's own build makes it** (cimgui's CMakeLists.txt at 1.91.6dock): cimgui.cpp and Dear
//! ImGui's five C++ files, its demo window's among them, which the binding names too; old names
//! left out (`IMGUI_DISABLE_OBSOLETE_FUNCTIONS`); cimgui's config read (`IMGUI_USER_CONFIG`), which
//! keeps Dear ImGui's assertions on in every build by undefining `NDEBUG`; and on Windows, the input
//! method's library, `imm32`, which Dear ImGui calls for where a character being composed is drawn.
//! Optimized even in a debug build (rust/Cargo.toml), as the prebuilt library always was.
//!
//! **What it depends on**: on Windows, MSVC's C++ runtime linked in (`/MT`), so the editor needs no
//! redistributable of it. Elsewhere none of the C++ library's: compiled with no exceptions, no RTTI
//! and no locks around a function's statics, none of which Dear ImGui throws or asks for, it calls
//! nothing of it, and so none of GCC's unwinder or libstdc++ is linked in, whose copies ask for a
//! newer glibc than Dear ImGui does (`_dl_find_object`, 2.35; `__libc_single_threaded`, 2.32; C23's
//! `strtoul`, 2.38). Only cimgui's entry points are exported, as `CIMGUI_API` marks them
//! (cimgui/cimgui.h:10-22): Dear ImGui's own C++ is hidden.
//!
//! **On Linux**, with glibc's `scanf` and `strtol` bound to their C99 versions and `fmodf` to its
//! first (abyss-core/native/glibc_floor.h), so the library loads with glibc older than the one it was
//! built with: the versions glibc 2.38 and later bind them to otherwise are the newest it would ask
//! for.
//!
//! The library goes beside cargo's own output for the profile, `target/release/cimgui.dll`, where the
//! binding's build takes it from.
//!
//! **And a library of the struct layouts** this compiler gives, `cimgui_layout`, from the table the
//! binding's generator writes (layout/layout.cpp), which the binding's tests compare its own with
//! (dotnet/tests/Abyss.DearImGui.Tests); built as the library is, with nothing of Dear ImGui's code
//! in it but its headers, and never shipped.

use std::path::{Path, PathBuf};

fn main() {
    let manifest = PathBuf::from(
        std::env::var_os("CARGO_MANIFEST_DIR").expect("cargo says where the crate is"),
    );
    let out =
        PathBuf::from(std::env::var_os("OUT_DIR").expect("cargo says where a build script writes"));
    let target = std::env::var("TARGET").expect("cargo says the target");
    let cimgui = manifest.join("cimgui");
    let imgui = cimgui.join("imgui");

    let mut build = configured(&manifest, &target);
    build.file(cimgui.join("cimgui.cpp")).files(
        ["imgui.cpp", "imgui_draw.cpp", "imgui_demo.cpp", "imgui_tables.cpp", "imgui_widgets.cpp"]
            .map(|file| imgui.join(file)),
    );

    // OUT_DIR is under target/<profile>/build: build/abyss-imgui-<hash>/out, or
    // build/abyss-imgui/<hash>/out as cargo 1.100 lays it out. The profile's folder holds `build`.
    let profile = out
        .ancestors()
        .find(|folder| folder.file_name().is_some_and(|name| name == "build"))
        .and_then(Path::parent)
        .expect("OUT_DIR is under cargo's output for the profile");

    println!("cargo:rerun-if-changed=cimgui");
    println!("cargo:rerun-if-changed=layout");
    println!("cargo:rerun-if-changed=build.rs");

    let objects = build.compile_intermediates();
    let name = library_name(&target, "cimgui");
    let library = out.join(&name);
    link(&build, &target, &objects, &library, &name, &["imm32.lib"]);
    copy(&library, &profile.join(&name));

    let mut layouts = configured(&manifest, &target);
    layouts.file(manifest.join("layout").join("layout.cpp"));
    let objects = layouts.compile_intermediates();
    let name = library_name(&target, "cimgui_layout");
    let library = out.join(&name);
    link(&layouts, &target, &objects, &library, &name, &[]);
    copy(&library, &profile.join(&name));
}

/// The compiler as both libraries are built with it: Dear ImGui's headers and cimgui's, and the
/// settings that change what they declare.
fn configured(manifest: &Path, target: &str) -> cc::Build {
    let cimgui = manifest.join("cimgui");
    let mut build = cc::Build::new();
    build
        .cpp(true)
        .include(cimgui.join("imgui"))
        .include(&cimgui)
        .std("c++17")
        .static_crt(true)
        .define("IMGUI_DISABLE_OBSOLETE_FUNCTIONS", "1")
        .define("IMGUI_USER_CONFIG", "\"cimconfig.h\"")
        .warnings(false);

    if !build.get_compiler().is_like_msvc() {
        build
            .flag("-fvisibility=hidden")
            .flag("-fvisibility-inlines-hidden")
            .flag("-fno-exceptions")
            .flag("-fno-rtti")
            .flag("-fno-threadsafe-statics")
            .pic(true);
    }
    // On Linux, built to load with the oldest glibc the engine runs with: see
    // abyss-core/native/glibc_floor.h.
    let floor = manifest.join("..").join("abyss-core").join("native").join("glibc_floor.h");
    if target.contains("linux-gnu") {
        build.flag("-include").flag(floor.to_str().expect("a path cargo gives is text"));
    }
    println!("cargo:rerun-if-changed={}", floor.display());

    build
}

/// Links `objects` into the shared library `library`, named `name` on disk, with the Windows
/// libraries `windows` besides the C runtime.
fn link(
    build: &cc::Build,
    target: &str,
    objects: &[PathBuf],
    library: &Path,
    name: &str,
    windows: &[&str],
) {
    let compiler = build.get_compiler();
    let mut link = if compiler.is_like_msvc() {
        let mut link = cc::windows_registry::find(target, "link.exe")
            .expect("MSVC's link.exe, beside the compiler cc found");
        link.arg("/NOLOGO")
            .arg("/DLL")
            .arg(format!("/OUT:{}", library.display()))
            .args(objects)
            .args(windows);
        link
    } else {
        let mut link = compiler.to_command();
        link.args(objects).arg("-o").arg(library);
        if target.contains("apple") {
            link.arg("-dynamiclib").arg("-install_name").arg(format!("@rpath/{name}"));
        } else {
            link.arg("-shared").arg("-static-libstdc++").arg("-static-libgcc").arg("-lm");
        }
        link
    };

    let status = link.status().expect("the linker could be run");
    assert!(status.success(), "{name} could not be linked: {link:?}");
}

/// What each platform calls the shared library `stem`, as .NET looks for one named so.
fn library_name(target: &str, stem: &str) -> String {
    if target.contains("windows") {
        format!("{stem}.dll")
    } else if target.contains("apple") {
        format!("lib{stem}.dylib")
    } else {
        format!("lib{stem}.so")
    }
}

fn copy(from: &Path, to: &Path) {
    std::fs::copy(from, to).unwrap_or_else(|error| {
        panic!("{} could not be copied to {}: {error}", from.display(), to.display())
    });
}
