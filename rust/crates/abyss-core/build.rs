//! On Linux with glibc, the math calls of Rust's standard library whose newest versions are newer
//! than glibc 2.34, defined to call their first ones (native/glibc_floor.c), and linked whole into
//! everything the engine is linked into: so the engine's library and a game's executable, built with
//! any glibc, load with glibc 2.34, RHEL 9's. Elsewhere it builds nothing.

fn main() {
    println!("cargo:rerun-if-changed=native");
    println!("cargo:rerun-if-changed=build.rs");

    let target = std::env::var("TARGET").expect("cargo says the target");
    if !target.contains("linux-gnu") {
        return;
    }

    // Not compiled as a call the compiler knows, which it could otherwise replace by its own.
    cc::Build::new()
        .file("native/glibc_floor.c")
        .flag("-fno-builtin")
        .cargo_metadata(false)
        .compile("abyss_glibc_floor");

    let out = std::env::var("OUT_DIR").expect("cargo says where a build script writes");
    println!("cargo:rustc-link-search=native={out}");
    println!("cargo:rustc-link-lib=static:+whole-archive=abyss_glibc_floor");
}
