//! Links what the game's C# needs: the static library NativeAOT made of it, and the .NET runtime's
//! libraries and the system's that the SDK lists for one — every line of `link.txt`, which the
//! build writes beside this file from the SDK's own lists. Written from `dotnet/build/player/build.rs`.
//!
//! And what the executable carries besides that the linker does not take, which the build writes
//! beside it in `carries.txt`: `icon=` the image its `main` links in on Linux, or nothing.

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

    println!("cargo::rustc-check-cfg=cfg(abyss_icon)");
    let carries = crate_folder.join("carries.txt");
    let said = std::fs::read_to_string(&carries).unwrap_or_default();
    let icon = said
        .lines()
        .find_map(|line| line.trim().strip_prefix("icon="))
        .unwrap_or_default();
    if !icon.is_empty() && std::path::Path::new(icon).is_file() {
        println!("cargo:rustc-cfg=abyss_icon");
        println!("cargo:rustc-env=ABYSS_ICON={icon}");
        println!("cargo:rerun-if-changed={icon}");
    }

    println!("cargo:rerun-if-changed={}", carries.display());
}
