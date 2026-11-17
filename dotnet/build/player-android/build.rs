//! Links what the game's C# needs into libmain.so: the static library NativeAOT made of it and the
//! .NET runtime's libraries the SDK lists for one, and Android's own the runtime calls — every line
//! of `link-<target>.txt`, which the build writes beside this file for the processor it builds for,
//! `link-aarch64-linux-android.txt` or `link-x86_64-linux-android.txt`. Written from
//! `dotnet/build/player-android/build.rs`.
//!
//! **Each library is this crate's own, not a linker argument.** The .NET runtime carries its own copy
//! of LLVM's libunwind, and Rust links the NDK's for itself; both define the same C++ functions of
//! libunwind's, and the linker keeps the first it is given. Rust's own native libraries come last in
//! what it links, after a crate's, so as this crate's the runtime's copy comes first and is the one
//! kept: with the NDK's, laid out otherwise, the runtime's first garbage collection could not find
//! what it collects by and ended the game.
//!
//! **So each is found by its name**, in the folders of all of them, and two of one name would be
//! the first folder's twice: a list with two is refused, naming them.

fn main() {
    let crate_folder = std::path::PathBuf::from(std::env::var("CARGO_MANIFEST_DIR").unwrap());
    let target = std::env::var("TARGET").unwrap();
    let list = crate_folder.join(format!("link-{target}.txt"));
    let lines = std::fs::read_to_string(&list)
        .expect("the build writes link-<target>.txt before cargo runs");

    let mut named = std::collections::HashMap::new();
    for line in lines.lines().map(str::trim).filter(|line| !line.is_empty()) {
        let path = std::path::Path::new(line);
        if path.extension().is_some_and(|extension| extension == "a") && path.is_file() {
            let folder = path.parent().expect("a library is in a folder");
            let name = path
                .file_name()
                .expect("a library has a name")
                .to_string_lossy();
            if let Some(first) = named.insert(name.to_string(), line) {
                panic!(
                    "two libraries to link are called {name}, {first} and {line}: the first would be linked twice"
                );
            }
            println!("cargo:rustc-link-search=native={}", folder.display());
            println!("cargo:rustc-link-lib=static:+verbatim={name}");
        } else {
            println!("cargo:rustc-link-arg={line}");
        }
        if path.is_file() {
            println!("cargo:rerun-if-changed={line}");
        }
    }

    println!("cargo:rerun-if-changed={}", list.display());
}
