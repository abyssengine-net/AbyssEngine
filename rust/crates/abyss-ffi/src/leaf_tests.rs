//! The entry points marked `#[leaf]` here are the imports C# calls without .NET's GC transition
//! (`[SuppressGCTransition]` in `dotnet/src/Abyss.Native`), no more and no fewer: one C# calls so
//! and not marked here could change to call into .NET or wait with nothing to say it must not, and
//! one marked here and not so in C# pays the transition it was made a leaf to save.

use std::collections::BTreeSet;
use std::path::Path;

/// Each entry point the sources mark: the first `fn` after its mark.
fn marked() -> BTreeSet<String> {
    let sources = Path::new(env!("CARGO_MANIFEST_DIR")).join("src");
    let mut found = BTreeSet::new();
    for file in std::fs::read_dir(&sources).expect("the crate's sources") {
        let path = file.expect("a source").path();
        if path.extension().is_none_or(|extension| extension != "rs") {
            continue;
        }

        let text = std::fs::read_to_string(&path).expect("a source");
        let mut leaf = false;
        for line in text.lines().map(str::trim) {
            if line == "#[leaf]" {
                leaf = true;
            } else if let Some(at) = line.find("fn abyss_")
                && std::mem::take(&mut leaf)
            {
                found.insert(entry_point(&line[at + 3..]));
            }
        }
    }

    found
}

/// Each entry point C# imports with `[SuppressGCTransition]`: by its `EntryPoint`, or else the
/// name of the method it is imported as.
fn suppressed() -> BTreeSet<String> {
    let bindings = Path::new(env!("CARGO_MANIFEST_DIR")).join("../../../dotnet/src/Abyss.Native");
    let mut found = BTreeSet::new();
    for file in std::fs::read_dir(&bindings).expect("the C# bindings") {
        let path = file.expect("a binding").path();
        if path.extension().is_none_or(|extension| extension != "cs") {
            continue;
        }

        let text = std::fs::read_to_string(&path).expect("a binding");
        let mut leaf = false;
        let mut named: Option<String> = None;
        for line in text.lines().map(str::trim) {
            if line == "[SuppressGCTransition]" {
                leaf = true;
            } else if let Some(at) = line.find("EntryPoint = \"") {
                named = Some(entry_point(&line[at + "EntryPoint = \"".len()..]));
            } else if line.contains(" static partial ") {
                let name = named
                    .take()
                    .or_else(|| line.find(" abyss_").map(|at| entry_point(&line[at + 1..])));
                if std::mem::take(&mut leaf)
                    && let Some(name) = name
                {
                    found.insert(name);
                }
            }
        }
    }

    found
}

/// The name `text` starts with.
fn entry_point(text: &str) -> String {
    text.chars().take_while(|c| c.is_ascii_alphanumeric() || *c == '_').collect()
}

#[test]
fn the_leaves_are_the_imports_csharp_calls_without_the_transition() {
    let marked = marked();
    let suppressed = suppressed();
    assert!(!marked.is_empty(), "no entry point is marked, so the scan found nothing");
    assert_eq!(
        suppressed.difference(&marked).collect::<Vec<_>>(),
        Vec::<&String>::new(),
        "called without the GC transition and not marked #[leaf]"
    );
    assert_eq!(
        marked.difference(&suppressed).collect::<Vec<_>>(),
        Vec::<&String>::new(),
        "marked #[leaf] and called with the GC transition"
    );
}
