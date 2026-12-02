//! No source file of the crate but [`super`]'s names a render layer by its number, so every use is
//! one of its constants, which it checks are each their own.

use std::path::{Path, PathBuf};

/// The crate's Rust files, but its tests' and the layers' own module's.
fn sources() -> Vec<PathBuf> {
    let mut found = Vec::new();
    let mut waiting = vec![Path::new(env!("CARGO_MANIFEST_DIR")).join("src")];
    while let Some(folder) = waiting.pop() {
        for entry in std::fs::read_dir(&folder).expect("the crate's sources").flatten() {
            let path = entry.path();
            let name = entry.file_name().to_string_lossy().into_owned();
            if path.is_dir() {
                if name != "tests" {
                    waiting.push(path);
                }
            } else if name.ends_with(".rs")
                && name != "tests.rs"
                && !name.ends_with("_tests.rs")
                && name != "render_layers.rs"
            {
                found.push(path);
            }
        }
    }
    found
}

/// The lines of `text`, by their numbers from 1, that name a render layer by its number - Bevy's
/// `RenderLayers` made of one, or a constant of a layer given one - up to its tests' module.
fn numbered(text: &str) -> Vec<(usize, &str)> {
    let digit_after = |line: &str, start: &str| {
        line.split(start)
            .skip(1)
            .any(|rest| rest.trim_start().starts_with(|c: char| c.is_ascii_digit()))
    };
    text.lines()
        .enumerate()
        .take_while(|(_, line)| line.trim() != "mod tests {")
        .filter(|(_, line)| !line.trim_start().starts_with("//"))
        .filter(|(_, line)| {
            digit_after(line, "RenderLayers::layer(")
                || digit_after(line, "RenderLayers::from_layers(&[")
                || (line.contains("LAYER: usize =") && digit_after(line, "LAYER: usize ="))
        })
        .map(|(at, line)| (at + 1, line))
        .collect()
}

/// Every render layer the crate uses is one of the layers' module's constants: no other file names
/// one by its number, where it could take a number another use has.
#[test]
fn no_other_file_names_a_render_layer_by_its_number() {
    let mut named = Vec::new();
    for file in sources() {
        let text = std::fs::read_to_string(&file).expect("a source file");
        for (line, said) in numbered(&text) {
            named.push(format!("{}:{line}: {}", file.display(), said.trim()));
        }
    }
    assert!(named.is_empty(), "name these in crate::render_layers:\n{}", named.join("\n"));
}

/// What counts as naming a layer by its number: a layer made of a number, or a constant given one;
/// not a layer made of a constant, a comment, or what a tests' module says.
#[test]
fn a_layer_named_by_its_number_is_found() {
    let found = numbered(
        "let a = RenderLayers::layer(4);
let b = RenderLayers::from_layers(&[0, 1]);
pub const GLOW_LAYER: usize = 12;
let c = RenderLayers::layer(GLOW_LAYER);
pub const GLOW_LAYER: usize = crate::render_layers::THUMBNAIL;
// RenderLayers::layer(3) in a comment
mod tests {
    let d = RenderLayers::layer(5);
}",
    );
    assert_eq!(found.iter().map(|(line, _)| *line).collect::<Vec<_>>(), [1, 2, 3]);
}
