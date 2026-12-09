//! The game's activity on Android against the library it loads: each static native method
//! `AbyssActivity` declares is exported from a file every build for Android has, whatever modules
//! a game is built without, as one its library lacks throws as the activity first calls it.

use std::path::Path;

/// The files that hold the activity's native methods: compiled for Android, with no feature that
/// leaves them out (`src/lib.rs`, `src/display.rs`).
const ALWAYS_BUILT: [&str; 2] = ["src/android.rs", "src/display/android.rs"];

/// The names of the static native methods a Java class declares.
fn natives(java: &str) -> Vec<String> {
    java.lines()
        .map(str::trim)
        .filter(|line| !line.starts_with("//") && !line.starts_with('*'))
        .filter(|line| line.split_whitespace().any(|word| word == "native"))
        .filter_map(|line| {
            let name = line.split('(').next()?.split_whitespace().last()?;
            Some(name.to_string())
        })
        .collect()
}

#[test]
fn the_activitys_natives_are_in_every_build_for_android() {
    let crate_dir = Path::new(env!("CARGO_MANIFEST_DIR"));
    let java =
        std::fs::read_to_string(crate_dir.join("../../../dotnet/build/android/AbyssActivity.java"))
            .expect("AbyssActivity.java");
    let natives = natives(&java);
    assert!(natives.contains(&"abyssSafeArea".to_string()), "found {natives:?}");

    let built: Vec<String> = ALWAYS_BUILT
        .iter()
        .map(|file| std::fs::read_to_string(crate_dir.join(file)).expect(file))
        .collect();
    let missing: Vec<&String> = natives
        .iter()
        .filter(|name| {
            let export = format!("fn Java_net_abyssengine_AbyssActivity_{name}(");
            !built.iter().any(|source| source.contains(&export))
        })
        .collect();
    assert!(missing.is_empty(), "not exported from {ALWAYS_BUILT:?}: {missing:?}");
}

#[test]
fn natives_are_read_from_their_declarations() {
    let java = "class A {\n    // native void commented(int a);\n    private static native void told(int a, float b);\n    static native void updated(String json);\n    private void other() { }\n}\n";
    assert_eq!(natives(java), ["told", "updated"]);
}
