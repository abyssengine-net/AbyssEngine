//! Links what the game's C# needs into the module: the objects NativeAOT made of it, the .NET
//! runtime's libraries, its packages' native libraries and WASI's C library they are all built
//! against - every line of `link.txt`, which the build writes beside this file. Written from
//! `dotnet/build/player-web/build.rs`.

fn main() {
    let crate_folder = std::path::PathBuf::from(std::env::var("CARGO_MANIFEST_DIR").unwrap());
    let list = crate_folder.join("link.txt");
    let lines =
        std::fs::read_to_string(&list).expect("the build writes link.txt before cargo runs");

    for line in lines.lines().map(str::trim).filter(|line| !line.is_empty()) {
        println!("cargo:rustc-link-arg={line}");
        if std::path::Path::new(line).is_file() {
            println!("cargo:rerun-if-changed={line}");
        }
    }

    println!("cargo:rerun-if-changed={}", list.display());
}
