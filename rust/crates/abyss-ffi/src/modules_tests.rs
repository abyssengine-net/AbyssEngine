//! The table of the engine's modules' entry points the build reads (`dotnet/build/engine-modules.txt`)
//! is the entry points marked `#[module(...)]` here, no more and no fewer: one marked and not in it
//! would be left out of a game that calls it, one in it and not marked would put a module into a game
//! for nothing.

use std::collections::BTreeSet;
use std::path::Path;

/// Each `(module, entry point)` the sources mark: an entry point is the first `fn` after its mark.
fn marked() -> BTreeSet<(String, String)> {
    let sources = Path::new(env!("CARGO_MANIFEST_DIR")).join("src");
    let mut found = BTreeSet::new();
    for file in std::fs::read_dir(&sources).expect("the crate's sources") {
        let path = file.expect("a source").path();
        if path.extension().is_none_or(|extension| extension != "rs") {
            continue;
        }

        let text = std::fs::read_to_string(&path).expect("a source");
        let mut module: Option<String> = None;
        for line in text.lines().map(str::trim) {
            if let Some(named) =
                line.strip_prefix("#[module(\"").and_then(|rest| rest.strip_suffix("\")]"))
            {
                module = Some(named.to_owned());
            } else if let Some(at) = line.find("fn abyss_")
                && let Some(named) = module.take()
            {
                let name: String = line[at + 3..]
                    .chars()
                    .take_while(|c| c.is_ascii_alphanumeric() || *c == '_')
                    .collect();
                found.insert((named, name));
            }
        }
    }

    found
}

/// Each `(module, entry point)` the build's table lists; not the names it lists in quotes, which
/// are what a game's C# writes as a string rather than an entry point.
fn listed() -> BTreeSet<(String, String)> {
    let table =
        Path::new(env!("CARGO_MANIFEST_DIR")).join("../../../dotnet/build/engine-modules.txt");
    std::fs::read_to_string(&table)
        .expect("the build's table of the engine's modules")
        .lines()
        .map(str::trim)
        .filter(|line| !line.is_empty() && !line.starts_with('#'))
        .map(|line| {
            let (module, entry) = line.split_once(' ').expect("a module and an entry point");
            (module.to_owned(), entry.trim().to_owned())
        })
        .filter(|(_, entry)| !entry.starts_with('"'))
        .collect()
}

#[test]
fn the_builds_table_is_the_marked_entry_points() {
    let marked = marked();
    let listed = listed();
    assert!(!marked.is_empty(), "no entry point is marked, so the scan found nothing");
    assert_eq!(
        listed.difference(&marked).collect::<Vec<_>>(),
        Vec::<&(String, String)>::new(),
        "in engine-modules.txt and not marked"
    );
    assert_eq!(
        marked.difference(&listed).collect::<Vec<_>>(),
        Vec::<&(String, String)>::new(),
        "marked and not in engine-modules.txt"
    );
}
